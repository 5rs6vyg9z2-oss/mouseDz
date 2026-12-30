package mousedz;

import java.io.IOException;

import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.KeyStore;
import java.security.MessageDigest;
import java.util.HexFormat;
import java.util.List;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.TimeUnit;

public final class InteropTest {
    private InteropTest() {}

    public static void main(String[] args) throws Exception {
        Path fixture = Path.of(args[1]);
        char[] password = "changeit".toCharArray();
        KeyStore identity = KeyStore.getInstance(fixture.resolve("java.pfx").toFile(), password);
        var certificate = identity.getCertificate("interop");
        String ownPin = HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(certificate.getEncoded()));
        Files.writeString(fixture.resolve("java.invite"), new Invite("PC Java de teste",
                List.of("127.0.0.1"), ownPin).encode());
        String pin = Invite.parse(Files.readString(fixture.resolve("csharp.invite"))).orElseThrow().fingerprint();
        if (args[0].equals("init")) {
            var migrated = DesktopIdentity.load(fixture.resolve("java-profile"), fixture.resolve("csharp.dpapi"));
            if (!migrated.fingerprint().equals(pin)) throw new AssertionError("Identidade migrada divergente.");
            String alias = migrated.keys().aliases().nextElement();
            if (migrated.keys().getKey(alias, migrated.password()) == null)
                throw new AssertionError("Chave migrada ausente.");
            System.out.println("PASS perfil C# protegido por DPAPI");
            return;
        }
        if (args[0].equals("share")) {
            int port = Integer.parseInt(Files.readString(fixture.resolve("port")).strip());
            testSharing(new DesktopIdentity(identity, password, ownPin), pin, port);
            return;
        }
        if (args[0].equals("file")) {
            int port = Integer.parseInt(Files.readString(fixture.resolve("port")).strip());
            testFiles(new DesktopIdentity(identity, password, ownPin), pin, port, fixture);
            return;
        }
        if (args[0].equals("drag")) {
            int port = Integer.parseInt(Files.readString(fixture.resolve("port")).strip());
            testDrag(new DesktopIdentity(identity, password, ownPin), pin, port, fixture);
            return;
        }
        if (args[0].equals("discover")) {
            int port = Integer.parseInt(Files.readString(fixture.resolve("port")).strip());
            String address = PeerDiscovery.find(pin, () -> false, List.of(new InetSocketAddress("127.0.0.1", port)));
            if (!"127.0.0.1".equals(address)) throw new AssertionError("Descoberta C# não respondeu.");
            Files.createFile(fixture.resolve("discover-done"));
            System.out.println("PASS descoberta Java - C#");
            return;
        }
        boolean receiver = args[0].equals("listen");

