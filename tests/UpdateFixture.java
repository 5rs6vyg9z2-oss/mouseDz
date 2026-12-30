package mousedz;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.MessageDigest;
import java.util.HexFormat;

public final class UpdateFixture {
    public static void main(String[] args) throws Exception {
        Path profile = Path.of(args[0]);
        byte[] bytes = Files.readAllBytes(Path.of(args[1]));
        String version = args[2];
        try {
            DesktopUpdates.stage(profile, version, bytes, "sha256:" + "0".repeat(64));
            throw new AssertionError("Hash incorreto aceito.");
        } catch (IOException expected) {
            // Integrity failure must occur before unpacking.
        }
        String digest = "sha256:" + HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(bytes));
        System.out.println(DesktopUpdates.stage(profile, version, bytes, digest).token());
    }
}
