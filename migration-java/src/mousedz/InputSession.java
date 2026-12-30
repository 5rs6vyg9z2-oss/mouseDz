package mousedz;

import java.io.IOException;
import java.util.ArrayDeque;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.function.Consumer;

final class InputSession implements AutoCloseable {
    private static final InputPacket HEARTBEAT = new InputPacket(0, 0, 0, 0);
    private final ControlChannel channel;
    private final Consumer<InputPacket> received;
    private final Runnable closed;
    private final ArrayDeque<InputPacket> queue = new ArrayDeque<>(256);
    private final AtomicBoolean stopped = new AtomicBoolean();

    InputSession(ControlChannel channel, Consumer<InputPacket> received, Runnable closed) {
        this.channel = channel;
        this.received = received;
        this.closed = closed;
    }

    void start() {
        Thread.ofVirtual().start(() -> {
            try {
                while (!stopped.get()) received.accept(channel.receive());
            } catch (IOException | RuntimeException failure) {
                close();
            }
        });
        Thread.ofVirtual().start(() -> {
            try {
                while (!stopped.get()) {
                    InputPacket packet;
                    synchronized (queue) {
                        if (queue.isEmpty() && !stopped.get()) queue.wait(1000);
                        packet = queue.pollFirst();
                    }
                    if (!stopped.get()) channel.send(packet == null ? HEARTBEAT : packet);
                }
            } catch (IOException | InterruptedException failure) {
                close();
            }
        });
    }

    void send(InputPacket packet) {
        synchronized (queue) {
            if (stopped.get()) return;
            if (packet.type() == 6) queue.clear();
            if (queue.size() < 256) {
                queue.addLast(packet);
                queue.notifyAll();
                return;
            }
        }
        Thread.ofVirtual().start(this::close);
    }

    @Override public void close() {
        if (!stopped.compareAndSet(false, true)) return;
        synchronized (queue) {
            queue.clear();
            queue.notifyAll();
        }
        try { channel.close(); } catch (IOException ignored) {} finally { closed.run(); }
    }
}
