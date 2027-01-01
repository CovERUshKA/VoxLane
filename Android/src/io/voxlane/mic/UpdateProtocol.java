package io.voxlane.mic;

import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Arrays;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** The release contract, kept free of Android dependencies for offline tests. */
final class UpdateProtocol {
    static final String APP = "io.voxlane.mic";
    static final String REPO = "CovERUshKA/VoxLane";
    static final String LATEST = "https://api.github.com/repos/" + REPO + "/releases/latest";
    static final String DOWNLOAD = "https://github.com/" + REPO + "/releases/download/";
    static final String APK = "VoxLane.apk", SUMS = "SHA256SUMS.txt";
    static final int MAX_JSON = 1024 * 1024;
    private static final String PART = "(0|[1-9][0-9]{0,8})";
    private static final Pattern VERSION = Pattern.compile(PART + "\\." + PART + "\\." + PART);
    private static final Pattern HASH = Pattern.compile("[a-fA-F0-9]{64}");

    private UpdateProtocol() {}

    static final class Invalid extends IOException {}

    static void require(boolean valid) throws Invalid {
        if (!valid) throw new Invalid();
    }

    private static int[] parts(String version) throws Invalid {
        require(version != null);
        Matcher m = VERSION.matcher(version);
        require(m.matches());
        return new int[]{Integer.parseInt(m.group(1)), Integer.parseInt(m.group(2)), Integer.parseInt(m.group(3))};
    }

    static boolean newer(String candidate, String installed) throws Invalid {
        int[] a = parts(candidate), b = parts(installed);
        for (int i = 0; i < a.length; i++) if (a[i] != b[i]) return a[i] > b[i];
        return false;
    }

    static final class Asset {
        final String url, hash;
        final long size;

        Asset(String url, long length, String digest, int max) throws Invalid {
            if (length <= 0 || length > max) throw new Invalid();
            require(digest != null && digest.matches("sha256:[a-f0-9]{64}"));
            this.url = url;
            this.hash = digest.substring(7);
            this.size = length;
        }
    }

    static final class Release {
        final String tag, version;
        Asset apk, sums;

        Release(String tag, Object draft, Object prerelease) throws Invalid {
            require(Boolean.FALSE.equals(draft) && Boolean.FALSE.equals(prerelease));
            require(tag != null);
            this.tag = tag;
            version = tag.startsWith("v") ? tag.substring(1) : tag;
            parts(version);
        }

        void asset(String name, String state, String url, Object length, String digest) throws Invalid {
            if (!APK.equals(name) && !SUMS.equals(name)) return;
            require("uploaded".equals(state));
            require((DOWNLOAD + tag + "/" + name).equals(url));
            require(length instanceof Integer || length instanceof Long);
            long bytes = ((Number)length).longValue();
            if (APK.equals(name)) {
                require(apk == null);
                apk = new Asset(url, bytes, digest, 64 * 1024 * 1024);
            } else {
                require(sums == null);
                sums = new Asset(url, bytes, digest, 64 * 1024);
            }
        }

        Release complete() throws Invalid {
            require(apk != null && sums != null);
            return this;
        }

        void verifySums(byte[] data) throws Invalid {
            require(data.length <= 64 * 1024);
            boolean found = false;
            String text = new String(data, StandardCharsets.UTF_8);
            for (String line : text.split("\\r?\\n")) {
                if (line.isEmpty()) continue;
                // Parse the fixed-width digest, delimiter and optional binary marker once.
                require(line.length() >= 66 && line.indexOf('\r') < 0);
                String hash = line.substring(0, 64);
                require(HASH.matcher(hash).matches());
                int start = 64;
                while (start < line.length() && (line.charAt(start) == ' ' || line.charAt(start) == '\t')) start++;
                require(start > 64 && start < line.length());
                if (line.charAt(start) == '*') start++;
                require(start < line.length());
                if (APK.equals(line.substring(start))) {
                    require(!found && apk.hash.equalsIgnoreCase(hash));
                    found = true;
                }
            }
            require(found);
        }
    }

    // Only the exact published asset may redirect, and only to GitHub's release CDN.
    static URI redirect(URI from, String location) throws Invalid {
        require(location != null && location.length() <= 8192);
        try {
            URI to = from.resolve(new URI(location));
            String host = to.getHost();
            require("https".equals(to.getScheme()) && to.getRawUserInfo() == null
                    && to.getPort() == -1 && to.getRawFragment() == null);
            require("release-assets.githubusercontent.com".equals(host)
                    || "objects.githubusercontent.com".equals(host)
                    || "github-releases.githubusercontent.com".equals(host));
            require(host.equals(to.getRawAuthority()));
            return to;
        } catch (java.net.URISyntaxException | IllegalArgumentException e) {
            throw new Invalid();
        }
    }

    interface Progress {
        void received(int count) throws IOException;
    }

    // Validate the actual data, even when the response has no Content-Length.
    static void copy(InputStream input, OutputStream output, Asset asset, long length, Progress progress)
            throws IOException {
        long max = asset == null ? MAX_JSON : asset.size;
        require(length == -1 || (length > 0 && length <= max && (asset == null || length == max)));
        MessageDigest sha;
        try {
            sha = MessageDigest.getInstance("SHA-256");
        } catch (NoSuchAlgorithmException e) {
            throw new AssertionError(e);
        }
        byte[] buf = new byte[16384];
        int total = 0;
        for (;;) {
            int n = input.read(buf);
            if (n < 0) break;
            require(n > 0 && n <= max - total);
            total += n;
            progress.received(total);
            output.write(buf, 0, n);
            sha.update(buf, 0, n);
        }
        require(total > 0 && (length < 0 || total == length));
        if (asset != null) {
            require(total == asset.size);
            StringBuilder hex = new StringBuilder(64);
            for (byte b : sha.digest()) hex.append(Integer.toHexString((b & 255) | 256).substring(1));
            require(asset.hash.equals(hex.toString()));
        }
    }

    static void verifyPackage(String packageName, String expectedVersion, String version,
                              long code, long installedCode, byte[] signer, byte[] installedSigner) throws Invalid {
        require(APP.equals(packageName) && expectedVersion.equals(version) && code > installedCode);
        require(installedSigner != null && installedSigner.length > 0 && Arrays.equals(installedSigner, signer));
    }
}
