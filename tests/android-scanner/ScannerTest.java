package io.voxlane.mic;

import com.google.zxing.BarcodeFormat;
import com.google.zxing.BinaryBitmap;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.common.BitMatrix;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import com.google.zxing.qrcode.QRCodeWriter;
import java.nio.ByteBuffer;

/** Offline test. Only requires the same ZXing core jar as Build-Android.ps1. */
public final class ScannerTest {
    public static void main(String[] args) throws Exception {
        int checks = 0;
        for (boolean front : new boolean[]{false, true}) {
            for (int sensor = 0; sensor < 360; sensor += 90) {
                for (int display = 0; display < 360; display += 90) {
                    for (int[] window : new int[][]{{801, 801}, {640, 380}, {540, 780}}) {
                        checkPreview(sensor, display, front, window[0], window[1]);
                        checks++;
                    }
                }
            }
        }
        for (boolean trusted : new boolean[]{false, true}) {
            for (int turns = 0; turns < 4; turns++) {
                checkQr(trusted, turns, 640, 480);
                checkQr(trusted, turns, 480, 640);
            }
        }
        System.out.println("Passed " + checks + " preview orientations and 16 padded YUV QR frames.");
    }

    // Track a right-pointing and a down-pointing unit vector through the sensor,
    // the automatic Camera2 preview transform, then the app's correction.
    private static void checkPreview(int sensor, int display, boolean front, int vw, int vh) {
        ScannerGeometry g = new ScannerGeometry(1280, 960, sensor, display, vw, vh);
        int capture = -sensor + (front ? -display : display);
        int finalW = capture % 180 == 0 ? 1280 : 960;
        int finalH = capture % 180 == 0 ? 960 : 1280;
        double scale = Math.max((double) vw / finalW, (double) vh / finalH);
        for (int i = 0; i < 2; i++) {
            double angle = Math.toRadians(90 * i + capture + sensor);
            double x = Math.cos(angle) * (front ? -1 : 1);
            double y = Math.sin(angle);
            x *= vw * g.scaleX / (sensor % 180 == 0 ? 1280 : 960);
            y *= vh * g.scaleY / (sensor % 180 == 0 ? 960 : 1280);
            double r = Math.toRadians(g.rotation);
            double dx = x * Math.cos(r) - y * Math.sin(r);
            double dy = y * Math.cos(r) + x * Math.sin(r);
            if (Math.abs(dx - (i == 0 ? (front ? -scale : scale) : 0)) > 1e-5 ||
                    Math.abs(dy - (i == 1 ? scale : 0)) > 1e-5) {
                throw new AssertionError("Wrong orientation or crop: " + sensor + "/" + display + "/" + front);
            }
        }
    }

    private static void checkQr(boolean trusted, int turns, int w, int h) throws Exception {
        String text = "voxlane://" + (trusted ? "trusted" : "pair") +
                "?ip=192.168.10.5&key=" + "a".repeat(32) + "&fp=" + "f".repeat(64);
        int edge = Math.min(w, h);
        BitMatrix qr = new QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, edge, edge);
        for (int i = 0; i < turns; i++) qr.rotate90();
        int stride = w + 12, offset = 7;
        ByteBuffer plane = ByteBuffer.allocate(offset + (h - 1) * stride + w);
        plane.position(offset);
        for (int y = 0; y < edge; y++) {
            int row = offset + (y + (h - edge) / 2) * stride + (w - edge) / 2;
            for (int x = 0; x < edge; x++) plane.put(row + x, (byte) (qr.get(x, y) ? 0 : 255));
        }
        byte[] luma = new byte[edge * edge];
        int size = ScannerGeometry.copySquare(plane, w, h, stride, luma);
        PlanarYUVLuminanceSource gray = new PlanarYUVLuminanceSource(
                luma, size, size, 0, 0, size, size, false);
        String actual = new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(gray))).getText();
        Pairing parsed = Pairing.parse(actual);
        if (!text.equals(actual) || parsed == null || parsed.trusted != trusted)
            throw new AssertionError("Pairing type or data changed at turn " + turns);
    }
}
