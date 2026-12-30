package mousedz;

import com.google.gson.Gson;
import java.awt.Color;
import java.awt.Component;
import java.awt.GraphicsEnvironment;
import java.awt.MouseInfo;
import java.awt.Point;
import java.awt.Rectangle;
import java.awt.datatransfer.DataFlavor;
import java.awt.datatransfer.Transferable;
import java.awt.dnd.DnDConstants;
import java.awt.dnd.DragGestureRecognizer;
import java.awt.dnd.DragSource;
import java.awt.dnd.DragSourceAdapter;
import java.awt.dnd.DragSourceDropEvent;
import java.awt.dnd.DropTarget;
import java.awt.dnd.DropTargetAdapter;
import java.awt.dnd.DropTargetDragEvent;
import java.awt.dnd.DropTargetDropEvent;
import java.awt.dnd.DropTargetEvent;
import java.awt.event.InputEvent;
import java.awt.event.MouseEvent;
import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.List;
import java.util.concurrent.CompletableFuture;
import java.util.function.BooleanSupplier;
import java.util.function.Consumer;
import javax.swing.JFrame;
import javax.swing.JPanel;
import javax.swing.JWindow;
import javax.swing.SwingUtilities;
import javax.swing.Timer;

final class DragEdge implements AutoCloseable, TextSharing.DragEvents {
    private static final Gson JSON = new Gson();
    private static final int COPY = DnDConstants.ACTION_COPY;
    private final WindowsInput input;
    private final Path cache;
    private final Consumer<String> status;
    private final BooleanSupplier allowed;
    private final JWindow edge;
    private final JWindow dragHost;
    private final Timer timer = new Timer(25, event -> tick());
    private TextSharing channel;
    private Source source;
    private Target target;
    private boolean closed;

    private static final class Source {
        final String id;
        final boolean localInput;
        final int side;
        int y;
        boolean committed, localEnded, running;
        long deadline = System.nanoTime() + 900_000_000_000L;

        Source(String id, boolean localInput, int side, int y) {
            this.id = id;
            this.localInput = localInput;
            this.side = side;
            this.y = y;
        }
    }

    private static final class Target {
        final String id;
        Path path;
        Start start;
        boolean accepted, active, canceled;
        long deadline = System.nanoTime() + 900_000_000_000L;
        Target(String id) { this.id = id; }
    }

    private record Start(String Id, int Edge, int Y, boolean LocalInput) {}
    private record Result(String Id, boolean Copied) {}

    DragEdge(JFrame owner, WindowsInput input, Path profile, BooleanSupplier allowed, Consumer<String> status) {
        this.input = input;
        this.cache = profile.resolve("drag-staging");
        this.allowed = allowed;
        this.status = status;
        edge = new JWindow(owner);
        edge.setFocusableWindowState(false);
        edge.setAlwaysOnTop(true);
        var strip = new JPanel();
        strip.setBackground(new Color(85, 201, 149));
        edge.setContentPane(strip);
        dragHost = new JWindow(owner);
        dragHost.setFocusableWindowState(false);
        dragHost.setSize(1, 1);
        new DropTarget(strip, COPY, new DropTargetAdapter() {
            @Override public void dragEnter(DropTargetDragEvent event) { enter(event); }
            @Override public void dragOver(DropTargetDragEvent event) {
                if (source == null) event.rejectDrag();
                else { source.y = normalized(screenPoint(event.getLocation()).y); event.acceptDrag(COPY); }
            }
            @Override public void dragExit(DropTargetEvent event) {
                if (source != null && !source.committed) cancelSource(true);
            }
            @Override public void drop(DropTargetDropEvent event) {
                if (source == null || !source.committed) {
                    event.rejectDrop();
                    cancelSource(true);
                    return;
                }
                event.acceptDrop(COPY);
                event.dropComplete(true);
                source.localEnded = true;
                source.deadline = System.nanoTime() + 20_000_000_000L;
                edge.setVisible(false);
                if (source.localInput) input.returnLocal();
                send(9, new Start(source.id, source.side, source.y, source.localInput));
            }
        });
        timer.start();
    }

    void bind(TextSharing next) {
        cancelSource(true);
        cancelTarget(true);
        channel = next;
        input.dragAvailable(false);
        if (next != null) next.enableDrag(this);
    }

    boolean busy() { return source != null || target != null; }

