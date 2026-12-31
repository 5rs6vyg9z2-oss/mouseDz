package mousedz;

import java.net.URLDecoder;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.List;
import java.util.Locale;
import java.util.Optional;
import java.util.regex.Pattern;

public record Invite(String name, List<String> addresses, String fingerprint) {
    private static final Pattern INVITATION = Pattern.compile(
            "mouseDz\\s*:\\s*/\\s*/([A-Za-z0-9+/_=-]+(?:\\s+[A-Za-z0-9+/_=-]+)*)",
            Pattern.CASE_INSENSITIVE);
    private static final Pattern PIN = Pattern.compile("[0-9A-Fa-f]{64}");
    private static final Pattern FORMAT = Pattern.compile("\\p{Cf}");
    private static final Pattern UNICODE_SPACE = Pattern.compile("(?U)\\s");
    private static final Pattern TOKEN_SEPARATOR = Pattern.compile("\\s+");
    private static final Pattern IPV4_SEPARATOR = Pattern.compile("\\.");
    private static final Pattern OCTET = Pattern.compile("0|[1-9][0-9]{0,2}");

    public Invite {
        name = name.strip();
        addresses = List.copyOf(addresses);
        if (name.isEmpty() || name.length() > 64 || name.chars().anyMatch(Character::isISOControl)
                || addresses.isEmpty() || addresses.size() > 16
                || addresses.stream().anyMatch(address -> !validIpv4(address))
                || !PIN.matcher(fingerprint).matches()) {
            throw new IllegalArgumentException("Convite inválido.");
        }
        fingerprint = fingerprint.toUpperCase(Locale.ROOT);
    }

    public String encode() {
        String payload = name + "\n" + String.join(",", addresses) + "\n" + fingerprint;
        return "mouseDz://" + Base64.getEncoder().encodeToString(payload.getBytes(StandardCharsets.UTF_8));
    }

    Invite rememberVerified(String address) {
        if (!validIpv4(address) || address.equals(addresses.getFirst())) return this;
        var verified = new java.util.LinkedHashSet<String>();
        verified.add(address);
        verified.addAll(addresses);
        return new Invite(name, verified.stream().limit(8).toList(), fingerprint);
    }

    public static Optional<Invite> parse(String text) {
        if (text == null || text.length() > 8192) return Optional.empty();
        String cleaned = UNICODE_SPACE.matcher(FORMAT.matcher(text).replaceAll("")).replaceAll(" ");
        try {
            if (cleaned.indexOf('%') >= 0) {
                cleaned = URLDecoder.decode(cleaned.replace("+", "%2B"), StandardCharsets.UTF_8);
            }
        } catch (IllegalArgumentException ignored) {
            return Optional.empty();
        }
        var matches = INVITATION.matcher(cleaned);
        while (matches.find()) {
            var candidate = new StringBuilder();
            String[] tokens = TOKEN_SEPARATOR.split(matches.group(1));
            for (int i = 0; i < tokens.length && i < 64; i++) {
                candidate.append(tokens[i]);
                if (candidate.length() > 4096) break;
                var invite = decode(candidate.toString());
                if (invite.isPresent()) return invite;
            }
        }
        return Optional.empty();
    }

    private static Optional<Invite> decode(String payload) {
        try {
            byte[] bytes = Base64.getDecoder().decode(payload.replace('-', '+').replace('_', '/'));
            String raw = StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString();
            String[] fields = raw.split("\n", -1);
            if (fields.length != 3) return Optional.empty();
            List<String> addresses = List.of(fields[1].strip().split(",", -1)).stream().map(String::strip).toList();
            return Optional.of(new Invite(fields[0], addresses, fields[2].strip()));
        } catch (IllegalArgumentException | CharacterCodingException ignored) {
            return Optional.empty();
        }
    }

    private static boolean validIpv4(String address) {
        if (address.equals("0.0.0.0") || address.equals("255.255.255.255")) return false;
        String[] octets = IPV4_SEPARATOR.split(address, -1);
        if (octets.length != 4) return false;
        for (String octet : octets) {
            if (!OCTET.matcher(octet).matches() || Integer.parseInt(octet) > 255) return false;
        }
        return true;
    }
}
