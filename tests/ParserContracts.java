package mousedz;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.*;

public final class ParserContracts {
    static void verify(int id) throws Exception {
        if (id < 7) {
            // Independent little-endian wire examples for all packet kinds.
            int[][] fields = {{0,0,0},{-2,3,0},{1,1,0},{120,0,0},{65,1,0},{1,10000,1},{0,0,0}};
            int[] v = fields[id];
            byte[] frame = java.nio.ByteBuffer.allocate(13).order(java.nio.ByteOrder.LITTLE_ENDIAN)
                    .put((byte)id).putInt(v[0]).putInt(v[1]).putInt(v[2]).array();
            var actual = InputPacket.read(new DataInputStream(new ByteArrayInputStream(frame)));
            if (!actual.equals(new InputPacket(id,v[0],v[1],v[2]))) throw new AssertionError(id);
        } else {
            var peer = new Invite("Fixture", List.of("127.0.0.1"), "CD".repeat(32));
            String encoded = peer.encode();
            String sample = switch(id) {
                case 7 -> encoded;
                case 8 -> java.net.URLEncoder.encode(encoded, StandardCharsets.UTF_8);
                case 9 -> encoded.substring(0,24) + "\n" + encoded.substring(24);
                case 10 -> "";
                case 11 -> "mouseDz://!";
                case 12 -> "x".repeat(8193);
                default -> throw new IllegalArgumentException();
            };
            if (!Invite.parse(sample).equals(id < 10 ? Optional.of(peer) : Optional.empty()))
                throw new AssertionError(id);
        }
        System.out.println("PASS contract " + id);
    }

    public static void main(String[] args) throws Exception {
        for(int id=0;id<13;id++) verify(id);
        var peer = new Invite("\u083e", List.of("127.0.0.1"), "AB".repeat(32));
        String encoded = peer.encode();
        if (!encoded.contains("+")
                || !Invite.parse(encoded).equals(Optional.of(peer))
                || !Invite.parse(encoded.replace("+", "%2B")).equals(Optional.of(peer))
                || Invite.parse(encoded + "%zz").isPresent()) throw new AssertionError("Convite com '+' ou escape inválido");
        System.out.println("PASS escapes e sinal de mais no convite");
    }
}
