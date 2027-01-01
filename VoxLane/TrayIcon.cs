using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace VoxLane;

// Use the window's existing message pump. No second UI framework or tray thread.
internal sealed class TrayIcon : IDisposable
{
    private const int Callback = 0x8000 + 51;
    private static readonly uint TaskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly HwndSource source;
    private readonly MainWindow owner;
    private Data data;
    private bool installed;

    public TrayIcon(MainWindow owner, nint hwnd)
    {
        this.owner = owner;
        source = HwndSource.FromHwnd(hwnd) ?? throw new InvalidOperationException();
        ExtractIconEx(Environment.ProcessPath!, 0, IntPtr.Zero, out var small, 1);
        data = new Data {
            Size = Marshal.SizeOf<Data>(), Window = hwnd, Id = 1, Flags = 1 | 2 | 4,
            Message = Callback, Icon = small, Tip = "VoxLane", Info = "", Title = ""
        };
        source.AddHook(Receive);
    }

    public bool Install() => installed || (installed = data.Icon != 0 && Shell_NotifyIcon(0, ref data));

    public void Status(string status)
    {
        var tip = "VoxLane · " + status;
        if (data.Tip == tip) return;
        data.Tip = tip.Length <= 127 ? tip : tip[..127];
        if (installed) Shell_NotifyIcon(1, ref data);
    }

    private nint Receive(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message == TaskbarCreated && installed)
        {
            installed = false;
            if (!Install()) owner.Dispatcher.InvokeAsync(owner.RestoreWindow);
        }
        if (message != Callback || w != data.Id) return 0;
        handled = true;
        if (l == 0x202 || l == 0x400 || l == 0x401) owner.RestoreWindow();
        if (l == 0x205 || l == 0x7B) Menu();
        return 0;
    }

    private void Menu()
    {
        nint menu = CreatePopupMenu();
        if (menu == 0) { owner.RestoreWindow(); return; }
        try
        {
            AppendMenu(menu, 1, 0, data.Tip);
            AppendMenu(menu, 0, 1, L.T("Открыть VoxLane"));
            AppendMenu(menu, 0, 2, L.T("Настройки"));
            AppendMenu(menu, 0x800, 0, null);
            AppendMenu(menu, 0, 3, L.T("Выйти"));
            GetCursorPos(out var p);
            SetForegroundWindow(data.Window);
            uint cmd = TrackPopupMenu(menu, 0x102, p.X, p.Y, 0, data.Window, 0);
            PostMessage(data.Window, 0, 0, 0);
            if (cmd == 1) owner.RestoreWindow();
            if (cmd == 2) owner.OpenPreferences();
            if (cmd == 3) owner.ExitFromTray();
        }
        finally { DestroyMenu(menu); }
    }

    public void Dispose()
    {
        source.RemoveHook(Receive);
        if (installed) Shell_NotifyIcon(2, ref data);
        installed = false;
        if (data.Icon != 0) DestroyIcon(data.Icon);
        data.Icon = 0;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Data
    {
        public int Size;
        public nint Window;
        public int Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public int InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint action, ref Data data);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, nint large, out nint small, uint count);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string message);
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] static extern nint CreatePopupMenu();
    [DllImport("user32")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);
    [DllImport("user32")] static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint window, nint rect);
    [DllImport("user32")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] static extern bool PostMessage(nint hwnd, uint message, nint w, nint l);
}
