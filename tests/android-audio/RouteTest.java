package io.voxlane.mic;

import static io.voxlane.mic.AudioRoute.State.*;

/** No device APIs or permissions: drive the same route policy as MicService using a fake clock. */
public final class RouteTest {
    private static final class Audio implements AudioRoute.Devices {
        boolean le, sco, busy, accepts = true, output, input;
        int target, selections, releases, preferences;
        public int candidate(int skip) { return le && skip != 1 ? 1 : sco && skip != 2 ? 2 : 0; }
        public boolean present(int id) { return id == 1 ? le : sco; }
        public boolean inCall() { return busy; }
        public boolean select(int id) { selections++; target = id; return accepts; }
        public boolean active(int id, boolean needInput) { return id == target && output && (!needInput || input); }
        public void preferHeadsetInput() { preferences++; }
        public void phone() { releases++; target = 0; output = input = false; }
    }

    private static void check(boolean value, String test) {
        if (!value) throw new AssertionError(test);
    }

    public static void main(String[] args) throws InterruptedException {
        AudioFrames queue = new AudioFrames();
        byte[] pcm = new byte[1920];
        for (int i = 0; i < 1000; i++) {
            pcm[0] = (byte)i;
            queue.offer(pcm, pcm.length);
        }
        check(queue.take(pcm) == pcm.length && pcm[0] == (byte)997, "bounded playback drops oldest");
        queue.invalidate();
        check(!queue.current(), "in-flight writes invalidated on disconnect");
        pcm[0] = 77;
        queue.offer(pcm, 12);
        pcm[0] = 0;
        check(queue.take(pcm) == 0 && queue.current(), "old track closed before next write");
        check(queue.take(pcm) == 12 && pcm[0] == 77, "playback resumes without stale audio");
        queue.close();
        queue.offer(pcm, 12);
        check(queue.take(pcm) == -1, "stopped renderer stays stopped");

        Audio audio = new Audio();
        AudioRoute route = new AudioRoute(audio);
        route.request(true);
        route.tick(0, false, false);
        check(route.state() == WAITING && audio.selections == 0, "missing headset starts on phone");
        audio.le = true;
        route.tick(1, false, true);
        check(route.switching() && audio.target == 1, "hotplug selects LE");
        audio.output = true;
        route.tick(900, false, true);
        check(route.switching() && audio.preferences == 1, "output alone must not confirm microphone");
        audio.input = true;
        route.tick(910, false, true);
        check(route.state() == HEADSET, "LE capture confirmed");
        audio.le = false;
        route.tick(920, false, true);
        check(route.state() == WAITING && audio.target == 0 && audio.releases == 1, "unplug switches to phone");
        audio.sco = true;
        route.tick(1000, false, true);
        check(route.switching() && audio.target == 2, "SCO reconnect");
        audio.output = audio.input = true;
        route.tick(1100, false, false);
        route.request(false);
        check(route.state() == PHONE && audio.target == 0, "manual phone switch");
        route.tick(2500, false, true);
        check(audio.selections == 2, "manual choice overrides hotplug");

        route.request(true);
        route.tick(3000, true, true);
        audio.output = true;
        route.tick(3200, true, false);
        check(route.state() == HEADSET && !audio.input, "muted playback without opening the mic");
        route.tick(3210, false, false);
        check(route.switching(), "unmute revalidates input");
        route.tick(3220, true, true);
        audio.sco = false;
        route.tick(3900, true, false);
        check(route.state() == WAITING && audio.target == 0, "muted unplug without OS callback");
        audio.sco = audio.le = true;
        audio.busy = true;
        route.tick(4000, false, true);
        check(route.state() == CALL && audio.target == 0, "no takeover during a call");
        audio.busy = false;
        route.tick(4100, false, true);
        audio.output = true;
        route.tick(10101, false, false);
        check(route.state() == FAILED && audio.target == 0, "never routed returns to handset");
        route.tick(10800, false, false);
        check(audio.target == 2, "one alternate profile retry");
        route.tick(17000, false, false);
        int attempts = audio.selections;
        for (long t = 17100; t < 30000; t += 50) route.tick(t, false, true);
        check(audio.selections == attempts && audio.target == 0, "no retry loop");
        route.request(true);
        route.tick(31000, false, false);
        check(route.switching(), "manual retry");
        route.request(false);
        check(route.state() == PHONE && audio.target == 0, "cancel pending request");

        audio.accepts = false;
        route.request(true);
        route.tick(32000, false, false);
        check(route.state() == FAILED && audio.target == 0, "rejected request drops communication mode");
        audio.accepts = true;
        route.tick(33000, false, false);
        audio.output = audio.input = true;
        route.tick(33300, false, false);
        check(route.state() == HEADSET, "successful second attempt");
        route.fail(33500);
        check(!route.usingHeadset() && audio.target == 0, "dead input releases call route");
        System.out.println("Bluetooth selection, input verification, mute, removal, retry and fallback passed.");
    }
}
