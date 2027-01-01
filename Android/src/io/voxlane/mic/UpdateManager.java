package io.voxlane.mic;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.content.pm.Signature;
import android.net.Uri;
import android.os.Build;
import android.provider.Settings;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.ScheduledFuture;
import java.util.concurrent.ScheduledThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;
import static io.voxlane.mic.UpdateProtocol.*;

/** Process-scoped state, so rotation neither restarts the download nor retains an Activity. */
final class UpdateManager {
    enum State {
        IDLE, CHECKING, CURRENT, AVAILABLE, DOWNLOADING, VERIFYING, READY, NEEDS_PERMISSION,
        INSTALLING, NETWORK_ERROR, INVALID_UPDATE, INSTALL_ERROR, CANCELED
    }

    private static final int SETTINGS = 1831, INSTALL = 1832;
    private static UpdateManager instance;
    private final Context app;
    private final ScheduledThreadPoolExecutor worker = executor(), timer = executor();
    private UpdateRequest pending;
    private ScheduledFuture<?> deadline;
    private Release release;
    private File staged;
    volatile State state = State.IDLE;
    volatile String version = "";
    volatile int progress;

    private static ScheduledThreadPoolExecutor executor() {
        ScheduledThreadPoolExecutor executor = new ScheduledThreadPoolExecutor(1);
        executor.setRemoveOnCancelPolicy(true);
        return executor;
    }

    static synchronized UpdateManager get(Context context) {
        if (instance == null) instance = new UpdateManager(context.getApplicationContext());
        return instance;
    }

    private UpdateManager(Context context) { app = context; }

    static String currentVersion(Context context) {
        try {
            return context.getPackageManager().getPackageInfo(APP, 0).versionName;
        } catch (PackageManager.NameNotFoundException e) {
            return "";
        }
    }

    synchronized void check() {
        if (pending != null || state == State.INSTALLING || staged != null) return;
        release = null;
        version = "";
        start(null);
    }

    synchronized void download() {
        if (pending != null || release == null || state == State.INSTALLING || staged != null) return;
        start(release);
    }

    private void start(Release target) {
        progress = 0;
        state = target == null ? State.CHECKING : State.DOWNLOADING;
        UpdateRequest request = new UpdateRequest();
        pending = request;
        deadline = timer.schedule(() -> {
            synchronized (this) {
                if (pending != request) return;
                pending = null;
                state = State.NETWORK_ERROR;
            }
            request.stop();
        }, target == null ? 40 : 180, TimeUnit.SECONDS);
        worker.execute(() -> {
            try {
                if (target == null) fetch(request);
                else download(request, target);
            } catch (JSONException | Invalid | PackageManager.NameNotFoundException e) {
                fail(request, State.INVALID_UPDATE);
            } catch (IOException e) {
                fail(request, State.NETWORK_ERROR);
            } catch (RuntimeException e) {
                fail(request, State.INVALID_UPDATE);
            }
        });
    }

    private synchronized void fail(UpdateRequest request, State reason) {
        if (request == pending) finish(reason);
    }

    private void finish(State result) {
        deadline.cancel(false);
        pending = null;
        state = result;
    }

    synchronized void cancel() {
        if (state == State.INSTALLING) return;
        if (pending != null) {
            UpdateRequest request = pending;
            deadline.cancel(false);
            pending = null;
            // disconnect() can block on some Android network stacks.
            timer.execute(request::stop);
        }
        discard();
        state = State.CANCELED;
    }

    private void discard() {
        if (staged != null) {
            staged.delete();
            staged = null;
        }
    }

    private void fetch(UpdateRequest request) throws IOException, JSONException {
        JSONObject root = new JSONObject(new String(request.read(null), StandardCharsets.UTF_8));
        Release next = new Release(root.getString("tag_name"), root.get("draft"), root.get("prerelease"));
        JSONArray assets = root.getJSONArray("assets");
        for (int i = 0; i < assets.length(); i++) {
            JSONObject asset = assets.getJSONObject(i);
            String name = asset.getString("name");
            if (APK.equals(name) || SUMS.equals(name)) {
                next.asset(name, asset.getString("state"), asset.getString("browser_download_url"),
                        asset.get("size"), asset.getString("digest"));
            }
        }
        next.complete();
        boolean available = newer(next.version, currentVersion(app));
        synchronized (this) {
            if (request != pending) return;
            if (available) {
                release = next;
                version = next.version;
            }
            finish(available ? State.AVAILABLE : State.CURRENT);
        }
    }

