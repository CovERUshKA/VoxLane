package io.voxlane.mic;

import android.Manifest;
import android.app.Activity;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.res.Configuration;
import android.content.res.Resources;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.media.audiofx.NoiseSuppressor;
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
    public static volatile boolean running, connected, muted, denoiseEnabled, listening, headset;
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
    private BroadcastReceiver unplugged;

    private static final class Session {
        final VoxTransport.Pairing pairing;
        final int rate;
        final boolean denoise, listen, headsetMic;
        volatile boolean cancelled;
        volatile String stopReason = "";
        volatile Thread worker;
        volatile VoxTransport link;

        Session(VoxTransport.Pairing pairing, int rate, boolean denoise, boolean listen, boolean headsetMic) {
            this.pairing = pairing;
            this.rate = rate;
            this.denoise = denoise;
            this.listen = listen;
            this.headsetMic = headsetMic;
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
            headset = headsetMic;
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
        connected = muted = denoiseEnabled = listening = headset = false;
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
            if (s.listen || s.headsetMic) {
                unplugged = new BroadcastReceiver() {
                    @Override public void onReceive(Context ctx, Intent i) {
                        if (active == s && AudioManager.ACTION_AUDIO_BECOMING_NOISY.equals(i.getAction())) {
                            s.stopReason = "unplugged";
                            s.cancel();
                        }
                    }
                };
                IntentFilter filter = new IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY);
                if (Build.VERSION.SDK_INT >= 33) registerReceiver(unplugged, filter, Context.RECEIVER_NOT_EXPORTED);
                else registerReceiver(unplugged, filter);
            }
            s.worker = new Thread(() -> runSession(s), "VoxLane-microphone");
            s.worker.start();
        } catch (RuntimeException ex) {
            finishSession(s, "start_help");
        }
        return START_NOT_STICKY;
    }

    private void unregisterAudioListener() {
        if (unplugged == null) return;
        try { unregisterReceiver(unplugged); } catch (IllegalArgumentException ignored) { }
        unplugged = null;
    }

    @Override public void onDestroy() {
        if (Build.VERSION.SDK_INT < 33)
            I18n.preferences(this).unregisterOnSharedPreferenceChangeListener(this);
        unregisterAudioListener();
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
        unregisterAudioListener();
        stopForeground(STOP_FOREGROUND_REMOVE);
        stopSelf();
        reset(s.cancelled ? s.stopReason : reason);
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
            try (PhoneAudio route = new PhoneAudio(this)) {
                if (s.headsetMic && !s.cancelled) route.chooseHeadset();
                if (!s.cancelled) stream(s, route);
            }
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

    private void stream(Session s, PhoneAudio route) throws Failure, InterruptedException {
        long deadline = 0;
        boolean onceConnected = false;
        try (Capture mic = new Capture(s)) {
            route.preferInput(mic.record);
            sampleRate = mic.rate;
            while (!s.cancelled) {
                try (PhoneAudio.Playback playback = s.listen ? new PhoneAudio.Playback(s.headsetMic) : null;
                     VoxTransport transport = new VoxTransport()) {
                    s.link = transport;
                    if (s.cancelled) return;
                    transport.connect(s.pairing, mic.rate, playback);
                    if (s.cancelled) return;
                    onceConnected = connected = true;
                    deadline = 0;
                    mic.transmit(s, transport, route);
                } catch (IOException e) {
                    if (s.cancelled) return;
                    if (s.link != null && s.link.playbackError() != null) throw s.link.playbackError();
                    if (!onceConnected)
                        throw new Failure("unreachable");
                    if (deadline == 0) deadline = SystemClock.elapsedRealtime() + 12000;
                    update(s, R.string.reconnect);
                } catch (Failure e) {
                    // A receiver can still be releasing the previous connection after Wi-Fi loss.
                    if (!e.temporary || deadline == 0) throw e;
                } finally {
                    connected = false;
                    peak = 0;
                    s.link = null;
                    mic.pause();
                }
                if (deadline != 0 && !s.cancelled) {
                    Thread.sleep(650);
                    if (SystemClock.elapsedRealtime() >= deadline)
                        throw new Failure("lost");
                }
            }
        }
    }

    private final class Capture implements AutoCloseable {
        private final AudioRecord record;
        private final int rate;
        private final short[] frame;
        private NoiseSuppressor suppressor;
        private boolean recording;

        Capture(Session s) throws Failure {
            record = openRecord(s);
            rate = record.getSampleRate();
            frame = new short[rate / 100];
            try {
                if (s.denoise && NoiseSuppressor.isAvailable()) {
                    suppressor = NoiseSuppressor.create(record.getAudioSessionId());
                    if (suppressor != null) {
                        suppressor.setEnabled(true);
                        denoiseEnabled = suppressor.getEnabled();
                    }
                }
            } catch (RuntimeException ignored) { } // Optional OEM effect.
        }

        private AudioRecord openRecord(Session s) throws Failure {
            int voice = s.headsetMic ? MediaRecorder.AudioSource.VOICE_COMMUNICATION
                    : s.denoise ? MediaRecorder.AudioSource.MIC : MediaRecorder.AudioSource.VOICE_RECOGNITION;
            int mono = AudioFormat.CHANNEL_IN_MONO, pcm = AudioFormat.ENCODING_PCM_16BIT;
            for (int hz : new int[]{s.rate, 48000, 44100, 16000}) {
                int min = AudioRecord.getMinBufferSize(hz, mono, pcm);
                if (min <= 0) continue;
                for (int source : new int[]{voice, MediaRecorder.AudioSource.MIC}) {
                    try {
                        AudioRecord candidate = new AudioRecord(source, hz, mono, pcm,
                                Math.max(2 * min, (hz / 100) * 2 * 4));
                        if (candidate.getState() == AudioRecord.STATE_INITIALIZED) return candidate;
                        candidate.release();
                    } catch (IllegalArgumentException | IllegalStateException ignored) { }
                }
            }
            throw new Failure("mic_unavailable");
        }

        void transmit(Session s, VoxTransport transport, PhoneAudio route)
                throws IOException, Failure, InterruptedException {
            boolean paused = false;
            int frames = 0;
            int waitingForBluetooth = 0;
            while (!s.cancelled) {
                if (muted) {
                    if (!paused) {
                        pause();
                        paused = true;
                        update(s, s.listen ? R.string.listen_muted : R.string.muted_status);
                    }
                    transport.sendMuted();
                    synchronized (s) { if (muted && !s.cancelled) s.wait(250); }
                    continue;
                }
                if (!recording) {
                    try { record.startRecording(); }
                    catch (IllegalStateException ex) { throw new Failure("mic_failed"); }
                    recording = record.getRecordingState() == AudioRecord.RECORDSTATE_RECORDING;
                    if (!recording) throw new Failure("mic_busy");
                    paused = false;
                    frames = 0;
                    waitingForBluetooth = 0;
                    update(s, s.listen ? R.string.duplex : R.string.streaming);
                }
                int n = 0;
                while (n < frame.length && !s.cancelled && !muted) {
                    int got = record.read(frame, n, frame.length - n, AudioRecord.READ_BLOCKING);
                    if (got <= 0) throw new Failure("disconnected");
                    n += got;
                }
                if (n == frame.length && !s.cancelled && !muted) {
                    if (s.headsetMic && frames % 25 == 0 && !route.inputReady(record)) {
                        // Some phones complete the Bluetooth route shortly after starting capture.
                        // Keep the connection alive but never transmit these fallback mic samples.
                        if (waitingForBluetooth >= 150)
                            throw new Failure("bt_failed");
                        if (waitingForBluetooth++ % 25 == 0) transport.sendMuted();
                        peak = 0;
                        continue;
                    }
                    ++frames;
                    waitingForBluetooth = 0;
                    peak = Math.max(peak * 0.88f, transport.send(frame));
                }
            }
        }

        void pause() {
            if (recording) {
                try { record.stop(); } catch (IllegalStateException ignored) { }
                recording = false;
            }
            peak = 0;
        }

        @Override public void close() {
            pause();
            if (suppressor != null) suppressor.release();
            record.release();
        }
    }
}
