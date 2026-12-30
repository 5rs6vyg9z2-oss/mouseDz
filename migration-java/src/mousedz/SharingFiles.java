package mousedz;

import com.google.gson.Gson;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Arrays;
import java.util.HexFormat;
import java.util.Locale;
import java.util.UUID;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.TimeUnit;
import java.util.function.Consumer;
import java.util.function.BiConsumer;
import java.util.function.Function;

final class SharingFiles implements AutoCloseable {
    static final int CHUNK = 32768;
    static final long MAX_FILE = 1024L * 1024 * 1024;
    private static final Gson JSON = new Gson();
    private static final HexFormat HEX = HexFormat.of();
    private final FrameWriter send;
    private final Function<Offer, CompletableFuture<Path>> choose;
    private final Consumer<String> status;
    private volatile boolean allowed, peerAllowed, closed;
    private volatile Incoming incoming;
    private volatile Offer pending;
    private volatile Outgoing outgoing;
    private volatile Consumer<String> dragReady = id -> {};
    private volatile BiConsumer<Offer, Path> dragStaged = (offer, path) -> {};
    private volatile Consumer<String> dragCanceled = id -> {};
    private volatile String sentDrag;
    private volatile boolean dragEnabled;

    record Offer(String Id, String Name, long Size, String Digest, boolean Drag) {
        boolean valid() {
            return Id != null && Id.matches("[0-9a-fA-F]{32}") && safeName(Name)
                    && Size >= 0 && Size <= MAX_FILE && Digest != null && Digest.matches("[0-9a-fA-F]{64}");
        }
    }

    interface FrameWriter { void send(int type, byte[] data) throws IOException; }

    SharingFiles(FrameWriter send, Function<Offer, CompletableFuture<Path>> choose, Consumer<String> status) {
        this.send = send;
        this.choose = choose;
        this.status = status;
    }

    synchronized void allow(boolean value) {
        allowed = value;
        if (!value) cancelIncoming();
    }
    void peerAllows(boolean value) { peerAllowed = value; }
    boolean allowed() { return allowed; }
    boolean canSend() { return peerAllowed && !closed && outgoing == null; }
    boolean busy() { return incoming != null || outgoing != null || pending != null; }

    void dragHandlers(Consumer<String> ready, BiConsumer<Offer, Path> staged, Consumer<String> canceled) {
        dragReady = ready;
        dragStaged = staged;
        dragCanceled = canceled;
        dragEnabled = true;
    }

    synchronized void sendFile(Path path) {
        sendFile(path, false);
    }

    synchronized String sendFile(Path path, boolean drag) {
        if (!canSend() || (drag && (!dragEnabled || sentDrag != null))) return null;
        var transfer = new Outgoing(UUID.randomUUID().toString().replace("-", ""), drag);
        outgoing = transfer;
        if (drag) sentDrag = transfer.id;
        Thread.ofVirtual().start(() -> upload(path, transfer));
        return transfer.id;
    }

    void receive(int type, byte[] data) throws IOException {
        if (type == 3) {
            Offer offer = JSON.fromJson(new String(data, StandardCharsets.UTF_8), Offer.class);
            if (offer == null || !offer.valid()) throw new IOException("Oferta de arquivo inválida.");
            synchronized (this) {
                if (!allowed || closed || (offer.Drag && !dragEnabled) || pending != null || incoming != null) {
                    signal(8, offer.Id);
                    return;
                }
                pending = offer;
            }
            choose.apply(offer).whenComplete((path, error) -> Thread.ofVirtual().start(() -> accept(offer, path)));
            return;
        }
        String id = fileId(data);
        synchronized (this) {
            if (outgoing != null && outgoing.id.equalsIgnoreCase(id)) {
                if (type == 4 && outgoing.accepted.complete(true)) return;
                if (type == 7 && outgoing.allSent) outgoing.finished.complete(true);
                if (type == 8) outgoing.cancel();
            }
            if (type == 4 && id.equalsIgnoreCase(sentDrag)) dragReady.accept(id);
            if (type == 8 && dragEnabled) {
                if (id.equalsIgnoreCase(sentDrag)) sentDrag = null;
                dragCanceled.accept(id);
            }
            if (type == 8 && pending != null && pending.Id.equalsIgnoreCase(id)) pending = null;
            if (incoming == null || !incoming.offer.Id.equalsIgnoreCase(id)) return;
            try {
                switch (type) {
                    case 5 -> incoming.write(data);
                    case 6 -> {
                        Offer completed = incoming.offer;
                        Path saved = incoming.finish();
                        incoming.close();
                        incoming = null;
                        signal(7, id);
                        if (completed.Drag) dragStaged.accept(completed, saved);
                        else status.accept("Arquivo recebido: " + saved.getFileName());
                    }
                    case 8 -> { incoming.close(); incoming = null; status.accept("Transferência cancelada."); }
                    default -> { }
                }
            } catch (IOException failure) {
                cancelIncoming();
                status.accept("Arquivo descartado: " + failure.getMessage());
            }
        }
    }

