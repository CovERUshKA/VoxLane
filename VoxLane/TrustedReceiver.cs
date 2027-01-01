using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace VoxLane;

// The ordinary PIN and session QR are never written to this profile.
internal static class TrustedReceiver
{
    internal static readonly TrustedStore Profile = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoxLane", "trusted.bin"));

    // Keep an unreadable profile visible so the user can explicitly revoke it.
    public static bool IsEnabled => Profile.IsEnabled;
    public static void Enable() => Profile.Enable();
    public static void Forget() => Profile.Forget();
}

internal sealed class TrustedStore(string path)
{
    private const int TokenBytes = 16, MaxBytes = 65536;
    private static readonly byte[] Purpose = "VoxLane trusted receiver v1"u8.ToArray();
    private readonly object gate = new();
    private CancellationTokenSource? lifetime;

    internal bool IsEnabled => File.Exists(path);

    // One profile per Windows user. Ordinary listener restarts reuse neither the PIN nor its QR key.
    internal void Enable()
    {
        lock (gate)
        {
            // Idempotent, but never silently overwrite an invalid profile.
            var existing = Load();
            if (existing != null)
            {
                existing.Certificate.Dispose();
                return;
            }

            var directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
            byte[] pfx = CreateCertificate(null);
            byte[] plain = new byte[TokenBytes + pfx.Length];
            try
            {
                RandomNumberGenerator.Fill(plain.AsSpan(0, TokenBytes));
                pfx.CopyTo(plain, TokenBytes);
                byte[] encrypted = ProtectedData.Protect(plain, Purpose, DataProtectionScope.CurrentUser);
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(encrypted);
                    stream.Flush(true);
                }
                File.Move(temp, path); // Same directory, no overwrite even on competing creation.
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
                CryptographicOperations.ZeroMemory(pfx);
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    internal void Forget()
    {
        CancellationTokenSource? revoked;
        lock (gate)
        {
            try { File.Delete(path); }
            catch (DirectoryNotFoundException) { }
            revoked = lifetime;
            lifetime = null;
        }
        // Revoke pending and active trusted connections, even before the UI rebinds the socket.
        revoked?.Cancel();
        revoked?.Dispose();
    }

    internal sealed class Identity(X509Certificate2 certificate, string token, CancellationToken revoked)
    {
        internal X509Certificate2 Certificate { get; } = certificate;
        internal string Token { get; } = token;
        internal CancellationToken Revoked { get; } = revoked;
    }

    internal Identity? Load()
    {
        lock (gate)
        {
            byte[] encrypted;
            try
            {
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length is <= 0 or > MaxBytes)
                    throw new InvalidDataException("Invalid trusted profile size. Forget the saved phone and pair again.");
                encrypted = new byte[(int)input.Length];
                input.ReadExactly(encrypted);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }

            byte[] plain = ProtectedData.Unprotect(encrypted, Purpose, DataProtectionScope.CurrentUser);
            try
            {
                if (plain.Length <= TokenBytes)
                    throw new InvalidDataException("Incomplete trusted profile. Forget the saved phone and pair again.");
                var cert = Import(plain.AsSpan(TokenBytes));
                if (!cert.HasPrivateKey || cert.NotAfter.ToUniversalTime() <= DateTime.UtcNow ||
                        cert.NotBefore.ToUniversalTime() > DateTime.UtcNow)
                {
                    cert.Dispose();
                    throw new InvalidDataException("Check the Windows clock or forget the saved phone and pair again.");
                }
                lifetime ??= new CancellationTokenSource();
                return new Identity(cert, Convert.ToHexStringLower(plain.AsSpan(0, TokenBytes)), lifetime.Token);
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
    }

    internal static X509Certificate2 Temporary(IPAddress address)
    {
        byte[] pfx = CreateCertificate(address);
        try { return Import(pfx); }
        finally { CryptographicOperations.ZeroMemory(pfx); }
    }

    // Schannel needs a key container on some Windows builds. Do not persist the imported key.
    private static X509Certificate2 Import(ReadOnlySpan<byte> pfx) =>
        X509CertificateLoader.LoadPkcs12(pfx, ReadOnlySpan<char>.Empty, X509KeyStorageFlags.UserKeySet);

    private static byte[] CreateCertificate(IPAddress? address)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=VoxLane", key, HashAlgorithmName.SHA256);
        // The trusted QR pins the certificate itself, independent of changes to the private IP.
        if (address != null)
        {
            var san = new SubjectAlternativeNameBuilder();
            san.AddIpAddress(address);
            request.CertificateExtensions.Add(san.Build());
        }
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using var cert = request.CreateSelfSigned(now.AddDays(-1), address == null ? now.AddYears(10) : now.AddDays(90));
        return cert.Export(X509ContentType.Pfx);
    }
}
