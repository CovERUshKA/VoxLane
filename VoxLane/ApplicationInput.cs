using System.Runtime.InteropServices;
using SharedMic;
namespace VoxLane;

// Optional bridge for apps which can select a Windows playback device but do not use MixClient.
internal sealed class ApplicationInput : IDisposable
{
    private readonly MixClient client;
    private readonly DesktopCapture tap;
    public string? Error => tap.Error ?? client.Error;
    public ApplicationInput(int cable)
    {
        client = new MixClient();
        client.SetLevels(1f, 1f);
        try { tap = new DesktopCapture(cable, Submit, cableToApo:true); }
        catch { client.Dispose(); throw; }
    }
    private void Submit(ReadOnlyMemory<byte> packet)
    {
        var samples = MemoryMarshal.Cast<byte,short>(packet.Span);
        Span<float> mono = stackalloc float[samples.Length/2];
        for(int i=0;i<mono.Length;i++) mono[i]=(samples[2*i]+samples[2*i+1])/65536f;
        client.Push(mono);
    }
    public void Dispose() { tap.Dispose(); client.Dispose(); }
}
