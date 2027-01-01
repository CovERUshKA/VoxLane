using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace VoxLane;

// Intentionally serves only the APK embedded at build time. No access to files on the PC.
internal sealed class ApkShare : IDisposable
{
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly string path = "/" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12)) + "/VoxLane.apk";
    public string Url { get; }
    public long Deadline { get; } = Environment.TickCount64 + 300000;
    private readonly SemaphoreSlim capacity = new(4);
    private static Stream? Open() => typeof(ApkShare).Assembly.GetManifestResourceStream("VoxLane.apk");
    public ApkShare(IPAddress address)
    {
        using var check = Open() ?? throw new FileNotFoundException(L.T("В этой сборке нет APK."));
        listener = new TcpListener(address, 46782);
        listener.Start(4);
        Url = $"http://{address}:46782{path}";
        stop.CancelAfter(TimeSpan.FromMinutes(5));
        _ = Task.Run(() => Serve(stop.Token));
    }
    private async Task Serve(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var socket = await listener.AcceptTcpClientAsync(ct);
                if (socket.Client.RemoteEndPoint is not IPEndPoint remote || !Adapter.Private(remote.Address) || !capacity.Wait(0))
                { socket.Dispose(); continue; }
                _ = Send(socket,ct);
            }
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ObjectDisposedException) { }
        finally { listener.Stop(); }
    }
    private async Task Send(TcpClient client,CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(12000);
            var net = client.GetStream();
            var bytes = new byte[8192];
            int len = 0;
            while (true)
            {
                int n = await net.ReadAsync(bytes.AsMemory(len),timeout.Token);
                if (n == 0) return;
                len += n;
                if (bytes.AsSpan(0,len).IndexOf("\r\n\r\n"u8) >= 0) break;
            }
            var req = Encoding.ASCII.GetString(bytes,0,len).Split('\r')[0].Split(' ');
            if (req.Length != 3 || req[1] != path || req[0] is not ("GET" or "HEAD"))
            {
                await net.WriteAsync("HTTP/1.1 404 Not Found\r\nConnection: close\r\nContent-Length: 0\r\n\r\n"u8.ToArray(),timeout.Token);
                return;
            }
            using var apk = Open()!;
            var head = "HTTP/1.1 200 OK\r\nContent-Type: application/vnd.android.package-archive\r\n" +
                       "Content-Disposition: attachment; filename=\"VoxLane.apk\"\r\n" +
                       $"Cache-Control: no-store\r\nContent-Length: {apk.Length}\r\nConnection: close\r\n\r\n";
            await net.WriteAsync(Encoding.ASCII.GetBytes(head),timeout.Token);
            if (req[0] == "GET") await apk.CopyToAsync(net, timeout.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        finally { client.Dispose(); capacity.Release(); }
    }
    public void Dispose() { stop.Cancel(); listener.Stop(); }
}
