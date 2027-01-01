package io.voxlane.mic;

import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** QR codes are data only. Never resolve hostnames, open URLs or pass them to another app. */
final class Pairing {
    private static final Pattern CODE = Pattern.compile(
        "voxlane://(pair|trusted)[?]ip=([0-9.]{7,15})&key=([a-f0-9]{32})&fp=([a-f0-9]{64})");
    final String ip;
    final String key;
    final String fingerprint;
    final boolean trusted;

    Pairing(String ip, String key, String fingerprint) {
        this(ip, key, fingerprint, false);
    }

    private Pairing(String ip, String key, String fingerprint, boolean trusted) {
        this.ip = ip;
        this.key = key;
        this.fingerprint = fingerprint;
        this.trusted = trusted;
    }

    static Pairing parse(String text) {
        if (text == null || text.length() > 160) return null;
        Matcher m = CODE.matcher(text);
        if (!m.matches() || !local(m.group(2))) return null;
        return new Pairing(m.group(2), m.group(3), m.group(4), "trusted".equals(m.group(1)));
    }

    String trustedCode() {
        if (!trusted) throw new IllegalStateException();
        return "voxlane://trusted?ip=" + ip + "&key=" + key + "&fp=" + fingerprint;
    }

    static boolean local(String ip) {
        if (ip == null) return false;
        String[] parts = ip.split("[.]", -1);
        if (parts.length != 4) return false;
        int[] bytes = new int[4];
        for (int i = 0; i < 4; i++) {
            if (!parts[i].matches("0|[1-9][0-9]{0,2}")) return false;
            bytes[i] = Integer.parseInt(parts[i]);
            if (bytes[i] > 255) return false;
        }
        return bytes[0] == 10 || bytes[0] == 127
                || bytes[0] == 192 && bytes[1] == 168
                || bytes[0] == 169 && bytes[1] == 254
                || bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31;
    }
}
