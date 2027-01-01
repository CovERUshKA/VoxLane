using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using SharedMic;
using VoxLane;

string key = "VoxChain." + Guid.NewGuid().ToString("N");
string name = Path.Combine(Environment.CurrentDirectory, key + ".dat");
using var file = new FileStream(name,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.DeleteOnClose);
file.SetLength(65608);
using var mapping = MemoryMappedFile.CreateFromFile(file,null,0,MemoryMappedFileAccess.ReadWrite,HandleInheritability.None,true);
using var v = mapping.CreateViewAccessor();
v.Write(24,0.65f);
v.Write(28,0.9f);
v.Write(65600,34);
ThreadPool.SetMinThreads(8,8);
var hub = Task.Run(() => MixHub.RunTest(name,key,@"Local\"+key,700));

static void Check(bool success, string desc)
{
    if (!success) throw new Exception(desc);
    Console.WriteLine("PASS " + desc);
}
static bool Near(double a,double b) => Math.Abs(a-b)<0.0005;
float Last() => v.ReadSingle(64+4*((v.ReadInt64(8)-1)&16383));
int attempts = 0, caller = Environment.CurrentManagedThreadId;
using var blocked = new ManualResetEventSlim();
using var resume = new ManualResetEventSlim();
using var lazy = new MixDeckOutput(() =>
{
    if (Environment.CurrentManagedThreadId == caller) throw new Exception("Blocking caller");
    switch (Interlocked.Increment(ref attempts))
    {
        case 1: throw new InvalidOperationException("test failure");
        case 2:
            blocked.Set();
            if (!resume.Wait(4000)) throw new TimeoutException();
            break;
    }
    return new MixClient(key);
});
try
{
    using var voice = new MixDeckOutput(new MixClient(key));
    using var music = new MixClient(key) { Role = MixRole.MixDeck };
    music.SetLevels(1f,1f);
    music.SetDucking(true,75,-20);
    byte[] pcm = new byte[1920*2];
    const short amplitude = 1802; // round(.055 * 32768)
    MemoryMarshal.Cast<byte,short>(pcm.AsSpan()).Fill(amplitude);
    const float track = 0.4f;
    float[] pad = Enumerable.Repeat(track,1920).ToArray();
    void Pump(string stage, Func<bool> settled)
    {
        // PCM and status travel on separate clocks. Require three consecutive
        // matching observations while the sources are fed, even on a busy runner.
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        int consecutive = 0;
        for (int i=0;timeout.ElapsedMilliseconds < 4000;i++)
        {
            voice.Push(pcm,48000);
            music.Push(pad);
            v.Write(32,Tick()); v.Write(48,Tick());
            v.Write(40,0.45f); v.Write(44,48000); v.Write(65604,1f);
            Thread.Sleep(24);
            consecutive = i >= 9 && settled() ? consecutive + 1 : 0;
            if (consecutive >= 3) break;
        }
        Console.WriteLine(FormattableString.Invariant($"{stage} voice={music.VoicePeak:F6} duckGain={music.DuckGain:F6} ring={Last():F6} voiceActive={music.VoiceActive} nativeDuck={v.ReadInt32(65600)} queued={voice.QueuedMs}"));
        Check(consecutive >= 3, stage + " stable measurements");
        Check(voice.Error==null && music.Error==null && voice.Active,"pipe and simulated APO telemetry");
    }

    double input = amplitude / 32768d;
    double boost = Math.Round(amplitude * Math.Pow(10,12/20d)) / 32768d;
    Pump("0dB", () => voice.Mixing && music.VoiceActive && Near(music.VoicePeak,input) && Near(music.DuckGain,1) && Near(Last(),input+track));
    Console.WriteLine("PASS " + "below threshold keeps track at unity");
    voice.GainDb=12;
    Pump("+12dB", () => voice.Mixing && Near(music.VoicePeak,boost) && Near(music.DuckGain,0.25f) && Near(Last(),boost+track*0.25));
    Console.WriteLine("PASS " + "above threshold ducks music by 75%");
    music.SetLevels(1f,.25f);
    Pump("+12dB dry=.25", () => Near(music.VoicePeak,boost) && Near(music.DuckGain,.25) && Near(Last(),boost*.25+track*.25));
    Console.WriteLine("PASS " + "detector after VoxLane gain and before music app dry fader");
    voice.Muted = true;
    Pump("muted", () => !voice.Mixing && !music.VoiceActive && Near(music.VoicePeak,0) && Near(music.DuckGain,1) && Near(Last(),track) && voice.QueuedMs==0 && v.ReadInt32(65600)==(75|(20<<8)));
    Console.WriteLine("PASS " + "mute restores track, clears voice and restores native ducking");
    voice.Muted = false;
    Array.Clear(pcm);
    Pump("unmuted silent", () => v.ReadInt32(65600)==(75|(20<<8)) && music.VoiceActive && Near(music.VoicePeak,0) && Near(music.DuckGain,1) && Near(Last(),track));
    Console.WriteLine("PASS " + "physical microphone ducking remains available when the phone is silent");

    voice.Reset();
    music.Flush();
    for (int i=0;i<100 && v.ReadInt32(0)!=0;i++) Thread.Sleep(10);
    Check(v.ReadInt64(8)==0 && v.ReadInt32(0)==0 && v.ReadSingle(24)==.65f && v.ReadSingle(28)==.9f && v.ReadInt32(65600)==34,"restore original settings");
    var ring=new float[16384];
    v.ReadArray(64,ring,0,ring.Length);
    Check(ring.All(x=>x==0), "shared ring erased");

    MemoryMarshal.Cast<byte,short>(pcm.AsSpan()).Fill(amplitude);
    lazy.Muted = true;
    lazy.Push(pcm,48000);
    lazy.Muted = false;
    lazy.Push(pcm,1000);
    Check(attempts==0 && !lazy.Active && lazy.Error == null, "no client until valid unmuted audio");
    lazy.Push(pcm,48000);
    Check(SpinWait.SpinUntil(() => lazy.Error=="test failure",3000), "asynchronous open error");
    for (int i=0;i<20;i++) lazy.Push(pcm,48000);
    Check(attempts==1 && lazy.QueuedMs==0, "failed session never queues or spins");
    lazy.Reset();
    lazy.Push(pcm,48000);
    Check(blocked.Wait(3000), "retry on next session");
    lazy.Reset();
    lazy.IncludeOriginal = false;
    lazy.Push(pcm,48000);
    resume.Set();
    bool WaitFor(Func<bool> condition) => SpinWait.SpinUntil(() =>
    {
        v.Write(32,Tick()); v.Write(48,Tick());
        return condition();
    },4000);
    Check(WaitFor(() => lazy.Active) && attempts==3 && !lazy.Mixing && lazy.Peak==0 && v.ReadInt32(0)==0,
          "discard late handshake and every frame received during opening");
    Check(WaitFor(() =>
    {
        lazy.Push(pcm,48000); Thread.Sleep(20);
        return lazy.Mixing && Near(Last(),input) && v.ReadSingle(28)==0;
    }), "fresh voice uses selected dry level");
    Check(WaitFor(() => !lazy.Mixing && lazy.Peak==0 && v.ReadInt32(0)==0 && v.ReadSingle(28)==.9f),
          "idle voice is flushed before closing");
    lazy.Reset();
}
catch(Exception e)
{
    Console.WriteLine(e);
    Environment.ExitCode=1;
}
// Keep the lazy output alive: only its idle timer should release the final pipe.
Check(hub.Wait(10000) && hub.Result==0,"idle output releases client and isolated hub shuts down");
[DllImport("kernel32.dll", EntryPoint="GetTickCount64")]
static extern long Tick();
