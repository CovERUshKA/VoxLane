using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;

namespace VoxLane;

public partial class MainWindow
{
    enum Phase { Idle, Checking, Current, Available, Downloading, Ready, Applying, Offline, Invalid, InUse, NotWritable }
    private sealed record UpdatePrefs(bool Automatic = true, DateTimeOffset? Checked = null);
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private static readonly string UpdateSettings = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VoxLane","updates.json");
    private UpdatePrefs updatePrefs = new();
    private UpdateOffer? updateOffer;
    private UpdateInstaller? updateJob;
    private CancellationTokenSource? updateRequest;
    private bool updateInitialized, autoCheck, requestedExit, handoff;
    private int updatePercent;
    private Phase updatePhase;

    private void InitUpdates()
    {
        if (!test)
        {
            try { updatePrefs = JsonSerializer.Deserialize<UpdatePrefs>(File.ReadAllText(UpdateSettings)) ?? new(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        }
        updateInitialized = true;
        Closing += (_, args) =>
        {
            if (args.Cancel || handoff || closing) return;
            if (updatePhase == Phase.Applying) { args.Cancel = true; return; }
            if (updateRequest is not null && updatePhase == Phase.Downloading)
            {
                requestedExit = true;
                args.Cancel = true;
                updateRequest.Cancel();
            }
        };
        RefreshUpdates();
    }

    private void SaveUpdatePreferences()
    {
        if (test) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(UpdateSettings)!);
            File.WriteAllText(UpdateSettings, JsonSerializer.Serialize(updatePrefs));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void StartUpdates()
    {
        updateTimer.Tick += (_,_) =>
        {
            updateTimer.Interval = TimeSpan.FromHours(6);
            if (updatePrefs.Automatic && updateJob == null) RequestUpdate(true);
        };
        if (updatePrefs.Automatic) updateTimer.Start();
    }

    private void StopUpdates()
    {
        updateTimer.Stop();
        updateRequest?.Cancel();
        if (!handoff) updateJob?.Discard();
    }

    private void UpdateAutoChoice(object sender, RoutedEventArgs args)
    {
        updatePrefs = updatePrefs with { Automatic = AutoToggle.IsChecked == true };
        SaveUpdatePreferences();
        updateTimer.Stop();
        if (updatePrefs.Automatic && !test)
        {
            updateTimer.Interval = TimeSpan.FromHours(6);
            updateTimer.Start();
            if (updateJob == null) RequestUpdate(true);
        }
        else if (autoCheck) updateRequest?.Cancel();
        RefreshUpdates();
    }

    private void OpenUpdates(object sender, RoutedEventArgs args)
    {
        HeaderRow.IsEnabled = MainRow.IsEnabled = FooterRow.IsEnabled = false;
        UpdatesPanel.Visibility = Visibility.Visible;
        RefreshUpdates();
        if (updateOffer == null && updateRequest == null && !test) RequestUpdate(false);
        UpdateAction.Focus();
    }

    private void CloseUpdates(object sender, RoutedEventArgs args) => HideUpdates();

    private void HideUpdates()
    {
        if (updatePhase == Phase.Applying) return;
        UpdatesPanel.Visibility = Visibility.Collapsed;
        HeaderRow.IsEnabled = MainRow.IsEnabled = FooterRow.IsEnabled = true;
        UpdatesButton.Focus();
    }

    private void OpenRelease(object sender, RoutedEventArgs args)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/CovERUshKA/VoxLane/releases/latest")
                { UseShellExecute = true });
        }
        catch { MessageBox.Show(this,"https://github.com/CovERUshKA/VoxLane/releases/latest","VoxLane"); }
    }

    private bool AudioSession => connected || rx?.Rate > 0;
    private static bool CanInstall => UpdateInstaller.Published && !UpdateInstaller.Elevated;

    private void RefreshUpdates()
    {
        if (!updateInitialized || closing) return;
        bool busy = updateRequest != null;
        bool applying = updatePhase == Phase.Applying;
        bool staged = updateJob != null;
        bool highlight = updateOffer != null;
        string version = updateOffer?.Version.ToString(3) ?? "";
        string title = L.T("Обновления");
        string found = L.F("Доступна версия {0}",version);
        UpdatesButton.SetResourceReference(BackgroundProperty, highlight ? "Mint" : "Base");
        UpdatesButton.SetResourceReference(ForegroundProperty, highlight ? "Base" : "Lilac");
        UpdatesButton.ToolTip = highlight ? found : title;
        AutomationProperties.SetName(UpdatesButton, highlight ? found : title);
        UpdateIcon.Text = highlight ? "\uE896" : "\uE895";
        UpdateLabel.Text = updatePhase == Phase.Downloading ? $"{updatePercent}%" :
            highlight ? "v"+version : title;
        if (UpdatesPanel.Visibility != Visibility.Visible) return;
        UpdatesTitle.Text = title;
        UpdatesClose.ToolTip = L.T("Закрыть");
        CurrentVersion.Text = "VoxLane  "+UpdateInstaller.Current.ToString(3)+"    ·    Windows x64";
        AutoLabel.Text = L.T("Автоматически проверять обновления");
        AutoToggle.IsChecked = updatePrefs.Automatic;
        AutoToggle.IsEnabled = UpdatesClose.IsEnabled = UpdateBack.IsEnabled = !applying;
        AutomationProperties.SetName(AutoToggle, AutoLabel.Text);
        UpdateHint.Text = L.T("Проверка на GitHub через 15 секунд после запуска и каждые 6 часов. Скачивание и установка — только по вашему выбору.");
        UpdateTime.Text = updatePrefs.Checked is { } time ?
            L.F("Последняя проверка {0}", time.ToLocalTime().ToString("g")) : "";
        UpdateTime.Visibility = updatePrefs.Checked.HasValue ? Visibility.Visible : Visibility.Collapsed;
        ReleaseLink.Content = L.T("Что нового") + "  ↗";
        UpdateBack.Content = L.T("Закрыть");
        UpdateMessage.Text = updatePhase switch
        {
            Phase.Checking => L.T("Ищем обновления…"),
            Phase.Current => L.T("Установлена последняя версия"),
            Phase.Downloading => L.T("Загружаем обновление…") + $"  {updatePercent}%",
            Phase.Ready => L.F("Версия {0} готова к установке",version),
            Phase.Applying => L.T("Подготовка к установке…"),
            Phase.Invalid => L.T("Проверка файла не пройдена. Установка отменена."),
            Phase.InUse => L.T("Закройте MixDeck и другие копии VoxLane и повторите попытку."),
            Phase.NotWritable => L.T("Нет доступа к папке. Проверьте права на запись и свободное место."),
            Phase.Offline => L.T("Не удалось связаться с GitHub. Повторите позже."),
            _ => highlight ? found : L.T("Проверить обновления")
        };
        UpdateMessage.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,
            updatePhase is Phase.Invalid or Phase.InUse or Phase.Offline or Phase.NotWritable ? "Red" : "Lilac");
        UpdateDetail.Text = updateOffer == null ? "" :
            !CanInstall ? L.T("Для установки запустите обычную версию VoxLane без прав администратора.") :
            staged && AudioSession ? L.T("Перед установкой отключите телефон. Обновление уже загружено.") :
            staged ? L.T("Сохраните работу и закройте MixDeck. VoxLane закроется для установки.") :
            $"{updateOffer.FileName}    ·    {updateOffer.Size / 1048576d:0.0} MB";
        UpdateDetail.Visibility = UpdateDetail.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateBar.Visibility = busy || applying ? Visibility.Visible : Visibility.Collapsed;
        UpdateBar.IsIndeterminate = applying || updatePhase == Phase.Checking;
        UpdateBar.Value = updatePercent;
        UpdateAction.IsEnabled = !applying && !(staged && AudioSession);
        UpdateAction.Content = busy ? L.T("Отмена") :
            staged ? L.T("Установить обновление") :
            highlight && CanInstall ? L.T("Скачать обновление") : L.T("Проверить сейчас");
    }

    private async void DoUpdateAction(object sender, RoutedEventArgs args)
    {
        if (updateRequest != null) { updateRequest.Cancel(); return; }
        if (closing || updatePhase == Phase.Applying || test) return;
        if (updateOffer == null || !CanInstall) { RequestUpdate(false); return; }
        if (updateJob is not { } job) { RequestUpdate(false, updateOffer); return; }
        if (AudioSession) { RefreshUpdates(); return; }
        var offer = updateOffer;
        updatePhase = Phase.Applying;
        RefreshUpdates();
        // Stop accepting connections only after the user chose Install on an idle PC.
        StopSharing();
        rx?.Dispose(); rx = null;
        StopApps();
        engine?.Dispose(); engine = null;
        try
        {
            await Task.Run(() => job.Start(offer));
            handoff = true;
            Close();
            return;
        }
        catch (InvalidDataException) { updatePhase = Phase.Invalid; }
        catch (UnauthorizedAccessException) { updatePhase = Phase.NotWritable; }
        catch (Exception) { updatePhase = Phase.InUse; }
        if (updatePhase == Phase.Invalid)
        {
            job.Discard();
            updateJob = null; updateOffer = null;
        }
        InitializeDevices();
        RefreshUpdates();
    }

    private async void RequestUpdate(bool automatic, UpdateOffer? download = null)
    {
        if (closing || test || updateJob != null || updateRequest != null || handoff ||
            (automatic && (!updatePrefs.Automatic || download != null)) ||
            (download != null && !CanInstall)) return;
        using var request = new CancellationTokenSource();
        updateRequest = request;
        autoCheck = automatic;
        updatePercent = 0;
        updatePhase = download == null ? Phase.Checking : Phase.Downloading;
        RefreshUpdates();
        UpdateInstaller? local = null;
        try
        {
            using var feed = new UpdateFeed();
            local = new UpdateInstaller();
            if (download == null)
            {
                var latest = await feed.CheckAsync(UpdateInstaller.Current, local.IsMsi, request.Token);
                request.Token.ThrowIfCancellationRequested();
                updateOffer = latest;
                updatePhase = latest == null ? Phase.Current : Phase.Available;
                updatePrefs = updatePrefs with { Checked = DateTimeOffset.UtcNow };
                SaveUpdatePreferences();
            }
            else
            {
                var progress = new Progress<double>(value =>
                {
                    if (updateRequest != request || closing) return;
                    int next = (int)Math.Clamp(value * 100,0,100);
                    if (next != updatePercent) { updatePercent = next; RefreshUpdates(); }
                });
                await feed.DownloadAsync(download, local.Staged, progress, request.Token);
                request.Token.ThrowIfCancellationRequested();
                updateJob = local; local = null;
                updatePhase = Phase.Ready;
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            updatePhase = updateOffer == null ? Phase.Idle : Phase.Available;
        }
        catch (InvalidDataException) { updatePhase = Phase.Invalid; updateOffer = null; }
        catch (UnauthorizedAccessException) { updatePhase = Phase.NotWritable; }
        catch (IOException) when (download != null) { updatePhase = Phase.NotWritable; }
        catch (Exception) { updatePhase = Phase.Offline; }
        finally
        {
            local?.Discard();
            autoCheck = false;
            updateRequest = null;
            RefreshUpdates();
            if (requestedExit && !closing) Close();
        }
    }
}
