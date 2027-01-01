using Microsoft.Win32;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Reflection;
using System.Runtime.InteropServices;

using System.Windows;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace VoxLane;

internal static class ApoSetup
{
    internal const string ClassId = "{4499E87F-C614-4F0C-B551-211641044D54}";
    private const string Capture = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\";
    internal const string Fx = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},";
    internal static readonly int[] EffectSlots = [1,2,5,6,7,13,14,15];
    private const string Association = Fx + "0", Legacy = Fx + "1", Stream = Fx + "5";
    internal const string Disable = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
    private const string AnyPin = "{00000000-0000-0000-0000-000000000000}";
    private const string Record = @"SOFTWARE\MixDeck\CaptureEffect";
    internal static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"MixDeckMic");
    internal static readonly string Data = Path.Combine(Root,"MixDeckMic.dat");
    private static readonly string Dll = Path.Combine(Root,"MixDeckMic.dll");
    internal static string FxPath(Guid id) => Capture+id.ToString("B")+@"\FxProperties";

    private const int Length = 65608;
    private const string ComPath = @"SOFTWARE\Classes\CLSID\" + ClassId;
    private static string Changed => L.T("Конфигурация изменилась. Обновите список микрофонов.");
    private static string Incomplete => L.T("Найдена другая версия или неполная установка MixDeckMic. Используйте её исходный установщик.");
    private static readonly Lazy<byte[]> Image = new(() =>
    {
        using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("MixDeckMic.dll")
            ?? throw new FileNotFoundException(L.T("В сборке отсутствует MixDeckMic.dll."));
        using var data = new MemoryStream();
        source.CopyTo(data);
        return data.ToArray();
    });
    private static string Digest => Convert.ToHexString(SHA256.HashData(Image.Value));
    private static bool Ours(object? value) => string.Equals(value as string,ClassId,StringComparison.OrdinalIgnoreCase);
    private static RegistryKey? OpenFx(Guid id) => Registry.LocalMachine.OpenSubKey(FxPath(id),
        RegistryKeyPermissionCheck.ReadWriteSubTree,RegistryRights.ReadKey | RegistryRights.SetValue);
    private static Guid? Bound(RegistryKey? record) =>
        Guid.TryParse(record?.GetValue("Device") as string,out Guid guid) ? guid : null;
    public static string UserId
    {
        get
        {
            using var self = WindowsIdentity.GetCurrent();
            return self.User?.Value ?? throw new UnauthorizedAccessException(L.T("Не удалось определить учётную запись Windows."));
        }
    }

    internal sealed record Input(Guid Id, string Name, bool Attached, bool Allowed, string Reason)
    {
        public override string ToString() => Attached ? Name + "   ·   APO" : Name;
    }

    // Only read endpoint metadata. Do not initialize a stream or start recording.
    public static Input[] List()
    {
        using var root = Registry.LocalMachine.OpenSubKey(Capture.TrimEnd('\\'));
        using var record = Registry.LocalMachine.OpenSubKey(Record);
        var chosen = Bound(record);
        var ids = new HashSet<Guid>();
        foreach (var name in root?.GetSubKeyNames() ?? [])
        {
            if (!Guid.TryParse(name, out var guid)) continue;
            try
            {
                using var endpoint = root!.OpenSubKey(name);
                if (endpoint?.GetValue("DeviceState") is 1) ids.Add(guid);
            }
            catch (UnauthorizedAccessException) { }
        }
        if (chosen.HasValue) ids.Add(chosen.Value);
        return ids.Select(Inspect).OrderByDescending(x => x.Attached).ThenByDescending(x => x.Allowed)
            .ThenBy(x => x.Name).ToArray();
    }

    private static Input Inspect(Guid id)
    {
        using var record = Registry.LocalMachine.OpenSubKey(Record);
        var selected = Bound(record);
        bool attached = selected == id;
        string name = L.T("Микрофон") + " " + id.ToString("D")[..8];
        Input State(bool ok, string description) => new(id, name, attached, ok, description);
        try
        {
            using var endpoint = Registry.LocalMachine.OpenSubKey(Capture + id.ToString("B"));
            using var prop = endpoint?.OpenSubKey("Properties");
            var title = prop?.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string ?? L.T("Микрофон");
            var adapter = prop?.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string;
            if (prop != null) name = prop.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},14") as string
                ?? (string.IsNullOrEmpty(adapter) ? title : $"{title} ({adapter})");
            using var effects = endpoint?.OpenSubKey("FxProperties");
            using var cls = Registry.LocalMachine.OpenSubKey(ComPath);
            bool active = endpoint?.GetValue("DeviceState") is 1;
            bool disabled = effects?.GetValue(Disable) is 1 || prop?.GetValue(Disable) is 1;
            if (attached)
            {
                using var com = cls?.OpenSubKey("InprocServer32");
                if (!string.Equals(com?.GetValue(null) as string, Dll, StringComparison.OrdinalIgnoreCase) ||
                    record?.GetValue("ModuleSHA256") as string != Digest || !FilesMatch()) return State(false, Incomplete);
                if (endpoint != null && !Ours(effects?.GetValue(Legacy)) && !Ours(effects?.GetValue(Stream)))
                    return State(false, Incomplete);
                return State(true, !active ? L.T("Подключённый ранее микрофон недоступен. Общий эффект можно удалить.") :
                    disabled ? L.T("Эффект установлен. Включите улучшения звука для этого микрофона в Windows.") :
                    L.T("Общий эффект зарегистрирован. Выберите этот микрофон в игре и проверьте индикатор сигнала."));
            }
            if (!active) return State(false, L.T("Микрофон сейчас недоступен."));
            if (selected != null) return State(false, L.T("Сначала удалите общий эффект с текущего микрофона в этом списке."));
            if (record != null || cls != null || File.Exists(Data) || File.Exists(Dll)) return State(false, Incomplete);
            if (effects == null) return State(false, L.T("Драйвер не предоставляет доступный раздел эффектов. Выберите другой микрофон."));
            if (disabled) return State(false, L.T("Включите улучшения звука для этого микрофона в Windows и обновите список."));
            if (EffectSlots.Any(n => effects.GetValue(Fx + n) != null))
                return State(false, L.T("На устройстве уже есть эффекты. VoxLane сохраняет их. Выберите другой микрофон."));
            return State(true, L.T("Раздел эффектов свободен. После установки проверьте, получает ли игра звук."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return State(false, L.T("Не удалось проверить устройство или установленные файлы. Проверьте права доступа.")); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoByHandle
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoByHandle info);
    private static void CheckPath(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException(L.T("Установка по ссылке запрещена."));
    }
    private static bool SingleLink(FileStream f) =>
        GetFileInformationByHandle(f.SafeFileHandle, out var info) && info.Links == 1 &&
        (info.Attributes & FileAttributes.ReparsePoint) == 0;
    private static bool FilesMatch()
    {
        CheckPath(Root); CheckPath(Dll); CheckPath(Data);
        using var dll = new FileStream(Dll,FileMode.Open,FileAccess.Read,FileShare.Read);
        if (!SingleLink(dll) || dll.Length != Image.Value.Length || new FileInfo(Data).Length != Length) return false;
        return SHA256.HashData(dll).AsSpan().SequenceEqual(SHA256.HashData(Image.Value));
    }

    private static void ProtectBuffer()
    {
        var acl = new FileSecurity();
        acl.SetAccessRuleProtection(true,false);
        void Allow(SecurityIdentifier id,FileSystemRights rights) =>
            acl.AddAccessRule(new FileSystemAccessRule(id,rights,AccessControlType.Allow));
        Allow(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),FileSystemRights.FullControl);
        Allow(new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),FileSystemRights.FullControl);
        Allow(new SecurityIdentifier(WellKnownSidType.LocalServiceSid,null),FileSystemRights.Read | FileSystemRights.Write);
        Allow(WindowsIdentity.GetCurrent().User!,FileSystemRights.Read | FileSystemRights.Write);
        foreach (var service in new[]{"Audiosrv","AudioEndpointBuilder"})
        {
            try { Allow((SecurityIdentifier)new NTAccount("NT SERVICE",service).Translate(typeof(SecurityIdentifier)), FileSystemRights.Read|FileSystemRights.Write); }
            catch(IdentityNotMappedException) { }
        }
        new FileInfo(Data).SetAccessControl(acl);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Registration();
    private static void Register(bool install)
    {
        if (!FilesMatch()) throw new InvalidDataException(Incomplete);
        IntPtr module = NativeLibrary.Load(Dll);
        try
        {
            var export = NativeLibrary.GetExport(module,install ? "DllRegisterServer" : "DllUnregisterServer");
            int hr = Marshal.GetDelegateForFunctionPointer<Registration>(export)();
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }
        finally { NativeLibrary.Free(module); }
    }

    private static void RemoveRecord(Guid id)
    {
        using (var k = Registry.LocalMachine.OpenSubKey(Record,true))
        {
            if (k == null || (Bound(k) is Guid other && other != id)) return;
            foreach (string value in new[] { "Device", "ModuleSHA256", "AddedAssociation" }) k.DeleteValue(value,false);
            if (k.SubKeyCount != 0 || k.ValueCount != 0) return;
        }
        Registry.LocalMachine.DeleteSubKey(Record,false);
    }

    // Only use a fresh effect slot, never replace OEM effects or change device permissions.
    private static void Install(Guid id)
    {
        using var fx = OpenFx(id) ?? throw new InvalidOperationException(Changed);
        if (EffectSlots.Any(n => fx.GetValue(Fx+n) != null) || fx.GetValue(Disable) is 1) throw new InvalidOperationException(Changed);
        bool association = fx.GetValue(Association) == null;
        bool dllCreated=false, dataCreated=false, registering=false, wroteRecord=false;
        if (Directory.Exists(Root)) throw new IOException(L.T("Папка MixDeckMic уже существует. Проверьте предыдущую установку."));
        Directory.CreateDirectory(Root);
        try
        {
            CheckPath(Root);
            using (var file = new FileStream(Dll, FileMode.CreateNew, FileAccess.Write))
            { dllCreated = true; file.Write(Image.Value); }
            using (var file = new FileStream(Data, FileMode.CreateNew, FileAccess.ReadWrite))
            { dataCreated = true; file.SetLength(Length); }
            ProtectBuffer();
            registering = true;
            Register(true);
            using (var record = Registry.LocalMachine.CreateSubKey(Record))
            {
                wroteRecord = true;
                record.SetValue("Device",id.ToString("B"));
                record.SetValue("ModuleSHA256", Digest);
                if (association)
                {
                    record.SetValue("AddedAssociation",1);
                    fx.SetValue(Association,AnyPin);
                }
                fx.SetValue(Legacy,ClassId);
            }
            if (SharedMic.MixHub.DeviceName()==null) throw new IOException(L.T("Windows не подтвердила регистрацию эффекта."));
        }
        catch
        {
            if (wroteRecord)
            {
                if (Ours(fx.GetValue(Legacy))) fx.DeleteValue(Legacy);
                if (association && fx.GetValue(Association) as string == AnyPin &&
                    EffectSlots.All(n => fx.GetValue(Fx+n) == null)) fx.DeleteValue(Association);
                RemoveRecord(id);
            }
            if (registering) Register(false);
            if (dataCreated) File.Delete(Data);
            if (dllCreated) File.Delete(Dll);
            if (!Directory.EnumerateFileSystemEntries(Root).Any()) Directory.Delete(Root);
            throw;
        }
    }

    private static void Remove(Guid id)
    {
        using var data = new FileStream(Data, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        if (!SingleLink(data) || data.Length != Length) throw new InvalidDataException(Incomplete);
        // A mixer in another Windows session also takes this lock.
        data.Lock(0,1);
        using var fx = OpenFx(id);
        bool association;
        using (var record = Registry.LocalMachine.OpenSubKey(Record))
        {
            if (Bound(record) != id || !FilesMatch()) throw new InvalidOperationException(Changed);
            association = record?.GetValue("AddedAssociation") is 1 && fx?.GetValue(Association) as string == AnyPin;
        }
        bool legacy = Ours(fx?.GetValue(Legacy)), stream = Ours(fx?.GetValue(Stream));
        try
        {
            if (legacy) fx!.DeleteValue(Legacy);
            if (stream) fx!.DeleteValue(Stream);
            if (association && EffectSlots.All(n => fx!.GetValue(Fx+n)==null)) fx!.DeleteValue(Association);
            Register(false);
            RemoveRecord(id);
        }
        catch
        {
            Register(true);
            if (association && fx!.GetValue(Association)==null) fx.SetValue(Association,AnyPin);
            if (legacy && fx!.GetValue(Legacy)==null) fx.SetValue(Legacy,ClassId);
            if (stream && fx!.GetValue(Stream)==null) fx.SetValue(Stream,ClassId);
            throw;
        }
    }

    private static void CleanFiles()
    {
        using var record = Registry.LocalMachine.OpenSubKey(Record);
        if (record != null || !FilesMatch()) return;
        File.Delete(Dll);
        File.Delete(Data);
        if (!Directory.EnumerateFileSystemEntries(Root).Any()) Directory.Delete(Root);
    }

    private static Mutex ClaimMixer()
    {
        for (int i=0; i<30; ++i)
        {
            var mutex = new Mutex(true,@"Local\MixDeck_Pad_4499E87F",out bool primary);
            if (primary) return mutex;
            mutex.Dispose();
            Thread.Sleep(200);
        }
        throw new InvalidOperationException(L.T("Закройте MixDeck и другие программы, использующие общий микшер, и повторите."));
    }

    // Called only by the explicit UAC helper process. Its input is restricted to an
    // action, a recording endpoint GUID, and the same Windows account as the parent.
    public static int Run(string action, Guid id, string sid)
    {
        bool changed = false;
        try
        {
            using var self = WindowsIdentity.GetCurrent();
            if (action is not ("install" or "remove") || !new WindowsPrincipal(self).IsInRole(WindowsBuiltInRole.Administrator)
                || sid != self.User?.Value)
                throw new UnauthorizedAccessException(L.T("Подтвердите действие с правами администратора той же учётной записи Windows."));
            bool install = action == "install";
            var device = Inspect(id);
            if (!device.Allowed || device.Attached == install) throw new InvalidOperationException(Changed);
            string prompt = (install ? L.F("Установить общий эффект MixDeckMic v2 для устройства «{0}»?", device.Name)
                : L.F("Удалить общий эффект MixDeckMic v2 для устройства «{0}»?", device.Name)) + "\n\n" +
                L.T("Windows Audio перезапустится. Звук и звонки временно прервутся у всех пользователей компьютера.") + "\n\n" +
                (install ? L.T("VoxLane сможет добавлять голос телефона в этот микрофон. Эффект доступен также MixDeck.")
                    : L.T("Все программы, включая MixDeck, потеряют этот способ передачи звука в микрофон."));
            if (MessageBox.Show(prompt,L.T("VoxLane · Подтверждение"),MessageBoxButton.YesNo,MessageBoxImage.Warning,
                    MessageBoxResult.No)!=MessageBoxResult.Yes) return 3;
            using var setup = new Mutex(true,@"Global\MixDeck_VoxLane_Setup_4499E87F",out bool first);
            if (!first) throw new InvalidOperationException(L.T("Другая установка уже выполняется."));
            using var owner = ClaimMixer();
            try
            {
                if (Inspect(id) != device) throw new InvalidOperationException(Changed);
                if (install) Install(id); else Remove(id);
                changed = true;
                RestartAudio();
                if (!install) CleanFiles();
                return 0;
            }
            finally { owner.ReleaseMutex(); setup.ReleaseMutex(); }
        }
        catch (Exception ex)
        {
            MessageBox.Show((changed ? L.T("Настройки изменены. Перезагрузите компьютер и проверьте состояние эффекта.") + "\n\n" : "") +
                ex.Message, L.T("VoxLane · Настройка APO"),MessageBoxButton.OK,MessageBoxImage.Warning);
            return changed ? 2 : 1;
        }
    }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr OpenSCManager(string? machine,string? database,uint access);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr OpenService(IntPtr manager,string service,uint access);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool QueryServiceStatus(IntPtr service,[Out] uint[] status);
    [DllImport("advapi32.dll")]
    static extern bool CloseServiceHandle(IntPtr handle);

    // sc.exe issues a request. Wait for the service to actually release the
    // capture graph before replacing either file or asking Windows to start it.
    private static void WaitForAudio(uint state)
    {
        var manager=OpenSCManager(null,null,1); // SC_MANAGER_CONNECT
        if(manager==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        IntPtr service=IntPtr.Zero;
        try
        {
            service=OpenService(manager,"Audiosrv",4); // SERVICE_QUERY_STATUS
            if(service==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            var status=new uint[7]; // SERVICE_STATUS
            for(int i=0;i<80;i++)
            {
                if(!QueryServiceStatus(service,status))throw new Win32Exception(Marshal.GetLastWin32Error());
                if(status[1]==state)return;
                Thread.Sleep(125);
            }
            throw new TimeoutException(L.T("Windows Audio не отвечает. Перезагрузите компьютер."));
        }
        finally
        {
            if(service!=IntPtr.Zero)CloseServiceHandle(service);
            CloseServiceHandle(manager);
        }
    }

    private static void RestartAudio()
    {
        int Run(string action)
        {
            using var p=Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"sc.exe"),action+" Audiosrv")
                {UseShellExecute=false, CreateNoWindow=true})!;
            p.WaitForExit();
            return p.ExitCode;
        }
        int stop=Run("stop");
        if(stop!=0 && stop!=1062) throw new Win32Exception(stop);
        try
        {
            WaitForAudio(1); // SERVICE_STOPPED
        }
        finally
        {
            bool running=false;
            for(int i=0;i<20;i++)
            {
                Thread.Sleep(500);
                int start=Run("start");
                if(start==0 || (start==1056 && i>=3)) { WaitForAudio(4);Thread.Sleep(1200); running=true;break; }
                if(start is not (1056 or 1061)) throw new Win32Exception(start);
            }
            if(!running)throw new TimeoutException(L.T("Windows Audio не отвечает. Перезагрузите компьютер."));
        }
    }
}
