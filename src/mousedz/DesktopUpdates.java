package mousedz;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.io.IOException;
import java.io.InputStream;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpHeaders;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.security.MessageDigest;
import java.time.Duration;
import java.time.Instant;
import java.time.ZonedDateTime;
import java.time.format.DateTimeFormatter;
import java.util.HashSet;
import java.util.HexFormat;
import java.util.UUID;
import java.util.concurrent.TimeUnit;
import java.util.zip.ZipInputStream;

final class DesktopUpdates {
    static final String VERSION = "0.4.3";
    private static final String REPO = "5rs6vyg9z2-oss/mouseDz";
    private static final long LIMIT = 20 * 1024 * 1024;
    private static final String JAR = "mouseDz.jar";
    private static final HttpClient HTTP = HttpClient.newBuilder()
            .connectTimeout(Duration.ofSeconds(10)).followRedirects(HttpClient.Redirect.NEVER).build();

    record Candidate(String version, String token) {}

    static final class RateLimited extends IOException {
        final long retryAtMillis;
        RateLimited(long retryAtMillis) {
            super("O GitHub limitou temporariamente as consultas. O MouseDZ tentará novamente.");
            this.retryAtMillis = retryAtMillis;
        }
    }

    static void record(Path profile, String file, String message) {
        try {
            Files.createDirectories(profile);
            String line = message.replace('\r', ' ').replace('\n', ' ');
            Files.writeString(profile.resolve(file), Instant.now() + " · " + VERSION + " · "
                    + line.substring(0, Math.min(360, line.length())));
        } catch (IOException ignored) { /* The updater remains usable without the local log. */ }
    }

    static Candidate check(Path profile) throws Exception {
        URI api = URI.create("https://api.github.com/repos/" + REPO + "/releases?per_page=10");
        JsonArray releases = JsonParser.parseString(new String(download(api, 2 * 1024 * 1024), StandardCharsets.UTF_8)).getAsJsonArray();
        JsonObject chosen = null;
        String latest = VERSION;
        for (var item : releases) {
            var release = item.getAsJsonObject();
            String tag = release.get("tag_name").getAsString();
            if (!tag.matches("v[0-9]{1,5}\\.[0-9]{1,5}\\.[0-9]{1,5}") || release.get("draft").getAsBoolean()) continue;
            String version = tag.substring(1);
            if (compare(version, latest) <= 0) continue;
            for (var entry : release.getAsJsonArray("assets")) {
                var asset = entry.getAsJsonObject();
                if (asset.get("name").getAsString().equals("mouseDz-java-" + version + "-windows-x64.zip")
                        && asset.has("digest") && !asset.get("digest").isJsonNull()
                        && asset.get("digest").getAsString().matches("sha256:[0-9a-f]{64}")
                        && asset.get("size").getAsLong() > 0 && asset.get("size").getAsLong() <= LIMIT) {
                    String expected = "https://github.com/" + REPO + "/releases/download/" + tag + "/" + asset.get("name").getAsString();
                    if (!expected.equals(asset.get("browser_download_url").getAsString())) continue;
                    chosen = asset;
                    latest = version;
                    break;
                }
            }
        }
        if (chosen == null) return null;
        Path priorFailure = profile.resolve("failed-java-update.txt");
        if (Files.isRegularFile(priorFailure) && Files.size(priorFailure) < 64
                && Files.readString(priorFailure).strip().equals(latest)
                && System.currentTimeMillis() - Files.getLastModifiedTime(priorFailure).toMillis() < 86_400_000)
            throw new IOException("Uma tentativa anterior falhou. A versão atual foi preservada.");
        record(profile, "update-java-status.txt", "Baixando o pacote Java " + latest + " publicado no GitHub.");
        byte[] bytes = download(URI.create(chosen.get("browser_download_url").getAsString()), LIMIT);
        if (bytes.length != chosen.get("size").getAsLong()) throw new IOException("Tamanho da atualização divergente.");
        return stage(profile, latest, bytes, chosen.get("digest").getAsString());
    }

