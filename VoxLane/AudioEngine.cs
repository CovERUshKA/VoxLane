#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace VoxLane;

internal interface IMicOutput : IDisposable
{
    bool Muted { get; set; }
    double GainDb { get; set; }
    bool Gate { get; set; }
    int BufferMs { get; set; }
    double Peak { get; }
    int QueuedMs { get; }
    long Dropped { get; }
    string? Error { get; }
    void Push(ReadOnlySpan<byte> pcm, int sampleRate);
    void Reset();
}

/// One shared-mode WASAPI render stream. All stream operations run on the audio thread.
internal sealed class AudioEngine : IMicOutput
{
    private static Endpoint[]? snapshot;

    public static string[] Devices()
    {
        Endpoint[] endpoints;
        try { endpoints = Enumerate(); }
        catch (COMException) { endpoints = []; }
        Volatile.Write(ref snapshot, endpoints);
        return Array.ConvertAll(endpoints, e => e.Name);
    }

    internal static Endpoint[] Endpoints()
    {
        var current = Volatile.Read(ref snapshot);
        if (current != null) return current;
        Devices();
        return Volatile.Read(ref snapshot)!;
    }

    public static int FindCable() => Array.FindIndex(Endpoints(),
        e => e.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));

    internal static int DefaultRenderIndex()
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            enumerator.GetDefaultAudioEndpoint(0, 0, out device); // eRender, eConsole
            device.GetId(out string id);
            return Array.FindIndex(Endpoints(), e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
        catch (COMException) { return -1; }
        finally { Release(device); Release(enumerator); }
    }

    internal static IAudioClient OpenEndpoint(string id)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        try
        {
            enumerator.GetDevice(id, out device);
            var clientId = typeof(IAudioClient).GUID;
            device.Activate(ref clientId, 23, IntPtr.Zero, out var client);
            return client;
        }
        finally { Release(device); Release(enumerator); }
    }

    private readonly PcmBuffer audio = new();
    private readonly AutoResetEvent wake = new(false);
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread thread;
    private bool closed, flush, running, muted;
    private int padding;
    private long lastPacket;
    private volatile string? error;

    public string? Error => error;
    public bool Muted
    {
        get { lock (audio) return muted; }
        set
        {
            lock (audio)
            {
                if (muted == value) return;
                muted = value;
                FlushLocked();
            }
        }
    }

    public double GainDb
    {
        get { lock (audio) return audio.GainDb; }
        set { lock (audio) audio.GainDb = double.IsFinite(value) ? Math.Clamp(value, -24, 24) : 0; }
    }

    public bool Gate
    {
        get { lock (audio) return audio.Gate; }
        set { lock (audio) audio.Gate = value; }
    }

    public int BufferMs
    {
        get { lock (audio) return audio.BufferMs; }
        set
        {
            lock (audio)
            {
                int ms = Math.Clamp(value, 20, 120);
                if (audio.BufferMs == ms) return;
                audio.BufferMs = ms;
                FlushLocked();
            }
        }
    }

    public double Peak { get { lock (audio) return audio.Peak; } }
    public int QueuedMs { get { lock (audio) return (audio.Count + padding) / 48; } }
    public long Dropped { get { lock (audio) return audio.Dropped; } }

    public AudioEngine(int deviceIndex)
    {
        var endpoints = Endpoints();
        if ((uint)deviceIndex >= endpoints.Length)
            throw new ArgumentOutOfRangeException(nameof(deviceIndex), L.T("Выберите устройство вывода."));
        // Keep the selected endpoint ID even if the device order changes during setup.
        string id = endpoints[deviceIndex].Id;
        thread = new Thread(() => Render(id))
        {
            Name = "VoxLane WASAPI",
            Priority = ThreadPriority.AboveNormal,
            IsBackground = true
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try { ready.Task.GetAwaiter().GetResult(); }
        catch { Dispose(); throw; }
    }

    public void Push(ReadOnlySpan<byte> pcm, int sampleRate)
    {
        if (sampleRate is not (16_000 or 24_000 or 44_100 or 48_000)
            || pcm.IsEmpty || (pcm.Length & 1) != 0 || pcm.Length > sampleRate / 5)
            return; // s16le mono, up to 100 ms per packet
        lock (audio)
        {
            if (closed || muted || error != null) return;
            long now = Environment.TickCount64;
            if (now - lastPacket > 250 && audio.Count != 0) FlushLocked();
            lastPacket = now;
            audio.Append(MemoryMarshal.Cast<byte, short>(pcm), sampleRate, padding);
            if (!running || padding < 480) wake.Set();
        }
    }

    public void Reset() { lock (audio) FlushLocked(); }

    private void FlushLocked()
    {
        audio.Clear();
        padding = 0;
        flush = true;
        if (!closed) wake.Set();
    }

    public void Dispose()
    {
        lock (audio)
        {
            if (closed) return;
            closed = true;
            audio.Clear();
            padding = 0;
            wake.Set();
        }
        thread.Join();
        wake.Dispose();
    }

    private void Render(string id)
    {
        IAudioClient? client = null;
        IAudioRenderClient? render = null;
        try
        {
            client = OpenEndpoint(id);
            var format = new WaveFormat { Tag = 1, Channels = 2, Rate = 48000, BytesPerSecond = 192000, Align = 4, Bits = 16 };
            const uint flags = 0x80000000 | 0x08000000 | 0x00040000 | 0x00080000; // conversion, high-quality SRC, event, no persistence
            IntPtr formatPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WaveFormat>());
            try
            {
                Marshal.StructureToPtr(format, formatPtr, false);
                client.Initialize(0, flags, 300_000, 0, formatPtr, IntPtr.Zero);
            }
            finally { Marshal.FreeCoTaskMem(formatPtr); }
            client.GetBufferSize(out int capacity);
            client.SetEventHandle(wake.SafeWaitHandle.DangerousGetHandle());
            var renderId = typeof(IAudioRenderClient).GUID;
            client.GetService(ref renderId, out object service);
            render = (IAudioRenderClient)service;
            var stereo = new short[capacity * 2];
            ready.SetResult();

            while (true)
            {
                lock (audio)
                {
                    if (closed) break;
                    if (flush)
                    {
                        if (running) { client.Stop(); client.Reset(); running = false; }
                        flush = false;
                    }
                    if (running)
                    {
                        client.GetCurrentPadding(out padding);
                        if (padding == 0 && audio.Count == 0)
                        {
                            client.Stop();
                            client.Reset();
                            running = false;
                        }
                    }
                    // A short final packet must not be replayed after a prolonged pause.
                    if (!running && audio.Count > 0 && Environment.TickCount64 - lastPacket > 250)
                        audio.Clear();
                    if (running || audio.Count >= audio.BufferMs * 48)
                    {
                        int frames = Math.Min(capacity - padding, audio.Count);
                        if (frames > 0)
                        {
                            audio.ReadStereo(stereo, frames);
                            render.GetBuffer(frames, out IntPtr dest);
                            Marshal.Copy(stereo, 0, dest, frames * 2);
                            render.ReleaseBuffer(frames, 0);
                            padding += frames;
                            if (!running) { client.Start(); running = true; }
                        }
                    }
                }
                wake.WaitOne(running ? 60 : 300);
            }
        }
        catch (Exception ex)
        {
            error = L.F("Устройство вывода недоступно (0x{0}). Выберите его заново.", ex.HResult.ToString("X8"));
            ready.TrySetException(new InvalidOperationException(error, ex));
            lock (audio) { audio.Clear(); padding = 0; }
        }
        finally
        {
            if (running && client != null)
                try { client.Stop(); client.Reset(); } catch (COMException) { }
            Release(render);
            Release(client);
        }
    }

    internal sealed record Endpoint(string Id, string Name);

    private static Endpoint[] Enumerate()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDeviceCollection? collection = null;
        try
        {
            enumerator.EnumAudioEndpoints(0, 1, out collection); // eRender, DEVICE_STATE_ACTIVE
            collection.GetCount(out int n);
            List<Endpoint> result = [];
            var nameKey = new PropertyKey { Format = new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
            for (int i = 0; i < n; i++)
            {
                IMMDevice? dev = null;
                IPropertyStore? store = null;
                PropVariant value = default;
                try
                {
                    collection.Item(i, out dev);
                    dev.GetId(out string id);
                    dev.OpenPropertyStore(0, out store);
                    store.GetValue(ref nameKey, out value);
                    if (value.Type == 31 && Marshal.PtrToStringUni(value.String) is string name)
                        result.Add(new(id, name));
                }
                catch (COMException) { } // Device removed during enumeration
                finally { PropVariantClear(ref value); Release(store); Release(dev); }
            }
            return result.ToArray();
        }
        finally { Release(collection); Release(enumerator); }
    }

    internal static void Release(object? obj) { if (obj != null) Marshal.ReleaseComObject(obj); }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    internal struct WaveFormat { public ushort Tag, Channels; public int Rate, BytesPerSecond; public ushort Align, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Format; public int Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr String;
    }
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);

    // Unused entries are retained to preserve the COM vtable order.
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection collection);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        void GetCount(out int count);
        void Item(int index, out IMMDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid iid, int ctx, IntPtr parameters, out IAudioClient client);
        void OpenPropertyStore(int mode, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount();
        void GetAt();
        void GetValue(ref PropertyKey key, out PropVariant value);
    }
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        void Initialize(int share, uint flags, long duration, long period, IntPtr format, IntPtr session);
        void GetBufferSize(out int frames);
        void GetStreamLatency();
        void GetCurrentPadding(out int frames);
        void IsFormatSupported();
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod();
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }
    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioRenderClient
    {
        void GetBuffer(int frames, out IntPtr dest);
        void ReleaseBuffer(int frames, int flags);
    }
}