    private void enter(DropTargetDragEvent event) {
        if (channel == null || !channel.canDrag() || busy() || !event.isDataFlavorSupported(DataFlavor.javaFileListFlavor)) {
            event.rejectDrag();
            return;
        }
        try {
            var entries = (List<?>) event.getTransferable().getTransferData(DataFlavor.javaFileListFlavor);
            if (entries.size() != 1 || !(entries.getFirst() instanceof File file)
                    || !file.isAbsolute() || file.getPath().startsWith("\\\\")) {
                event.rejectDrag();
                return;
            }
            String id = channel.files.sendFile(file.toPath(), true);
            if (id == null) { event.rejectDrag(); return; }
            source = new Source(id, input.receiving(), input.departureEdge(), normalized(screenPoint(event.getLocation()).y));
            input.blockBoundary(true);
            event.acceptDrag(COPY);
            status.accept("Preparando o arquivo. Mantenha o botão pressionado.");
        } catch (Exception failure) { event.rejectDrag(); }
    }

    CompletableFuture<Path> reserve(TextSharing owner, SharingFiles.Offer offer) {
        var answer = new CompletableFuture<Path>();
        SwingUtilities.invokeLater(() -> {
            if (closed || owner != channel || !owner.dragNegotiated() || !allowed.getAsBoolean() || busy()) {
                answer.complete(null);
                return;
            }
            var waiting = new Target(offer.Id());
            target = waiting;
            Thread.ofVirtual().start(() -> {
                Path path = null;
                try { path = reserveFile(offer); } catch (IOException ignored) {}
                Path allocated = path;
                SwingUtilities.invokeLater(() -> {
                    if (target != waiting || channel != owner || allocated == null) {
                        discard(allocated);
                        if (target == waiting) target = null;
                        answer.complete(null);
                    } else {
                        waiting.path = allocated;
                        answer.complete(allocated);
                    }
                });
            });
        });
        return answer;
    }

    private Path reserveFile(SharingFiles.Offer offer) throws IOException {
        Files.createDirectories(cache);
        Path real = cache.toRealPath();
        if (!real.equals(cache.getParent().toRealPath().resolve(cache.getFileName())))
            throw new IOException("Cache inválido.");
        long size = 0;
        int count = 0;
        try (var entries = Files.list(real)) {
            for (Path folder : entries.toList()) {
                if (!folder.getFileName().toString().matches("drag-[0-9]+") || !Files.isDirectory(folder)
                        || !folder.toRealPath().getParent().equals(real)) continue;
                try (var contents = Files.list(folder)) {
                    for (Path file : contents.toList()) {
                        if (!Files.isRegularFile(file, java.nio.file.LinkOption.NOFOLLOW_LINKS)) continue;
                        if (System.currentTimeMillis() - Files.getLastModifiedTime(file).toMillis() > 86_400_000) Files.deleteIfExists(file);
                        else size += Files.size(file);
                    }
                }
                try { Files.delete(folder); } catch (java.nio.file.DirectoryNotEmptyException used) { count++; }
            }
        }
        if (count >= 128 || size + offer.Size() > 2 * SharingFiles.MAX_FILE
                || Files.getFileStore(real).getUsableSpace() < offer.Size() + 64L * 1024 * 1024)
            throw new IOException("Limite da preparação de arquivos atingido.");
        return Files.createTempDirectory(real, "drag-").resolve(offer.Name());
    }

    @Override public void ready(TextSharing owner, String id) {
        SwingUtilities.invokeLater(() -> {
            if (channel != owner || source == null || !source.id.equalsIgnoreCase(id) || source.committed) return;
            if (!input.leftHeld()) { cancelSource(true); return; }
            source.committed = true;
            source.deadline = System.nanoTime() + 3_000_000_000L;
            try { input.nativeDragButton(false); }
            catch (IllegalStateException blocked) { cancelSource(true); }
        });
    }

    @Override public void staged(TextSharing owner, SharingFiles.Offer file, Path path) {
        SwingUtilities.invokeLater(() -> {
            if (channel != owner || target == null || !target.id.equalsIgnoreCase(file.Id())) { discard(path); return; }
            target.path = path;
            channel.dragMessage(4, SharingFiles.wireId(target.id));
        });
    }