    static Candidate stage(Path profile, String version, byte[] bytes, String expected) throws Exception {
        byte[] sha = MessageDigest.getInstance("SHA-256").digest(bytes);
        if (!version.matches("[0-9]{1,5}\\.[0-9]{1,5}\\.[0-9]{1,5}") || compare(version, VERSION) <= 0
                || bytes.length > LIMIT || !("sha256:" + HexFormat.of().formatHex(sha)).equals(expected))
            throw new IOException("A atualização não passou na verificação de integridade.");
        var candidate = new Candidate(version, UUID.randomUUID().toString());
        Path folder = folder(profile, candidate.token());
        Files.createDirectories(folder.resolve("lib"));
        var entries = new HashSet<String>();
        long total = 0;
        try (var zip = new ZipInputStream(new java.io.ByteArrayInputStream(bytes))) {
            for (var entry = zip.getNextEntry(); entry != null; entry = zip.getNextEntry()) {
                String name = entry.getName();
                if (entry.isDirectory() && name.equals("lib/")) continue;
                if (!(name.equals(JAR) || name.equals("LICENSE") || name.matches("lib/(jna|jna-platform|gson)-[0-9.]+\\.jar"))
                        || !entries.add(name) || entries.size() > 5) throw new IOException("Estrutura de atualização inválida.");
                try (var output = Files.newOutputStream(folder.resolve(name), java.nio.file.StandardOpenOption.CREATE_NEW)) {
                    byte[] buffer = new byte[8192];
                    for (int read; (read = zip.read(buffer)) != -1;) {
                        total += read;
                        if (total > LIMIT) throw new IOException("Conteúdo da atualização excessivo.");
                        output.write(buffer, 0, read);
                    }
                }
            }
        }
        if (!entries.contains(JAR)) throw new IOException("Pacote Java incompleto.");
        for (String dependency : new String[]{"jna", "jna-platform", "gson"}) {
            if (entries.stream().filter(name -> name.matches("lib/" + dependency + "-[0-9.]+\\.jar")).count() != 1)
                throw new IOException("Biblioteca ausente ou duplicada no pacote Java.");
        }
        Files.writeString(folder.resolve("version.txt"), version);
        return candidate;
    }

    private static byte[] download(URI uri, long limit) throws Exception {
        for (int step = 0; step <= 5; step++) {
            String host = uri.getHost();
            if (!"https".equals(uri.getScheme()) || uri.getUserInfo() != null ||
                    (uri.getPort() != -1 && uri.getPort() != 443) || host == null ||
                    !(host.equals("api.github.com") || host.equals("github.com") || host.endsWith(".githubusercontent.com")))
                throw new IOException("Redirecionamento inseguro.");
            var request = HttpRequest.newBuilder(uri).timeout(Duration.ofSeconds(15))
                    .header("User-Agent", "mouseDz-java/" + VERSION)
                    .header("Cache-Control", "no-cache").GET().build();
            var response = HTTP.send(request, HttpResponse.BodyHandlers.ofInputStream());
            try (InputStream input = response.body()) {
                if (response.statusCode() >= 300 && response.statusCode() < 400) {
                    uri = uri.resolve(response.headers().firstValue("Location")
                            .orElseThrow(() -> new IOException("Redirecionamento sem destino.")));
                    continue;
                }
                int status = response.statusCode();
                if (host.equals("api.github.com") && (status == 403 || status == 429))
                    throw new RateLimited(retryAt(response.headers(), System.currentTimeMillis()));
                if (status != 200) throw new IOException("GitHub respondeu HTTP " + status);
                try (var executor = java.util.concurrent.Executors.newVirtualThreadPerTaskExecutor()) {
                    var reading = executor.submit(() -> input.readNBytes((int) limit + 1));
                    byte[] data;
                    try { data = reading.get(30, TimeUnit.SECONDS); }
                    catch (java.util.concurrent.TimeoutException timeout) { input.close(); throw new IOException("Download demorou demais.", timeout); }
                    if (data.length > limit) throw new IOException("Download excedeu o limite.");
                    return data;
                }
            }
        }
        throw new IOException("Redirecionamentos demais.");
    }

    static long retryAt(HttpHeaders headers, long now) {
        String value = headers.firstValue("Retry-After").orElse("");
        if (!value.isBlank()) {
            try { return now + TimeUnit.SECONDS.toMillis(Math.min(86_400, Math.max(1, Long.parseLong(value)))); }
            catch (NumberFormatException number) {
                try { return Math.max(now + 1000, ZonedDateTime.parse(value, DateTimeFormatter.RFC_1123_DATE_TIME).toInstant().toEpochMilli()); }
                catch (java.time.format.DateTimeParseException invalid) { /* Try GitHub's reset field. */ }
            }
        }
        if (headers.firstValue("X-RateLimit-Remaining").orElse("").equals("0")) {
            try {
                long reset = Instant.ofEpochSecond(Long.parseLong(headers.firstValue("X-RateLimit-Reset").orElse(""))).toEpochMilli();
                return Math.max(now + 1000, reset + 1000);
            } catch (NumberFormatException | java.time.DateTimeException ignored) { /* Fall back to one minute. */ }
        }
        return now + 60_000;
    }

