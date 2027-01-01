package io.voxlane.mic;

import android.app.Dialog;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.res.ColorStateList;
import android.net.Uri;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.Gravity;
import android.view.View;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;

import io.voxlane.mic.UpdateManager.State;

import static io.voxlane.mic.Screen.*;
import static io.voxlane.mic.UpdateManager.State.*;

/** The manager owns the transfer. Activity instances only own their views. */
final class UpdateUi {
    private static final String AUTO_CHECK = "autoCheck", OPEN = "updatesOpen";
    private static final long INITIAL = 15_000L, INTERVAL = 6 * 60 * 60_000L;
    private static final Uri RELEASES = Uri.parse("https://github.com/CovERUshKA/VoxLane/releases/latest");
    // Keep the deadline through rotation and language changes, reset it on cold start.
    private static long nextCheck;

    private final MainActivity a;
    private final SharedPreferences prefs;
    private final UpdateManager manager;
    private final String current;
    private final TextView banner;
    private boolean automatic, reopen, permissionGranted;
    private Dialog dialog;
    private TextView status, primary, check, discard;
    private ProgressBar progress;
    private State displayed;
    private int percent;
    private boolean streaming;

    UpdateUi(MainActivity activity, SharedPreferences prefs, LinearLayout brand,
             LinearLayout content, Bundle saved) {
        this.a = activity;
        this.prefs = prefs;
        manager = UpdateManager.get(a);
        current = UpdateManager.currentVersion(a);
        automatic = prefs.getBoolean(AUTO_CHECK, true);
        reopen = saved != null && saved.getBoolean(OPEN);

        TextView version = a.put(brand, a.label("v" + current + "  ↓", 12, BLUE, true), FULL, AUTO, 0);
        version.setMinimumHeight(a.dp(18));
        version.setGravity(Gravity.CENTER_VERTICAL);
        version.setMaxLines(1);
        brand.setFocusable(true);
        brand.setBackground(a.ripple(BG, 10, 0));
        brand.setContentDescription("VoxLane " + current + " · " + a.getString(R.string.updates));
        brand.setOnClickListener(v -> open());

        banner = button(content, "", BLUE, ON_BLUE, 14, v -> open());
        banner.setVisibility(View.GONE);
        banner.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
    }

    void addSettingsRow(LinearLayout content) {
        LinearLayout row = a.put(content, a.box(true), FULL, AUTO, 14);
        row.setMinimumHeight(a.dp(56));
        row.setPadding(a.dp(18), a.dp(10), a.dp(18), a.dp(10));
        row.setBackground(a.ripple(SURFACE, 20, 0));
        row.setFocusable(true);
        row.setOnClickListener(v -> open());
        a.put(row, a.label(a.getString(R.string.updates), 16, INK, true), 0, AUTO, 0);
        a.put(row, a.label("v" + current, 14, SUB, false), AUTO, AUTO, 8);
        a.put(row, a.label("›", 24, BLUE, true), AUTO, AUTO, 12);
    }

    void save(Bundle saved) {
        saved.putBoolean(OPEN, dialog != null && dialog.isShowing());
    }

    void destroy() {
        if (dialog != null) dialog.dismiss();
    }

    boolean onActivityResult(int request, int result) {
        boolean fromSettings = manager.state == NEEDS_PERMISSION;
        if (!manager.onActivityResult(request, result)) return false;
        // Only continue the explicit Install action, never a download or a canceled installer.
        permissionGranted = fromSettings && manager.state == READY;
        return true;
    }

    void resume() {
        if (nextCheck == 0) nextCheck = SystemClock.elapsedRealtime() + INITIAL;
        displayed = null;
        if (reopen) {
            reopen = false;
            open();
        }
        if (permissionGranted) {
            permissionGranted = false;
            if (dialog != null && dialog.isShowing() && !MicService.running
                    && manager.state == READY && manager.canInstall(a)) manager.install(a);
        }
    }

    private void checkNow() {
        nextCheck = SystemClock.elapsedRealtime() + INTERVAL;
        manager.check();
        render();
    }

