package io.voxlane.mic;

import android.content.Context;
import android.media.AudioAttributes;
import android.media.AudioDeviceCallback;
import android.media.AudioDeviceInfo;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioRecord;
import android.media.AudioTrack;
import android.media.MediaRecorder;
import android.media.audiofx.NoiseSuppressor;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import java.nio.ByteBuffer;
import java.util.concurrent.atomic.AtomicBoolean;
import io.voxlane.mic.VoxTransport.Failure;

/** Android audio resources owned by one connection. Device changes never close the socket. */
final class PhoneAudio implements AudioRoute.Devices, AutoCloseable {
    private final AudioManager manager;
    private final Handler main = new Handler(Looper.getMainLooper());
    private final AtomicBoolean changed = new AtomicBoolean();
    private final boolean denoise;
    final int rate;
    final Playback playback;
    private AudioDeviceInfo headset;
    private AudioRecord record;
    private NoiseSuppressor suppressor;
    private boolean modeChanged, selected, observing;
    private Runnable removeListener;

    private static boolean bluetooth(AudioDeviceInfo d) {
        return d != null && (d.getType() == AudioDeviceInfo.TYPE_BLE_HEADSET ||
                d.getType() == AudioDeviceInfo.TYPE_BLUETOOTH_SCO);
    }

    private final android.media.AudioRouting.OnRoutingChangedListener routing = router -> changed.set(true);
    private final AudioDeviceCallback callback = new AudioDeviceCallback() {
        @Override public void onAudioDevicesAdded(AudioDeviceInfo[] devices) { changed.set(true); }
        @Override public void onAudioDevicesRemoved(AudioDeviceInfo[] devices) {
            changed.set(true);
            // Media can be routed to A2DP even with the built-in mic selected.
            for (AudioDeviceInfo d : devices) {
                if (d.isSink() && (bluetooth(d) || d.getType() == AudioDeviceInfo.TYPE_BLUETOOTH_A2DP)) {
                    if (playback != null) playback.invalidate();
                    break;
                }
            }
        }
    };

    PhoneAudio(Context context, int rate, boolean denoise, boolean listen) {
        this.manager = context.getSystemService(AudioManager.class);
        this.rate = rate;
        this.denoise = denoise;
        playback = listen ? new Playback() : null;
        try {
            manager.registerAudioDeviceCallback(callback, main);
            observing = true;
            if (Build.VERSION.SDK_INT >= 31) removeListener = watchCommunication();
        } catch (RuntimeException ignored) { } // Periodic verification still works.
    }

    private Runnable watchCommunication() {
        AudioManager.OnCommunicationDeviceChangedListener listener = d -> changed.set(true);
        manager.addOnCommunicationDeviceChangedListener(main::post, listener);
        return () -> manager.removeOnCommunicationDeviceChangedListener(listener);
    }

    boolean changed() { return changed.getAndSet(false); }

    @Override public int candidate(int skip) {
        if (Build.VERSION.SDK_INT < 31) return 0;
        try {
            int best = 0;
            AudioDeviceInfo current = manager.getCommunicationDevice();
            for (AudioDeviceInfo d : manager.getAvailableCommunicationDevices()) {
                if (!d.isSink() || !bluetooth(d) || d.getId() == skip) continue;
                if (current != null && d.getId() == current.getId()) return d.getId();
                if (best == 0 || d.getType() == AudioDeviceInfo.TYPE_BLE_HEADSET) best = d.getId();
            }
            return best;
        } catch (RuntimeException e) { return 0; }
    }

    private AudioDeviceInfo find(int id) {
        if (Build.VERSION.SDK_INT >= 31) {
            try {
                for (AudioDeviceInfo d : manager.getAvailableCommunicationDevices())
                    if (d.getId() == id && d.isSink() && bluetooth(d)) return d;
            } catch (RuntimeException ignored) { }
        }
        return null;
    }

    @Override public boolean present(int id) { return find(id) != null; }

    @Override public boolean inCall() {
        try { return manager.getMode() != AudioManager.MODE_NORMAL && !modeChanged; }
        catch (RuntimeException e) { return true; }
    }

    @Override public boolean select(int id) {
        if (Build.VERSION.SDK_INT < 31) return false;
        headset = find(id);
        if (headset == null) return false;
        closeInput();
        try {
            manager.setMode(AudioManager.MODE_IN_COMMUNICATION);
            modeChanged = true;
            selected = manager.setCommunicationDevice(headset);
            if (selected && playback != null) playback.route(true);
            return selected;
        } catch (RuntimeException e) { return false; }
    }

    @Override public boolean active(int id, boolean needInput) {
        if (Build.VERSION.SDK_INT < 31) return false;
        try {
            AudioDeviceInfo output = manager.getCommunicationDevice();
            if (output == null || output.getId() != id) return false;
            if (!needInput) return true;
            AudioDeviceInfo input = record == null ? null : record.getRoutedDevice();
            return bluetooth(input) && sameHeadset(input, output);
        } catch (RuntimeException e) { return false; }
    }

