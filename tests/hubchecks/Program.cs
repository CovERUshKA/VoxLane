using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using SharedMic;
using System.Runtime.InteropServices;

string name = "HubCheck." + Guid.NewGuid().ToString("N");
string path = Path.Combine(Environment.CurrentDirectory,name+".dat"), mutex = @"Local\"+name;
using var file = new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.DeleteOnClose);
file.SetLength(65608);
using var map = MemoryMappedFile.CreateFromFile(file,null,0,MemoryMappedFileAccess.ReadWrite,HandleInheritability.None,true);
using var view = map.CreateViewAccessor();
view.Write(24,.431f); view.Write(28,.273f); view.Write(65600,13);
ThreadPool.SetMinThreads(8,8);
var hub = Task.Run(() => MixHub.RunTest(path,name,mutex,750));
void Check(bool ok,string desc) {
    if (!ok) throw new Exception(desc + " failed");
    Console.WriteLine("PASS "+desc);
}
float Latest() => view.ReadSingle(64+4*((view.ReadInt64(8)-1)&16383));
void Meter(){
    view.Write(40,.81f);
    view.Write(44,48000);
    view.Write(65604,.6f);
    view.Write(32,Tick());
    view.Write(48,Tick());
}
try{
   using var voice = new MixClient(name) { Role = MixRole.Voice };
   using var music = new MixClient(name) { Role = MixRole.MixDeck };
   using var general = new MixClient(name);
   Check(MixHub.RunTest(path,name,mutex,500)==3,"single writer");
   voice.SetLevels(.5f,.6f);
   music.SetLevels(.5f,.1f);
   music.SetDucking(true,75,-20);
   general.SetLevels(.5f,1);
   // Original voice=.4, postprocessed=.2, above -20dB; after MixDeck dry=.02, below threshold.
   // Expected voice=.02 + music=.4*.5*.25 + general=.2*.5 = .17.
   var a=Enumerable.Repeat(.4f,2400).ToArray();
   var b=Enumerable.Repeat(.2f,2400).ToArray();
   var t=Stopwatch.StartNew();
   for (int i=0; i<10; i++) {
       voice.Push(a); music.Push(a); general.Push(b);
       Meter(); Thread.Sleep(35);
   }
   Console.WriteLine($"written {view.ReadInt64(8)}, sum {Latest()}, dry {view.ReadSingle(28)}, native duck {view.ReadInt32(65600)}, voice {music.VoicePeak}, duck {music.DuckGain}, peak {music.Peak}");
   Check(view.ReadInt32(0)==0x4D445831 && view.ReadInt64(8) > 4800, "v2 publication, clocked writes");
   Check(Math.Abs(view.ReadSingle(28)-.06)<.0001 && view.ReadInt32(65600)==0, "multiplicative native dry, no native duck while VOICE");
   Check(Math.Abs(Latest()-.17f)<.0002,"voice before dry sidechain, three apps simultaneously");
   Check(voice.Active && voice.Mixing && Math.Abs(voice.Peak-.81f)<.001f, "native meter");
   Check(music.VoiceActive && Math.Abs(music.VoicePeak-.2f)<.001 && Math.Abs(music.DuckGain-.25f)<.0002,"voice meter and music duck");
   voice.Flush();
   general.Dispose();
   for(int i=0;i<6;i++) { music.Push(a); Meter(); Thread.Sleep(34); }
   Check(!music.VoiceActive && Math.Abs(Latest()-.2)<.0001 && view.ReadInt32(65600)==(75|(20<<8)) && Math.Abs(music.DuckGain-.6f)<.0001, "voice flush, other client close, original APO duck retained");
   music.Flush();
   for(int i=0;i<80 && view.ReadInt32(0)!=0;i++) Thread.Sleep(8);
   Check(view.ReadInt32(0)==0 && view.ReadInt64(8)==0 && view.ReadInt64(16)==0 && view.ReadInt64(56)==0,"stopped");
   Check(view.ReadSingle(24)==.431f && view.ReadSingle(28)==.273f && view.ReadInt32(65600)==13,"original levels restored");
   float[] data = new float[16384];
   view.ReadArray(64,data,0,data.Length);
   Check(data.All(x=>x==0),"ring erased");
} catch (Exception e) {
    Console.WriteLine(e);
    if(hub.IsCompleted) Console.WriteLine("Hub finished code "+hub.Result);
    Environment.ExitCode=1;
}
Check(hub.Wait(6000) && hub.Result==0,"process idle shutdown");
[DllImport("kernel32.dll", EntryPoint="GetTickCount64")]
static extern long Tick();