    // Driven by MainActivity's existing foreground-only UI tick. No timers or device wakeups.
    void tick() {
        if (automatic && SystemClock.elapsedRealtime() >= nextCheck && canCheck(manager.state))
            checkNow();
        else render();
    }

    private static boolean canCheck(State s) {
        return s != CHECKING && s != DOWNLOADING && s != VERIFYING
                && s != READY && s != NEEDS_PERMISSION && s != INSTALLING;
    }

    private TextView button(LinearLayout parent, String text, int bg, int fg, int gap,
                            View.OnClickListener tap) {
        TextView b = a.put(parent, a.center(text, 16, fg, true), FULL, AUTO, gap);
        b.setMinimumHeight(a.dp(48));
        b.setPadding(a.dp(12), a.dp(11), a.dp(12), a.dp(11));
        b.setBackground(a.ripple(bg, 16, 0));
        b.setFocusable(true);
        b.setOnClickListener(tap);
        return b;
    }

    private void open() {
        if (a.isFinishing() || a.isDestroyed() || (dialog != null && dialog.isShowing())) return;
        a.hideKeyboard();
        Dialog sheet = new Dialog(a, android.R.style.Theme_Material_Light_Dialog_NoActionBar);
        dialog = sheet;
        ScrollView scroll = new ScrollView(a);
        LinearLayout body = a.box(false);
        scroll.addView(body, FULL, AUTO);
        int pad = a.dp(20);
        body.setPadding(pad, a.dp(12), pad, a.dp(10));
        LinearLayout top = a.put(body, a.box(true), FULL, AUTO, 0);
        a.put(top, a.label(a.getString(R.string.updates), 22, INK, true), 0, AUTO, 0);
        TextView close = a.put(top, a.center("×", 24, SUB, false), a.dp(46), a.dp(46), 4);
        close.setBackground(a.ripple(SURFACE, 23, 0));
        close.setFocusable(true);
        close.setContentDescription(a.getString(R.string.update_close));
        close.setOnClickListener(v -> sheet.dismiss());
        a.put(body, a.label(a.getString(R.string.update_version, current), 14, SUB, false), FULL, AUTO, 2);
        status = a.put(body, a.label("", 15, BLUE, true), FULL, AUTO, 16);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        progress = a.put(body, new ProgressBar(a, null, android.R.attr.progressBarStyleHorizontal),
                FULL, a.dp(10), 8);
        progress.setProgressTintList(ColorStateList.valueOf(BLUE));
        progress.setProgressBackgroundTintList(ColorStateList.valueOf(LINE));
        primary = button(body, "", BLUE, ON_BLUE, 16, v -> act());
        check = button(body, a.getString(R.string.update_check), PALE, BLUE, 10, v -> {
            if (canCheck(manager.state)) checkNow();
        });
        discard = button(body, a.getString(R.string.update_discard), PALE, BLUE, 10, v -> {
            if (manager.state == READY || manager.state == NEEDS_PERMISSION) manager.cancel();
            render();
        });
        a.put(body, new View(a), FULL, a.dp(1), 18).setBackgroundColor(LINE);
        Switch toggle = a.option(body, a.getString(R.string.update_auto), AUTO_CHECK, true, 6);
        toggle.setOnCheckedChangeListener((v, on) -> {
            automatic = on;
            prefs.edit().putBoolean(AUTO_CHECK, on).apply();
            if (on) nextCheck = SystemClock.elapsedRealtime() + INITIAL;
        });
        a.put(body, a.label(a.getString(R.string.update_timing), 13, SUB, false), FULL, AUTO, 2);
        button(body, a.getString(R.string.update_notes) + "  ↗", SURFACE, BLUE, 10, v -> {
            try {
                a.startActivity(new Intent(Intent.ACTION_VIEW, RELEASES));
            } catch (ActivityNotFoundException | SecurityException ex) {
                Toast.makeText(a, R.string.update_browser, Toast.LENGTH_LONG).show();
            }
        });
        sheet.setContentView(scroll);
        sheet.getWindow().setBackgroundDrawable(a.panel(SURFACE, 26, 0));
        sheet.setCanceledOnTouchOutside(true);
        sheet.setOnDismissListener(d -> {
            if (dialog == d) {
                dialog = null;
                status = primary = check = discard = null;
                progress = null;
            }
        });
        sheet.show();
        int width = Math.min(a.dp(420), a.getResources().getDisplayMetrics().widthPixels - a.dp(32));
        sheet.getWindow().setLayout(width, AUTO);
        displayed = null;
        render();
    }