    private static boolean sameHeadset(AudioDeviceInfo input, AudioDeviceInfo output) {
        // Input and output have different port IDs. Some drivers redact addresses.
        String a = input.getAddress(), b = output.getAddress();
        return a.isEmpty() || b.isEmpty() || a.equalsIgnoreCase(b);
    }

    @Override public void preferHeadsetInput() {
        if (headset == null || record == null) return;
        try {
            // Let the platform choose its matching source first. Pin only a matching
            // input if the OEM left an active voice recorder on the built-in mic.
            if (bluetooth(record.getRoutedDevice())) return;
            for (AudioDeviceInfo d : manager.getDevices(AudioManager.GET_DEVICES_INPUTS)) {
                if (d.getType() == headset.getType() && sameHeadset(d, headset)) {
                    record.setPreferredDevice(d);
                    return;
                }
            }
        } catch (RuntimeException ignored) { }
    }

    @Override public void phone() {
        closeInput();
        headset = null;
        if (Build.VERSION.SDK_INT >= 31 && selected) {
            try { manager.clearCommunicationDevice(); } catch (RuntimeException ignored) { }
        }
        selected = false;
        if (modeChanged) {
            try { manager.setMode(AudioManager.MODE_NORMAL); } catch (RuntimeException ignored) { }
            modeChanged = false;
        }
        // USAGE_MEDIA goes to the speaker after unplug and preserves stereo with headphones.
        if (playback != null) playback.route(false);
    }

    @Override public void close() {
        if (removeListener != null) {
            try { removeListener.run(); } catch (RuntimeException ignored) { }
        }
        if (observing) {
            try { manager.unregisterAudioDeviceCallback(callback); } catch (RuntimeException ignored) { }
        }
        if (playback != null) playback.close();
        phone();
    }

    static int chooseRate(int requested) throws Failure {
        for (int hz : new int[]{requested, 48000, 44100, 16000})
            if (AudioRecord.getMinBufferSize(hz, AudioFormat.CHANNEL_IN_MONO,
                    AudioFormat.ENCODING_PCM_16BIT) > 0) return hz;
        throw new Failure("mic_unavailable");
    }

    boolean recording() { return record != null; }

    boolean startInput() {
        int voice = headset != null ? MediaRecorder.AudioSource.VOICE_COMMUNICATION :
                denoise ? MediaRecorder.AudioSource.MIC : MediaRecorder.AudioSource.VOICE_RECOGNITION;
        int mono = AudioFormat.CHANNEL_IN_MONO, pcm = AudioFormat.ENCODING_PCM_16BIT;
        int min = AudioRecord.getMinBufferSize(rate, mono, pcm);
        if (min <= 0) return false;
        for (int source : new int[]{voice, MediaRecorder.AudioSource.MIC}) {
            try {
                record = new AudioRecord(source, rate, mono, pcm, Math.max(2 * min, (rate / 100) * 2 * 4));
                if (record.getState() == AudioRecord.STATE_INITIALIZED && record.getSampleRate() == rate) {
                    if (headset == null) preferPhoneInput();
                    enableSuppression();
                    try { record.addOnRoutingChangedListener(routing, main); } catch (RuntimeException ignored) { }
                    record.startRecording();
                    if (record.getRecordingState() == AudioRecord.RECORDSTATE_RECORDING) return true;
                }
            } catch (SecurityException e) {
                closeInput();
                throw e;
            } catch (RuntimeException ignored) { }
            closeInput();
        }
        return false;
    }

    private void preferPhoneInput() {
        try {
            for (AudioDeviceInfo d : manager.getDevices(AudioManager.GET_DEVICES_INPUTS)) {
                if (d.getType() == AudioDeviceInfo.TYPE_BUILTIN_MIC) {
                    record.setPreferredDevice(d);
                    return;
                }
            }
        } catch (RuntimeException ignored) { }
    }

    private void enableSuppression() {
        if (!denoise) return;
        try {
            if (NoiseSuppressor.isAvailable()) {
                suppressor = NoiseSuppressor.create(record.getAudioSessionId());
                if (suppressor != null) {
                    suppressor.setEnabled(true);
                    MicService.denoiseEnabled = suppressor.getEnabled();
                }
            }
        } catch (RuntimeException ignored) { }
    }

    int read(short[] frame, int offset) {
        try { return record.read(frame, offset, frame.length - offset, AudioRecord.READ_NON_BLOCKING); }
        catch (RuntimeException e) { return AudioRecord.ERROR_DEAD_OBJECT; }
    }

    void closeInput() {
        if (record != null) {
            try { record.removeOnRoutingChangedListener(routing); } catch (RuntimeException ignored) { }
            try { record.stop(); } catch (RuntimeException ignored) { }
            if (suppressor != null) {
                try { suppressor.release(); } catch (RuntimeException ignored) { }
                suppressor = null;
            }
            try { record.release(); } catch (RuntimeException ignored) { }
            record = null;
        }
        MicService.denoiseEnabled = false;
        MicService.peak = 0;
    }

