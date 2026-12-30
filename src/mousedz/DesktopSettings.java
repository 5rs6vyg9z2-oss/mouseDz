package mousedz;

import static java.nio.file.StandardCopyOption.ATOMIC_MOVE;
import static java.nio.file.StandardCopyOption.REPLACE_EXISTING;

import com.sun.jna.platform.win32.Advapi32Util;
import com.sun.jna.platform.win32.WinReg;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.HashSet;
import java.util.Properties;
import java.util.Set;
import javax.xml.XMLConstants;
import javax.xml.parsers.DocumentBuilderFactory;

final class DesktopSettings {
    private static final String RUN = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    private static final String ENTRY = "mouseDzJava";
    private final Path file;
    private final Properties values = new Properties();
    final Set<String> importedPins = new HashSet<>();

    DesktopSettings(Path profile, Path oldPreferences) throws IOException {
        file = profile.resolve("preferences.properties");
        if (Files.isRegularFile(file) && Files.size(file) <= 65536) {
            try (var input = Files.newInputStream(file)) { values.load(input); }
        } else {
            importPreferences(oldPreferences);
        }
    }

    String get(String key) { return values.getProperty(key, ""); }
    boolean enabled(String key) { return Boolean.parseBoolean(get(key)); }
    void put(String key, Object value) { values.setProperty(key, value.toString()); }

    void save() throws IOException {
        Path parent = file.getParent();
        Files.createDirectories(parent);
        Path temporary = Files.createTempFile(parent, "settings-", ".tmp");
        try {
            try (var output = Files.newOutputStream(temporary)) { values.store(output, "mouseDz Java"); }
            Files.move(temporary, file, ATOMIC_MOVE, REPLACE_EXISTING);
        } finally { Files.deleteIfExists(temporary); }
    }

    private void importPreferences(Path path) {
        try {
            if (!Files.isRegularFile(path) || Files.size(path) > 65536) return;
            var factory = DocumentBuilderFactory.newInstance();
            factory.setFeature("http://apache.org/xml/features/disallow-doctype-decl", true);
            factory.setAttribute(XMLConstants.ACCESS_EXTERNAL_DTD, "");
            factory.setAttribute(XMLConstants.ACCESS_EXTERNAL_SCHEMA, "");
            var xml = factory.newDocumentBuilder().parse(path.toFile());
            for (String key : new String[]{"LastInvite", "Edge", "ReceiveMode", "ShareText", "ReceiveFiles"}) {
                var nodes = xml.getElementsByTagName(key);
                if (nodes.getLength() == 1) put(key, nodes.item(0).getTextContent());
            }
            var trusted = xml.getElementsByTagName("TrustedFingerprints");
            if (trusted.getLength() == 1) {
                var entries = trusted.item(0).getChildNodes();
                for (int i = 0; i < entries.getLength() && importedPins.size() < 32; i++) {
                    String value = entries.item(i).getTextContent().strip();
                    if (value.matches("[0-9A-F]{64}")) importedPins.add(value);
                }
                put("ImportedPins", String.join(",", importedPins));
            }
        } catch (Exception ignored) { /* Start with defaults if the old profile is unavailable. */ }
    }

    static boolean startupEnabled() {
        return Advapi32Util.registryValueExists(WinReg.HKEY_CURRENT_USER, RUN, ENTRY);
    }

    static void setStartup(boolean enabled) {
        if (enabled) {
            String launcher = Path.of(System.getProperty("java.home"), "bin", "javaw.exe").toString();
            String classpath = System.getProperty("java.class.path");
            var absolute = java.util.Arrays.stream(classpath.split(java.io.File.pathSeparator))
                    .map(item -> Path.of(item).toAbsolutePath().normalize().toString())
                    .collect(java.util.stream.Collectors.joining(java.io.File.pathSeparator));
            Advapi32Util.registrySetStringValue(WinReg.HKEY_CURRENT_USER, RUN, ENTRY,
                    "\"" + launcher + "\" -cp \"" + absolute + "\" mousedz.Desktop --startup");
        } else if (startupEnabled()) {
            Advapi32Util.registryDeleteValue(WinReg.HKEY_CURRENT_USER, RUN, ENTRY);
        }
    }
}
