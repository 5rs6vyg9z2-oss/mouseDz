package mousedz;

import static com.sun.jna.platform.win32.WinDef.*;
import static com.sun.jna.platform.win32.WinUser.*;

import com.sun.jna.platform.win32.BaseTSD.ULONG_PTR;
import com.sun.jna.platform.win32.Kernel32;
import com.sun.jna.platform.win32.User32;
import java.util.HashMap;
import java.util.HashSet;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.TimeUnit;
import java.util.function.Consumer;

final class WindowsInput implements AutoCloseable {
    private static final User32 USER = User32.INSTANCE;
    private static final LRESULT SUPPRESS = new LRESULT(1);
    private static final InputPacket RETURN = new InputPacket(6, 0, 0, 0);
    private final Consumer<InputPacket> send;
    private final Consumer<String> status;
    private final LowLevelMouseProc mouse = this::mouse;
    private final LowLevelKeyboardProc keyboard = this::keyboard;
    private final HashMap<Integer, Integer> keys = new HashMap<>();
    private final HashSet<Integer> buttons = new HashSet<>();
    private final CompletableFuture<Integer> started = new CompletableFuture<>();
    private final Thread hookThread;
    private HHOOK mouseHook;
    private HHOOK keyHook;
    private boolean enabled, sending, receiving, ctrl, alt;
    private boolean physicalLeft, boundaryBlocked, dragAvailable, holdRelease, releasedEarly;
    private int edge, receiveEdge, anchorX, anchorY, returnX, returnY;

    WindowsInput(Consumer<InputPacket> send, Consumer<String> status) throws Exception {
        this.send = send;
        this.status = status;
        hookThread = Thread.ofPlatform().daemon().name("mouseDz Windows input").start(this::run);
        try {
            started.get(5, TimeUnit.SECONDS);
        } catch (Exception failure) {
            hookThread.interrupt();
            throw failure;
        }
    }

    private void run() {
        var msg = new MSG();
        USER.PeekMessage(msg, null, 0, 0, 0);
        int thread = Kernel32.INSTANCE.GetCurrentThreadId();
        try {
            mouseHook = USER.SetWindowsHookEx(14, mouse, Kernel32.INSTANCE.GetModuleHandle(null), 0);
            keyHook = USER.SetWindowsHookEx(13, keyboard, Kernel32.INSTANCE.GetModuleHandle(null), 0);
            if (mouseHook == null || keyHook == null)
                throw new IllegalStateException("Não foi possível ativar mouse e teclado.");
            started.complete(thread);
            while (!Thread.currentThread().isInterrupted() && USER.GetMessage(msg, null, 0, 0) > 0) {
                USER.TranslateMessage(msg);
                USER.DispatchMessage(msg);
            }
        } catch (RuntimeException failure) {
            started.completeExceptionally(failure);
        } finally {
            if (mouseHook != null) USER.UnhookWindowsHookEx(mouseHook);
            if (keyHook != null) USER.UnhookWindowsHookEx(keyHook);
        }
    }

    synchronized void controller(boolean active, int selectedEdge) {
        restore();
        enabled = active;
        edge = selectedEdge;
    }

    synchronized boolean busy() { return sending || receiving; }
    synchronized boolean receiving() { return receiving; }
    synchronized boolean sending() { return sending; }
    synchronized boolean controllerReady() { return enabled; }
    synchronized int departureEdge() { return receiving ? 1 - receiveEdge : edge; }
    synchronized boolean leftHeld() { return receiving ? buttons.contains(1) : physicalLeft; }
    synchronized void dragAvailable(boolean available) { dragAvailable = available; }
    synchronized void blockBoundary(boolean blocked) { boundaryBlocked = blocked; }

    synchronized boolean beginFileDrag(int side, int y) {
        if (!enabled || !physicalLeft || sending) return false;
        int left = USER.GetSystemMetrics(76), top = USER.GetSystemMetrics(77);
        int width = USER.GetSystemMetrics(78), height = USER.GetSystemMetrics(79);
        returnX = side == 0 ? left + width - 8 : left + 8;
        returnY = top + (int) ((long) y * (height - 1) / 10000);
        RECT monitor = monitorAt(returnX, returnY);
        anchorX = monitor == null ? left + width / 2 : (monitor.left + monitor.right) / 2;
        anchorY = monitor == null ? top + height / 2 : (monitor.top + monitor.bottom) / 2;
        holdRelease = true;
        releasedEarly = false;
        sending = true;
        send.accept(new InputPacket(5, side, y, 1));
        USER.SetCursorPos(anchorX, anchorY);
        return true;
    }

    synchronized void dragRunning() {
        holdRelease = false;
        if (releasedEarly && sending) send.accept(new InputPacket(2, 1, 0, 0));
        releasedEarly = false;
    }

    synchronized void nativeDragButton(boolean down) {
        injectButton(1, down);
        if (down) buttons.add(1); else buttons.remove(1);
    }