    private synchronized void accept(Offer offer, Path path) {
        if (pending != offer || closed) return;
        pending = null;
        if (path != null && allowed) {
            try {
                incoming = new Incoming(offer, path);
                signal(4, offer.Id);
                status.accept("Recebendo " + offer.Name + "…");
                return;
            } catch (IOException failure) {
                if (incoming != null) { incoming.close(); incoming = null; }
                status.accept("Não foi possível receber: " + failure.getMessage());
            }
        }
        signal(8, offer.Id);
    }

    private void upload(Path path, Outgoing transfer) {
        try {
            String name = path.getFileName().toString();
            if (!safeName(name) || !Files.isRegularFile(path)) throw new IOException("Arquivo inválido.");
            try (var source = java.nio.channels.FileChannel.open(path)) {
                long size = source.size();
                if (size > MAX_FILE) throw new IOException("Limite por arquivo: 1 GB.");
                var buffer = ByteBuffer.allocate(CHUNK);
                var hash = hash();
                long hashed = 0;
                while (source.read(buffer) > 0) {
                    transfer.check();
                    hashed += buffer.position();
                    if (hashed > size) throw new IOException("O arquivo mudou durante a leitura.");
                    hash.update(buffer.flip());
                    buffer.clear();
                }
                if (hashed != size) throw new IOException("O arquivo mudou durante a leitura.");
                var offer = new Offer(transfer.id, name, size, HEX.formatHex(hash.digest()), transfer.drag);
                send.send(3, JSON.toJson(offer).getBytes(StandardCharsets.UTF_8));
                status.accept("Aguardando aceitação de " + name + "…");
                if (!transfer.accepted.get(120, TimeUnit.SECONDS)) throw new IOException("Envio recusado.");
                source.position(0);
                long offset = 0, start = System.nanoTime(), lastReport = start;
                byte[] id = wireId(transfer.id);
                while (source.read(buffer) > 0) {
                    transfer.check();
                    int count = buffer.position();
                    if (offset + count > size) throw new IOException("O arquivo mudou durante o envio.");
                    byte[] frame = ByteBuffer.allocate(24 + count).order(ByteOrder.LITTLE_ENDIAN)
                            .put(id).putLong(offset).put(buffer.flip()).array();
                    send.send(5, frame);
                    offset += count;
                    buffer.clear();
                    long now = System.nanoTime();
                    if (now - lastReport >= 250_000_000) {
                        status.accept("Enviando " + name + " · " + (100 * offset / Math.max(1, size)) + "%");
                        lastReport = now;
                    }
                    long delay = start + offset * 1_000_000_000L / (8 * 1024 * 1024) - now;
                    if (delay > 0) TimeUnit.NANOSECONDS.sleep(delay);
                }
                transfer.check();
                if (offset != size) throw new IOException("O arquivo mudou durante o envio.");
                transfer.allSent = true;
                send.send(6, id);
                if (!transfer.finished.get(120, TimeUnit.SECONDS)) throw new IOException("Recebimento não confirmado.");
                status.accept("Arquivo enviado: " + name);
            }
        } catch (Exception failure) {
            signal(8, transfer.id);
            if (transfer.drag) {
                sentDrag = null;
                dragCanceled.accept(transfer.id);
            }
            status.accept("Envio interrompido: " + failure.getMessage());
        } finally {
            synchronized (this) { if (outgoing == transfer) outgoing = null; }
        }
    }

    synchronized void cancel() {
        if (outgoing != null) {
            outgoing.cancel();
            signal(8, outgoing.id);
        }
        cancelIncoming();
    }

    synchronized void endDrag(String id, boolean cancel) {
        if (id.equalsIgnoreCase(sentDrag)) sentDrag = null;
        if (!cancel) return;
        if (outgoing != null && outgoing.id.equalsIgnoreCase(id)) outgoing.cancel();
        if ((pending != null && pending.Id.equalsIgnoreCase(id))
                || (incoming != null && incoming.offer.Id.equalsIgnoreCase(id))) cancelIncoming();
        else signal(8, id);
    }

