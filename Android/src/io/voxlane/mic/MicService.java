package io.voxlane.mic;

import android.Manifest;
import android.app.Activity;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.res.Configuration;
import android.content.res.Resources;
import android.net.wifi.WifiManager;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import java.io.IOException;
import io.voxlane.mic.VoxTransport.Failure;

/** Started only by a visible activity after a user action. No persistent pairing or capture. */
public final class MicService extends Service implements SharedPreferences.OnSharedPreferenceChangeListener {
    public static volatile boolean running, connected, muted, denoiseEnabled, listening;
    static volatile AudioRoute.State routeState = AudioRoute.State.PHONE;
    static volatile boolean foreground, trustedSession;
    public static volatile int sampleRate;
    public static volatile float peak, pcPeak;
    public static volatile int status = R.string.offline;
    public static volatile String error = "", host = "";
    static volatile long lastPcAudio;

    public static boolean hasPcAudio() {
        long stamp = lastPcAudio;
        return connected && listening && stamp != 0 && SystemClock.elapsedRealtime() - stamp < 1500;
    }

    private static final String CHANNEL = "voxlane.audio", STOP = "io.voxlane.mic.STOP";
    private static final int NOTICE = 210;
    private static volatile Session active;
    private final Handler main = new Handler(Looper.getMainLooper());
    private Session owner;

    private static final class Session {
        final VoxTransport.Pairing pairing;
        final int rate;
        final boolean denoise, listen;
        volatile int choice; // Low bit selects Bluetooth, a new value also permits an explicit retry.
        volatile boolean cancelled;
        volatile Thread worker;
        volatile VoxTransport link;

        Session(VoxTransport.Pairing pairing, int rate, boolean denoise, boolean listen, boolean headsetMic) {
            this.pairing = pairing;
            this.rate = rate;
            this.denoise = denoise;
            this.listen = listen;
            choice = headsetMic ? 1 : 0;
        }

        void cancel() {
            if (cancelled) return;
            cancelled = true;
            Thread thread = worker;
            if (thread != null) thread.interrupt();
            VoxTransport current = link;
            if (current != null) new Thread(current::close, "VoxLane-stop").start();
        }
    }

