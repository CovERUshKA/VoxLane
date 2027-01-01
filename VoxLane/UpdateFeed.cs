using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VoxLane;

internal sealed record UpdateOffer(Version Version, string Tag, string FileName, long Size, string Sha256);

// This service only stages verified bytes. It never runs the download, accepts an
// arbitrary feed URL, sends credentials or changes the microphone installation.
internal sealed class UpdateFeed : IDisposable
{
    const string Latest = "https://api.github.com/repos/CovERUshKA/VoxLane/releases/latest";
    const string Releases = "https://github.com/CovERUshKA/VoxLane/releases/download/";
    internal const string Portable = "VoxLane.exe", Setup = "VoxLane-Setup.msi";
    const string Sums = "SHA256SUMS.txt";
    const int MaxRelease = 2 * 1024 * 1024, MaxSums = 16 * 1024, MaxFile = 256 * 1024 * 1024;
    readonly HttpClient client;
    sealed record Asset(string? name, string? state, long size, string? digest, string? browser_download_url);
    sealed record Release(string? tag_name, bool? draft, bool? prerelease, Asset?[]? assets);
    static readonly JsonSerializerOptions JsonOptions = new() { AllowDuplicateProperties = false, MaxDepth = 32 };

    public UpdateFeed() : this(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        Credentials = null,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }) { }

    internal UpdateFeed(HttpMessageHandler handler)
    {
        client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("VoxLane");
    }

    public void Dispose() => client.Dispose();

    static Version ParseTag(string tag)
    {
        string number = tag.StartsWith('v') ? tag[1..] : tag;
        if (!Version.TryParse(number, out var v) || number != v.ToString() ||
            v.Major > 255 || v.Minor > 255 || v.Build is < 0 or > 65535 || v.Revision != -1)
            throw new InvalidDataException();
        return v;
    }

    static Asset Find(Release release, string name, int maximum)
    {
        Asset? found = null;
        foreach (var asset in release.assets ?? throw new InvalidDataException())
        {
            if (asset?.name != name) continue;
            if (found != null || asset.state != "uploaded" || asset.size <= 0 || asset.size > maximum ||
                asset.browser_download_url != Releases + release.tag_name + "/" + name)
                throw new InvalidDataException();
            found = asset;
        }
        return found ?? throw new InvalidDataException();
    }

    static bool IsHash(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigit);

    static string ApiDigest(string? digest)
    {
        if (digest == null || !digest.StartsWith("sha256:", StringComparison.Ordinal) || !IsHash(digest[7..]))
            throw new InvalidDataException();
        return digest[7..].ToLowerInvariant();
    }

    async Task<string> ManifestDigestAsync(Release release, string name, CancellationToken token)
    {
        var sums = Find(release, Sums, MaxSums);
        var bytes = await ReadSmallAsync(sums.browser_download_url!, MaxSums, token).ConfigureAwait(false);
        if (bytes.Length != sums.size || ApiDigest(sums.digest) != Convert.ToHexStringLower(SHA256.HashData(bytes)))
            throw new InvalidDataException();

        string? match = null;
        foreach (string line in Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').Split('\n'))
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || (fields[1] != name && fields[1] != "*" + name)) continue;
            if (fields.Length != 2 || match != null || !IsHash(fields[0])) throw new InvalidDataException();
            match = fields[0].ToLowerInvariant();
        }
        return match ?? throw new InvalidDataException();
    }

    public async Task<UpdateOffer?> CheckAsync(Version current, bool msi, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        var json = await ReadSmallAsync(Latest, MaxRelease, limit.Token).ConfigureAwait(false);
        Release release;
        try { release = JsonSerializer.Deserialize<Release>(json, JsonOptions) ?? throw new InvalidDataException(); }
        catch (JsonException ex) { throw new InvalidDataException(null, ex); }
        if (release.draft == true || release.prerelease == true) return null;
        if (release.draft == null || release.prerelease == null || release.tag_name == null)
            throw new InvalidDataException();

        var version = ParseTag(release.tag_name);
        if (version <= current) return null;
        var asset = Find(release, msi ? Setup : Portable, MaxFile);
        var hash = ApiDigest(asset.digest);
        // Both GitHub's per-asset digest and the published release manifest must agree.
        if (hash != await ManifestDigestAsync(release, asset.name!, limit.Token).ConfigureAwait(false))
            throw new InvalidDataException();
        return new UpdateOffer(version, release.tag_name, asset.name!, asset.size, hash);
    }

    async Task<HttpResponseMessage> GetAsync(string url, CancellationToken token)
    {
        bool api = url == Latest;
        var target = new Uri(url);
        for (int hop = 0; ; ++hop)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, target);
            if (api)
            {
                request.Headers.Add("Accept", "application/vnd.github+json");
                request.Headers.Add("X-GitHub-Api-Version", "2026-03-10");
            }
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                                       .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308))
                {
                    response.EnsureSuccessStatusCode();
                    throw new InvalidDataException();
                }
                // API redirects (including repository transfers) require a new build.
                // Asset downloads may redirect to GitHub's signed HTTPS CDN URLs.
                if (api || hop >= 2 || response.Headers.Location is not { IsAbsoluteUri: true } next ||
                    next.Scheme != "https" || next.Port != 443 || next.UserInfo != "" || next.Fragment != "" ||
                    next.IdnHost is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException();
                target = next;
            }
        }
    }

    async Task<byte[]> ReadSmallAsync(string url, int max, CancellationToken token)
    {
        using var response = await GetAsync(url, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > max) throw new InvalidDataException();
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var result = new MemoryStream();
        byte[] buffer = new byte[8192];
        int n;
        while ((n = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            if (result.Length + n > max) throw new InvalidDataException();
            result.Write(buffer, 0, n);
        }
        return result.ToArray();
    }

    internal static void Validate(UpdateOffer offer)
    {
        if (offer.FileName is not (Portable or Setup) || ParseTag(offer.Tag) != offer.Version ||
            !IsHash(offer.Sha256) || offer.Sha256 != offer.Sha256.ToLowerInvariant() || offer.Size is <= 0 or > MaxFile)
            throw new InvalidDataException();
    }

    public async Task DownloadAsync(UpdateOffer offer, string destination, IProgress<double>? progress, CancellationToken token)
    {
        Validate(offer);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        token = limit.Token;
        string url = Releases + offer.Tag + "/" + offer.FileName;
        using var response = await GetAsync(url, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long length && length != offer.Size)
            throw new InvalidDataException();
        using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        bool created = false;
        try
        {
            using (var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                                             65536, FileOptions.Asynchronous))
            {
                created = true;
                byte[] buffer = new byte[65536];
                int n, reported = -1;
                while ((n = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    if (file.Position + n > offer.Size) throw new InvalidDataException();
                    await file.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                    int percent = (int)(file.Position * 100 / offer.Size);
                    if (percent > reported && percent < 100) progress?.Report(percent / 100d);
                    reported = percent;
                }
                if (file.Position != offer.Size) throw new InvalidDataException();
                await file.FlushAsync(token).ConfigureAwait(false);
            }
            // Windows version resources require a read-only handle. Hash the bytes
            // on disk and keep the same read lock while checking the PE metadata.
            using var staged = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.Read,
                                               65536, FileOptions.Asynchronous);
            if (staged.Length != offer.Size ||
                Convert.ToHexStringLower(await SHA256.HashDataAsync(staged, token).ConfigureAwait(false)) != offer.Sha256)
                throw new InvalidDataException();
            VerifyPackage(staged, offer);
            token.ThrowIfCancellationRequested();
            progress?.Report(1);
        }
        catch
        {
            if (created)
            {
                try { File.Delete(destination); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    internal static void VerifyPackage(FileStream file, UpdateOffer offer)
    {
        Validate(offer);
        if (file.Length != offer.Size || (File.GetAttributes(file.Name) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException();
        if (offer.FileName == Setup)
        {
            MsiPackage.Verify(file.Name, offer.Version);
            return;
        }
        VerifyExecutable(file, offer.Version);
        // The shipping .NET single-file app lists its bundled assemblies at the
        // end. Catch a framework-dependent or unpackaged build uploaded by mistake.
        // This is a packaging check, not a substitute for the release digests.
        var tail = new byte[(int)Math.Min(file.Length, 256 * 1024)];
        file.Position = file.Length - tail.Length;
        file.ReadExactly(tail);
        if (tail.AsSpan().IndexOf("VoxLane.dll"u8) < 0 ||
            tail.AsSpan().IndexOf("System.Private.CoreLib.dll"u8) < 0 ||
            tail.AsSpan().IndexOf("PresentationFramework.dll"u8) < 0)
            throw new InvalidDataException();
    }

    internal static void VerifyExecutable(FileStream file, Version expected)
    {
        try
        {
            file.Position = 0;
            using var pe = new PEReader(file, PEStreamOptions.LeaveOpen);
            var headers = pe.PEHeaders;
            if (headers.CoffHeader.Machine != Machine.Amd64 || headers.PEHeader?.Magic != PEMagic.PE32Plus ||
                headers.PEHeader.Subsystem != Subsystem.WindowsGui || headers.CorHeader != null ||
                (headers.CoffHeader.Characteristics & (Characteristics.Dll | Characteristics.ExecutableImage)) !=
                    Characteristics.ExecutableImage)
                throw new InvalidDataException();
            var info = FileVersionInfo.GetVersionInfo(file.Name);
            if (info.ProductName != "VoxLane" || info.OriginalFilename != "VoxLane.dll" ||
                info.ProductMajorPart != expected.Major || info.ProductMinorPart != expected.Minor ||
                info.ProductBuildPart != expected.Build || info.ProductPrivatePart != 0 ||
                info.FileMajorPart != expected.Major ||
                info.FileMinorPart != expected.Minor || info.FileBuildPart != expected.Build || info.FilePrivatePart != 0)
                throw new InvalidDataException();
        }
        catch (Exception ex) when (ex is BadImageFormatException or System.ComponentModel.Win32Exception)
        {
            throw new InvalidDataException(null, ex);
        }
    }
}