    @Override public void canceled(TextSharing owner, String id) {
        SwingUtilities.invokeLater(() -> {
            if (channel != owner) return;
            if (source != null && source.id.equalsIgnoreCase(id)) cancelSource(false);
            if (target != null && target.id.equalsIgnoreCase(id)) cancelTarget(false);
        });
    }

    @Override public void remote(TextSharing owner, int kind, byte[] data) {
        SwingUtilities.invokeLater(() -> {
            if (owner != channel) return;
            try {
                if (kind == 9) {
                    var request = JSON.fromJson(new String(data, StandardCharsets.UTF_8), Start.class);
                    if (request == null || request.Id == null || !request.Id.matches("[0-9a-fA-F]{32}")) return;
                    if (target == null || !target.id.equalsIgnoreCase(request.Id) || target.start != null
                            || target.path == null || !Files.isRegularFile(target.path) || !allowed.getAsBoolean()
                            || request.Edge < 0 || request.Edge > 1 || request.Y < 0 || request.Y > 10000
                            || request.LocalInput != input.controllerReady()) {
                        stop(owner, request.Id, true);
                        return;
                    }
                    target.start = request;
                    target.deadline = System.nanoTime() + 10_000_000_000L;
                    input.blockBoundary(true);
                } else if (kind == 10) {
                    var result = JSON.fromJson(new String(data, StandardCharsets.UTF_8), Result.class);
                    if (result != null && source != null && source.id.equalsIgnoreCase(result.Id)) {
                        stop(owner, source.id, false);
                        boolean local = source.localInput;
                        source = null;
                        input.blockBoundary(false);
                        input.dragRunning();
                        if (!result.Copied && !local) input.returnLocal();
                        status.accept(result.Copied ? "Arquivo copiado. Original preservado." : "Arraste cancelado.");
                    }
                } else if (source != null && source.id.equalsIgnoreCase(SharingFiles.fileId(data)) && source.localEnded) {
                    if (kind == 11 && !source.localInput && !input.beginFileDrag(source.side, source.y)) cancelSource(true);
                    if (kind == 12 && source != null) { source.running = true; input.dragRunning(); }
                }
            } catch (RuntimeException failure) {
                cancelSource(true);
                cancelTarget(true);
            }
        });
    }

    private void tick() {
        input.dragAvailable(channel != null && channel.canDrag());
        if (channel == null || !channel.dragNegotiated()) {
            cancelSource(false);
            cancelTarget(false);
            edge.setVisible(false);
            return;
        }
        if (source != null) {
            if ((!source.running && System.nanoTime() > source.deadline)
                    || (source.running && !source.localInput && !input.sending())) cancelSource(true);
            return;
        }
        if (target != null) {
            if (!allowed.getAsBoolean() || (!target.active && System.nanoTime() > target.deadline)
                    || (target.active && !target.start.LocalInput && !input.receiving())) cancelTarget(true);
            else if (target.start != null && !target.active && !input.sending()) {
                if (!target.accepted) {
                    target.accepted = true;
                    channel.dragMessage(11, SharingFiles.wireId(target.id));
                }
                if (target.start.LocalInput || input.receiving()) beginNative(target);
            }
            return;
        }
        if (channel == null || !channel.canDrag() || !input.leftHeld()
                || (!input.receiving() && (!input.controllerReady() || input.sending()))) {
            edge.setVisible(false);
            return;
        }
        Point point = MouseInfo.getPointerInfo().getLocation();
        Rectangle area = bounds();
        boolean right = input.departureEdge() == 0;
        if (right ? point.x < area.x + area.width - 64 : point.x > area.x + 63) {
            edge.setVisible(false);
            return;
        }
        int x = right ? area.x + area.width - 24 : area.x;
        var strip = new Rectangle(x, area.y, 24, area.height);
        if (!edge.getBounds().equals(strip)) edge.setBounds(strip);
        if (!edge.isVisible()) edge.setVisible(true);
    }

