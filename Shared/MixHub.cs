#nullable enable
using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Pipes;


namespace SharedMic;

/// Optional sender for an already installed MixDeckMic v2 capture effect.
/// Does not install or activate an APO, change audio settings, or read microphone samples.
internal static class MixHub
{
    private const string MutexName = @"Local\MixDeck_Pad_4499E87F";
    private const string ClassId = "{4499E87F-C614-4F0C-B551-211641044D54}";
    private const int Magic = 0x4D445831;
    private const int RingFrames = 16384, Duck = 64 + RingFrames * 4, Length = Duck + 8;
    private static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MixDeckMic");
    private static readonly string Data = Path.Combine(Root, "MixDeckMic.dat");
    private static readonly string Module = Path.Combine(Root, "MixDeckMic.dll");

    // Detection only. Do not map the audio bridge when listing available outputs.
    public static string? DeviceName()
    {
        try
        {
            using var record = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\MixDeck\CaptureEffect");
            if (!Guid.TryParse(record?.GetValue("Device") as string, out var guid)) return null;
            using var endpoint = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\" + guid.ToString("B"));
            if (endpoint?.GetValue("DeviceState") is not 1) return null;
            using var fx = endpoint.OpenSubKey("FxProperties");
            using var com = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\CLSID\" + ClassId + @"\InprocServer32");
            const string slot = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},";
            bool HasEffect(int index) => string.Equals(fx?.GetValue(slot + index) as string, ClassId, StringComparison.OrdinalIgnoreCase);
            if ((!HasEffect(1) && !HasEffect(5)) ||
                fx?.GetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5") is 1 ||
                !string.Equals(com?.GetValue(null) as string, Module, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Module) || !File.Exists(Data) || new FileInfo(Data).Length != Length) return null;
            foreach (string path in new[] { Root, Data, Module })
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
            using var properties = endpoint.OpenSubKey("Properties");
            if (properties?.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},14") is string full &&
                !string.IsNullOrWhiteSpace(full)) return full;
            string name = properties?.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string ?? "Микрофон";
            string? adapter = properties?.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string;
            return string.IsNullOrWhiteSpace(adapter) ? name : $"{name} ({adapter})";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }


    private const int Block = 480, VoiceRole = 0x40000000, MusicRole = 0x20000000;
    private static readonly int SessionId = Process.GetCurrentProcess().SessionId;

    public static int Run() => DeviceName() == null ? 2 :
        RunCore(Data, "MixDeck.Shared.V1." + SessionId, MutexName, 4000);

    // In-process integration tests only. No path, pipe or mutex is accepted from a command line.
    internal static int RunTest(string path, string pipeName, string mutexName, int idleMs = 4000)
        => RunCore(path, pipeName, mutexName, idleMs);

    private static int RunCore(string path, string pipeName, string mutexName, int idleMs)
    {
        try
        {
            using var mutex = new Mutex(true, mutexName, out bool first);
            if (!first) return 3;
            try
            {
                // Refuse to follow reparse points or to overwrite an unrelated file. The byte lock
                // also serializes writers in different Windows sessions, without blocking APO views.
                using var handle = CreateFileW(path, 0xC0000000, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info)
                    || info.Links != 1 || (info.Attributes & FileAttributes.ReparsePoint) != 0
                    || info.SizeHigh != 0 || info.SizeLow != Length) return 4;
                using var stream = new FileStream(handle, FileAccess.ReadWrite);
                stream.Lock(0, 1);
                using var map = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.ReadWrite,
                    HandleInheritability.None, true);
                using var view = map.CreateViewAccessor(0, Length, MemoryMappedFileAccess.ReadWrite);
                using var bridge = new Bridge(view);
                if (!bridge.Available) return 4;
                return new Mixer().Loop(bridge, pipeName, idleMs);
            }
            finally { mutex.ReleaseMutex(); }
        }
        catch (IOException) { return 4; }
        catch (UnauthorizedAccessException) { return 4; }
        catch (Exception) { return 5; }
    }

    // One bounded queue per connection. A client only ever controls its own source.
    private sealed class Source
    {
        private readonly float[] queue = new float[7200];
        private int head, count, tail, hold;
        private long first;
        private bool started;
        private float gain, dry, side = 1;
        private int role, duck;
        public bool Ready;
        public bool Voice => role == VoiceRole;
        public bool Deck => role == MusicRole;
        public float Dry => dry;
        public int Ducking => duck;

        public void Flush()
        {
            head = count = tail = hold = 0;
            side = 1;
            started = Ready = false;
            Array.Clear(queue);
        }

        public void Enqueue(ReadOnlySpan<float> pcm, float level, float original, int packed)
        {
            if (pcm.Length == 0) { Flush(); return; }
            if (!started && count == 0) first = Stopwatch.GetTimestamp();
            gain = level;
            dry = original;
            role = packed & (MusicRole | VoiceRole);
            duck = packed & 65535;
            if ((duck & 255) is < 1 or > 100 || (duck >> 8) is < 20 or > 60) duck = 0;
            int extra = count + pcm.Length - queue.Length;
            if (extra > 0) { head = (head + extra) % queue.Length; count -= extra; }
            int position = (head + count) % queue.Length;
            foreach (float f in pcm)
            {
                queue[position] = float.IsFinite(f) ? Math.Clamp(f, -1, 1) : 0;
                if (++position == queue.Length) position = 0;
            }
            count += pcm.Length;
        }

        public bool Prepare()
        {
            if (count != 0)
            {
                if (!started && count < 2 * Block && Stopwatch.GetElapsedTime(first).TotalMilliseconds < 14)
                    return false;
                started = true;
                tail = 7; // allow the APO's ~40 ms jitter buffer to finish the last packet
                return true;
            }
            if (tail > 0) { --tail; return true; }
            started = false;
            side = 1;
            hold = 0;
            return false;
        }

        // Voice is measured before the MixDeck dry fader. Apply a sample ramp to music only.
        public float Add(Span<float> destination, bool useSidechain, float energy)
        {
            float target = 1, step = 0;
            if (useSidechain && duck != 0)
            {
                float depth = (duck & 255) / 100f;
                if (energy >= MathF.Pow(10f, -(duck >> 8) * .1f)) hold = 10;
                if (hold > 0) { --hold; target = 1f - depth; }
                step = depth / (target < side ? 960 : 9600); // 20 ms attack, 200 ms release
            }
            else { side = 1; hold = 0; }
            for (int i = 0; i < Block; ++i)
            {
                side += Math.Clamp(target - side, -step, step);
                if (count == 0) continue;
                destination[i] += queue[head] * gain * side;
                queue[head] = 0;
                if (++head == queue.Length) head = 0;
                --count;
            }
            return side;
        }
    }

    private sealed class Mixer
    {
        private readonly object gate = new();
        private readonly List<Source> clients = new();
        private readonly byte[] status = new byte[16];
        private readonly float[] sum = new float[Block];
        private long idleSince;
        private float voiceMeter;

        // Only this thread touches the mapped file. Pipe reads and writes never block this clock.
        public int Loop(Bridge bridge, string pipeName, int idleMs)
        {
            using var shutdown = new CancellationTokenSource();
            using var timer = new AutoResetEvent(false);
            using var clock = CreateWaitableTimerExW(IntPtr.Zero, null, 2, 0x1F0003);
            long due = -100000;
            bool precise = !clock.IsInvalid && SetWaitableTimer(clock, ref due, 10, IntPtr.Zero, IntPtr.Zero, false);
            if (precise) timer.SafeWaitHandle = clock;
            Snapshot(bridge, false, 1);
            idleSince = Stopwatch.GetTimestamp();
            var listener = Task.Run(() => Serve(pipeName, shutdown.Token));
            long start = Stopwatch.GetTimestamp(), previous = 0;
            try
            {
                while (!listener.IsCompleted)
                {
                    if (precise) timer.WaitOne(40); else Thread.Sleep(5);
                    long tick = (Stopwatch.GetTimestamp() - start) * 100 / Stopwatch.Frequency;
                    if (tick <= previous) continue;
                    lock (gate)
                    {
                        if (!bridge.Owns()) return 4;
                        if (clients.Count == 0 && Stopwatch.GetElapsedTime(idleSince).TotalMilliseconds >= idleMs)
                            return 0;
                        // Bound catch-up after scheduler stalls rather than replaying old game audio.
                        previous = Math.Max(previous, tick - 4);
                        while (previous < tick) { Pulse(bridge); ++previous; }
                    }
                }
                return 5;
            }
            finally
            {
                shutdown.Cancel();
                try { listener.GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
                lock (gate)
                {
                    foreach (var c in clients) c.Flush();
                    Array.Clear(sum);
                }
            }
        }

        private void Pulse(Bridge bridge)
        {
            bool any = false, voice = false;
            float dry = 1, voiceFader = 1, duckGain = 1;
            int nativeDuck = 0;
            Array.Clear(sum);
            foreach (var c in clients)
            {
                if (!(c.Ready = c.Prepare())) continue;
                any = true;
                dry *= c.Dry;
                if (c.Deck) voiceFader *= c.Dry;
                if (c.Voice) { voice = true; c.Add(sum, false, 0); }
                else if (c.Ducking != 0 && (c.Deck || nativeDuck == 0)) nativeDuck = c.Ducking;
            }
            if (any)
            {
                float power = 0;
                voiceMeter = voice ? voiceMeter * .92f : 0;
                if (voice)
                {
                    for (int i = 0; i < Block; ++i)
                    {
                        float v = sum[i];
                        power += v * v;
                        voiceMeter = Math.Max(voiceMeter, Math.Abs(v));
                        sum[i] = v * voiceFader;
                    }
                    power /= Block;
                }
                foreach (var c in clients)
                    if (c.Ready && !c.Voice)
                        duckGain = Math.Min(duckGain, c.Add(sum, voice, power));
                // A connected but silent phone must not disable the physical microphone's
                // own detector. Suppress the native envelope only while the voice envelope
                // is actually attenuating background audio, so the two never multiply.
                bridge.Publish(sum, dry, duckGain < .99999f ? 0 : nativeDuck);
            }
            else
            {
                voiceMeter = 0;
                bridge.Stop();
            }
            Snapshot(bridge, voice, duckGain);
        }

        private void Snapshot(Bridge bridge, bool voice, float duckGain)
        {
            bool active = bridge.Recent(32), mixed = bridge.Publishing && bridge.Recent(48);
            int flags = (active ? 1 : 0) | (mixed ? 2 : 0) | (voice ? 4 : 0) |
                        ((int)(Math.Clamp(voiceMeter, 0, 1) * 65535) << 16);
            BinaryPrimitives.WriteInt32LittleEndian(status, 0x3148554D);
            BinaryPrimitives.WriteInt32LittleEndian(status.AsSpan(4), flags);
            BinaryPrimitives.WriteSingleLittleEndian(status.AsSpan(8), active ? bridge.Level(40, 0) : 0);
            BinaryPrimitives.WriteSingleLittleEndian(status.AsSpan(12), duckGain < .99999f ? duckGain :
                (active && mixed ? bridge.Level(Duck + 4, 1) : 1));
        }

        private async Task Serve(string pipeName, CancellationToken stop)
        {
            var tasks = new List<Task>();
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    tasks.RemoveAll(t => t.IsCompleted);
                    if (tasks.Count >= 16) { await Task.Delay(50, stop).ConfigureAwait(false); continue; }
                    var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 16, PipeTransmissionMode.Byte,
                        PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous, 32768, 1024);
                    try
                    {
                        await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                        if (!GetNamedPipeClientSessionId(pipe.SafePipeHandle, out uint id) || id != SessionId)
                        { pipe.Dispose(); continue; }
                        tasks.Add(Handle(pipe, stop));
                    }
                    catch { pipe.Dispose(); throw; }
                }
            }
            finally { if (stop.IsCancellationRequested) await Task.WhenAll(tasks).ConfigureAwait(false); }
        }

        private async Task Handle(NamedPipeServerStream pipe, CancellationToken stop)
        {
            using var connection = CancellationTokenSource.CreateLinkedTokenSource(stop);
            using var channel = pipe;
            var client = new Source();
            lock (gate) clients.Add(client);
            try
            {
                var send = Send(pipe, connection.Token);
                var read = Receive(pipe, client, connection.Token);
                await Task.WhenAny(read, send).ConfigureAwait(false);
                connection.Cancel();
                await Task.WhenAll(read, send).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException
                or InvalidDataException or InvalidOperationException) { }
            finally
            {
                lock (gate)
                {
                    client.Flush();
                    clients.Remove(client);
                    idleSince = Stopwatch.GetTimestamp();
                }
            }
        }

        private async Task Send(NamedPipeServerStream pipe, CancellationToken stop)
        {
            byte[] copy = new byte[16];
            while (!stop.IsCancellationRequested)
            {
                lock (gate) status.CopyTo(copy, 0);
                await pipe.WriteAsync(copy, stop).ConfigureAwait(false);
                await Task.Delay(100, stop).ConfigureAwait(false);
            }
        }

        private async Task Receive(NamedPipeServerStream pipe, Source source, CancellationToken stop)
        {
            byte[] hdr = new byte[16], data = new byte[4800 * 4];
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    await pipe.ReadExactlyAsync(hdr, stop).ConfigureAwait(false);
                    int n = BinaryPrimitives.ReadInt32LittleEndian(hdr);
                    float gain = BinaryPrimitives.ReadSingleLittleEndian(hdr.AsSpan(4));
                    float dry = BinaryPrimitives.ReadSingleLittleEndian(hdr.AsSpan(8));
                    int packed = BinaryPrimitives.ReadInt32LittleEndian(hdr.AsSpan(12));
                    if (n is < 0 or > 4800 || gain is not (>= 0 and <= 1) || dry is not (>= 0 and <= 1))
                        throw new InvalidDataException();
                    if (n != 0) await pipe.ReadExactlyAsync(data.AsMemory(0, n * 4), stop).ConfigureAwait(false);
                    lock (gate) source.Enqueue(MemoryMarshal.Cast<byte, float>(data.AsSpan(0, n * 4)), gain, dry, packed);
                }
            }
            finally { Array.Clear(data); }
        }
    }
    private sealed unsafe class Bridge : IDisposable
    {
        private readonly MemoryMappedViewAccessor view;
        private byte* p;
        private int generation;
        private long index;
        private readonly int savedMusic, savedVoice, savedDuck;
        public bool Available { get; }
        public bool Publishing { get; private set; }

        public Bridge(MemoryMappedViewAccessor view)
        {
            this.view = view;
            byte* address = null;
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref address);
            p = address + view.PointerOffset;
            int tag = Volatile.Read(ref *(int*)p);
            long age = GetTickCount64() - Volatile.Read(ref *(long*)(p + 16));
            if (tag != 0 && (tag != Magic || age is >= 0 and <= 500))
                return;
            generation = Volatile.Read(ref *(int*)(p + 4));
            savedMusic = Volatile.Read(ref *(int*)(p + 24));
            savedVoice = Volatile.Read(ref *(int*)(p + 28));
            savedDuck = Volatile.Read(ref *(int*)(p + Duck));
            if (tag != 0) Clear();
            Available = true;
        }

        public bool Owns() => Available && generation == Volatile.Read(ref *(int*)(p + 4))
            && Volatile.Read(ref *(int*)p) == (Publishing ? Magic : 0)
            && (!Publishing || Volatile.Read(ref *(long*)(p + 8)) == index);

        public bool Recent(int offset)
        {
            long tick = Volatile.Read(ref *(long*)(p + offset));
            return tick > 0 && GetTickCount64() - tick is >= 0 and < 350;
        }

        public float Level(int offset, float fallback)
        {
            float value = Volatile.Read(ref *(float*)(p + offset));
            return value is >= 0 and <= 1 ? value : fallback;
        }

        private void Clear()
        {
            Interlocked.Exchange(ref *(int*)p, 0);
            generation = Interlocked.Increment(ref *(int*)(p + 4));
            Volatile.Write(ref *(long*)(p + 8), index = 0);
            Volatile.Write(ref *(long*)(p + 16), 0);
            Volatile.Write(ref *(long*)(p + 56), 0);
            new Span<byte>(p + 64, RingFrames * 4).Clear();
        }

        public void Publish(ReadOnlySpan<float> samples, float dry, int duck)
        {
            long now = GetTickCount64();
            if (!Publishing)
            {
                Clear();
                Volatile.Write(ref *(long*)(p + 56), now);
                Volatile.Write(ref *(float*)(p + 24), 1f);
                Publishing = true;
            }
            Volatile.Write(ref *(float*)(p + 28), dry);
            Volatile.Write(ref *(int*)(p + Duck), duck);
            float* ring = (float*)(p + 64);
            foreach (float x in samples)
            {
                float d = Math.Abs(x) - .9f;
                ring[(int)(index++ & (RingFrames - 1))] = d <= 0 ? x : MathF.CopySign(.9f + d / (1 + 10 * d), x);
            }
            Volatile.Write(ref *(long*)(p + 8), index);
            Volatile.Write(ref *(long*)(p + 16), now);
            Volatile.Write(ref *(int*)p, Magic);
        }

        public void Stop()
        {
            if (!Publishing || !Owns()) return;
            Clear();
            Volatile.Write(ref *(int*)(p + 24), savedMusic);
            Volatile.Write(ref *(int*)(p + 28), savedVoice);
            Volatile.Write(ref *(int*)(p + Duck), savedDuck);
            Publishing = false;
        }

        public void Dispose()
        {
            Stop();
            view.SafeMemoryMappedViewHandle.ReleasePointer();
            p = null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoByHandle
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoByHandle info);
    [DllImport("kernel32.dll")]
    private static extern long GetTickCount64();
    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeClientSessionId(SafePipeHandle pipe, out uint id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(SafeWaitHandle handle, ref long due, int period,
        IntPtr callback, IntPtr state, bool resume);
}
