using System.IO;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VoxLane;

internal static class SignIn
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "VoxLane";
    internal static string Command(string exe) => $"\"{exe}\" --tray";
    private static string Current => Command(Environment.ProcessPath!);
    internal static bool Enabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(Run);
                return string.Equals(key?.GetValue(Name) as string, Current, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Run);
            if (value) key.SetValue(Name, Current, RegistryValueKind.String);
            else if (Enabled) key.DeleteValue(Name, false);
            if (Enabled != value) throw new IOException();
        }
    }
}

public partial class MainWindow
{
    private TrayIcon? tray;
    private bool started, background, exiting, toTray;
    private string? preferredIp, preferredSpeaker, consentFingerprint, consentSpeaker;
    private Downlink? observed;
    private readonly DispatcherTimer networkTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    private void InitBackground()
    {
        Closing += (_, args) =>
        {
            if (test || exiting || requestedExit || handoff || closing || !toTray || updatePhase == Phase.Applying) return;
            args.Cancel = true;
            HideToTray();
        };
        StateChanged += (_, _) =>
        {
            if (!test && toTray && WindowState == WindowState.Minimized && !closing) HideToTray();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (closing) return;
            background = !IsVisible;
            if (rx != null) rx.AllowPairing = !background;
            if (background)
            {
                if (PrefsPanel.Visibility == Visibility.Visible) DismissPreferences();
                StopSharing();
                Qr.Source = MicPicture.Source = null;
            }
            else
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.DecodePixelWidth = 320;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri("pack://application:,,,/VoxLane;component/studio-mic.png");
                image.EndInit();
                image.Freeze();
                MicPicture.Source = image;
                if (ready) ShowPairing();
            }
            if (ready) { headline = ""; Tick(); }
        };
        networkTimer.Tick += (_, _) => CheckNetwork();
    }

    private bool EnsureTray()
    {
        if (test) return true;
        var handle = new WindowInteropHelper(this).EnsureHandle();
        tray ??= new TrayIcon(this, handle);
        return tray.Install();
    }

    internal void StartInTray()
    {
        background = true;
        if (!EnsureTray()) { RestoreWindow(); return; }
        Start();
    }

    private void HideToTray()
    {
        if (EnsureTray()) Hide();
        else { RestoreWindow(); MessageBox.Show(this, L.T("Не удалось добавить значок в трей."), "VoxLane"); }
    }

    internal void RestoreWindow()
    {
        if (closing || exiting || handoff) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    internal void ExitFromTray()
    {
        if (!IsEnabled || updatePhase == Phase.Applying) { RestoreWindow(); return; }
        exiting = true;
        Close();
    }

    private void NetworkEvent(object? sender, EventArgs args) =>
        Dispatcher.InvokeAsync(QueueNetworkCheck, DispatcherPriority.Background);

    private void QueueNetworkCheck()
    {
        if (closing || test) return;
        networkTimer.Stop();
        networkTimer.Start();
    }

    private void CheckNetwork()
    {
        networkTimer.Stop();
        if (closing || !ready || handoff || updatePhase == Phase.Applying || test) return;
        if (AudioSession) { QueueNetworkCheck(); return; }
        Adapter[] current;
        try { current = Adapter.List(); }
        catch { QueueNetworkCheck(); return; }
        int index = Array.FindIndex(current, n => n.Address.ToString() == preferredIp);
        if (index < 0 && current.Length > 0) index = 0;
        ready = false;
        networks = current;
        Networks.ItemsSource = networks.Select(n => n.Address.ToString()).ToArray();
        Networks.SelectedIndex = index;
        ready = true;
        if (rx == null || rx.Error != "" || index < 0 || !current[index].Address.Equals(rx.Address)) Restart();
        if (rx == null) QueueNetworkCheck();
    }

    private void SessionTick()
    {
        int interval = background ? 400 : connected ? 50 : 250;
        if (timer.Interval.TotalMilliseconds != interval) timer.Interval = TimeSpan.FromMilliseconds(interval);
        if (tray != null)
            tray.Status(!connected ? rx == null ? L.T("Нет сети") : L.T("Ожидание телефона") :
                muted || rx?.PhoneMuted == true ? L.T("Голос телефона выключен") : L.T("Телефон подключён"));
        var channel = rx?.ReturnPath;
        if (observed == channel) return;
        observed = channel;
        // Only a new pinned session can consume consent. A manual stop stays off.
        if (capture == null && channel is { Trusted: true } && HasConsent) BeginCapture(channel);
    }

    private bool HasConsent => rx?.TrustedUri != null && consentFingerprint == rx.Fingerprint &&
        !string.IsNullOrEmpty(consentSpeaker) && consentSpeaker == Sources.SelectedItem as string;

    private void TranslateBackground()
    {
        Resources["UiSettings"] = L.T("Настройки");
        Resources["UiStartup"] = L.T("Запуск и подключение");
        Resources["UiStartupSwitch"] = L.T("Запускать при входе в Windows");
        Resources["UiStartupTip"] = L.T("Открывать VoxLane сразу в трее");
        Resources["UiTraySwitch"] = L.T("Сворачивать в трей");
        Resources["UiTrayTip"] = L.T("Кнопки «Свернуть» и «Закрыть» оставляют приложение в фоне.");
        Resources["UiQuick"] = L.T("Быстрое подключение");
        Resources["UiRevoke"] = L.T("Отозвать доступ");
        Resources["UiTrustAudio"] = L.T("Передавать звук Windows");
        Resources["UiTrustTip"] = L.T("Разрешить сохранённому телефону запрашивать весь звук выбранного выхода.");
        Resources["UiDone"] = L.T("Готово");
    }

    private void SettingsClick(object s, RoutedEventArgs e) => OpenPreferences();

    internal void OpenPreferences()
    {
        RestoreWindow();
        if (!IsEnabled || closing || handoff || UpdatesPanel.IsVisible) return;
        Overlay.Visibility = ApoPanel.Visibility = Visibility.Collapsed;
        HeaderRow.IsEnabled = MainRow.IsEnabled = FooterRow.IsEnabled = false;
        StartupSwitch.IsChecked = !test && SignIn.Enabled;
        TraySwitch.IsChecked = toTray;
        PrefsPanel.Visibility = Visibility.Visible;
        RefreshPreferences(false);
        PrefsScroll.ScrollToHome();
        StartupSwitch.Focus();
    }

    private void HidePreferences(object s, RoutedEventArgs e) => DismissPreferences();

    private void DismissPreferences()
    {
        TrustedQr.Source = null;
        TrustBox.Visibility = PrefsPanel.Visibility = Visibility.Collapsed;
        HeaderRow.IsEnabled = MainRow.IsEnabled = FooterRow.IsEnabled = true;
        PrefsButton.Focus();
    }

    private void RefreshPreferences(bool show)
    {
        if (PrefsPanel.Visibility != Visibility.Visible) return;
        var uri = rx?.TrustedUri;
        bool saved = !test && TrustedReceiver.IsEnabled;
        bool invalid = rx?.TrustUnavailable == true;
        show = show && uri != null && !invalid;
        TrustBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        TrustedQr.Source = show ? QrImage(uri!) : null;
        TrustCode.Content = show ? L.T("Скрыть QR-код") : saved ? L.T("Показать QR-код") : L.T("Создать QR-код");
        TrustCode.IsEnabled = !invalid && rx != null && !AudioSession;
        Revoke.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
        ReturnConsent.Visibility = uri != null ? Visibility.Visible : Visibility.Collapsed;
        TrustAudio.IsChecked = HasConsent;
        TrustAudio.IsEnabled = Sources.SelectedIndex >= 0;
        PairHint.Text = invalid ? L.T("Не удалось прочитать сохранённый ключ. Отзовите доступ и создайте новый код.")
            : show ? L.T("Код даёт постоянный доступ. Не показывайте его другим людям.")
            : !TrustCode.IsEnabled ? L.T("Сначала отключите телефон и подключитесь к локальной сети.")
            : saved ? L.T("В трее доступны только сохранённые подключения.")
            : L.T("Создайте отдельный QR-код и выберите «Запомнить ПК» на телефоне.");
    }

    private void FailedSetting() => MessageBox.Show(this, L.T("Не удалось сохранить настройку."), "VoxLane");

    private void StartupClick(object sender, RoutedEventArgs e)
    {
        if (test) return;
        try { SignIn.Enabled = StartupSwitch.IsChecked == true; }
        catch { StartupSwitch.IsChecked = SignIn.Enabled; FailedSetting(); }
    }

    private void TrayClick(object sender, RoutedEventArgs e)
    {
        bool on = TraySwitch.IsChecked == true;
        if (on && !EnsureTray())
        {
            TraySwitch.IsChecked = false;
            MessageBox.Show(this, L.T("Не удалось добавить значок в трей."), "VoxLane");
            return;
        }
        toTray = on;
        if (!SaveSettings()) FailedSetting();
        if (!on) { tray?.Dispose(); tray = null; }
    }

    private void ConsentClick(object sender, RoutedEventArgs e)
    {
        if (test || rx?.TrustedUri == null) return;
        bool consent = TrustAudio.IsChecked == true;
        consentFingerprint = consent ? rx.Fingerprint : null;
        consentSpeaker = consent ? Sources.SelectedItem as string : null;
        if (!SaveSettings()) FailedSetting();
        if (rx.ReturnPath is not { Trusted: true } channel) return;
        if (!consent) StopCapture();
        else if (capture == null && HasConsent) BeginCapture(channel);
    }

    private void TrustClick(object sender, RoutedEventArgs e)
    {
        if (test || AudioSession || rx == null) return;
        if (TrustBox.IsVisible) { RefreshPreferences(false); return; }
        if (rx.TrustedUri == null)
        {
            try { TrustedReceiver.Enable(); }
            catch { FailedSetting(); return; }
            Restart();
        }
        RefreshPreferences(true);
        PrefsScroll.ScrollToBottom();
    }

    private void RevokeClick(object sender, RoutedEventArgs e)
    {
        if (test || MessageBox.Show(this, L.T("Отключить телефон и отозвать доступ по сохранённому коду?"),
                "VoxLane", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { TrustedReceiver.Forget(); }
        catch { FailedSetting(); return; }
        consentFingerprint = consentSpeaker = null;
        SaveSettings();
        Restart();
        RefreshPreferences(false);
    }
}
