package mousedz;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.MessageDigest;
import java.util.HexFormat;
import java.net.http.HttpHeaders;
import java.util.List;
import java.util.Map;

public final class UpdateFixture {
    public static void main(String[] args) throws Exception {
        Path profile = Path.of(args[0]);
        byte[] bytes = Files.readAllBytes(Path.of(args[1]));
        String version = args[2];
        long now = 1_800_000_000_000L;
        var retry = HttpHeaders.of(Map.of("Retry-After", List.of("90")), (name, value) -> true);
        var reset = HttpHeaders.of(Map.of("X-RateLimit-Remaining", List.of("0"),
                "X-RateLimit-Reset", List.of("1800000300")), (name, value) -> true);
        if (DesktopUpdates.retryAt(retry, now) != now + 90_000
                || DesktopUpdates.retryAt(reset, now) != now + 301_000)
            throw new AssertionError("Prazo de nova tentativa do GitHub calculado incorretamente.");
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
