using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Channels;

namespace VoxLane;

internal sealed record Adapter(IPAddress Address, string Name, int Score)
{
    public override string ToString() => Address.ToString();
    public static bool Private(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var a = ip.GetAddressBytes();
        return a[0] is 10 or 127 || (a[0] == 192 && a[1] == 168) ||
               (a[0] == 172 && a[1] is >= 16 and <= 31) || (a[0] == 169 && a[1] == 254);
    }
    public static Adapter[] List()
    {
        var all = new List<Adapter>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            try
            {
                var props = nic.GetIPProperties();
                var score = nic.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet ? 30 : 0;
                if (props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork)) score += 20;
                if (new[] { "VPN", "virtual", "Hyper-V", "TAP-", "TUN", "WireGuard", "Hamachi" }.Any(s => nic.Description.Contains(s,StringComparison.OrdinalIgnoreCase))) score -= 60;
                foreach (var entry in props.UnicastAddresses.Where(u => Private(u.Address)))
                    all.Add(new(entry.Address, nic.Name, score + (entry.Address.GetAddressBytes()[0] == 192 ? 10 : 0)));
            }
            catch (NetworkInformationException) { }
        }
        return all.OrderByDescending(a => a.Score).DistinctBy(a => a.Address).ToArray();
    }
}

internal sealed class Receiver : IDisposable
{
    internal const int Port = 46781;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TcpListener listener;
    private readonly X509Certificate2 certificate;
    private readonly object gate = new();
    private readonly SemaphoreSlim capacity = new(6);
    private readonly Queue<long> failures = new();
    private TcpClient? active;
    public string Pin { get; } = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
    public string Key { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    public string Fingerprint => certificate.GetCertHashString(HashAlgorithmName.SHA256).ToLowerInvariant();
    public string PairUri => $"voxlane://pair?ip={Address}&key={Key}&fp={Fingerprint}";
    public IPAddress Address { get; }
    public volatile int Rate;
    public volatile bool PhoneMuted;
    public volatile string Peer = "";
    public volatile Downlink? ReturnPath;
    public volatile string Error = "";
    public long Frames;
    private readonly Func<IMicOutput?> sink;
    public Receiver(IPAddress address, Func<IMicOutput?> getSink)
    {
        Address = address;
        sink = getSink;
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest("CN=VoxLane", key, HashAlgorithmName.SHA256);
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(address);
        req.CertificateExtensions.Add(san.Build());
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature,true));
        using var temp = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(90));
        // Schannel needs a key container for inbound TLS on some Windows builds.
        var pfx = temp.Export(X509ContentType.Pfx);
        try { certificate = X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.UserKeySet); }
        finally { CryptographicOperations.ZeroMemory(pfx); }
        listener = new TcpListener(address, Port);
        try { listener.Start(8); }
        catch { certificate.Dispose(); throw; }
        _ = Task.Run(() => Serve(lifetime.Token));
    }

    private async Task Serve(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                if (client.Client.RemoteEndPoint is not IPEndPoint remote || !Adapter.Private(remote.Address) || !capacity.Wait(0))
                { client.Dispose(); continue; }
                _ = Handle(client, remote.Address, ct);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (Exception) { Error = L.T("Сеть недоступна. Обновите список сетей."); }
    }
    private static bool Equal(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    private string Claim(TcpClient client, string code, int rate)
    {
        lock (gate)
        {
            if (lifetime.IsCancellationRequested || active != null) return "BUSY";
            var now = Environment.TickCount64;
            while (failures.TryPeek(out var first) && now - first > 60000) failures.Dequeue();
            if (!(rate is 16000 or 24000 or 44100 or 48000) ||
                !(Equal(code,Key) || (failures.Count < 8 && Equal(code,Pin))))
            {
                if (failures.Count < 8) failures.Enqueue(now);
                return "DENIED";
            }
            failures.Clear();
            active = client;
            return "OK";
        }
    }

    private async Task Handle(TcpClient client, IPAddress ip, CancellationToken ct)
    {
        try
        {
            client.NoDelay = true;
            using var tls = new SslStream(client.GetStream(),false);
            using var session = CancellationTokenSource.CreateLinkedTokenSource(ct);
            session.CancelAfter(6000);
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions {
                ServerCertificate = certificate,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                AllowRenegotiation = false
            },session.Token);
            var buffer = new byte[4096];
            int pos = 0;
            while (true)
            {
                if (pos >= 80) return;
                await tls.ReadExactlyAsync(buffer.AsMemory(pos,1),session.Token);
                if (buffer[pos] == 10) break;
                pos++;
            }
            var fields = Encoding.ASCII.GetString(buffer,0,pos).Split(' ');
            if (fields.Length != 4 || fields[0] != "VOX2" || fields[3] is not ("1" or "0") || !int.TryParse(fields[2],out int rate)) return;
            var reply = Claim(client,fields[1],rate);
            await tls.WriteAsync(Encoding.ASCII.GetBytes(reply + "\n"),session.Token);
            if (reply != "OK") return;
            Peer = ip.ToString();
            PhoneMuted = false;
            Interlocked.Exchange(ref Frames,0);
            using var sending = CancellationTokenSource.CreateLinkedTokenSource(session.Token);
            var downlink = new Downlink();
            ReturnPath = fields[3] == "1" ? downlink : null;
            Rate = rate;
            var sender = downlink.SendLoop(tls, sending.Token, client);
            try
            {
              while (!session.IsCancellationRequested)
              {
                session.CancelAfter(4000);
                await tls.ReadExactlyAsync(buffer.AsMemory(0,2),session.Token);
                int size = BinaryPrimitives.ReadUInt16BigEndian(buffer);
                if (size == 0)
                {
                    if (!PhoneMuted) sink()?.Reset();
                    PhoneMuted = true;
                }
                else
                {
                    if ((size & 1) != 0 || size < rate/100 || size > rate*2/25) return;
                    await tls.ReadExactlyAsync(buffer.AsMemory(0,size),session.Token);
                    lock (gate)
                    {
                        if (ct.IsCancellationRequested) return;
                        PhoneMuted = false;
                        sink()?.Push(buffer.AsSpan(0,size),rate);
                        Interlocked.Increment(ref Frames);
                    }
                }
              }
            }
            finally
            {
                sending.Cancel();
                await sender;
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or AuthenticationException or OperationCanceledException or ObjectDisposedException) { }
        finally
        {
            lock (gate)
            {
                if (active == client)
                {
                    if (!ct.IsCancellationRequested) sink()?.Reset();
                    ReturnPath = null;
                    Rate = 0;
                    PhoneMuted = false;
                    Peer = "";
                    active = null;
                }
            }
            client.Dispose();
            capacity.Release();
        }
    }
    public void Dispose()
    {
        lifetime.Cancel();
        listener.Stop();
        lock (gate) { active?.Dispose(); sink()?.Reset(); }
        certificate.Dispose();
    }
}

