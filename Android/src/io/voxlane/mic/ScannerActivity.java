package io.voxlane.mic;

import android.content.Intent;
import android.graphics.Canvas;
import android.graphics.ImageFormat;
import android.graphics.Matrix;
import android.graphics.Paint;
import android.graphics.SurfaceTexture;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureRequest;
import android.hardware.camera2.params.StreamConfigurationMap;
import android.hardware.display.DisplayManager;
import android.media.Image;
import android.media.ImageReader;
import android.os.Bundle;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.SystemClock;
import android.util.Size;
import android.view.Display;
import android.view.Surface;
import android.view.TextureView;
import android.view.View;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import com.google.zxing.BinaryBitmap;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.ReaderException;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import java.util.Arrays;
import java.util.List;

/** Camera2 preview with a local luminance-only QR reader. No camera permission is needed after pairing. */
public final class ScannerActivity extends Screen implements TextureView.SurfaceTextureListener,
        DisplayManager.DisplayListener {
    private TextureView preview;
    private TextView hint;
    private Session current;
    private boolean foreground;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        ScrollView root = new ScrollView(this);
        LinearLayout body = box(false);
        root.addView(body, FULL, AUTO);
        int pad = dp(20);
        body.setPadding(pad, dp(36), pad, pad);
        put(body, center(getString(R.string.scan_title), 24, INK, true), FULL, AUTO, 0);
        hint = put(body, center(getString(R.string.scan_hint), 15, SUB, false), FULL, AUTO, 12);
        FrameLayout screen = put(body, new FrameLayout(this) {
            @Override protected void onMeasure(int width, int height) {
                int room = getResources().getDisplayMetrics().heightPixels - dp(228);
                int side = Math.min(MeasureSpec.getSize(width), Math.min(dp(430), Math.max(dp(190), room)));
                int exact = MeasureSpec.makeMeasureSpec(side, MeasureSpec.EXACTLY);
                super.onMeasure(exact, exact);
            }
        }, AUTO, AUTO, 26);
        preview = new TextureView(this);
        preview.setSurfaceTextureListener(this);
        screen.addView(preview, FULL, FULL);
        screen.addView(new View(this) {
            final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
            @Override protected void onDraw(Canvas canvas) {
                p.setStyle(Paint.Style.STROKE);
                p.setStrokeWidth(dp(4));
                p.setStrokeCap(Paint.Cap.ROUND);
                p.setColor(BLUE);
                for (int i = 0; i < 4; i++) {
                    canvas.drawLine(dp(12), dp(12), dp(42), dp(12), p);
                    canvas.drawLine(dp(12), dp(12), dp(12), dp(42), p);
                    canvas.rotate(90, getWidth()/2f, getHeight()/2f);
                }
            }
        }, FULL, FULL);
        int button = Math.min(dp(430), getResources().getDisplayMetrics().widthPixels - 2*pad);
        put(body, action(getString(R.string.manual), 0, PALE, INK, v -> finish()), button, AUTO, 24);
        show(root);
    }

    @Override protected void onResume() {
        super.onResume();
        foreground = true;
        getSystemService(DisplayManager.class).registerDisplayListener(this, null);
        openIfReady();
    }
    @Override protected void onPause() {
        foreground = false;
        getSystemService(DisplayManager.class).unregisterDisplayListener(this);
        closeCamera();
        super.onPause();
    }
    @Override public void onDisplayAdded(int id) { }
    @Override public void onDisplayRemoved(int id) { }
    @Override public void onDisplayChanged(int id) {
        // A 180-degree turn can keep both the activity and surface alive.
        Display display = preview.getDisplay();
        if (display != null && display.getDisplayId() == id && current != null) current.transform();
    }
    @Override public void onSurfaceTextureAvailable(SurfaceTexture t, int w, int h) { openIfReady(); }
    @Override public void onSurfaceTextureUpdated(SurfaceTexture t) { }
    @Override public void onSurfaceTextureSizeChanged(SurfaceTexture t, int w, int h) {
        if (current != null) current.transform();
    }
    @Override public boolean onSurfaceTextureDestroyed(SurfaceTexture t) { closeCamera(); return true; }

    private void closeCamera() {
        Session last = current;
        current = null;
        if (last != null) last.close();
    }

    private void openIfReady() {
        if (!foreground || current != null || !preview.isAvailable()) return;
        current = new Session();
        try { current.open(); }
        catch (Exception ex) { current.fail(); }
    }

    private static Size selectSize(StreamConfigurationMap map) {
        Size[] surfaces = map.getOutputSizes(SurfaceTexture.class);
        Size[] yuv = map.getOutputSizes(ImageFormat.YUV_420_888);
        if (surfaces == null || yuv == null) return null;
        List<Size> previews = Arrays.asList(surfaces);
        Size best = null;
        for (Size s : yuv) {
            if (!previews.contains(s) || s.getWidth() > 1920 || s.getHeight() > 1280) continue;
            if (best == null || Math.abs(s.getWidth() - 1280) < Math.abs(best.getWidth() - 1280)
                    || s.getWidth() == best.getWidth() && s.getHeight() > best.getHeight()) best = s;
        }
        return best;
    }

    private final class Session {
        private final HandlerThread thread = new HandlerThread("VoxLane-QR");
        private final Handler worker;
        private final QRCodeReader decoder = new QRCodeReader();
        private CameraDevice camera;
        private CameraCaptureSession stream;
        private ImageReader images;
        private Surface output;
        private Size buffer;
        private int sensorDegrees;
        private boolean focus;
        private volatile boolean closed;
        private boolean found;
        private long next;
        private byte[] luma;

        Session() { thread.start(); worker = new Handler(thread.getLooper()); }

        void fail() {
            runOnUiThread(() -> {
                if (current != this || closed) return;
                setResult(RESULT_CANCELED, new Intent().putExtra("unavailable", true));
                finish();
            });
        }

        void open() throws Exception {
            CameraManager manager = getSystemService(CameraManager.class);
            String[] cameras = manager.getCameraIdList();
            if (openFacing(manager, cameras, CameraCharacteristics.LENS_FACING_BACK)) return;
            if (openFacing(manager, cameras, CameraCharacteristics.LENS_FACING_FRONT)) return;
            fail();
        }

        private boolean openFacing(CameraManager manager, String[] cameras, int facing) throws Exception {
            for (String id : cameras) {
                CameraCharacteristics info = manager.getCameraCharacteristics(id);
                if (!Integer.valueOf(facing).equals(info.get(CameraCharacteristics.LENS_FACING))) continue;
                StreamConfigurationMap map = info.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
                if (map == null) continue;
                Size size = selectSize(map);
                if (size == null) continue;
                int w = size.getWidth(), h = size.getHeight();
                int[] modes = info.get(CameraCharacteristics.CONTROL_AF_AVAILABLE_MODES);
                if (modes != null) for (int mode : modes) {
                    if (mode == CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE) focus = true;
                }
                SurfaceTexture texture = preview.getSurfaceTexture();
                texture.setDefaultBufferSize(w, h);
                buffer = size;
                Integer angle = info.get(CameraCharacteristics.SENSOR_ORIENTATION);
                sensorDegrees = angle == null ? 0 : angle;
                transform();
                output = new Surface(texture);
                images = ImageReader.newInstance(w, h, ImageFormat.YUV_420_888, 3);
                images.setOnImageAvailableListener(this::read, worker);
                manager.openCamera(id, new CameraDevice.StateCallback() {
                    @Override public void onOpened(CameraDevice device) {
                        if (closed) { device.close(); return; }
                        camera = device;
                        configure();
                    }
                    @Override public void onError(CameraDevice device, int reason) { device.close(); fail(); }
                    @Override public void onDisconnected(CameraDevice device) { device.close(); fail(); }
                }, worker);
                return true;
            }
            return false;
        }

        void transform() {
            Display display = preview.getDisplay();
            int w = preview.getWidth(), h = preview.getHeight();
            if (display == null || buffer == null || w <= 0 || h <= 0) return;
            ScannerGeometry g = new ScannerGeometry(buffer.getWidth(), buffer.getHeight(),
                    sensorDegrees, display.getRotation() * 90, w, h);
            Matrix matrix = new Matrix();
            matrix.setScale(g.scaleX, g.scaleY, w / 2f, h / 2f);
            matrix.postRotate(g.rotation, w / 2f, h / 2f);
            preview.setTransform(matrix);
        }

        private void configure() {
            try {
                CaptureRequest.Builder request = camera.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW);
                request.addTarget(output);
                request.addTarget(images.getSurface());
                if (focus) request.set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE);
                camera.createCaptureSession(Arrays.asList(output, images.getSurface()), new CameraCaptureSession.StateCallback() {
                    @Override public void onConfigured(CameraCaptureSession session) {
                        if (closed) { session.close(); return; }
                        stream = session;
                        try { stream.setRepeatingRequest(request.build(), null, worker); }
                        catch (Exception ex) { fail(); }
                    }
                    @Override public void onConfigureFailed(CameraCaptureSession session) { fail(); }
                }, worker);
            } catch (Exception ex) { fail(); }
        }

        private void read(ImageReader reader) {
            if (closed) return;
            try (Image frame = reader.acquireLatestImage()) {
                if (frame == null || found || SystemClock.elapsedRealtime() < next) return;
                next = SystemClock.elapsedRealtime() + 140;
                int w = frame.getWidth(), h = frame.getHeight();
                Image.Plane y = frame.getPlanes()[0];
                int side = Math.min(w, h);
                if (luma == null || luma.length != side * side) luma = new byte[side * side];
                // YUV_420_888 always has a Y pixel stride of 1, but rows may contain padding.
                int edge = ScannerGeometry.copySquare(y.getBuffer(), w, h, y.getRowStride(), luma);
                PlanarYUVLuminanceSource gray = new PlanarYUVLuminanceSource(
                        luma, edge, edge, 0, 0, edge, edge, false);
                String code = decoder.decode(new BinaryBitmap(new HybridBinarizer(gray))).getText();
                if (Pairing.parse(code) == null) {
                    runOnUiThread(() -> {
                        if (current == this) hint.setText(getString(R.string.bad_qr));
                    });
                    return;
                }
                found = true;
                runOnUiThread(() -> {
                    if (current != this || closed) return;
                    setResult(RESULT_OK, new Intent().putExtra("code", code));
                    finish();
                });
            } catch (ReaderException ignored) {
                // No readable QR code in this frame.
            } catch (RuntimeException ex) {
                fail();
            } finally { decoder.reset(); }
        }

        void close() {
            closed = true;
            worker.post(() -> {
                if (stream != null) stream.close();
                if (camera != null) camera.close();
                if (images != null) images.close();
                if (output != null) output.release();
                thread.quitSafely();
            });
        }
    }
}