    private void cancelIncoming() {
        if (pending != null) { signal(8, pending.Id); pending = null; }
        if (incoming != null) { signal(8, incoming.offer.Id); incoming.close(); incoming = null; }
    }

    private void signal(int kind, String id) {
        try { send.send(kind, wireId(id)); } catch (IOException ignored) {}
    }

    @Override public synchronized void close() {
        closed = true;
        if (outgoing != null) outgoing.cancel();
        if (incoming != null) { incoming.close(); incoming = null; }
        pending = null;
    }

    static byte[] wireId(String id) {
        byte[] bytes = HEX.parseHex(id);
        swapGuid(bytes);
        return bytes;
    }

    static String fileId(byte[] data) {
        byte[] bytes = Arrays.copyOf(data, 16);
        swapGuid(bytes);
        return HEX.formatHex(bytes);
    }

    private static void swapGuid(byte[] bytes) {
        swap(bytes, 0, 3);
        swap(bytes, 1, 2);
        swap(bytes, 4, 5);
        swap(bytes, 6, 7);
    }

    private static void swap(byte[] bytes, int a, int b) {
        byte value = bytes[a];
        bytes[a] = bytes[b];
        bytes[b] = value;
    }

    private static boolean safeName(String name) {
        if (name == null || name.isBlank() || name.length() > 180 || name.endsWith(".") || name.endsWith(" ")
                || name.chars().anyMatch(c -> c < 32 || "<>:\"/\\|?*".indexOf(c) >= 0)) return false;
        String stem = name.split("\\.", 2)[0].stripTrailing().toUpperCase(Locale.ROOT);
        return !stem.matches("CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]");
    }

    private static MessageDigest hash() {
        try { return MessageDigest.getInstance("SHA-256"); }
        catch (NoSuchAlgorithmException impossible) { throw new IllegalStateException(impossible); }
    }

    private static final class Outgoing {
        final String id;
        final boolean drag;
        final CompletableFuture<Boolean> accepted = new CompletableFuture<>(), finished = new CompletableFuture<>();
        volatile boolean canceled, allSent;
        Outgoing(String id, boolean drag) { this.id = id; this.drag = drag; }
        void cancel() { canceled = true; accepted.complete(false); finished.complete(false); }
        void check() throws IOException { if (canceled) throw new IOException("Transferência cancelada."); }
    }

    private static final class Incoming {
        final Offer offer;
        final Path destination, temporary;
        final OutputStream output;
        final MessageDigest hash = hash();
        long position;

        Incoming(Offer offer, Path path) throws IOException {
            this.offer = offer;
            destination = path.toAbsolutePath();
            if (!safeName(destination.getFileName().toString())) throw new IOException("Nome de destino inválido.");
            temporary = Files.createTempFile(destination.getParent(), ".mousedz-", ".part");
            try { output = Files.newOutputStream(temporary); }
            catch (IOException failure) { Files.deleteIfExists(temporary); throw failure; }
        }

        void write(byte[] data) throws IOException {
            long offset = ByteBuffer.wrap(data).order(ByteOrder.LITTLE_ENDIAN).getLong(16);
            int count = data.length - 24;
            if (offset != position || position + count > offer.Size) throw new IOException("Sequência de arquivo inválida.");
            output.write(data, 24, count);
            hash.update(data, 24, count);
            position += count;
        }

        Path finish() throws IOException {
            if (position != offer.Size || !HEX.formatHex(hash.digest()).equalsIgnoreCase(offer.Digest))
                throw new IOException("O arquivo não passou na verificação de integridade.");
            output.close();
            String fullName = destination.getFileName().toString();
            int dot = fullName.lastIndexOf('.');
            String base = dot > 0 ? fullName.substring(0, dot) : fullName;
            String suffix = dot > 0 ? fullName.substring(dot) : "";
            for (int i = 0; i < 1000; i++) {
                Path candidate = i == 0 ? destination : destination.resolveSibling(base + " (" + i + ")" + suffix);
                try { return Files.move(temporary, candidate); }
                catch (java.nio.file.FileAlreadyExistsException occupied) { /* Try a free name. */ }
            }
            throw new IOException("Não foi possível escolher um nome livre.");
        }

        void close() {
            try { output.close(); } catch (IOException ignored) {}
            try { Files.deleteIfExists(temporary); } catch (IOException ignored) {}
        }
    }
}