        if (receiver) {
            try (var server = new ServerSocket(0, 1, InetAddress.getLoopbackAddress())) {
                server.setSoTimeout(15_000);
                Files.writeString(fixture.resolve("port"), Integer.toString(server.getLocalPort()));
                exchange(server.accept(), identity, password, pin, true);
            }
        } else {
            int port = Integer.parseInt(Files.readString(fixture.resolve("port")).strip());
            try (var transport = new Socket("127.0.0.1", port)) {
                exchange(transport, identity, password, pin, false);
            }
        }
    }

    private static void testDrag(DesktopIdentity identity, String pin, int port, Path fixture) throws Exception {
        Path target = fixture.resolve("drag-target.bin");
        var finished = new CompletableFuture<Void>();
        var staged = new java.util.concurrent.atomic.AtomicReference<String>();
        try (var channel = new TextSharing(false, true, text -> {}, offer -> {
            if (!offer.Drag()) return CompletableFuture.completedFuture(null);
            return CompletableFuture.completedFuture(target);
        }, status -> {}, () -> finished.complete(null))) {
            channel.enableDrag(new TextSharing.DragEvents() {
                @Override public void ready(TextSharing owner, String id) {}
                @Override public void staged(TextSharing owner, SharingFiles.Offer file, Path path) {
                    try {
                        if (Files.mismatch(path, fixture.resolve("drag-source.bin")) != -1)
                            throw new AssertionError("Arquivo preparado divergente.");
                        staged.set(file.Id());
                        owner.dragMessage(4, SharingFiles.wireId(file.Id()));
                    } catch (IOException failure) { finished.completeExceptionally(failure); }
                }
                @Override public void canceled(TextSharing owner, String id) {
                    finished.completeExceptionally(new AssertionError("Arraste cancelado."));
                }
                @Override public void remote(TextSharing owner, int kind, byte[] data) {
                    if (kind != 9 || staged.get() == null) {
                        finished.completeExceptionally(new AssertionError("Pedido de arraste inesperado."));
                        return;
                    }
                    String id = staged.get();
                    owner.dragMessage(11, SharingFiles.wireId(id));
                    owner.dragMessage(12, SharingFiles.wireId(id));
                    owner.dragMessage(10, ("{\"Id\":\"" + id + "\",\"Copied\":true}")
                            .getBytes(java.nio.charset.StandardCharsets.UTF_8));
                }
            });
            channel.start(identity, pin, "127.0.0.1", false, port);
            finished.get(15, TimeUnit.SECONDS);
            if (staged.get() == null) throw new AssertionError("Preparação não confirmada.");
        }
        System.out.println("PASS protocolo de arraste Java - C#");
    }

    private static void testFiles(DesktopIdentity identity, String peerPin, int port, Path fixture) throws Exception {
        Path source = fixture.resolve("java-source.bin");
        Path received = fixture.resolve("java-received.bin");
        byte[] data = new byte[172317];
        new java.util.Random(421).nextBytes(data);
        Files.write(source, data);
        var receivedComplete = new CompletableFuture<Void>();
        try (var sharing = new TextSharing(false, true, text -> {}, offer -> CompletableFuture.completedFuture(received),
                status -> { if (status.startsWith("Arquivo recebido: ")) receivedComplete.complete(null); }, () -> {})) {
            sharing.start(identity, peerPin, "127.0.0.1", false, port);
            long deadline = System.nanoTime() + TimeUnit.SECONDS.toNanos(8);
            while (!sharing.files.canSend() && System.nanoTime() < deadline) Thread.sleep(25);
            if (!sharing.files.canSend()) throw new AssertionError("Permissão de arquivo não negociada.");
            sharing.files.sendFile(source);
            receivedComplete.get(12, TimeUnit.SECONDS);
            if (Files.mismatch(source, fixture.resolve("csharp-received.bin")) != -1
                    || Files.mismatch(received, fixture.resolve("csharp-source.bin")) != -1)
                throw new AssertionError("Arquivos recebidos divergentes.");
        }
        System.out.println("PASS arquivos Java - C#");
    }

    private static void testSharing(DesktopIdentity identity, String peerPin, int port) throws Exception {
        var received = new CompletableFuture<String>();
        try (var sharing = new TextSharing(true, received::complete, () -> {})) {
            sharing.start(identity, peerPin, "127.0.0.1", false, port);
            long deadline = System.nanoTime() + TimeUnit.SECONDS.toNanos(8);
            while (!sharing.ready() && System.nanoTime() < deadline) Thread.sleep(25);
            if (!sharing.ready()) throw new AssertionError("Permissão para texto não negociada.");
            sharing.send("Java → C#");
            if (!received.get(5, TimeUnit.SECONDS).equals("C# → Java"))
                throw new AssertionError("Texto recebido divergente.");
            sharing.send("confirmado");
            Thread.sleep(300);
        }
        System.out.println("PASS texto Java ↔ C#");
    }

    private static void exchange(Socket transport, KeyStore identity, char[] password, String pin,
                                 boolean receiver) throws Exception {
        var movement = new InputPacket(1, -300, 825, 0);
        var wheel = new InputPacket(3, -120, 1, 0);
        var keyDown = new InputPacket(4, 65, 1, 0);
        var keyUp = new InputPacket(4, 65, 0, 0);
        try (var channel = ControlChannel.open(transport, identity, password, pin, receiver)) {
            if (receiver) {
                expect(nextInput(channel), movement);
                expect(nextInput(channel), keyDown);
                channel.send(wheel);
                channel.send(keyUp);
            } else {
                channel.send(movement);
                channel.send(keyDown);
                expect(nextInput(channel), wheel);
                expect(nextInput(channel), keyUp);
                channel.send(new InputPacket(6, 0, 0, 0));
            }
        }
        System.out.println("PASS Java " + (receiver ? "recebe" : "controla"));
    }

    private static InputPacket nextInput(ControlChannel channel) throws IOException {
        InputPacket response;
        do { response = channel.receive(); } while (response.type() == 0);
        return response;
    }

    private static void expect(InputPacket actual, InputPacket expected) {
        if (!actual.equals(expected)) throw new AssertionError("Pacote inesperado: " + actual);
    }
}
