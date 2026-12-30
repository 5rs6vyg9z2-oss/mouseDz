package mousedz;

import java.io.IOException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.NetworkInterface;
import java.net.SocketException;
import java.net.SocketTimeoutException;
import java.nio.charset.StandardCharsets;
import java.util.Collections;
import java.util.LinkedHashSet;
import java.util.UUID;
import java.util.function.BooleanSupplier;

final class PeerDiscovery implements AutoCloseable {
    static final int PORT = 48767;
    private final DatagramSocket socket;
    private final String pin;

    PeerDiscovery(String pin) throws SocketException {
        this.pin = pin;
        socket = new DatagramSocket(PORT);
        Thread.ofVirtual().start(this::listen);
    }

    private void listen() {
        long last = 0;
        byte[] buffer = new byte[257];
        while (!socket.isClosed()) {
            try {
                var packet = new DatagramPacket(buffer, buffer.length);
                socket.receive(packet);
                if (packet.getLength() > 256) continue;
                String[] fields = text(packet).split("\\|", -1);
                if (fields.length != 3 || !fields[0].equals("mouseDz.find1")
                        || !fields[1].matches("[0-9a-fA-F]{32}") || !fields[2].equals(pin)) continue;
                long now = System.nanoTime();
                if (now - last < 100_000_000) continue;
                last = now;
                byte[] reply = bytes("mouseDz.here1|" + fields[1] + "|" + pin);
                socket.send(new DatagramPacket(reply, reply.length, packet.getSocketAddress()));
            } catch (IOException e) { if (!socket.isClosed()) socket.close(); }
        }
    }

    static String find(String pin, BooleanSupplier canceled) {
        try {
            var targets = new LinkedHashSet<InetAddress>();
            targets.add(InetAddress.getByName("255.255.255.255"));
            for (var adapter : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                if (!adapter.isUp() || adapter.isLoopback()) continue;
                adapter.getInterfaceAddresses().forEach(address -> {
                    if (address.getBroadcast() != null) targets.add(address.getBroadcast());
                });
            }
            return find(pin, canceled, targets.stream().map(address -> new InetSocketAddress(address, PORT)).toList());
        } catch (IOException unavailable) {
            return null;
        }
    }

    static String find(String pin, BooleanSupplier canceled, Iterable<InetSocketAddress> targets) {
        try (var socket = new DatagramSocket()) {
            socket.setBroadcast(true);
            socket.setSoTimeout(120);
            String nonce = UUID.randomUUID().toString().replace("-", "");
            byte[] query = bytes("mouseDz.find1|" + nonce + "|" + pin);
            for (InetSocketAddress target : targets) {
                if (canceled.getAsBoolean()) return null;
                try { socket.send(new DatagramPacket(query, query.length, target)); }
                catch (IOException unavailable) { /* Try the remaining adapters. */ }
            }
            long deadline = System.nanoTime() + 1_200_000_000L;
            String expected = "mouseDz.here1|" + nonce + "|" + pin;
            byte[] buffer = new byte[257];
            while (!canceled.getAsBoolean() && System.nanoTime() < deadline) {
                var reply = new DatagramPacket(buffer, buffer.length);
                try { socket.receive(reply); } catch (SocketTimeoutException timeout) { continue; }
                if (reply.getLength() <= 256 && reply.getAddress() instanceof Inet4Address
                        && !reply.getAddress().isAnyLocalAddress() && expected.equals(text(reply)))
                    return reply.getAddress().getHostAddress();
            }
        } catch (IOException unavailable) { /* The invite still contains direct addresses. */ }
        return null;
    }

    private static String text(DatagramPacket packet) {
        return new String(packet.getData(), packet.getOffset(), packet.getLength(), StandardCharsets.US_ASCII);
    }

    private static byte[] bytes(String text) { return text.getBytes(StandardCharsets.US_ASCII); }
    @Override public void close() { socket.close(); }
}
