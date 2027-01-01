#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Threading;
using SharedMic;

namespace VoxLane;

/// Voice producer for the shared mixer. It owns this client only, never the APO mapping.
internal sealed class MixDeckOutput : IMicOutput
{
    private const int FlushMs = 250, ReleaseMs = 5000;
    private readonly Func<MixClient>? connect;
    private MixClient? client;
    private string? connectionError;
    private int session;
    private bool opening, requested;
    private readonly PcmBuffer audio = new();
    private readonly short[] stereo = new short[320 * 48 * 2];
    private readonly float[] mono = new float[320 * 48];
    private readonly System.Threading.Timer idle;
    private long lastInput;
    private bool closed, publishing, muted, includeOriginal = true;

    public static string? DeviceName() => MixHub.DeviceName();

    public MixDeckOutput() : this(static () => new MixClient()) { }

    // Keep an explicitly supplied client attached for the lifetime of the output.
    // The factory path instead owns a connection only while the phone sends audio.
    internal MixDeckOutput(Func<MixClient> connect)
    {
        this.connect = connect ?? throw new ArgumentNullException(nameof(connect));
        idle = new System.Threading.Timer(OnIdle, null, Timeout.Infinite, Timeout.Infinite);
    }

    public MixDeckOutput(MixClient client)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        idle = new System.Threading.Timer(OnIdle, null, Timeout.Infinite, Timeout.Infinite);
        try { client.Role = MixRole.Voice; client.SetLevels(1f, 1f); }
        catch { idle.Dispose(); client.Dispose(); throw; }
    }

    // MainWindow translates the error key with L.T in the currently selected language.
    public string? Error { get { lock (audio) return closed ? null : connectionError ?? client?.Error; } }
    public bool Active { get { lock (audio) return !closed && client?.Active == true; } }
    public bool Mixing { get { lock (audio) return !closed && publishing && client is { VoiceActive: true, Mixing: true }; } }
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
                if (!closed && publishing) client?.SetLevels(1f, value ? 1f : 0f);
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
            if ((publishing || audio.Count > 0) && now - lastInput >= FlushMs) FlushLocked();
            lastInput = now;
            idle.Change(FlushMs, Timeout.Infinite);
            if (connect != null && client?.Error is { } lost)
            {
                FlushLocked();
                if (requested) connectionError = lost;
                client = null; // MixClient closes the pipe itself on failure.
            }
            requested = true;
            if (client == null)
            {
                // Never retain caller audio or queue samples during a slow pipe handshake.
                if (connectionError == null) RequestLocked();
                return;
            }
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

    private void RequestLocked()
    {
        if (opening) return;
        opening = ThreadPool.QueueUserWorkItem(static job => job.Output.Open(job.Session),
            (Output: this, Session: session), preferLocal: false);
    }

    private void Open(int attempt)
    {
        MixClient? next = null;
        string? failure = null;
        try
        {
            // Connecting can start a hub and wait several seconds. Never hold the
            // audio lock during either the handshake or disposal of a late result.
            lock (audio)
                if (closed || attempt != session) return;
            next = connect!();
            next.Role = MixRole.Voice;
            next.SetLevels(1f, 1f);
        }
        catch (Exception ex)
        {
            failure = ex is InvalidOperationException ? ex.Message :
                "Не удалось открыть выход. Закройте старый MixDeck и повторите.";
        }
        finally
        {
            lock (audio)
            {
                opening = false;
                if (!closed && attempt == session)
                {
                    connectionError = failure;
                    if (failure == null) { client = next; next = null; }
                }
                else if (!closed && requested) RequestLocked();
            }
            next?.Dispose();
        }
    }

    private void OnIdle(object? state)
    {
        MixClient? release = null;
        lock (audio)
        {
            if (closed) return;
            long age = Environment.TickCount64 - lastInput;
            if (age < FlushMs) { idle.Change((int)(FlushMs - age), Timeout.Infinite); return; }
            if (publishing || audio.Count > 0) FlushLocked();
            if (connect == null) return;
            if (age < ReleaseMs) { idle.Change((int)(ReleaseMs - age), Timeout.Infinite); return; }
            ResetLocked();
            release = client;
            client = null;
        }
        release?.Dispose();
    }

    private void ResetLocked()
    {
        if (closed) return;
        ++session;
        requested = false;
        connectionError = null;
        if (connect == null) idle.Change(Timeout.Infinite, Timeout.Infinite);
        FlushLocked();
        if (connect != null && client?.Error != null) client = null;
    }

    private void FlushLocked()
    {
        audio.Clear();
        Array.Clear(stereo);
        Array.Clear(mono);
        if (!publishing) return;
        publishing = false;
        client?.Flush();
        client?.SetLevels(1f, 1f);
    }

    public void Reset() { lock (audio) ResetLocked(); }

    public void Dispose()
    {
        MixClient? release;
        lock (audio)
        {
            if (closed) return;
            ResetLocked();
            closed = true;
            idle.Dispose();
            release = client;
            client = null;
        }
        release?.Dispose();
    }
}
