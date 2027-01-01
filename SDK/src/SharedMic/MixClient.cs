#nullable enable
using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace SharedMic;

/// <summary>Processing order for a stream in the shared microphone hub.</summary>
public enum MixRole
{
    /// <summary>Mix an independent sound source at its own level.</summary>
    General = 0,
    /// <summary>Add preprocessed speech to the shared voice bus before music ducking.</summary>
    Voice = 0x40000000,
    /// <summary>Play music or effects with optional speech ducking and voice level control.</summary>
    MixDeck = 0x20000000
}

/// <summary>One local, mono, 48 kHz float32 audio source for a running SharedMic hub.</summary>
/// <remarks>
/// Construction connects synchronously. Push and Flush enqueue work for a background sender.
/// Dispose the client when finished. Create a fresh instance after a connection error.
/// No methods start a server, install a driver or read microphone samples.
/// </remarks>
public sealed class MixClient : IDisposable
{
    private const int MaxFrame = 4800, HeaderSize = 16, Magic = 0x3148554D;
    private const string Unavailable = "Cannot connect to SharedMic. Start a compatible hub in this Windows session.";
    private const string Lost = "The SharedMic connection was closed. Create a new client to reconnect.";
    private readonly NamedPipeClientStream pipe;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim wake = new(0, 1);
    private readonly TaskCompletionSource shutdown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    // At most 200 ms of unsent audio. Never hold this lock across a pipe operation.
    private readonly float[] queue = new float[2 * MaxFrame];
    private int head, count, duck;
    private float gain = 1, dry = 1;
    private MixRole role;
    private bool flush;
    private volatile bool closed;
    private volatile int flags;
    private volatile float peak, duckGain = 1;
    private volatile string? error;

    /// <summary>True when the capture effect reported activity during the last 350 ms.</summary>
    public bool Active => !closed && (flags & 1) != 0;
    /// <summary>True when the host is publishing audio and the effect recently mixed it.</summary>
    public bool Mixing => !closed && (flags & 2) != 0;
    /// <summary>True when the hub has an active Voice source, including its short drain interval.</summary>
    public bool VoiceActive => !closed && (flags & 4) != 0;
    /// <summary>Shared voice peak in [0, 1], after source gain and before music voice controls.</summary>
    public float VoicePeak => closed ? 0 : ((uint)flags >> 16) / 65535f;
    /// <summary>Latest capture effect output peak in [0, 1]. Zero if inactive.</summary>
    public float Peak => closed ? 0 : peak;
    /// <summary>Current music gain factor in [0, 1]. One indicates no attenuation.</summary>
    public float DuckGain => closed ? 1 : duckGain;
    /// <summary>Connection failure description, or null until a failure. Intentional disposal is not a failure.</summary>
    public string? Error => error;
    /// <summary>Source role sent with each subsequent packet. Defaults to General.</summary>
    public MixRole Role
    {
        get { lock (queue) return role; }
        set { lock (queue) role = value is MixRole.Voice or MixRole.MixDeck ? value : MixRole.General; }
    }

    private static string SessionPipe()
    {
        using var current = Process.GetCurrentProcess();
        return "MixDeck.Shared.V1." + current.SessionId;
    }

    /// <summary>Connect to the active hub in the current Windows session.</summary>
    /// <exception cref="InvalidOperationException">The host is unavailable or incompatible.</exception>
    public MixClient() : this(SessionPipe()) { }

    /// <summary>Connect to an existing local hub or test server on a specific named pipe.</summary>
    /// <param name="pipeName">Local pipe name without the Windows pipe prefix.</param>
    /// <exception cref="InvalidOperationException">The host is unavailable or incompatible.</exception>
    public MixClient(string pipeName)
    {
        pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
        try
        {
            long deadline = Environment.TickCount64 + 2200;
            pipe.Connect(2200);
            // Confirm the expected hub before accepting any audio.
            byte[] hello = new byte[HeaderSize];
            using var timeout = new CancellationTokenSource((int)Math.Max(1, deadline - Environment.TickCount64));
            pipe.ReadExactlyAsync(hello.AsMemory(), timeout.Token).AsTask().GetAwaiter().GetResult();
            Telemetry(hello);
        }
        catch (Exception ex)
        {
            pipe.Dispose();
            stop.Dispose();
            wake.Dispose();
            throw new InvalidOperationException(Unavailable, ex);
        }
        _ = Task.Run(RunAsync);
    }

    private static float Level(float value, float fallback = 0) =>
        float.IsFinite(value) ? Math.Clamp(value, 0, 1) : fallback;

    /// <summary>Update source and original microphone gains on subsequent packets.</summary>
    /// <param name="toMic">Source gain in [0, 1], default 1.</param>
    /// <param name="dry">Original microphone gain in [0, 1], default 1. MixDeck also scales the voice bus.</param>
    public void SetLevels(float toMic, float dry)
    {
        lock (queue)
        {
            gain = Level(toMic);
            this.dry = Level(dry, 1);
        }
    }

