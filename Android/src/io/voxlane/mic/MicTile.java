package io.voxlane.mic;

import android.app.PendingIntent;
import android.content.Intent;
import android.content.res.Resources;
import android.os.Build;
import android.os.SystemClock;
import android.service.quicksettings.Tile;
import android.service.quicksettings.TileService;
import android.widget.Toast;

/** Passive tile: System UI binds it afresh when the shade opens, even after process death. */
public final class MicTile extends TileService {
    private static MicTile listening;
    private static long pendingTap;

    @Override public void onStartListening() {
        super.onStartListening();
        listening = this;
        refresh();
    }

    @Override public void onStopListening() {
        if (listening == this) listening = null;
        super.onStopListening();
    }

    @Override public void onDestroy() {
        if (listening == this) listening = null;
        super.onDestroy();
    }

    static void refresh() {
        if (listening == null) return;
        try {
            Tile tile = listening.getQsTile();
            if (tile == null) return;
            Resources strings = I18n.strings(listening);
            boolean active = MicService.running && MicService.status != R.string.leaving;
            String label = strings.getString(R.string.tile_label);
            String status = strings.getString(active ? MicService.status :
                    MicService.error.isEmpty() ? R.string.offline : R.string.tile_error);
            tile.setState(active ? Tile.STATE_ACTIVE : Tile.STATE_INACTIVE);
            tile.setLabel(label);
            tile.setContentDescription(label + " · " + status);
            if (Build.VERSION.SDK_INT >= 29) tile.setSubtitle(status);
            tile.updateTile();
        } catch (RuntimeException ignored) { } // System UI may have just unbound.
    }

    @Override public void onClick() {
        super.onClick();
        if (MicService.running) {
            pendingTap = 0;
            MicService.stop(this);
        } else if (isLocked()) unlockAndRun(this::launch);
        else launch();
    }

    // Nothing in MainActivity's exported intent or extras can authorize recording.
    static boolean takeTap() {
        boolean valid = pendingTap > SystemClock.elapsedRealtime();
        pendingTap = 0;
        return valid;
    }

    @SuppressWarnings("deprecation")
    private void launch() {
        if (MicService.running || isLocked()) return;
        Intent intent = new Intent(this, TileStartActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        pendingTap = SystemClock.elapsedRealtime() + 15000;
        try {
            if (Build.VERSION.SDK_INT >= 34) {
                PendingIntent click = PendingIntent.getActivity(this, 130, intent,
                        PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_ONE_SHOT | PendingIntent.FLAG_CANCEL_CURRENT);
                startActivityAndCollapse(click);
            } else startActivityAndCollapse(intent);
        } catch (RuntimeException ignored) {
            pendingTap = 0;
            Toast.makeText(this, I18n.strings(this).getString(R.string.start_help), Toast.LENGTH_LONG).show();
        }
    }
}
