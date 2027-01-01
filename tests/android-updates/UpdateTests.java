package io.voxlane.mic;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.Arrays;

import static io.voxlane.mic.UpdateProtocol.*;

/** Local synthetic releases only. No network, Android device, signing key or installer needed. */
public final class UpdateTests {
    private static final String TAG = "v1.1.0", URL = DOWNLOAD + TAG + "/";
    private static final byte[] DATA = new byte[33_000], CERT = {1, 2, 3};
    private static int checked;
    interface Test { void run() throws Exception; }

    private static void test(boolean condition) {
        checked++;
        if (!condition) throw new AssertionError("case " + checked);
    }

    private static void reject(Test test) throws Exception {
        try {
            test.run();
            throw new AssertionError("invalid input accepted in case " + (checked + 1));
        } catch (Invalid expected) { checked++; }
    }

    private static String hash(byte[] bytes) throws Exception {
        StringBuilder text = new StringBuilder();
        for (byte b : MessageDigest.getInstance("SHA-256").digest(bytes)) text.append(String.format("%02x", b));
        return text.toString();
    }

    private static Release valid() throws Exception { return new Release(TAG, false, false); }

    private static byte[] read(byte[] bytes, Asset asset, long length) throws Exception {
        ByteArrayOutputStream dest = new ByteArrayOutputStream();
        copy(new ByteArrayInputStream(bytes), dest, asset, length, n -> {});
        return dest.toByteArray();
    }

    public static void main(String[] args) throws Exception {
        test(newer("1.10.0", "1.9.9"));
        test(newer("2.0.0", "1.10.0"));
        test(!newer("1.0.9", "1.1.0"));
        test(!newer("1.1.0", "1.1.0"));
        for (String tag : new String[]{null, "", "1", "v2.0", "v2.1.0-beta", "01.2.3", "v1.2.3/../4",
                "v-1.0.0", "v2.0.0 ", "v2.0.0\n", "v123456789012.2.1"}) {
            reject(() -> new Release(tag, false, false));
        }
        reject(() -> new Release(TAG, "false", false));
        reject(() -> new Release(TAG, false, true));
        reject(() -> new Release(TAG, true, false));
        reject(() -> new Release(TAG, false, null));

        String hash = hash(DATA), digest = "sha256:" + hash;
        String line = hash + "  " + APK + "\r\n";
        byte[] sums = (hash + "  Another.zip\r\n" + line).getBytes(StandardCharsets.UTF_8);
        Release release = valid();
        release.asset(APK, "uploaded", URL + APK, DATA.length, digest);
        reject(release::complete);
        release.asset(SUMS, "uploaded", URL + SUMS, (long)sums.length, "sha256:" + hash(sums));
        release.complete();
        reject(() -> release.asset(APK, "uploaded", URL + APK, DATA.length, digest));
        reject(() -> release.asset(SUMS, "uploaded", URL + SUMS, sums.length, "sha256:" + hash(sums)));
        reject(() -> valid().asset(APK, "starter", URL + APK, DATA.length, digest));
        reject(() -> valid().asset(SUMS, "uploaded", URL + SUMS, 65537, digest));
        for (Object size : new Object[]{null, -1, 0, "1234", 2.5, 67108865, Long.MAX_VALUE}) {
            reject(() -> valid().asset(APK, "uploaded", URL + APK, size, digest));
        }
        for (String url : new String[]{URL + APK + "?x", DOWNLOAD + "v0.9.0/" + APK, URL + "voxlane.apk",
                URL + "../" + APK, URL.replace("https:", "http:") + APK, "https://example.org/" + APK}) {
            reject(() -> valid().asset(APK, "uploaded", url, 1, digest));
        }
        for (String value : new String[]{"", null, hash, "md5:" + hash, digest + "a"}) {
            reject(() -> valid().asset(APK, "uploaded", URL + APK, 1, value));
        }
        URI src = URI.create(URL + APK);
        String cdn = "https://release-assets.githubusercontent.com/artifact?token=sample";
        test(redirect(src, cdn).toString().equals(cdn));
        for (String redirect : new String[]{null, "http://objects.githubusercontent.com/asset",
                "https://objects.githubusercontent.com.example.org", "https://example.org@objects.githubusercontent.com",
                "https://objects.githubusercontent.com:8443", "https://objects.githubusercontent.com#x",
                "https://example.org/", "file:///test", "//127.0.0.1/", "https://github.com/"}) {
            reject(() -> redirect(src, redirect));
        }
        release.verifySums(read(sums, release.sums, sums.length));
        release.verifySums((hash.toUpperCase(java.util.Locale.ROOT) + "\t*" + APK + "\n").getBytes(StandardCharsets.UTF_8));
        test(new Asset(URL + APK, 67108864L, digest, 67108864).size == 67108864L);
        reject(() -> valid().asset(APK, "uploaded", URL + APK, Long.MIN_VALUE, digest));
        reject(() -> valid().asset(APK, "uploaded", URL + APK, (long)Integer.MAX_VALUE + 1, digest));
        reject(() -> release.verifySums(new byte[65537]));
        for (String invalid : new String[]{hash + APK, hash + "  *", hash + "\t ", hash + "  \r" + APK,
                hash + " ".repeat(60000), "g" + hash.substring(1) + "  " + APK}) {
            reject(() -> release.verifySums((invalid + "\n" + line).getBytes(StandardCharsets.UTF_8)));
        }
        test(Arrays.equals(DATA, read(DATA, release.apk, -1)));
        for (String bad : new String[]{line + line, line.replace(APK, "other.apk"), "bad entry\n" + line,
                line.replace(hash, hash(sums)), "", line.replace(APK, "../" + APK)}) {
            reject(() -> release.verifySums(bad.getBytes(StandardCharsets.UTF_8)));
        }
        byte[] altered = DATA.clone();
        altered[0] = 1;
        reject(() -> read(altered, release.apk, DATA.length));
        reject(() -> read(DATA, release.apk, DATA.length - 1));
        reject(() -> read(Arrays.copyOf(DATA, DATA.length - 1), release.apk, -1));
        reject(() -> read(Arrays.copyOf(DATA, DATA.length + 1), release.apk, -1));
        reject(() -> read(new byte[MAX_JSON + 1], null, -1));
        byte[] forged = sums.clone();
        forged[0] ^= 1;
        reject(() -> read(forged, release.sums, -1));
        ByteArrayOutputStream dest = new ByteArrayOutputStream();
        try {
            copy(new ByteArrayInputStream(DATA), dest, release.apk, -1, n -> {
                if (n > 16384) throw new IOException("canceled");
            });
            throw new AssertionError("transfer ignored cancellation");
        } catch (IOException expected) { test(dest.size() == 16384); }

        String version = release.version;
        verifyPackage(APP, version, "1.1.0", 3, 2, CERT.clone(), CERT);
        reject(() -> verifyPackage("other.app", version, version, 3, 2, CERT, CERT));
        reject(() -> verifyPackage(APP, version, "1.2.0", 3, 2, CERT, CERT));
        reject(() -> verifyPackage(APP, version, version, 1, 2, CERT, CERT));
        reject(() -> verifyPackage(APP, version, version, 2, 2, CERT, CERT));
        reject(() -> verifyPackage(APP, version, version, 3, 2, new byte[]{1, 2, 4}, CERT));
        reject(() -> verifyPackage(APP, version, version, 3, 2, null, null));
        System.out.println("Android release checks passed (" + checked + " assertions)");
    }
}
