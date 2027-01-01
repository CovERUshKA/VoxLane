namespace VoxLane;

public partial class App : System.Windows.Application
{
    private EventWaitHandle? activate;
    private RegisteredWaitHandle? activationListener;

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        activationListener?.Unregister(null);
        activate?.Dispose();
        base.OnExit(e);
    }

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() == UpdateInstaller.Switch)
        {
            try { UpdateInstaller.Finish(e.Args); Shutdown(0); }
            catch
            {
                System.Windows.MessageBox.Show(
                    L.T("Не удалось завершить обновление. Закройте VoxLane и MixDeck и повторите попытку."),
                    "VoxLane", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                Shutdown(1);
            }
            return;
        }
        if (e.Args.FirstOrDefault() == "--setup-apo")
        {
            Shutdown(e.Args is [_, var action, var raw, var sid] && Guid.TryParseExact(raw,"D",out var device)
                ? ApoSetup.Run(action,device,sid) : 1);
            return;
        }
        if (e.Args is ["--mix-hub"]) { Shutdown(SharedMic.MixHub.Run()); return; }
        if (e.Args is ["--self-check"])
        {
            try
            {
                var test = new MainWindow(true);
                bool systemDark = test.DarkTheme;
                test.ThemeChoice.SelectedIndex = (int)Appearance.Light;
                if (test.DarkTheme) throw new InvalidOperationException();
                test.ThemeChoice.SelectedIndex = (int)Appearance.Dark;
                if (!test.DarkTheme) throw new InvalidOperationException();
                test.ThemeChoice.SelectedIndex = (int)Appearance.System;
                if (test.DarkTheme != systemDark) throw new InvalidOperationException();
                using var apk = typeof(App).Assembly.GetManifestResourceStream("VoxLane.apk");
                using var module = typeof(App).Assembly.GetManifestResourceStream("MixDeckMic.dll");
                var devices = AudioEngine.Devices();
                _ = MixDeckOutput.DeviceName();
                _ = VoxLane.MainWindow.QrImage("VoxLane");
                test.Shutdown();
                Shutdown(apk?.Length > 10000 && module?.Length > 10000 && devices.Length > 0 ? 0 : 2);
            }
            catch { Shutdown(1); }
            return;
        }
        bool hidden = e.Args is ["--tray"];
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        string user = identity.User!.Value;
        activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\VoxLane.Show." + user, out bool first);
        if (!first)
        {
            if (!hidden) activate.Set();
            Shutdown(0);
            return;
        }
        var window = new MainWindow();
        MainWindow = window;
        activationListener = ThreadPool.RegisterWaitForSingleObject(activate,
            (_, _) => Dispatcher.InvokeAsync(window.RestoreWindow), null, Timeout.Infinite, false);
        if (hidden) window.StartInTray();
        else window.Show();
    }
}