/// Single-owner bounded FIFO and DSP. Samples in the FIFO are 48 kHz mono at unity gain.
internal sealed class PcmBuffer
{
    private readonly float[] samples = new float[48 * 320];
    private int read, rate, phase, hold;
    private float previous;
    private double gateGain, volume, peak;
    private long metered;
    public int Count { get; private set; }
    public long Dropped { get; private set; }
    public double GainDb { get; set; }
    public bool Gate { get; set; }
    public int BufferMs { get; set; } = 40;
    public double Peak => peak * Math.Exp(-(Environment.TickCount64 - metered) / 160.0);

    public void Clear()
    {
        Array.Clear(samples);
        read = Count = rate = phase = hold = 0;
        gateGain = volume = peak = previous = 0;
    }

    public void Append(ReadOnlySpan<short> input, int sampleRate, int padding)
    {
        if (rate != sampleRate) { rate = sampleRate; phase = 0; previous = input[0]; }
        int frames = (phase + input.Length * 48000) / rate;
        // A delayed network burst should not keep increasing voice-chat latency.
        int target = Math.Max(BufferMs * 48, frames);
        int total = Count + padding + frames;
        if (total > target + Math.Max(1920, frames))
        {
            int discard = Math.Min(Count, total - target);
            read = (read + discard) % samples.Length;
            Count -= discard;
            if (discard != 0) { Dropped++; volume = 0; }
        }
        int write = (read + Count) % samples.Length;
        foreach (short sample in input)
        {
            // Integer phase keeps the exact output length across 44.1 kHz packet boundaries.
            phase += 48000;
            while (phase >= rate)
            {
                phase -= rate;
                samples[write] = (sample + (previous - sample) * (phase / 48000f)) / 32768f;
                if (++write == samples.Length) write = 0;
            }
            previous = sample;
        }
        Count += frames;
    }