    static void cancelNativeDrag() {
        injectKey(27, true, 0);
        injectKey(27, false, 0);
    }

    static void positionAt(int side, int normalizedY) {
        int left = USER.GetSystemMetrics(76), top = USER.GetSystemMetrics(77);
        int width = USER.GetSystemMetrics(78), height = USER.GetSystemMetrics(79);
        int x = side == 0 ? left + 12 : left + width - 13;
        int y = top + (int) ((long) normalizedY * (height - 1) / 10000);
        RECT monitor = monitorAt(x, y);
        if (monitor != null) {
            x = clamp(x, monitor.left, monitor.right - 1);
            y = clamp(y, monitor.top, monitor.bottom - 1);
        }
        USER.SetCursorPos(x, y);
    }

    private LRESULT mouse(int code, WPARAM kind, MSLLHOOKSTRUCT event) {
        if (code >= 0 && (event.flags & 1) == 0) {
            synchronized (this) {
                int message = kind.intValue();
                if (message == 0x201) physicalLeft = true;
                if (message == 0x202) physicalLeft = false;
                if (receiving) returnLocal();
                if (sending) {
                    if (message == 0x200) {
                        int dx = clamp(event.pt.x - anchorX, -32767, 32767);
                        int dy = clamp(event.pt.y - anchorY, -32767, 32767);
                        if (dx != 0 || dy != 0) {
                            send.accept(new InputPacket(1, dx, dy, 0));
                            USER.SetCursorPos(anchorX, anchorY);
                        }
                    } else {
                        InputPacket packet = mouseButton(message, event.mouseData);
                        if (message == 0x202 && holdRelease) releasedEarly = true;
                        else if (packet != null) send.accept(packet);
                    }
                    return SUPPRESS;
                }
                if (enabled && !boundaryBlocked && !(dragAvailable && physicalLeft)
                        && message == 0x200 && enter(event.pt)) return SUPPRESS;
            }
        }
        return USER.CallNextHookEx(mouseHook, code, kind, pointer(event));
    }

    private boolean enter(POINT point) {
        int left = USER.GetSystemMetrics(76), top = USER.GetSystemMetrics(77);
        int width = USER.GetSystemMetrics(78), height = USER.GetSystemMetrics(79);
        if (!(edge == 0 ? point.x >= left + width - 1 : point.x <= left)) return false;
        returnX = edge == 0 ? left + width - 8 : left + 8;
        returnY = point.y;
        RECT monitor = monitorAt(returnX, returnY);
        anchorX = monitor == null ? left + width / 2 : (monitor.left + monitor.right) / 2;
        anchorY = monitor == null ? top + height / 2 : (monitor.top + monitor.bottom) / 2;
        sending = true;
        int y = (int) ((long) (point.y - top) * 10000 / Math.max(1, height - 1));
        send.accept(new InputPacket(5, edge, clamp(y, 0, 10000), 1));
        USER.SetCursorPos(anchorX, anchorY);
        status.accept("Controlando o outro PC. Ctrl+Alt+F12 para voltar.");
        return true;
    }

    private static InputPacket mouseButton(int message, int data) {
        return switch (message) {
            case 0x201, 0x202 -> new InputPacket(2, 1, message == 0x201 ? 1 : 0, 0);
            case 0x204, 0x205 -> new InputPacket(2, 2, message == 0x204 ? 1 : 0, 0);
            case 0x207, 0x208 -> new InputPacket(2, 3, message == 0x207 ? 1 : 0, 0);
            case 0x20B, 0x20C -> new InputPacket(2, data >>> 16 == 1 ? 4 : 5, message == 0x20B ? 1 : 0, 0);
            case 0x20A, 0x20E -> new InputPacket(3, (short) (data >>> 16), message == 0x20E ? 1 : 0, 0);
            default -> null;
        };
    }

    private LRESULT keyboard(int code, WPARAM kind, KBDLLHOOKSTRUCT event) {
        if (code >= 0 && (event.flags & 0x10) == 0) {
            synchronized (this) {
                int key = event.vkCode, message = kind.intValue();
                boolean down = message == 0x100 || message == 0x104;
                if (key == 17 || key == 162 || key == 163) ctrl = down;
                if (key == 18 || key == 164 || key == 165) alt = down;
                if (key == 123 && ctrl && alt && (sending || receiving)) {
                    if (down) returnLocal();
                    return SUPPRESS;
                }
                if (receiving) returnLocal();
                if (sending) {
                    if (key >= 1 && key <= 254) send.accept(new InputPacket(4, key, down ? 1 : 0, event.flags & 1));
                    return SUPPRESS;
                }
            }
        }
        return USER.CallNextHookEx(keyHook, code, kind, pointer(event));
    }