    static synchronized void start(Activity activity, Pairing pc, int rate, boolean denoise,
                                          boolean listen, boolean headsetMic, boolean startMuted) {
        if (active != null) return;
        trustedSession = pc.trusted;
        error = "";
        try {
            if (activity.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED)
                throw new Failure("mic_permission");
            if (rate != 48000 && rate != 24000 && rate != 16000)
                throw new Failure("bad_rate");
            if (headsetMic && (Build.VERSION.SDK_INT < 31 ||
                    activity.checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) != PackageManager.PERMISSION_GRANTED))
                throw new Failure("bt_required");
            active = new Session(new VoxTransport.Pairing(pc.ip, pc.key, pc.fingerprint), rate, denoise, listen, headsetMic);
            listening = listen;
            routeState = headsetMic ? AudioRoute.State.SWITCHING : AudioRoute.State.PHONE;
            muted = startMuted;
            host = pc.ip;
            running = true;
            status = R.string.joining;
            activity.startForegroundService(new Intent(activity, MicService.class));
            MicTile.refresh();
        } catch (Failure e) {
            reset(e.getMessage());
        } catch (RuntimeException e) {
            reset("start_help");
        }
    }

    public static synchronized void stop(Context context) {
        Session s = active;
        if (s == null) return;
        s.cancel();
        peak = 0;
        status = R.string.leaving;
        MicTile.refresh();
    }

    static synchronized boolean chooseMicrophone(boolean bluetooth) {
        Session s = active;
        if (s == null || s.cancelled) return false;
        s.choice = ((s.choice & ~1) + 2) | (bluetooth ? 1 : 0);
        synchronized (s) { s.notifyAll(); }
        return true;
    }

    public static synchronized void toggleMute() {
        Session s = active;
        if (s == null || s.cancelled) return;
        muted = !muted;
        peak = 0;
        synchronized (s) { s.notifyAll(); }
    }

    public static synchronized void clearError() {
        if (active == null) { error = ""; MicTile.refresh(); }
    }

    private static synchronized void reset(String message) {
        active = null;
        connected = muted = denoiseEnabled = listening = false;
        routeState = AudioRoute.State.PHONE;
        peak = pcPeak = sampleRate = 0;
        lastPcAudio = 0;
        host = "";
        error = message;
        status = R.string.offline;
        foreground = running = false;
        MicTile.refresh();
    }

    @Override public IBinder onBind(Intent intent) { return null; }

    @Override public void onCreate() {
        super.onCreate();
        if (Build.VERSION.SDK_INT < 33)
            I18n.preferences(this).registerOnSharedPreferenceChangeListener(this);
    }

    @Override public void onSharedPreferenceChanged(SharedPreferences preferences, String key) {
        if (I18n.KEY.equals(key)) refreshLanguage();
    }

    @Override public void onConfigurationChanged(Configuration configuration) {
        super.onConfigurationChanged(configuration);
        refreshLanguage();
    }

    private void configureChannel() {
        String title = I18n.strings(this).getString(R.string.microphone);
        NotificationChannel channel = new NotificationChannel(CHANNEL, title, NotificationManager.IMPORTANCE_LOW);
        channel.setSound(null, null);
        getSystemService(NotificationManager.class).createNotificationChannel(channel);
    }

    private void refreshLanguage() {
        if (owner == null || owner != active || owner.cancelled) return;
        try {
            configureChannel();
            getSystemService(NotificationManager.class).notify(NOTICE, notification());
        } catch (RuntimeException ignored) { } // Notifications can be disabled.
    }

    @Override public int onStartCommand(Intent intent, int flags, int startId) {
        Session s = active;
        if (s == null) {
            stopSelf();
            return START_NOT_STICKY;
        }
        if (intent != null && STOP.equals(intent.getAction())) stop(this);
        if (s.worker != null) return START_NOT_STICKY;
        owner = s;
        try {
            configureChannel();
            startForeground(NOTICE, notification());
            foreground = true;
            s.worker = new Thread(() -> runSession(s), "VoxLane-microphone");
            s.worker.start();
        } catch (RuntimeException ex) {
            finishSession(s, "start_help");
        }
        return START_NOT_STICKY;
    }

    @Override public void onDestroy() {
        if (Build.VERSION.SDK_INT < 33)
            I18n.preferences(this).unregisterOnSharedPreferenceChangeListener(this);
        if (owner != null && owner == active) owner.cancel();
        super.onDestroy();
    }

    private Notification notification() {
        Resources strings = I18n.strings(this);
        PendingIntent stop = PendingIntent.getService(this, 1, new Intent(this, MicService.class)
                .setAction(STOP), PendingIntent.FLAG_IMMUTABLE);
        Notification.Builder builder = new Notification.Builder(this, CHANNEL)
                .setSmallIcon(R.drawable.ic_notification)
                .setContentTitle("VoxLane")
                .setContentText(strings.getString(status))
                .setOngoing(true)
                .setOnlyAlertOnce(true)
                .setCategory(Notification.CATEGORY_SERVICE)
                .addAction(new Notification.Action.Builder(null, strings.getString(R.string.stop), stop).build());
        Intent launch = getPackageManager().getLaunchIntentForPackage(getPackageName());
        if (launch != null) builder.setContentIntent(PendingIntent.getActivity(this, 0, launch,
                PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT));
        return builder.build();
    }

    private void update(Session s, int text) {
        if (s.cancelled) return;
        status = text;
        main.post(() -> {
            if (active == s && !s.cancelled) {
                MicTile.refresh();
                try { getSystemService(NotificationManager.class).notify(NOTICE, notification()); }
                catch (RuntimeException ignored) { } // Notifications can be disabled by the user.
            }
        });
    }

    private void finishSession(Session s, String reason) {
        if (active != s) return;
        stopForeground(STOP_FOREGROUND_REMOVE);
        stopSelf();
        reset(s.cancelled ? "" : reason);
    }

    @SuppressWarnings("deprecation")
    private void runSession(Session s) {
        PowerManager.WakeLock cpu = null;
        WifiManager.WifiLock wifi = null;
        String failure = "";
        try {
            cpu = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK,
                    "VoxLane:audio");
            cpu.acquire();
            try {
                WifiManager manager = getApplicationContext().getSystemService(WifiManager.class);
                if (manager != null) {
                    wifi = manager.createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "VoxLane:wifi");
                    wifi.acquire();
                }
            } catch (RuntimeException ignored) { } // Also works on USB tethering without Wi-Fi.
            if (!s.cancelled) stream(s);
        } catch (Failure e) {
            failure = e.getMessage();
        } catch (SecurityException e) {
            failure = "mic_permission";
        } catch (InterruptedException ignored) {
            Thread.currentThread().interrupt();
        } catch (RuntimeException e) {
            failure = "start_failed";
        } finally {
            try { if (wifi != null && wifi.isHeld()) wifi.release(); } catch (RuntimeException ignored) { }
            try { if (cpu != null && cpu.isHeld()) cpu.release(); } catch (RuntimeException ignored) { }
            String result = failure;
            main.post(() -> finishSession(s, result));
        }
    }

    private void stream(Session s) throws Failure, InterruptedException {
        long deadline = 0;
        boolean onceConnected = false;
        sampleRate = PhoneAudio.chooseRate(s.rate);
        while (!s.cancelled) {
            try (PhoneAudio audio = new PhoneAudio(this, sampleRate, s.denoise, s.listen);
                 VoxTransport transport = new VoxTransport()) {
                s.link = transport;
                if (s.cancelled) return;
                transport.connect(s.pairing, sampleRate, audio.playback);
                if (s.cancelled) return;
                onceConnected = connected = true;
                deadline = 0;
                transmit(s, transport, audio);
            } catch (IOException e) {
                if (s.cancelled) return;
                if (s.link != null && s.link.playbackError() != null) throw s.link.playbackError();
                if (!onceConnected) throw new Failure("unreachable");
                if (deadline == 0) deadline = SystemClock.elapsedRealtime() + 12000;
                update(s, R.string.reconnect);
            } catch (Failure e) {
                if (!e.temporary || deadline == 0) throw e;
            } finally {
                connected = false;
                peak = 0;
                s.link = null;
            }
            if (deadline != 0 && !s.cancelled) {
                Thread.sleep(650);
                if (SystemClock.elapsedRealtime() >= deadline) throw new Failure("lost");
            }
        }
    }

    private void transmit(Session s, VoxTransport transport, PhoneAudio audio)
            throws IOException, InterruptedException {
        AudioRoute route = new AudioRoute(audio);
        short[] frame = new short[audio.rate / 100];
        int choice = -1, offset = 0;
        long lastSample = 0, retryAt = 0, nextSilence = 0;
        while (!s.cancelled) {
            int requested = s.choice;
            boolean paused = muted;
            long now = SystemClock.elapsedRealtime();
            if (requested != choice) {
                choice = requested;
                route.request((choice & 1) != 0);
                retryAt = 0;
            }
            boolean previouslyHeadset = route.usingHeadset();
            route.tick(now, paused, audio.changed());
            if (previouslyHeadset != route.usingHeadset()) retryAt = 0;
            if (paused) {
                if (audio.recording()) audio.closeInput();
                retryAt = 0;
            } else if (!audio.recording() && now >= retryAt) {
                offset = 0;
                if (audio.startInput()) {
                    lastSample = SystemClock.elapsedRealtime();
                    retryAt = 0;
                } else {
                    if (!route.switching()) route.fail(now);
                    retryAt = now + (route.switching() ? 200 : 550);
                }
            }

            // The mic and playback are disposable. Neither changing nor losing a
            // device changes the negotiated sample rate, mute flag or TLS session.
            boolean recovering = !paused && !audio.recording() && !route.switching();
            int message = paused ? (s.listen ? R.string.listen_muted : R.string.muted_status)
                    : recovering ? R.string.mic_retry
                    : route.switching() ? R.string.bt_switching
                    : s.listen ? R.string.duplex : R.string.streaming;
            if (message != status || routeState != route.state()) {
                routeState = route.state();
                update(s, message);
            }
            if (paused || recovering || route.switching()) {
                offset = 0;
                peak = 0;
                if (now >= nextSilence) {
                    transport.sendMuted();
                    nextSilence = now + 240;
                }
            } else nextSilence = 0;
            if (paused || !audio.recording()) {
                synchronized (s) {
                    if (!s.cancelled && paused == muted && choice == s.choice) s.wait(100);
                }
                continue;
            }

            int n = audio.read(frame, offset);
            if (n < 0 || (n == 0 && now - lastSample > 1500)) {
                audio.closeInput();
                if (route.usingHeadset() && !route.switching()) route.fail(now);
                retryAt = now + 120;
                continue;
            }
            if (n == 0) {
                Thread.sleep(3);
                continue;
            }
            lastSample = now;
            if (route.switching()) continue; // Drain unverified samples during SCO/LE negotiation.
            offset += n;
            if (offset == frame.length) {
                if (!s.cancelled && !muted && choice == s.choice)
                    peak = Math.max(peak * 0.88f, transport.send(frame));
                offset = 0;
            }
        }
    }
}
