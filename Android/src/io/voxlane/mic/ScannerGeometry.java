package io.voxlane.mic;

import java.nio.ByteBuffer;

/** Camera2's TextureView and ImageReader receive different transforms. */
final class ScannerGeometry {
    final float scaleX, scaleY;
    final int rotation;

    ScannerGeometry(int w, int h, int sensorDegrees, int displayDegrees, int viewW, int viewH) {
        // TextureView already applies sensor rotation and front-camera mirroring.
        // Undo its stretch to the bounds before rotating around the view center.
        boolean swapped = sensorDegrees % 180 != 0;
        int textureW = swapped ? h : w, textureH = swapped ? w : h;
        boolean sideways = displayDegrees % 180 != 0;
        float fill = Math.max((float) viewW / (sideways ? textureH : textureW),
                              (float) viewH / (sideways ? textureW : textureH));
        scaleX = fill * textureW / viewW;
        scaleY = fill * textureH / viewH;
        rotation = -displayDegrees;
    }

    // ImageReader sees unmirrored sensor pixels. The center square is invariant
    // under quarter turns and reflection, and ZXing reads QR in any orientation.
    static int copySquare(ByteBuffer y, int w, int h, int stride, byte[] out) {
        int edge = Math.min(w, h);
        int start = y.position() + (h - edge) / 2 * stride + (w - edge) / 2;
        for (int row = 0; row < edge; row++) {
            y.position(start + row * stride);
            y.get(out, row * edge, edge);
        }
        return edge;
    }
}
