using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VoxLane;

// All HTTP requests are intercepted in memory. The optional official packages are
// read-only fixtures. No downloaded or supplied executable is ever launched.
static class Program
{
    static int checks;
    static readonly Version Initial = new(0, 0, 1);
    static readonly CancellationToken None = CancellationToken.None;

    static void Check(bool success, string description)
    {
        if (!success) throw new Exception(description);
        checks++;
    }

    static async Task Reject<T>(Func<Task> run) where T : Exception
    {
        try { await run(); }
        catch (T) { checks++; return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    static void RejectSync<T>(Action run) where T : Exception
    {
        try { run(); }
        catch (T) { checks++; return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    sealed class Recorder : IProgress<double>
    {
        internal readonly List<double> Values = [];
        public void Report(double value) => Values.Add(value);
    }

    sealed class Mock : HttpMessageHandler
    {
        internal const string Api = "https://api.github.com/repos/CovERUshKA/VoxLane/releases/latest";
        internal const string Prefix = "https://github.com/CovERUshKA/VoxLane/releases/download/";
        internal const string Sums = "SHA256SUMS.txt";
        const string ManualInstaller = "VoxLane-Setup.exe";
        internal const string Cdn = "https://release-assets.githubusercontent.com/asset?temporary=signature";
        internal byte[] FileBytes = "not a binary"u8.ToArray();
        internal string Tag = "v1.2.3";
        internal string FileName = UpdateFeed.Portable;
        internal string? FileUrl, Redirect, Manifest, AssetDigest, SumsDigest;
        internal string State = "uploaded";
        internal bool Draft, Preview, Duplicate, ApiRedirect, ExtraProperty, RepeatRedirect;
        internal long? FileSize;
        internal readonly List<string> Calls = [];
        internal string Url(string name) => Prefix + Tag + "/" + name;

        static HttpResponseMessage Ok(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        static HttpResponseMessage Move(string location) => new(HttpStatusCode.Redirect)
            { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Check(request.Method == HttpMethod.Get && request.Headers.Authorization == null &&
                  !request.Headers.Contains("Cookie"), "Only anonymous GET allowed");
            var url = request.RequestUri!.AbsoluteUri;
            Calls.Add(url);
            string hash = Hash(FileBytes);
            string installerHash = Hash("manual installer"u8.ToArray());
            var sums = Encoding.UTF8.GetBytes(Manifest ?? $"\ufeff{installerHash}  {ManualInstaller}\r\n" +
                hash.ToUpperInvariant() + "  *" + FileName + "\r\n");
            if (url == Api)
            {
                if (ApiRedirect) return Task.FromResult(Move(Cdn));
                var asset = new { name = FileName, size = FileSize ?? FileBytes.LongLength, state = State,
                    digest = AssetDigest ?? "sha256:" + hash, browser_download_url = FileUrl ?? Url(FileName) };
                List<object> assets = [new { name = ManualInstaller, size = 16, state = "uploaded",
                    digest = "sha256:" + installerHash, browser_download_url = Url(ManualInstaller) },
                    asset, new { name = Sums, size = sums.Length, state = "uploaded",
                    digest = SumsDigest ?? "sha256:" + Hash(sums), browser_download_url = Url(Sums) }];
                if (Duplicate) assets.Add(asset);
                string json = JsonSerializer.Serialize(new { tag_name = Tag, draft = Draft, prerelease = Preview, assets });
                if (ExtraProperty) json = "{\"draft\":false," + json[1..];
                return Task.FromResult(Ok(Encoding.UTF8.GetBytes(json)));
            }
            if (url == Url(Sums) && Redirect != null) return Task.FromResult(Move(Redirect));
            if (url == Cdn && RepeatRedirect) return Task.FromResult(Move(Cdn));
            if (url == Url(Sums) || url == Cdn) return Task.FromResult(Ok(sums));
            if (url == Url(FileName)) return Task.FromResult(Ok(FileBytes));
            throw new Exception("Unexpected external request: " + url);
        }
    }

    static async Task<UpdateOffer?> Query(Mock mock, bool msi = false, Version? current = null)
    {
        using var feed = new UpdateFeed(mock);
        return await feed.CheckAsync(current ?? Initial, msi, None);
    }

    static async Task FeedTests(string directory)
    {
        var valid = new Mock { Redirect = Mock.Cdn };
        var portable = await Query(valid);
        Check(portable?.FileName == UpdateFeed.Portable && portable.Version == new Version(1, 2, 3) &&
              portable.Sha256 == Hash(valid.FileBytes) && valid.Calls.Count == 3, "Portable with signed CDN");
        var msi = await Query(new Mock { FileName = UpdateFeed.Setup, Tag = "2.1.0" }, true);
        Check(msi?.FileName == UpdateFeed.Setup, "MSI mode");
        foreach (bool legacy in new[] { false, true })
        {
            string expected = legacy ? "VoxLane-Setup.msi" : "VoxLane.exe";
            var next = await Query(new Mock { Tag = "v1.3.1", FileName = expected }, legacy, new Version(1, 3, 0));
            Check(next?.FileName == expected, "1.3.0 to 1.3.1 selects the original update asset");
        }
        Check(await Query(new Mock { Draft = true }) == null, "Draft");
        Check(await Query(new Mock { Preview = true }) == null, "Preview");
        Check(await Query(new Mock(), false, new Version(1, 2, 3)) == null, "Same release");
        Check(await Query(new Mock(), false, new Version(9, 0, 0)) == null, "Downgrade");
        await Reject<InvalidDataException>(() => Query(new Mock(), true));
        string wrong = "sha256:" + new string('0',64);
        foreach (var bad in new Mock[] {
            new() { ApiRedirect = true }, new() { ExtraProperty = true }, new() { Duplicate = true },
            new() { State = "new" }, new() { FileUrl = "https://example.invalid/VoxLane.exe" },
            new() { FileSize = 0 }, new() { FileSize = 268435457 }, new() { SumsDigest = wrong },
            new() { AssetDigest = wrong }, new() { AssetDigest = "md5:abc" }, new() { SumsDigest = "" },
            new() { Manifest = "absent" }, new() { Manifest = new string('x', 17000) },
            new() { Manifest = string.Concat(Enumerable.Repeat(Hash(valid.FileBytes) + "  VoxLane.exe\n",2)) },
            new() { Redirect = Mock.Cdn, RepeatRedirect = true }
        }) await Reject<InvalidDataException>(() => Query(bad));
        foreach (string tag in new[] { "v1.0", "v2.0.0.1", "v2.0.0-beta", "01.2.3", "v1.2.3/../abc", "256.0.0", "v1.0.65536" })
            await Reject<InvalidDataException>(() => Query(new Mock { Tag = tag }));
        foreach (string location in new[] { "http://objects.githubusercontent.com/x", "/relative",
            "https://objects.githubusercontent.com:444/x", "https://x@objects.githubusercontent.com/x",
            "https://objects.githubusercontent.com/x#bad", "https://release-assets.githubusercontent.com.invalid/x" })
            await Reject<InvalidDataException>(() => Query(new Mock { Redirect = location }));

        var path = Path.Combine(directory, "VoxLane.pending");
        var mock = new Mock();
        using var feed = new UpdateFeed(mock);
        var offer = (await feed.CheckAsync(Initial, false, None))!;
        foreach (var bad in new[] { offer with { FileName = "../other.exe" }, offer with { Tag = "v8.9.9" },
            offer with { Size = -1 }, offer with { Sha256 = "bad" }, offer with { Size = offer.Size + 1 },
            offer with { Sha256 = new string('0',64) }, offer })
        {
            await Reject<InvalidDataException>(() => feed.DownloadAsync(bad, path, null, None));
            Check(!File.Exists(path), "Reject before stage or clean up created file");
        }
        await Reject<OperationCanceledException>(() => feed.DownloadAsync(offer, path, null, new CancellationToken(true)));
        File.WriteAllText(path, "preserve");
        await Reject<IOException>(() => feed.DownloadAsync(offer, path, null, None));
        Check(File.ReadAllText(path) == "preserve", "Cannot overwrite a preexisting stage");
        RejectSync<InvalidDataException>(() => new UpdateInstaller(path, "../other"));
        RejectSync<InvalidDataException>(() => UpdateInstaller.Finish([UpdateInstaller.Switch, path]));
        Check(!UpdateInstaller.Published, "No test runner installs");
        var job = new UpdateInstaller(Path.Combine(directory, "copy.exe"), Guid.NewGuid().ToString("N"));
        foreach (var name in new[] { "VoxLane Desktop", "Мои игры & Audio" })
        {
            string folder = Path.Combine(directory, "Programs", name);
            var installed = new UpdateInstaller(Path.Combine(folder, "VoxLane.exe"), Guid.NewGuid().ToString("N"));
            Check(!installed.IsMsi && Path.GetDirectoryName(installed.Staged) == folder &&
                  Path.GetDirectoryName(installed.Backup) == folder, "Inno updates stay in the selected folder");
            installed.ValidateOffer(portable!);
            RejectSync<InvalidDataException>(() => installed.ValidateOffer(msi!));
            RejectSync<InvalidDataException>(() => installed.ValidateOffer(portable! with { FileName = "VoxLane-Setup.exe" }));
        }
        job.Discard();
        job.Discard();
        RejectSync<InvalidOperationException>(() => job.Start(offer));
        RejectSync<InvalidDataException>(() => job.ValidateOffer(msi!));
        RejectSync<InvalidDataException>(() => job.ValidateOffer(offer with { Version = Initial, Tag = "v0.0.1" }));
        RejectSync<InvalidDataException>(() => MsiPackage.Verify(path, Initial));
    }

    static async Task PackageTests(string directory, string exe, string msi, Version version)
    {
        // The per-user installer puts the identical standalone EXE in a chosen directory.
        // Simulate that layout and ensure replacement and rollback preserve its siblings.
        var folder = Directory.CreateDirectory(Path.Combine(directory, "Programs", "Мои игры & Audio", "VoxLane Desktop"));
        string target = Path.Combine(folder.FullName, "VoxLane.exe");
        string sibling = Path.Combine(folder.FullName, "unins000.dat");
        File.WriteAllText(sibling, "sentinel");
        var job = new UpdateInstaller(target, Guid.NewGuid().ToString("N"));
        byte[] original = "local test sentinel, not executable"u8.ToArray();
        File.WriteAllBytes(target, original);
        File.WriteAllBytes(job.Backup, original);
        var mock = new Mock { FileBytes = File.ReadAllBytes(exe), Tag = "v" + version };
        using var feed = new UpdateFeed(mock);
        var offer = (await feed.CheckAsync(Initial, false, None))!;
        var progress = new Recorder();
        await feed.DownloadAsync(offer, job.Staged, progress, None);
        Check(progress.Values.Count > 1 && progress.Values[^1] == 1 &&
              progress.Values.SequenceEqual(progress.Values.Distinct().Order()), "Ordered normalized progress");
        var other = new Version(version.Major, version.Minor, version.Build + 1);
        using (var file = File.OpenRead(exe))
            RejectSync<InvalidDataException>(() => UpdateFeed.VerifyExecutable(file, other));
        File.AppendAllText(target, "unexpected change");
        RejectSync<InvalidDataException>(() => job.Apply(offer));
        File.WriteAllBytes(target, original);
        using (var locked = File.Open(target, FileMode.Open, FileAccess.Read, FileShare.None))
            RejectSync<IOException>(() => job.Apply(offer));
        Check(File.ReadAllBytes(target).SequenceEqual(original), "Busy program preserved");
        job.Apply(offer); // rename only, never launch
        Check(Hash(File.ReadAllBytes(target)) == offer.Sha256 && !File.Exists(job.Staged), "Verified replacement");
        using (var previous = File.OpenRead(job.Backup))
        {
            job.Restore(offer, previous);
            Check(File.ReadAllBytes(target).SequenceEqual(original), "Original restored");
            RejectSync<InvalidDataException>(() => job.Restore(offer, previous));
        }
        File.WriteAllBytes(job.Staged, mock.FileBytes);
        using (var alter = File.OpenWrite(job.Staged)) alter.WriteByte(0);
        RejectSync<InvalidDataException>(() => job.Apply(offer));
        Check(File.ReadAllBytes(target).SequenceEqual(original), "No overwrite after tampering");
        Check(File.ReadAllText(sibling) == "sentinel", "Installer metadata preserved");
        job.Discard();
        Console.WriteLine("EXE verified, portable replace, busy-file refusal, tamper rejection and rollback passed.");

        using var package = File.OpenRead(msi);
        MsiPackage.Verify(package.Name, version);
        RejectSync<InvalidDataException>(() => MsiPackage.Verify(package.Name, other));
        var setup = new Mock { FileBytes = File.ReadAllBytes(msi), Tag = "v" + version, FileName = UpdateFeed.Setup };
        using var msiFeed = new UpdateFeed(setup);
        var install = (await msiFeed.CheckAsync(Initial, true, None))!;
        var staged = Path.Combine(directory, "setup.msi");
        await msiFeed.DownloadAsync(install, staged, null, None);
        using (var check = File.OpenRead(staged)) UpdateInstaller.CheckFile(check, install);
        using (var alter = File.OpenWrite(staged)) alter.WriteByte(0);
        using (var check = File.OpenRead(staged))
            RejectSync<InvalidDataException>(() => UpdateInstaller.CheckFile(check, install));
        Console.WriteLine("MSI identity, version, per-user marker and staged digest checked without installation.");
    }

    static async Task Main(string[] args)
    {
        if (args.Length is not (0 or 2 or 3)) throw new ArgumentException("Expected [EXE MSI [x.y.z]]");
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "updates-" + Guid.NewGuid().ToString("N")));
        try
        {
            await FeedTests(directory.FullName);
            if (args.Length != 0)
            {
                var v = args.Length == 3 ? Version.Parse(args[2]) : Version.Parse(FileVersionInfo.GetVersionInfo(args[0]).FileVersion!);
                await PackageTests(directory.FullName, args[0], args[1], new Version(v.Major, v.Minor, v.Build));
            }
            Console.WriteLine($"{checks} assertions passed.");
        }
        finally { directory.Delete(recursive: true); }
    }
}