// Each connection owns a separate, bounded playback queue. Audio cannot cross sessions.
internal sealed class Downlink
{
    private readonly Channel<ReadOnlyMemory<byte>> audio =
        Channel.CreateBounded<ReadOnlyMemory<byte>>(new BoundedChannelOptions(5) {
            SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest
        });
    public long Packets;
    public void Submit(ReadOnlyMemory<byte> chunk)
    {
        if (chunk.Length is > 0 and <= 16384 && chunk.Length % 4 == 0) audio.Writer.TryWrite(chunk);
    }

    public async Task SendLoop(SslStream net, CancellationToken ct, TcpClient owner)
    {
        var buffer = new byte[16387];
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                ReadOnlyMemory<byte> chunk;
                if (!audio.Reader.TryRead(out chunk))
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    idle.CancelAfter(950);
                    try { chunk = await audio.Reader.ReadAsync(idle.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { chunk = default; }
                }
                int length = 1;
                buffer[0] = 1;
                if (chunk.Length != 0)
                {
                    buffer[0] = 2;
                    BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(1), (ushort)chunk.Length);
                    chunk.Span.CopyTo(buffer.AsSpan(3));
                    length = chunk.Length + 3;
                }
                limit.CancelAfter(1800);
                await net.WriteAsync(buffer.AsMemory(0,length), limit.Token);
                limit.CancelAfter(Timeout.Infinite);
                if (length > 1) Interlocked.Increment(ref Packets);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            if (!ct.IsCancellationRequested) owner.Dispose();
        }
    }
}