    private void act() {
        // Reject stale taps when, for example, Cancel has just changed into Install.
        if (displayed != manager.state) { render(); return; }
        switch (displayed) {
            case CHECKING: case DOWNLOADING: case VERIFYING:
                manager.cancel();
                break;
            case AVAILABLE: case CANCELED:
                manager.download();
                break;
            case READY: case NEEDS_PERMISSION:
                if (!MicService.running) manager.install(a);
                break;
            default: return;
        }
        render();
    }

    private void render() {
        State s = manager.state;
        int p = manager.progress;
        boolean live = MicService.running;
        if (s == displayed && live == streaming && (s != DOWNLOADING || p == percent)) return;
        displayed = s;
        streaming = live;
        percent = p;
        String version = manager.version;
        boolean install = s == READY || s == NEEDS_PERMISSION;
        boolean transfer = s == DOWNLOADING || s == VERIFYING;
        boolean retry = s == CANCELED && !version.isEmpty();
        boolean showBadge = install || transfer || retry || s == AVAILABLE;
        if (showBadge) {
            String title = a.getString(install ? R.string.update_ready : R.string.update_available, version);
            if (s == DOWNLOADING) title = a.getString(R.string.update_progress, p);
            if (s == VERIFYING) title = a.getString(R.string.update_verify);
            banner.setText(title + "   ›");
        }
        banner.setVisibility(showBadge ? View.VISIBLE : View.GONE);
        if (dialog == null || !dialog.isShowing()) return;

        String message = "";
        int action = 0;
        boolean error = false;
        switch (s) {
            case CHECKING:
                message = a.getString(R.string.update_checking);
                action = R.string.update_cancel;
                break;
            case CURRENT: message = a.getString(R.string.update_current); break;
            case AVAILABLE:
                message = a.getString(R.string.update_available, version);
                action = R.string.update_download;
                break;
            case DOWNLOADING: case VERIFYING:
                message = s == DOWNLOADING ? a.getString(R.string.update_progress, p)
                        : a.getString(R.string.update_verify);
                action = R.string.update_cancel;
                break;
            case READY: case NEEDS_PERMISSION:
                message = a.getString(R.string.update_ready, version) + "\n";
                if (live) message += a.getString(R.string.update_blocked);
                else {
                    boolean allowed = manager.canInstall(a);
                    message += a.getString(allowed ? R.string.update_confirm : R.string.update_permission);
                    action = allowed ? R.string.update_install : R.string.update_settings;
                }
                break;
            case INSTALLING: message = a.getString(R.string.update_confirm); break;
            case CANCELED:
                message = a.getString(R.string.update_canceled);
                if (retry) action = R.string.update_download;
                break;
            case NETWORK_ERROR: case INVALID_UPDATE: case INSTALL_ERROR:
                message = a.getString(s == NETWORK_ERROR ? R.string.update_network
                        : s == INVALID_UPDATE ? R.string.update_invalid : R.string.update_error);
                error = true;
                break;
            default: break;
        }
        status.setTextColor(error ? RED : BLUE);
        status.setText(message);
        status.setVisibility(message.isEmpty() ? View.GONE : View.VISIBLE);
        progress.setVisibility(transfer || s == CHECKING ? View.VISIBLE : View.GONE);
        progress.setIndeterminate(s == CHECKING || s == VERIFYING);
        if (s == DOWNLOADING) progress.setProgress(p);
        primary.setVisibility(action == 0 ? View.GONE : View.VISIBLE);
        if (action != 0) primary.setText(action);
        check.setVisibility(canCheck(s) ? View.VISIBLE : View.GONE);
        discard.setVisibility(install ? View.VISIBLE : View.GONE);
    }
}
