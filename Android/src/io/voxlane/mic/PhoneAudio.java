package io.voxlane.mic;

import android.content.Context;
import android.media.AudioAttributes;
import android.media.AudioDeviceInfo;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioRecord;
import android.media.AudioTrack;
import android.os.Build;
import android.os.SystemClock;
import java.nio.ByteBuffer;
import io.voxlane.mic.VoxTransport.Failure;

/** Leave media routing untouched unless the user specifically asks for their headset's mic. */
final class PhoneAudio implements AutoCloseable {
    private final AudioManager manager;
    private boolean modeChanged, selected;
    private AudioDeviceInfo headset;

    PhoneAudio(Context context) {
        manager = context.getSystemService(AudioManager.class);
    }

    private static boolean bluetooth(AudioDeviceInfo device) {
        if (device == null) return false;
        int type = device.getType();
        return type == AudioDeviceInfo.TYPE_BLE_HEADSET || type == AudioDeviceInfo.TYPE_BLUETOOTH_SCO;
    }

    void chooseHeadset() throws Failure, InterruptedException {
        if (Build.VERSION.SDK_INT < 31) throw new Failure("bt_version");
        if (manager.getMode() != AudioManager.MODE_NORMAL)
            throw new Failure("finish_call");
        for (AudioDeviceInfo d : manager.getAvailableCommunicationDevices()) {
            if (!bluetooth(d)) continue;
            headset = d;
            if (d.getType() == AudioDeviceInfo.TYPE_BLE_HEADSET) break;
        }
        if (headset == null) throw new Failure("connect_headset");
        manager.setMode(AudioManager.MODE_IN_COMMUNICATION);
        modeChanged = true;
        selected = manager.setCommunicationDevice(headset);
        if (selected) {
            // SCO negotiation can take a moment. Do not silently substitute the phone microphone.
            for (int i = 0; i < 35; i++) {
                if (bluetooth(manager.getCommunicationDevice())) return;
                Thread.sleep(100);
            }
        }
        throw new Failure("use_phone");
    }

    void preferInput(AudioRecord record) {
        for (AudioDeviceInfo d : manager.getDevices(AudioManager.GET_DEVICES_INPUTS)) {
            if (headset == null ? d.getType() == AudioDeviceInfo.TYPE_BUILTIN_MIC
                    : d.getType() == headset.getType()) {
                record.setPreferredDevice(d);
                break;
            }
        }
    }

    boolean inputReady(AudioRecord record) {
        return headset == null || bluetooth(record.getRoutedDevice());
    }

    @Override public void close() {
        if (Build.VERSION.SDK_INT >= 31 && selected) {
            try { manager.clearCommunicationDevice(); } catch (RuntimeException ignored) { }
        }
        if (modeChanged) {
            try { manager.setMode(AudioManager.MODE_NORMAL); } catch (RuntimeException ignored) { }
        }
    }

    /** One low-latency AudioTrack per TLS connection, opened lazily on the first PC frame. */
    static final class Playback implements AutoCloseable, VoxTransport.Playback {
        private final boolean headset;
        private final ByteBuffer buffer = ByteBuffer.allocateDirect(16384);
        private AudioTrack track;
        private boolean closed;

        Playback(boolean headset) { this.headset = headset; }

        private void open() throws Failure {
            int channels = AudioFormat.CHANNEL_OUT_STEREO;
            int encoding = AudioFormat.ENCODING_PCM_16BIT;
            int min = AudioTrack.getMinBufferSize(48000, channels, encoding);
            if (min <= 0) throw new Failure("output_rate");
            AudioAttributes attributes = new AudioAttributes.Builder()
                    .setUsage(headset ? AudioAttributes.USAGE_VOICE_COMMUNICATION : AudioAttributes.USAGE_MEDIA)
                    .setContentType(headset ? AudioAttributes.CONTENT_TYPE_SPEECH : AudioAttributes.CONTENT_TYPE_MUSIC)
                    .build();
            AudioFormat format = new AudioFormat.Builder().setSampleRate(48000)
                    .setChannelMask(channels).setEncoding(encoding).build();
            track = new AudioTrack.Builder().setAudioAttributes(attributes).setAudioFormat(format)
                    .setTransferMode(AudioTrack.MODE_STREAM)
                    .setBufferSizeInBytes(Math.max(min, buffer.capacity()))
                    .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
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

        @Override public synchronized void onAudio(byte[] pcm, int count) throws Failure {
            if (closed) return;
            if (track == null) open();
            buffer.clear();
            buffer.put(pcm, 0, count);
            buffer.flip();
            // A stalled Bluetooth sink never holds up the network. Discard overflow instead
            // of allowing a growing queue of old game sounds to accumulate after a stall.
            int written = track.write(buffer, count, AudioTrack.WRITE_NON_BLOCKING);
            if (written < 0) throw new Failure("playback_lost");
            int peak = 0;
            for (int i = 0; i < count; i += 2)
                peak = Math.max(peak, Math.abs((pcm[i + 1] << 8) | (pcm[i] & 255)));
            MicService.pcPeak = Math.max(peak / 32768f, MicService.pcPeak * 0.88f);
            MicService.lastPcAudio = SystemClock.elapsedRealtime();
        }

        @Override public synchronized void close() {
            closed = true;
            if (track != null) {
                try { track.pause(); track.flush(); } catch (IllegalStateException ignored) { }
                track.release();
            }
            MicService.pcPeak = 0;
            MicService.lastPcAudio = 0;
        }
    }
}
