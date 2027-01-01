using System.Diagnostics;
using System.Net;
using VoxLane;

await TrustChecks.Run();

var stub = new AudioEngine();
using var server = new Receiver(IPAddress.Parse("127.0.0.23"), () => stub);
foreach (bool qrCode in new[] {true,false}){
    var clientConfig = new ProcessStartInfo("java","-cp classes io.voxlane.mic.InteropClient")
    {RedirectStandardInput=true,UseShellExecute=false,CreateNoWindow=true};
    using var client = Process.Start(clientConfig)!;
    client.StandardInput.WriteLine(qrCode ? server.Key : server.Pin);
    client.StandardInput.WriteLine(qrCode ? server.Fingerprint : "");
    client.StandardInput.Close();
    var watch = Stopwatch.StartNew();
    bool muted=false, got=false;
    int count=0;
    var buffer = Enumerable.Range(0,1920).Select(i => (byte)i).ToArray();
    while (!client.HasExited && watch.ElapsedMilliseconds < 18000){
        if (server.ReturnPath != null){
           if (server.PhoneMuted) muted=true;
           server.ReturnPath.Submit(buffer);
           count++;
        }
        got |= server.Frames > 10;
        await Task.Delay(10);
    }
    await client.WaitForExitAsync(new CancellationTokenSource(2000).Token);
    Console.WriteLine($"Client {(qrCode ? "QR" : "PIN")} exited {client.ExitCode}, PC received {server.Frames}, PC sent {count} packets, muted={muted}, malformed={stub.Bad}");
    if (client.ExitCode != 0 || !got || server.Frames < 90 || !muted || stub.Bad) throw new Exception("Test failed");
    await Task.Delay(300);
}
namespace VoxLane {
    internal interface IMicOutput { void Reset(); void Push(ReadOnlySpan<byte> pcm, int rate); }
    internal class AudioEngine : IMicOutput {
        public volatile bool Bad;
        public void Reset() {}
        public void Push(ReadOnlySpan<byte> pcm,int rate){
            if (rate!=48000 || pcm.Length!=960 || pcm[0]!=0x34 || pcm[1]!=0x12) Bad=true;
        }
    }
}
