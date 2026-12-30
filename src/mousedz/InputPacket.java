package mousedz;

import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.IOException;

public record InputPacket(int type, int a, int b, int c) {
    public static InputPacket read(DataInputStream input) throws IOException {
        var packet = new InputPacket(input.readUnsignedByte(), Integer.reverseBytes(input.readInt()),
                Integer.reverseBytes(input.readInt()), Integer.reverseBytes(input.readInt()));
        packet.validate();
        return packet;
    }

    public void write(DataOutputStream output) throws IOException {
        validate();
        output.writeByte(type);
        output.writeInt(Integer.reverseBytes(a));
        output.writeInt(Integer.reverseBytes(b));
        output.writeInt(Integer.reverseBytes(c));
    }

    private void validate() throws IOException {
        boolean valid = switch (type) {
            case 0, 6 -> a == 0 && b == 0 && c == 0;
            case 1 -> within(a, 32767) && within(b, 32767) && c == 0;
            case 2 -> a >= 1 && a <= 5 && bit(b) && c == 0;
            case 3 -> within(a, 12000) && bit(b) && c == 0;
            case 4 -> a >= 1 && a <= 254 && bit(b) && bit(c);
            case 5 -> bit(a) && b >= 0 && b <= 10000 && c == 1;
            default -> false;
        };
        if (!valid) throw new IOException("Mensagem de entrada inválida.");
    }

    private static boolean within(int value, int maximum) {
        return value >= -maximum && value <= maximum;
    }

    private static boolean bit(int value) {
        return value == 0 || value == 1;
    }
}