    /// <summary>Opt a General or MixDeck source into speech-triggered attenuation.</summary>
    /// <param name="on">Enable attenuation.</param>
    /// <param name="reduction">Amount to remove in percent, clamped to 0 through 100.</param>
    /// <param name="threshold">Trigger in dBFS, clamped to -60 through -20.</param>
    public void SetDucking(bool on, int reduction, int threshold)
    {
        lock (queue) duck = on ? Math.Clamp(reduction, 0, 100) | (-Math.Clamp(threshold, -60, -20) << 8) : 0;
    }

    /// <summary>Queue mono PCM at real-time speed. The oldest queued samples are dropped on overflow.</summary>
    /// <param name="mono">48 kHz samples in [-1, 1]. Non-finite samples become silence. Copied before return.</param>
    public void Push(ReadOnlySpan<float> mono)
    {
        if (mono.IsEmpty || closed) return;
        if (mono.Length > queue.Length) mono = mono[^queue.Length..];
        lock (queue)
        {
            if (closed) return;
            int skip = Math.Max(0, count + mono.Length - queue.Length);
            head = (head + skip) % queue.Length;
            count -= skip;
            int tail = (head + count) % queue.Length;
            int first = Math.Min(queue.Length - tail, mono.Length);
            mono[..first].CopyTo(queue.AsSpan(tail));
            mono[first..].CopyTo(queue);
            count += mono.Length;
            if (wake.CurrentCount == 0) wake.Release();
        }
    }

    /// <summary>Discard queued samples and request that the hub stop only this source. The connection stays open.</summary>
    public void Flush()
    {
        lock (queue)
        {
            if (closed) return;
            count = head = 0;
            flush = true;
            if (wake.CurrentCount == 0) wake.Release();
        }
    }

    private int Take(byte[] packet)
    {
        lock (queue)
        {
            if (closed || (!flush && count == 0)) return 0;
            // A flush precedes any new samples, even if a producer refilled the ring already.
            int n = flush ? 0 : Math.Min(count, MaxFrame);
            flush = false;
            BinaryPrimitives.WriteInt32LittleEndian(packet, n);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(4), gain);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(8), dry);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(12), duck | (int)role);
            var pcm = MemoryMarshal.Cast<byte, float>(packet.AsSpan(HeaderSize, n * sizeof(float)));
            int first = Math.Min(queue.Length - head, n);
            queue.AsSpan(head, first).CopyTo(pcm);
            queue.AsSpan(0, n - first).CopyTo(pcm[first..]);
            head = (head + n) % queue.Length;
            count -= n;
            return HeaderSize + n * sizeof(float);
        }
    }

    private async Task WriteAsync()
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            byte[] packet = new byte[HeaderSize + MaxFrame * sizeof(float)];
            while (!closed)
            {
                await wake.WaitAsync(stop.Token).ConfigureAwait(false);
                int bytes;
                while ((bytes = Take(packet)) != 0)
                {
                    var pcm = MemoryMarshal.Cast<byte, float>(packet.AsSpan(HeaderSize, bytes - HeaderSize));
                    for (int i = 0; i < pcm.Length; i++)
                        pcm[i] = float.IsFinite(pcm[i]) ? Math.Clamp(pcm[i], -1, 1) : 0;
                    timeout.CancelAfter(2000);
                    await pipe.WriteAsync(packet.AsMemory(0, bytes), timeout.Token).ConfigureAwait(false);
                    timeout.CancelAfter(Timeout.Infinite);
                }
            }
        }
        catch (Exception) { End(Lost); }
    }

    private void Telemetry(ReadOnlySpan<byte> data)
    {
        if (BinaryPrimitives.ReadInt32LittleEndian(data) != Magic)
            throw new InvalidDataException("Unsupported SharedMic protocol version.");
        peak = Level(BinaryPrimitives.ReadSingleLittleEndian(data[8..]));
        duckGain = Level(BinaryPrimitives.ReadSingleLittleEndian(data[12..]), 1);
        flags = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
    }

    private async Task ReadAsync()
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            byte[] data = new byte[HeaderSize];
            while (!closed)
            {
                timeout.CancelAfter(2000);
                await pipe.ReadExactlyAsync(data.AsMemory(), timeout.Token).ConfigureAwait(false);
                Telemetry(data);
            }
        }
        catch (Exception) { End(Lost); }
    }

    private async Task RunAsync()
    {
        // A caller can dispose immediately, even before this task is scheduled.
        // Do not dispose the signal or token until the caller has finished cancellation.
        await Task.WhenAll(ReadAsync(), WriteAsync(), shutdown.Task).ConfigureAwait(false);
        wake.Dispose();
        stop.Dispose();
    }

    private void End(string? failure)
    {
        lock (queue)
        {
            if (closed) return;
            error = failure;
            closed = true;
            count = 0;
        }
        try { stop.Cancel(); }
        finally
        {
            pipe.Dispose();
            shutdown.TrySetResult();
        }
    }

    /// <summary>Close this pipe and discard remaining samples. Other applications stay connected.</summary>
    public void Dispose() => End(null);
}
