package io.voxlane.mic;

import android.Manifest;
import android.app.KeyguardManager;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.os.Build;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.Gravity;
import android.widget.LinearLayout;
import android.widget.Toast;

/** Only launched by the protected tile. Android requires a visible app to start mic capture. */
public final class TileStartActivity extends Screen {
    private TrustedPc record;
    private boolean resumed, started;
    private long deadline;
    private LinearLayout body;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null || !MicTile.takeTap() || MicService.running) { finish(); return; }
        deadline = SystemClock.elapsedRealtime() + 15000;
        body = box(false);
        body.setGravity(Gravity.CENTER);
        put(body, center("VoxLane", 25, INK, true), FULL, AUTO, 0);
        put(body, center(getString(R.string.joining), 16, BLUE, true), FULL, AUTO, 14);
        show(body);
        record = new TrustedPc(this);
        record.observe(event -> proceed());
    }

    @Override protected void onResume() { super.onResume(); resumed = true; proceed(); }
    @Override public void onWindowFocusChanged(boolean focus) {
        super.onWindowFocusChanged(focus);
        if (focus) proceed();
    }

    @Override protected void onPause() {
        resumed = false;
        if (!isFinishing()) finish();
        super.onPause();
    }

    @Override protected void onDestroy() {
        if (record != null) record.observe(null);
        super.onDestroy();
    }

    private void proceed() {
        if (started || !resumed || isFinishing() || !hasWindowFocus() || record == null || record.busy) return;
        started = true;
        if (MicService.running || SystemClock.elapsedRealtime() >= deadline ||
                getSystemService(KeyguardManager.class).isKeyguardLocked()) { finish(); return; }
        Pairing p = record.saved;
        if (p == null || !p.trusted) { openApp(R.string.tile_setup); return; }
        SharedPreferences prefs = I18n.preferences(this);
        boolean headset = Build.VERSION.SDK_INT >= 31 && prefs.getBoolean("bluetooth", false);
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED ||
                (headset && checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) != PackageManager.PERMISSION_GRANTED)) {
            openApp(R.string.tile_permission);
            return;
        }
        MicService.start(this, p, prefs.getInt("rate", 48000),
                prefs.getBoolean("noise", true), prefs.getBoolean("listen", true),
                headset, prefs.getBoolean("startMuted", false));
        // Stay visible until startForeground has actually succeeded.
        deadline = SystemClock.elapsedRealtime() + 5000;
        body.postDelayed(this::returnWhenStarted, 120);
    }

    private void returnWhenStarted() {
        if (isFinishing() || !resumed) return;
        if (!MicService.running) { openApp(R.string.start_help); return; }
        if (MicService.foreground || SystemClock.elapsedRealtime() >= deadline) { finish(); return; }
        body.postDelayed(this::returnWhenStarted, 100);
    }

    private void openApp(int message) {
        Toast.makeText(this, message, Toast.LENGTH_LONG).show();
        startActivity(new Intent(this, MainActivity.class)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP));
        finish();
    }
}