    /** A slow AudioTrack open/release must never stall TLS reads on a route change. */
    static final class Playback implements AutoCloseable, VoxTransport.Playback {
        private volatile boolean headset;
        private final AudioFrames frames = new AudioFrames();
        private final Thread renderer = new Thread(this::render, "VoxLane-output");
        private long retryAt, stalledAt;
        private final ByteBuffer buffer = ByteBuffer.allocateDirect(16384);
        private AudioTrack track;

        Playback() { renderer.start(); }
        void invalidate() { frames.invalidate(); }
        void route(boolean bluetooth) {
            headset = bluetooth;
            invalidate();
        }

        private void open() throws Failure {
            int channels = AudioFormat.CHANNEL_OUT_STEREO;
            int encoding = AudioFormat.ENCODING_PCM_16BIT;
            int min = AudioTrack.getMinBufferSize(48000, channels, encoding);
            if (min <= 0) throw new Failure("output_rate");
            boolean voice = headset;
            AudioAttributes attributes = new AudioAttributes.Builder()
                    .setUsage(voice ? AudioAttributes.USAGE_VOICE_COMMUNICATION : AudioAttributes.USAGE_MEDIA)
                    .setContentType(voice ? AudioAttributes.CONTENT_TYPE_SPEECH : AudioAttributes.CONTENT_TYPE_MUSIC)
                    .build();
            AudioFormat format = new AudioFormat.Builder().setSampleRate(48000)
                    .setChannelMask(channels).setEncoding(encoding).build();
            track = new AudioTrack.Builder().setAudioAttributes(attributes).setAudioFormat(format)
                    .setTransferMode(AudioTrack.MODE_STREAM)
                    .setBufferSizeInBytes(Math.max(min, buffer.capacity()))
                    .setPerformanceMode(voice ? AudioTrack.PERFORMANCE_MODE_NONE : AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
                    .build();
            if (track.getState() != AudioTrack.STATE_INITIALIZED)
                throw new Failure("playback_failed");
            if (Build.VERSION.SDK_INT >= 31) {
                // Begin at 20 ms while leaving space for a burst arriving over Wi-Fi.
                try { track.setStartThresholdInFrames(Math.min(960, track.getBufferSizeInFrames())); }
                catch (RuntimeException ignored) { }
            }
            track.play();
        }

        @Override public void onAudio(byte[] pcm, int count) { frames.offer(pcm, count); }

        private void render() {
            byte[] pcm = new byte[16384];
            try {
                for (;;) {
                    int count = frames.take(pcm);
                    if (count < 0) return;
                    if (count == 0) {
                        dropTrack();
                        retryAt = 0;
                        continue;
                    }
                    if (SystemClock.elapsedRealtime() < retryAt) continue;
                    try {
                        if (track == null) open();
                        if (frames.current()) write(pcm, count);
                    } catch (Failure | RuntimeException e) {
                        dropTrack();
                        retryAt = SystemClock.elapsedRealtime() + 250;
                    }
                }
            } catch (InterruptedException e) {
                Thread.currentThread().interrupt();
            } finally {
                dropTrack();
            }
        }

        private void write(byte[] pcm, int count) throws Failure {
            buffer.clear();
            buffer.put(pcm, 0, count);
            buffer.flip();
            // A stalled Bluetooth sink never holds up the network. Discard overflow instead
            // of allowing a growing queue of old game sounds to accumulate after a stall.
            int written = track.write(buffer, count, AudioTrack.WRITE_NON_BLOCKING);
            if (written < 0) throw new Failure("playback_lost");
            if (written == 0) {
                long now = SystemClock.elapsedRealtime();
                if (stalledAt == 0) stalledAt = now;
                if (now - stalledAt > 600) throw new Failure("playback_lost");
                return;
            }
            stalledAt = 0;
            int peak = 0;
            for (int i = 0; i < count; i += 2)
                peak = Math.max(peak, Math.abs((pcm[i + 1] << 8) | (pcm[i] & 255)));
            MicService.pcPeak = Math.max(peak / 32768f, MicService.pcPeak * 0.88f);
            MicService.lastPcAudio = SystemClock.elapsedRealtime();
        }

        @Override public void close() {
            frames.close();
            try { renderer.join(500); }
            catch (InterruptedException e) { Thread.currentThread().interrupt(); }
        }

        private void dropTrack() {
            stalledAt = 0;
            if (track != null) {
                try { track.pause(); track.flush(); } catch (RuntimeException ignored) { }
                try { track.release(); } catch (RuntimeException ignored) { }
                track = null;
            }
            MicService.pcPeak = 0;
            MicService.lastPcAudio = 0;
        }
    }
}
