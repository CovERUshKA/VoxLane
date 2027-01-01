package io.voxlane.mic;
import java.io.*;
import java.util.concurrent.atomic.*;
public class InteropClient {
    public static void main(String[] args) throws Exception {
        var config = new BufferedReader(new InputStreamReader(System.in));
        var pairing = new VoxTransport.Pairing("127.0.0.23", config.readLine(), config.readLine());
        AtomicInteger pcFrames = new AtomicInteger();
        try (var stream = new VoxTransport()){
            stream.connect(pairing,48000,(data,size) -> {
                if (size != 1920) throw new AssertionError();
                for(int i=0;i<size;i++) if (data[i]!=(byte)i) throw new AssertionError();
                pcFrames.incrementAndGet();
            });
            short[] mono = new short[480]; mono[0]=0x1234;
            for (int i=0;i<60;i++) { stream.send(mono); Thread.sleep(10); }
            int start = pcFrames.get();
            // Simulate a driver blocking on a change of SCO/LE profile. This is
            // longer than the receiver timeout. Both directions must survive.
            Thread.sleep(4700);
            for (int i=0;i<4;i++){ stream.sendMuted(); Thread.sleep(250); }
            if (pcFrames.get() < start+10) throw new AssertionError("Playback while muted");
            for (int i=0;i<32;i++) { stream.send(mono); Thread.sleep(10); }
            System.out.println("Java received "+pcFrames.get()+" packets. PCM matched.");
        }
    }
}
