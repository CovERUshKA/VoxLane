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

public enum MixRole { General = 0, Voice = 0x40000000, MixDeck = 0x20000000 }

/// One local 48 kHz mono source. Pipe I/O runs off the audio callback.
public sealed class MixClient : IDisposable
{
    private const int MaxFrame = 4800, HeaderSize = 16, Magic = 0x3148554D;
    private const string Unavailable = "Не удалось подключиться к микшеру. Закройте старую версию MixDeck и повторите попытку.";
    private const string Lost = "Связь с микшером потеряна. Подключите микрофон заново.";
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

    public bool Active => !closed && (flags & 1) != 0;
    public bool Mixing => !closed && (flags & 2) != 0;
    public bool VoiceActive => !closed && (flags & 4) != 0;
    public float VoicePeak => closed ? 0 : ((uint)flags >> 16) / 65535f;
    public float Peak => closed ? 0 : peak;
    public float DuckGain => closed ? 1 : duckGain;
    public string? Error => error;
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

    // Only the two host executables implement --mix-hub. An SDK consumer must never
    // unexpectedly relaunch itself when the shared mixer is unavailable.
#if MIX_AUTOSTART
    public MixClient() : this(SessionPipe(), true) { }
#else
    public MixClient() : this(SessionPipe(), false) { }
#endif
    // A caller-supplied pipe is always isolated. It must already have a server.
    public MixClient(string pipeName) : this(pipeName, false) { }

    private MixClient(string pipeName, bool autoStart)
    {
        pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
        try
        {
            long deadline = Environment.TickCount64 + (autoStart ? 5000 : 2200);
            if (autoStart)
            {
                try { pipe.Connect(40); }
                catch (TimeoutException)
                {
                    if (Mutex.TryOpenExisting(@"Local\MixDeck_Pad_4499E87F",out var existing))
                    {
                        existing.Dispose();
                        // A shared host may be starting, or the legacy version owns the APO.
                        deadline = Environment.TickCount64 + 1400;
                    }
                    else
                    {
                    string exe = Environment.ProcessPath ?? throw new InvalidOperationException(Unavailable);
                    using var child = Process.Start(new ProcessStartInfo(exe, "--mix-hub")
                    {
                        UseShellExecute = false, CreateNoWindow = true
                    });
                    }
                }
            }
            if (!pipe.IsConnected) pipe.Connect((int)Math.Max(1, deadline - Environment.TickCount64));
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

    public void SetLevels(float toMic, float dry)
    {
        lock (queue)
        {
            gain = Level(toMic);
            this.dry = Level(dry, 1);
        }
    }

    public void SetDucking(bool on, int reduction, int threshold)
    {
        lock (queue) duck = on ? Math.Clamp(reduction, 0, 100) | (-Math.Clamp(threshold, -60, -20) << 8) : 0;
    }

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
            throw new InvalidDataException("Несовместимая версия микшера.");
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

    // Closing a pipe removes that source from the hub, independently of other clients.
    public void Dispose() => End(null);
}
