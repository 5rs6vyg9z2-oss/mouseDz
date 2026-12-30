package mousedz;

import java.io.IOException;
import java.io.DataOutputStream;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.function.Consumer;
import java.util.function.Function;
import java.nio.file.Path;

final class TextSharing implements AutoCloseable {
    static final int MAX_TEXT = 1024 * 1024;
    private static final int PORT = 48766;
    private static final byte[] EMPTY = new byte[0];
    private final AtomicBoolean closed = new AtomicBoolean();
    private final ArrayBlockingQueue<Frame> queue = new ArrayBlockingQueue<>(32);
    private volatile Socket transport;
    private volatile ServerSocket listener;
    private volatile boolean allowed, peerAllowed, negotiated;
    private final Consumer<String> received;
    private final Runnable ended;
    final SharingFiles files;
    private volatile DataOutputStream output;

    private record Frame(int kind, byte[] data) {}

    TextSharing(boolean allowed, Consumer<String> received, Runnable ended) {
        this(allowed, false, received, offer -> CompletableFuture.completedFuture(null), text -> {}, ended);
    }

    TextSharing(boolean allowed, boolean allowFiles, Consumer<String> received,
                Function<SharingFiles.Offer, CompletableFuture<Path>> choose, Consumer<String> status, Runnable ended) {
        this.allowed = allowed;
        this.received = received;
        this.ended = ended;
        files = new SharingFiles(this::write, choose, status);
        files.allow(allowFiles);
    }

    void start(DesktopIdentity identity, String pin, String address, boolean receiver) {
        start(identity, pin, address, receiver, PORT);
    }

    void start(DesktopIdentity identity, String pin, String address, boolean receiver, int port) {
        Thread.ofVirtual().start(() -> open(identity, pin, address, receiver, port));
    }

    void allow(boolean allowed) {
        this.allowed = allowed;
        offer(capabilities());
    }

    void allowFiles(boolean allow) {
        files.allow(allow);
        offer(capabilities());
    }

    boolean ready() { return !closed.get() && allowed && negotiated && peerAllowed; }

    void send(String text) {
        if (!ready() || text.length() > MAX_TEXT) return;
        byte[] bytes = text.getBytes(StandardCharsets.UTF_8);
        if (bytes.length <= MAX_TEXT) offer(new Frame(2, bytes));
    }

    private Frame capabilities() {
        return new Frame(1, new byte[] {(byte) (allowed ? 1 : 0), (byte) (files.allowed() ? 1 : 0)});
    }

    private void offer(Frame frame) {
        if (!closed.get() && !queue.offer(frame)) Thread.ofVirtual().start(this::close);
    }

    private void open(DesktopIdentity identity, String pin, String address, boolean receiver, int port) {
        try {
            Socket socket;
            if (receiver) {
                var server = new ServerSocket(port);
                listener = server;
                if (closed.get()) { server.close(); return; }
                socket = server.accept();
                transport = socket;
            } else {
                socket = new Socket();
                transport = socket;
                if (!closed.get()) socket.connect(new InetSocketAddress(address, port), 2500);
            }
            if (closed.get()) { socket.close(); return; }
            try (var channel = ControlChannel.open(socket, identity.keys(), identity.password(), pin, receiver)) {
                var input = channel.sharedInput();
                output = channel.sharedOutput();
                offer(capabilities());
                Thread.ofVirtual().start(() -> {
                    try {
                        while (!closed.get()) {
                            Frame frame = queue.poll(1, TimeUnit.SECONDS);
                            if (frame == null) frame = new Frame(0, EMPTY);
                            if (frame.kind() == 2 && !ready()) continue;
                            write(frame.kind(), frame.data());
                        }
                    } catch (IOException | InterruptedException failure) { close(); }
                });
                while (!closed.get()) {
                    int kind = input.readUnsignedByte();
                    int length = Integer.reverseBytes(input.readInt());
                    if (!validFrame(kind, length))
                        throw new IOException("Mensagem de compartilhamento inválida.");
                    byte[] data = new byte[length];
                    input.readFully(data);
                    if (kind == 1) {
                        if (data[0] < 0 || data[0] > 1 || data[1] < 0 || data[1] > 1)
                            throw new IOException("Opções remotas inválidas.");
                        peerAllowed = data[0] == 1;
                        files.peerAllows(data[1] == 1);
                        negotiated = true;
                    } else if (kind == 2 && ready()) {
                        received.accept(StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(data)).toString());
                    } else if (kind >= 3) {
                        files.receive(kind, data);
                    }
                }
            }
        } catch (Exception ignored) {
            // The next attempt uses the authenticated control peer again.
        } finally { close(); }
    }

    private static boolean validFrame(int kind, int length) {
        if (length < 0) return false;
        return switch (kind) {
            case 0 -> length == 0;
            case 1 -> length == 2;
            case 2 -> length <= MAX_TEXT;
            case 3 -> length <= 4096;
            case 4, 6, 7, 8 -> length == 16;
            case 5 -> length > 24 && length <= 24 + SharingFiles.CHUNK;
            default -> false;
        };
    }

    private void write(int kind, byte[] data) throws IOException {
        var stream = output;
        if (stream == null || closed.get()) throw new IOException("Canal de compartilhamento indisponível.");
        synchronized (stream) {
            stream.writeByte(kind);
            stream.writeInt(Integer.reverseBytes(data.length));
            stream.write(data);
            stream.flush();
        }
    }

    @Override public void close() {
        if (!closed.compareAndSet(false, true)) return;
        if (listener != null) try { listener.close(); } catch (IOException ignored) {}
        if (transport != null) try { transport.close(); } catch (IOException ignored) {}
        files.close();
        queue.clear();
        ended.run();
    }
}
