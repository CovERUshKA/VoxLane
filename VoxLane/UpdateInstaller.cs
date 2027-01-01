using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace VoxLane;

// Start is called only after confirmation. A copy of the running build performs the
// handoff. Its command line contains no paths, URLs, hashes or install commands.
internal sealed class UpdateInstaller
{
    internal const string Switch = "--finish-update";
    const string HostMutex = @"Local\MixDeck_Pad_4499E87F";
    const PipeOptions PipeFlags = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    static readonly Version AssemblyVersion = typeof(UpdateInstaller).Assembly.GetName().Version!;
    internal static readonly Version Current = new(AssemblyVersion.Major, AssemblyVersion.Minor, AssemblyVersion.Build);

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("SingleFile", "IL3000",
        Justification = "Never replace an SDK host or an unpackaged build.")]
    internal static bool Published => string.IsNullOrEmpty(typeof(UpdateInstaller).Assembly.Location)
        && Environment.ProcessPath?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true;

    internal static bool Elevated
    {
        get
        {
            using var self = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(self).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    readonly string target, id;
    bool started;
    internal bool IsMsi { get; }
    internal string Staged => IsMsi ? Path.Combine(Path.GetTempPath(), "VoxLane-" + id + ".msi")
                                    : target + "." + id + ".pending";
    // MSI helpers live under the per-user temporary directory, outside the managed installation.
    internal string Backup => IsMsi ? Path.Combine(Path.GetTempPath(), "VoxLane-" + id, "Update.exe")
                                    : target + "." + id + ".backup.exe";
    static string PipeName(string id) => "VoxLane.Update." + id;
    static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    internal UpdateInstaller() : this(Environment.ProcessPath!, Guid.NewGuid().ToString("N")) { }

    internal UpdateInstaller(string player, string nonce)
    {
        if (!Guid.TryParseExact(nonce, "N", out _) || !Path.IsPathFullyQualified(player) ||
            !player.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        id = nonce;
        target = Path.GetFullPath(player);
        IsMsi = Managed(target);
    }

    static bool Managed(string player)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Same(player, Path.Combine(local, "Programs", "VoxLane", "VoxLane.exe"))) return false;
        using var key = Registry.CurrentUser.OpenSubKey(MsiPackage.Key);
        var code = key?.GetValue("ProductCode") as string;
        // Never allow an EXE overwrite in the installer directory when tracking is
        // missing, inaccessible, or inconsistent with the running build.
        if (!Same(code, MsiPackage.ProductCode(Current))) throw new InvalidDataException();
        return true;
    }

    internal void Discard()
    {
        if (!started) Delete(Staged);
    }

    static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static void CheckDirectory(string path)
    {
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            path.AsSpan(2).Contains(':') || new DriveInfo(path[..3]).DriveType == DriveType.Network)
            throw new InvalidDataException();
        for (var dir = Directory.GetParent(path); dir != null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
    }

    static FileStream Open(string path, bool moving = false)
    {
        CheckDirectory(path);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | (moving ? FileShare.Delete : 0));
    }

    static string Hash(Stream stream)
    {
        stream.Position = 0;
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    internal void ValidateOffer(UpdateOffer offer)
    {
        UpdateFeed.Validate(offer);
        if (offer.Version <= Current || Managed(target) != IsMsi ||
            offer.FileName != (IsMsi ? UpdateFeed.Setup : UpdateFeed.Portable))
            throw new InvalidDataException();
    }

    internal static void CheckFile(FileStream file, UpdateOffer offer)
    {
        UpdateFeed.Validate(offer);
        if (file.Length != offer.Size || Hash(file) != offer.Sha256) throw new InvalidDataException();
        UpdateFeed.VerifyPackage(file, offer);
    }

    static void CopyNew(Stream source, string destination)
    {
        source.Position = 0;
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        source.CopyTo(output);
        output.Flush(true);
    }

    static void WaitForHost()
    {
        // MixHub waits four seconds after its last client leaves. Never terminate it.
        for (int i = 0; Mutex.TryOpenExisting(HostMutex, out var host); i++)
        {
            host.Dispose();
            if (i >= 50) throw new IOException();
            Thread.Sleep(100);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int pid);

    static Process Run(ProcessStartInfo info) => Process.Start(info) ?? throw new IOException();

    internal void Start(UpdateOffer offer)
    {
        if (started || !Published || Elevated || !Same(target, Environment.ProcessPath!))
            throw new InvalidOperationException();
        ValidateOffer(offer);
        WaitForHost();
        using var pending = Open(Staged);
        CheckFile(pending, offer);
        using var original = Open(target);
        UpdateFeed.VerifyExecutable(original, Current);
        if (IsMsi) Directory.CreateDirectory(Path.GetDirectoryName(Backup)!);
        CheckDirectory(Backup);
        CopyNew(original, Backup);
        try
        {
            using var copy = Open(Backup);
            if (Hash(original) != Hash(copy)) throw new InvalidDataException();
            using var pipe = new NamedPipeServerStream(PipeName(id), PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeFlags);
            var info = new ProcessStartInfo(Backup) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory };
            info.ArgumentList.Add(Switch);
            info.ArgumentList.Add(id);
            using var child = Run(info);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            pipe.WaitForConnectionAsync(timeout.Token).GetAwaiter().GetResult();
            if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out int other) || other != child.Id)
                throw new InvalidDataException();
            // The helper accepts these fixed-size fields only from its running original.
            byte[] data = new byte[52];
            using (var writer = new BinaryWriter(new MemoryStream(data)))
            {
                writer.Write(offer.Version.Major);
                writer.Write(offer.Version.Minor);
                writer.Write(offer.Version.Build);
                writer.Write(offer.Size);
                writer.Write(Convert.FromHexString(offer.Sha256));
            }
            pipe.Write(data);
            var ack = new byte[1];
            pipe.ReadExactlyAsync(ack, timeout.Token).AsTask().GetAwaiter().GetResult();
            if (ack[0] != 1) throw new InvalidDataException();
            started = true;
        }
        catch { Delete(Backup); throw; }
    }

    internal static void Finish(string[] args)
    {
        if (!Published || Elevated || args is not [Switch, var nonce] || !Guid.TryParseExact(nonce, "N", out _))
            throw new InvalidDataException();
        using var pipe = new NamedPipeClientStream(".", PipeName(nonce), PipeDirection.InOut, PipeFlags,
            TokenImpersonationLevel.Identification);
        pipe.Connect(5000);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out int pid)) throw new InvalidDataException();
        using var parent = Process.GetProcessById(pid);
        var job = new UpdateInstaller(parent.MainModule?.FileName ?? throw new InvalidDataException(), nonce);
        if (!Same(job.Backup, Environment.ProcessPath!)) throw new InvalidDataException();
        using var backup = Open(job.Backup);
        using (var current = Open(job.target))
            if (Hash(backup) != Hash(current)) throw new InvalidDataException();
        byte[] data = new byte[52];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        pipe.ReadExactlyAsync(data, timeout.Token).AsTask().GetAwaiter().GetResult();
        using var reader = new BinaryReader(new MemoryStream(data));
        var version = new Version(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
        var offer = new UpdateOffer(version, version.ToString(3), job.IsMsi ? UpdateFeed.Setup : UpdateFeed.Portable,
            reader.ReadInt64(), Convert.ToHexStringLower(reader.ReadBytes(32)));
        job.ValidateOffer(offer);
        pipe.WriteByte(1);
        if (!parent.WaitForExit(30000)) throw new TimeoutException();
        try
        {
            WaitForHost();
            using var host = new Mutex(true, HostMutex, out bool first);
            if (!first) throw new IOException();
            try
            {
                job.RequireIdle();
                job.ApplyCore(offer, launch: true);
            }
            finally { host.ReleaseMutex(); }
        }
        finally { job.Discard(); }
    }

    void RequireIdle()
    {
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(target)))
        {
            using (process)
            {
                try { if (Same(process.MainModule?.FileName, target)) throw new IOException(); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
        }
    }

    // The testable file transaction cannot execute a package.
    internal void Apply(UpdateOffer offer) => ApplyCore(offer, launch: false);

    void ApplyCore(UpdateOffer offer, bool launch)
    {
        ValidateOffer(offer);
        using var previous = Open(Backup);
        using var pending = Open(Staged, !IsMsi);
        CheckFile(pending, offer);
        using (var player = Open(target))
            if (Hash(previous) != Hash(player)) throw new InvalidDataException();

        if (IsMsi)
        {
            if (!launch) throw new InvalidOperationException();
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
            {
                UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory,
                ArgumentList = { "/i", Staged, "/norestart", "MSIRESTARTMANAGERCONTROL=Disable" }
            };
            // Hold the read lock for the entire transaction. Windows Installer owns rollback.
            using var installer = Run(info);
            installer.WaitForExit();
            if (installer.ExitCode is not (0 or 1602 or 3010)) throw new IOException();
            return;
        }

        // Same-volume rename. The old file remains on failure. Lock and recheck
        // the final path before launch, retaining the original as a manual fallback.
        File.Move(Staged, target, true);
        try
        {
            using var installed = Open(target);
            CheckFile(installed, offer);
            if (launch)
            {
                using var process = Run(new ProcessStartInfo(target)
                    { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target)! });
            }
        }
        catch
        {
            Restore(offer, previous);
            throw;
        }
    }

    internal void Restore(UpdateOffer offer, Stream previous)
    {
        ValidateOffer(offer);
        if (IsMsi) throw new InvalidOperationException();
        using (var installed = Open(target))
            if (Hash(installed) != offer.Sha256) throw new InvalidDataException();
        CopyNew(previous, Staged);
        using var recovery = Open(Staged, true);
        if (Hash(recovery) != Hash(previous)) throw new InvalidDataException();
        File.Move(Staged, target, true);
    }
}
