package mousedz;

import com.sun.jna.platform.win32.Crypt32Util;
import java.io.ByteArrayInputStream;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.security.KeyStore;
import java.security.MessageDigest;
import java.util.Arrays;
import java.util.HexFormat;
import java.util.concurrent.TimeUnit;

record DesktopIdentity(KeyStore keys, char[] password, String fingerprint) {
    private static final String GENERATED_PASSWORD = "mouseDz-local-pfx";

    static DesktopIdentity load(Path profile, Path existing) throws Exception {
        Path protectedFile = profile.resolve("identity.dpapi");
        if (Files.isRegularFile(protectedFile)) return read(protectedFile, GENERATED_PASSWORD.toCharArray());
        if (Files.isRegularFile(existing)) return read(existing, new char[0]);

        Files.createDirectories(profile);
        Path scratch = Files.createTempDirectory(profile, "identity-");
        Path pfx = scratch.resolve("identity.pfx");
        Path encrypted = scratch.resolve("identity.dpapi");
        try {
            String keytool = Path.of(System.getProperty("java.home"), "bin", "keytool.exe").toString();
            var process = new ProcessBuilder(keytool, "-genkeypair", "-alias", "mouseDz",
                    "-keyalg", "RSA", "-keysize", "2048", "-dname", "CN=mouseDz",
                    "-validity", "1825", "-storetype", "PKCS12", "-keystore", pfx.toString(),
                    "-storepass", GENERATED_PASSWORD).redirectErrorStream(true)
                    .redirectOutput(ProcessBuilder.Redirect.DISCARD).start();
            if (!process.waitFor(20, TimeUnit.SECONDS)) {
                process.destroyForcibly().waitFor();
                throw new IOException("A geração da identidade excedeu o prazo.");
            }
            if (process.exitValue() != 0) throw new IOException("Falha ao gerar a identidade local.");
            byte[] raw = Files.readAllBytes(pfx);
            try { Files.write(encrypted, Crypt32Util.cryptProtectData(raw)); }
            finally { Arrays.fill(raw, (byte) 0); }
            Files.move(encrypted, protectedFile, StandardCopyOption.ATOMIC_MOVE);
        } finally {
            Files.deleteIfExists(pfx);
            Files.deleteIfExists(encrypted);
            Files.deleteIfExists(scratch);
        }
        return read(protectedFile, GENERATED_PASSWORD.toCharArray());
    }

    private static DesktopIdentity read(Path file, char[] password) throws Exception {
        if (Files.size(file) > 65536) throw new IOException("Identidade local maior que o esperado.");
        byte[] raw = Crypt32Util.cryptUnprotectData(Files.readAllBytes(file));
        var keys = KeyStore.getInstance("PKCS12");
        try { keys.load(new ByteArrayInputStream(raw), password); }
        finally { Arrays.fill(raw, (byte) 0); }
        var names = keys.aliases();
        while (names.hasMoreElements()) {
            String name = names.nextElement();
            if (!keys.isKeyEntry(name)) continue;
            byte[] digest = MessageDigest.getInstance("SHA-256").digest(keys.getCertificate(name).getEncoded());
            return new DesktopIdentity(keys, password, HexFormat.of().withUpperCase().formatHex(digest));
        }
        throw new IOException("A identidade local está incompleta.");
    }
}