    public void ReadStereo(short[] dest, int frames)
    {
        double targetVolume = Math.Pow(10, GainDb / 20);
        double blockPeak = 0;
        for (int offset = 0; offset < frames; offset += 240)
        {
            int length = Math.Min(frames - offset, 240);
            // Gate on input RMS (-46 dBFS), with a 140 ms hold and a slow release.
            if (Gate)
            {
                double power = 0;
                for (int i = 0; i < length; i++)
                {
                    var value = samples[(read + i) % samples.Length];
                    power += value * value;
                }
                if (power > 0.000025 * length) hold = 48 * 140;
            }
            double open = !Gate || hold > 0 ? 1 : 0;
            hold = Math.Max(0, hold - length);
            for (int i = 0; i < length; i++)
            {
                gateGain += (open - gateGain) * (open > 0 ? 0.025 : 0.00055);
                volume += (targetVolume - volume) * 0.008;
                double value = samples[read] * volume * gateGain;
                if (++read == samples.Length) read = 0;
                double magnitude = Math.Abs(value);
                // Soft knee above -1.94 dBFS, asymptotic ceiling at full scale.
                if (magnitude > 0.8) magnitude = 1 - 0.04 / (magnitude - 0.6);
                blockPeak = Math.Max(blockPeak, magnitude);
                short s = (short)Math.Round(Math.CopySign(magnitude, value) * 32767);
                int index = (offset + i) * 2;
                dest[index] = dest[index + 1] = s;
            }
        }
        Count -= frames;
        peak = Math.Max(Peak, blockPeak);
        metered = Environment.TickCount64;
    }
}
