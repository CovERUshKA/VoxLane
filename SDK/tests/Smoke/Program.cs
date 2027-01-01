using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using SharedMic;

// An isolated server with a random name. This program never opens the production pipe or APO.
static void Check(bool ok, string description)
{
    if (!ok) throw new InvalidDataException(description);
    Console.WriteLine($"PASS  {description}");
}

static NamedPipeServerStream Create(string name) =>
    new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 32768, 2048);

static async Task Greet(NamedPipeServerStream pipe, CancellationToken token)
{
    await pipe.WaitForConnectionAsync(token);
    byte[] hello = new byte[16];
    BinaryPrimitives.WriteUInt32LittleEndian(hello, 0x3148554D);
    BinaryPrimitives.WriteUInt32LittleEndian(hello.AsSpan(4), 0x80000007);
    BinaryPrimitives.WriteSingleLittleEndian(hello.AsSpan(8), .75f);
    BinaryPrimitives.WriteSingleLittleEndian(hello.AsSpan(12), .25f);
    // Exercise partial reads.
    await pipe.WriteAsync(hello.AsMemory(0, 3), token);
    await pipe.WriteAsync(hello.AsMemory(3), token);
}

static async Task<(float gain, float dry, int packed, float[] samples)> Read(
    NamedPipeServerStream pipe, CancellationToken token)
{
    byte[] header = new byte[16];
    await pipe.ReadExactlyAsync(header, token);
    int size = BinaryPrimitives.ReadInt32LittleEndian(header);
    if (size is < 0 or > 4800) throw new InvalidDataException("Sample count");
    byte[] body = new byte[size * 4];
    await pipe.ReadExactlyAsync(body, token);
    var samples = new float[size];
    Buffer.BlockCopy(body, 0, samples, 0, body.Length);
    return (BitConverter.ToSingle(header, 4), BitConverter.ToSingle(header, 8),
            BitConverter.ToInt32(header, 12), samples);
}

using var timeout = new CancellationTokenSource(30000);
var ct = timeout.Token;
var name = "SharedMic.Test." + Guid.NewGuid().ToString("N");
using (var server = Create(name))
{
    var accept = Greet(server, ct);
    using var client = new MixClient(name);
    await accept;
    Check(client.Active && client.Mixing && client.VoiceActive && client.Error == null, "status flags");
    Check(Math.Abs(client.VoicePeak - .5f) < .001f && client.Peak == .75f && client.DuckGain == .25f, "meters");
    client.Role = MixRole.MixDeck;
    client.SetLevels(.4f, .8f);
    client.SetDucking(true, 75, -32);
    client.Push([.1f, 4, -2, float.NaN]);
    var p = await Read(server, ct);
    Check(p.gain == .4f && p.dry == .8f && p.packed == (0x20000000 | (32 << 8) | 75), "role, faders and ducking");
    Check(p.samples.SequenceEqual(new float[] { .1f, 1, -1, 0 }), "bounded float32 PCM");
    client.Flush();
    Check((await Read(server, ct)).samples.Length == 0, "flush packet");
    client.Role = MixRole.Voice;
    client.SetDucking(false, 0, -32);
    client.Push(new float[4801]);
    p = await Read(server, ct);
    Check(p.samples.Length == 4800 && p.packed == 0x40000000 && (await Read(server, ct)).samples.Length == 1,
        "split large input and voice role");
}

// Optional integration test. Start known sample clients with the random pipe as their only destination.
foreach (var sample in args)
{
    var id = "SharedMic.Test." + Guid.NewGuid().ToString("N");
    using var pipe = Create(id);
    bool python = sample.EndsWith(".py", StringComparison.OrdinalIgnoreCase);
    var command = new ProcessStartInfo(python ? "python" : "dotnet")
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    if (python) command.ArgumentList.Add("-B");
    command.ArgumentList.Add(Path.GetFullPath(sample));
    command.ArgumentList.Add("--tone");
    command.ArgumentList.Add("--pipe");
    command.ArgumentList.Add(id);
    using var child = Process.Start(command) ?? throw new IOException("Cannot run sample");
    var stdout = child.StandardOutput.ReadToEndAsync(ct);
    var stderr = child.StandardError.ReadToEndAsync(ct);
    await Greet(pipe, ct);
    int count = 0;
    try
    {
        while (count < 24000)
        {
            var p = await Read(pipe, ct);
            if (p.samples.Length == 0 || p.gain != .2f || p.dry != 1 || p.packed != 0 ||
                p.samples.Any(v => !float.IsFinite(v) || Math.Abs(v) > 1))
                throw new InvalidDataException("Unexpected sample packet");
            count += p.samples.Length;
        }
    }
    finally
    {
        await child.WaitForExitAsync(ct);
        Console.Write(await stdout);
        Console.Error.Write(await stderr);
    }
    Check(count == 24000 && child.ExitCode == 0, Path.GetFileName(sample) + " delivered 24,000 samples");
}
