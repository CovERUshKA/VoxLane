package io.voxlane.mic;

/**
 * Route changes live entirely inside a PC session. Only the capture worker calls
 * this class. UI and Android callbacks publish intentions, never touch audio I/O.
 */
final class AudioRoute {
    enum State { PHONE, SWITCHING, HEADSET, WAITING, FAILED, CALL }

    interface Devices {
        int candidate(int skip);
        boolean present(int id);
        boolean inCall();
        boolean select(int id);
        boolean active(int id, boolean needInput);
        void preferHeadsetInput();
        void phone();
    }

    private final Devices devices;
    private State state = State.PHONE;
    private int target, failed;
    private boolean wanted, nudged, retried, wasMuted;
    private long nextCheck, deadline, retryAt, nudgeAt;

    AudioRoute(Devices devices) { this.devices = devices; }
    State state() { return state; }
    boolean switching() { return state == State.SWITCHING; }
    boolean usingHeadset() { return target != 0; }

    void request(boolean bluetooth) {
        wanted = bluetooth;
        if (target != 0) release();
        failed = 0;
        retried = false;
        retryAt = nextCheck = 0;
        state = bluetooth ? State.WAITING : State.PHONE;
    }

    private void release() {
        devices.phone();
        target = 0;
    }

    private void attempt(int id, long now) {
        if (!devices.select(id)) {
            target = id;
            fail(now);
            return;
        }
        target = id;
        negotiate(now);
    }

    private void negotiate(long now) {
        state = State.SWITCHING;
        nudged = false;
        nudgeAt = now + 800;
        deadline = now + 6000;
        nextCheck = now + 80;
    }

    void fail(long now) {
        if (target == 0) return;
        failed = target;
        release();
        state = State.FAILED;
        // Allow one new request after Android has released the old device.
        // Prefer another call profile if the first one did not work.
        retryAt = retried ? Long.MAX_VALUE : now + 600;
        nextCheck = now + 150;
    }

    void tick(long now, boolean muted, boolean devicesChanged) {
        if (!wanted) return;
        boolean unmuting = wasMuted && !muted;
        boolean muteChanged = wasMuted != muted;
        wasMuted = muted;
        if (!devicesChanged && !muteChanged && now < nextCheck) return;
        nextCheck = now + (switching() ? 80 : target == 0 ? 1500 : 300);

        if (target != 0) {
            if (!devices.present(target)) {
                release();
                failed = 0;
                retried = false;
                retryAt = 0;
                state = State.WAITING;
                nextCheck = now + 400;
                return;
            }
            // Android may accept a request before SCO or LE input is usable.
            // Verify *after* AudioRecord starts, and again after unmuting.
            if (unmuting) negotiate(now);
            if (devices.active(target, !muted)) {
                state = State.HEADSET;
                retried = false;
            } else if (!switching()) {
                negotiate(now);
            } else if (now >= deadline) {
                fail(now);
            } else if (!muted && !nudged && now >= nudgeAt) {
                nudged = true;
                devices.preferHeadsetInput();
            }
            return;
        }

        int candidate = devices.candidate(0);
        if (candidate == 0) {
            state = State.WAITING;
            failed = 0;
            retried = false;
            retryAt = 0;
            return;
        }
        if (devices.inCall()) {
            state = State.CALL;
            return;
        }
        if (failed != 0 && !devices.present(failed)) {
            failed = 0;
            retried = false;
            retryAt = 0;
        }
        if (now < retryAt) {
            nextCheck = Math.min(nextCheck, retryAt);
            return;
        }
        if (failed != 0) {
            retried = true;
            int alternate = devices.candidate(failed);
            if (alternate != 0) candidate = alternate;
        }
        attempt(candidate, now);
    }
}