    static void launchInstaller(Candidate candidate) throws Exception {
        start(currentJar(), "--apply-java-update", candidate.token(), Long.toString(ProcessHandle.current().pid()));
    }

    static boolean handleStart(Path profile, String[] args) throws Exception {
        if (args.length == 3 && args[0].equals("--apply-java-update")) {
            try { apply(profile, args[1], Long.parseLong(args[2])); }
            catch (Exception failure) {
                record(profile, "update-java-result.txt", "Falha no instalador: " + failure.getMessage());
                throw failure;
            }
            return true;
        }
        if (args.length > 0 && args[0].equals("--updated-java")) return false;
        Path pointer = profile.resolve("active-java.txt");
        if (Files.isRegularFile(pointer) && Files.size(pointer) < 64) {
            try {
                Path selected = folder(profile, Files.readString(pointer).strip()).resolve(JAR);
                Path versionFile = selected.resolveSibling("version.txt");
                if (Files.isRegularFile(selected) && Files.isRegularFile(versionFile) && Files.size(versionFile) < 64
                        && !Files.isSameFile(selected, currentJar())
                        && compare(Files.readString(versionFile).strip(), VERSION) > 0) {
                    start(selected, args);
                    return true;
                }
            } catch (IOException | IllegalArgumentException invalid) { /* Retain the current package. */ }
        }
        return false;
    }

    private static void apply(Path profile, String token, long parent) throws Exception {
        Path candidate = folder(profile, token);
        String version = Files.readString(candidate.resolve("version.txt")).strip();
        if (!version.matches("[0-9]{1,5}\\.[0-9]{1,5}\\.[0-9]{1,5}") || compare(version, VERSION) <= 0) return;
        var running = ProcessHandle.of(parent);
        if (running.isPresent()) running.get().onExit().get(20, TimeUnit.SECONDS);
        Files.deleteIfExists(candidate.resolve("ready.txt"));
        Process next = start(candidate.resolve(JAR), "--updated-java", token);
        for (int i = 0; i < 100 && next.isAlive(); i++) {
            Path marker = candidate.resolve("ready.txt");
            if (Files.isRegularFile(marker) && Files.readString(marker).equals(version)) {
                Path pointer = profile.resolve("active-java.txt");
                Path temporary = Files.createTempFile(profile, "active-java-", ".tmp");
                Files.writeString(temporary, token);
                Files.move(temporary, pointer, StandardCopyOption.ATOMIC_MOVE, StandardCopyOption.REPLACE_EXISTING);
                record(profile, "update-java-result.txt", "Instalado e reaberto: " + version);
                return;
            }
            Thread.sleep(250);
        }
        if (next.isAlive()) next.destroy();
        if (next.waitFor(10, TimeUnit.SECONDS)) {
            Files.writeString(profile.resolve("failed-java-update.txt"), version);
            record(profile, "update-java-result.txt", "A versão " + version + " não reabriu. Voltando à anterior.");
            start(currentJar());
        }
    }

    static void ready(Path profile, String token) throws Exception {
        if (token == null) return;
        Path stage = folder(profile, token);
        if (Files.isSameFile(stage.resolve(JAR), currentJar()))
            Files.writeString(stage.resolve("ready.txt"), VERSION);
    }

    private static Path folder(Path profile, String token) throws IOException {
        if (!token.matches("[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}")) throw new IOException("Pasta de atualização inválida.");
        return profile.resolve("updates-java").resolve(token);
    }

    private static Path currentJar() throws Exception {
        return Path.of(DesktopUpdates.class.getProtectionDomain().getCodeSource().getLocation().toURI()).toRealPath();
    }

    private static Process start(Path jar, String... args) throws IOException {
        var command = new java.util.ArrayList<String>();
        command.add(Path.of(System.getProperty("java.home"), "bin", "javaw.exe").toString());
        command.add("-jar");
        command.add(jar.toString());
        command.addAll(java.util.List.of(args));
        return new ProcessBuilder(command).directory(jar.getParent().toFile()).start();
    }

    private static int compare(String first, String second) {
        String[] a = first.split("\\."), b = second.split("\\.");
        for (int i = 0; i < 3; i++) {
            int result = Integer.compare(Integer.parseInt(a[i]), Integer.parseInt(b[i]));
            if (result != 0) return result;
        }
        return 0;
    }
}
