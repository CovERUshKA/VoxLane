using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using VoxLane;

internal static class TrustChecks
{
    static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
    }

    static async Task WaitIdle(Receiver server, CancellationToken token)
    {
        while (server.Rate != 0 || server.TrustedPeer || server.ReturnPath != null)
            await Task.Delay(10, token);
    }

    static async Task<SslStream> Connect(Receiver server, string key, string fingerprint, string expected,
                                        CancellationToken token)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(server.Address, Receiver.Port, token);
            var tls = new SslStream(client.GetStream(), false, (_, cert, _, _) =>
                cert != null && Convert.ToHexStringLower(cert.GetCertHash(HashAlgorithmName.SHA256)) == fingerprint);
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions {
                TargetHost = server.Address.ToString(),
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, token);
            await tls.WriteAsync(Encoding.ASCII.GetBytes("VOX2 " + key + " 48000 1\n"), token);
            var reply = new byte[expected.Length + 1];
            await tls.ReadExactlyAsync(reply, token);
            Check(Encoding.ASCII.GetString(reply) == expected + "\n", "Unexpected receiver response");
            if (expected == "OK")
            {
                await tls.WriteAsync(new byte[2], token);
                while (!server.PhoneMuted || server.Rate == 0) await Task.Delay(10, token);
            }
            return tls;
        }
        catch { client.Dispose(); throw; }
    }

    internal static async Task Run()
    {
        string work = Path.Combine(AppContext.BaseDirectory, "trust-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(work, "test.bin");
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = limit.Token;
        var address = IPAddress.Parse("127.0.0.24");
        try
        {
            var profile = new TrustedStore(file);
            using (var ordinary = new Receiver(address, () => null, profile))
            {
                Check(!profile.IsEnabled && ordinary.TrustedUri == null && !Directory.Exists(work),
                    "A regular listener must not enroll a phone");
            }
            profile.Enable();
            Check(profile.IsEnabled, "Creation did not persist");
            var original = File.ReadAllBytes(file);
            profile.Enable();
            Check(original.SequenceEqual(File.ReadAllBytes(file)), "Re-enabling rotated the identity");

            string trusted, fingerprint, session;
            using (var first = new Receiver(address, () => null, profile))
            {
                fingerprint = first.Fingerprint;
                session = first.Key;
                var match = Regex.Match(first.TrustedUri ?? "",
                    @"^voxlane://trusted\?ip=127\.0\.0\.24&key=([0-9a-f]{32})&fp=([0-9a-f]{64})$");
                Check(match.Success && match.Groups[2].Value == fingerprint, "Malformed trusted QR");
                trusted = match.Groups[1].Value;
                Check(trusted != session && !first.PairUri.Contains(trusted), "Trusted key in ordinary QR");
                Check(original.AsSpan().IndexOf(Convert.FromHexString(trusted)) < 0, "Unprotected trusted key");
                using (await Connect(first, session, fingerprint, "OK", token))
                    Check(!first.TrustedPeer && first.ReturnPath?.Trusted == false, "Ordinary key gained trust");
                await WaitIdle(first, token);
                using (await Connect(first, trusted, fingerprint, "OK", token))
                    Check(first.TrustedPeer && first.ReturnPath?.Trusted == true, "Trusted session missing");
                await WaitIdle(first, token);
            }

            // Reload from disk, including on a different IP, with ordinary pairing disabled.
            profile = new TrustedStore(file);
            using (var next = new Receiver(IPAddress.Parse("127.0.0.25"), () => null, profile, allowPairing:false))
            {
                Check(next.Fingerprint == fingerprint && next.Key != session && next.TrustedUri!.Contains(trusted),
                    "Listener restart did not separate persistent and ordinary credentials");
                foreach (string temporary in new[] { session, next.Key, next.Pin })
                    using (await Connect(next, temporary, fingerprint, "DENIED", token)) { }
                next.AllowPairing = true;
                using (await Connect(next, next.Pin, fingerprint, "OK", token))
                    Check(!next.TrustedPeer && next.ReturnPath?.Trusted == false, "PIN gained trust");
                await WaitIdle(next, token);
                next.AllowPairing = false;
                using var active = await Connect(next, trusted, fingerprint, "OK", token);
                Check(next.TrustedPeer && next.ReturnPath?.Trusted == true, "Saved phone cannot reconnect");
                profile.Forget();
                await WaitIdle(next, token);
                Check(!profile.IsEnabled && next.TrustedUri == null, "Trust remained after revocation");
                using (await Connect(next, trusted, fingerprint, "DENIED", token)) { }
            }

            profile.Enable();
            using (var replacement = new Receiver(address, () => null, profile))
            {
                Check(replacement.Fingerprint != fingerprint && !replacement.TrustedUri!.Contains(trusted),
                    "Revoked identity reused");
                using (await Connect(replacement, trusted, replacement.Fingerprint, "DENIED", token)) { }
            }
            byte[] corrupt = File.ReadAllBytes(file);
            corrupt[^1] ^= 1;
            File.WriteAllBytes(file, corrupt);
            using (var fallback = new Receiver(address, () => null, profile))
            {
                Check(fallback.TrustUnavailable && fallback.TrustedUri == null, "Invalid profile was trusted");
                using (await Connect(fallback, fallback.Key, fallback.Fingerprint, "OK", token))
                    Check(!fallback.TrustedPeer, "Fallback gained trust");
            }
            try { profile.Enable(); throw new Exception("Invalid profile silently replaced"); }
            catch (CryptographicException) { }
            Check(corrupt.SequenceEqual(File.ReadAllBytes(file)), "Damaged file was overwritten");
            profile.Forget();
            Check(!Directory.EnumerateFileSystemEntries(work).Any(), "Leftover profile or staging files");
            Console.WriteLine("Trusted receiver: persistence, private IP change, hidden mode, revocation and corrupted profile passed.");
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, recursive:true);
        }
    }
}
