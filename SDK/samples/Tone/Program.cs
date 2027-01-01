using System.Diagnostics;
using SharedMic;

// Require an explicit action before injecting any audio into the user's microphone.
if (args is not ["--tone"] && args is not ["--tone", "--pipe", _])
{
    Console.WriteLine("Use --tone to send a quiet 0.5 second test tone to the shared microphone.");
    return 0;
}

try
{
    using var client = args.Length == 3 ? new MixClient(args[2]) : new MixClient();
    client.SetLevels(toMic: 0.20f, dry: 1f);
    var clock = Stopwatch.StartNew();
    float[] block = new float[480];
    for (int frame = 0; frame < 50; frame++)
    {
        for (int i = 0; i < block.Length; ++i)
        {
            int n = frame * block.Length + i;
            double fade = Math.Min(1, Math.Min(n, 23999 - n) / 480.0);
            block[i] = (float)(fade * Math.Sin(2 * Math.PI * 440 * n / 48000.0));
        }
        client.Push(block);
        int wait = 10 * (frame + 1) - (int)clock.ElapsedMilliseconds;
        if (wait > 0) Thread.Sleep(wait);
        if (client.Error != null) throw new IOException(client.Error);
    }
    Console.WriteLine($"Active={client.Active} Mixing={client.Mixing} Peak={client.Peak:F3}");
    // Leave room for the final block to pass through the host and the effect.
    Thread.Sleep(180);
    if (client.Error != null) throw new IOException(client.Error);
    return 0;
}
catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
