namespace VoxLane;

public partial class App : System.Windows.Application
{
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
        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
