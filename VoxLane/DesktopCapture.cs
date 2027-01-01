#nullable enable
using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace VoxLane;

/// Shared-mode loopback of an explicitly selected Windows playback endpoint.
/// The callback must enqueue promptly. Each packet has its own managed storage.
internal sealed class DesktopCapture : IDisposable
{
    private readonly Action<ReadOnlyMemory<byte>> send;
    private readonly Thread thread;
    private readonly AutoResetEvent wake = new(false);
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object meter = new();
    private double peak;
    private long measured;
    private volatile bool closed;
    private volatile string? error;

    public string? Error => error;
    public double Peak
    {
        get { lock (meter) return peak * Math.Exp(-(Environment.TickCount64 - measured) / 160.0); }
    }

    public static int DefaultDevice() => AudioEngine.DefaultRenderIndex();

    public static bool IsCable(string name) =>
        name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase);

    public DesktopCapture(int deviceIndex, Action<ReadOnlyMemory<byte>> send, bool cableToApo = false)
    {
        this.send = send ?? throw new ArgumentNullException(nameof(send));
        var endpoints = AudioEngine.Endpoints();
        if ((uint)deviceIndex >= endpoints.Length)
            throw new ArgumentOutOfRangeException(nameof(deviceIndex), L.T("Выберите устройство воспроизведения."));
        var device = endpoints[deviceIndex];
        if (cableToApo != IsCable(device.Name))
            throw new ArgumentException(L.T("Для звука ПК выберите наушники или динамики. Виртуальный кабель занят микрофоном."));

        thread = new Thread(() => Capture(device.Id))
        {
            Name = "VoxLane WASAPI loopback",
            Priority = ThreadPriority.AboveNormal,
            IsBackground = true
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try { ready.Task.GetAwaiter().GetResult(); }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        lock (meter)
        {
            if (closed) return;
            closed = true;
            peak = 0;
            wake.Set();
        }
        if (Thread.CurrentThread != thread) thread.Join();
    }

    private void Publish(ReadOnlyMemory<byte> packet)
    {
        if (closed) return;
        int max = 0;
        foreach (short value in MemoryMarshal.Cast<byte, short>(packet.Span))
            max = Math.Max(max, Math.Abs((int)value));
        lock (meter)
        {
            if (closed) return;
            peak = Math.Max(Peak, max / 32768.0);
            measured = Environment.TickCount64;
        }
        send(packet);
    }

    private void Capture(string id)
    {
        AudioEngine.IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        bool started = false;
        try
        {
            client = AudioEngine.OpenEndpoint(id);
            client.GetMixFormat(out IntPtr formatPtr);
            DesktopPcm converter;
            try
            {
                converter = DesktopPcm.FromMixFormat(formatPtr, Publish);
                const uint flags = 0x00020000 | 0x00040000 | 0x00080000; // loopback, event, no persistence
                client.Initialize(0, flags, 400_000, 0, formatPtr, IntPtr.Zero);
            }
            finally { Marshal.FreeCoTaskMem(formatPtr); }
            client.GetBufferSize(out int capacity);
            var input = new byte[checked(capacity * converter.Align)];
            client.SetEventHandle(wake.SafeWaitHandle.DangerousGetHandle());
            var captureId = typeof(IAudioCaptureClient).GUID;
            client.GetService(ref captureId, out object service);
            capture = (IAudioCaptureClient)service;
            client.Start();
            started = true;
            ready.SetResult();

            long lastData = 0, lastSilence = 0;
            int tail = 0;
            while (!closed)
            {
                wake.WaitOne(tail > 0 ? 10 : 100);
                while (!closed)
                {
                    capture.GetNextPacketSize(out int count);
                    if (count == 0) break;
                    capture.GetBuffer(out IntPtr source, out int frames, out uint flags, IntPtr.Zero, IntPtr.Zero);
                    if (frames == 0) break;
                    int bytes = checked(frames * converter.Align);
                    try
                    {
                        if ((flags & 2) != 0 || source == IntPtr.Zero) Array.Clear(input, 0, bytes);
                        else Marshal.Copy(source, input, 0, bytes);
                    }
                    finally { capture.ReleaseBuffer(frames); }
                    if ((flags & 1) != 0) converter.Finish();
                    converter.Append(input.AsSpan(0, bytes));
                    lastData = Environment.TickCount64;
                    tail = 8;
                }

                // WASAPI can stop delivering events altogether when the last player closes.
                // Finish a partial frame and let the phone drain its short playback queue.
                long now = Environment.TickCount64;
                if (!closed && tail > 0 && now - lastData >= 25 && now - lastSilence >= 9)
                {
                    converter.Finish();
                    Publish(new byte[DesktopPcm.PacketBytes]);
                    lastSilence = now;
                    tail--;
                }
            }
        }
        catch (Exception ex)
        {
            error = ex is NotSupportedException ? ex.Message :
                L.F("Не удалось получить звук ПК (0x{0}). Проверьте устройство воспроизведения.", ex.HResult.ToString("X8"));
            ready.TrySetException(new InvalidOperationException(error, ex));
        }
        finally
        {
            if (started && client != null)
                try { client.Stop(); } catch (COMException) { }
            AudioEngine.Release(capture);
            AudioEngine.Release(client);
            lock (meter) { closed = true; wake.Dispose(); }
        }
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr source, out int frames, out uint flags, IntPtr devicePosition, IntPtr qpc);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }
}