    synchronized void receive(InputPacket packet, boolean receiver) {
        if (packet.type() == 0) return;
        if (packet.type() == 6) { restore(); return; }
        if (!receiver) throw new IllegalStateException("O receptor não pode enviar comandos de controle.");
        if (packet.type() == 5) {
            restore();
            receiveEdge = packet.a();
            int left = USER.GetSystemMetrics(76), top = USER.GetSystemMetrics(77);
            int width = USER.GetSystemMetrics(78), height = USER.GetSystemMetrics(79);
            int x = receiveEdge == 0 ? left + 12 : left + width - 13;
            int y = top + (int) ((long) packet.b() * (height - 1) / 10000);
            RECT monitor = monitorAt(x, y);
            if (monitor != null) {
                x = clamp(x, monitor.left, monitor.right - 1);
                y = clamp(y, monitor.top, monitor.bottom - 1);
            }
            USER.SetCursorPos(x, y);
            receiving = true;
            status.accept("Recebendo mouse e teclado. Ctrl+Alt+F12 para liberar.");
            return;
        }
        if (!receiving) return;
        switch (packet.type()) {
            case 1 -> {
                var position = new POINT();
                USER.GetCursorPos(position);
                int left = USER.GetSystemMetrics(76), width = USER.GetSystemMetrics(78);
                if (!boundaryBlocked && !(dragAvailable && buttons.contains(1)) &&
                        (receiveEdge == 0 ? position.x <= left + 1 && packet.a() < 0
                                          : position.x >= left + width - 2 && packet.a() > 0)) {
                    returnLocal();
                } else {
                    injectMouse(packet.a(), packet.b(), 0, 1);
                }
            }
            case 2 -> {
                injectButton(packet.a(), packet.b() == 1);
                if (packet.b() == 1) buttons.add(packet.a()); else buttons.remove(packet.a());
            }
            case 3 -> injectMouse(0, 0, packet.a(), packet.b() == 1 ? 0x1000 : 0x800);
            case 4 -> {
                injectKey(packet.a(), packet.b() == 1, packet.c());
                if (packet.b() == 1) keys.put(packet.a(), packet.c()); else keys.remove(packet.a());
            }
            default -> throw new IllegalArgumentException("Comando de entrada inválido.");
        }
    }

    synchronized void returnLocal() {
        if (sending || receiving) send.accept(RETURN);
        restore();
    }

    private void restore() {
        boolean moved = sending;
        sending = receiving = false;
        holdRelease = releasedEarly = false;
        keys.forEach((key, extended) -> { try { injectKey(key, false, extended); } catch (IllegalStateException ignored) {} });
        for (int button : buttons) {
            try { injectButton(button, false); } catch (IllegalStateException ignored) {}
        }
        keys.clear();
        buttons.clear();
        if (moved) USER.SetCursorPos(returnX, returnY);
    }

    private static void injectButton(int button, boolean down) {
        int offset = switch (button) { case 1 -> 2; case 2 -> 8; case 3 -> 32; default -> 128; };
        injectMouse(0, 0, button >= 4 ? button - 3 : 0, down ? offset : offset << 1);
    }

    private static void injectMouse(int x, int y, int data, int flags) {
        var mouse = new MOUSEINPUT();
        mouse.dx = new LONG(x);
        mouse.dy = new LONG(y);
        mouse.mouseData = new DWORD(Integer.toUnsignedLong(data));
        mouse.dwFlags = new DWORD(flags);
        mouse.time = new DWORD(0);
        mouse.dwExtraInfo = new ULONG_PTR(0);
        var input = new INPUT();
        input.type = new DWORD(INPUT.INPUT_MOUSE);
        input.input.setType(MOUSEINPUT.class);
        input.input.mi = mouse;
        inject(input);
    }

    private static void injectKey(int code, boolean down, int extended) {
        var key = new KEYBDINPUT();
        key.wVk = new WORD(code);
        key.wScan = new WORD(0);
        key.dwFlags = new DWORD((down ? 0 : 2) | extended);
        key.time = new DWORD(0);
        key.dwExtraInfo = new ULONG_PTR(0);
        var input = new INPUT();
        input.type = new DWORD(INPUT.INPUT_KEYBOARD);
        input.input.setType(KEYBDINPUT.class);
        input.input.ki = key;
        inject(input);
    }

    private static void inject(INPUT input) {
        if (USER.SendInput(new DWORD(1), new INPUT[] {input}, input.size()).intValue() != 1)
            throw new IllegalStateException("O Windows bloqueou a entrada nesta janela.");
    }

    private static LPARAM pointer(com.sun.jna.Structure event) {
        return new LPARAM(com.sun.jna.Pointer.nativeValue(event.getPointer()));
    }

    private static int clamp(int value, int low, int high) { return Math.max(low, Math.min(high, value)); }

    private static RECT monitorAt(int x, int y) {
        var monitor = USER.MonitorFromPoint(new POINT.ByValue(x, y), 2);
        var info = new MONITORINFO();
        return monitor != null && USER.GetMonitorInfo(monitor, info).booleanValue() ? info.rcMonitor : null;
    }

    @Override public void close() {
        controller(false, 0);
        USER.PostThreadMessage(started.join(), 0x12, new WPARAM(), new LPARAM());
    }
}
