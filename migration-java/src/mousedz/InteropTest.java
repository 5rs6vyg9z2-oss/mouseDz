package mousedz;

import java.net.InetAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.KeyStore;
import java.security.MessageDigest;
import java.util.HexFormat;
import java.util.List;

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
        if (args[0].equals("init")) return;
        String pin = Invite.parse(Files.readString(fixture.resolve("csharp.invite"))).orElseThrow().fingerprint();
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

    private static void exchange(Socket transport, KeyStore identity, char[] password, String pin,
                                 boolean receiver) throws Exception {
        var movement = new InputPacket(1, -300, 825, 0);
        var wheel = new InputPacket(3, -120, 1, 0);
        try (var channel = ControlChannel.open(transport, identity, password, pin, receiver)) {
            if (receiver) {
                expect(channel.receive(), movement);
                channel.send(wheel);
            } else {
                channel.send(movement);
                InputPacket response;
                do { response = channel.receive(); } while (response.type() == 0);
                expect(response, wheel);
                channel.send(new InputPacket(6, 0, 0, 0));
            }
        }
        System.out.println("PASS Java " + (receiver ? "recebe" : "controla"));
    }

    private static void expect(InputPacket actual, InputPacket expected) {
        if (!actual.equals(expected)) throw new AssertionError("Pacote inesperado: " + actual);
    }
}