    private void download(UpdateRequest request, Release target)
            throws IOException, PackageManager.NameNotFoundException {
        target.verifySums(request.read(target.sums));
        File file = UpdateProvider.stage(app);
        try {
            try (FileOutputStream stream = new FileOutputStream(file)) {
                request.transfer(target.apk, stream, count -> {
                    synchronized (this) {
                        if (pending != request) throw new IOException();
                        progress = Math.toIntExact(100L * count / target.apk.size);
                    }
                });
            }
            synchronized (this) {
                if (pending != request) return;
                state = State.VERIFYING;
            }
            validateArchive(file, target);
            synchronized (this) {
                if (pending != request) return;
                staged = UpdateProvider.publish(file);
                finish(State.READY);
            }
        } finally {
            file.delete();
        }
    }

    @SuppressWarnings("deprecation")
    private void validateArchive(File file, Release target)
            throws Invalid, PackageManager.NameNotFoundException {
        PackageManager manager = app.getPackageManager();
        int flags = Build.VERSION.SDK_INT >= 28 ? PackageManager.GET_SIGNING_CERTIFICATES : PackageManager.GET_SIGNATURES;
        PackageInfo installed = manager.getPackageInfo(APP, flags);
        PackageInfo update = manager.getPackageArchiveInfo(file.getAbsolutePath(), flags);
        require(update != null && newer(target.version, installed.versionName));
        verifyPackage(update.packageName, target.version, update.versionName, code(update), code(installed),
                signer(update), signer(installed));
    }

    @SuppressWarnings("deprecation")
    private static long code(PackageInfo info) {
        return Build.VERSION.SDK_INT >= 28 ? info.getLongVersionCode() : info.versionCode;
    }

    @SuppressWarnings("deprecation")
    private static byte[] signer(PackageInfo info) throws Invalid {
        Signature[] signatures;
        if (Build.VERSION.SDK_INT >= 28) {
            require(info.signingInfo != null);
            // Require exactly the currently installed signer, not a certificate from past rotations.
            signatures = info.signingInfo.getApkContentsSigners();
        } else {
            signatures = info.signatures;
        }
        require(signatures != null && signatures.length == 1 && signatures[0] != null);
        return signatures[0].toByteArray();
    }

    boolean canInstall(Context context) {
        try {
            return context.getPackageManager().canRequestPackageInstalls();
        } catch (RuntimeException e) {
            return false;
        }
    }

    /** Called only by an explicit Install tap, or on its requested permission result. */
    @SuppressWarnings("deprecation")
    synchronized void install(Activity activity) {
        if (state != State.READY && state != State.NEEDS_PERMISSION) return;
        if (MicService.running || activity.isFinishing() || activity.isDestroyed()) return;
        try {
            if (staged == null || !staged.isFile() || staged.length() != release.apk.size) {
                discard();
                state = State.INVALID_UPDATE;
                return;
            }
            if (!canInstall(activity)) {
                state = State.NEEDS_PERMISSION;
                activity.startActivityForResult(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                        Uri.parse("package:" + APP)), SETTINGS);
                return;
            }
            // Only grant a temporary read of this immutable file to the interactive Android installer.
            Intent intent = new Intent(Intent.ACTION_INSTALL_PACKAGE)
                    .setDataAndType(UpdateProvider.uri(staged), UpdateProvider.MIME)
                    .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                    .putExtra(Intent.EXTRA_RETURN_RESULT, true);
            state = State.INSTALLING;
            activity.startActivityForResult(intent, INSTALL);
        } catch (RuntimeException e) {
            discard();
            state = State.INSTALL_ERROR;
        }
    }

    synchronized boolean onActivityResult(int requestCode, int resultCode) {
        if (requestCode == SETTINGS) {
            if (state == State.NEEDS_PERMISSION && canInstall(app)) state = State.READY;
            return true;
        }
        if (requestCode != INSTALL) return false;
        if (state == State.INSTALLING) {
            discard();
            if (resultCode == Activity.RESULT_OK) {
                release = null;
                version = "";
                state = State.CURRENT;
            } else {
                state = resultCode == Activity.RESULT_CANCELED ? State.CANCELED : State.INSTALL_ERROR;
            }
        }
        return true;
    }

}
