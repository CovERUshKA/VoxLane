#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Threading;
using SharedMic;

namespace VoxLane;

/// Voice producer for the shared mixer. It owns this client only, never the APO mapping.
internal sealed class MixDeckOutput : IMicOutput
{
    private readonly MixClient client;
    private readonly PcmBuffer audio = new();
    private readonly short[] stereo = new short[320 * 48 * 2];
    private readonly float[] mono = new float[320 * 48];
    private readonly System.Threading.Timer idle;
    private long lastInput;
    private bool closed, publishing, muted, includeOriginal = true;

    public static string? DeviceName() => MixHub.DeviceName();

    public MixDeckOutput() : this(new MixClient()) { }

    public MixDeckOutput(MixClient client)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        idle = new System.Threading.Timer(OnIdle, null, Timeout.Infinite, Timeout.Infinite);
        try { client.Role = MixRole.Voice; client.SetLevels(1f, 1f); }
        catch { idle.Dispose(); client.Dispose(); throw; }
    }

    public string? Error { get { lock (audio) return closed ? null : client.Error; } }
    public bool Active { get { lock (audio) return !closed && client.Active; } }
    public bool Mixing { get { lock (audio) return !closed && publishing && client.VoiceActive && client.Mixing; } }
    public double Peak { get { lock (audio) return audio.Peak; } }
    public long Dropped { get { lock (audio) return audio.Dropped; } }
    public int QueuedMs { get { lock (audio) return audio.Count / 48; } }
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
                ResetLocked();
            }
        }
    }
    public bool Muted
    {
        get { lock (audio) return muted; }
        set
        {
            lock (audio)
            {
                if (muted == value) return;
                muted = value;
                ResetLocked();
            }
        }
    }

    // The dry-mic setting only applies while the phone publishes voice frames.
    public bool IncludeOriginal
    {
        get { lock (audio) return includeOriginal; }
        set
        {
            lock (audio)
            {
                includeOriginal = value;
                if (!closed && publishing) client.SetLevels(1f, value ? 1f : 0f);
            }
        }
    }

    public void Push(ReadOnlySpan<byte> pcm, int sampleRate)
    {
        if (sampleRate is not (16_000 or 24_000 or 44_100 or 48_000)
            || pcm.IsEmpty || (pcm.Length & 1) != 0 || pcm.Length > sampleRate / 5) return;
        lock (audio)
        {
            if (closed || muted) return;
            long now = Environment.TickCount64;
            if ((publishing || audio.Count > 0) && now - lastInput >= 250) ResetLocked();
            lastInput = now;
            idle.Change(250, Timeout.Infinite);
            audio.Append(MemoryMarshal.Cast<byte, short>(pcm), sampleRate, 0);
            // The APO already buffers roughly 40 ms and corrects clock drift itself.
            // Hold back only the extra headroom requested by the user.
            int frames = audio.Count - Math.Max(0, audio.BufferMs - 40) * 48;
            if (frames <= 0) return;
            audio.ReadStereo(stereo, frames);
            for (int i = 0; i < frames; i++) mono[i] = stereo[2 * i] / 32768f;
            if (!publishing)
            {
                client.SetLevels(1f, includeOriginal ? 1f : 0f);
                publishing = true;
            }
            client.Push(mono.AsSpan(0, frames));
        }
    }

    private void OnIdle(object? state)
    {
        lock (audio)
        {
            if (closed || (!publishing && audio.Count == 0)) return;
            long age = Environment.TickCount64 - lastInput;
            if (age >= 250) ResetLocked();
            else idle.Change((int)(250 - age), Timeout.Infinite);
        }
    }

    private void ResetLocked()
    {
        if (closed) return;
        idle.Change(Timeout.Infinite, Timeout.Infinite);
        audio.Clear();
        Array.Clear(stereo);
        Array.Clear(mono);
        if (!publishing) return;
        publishing = false;
        client.Flush();
        client.SetLevels(1f, 1f);
    }

    public void Reset() { lock (audio) ResetLocked(); }

    public void Dispose()
    {
        lock (audio)
        {
            if (closed) return;
            try { ResetLocked(); }
            finally
            {
                closed = true;
                idle.Dispose();
                client.Dispose();
            }
        }
    }
}