/// Convert native shared-engine PCM or float to 10 ms chunks of stereo PCM16, 48 kHz.
internal sealed class DesktopPcm
{
    public const int PacketBytes = 480 * 4;
    private readonly Action<ReadOnlyMemory<byte>> send;
    private readonly int rate, width;
    private readonly bool floating;
    private readonly (float L, float R)[] mix;
    private byte[] packet = new byte[PacketBytes];
    private int used, phase;
    private float prevL, prevR;
    private bool initialized;
    public int Align => mix.Length * width;

    public static DesktopPcm FromMixFormat(IntPtr data, Action<ReadOnlyMemory<byte>> send)
    {
        var f = Marshal.PtrToStructure<AudioEngine.WaveFormat>(data);
        uint mask = 0;
        if (f.Tag == 0xfffe && f.Extra >= 22) // WAVEFORMATEXTENSIBLE
        {
            mask = unchecked((uint)Marshal.ReadInt32(data, 20));
            var subtype = Marshal.PtrToStructure<Guid>(data + 24);
            if (subtype == new Guid("00000003-0000-0010-8000-00AA00389B71")) f.Tag = 3;
            else if (subtype == new Guid("00000001-0000-0010-8000-00AA00389B71")) f.Tag = 1;
        }
        if (f.Tag is not (1 or 3) || f.Align != f.Channels * (f.Bits / 8))
            throw Unsupported();
        return new DesktopPcm(f.Rate, f.Channels, f.Bits, f.Tag == 3, mask, send);
    }

    private static NotSupportedException Unsupported() =>
        new(L.T("Выберите формат PCM или Float в свойствах устройства воспроизведения Windows."));

    internal DesktopPcm(int rate, int channels, int bits, bool floating, uint mask, Action<ReadOnlyMemory<byte>> send)
    {
        if (rate is < 8000 or > 384000 || channels is < 1 or > 32 ||
            bits is not (8 or 16 or 24 or 32) || (floating && bits != 32)) throw Unsupported();
        this.rate = rate;
        this.send = send;
        this.floating = floating;
        width = bits / 8;
        mix = new (float, float)[channels];
        for (int i = 0; i < channels; i++)
        {
            // WAVEFORMATEXTENSIBLE orders channels by ascending set bit in the speaker mask.
            uint speaker = mask == 0 ? 1u << i : mask & (0u - mask);
            if (mask != 0) mask &= mask - 1;
            mix[i] = channels == 1 ? (1f, 1f) : speaker switch
            {
                1 => (1f, 0f), 2 => (0f, 1f), 4 => (0.7071f, 0.7071f),
                8 => (0.35f, 0.35f),
                16 or 64 or 512 or 4096 or 32768 => (0.7071f, 0f),
                32 or 128 or 1024 or 16384 or 131072 => (0f, 0.7071f),
                _ => (0.5f, 0.5f)
            };
        }
    }

    private float Decode(ReadOnlySpan<byte> sample)
    {
        if (floating)
        {
            float value = BinaryPrimitives.ReadSingleLittleEndian(sample);
            return float.IsFinite(value) ? Math.Clamp(value, -1f, 1f) : 0;
        }
        return width switch
        {
            1 => (sample[0] - 128) / 128f,
            2 => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768f,
            3 => ((sample[0] << 8) | (sample[1] << 16) | (sample[2] << 24)) / 2147483648f,
            _ => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f
        };
    }

    public void Append(ReadOnlySpan<byte> source)
    {
        while (source.Length >= Align)
        {
            float left = 0, right = 0;
            foreach (var coeff in mix)
            {
                float value = Decode(source);
                source = source[width..];
                left += coeff.L * value;
                right += coeff.R * value;
            }
            if (rate > 48000)
            {
                // Average each source interval with its fractional overlap when downsampling.
                int share = Math.Min(48000, rate - phase);
                prevL += share * left;
                prevR += share * right;
                phase += share;
                if (phase == rate)
                {
                    Write(prevL / rate, prevR / rate);
                    phase = 48000 - share;
                    prevL = phase * left;
                    prevR = phase * right;
                }
                continue;
            }
            if (!initialized) { prevL = left; prevR = right; initialized = true; }
            phase += 48000;
            while (phase >= rate)
            {
                phase -= rate;
                float fraction = phase / 48000f;
                Write(left + (prevL - left) * fraction, right + (prevR - right) * fraction);
            }
            prevL = left;
            prevR = right;
        }
    }

    private static short ToShort(float v) => (short)Math.Clamp(MathF.Round(v * 32768f), -32768, 32767);

    private void Write(float left, float right)
    {
        BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(used), ToShort(left));
        BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(used + 2), ToShort(right));
        used += 4;
        if (used == PacketBytes) Emit();
    }

    private void Emit()
    {
        var outgoing = packet;
        packet = new byte[PacketBytes];
        used = 0;
        send(outgoing);
    }

    public void Finish()
    {
        if (used > 0) Emit(); // unfilled bytes are zero
        initialized = false;
        phase = 0;
        prevL = prevR = 0;
    }
}
