package mousedz;

import java.io.*;
import java.net.Socket;
import java.security.cert.CertificateException;
import java.util.List;

public final class LocalChecks {
    private static void check(boolean ok) {
        if (!ok) throw new AssertionError();
    }

    private static void roundTrip(InputPacket packet) throws IOException {
        var bytes = new ByteArrayOutputStream();
        packet.write(new DataOutputStream(bytes));
        check(bytes.size() == 13);
        check(packet.equals(InputPacket.read(new DataInputStream(new ByteArrayInputStream(bytes.toByteArray())))));
    }

    public static void main(String[] args) throws Exception {
        String pin = "AB".repeat(32);
        var invite = new Invite("PC sintético", List.of("127.0.0.1"), pin);
        check(Invite.parse(invite.encode()).orElseThrow().equals(invite));
        for (String bad : List.of("", "mouseDz://!", "x".repeat(8193))) check(Invite.parse(bad).isEmpty());
        for (String name : List.of("arquivo.txt", "NUL", "a/b", "fim.", "x:y")) {
            var offer = new SharingFiles.Offer("0".repeat(32), name, 1, pin, false);
            check(offer.valid() == name.equals("arquivo.txt"));
        }
        check(!new SharingFiles.Offer("0".repeat(32), "x", SharingFiles.MAX_FILE+1, pin, false).valid());
        for (int height : new int[]{720, 864, 1080, 1440, 2160}) {
            for (int y = 0; y < height; y++) {
                int normalized = y * 10000 / (height - 1);
                check(Math.abs(normalized * (height - 1) / 10000 - y) <= 1);
                for (int side = 0; side <= 1; side++)
                    roundTrip(new InputPacket(5, side, normalized, 1));
            }
        }
        for (int n=0; n<13; n++) {
            try {
                InputPacket.read(new DataInputStream(new ByteArrayInputStream(new byte[n])));
                throw new AssertionError();
            } catch (EOFException expected) {}
        }
        for (var bad : List.of(new InputPacket(5, 1, 10001, 1), new InputPacket(1, 32768, 0, 0),
                new InputPacket(99, 0, 0, 0))) {
            try { roundTrip(bad); throw new AssertionError(); }
            catch (IOException expected) {}
        }
        System.out.println("PASS invite, offers, coordinates, packet boundaries");
        var replies = new java.util.concurrent.LinkedBlockingQueue<Integer>();
        var choice = new java.util.concurrent.CompletableFuture<java.nio.file.Path>();
        var prompts = new java.util.concurrent.atomic.AtomicInteger();
        var offer = new SharingFiles.Offer("1".repeat(32), "fixture.bin", 0, pin, false);
        byte[] frame = new com.google.gson.Gson().toJson(offer).getBytes(java.nio.charset.StandardCharsets.UTF_8);
        try (var files = new SharingFiles((kind, data) -> replies.add(kind),
                request -> { prompts.incrementAndGet(); return choice; }, status -> {})) {
            check(!files.allowed() && !files.canSend());
            files.receive(3, frame);
            check(prompts.get() == 0 && replies.remove() == 8);
            files.allow(true);
            files.receive(3, frame);
            check(prompts.get() == 1 && files.busy());
            files.allow(false);
            check(!files.busy() && replies.remove() == 8);
            choice.complete(null);
            files.peerAllows(true);
            check(files.canSend() && !files.allowed());
            files.peerAllows(false);
            check(!files.canSend());
        }
        var ends = new java.util.concurrent.atomic.AtomicInteger();
        try (var text = new TextSharing(true, value -> { throw new AssertionError(); }, ends::incrementAndGet)) {
            check(!text.ready());
            text.allow(false);
            text.send("fixture");
            check(!text.ready());
            text.close();
        }
        check(ends.get() == 1);
        System.out.println("PASS file permissions, pending cancellation, text without negotiation");
        for (String invalid : List.of("zz", "00")) {
            try (var socket = new Socket()) {
                try {
                    ControlChannel.open(socket, null, new char[0], invalid, false);
                    throw new AssertionError();
                } catch (IllegalArgumentException | CertificateException expected) {
                    if (!socket.isClosed()) throw new AssertionError("Transport left open after invalid pin");
                }
            }
        }
        System.out.println("PASS invalid pin closes transport");
    }
}