    private void beginNative(Target task) {
        if (task.start.LocalInput && !input.leftHeld()) { cancelTarget(true); return; }
        task.active = true;
        var owner = channel;
        try {
            if (task.start.LocalInput) WindowsInput.positionAt(task.start.Edge, task.start.Y);
            Point cursor = MouseInfo.getPointerInfo().getLocation();
            dragHost.setLocation(cursor.x - 2, cursor.y - 2);
            dragHost.setVisible(true);
            var component = dragHost.getContentPane();
            var transfer = new Transferable() {
                @Override public DataFlavor[] getTransferDataFlavors() { return new DataFlavor[]{DataFlavor.javaFileListFlavor}; }
                @Override public boolean isDataFlavorSupported(DataFlavor flavor) { return DataFlavor.javaFileListFlavor.equals(flavor); }
                @Override public Object getTransferData(DataFlavor flavor) throws java.awt.datatransfer.UnsupportedFlavorException {
                    if (!isDataFlavorSupported(flavor)) throw new java.awt.datatransfer.UnsupportedFlavorException(flavor);
                    return List.of(task.path.toFile());
                }
            };
            var gesture = new DragGestureRecognizer(DragSource.getDefaultDragSource(), component, COPY, event ->
                    event.startDrag(null, transfer, new DragSourceAdapter() {
                        @Override public void dragDropEnd(DragSourceDropEvent drop) {
                            finish(owner, task, drop.getDropSuccess() && (drop.getDropAction() & COPY) != 0);
                        }
                    })) {
                @Override protected void registerListeners() {}
                @Override protected void unregisterListeners() {}
                void start(Component origin) {
                    appendEvent(new MouseEvent(origin, MouseEvent.MOUSE_DRAGGED, System.currentTimeMillis(),
                            InputEvent.BUTTON1_DOWN_MASK, 0, 0, 1, false, MouseEvent.NOBUTTON));
                    fireDragGestureRecognized(COPY, new Point());
                }
            };
            input.nativeDragButton(true);
            channel.dragMessage(12, SharingFiles.wireId(task.id));
            gesture.start(component);
        } catch (RuntimeException failure) { finish(owner, task, false); }
    }

    private void finish(TextSharing owner, Target task, boolean copied) {
        if (target != task) return;
        target = null;
        dragHost.setVisible(false);
        try { input.nativeDragButton(false); } catch (IllegalStateException ignored) {}
        input.blockBoundary(false);
        boolean successful = copied && !task.canceled;
        if (owner == channel) send(10, new Result(task.id, successful));
        if (!successful) discard(task.path);
        status.accept(successful ? "Arquivo copiado no destino." : "Arraste cancelado.");
    }

    private void cancelSource(boolean notify) {
        if (source == null) return;
        var previous = source;
        source = null;
        edge.setVisible(false);
        if (channel != null) stop(channel, previous.id, notify);
        input.blockBoundary(false);
        if (previous.localEnded && !previous.localInput) input.returnLocal();
        status.accept("Arraste cancelado. Original preservado.");
    }

    private void cancelTarget(boolean notify) {
        if (target == null || target.canceled) return;
        var previous = target;
        previous.canceled = true;
        if (channel != null && notify) stop(channel, previous.id, true);
        if (previous.active) {
            try { WindowsInput.cancelNativeDrag(); } catch (IllegalStateException ignored) {}
        } else {
            target = null;
            discard(previous.path);
            input.blockBoundary(false);
        }
    }

    private void send(int kind, Object value) {
        if (channel != null) channel.dragMessage(kind, JSON.toJson(value).getBytes(StandardCharsets.UTF_8));
    }

    private static void stop(TextSharing owner, String id, boolean notify) {
        Thread.ofVirtual().start(() -> owner.files.endDrag(id, notify));
    }

    private void discard(Path path) {
        if (path == null) return;
        Thread.ofVirtual().start(() -> {
            try {
                Path root = cache.toRealPath(), folder = path.getParent();
                if (folder.toRealPath().getParent().equals(root) && folder.getFileName().toString().matches("drag-[0-9]+")) {
                    Files.deleteIfExists(path);
                    Files.deleteIfExists(folder);
                }
            } catch (IOException ignored) {}
        });
    }

    private static Rectangle bounds() {
        Rectangle result = new Rectangle();
        for (var device : GraphicsEnvironment.getLocalGraphicsEnvironment().getScreenDevices())
            result = result.union(device.getDefaultConfiguration().getBounds());
        return result;
    }

    private Point screenPoint(Point point) {
        return new Point(edge.getX() + point.x, edge.getY() + point.y);
    }

    private static int normalized(int y) {
        Rectangle screen = bounds();
        return (int) Math.max(0, Math.min(10000, (long) (y - screen.y) * 10000 / Math.max(1, screen.height - 1)));
    }

    @Override public void close() {
        closed = true;
        timer.stop();
        bind(null);
        edge.dispose();
        dragHost.dispose();
    }
}
