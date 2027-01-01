using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QRCoder;
using Brush = System.Windows.Media.Brush;

namespace VoxLane;

public partial class MainWindow : Window
{
    private Receiver? rx;
    private ApkShare? share;
    private volatile IMicOutput? engine;
    private int cable = -1;
    private string? apoName, savedRoute;
    private ApplicationInput? applicationInput;
    private DesktopCapture? capture;
    private Downlink? authorized;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private Adapter[] networks = [];
    private int[] outputIndex = [];
    private bool ready, muted, hotkey, closing, connected, test;
    private int ticks;
    private string warning = "", audioProblem = "", headline = "";
    private static readonly int[] buffers = [20, 40, 60, 80, 120];
    private readonly string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VoxLane","levels.txt");
    private const int ShortcutId = 0x564C;
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    public MainWindow() : this(false) { }
    internal MainWindow(bool testMode)
    {
        test = testMode;
        InitializeComponent();
        InitTheme();
        InitBackground();
        var area = SystemParameters.WorkArea;
        double scale = Math.Min(1,Math.Min((area.Height - 8) / Height,(area.Width - 8) / Width));
        if (scale > 0) { Width *= scale; Height *= scale; }
        InitLanguage();
        InitUpdates();
        Latency.SelectedIndex = 1;
        if (!test) ReadSettings();
        timer.Tick += (_,_) => Tick();
        Loaded += (_,_) => { if (!test) Start(); };
        Closed += (_,_) => Shutdown();
        PreviewKeyDown += (_,e) =>
        {
            if (e.Key != Key.Escape) return;
            if (PrefsPanel.IsVisible) DismissPreferences();
            else if (UpdatesPanel.IsVisible) HideUpdates();
            else Overlay.Visibility = ApoPanel.Visibility = Visibility.Collapsed;
        };
    }

    private void RefreshRouteLabels()
    {
        ApoDevice.Text = apoName ?? L.T("Нет активного микрофона с эффектом APO");
        Routes.ItemsSource = new[] { cable >= 0 ? "CABLE Output (VB-Audio Virtual Cable)" : L.T("Только приём звука  ·  VB-CABLE не найден"),
            apoName != null ? "APO   ·   "+apoName : L.T("APO   ·   Как подключить микрофон") };
    }

    private void InitLanguage()
    {
        LanguageChoice.ItemsSource = L.Languages.Values.ToArray();
        LanguageChoice.SelectedIndex = L.Languages.Keys.ToList().IndexOf(L.Current);
    }

    private void ChangeLanguage(object sender, SelectionChangedEventArgs args)
    {
        if (LanguageChoice.SelectedIndex < 0) return;
        string code = L.Languages.Keys.ElementAt(LanguageChoice.SelectedIndex);
        L.Select(code, !test && code != L.Current);
        TranslateTheme();
        TranslateBackground();
        Resources["UiAwaiting"] = L.T("Ожидание телефона");
        Resources["UiHowTo"] = L.T("Как подключить");
        Resources["UiMinimize"] = L.T("Свернуть");
        Resources["UiClose"] = L.T("Закрыть");
        Resources["UiPair"] = L.T("Подключение");
        Resources["UiReset"] = L.T("Отключить телефон и сменить код");
        Resources["UiScan"] = L.T("Сканируйте код в приложении VoxLane на телефоне в той же сети.");
        Resources["UiConnectedPeer"] = L.T("Телефон подключён");
        Resources["UiIP"] = L.T("IP компьютера");
        Resources["UiPin"] = L.T("Код");
        Resources["UiApk"] = L.T("Скачать APK на телефон");
        Resources["UiMicDescription"] = L.T("Микрофон VoxLane");
        Resources["UiMicrophone"] = L.T("Микрофон");
        Resources["UiToPc"] = L.T("Телефон → ПК");
        Resources["UiSilence"] = L.T("–∞ дБ");
        Resources["UiMute"] = L.T("Выключить микрофон");
        Resources["UiGain"] = L.T("Усиление");
        Resources["UiGainTip"] = L.T("Усиление голоса от −24 до +24 дБ");
        Resources["UiZero"] = L.T("0 дБ");
        Resources["UiResetGain"] = L.T("Сбросить усиление");
        Resources["UiGate"] = L.T("Шумовой порог");
        Resources["UiGateInfo"] = L.T("Приглушает тихий фон между фразами");
        Resources["UiGateTip"] = L.T("Приглушать тихий фон между фразами");
        Resources["UiBuffer"] = L.T("Буфер");
        Resources["UiBufferTip"] = L.T("При рывках увеличьте буфер");
        Resources["UiGame"] = L.T("Микрофон в игре");
        Resources["UiSetup"] = L.T("Настройки APO");
        Resources["UiSoundLink"] = L.T("Звук Windows  ↗");
        Resources["UiGameTip"] = L.T("Выберите этот же микрофон в игре");
        Resources["UiSound"] = L.T("Звук Windows");
        Resources["UiToPhone"] = L.T("ПК → Телефон");
        Resources["UiListenTip"] = L.T("Передавать звук выбранного выхода Windows на телефон");
        Resources["UiOutputTip"] = L.T("Выберите выход, на котором слышна игра");
        Resources["UiSystem"] = L.T("Подключите наушники к телефону и включите передачу.");
        Resources["UiNetwork"] = L.T("Локальная сеть  ·  TLS");
        Resources["UiRefresh"] = L.T("Обновить устройства");
        Resources["UiHelpTitle"] = L.T("Настройка VoxLane");
        Resources["UiStepOne"] = L.T("1. Установите приложение.");
        Resources["UiHelpOne"] = L.T(" Нажмите «Скачать APK на телефон» и наведите обычную камеру на код. Дома можно также перенести VoxLane.apk по USB.");
        Resources["UiStepTwo"] = L.T("2. Соедините устройства.");
        Resources["UiHelpTwo"] = L.T(" Вернитесь к коду подключения. Откройте VoxLane на телефоне в той же сети, сканируйте код в приложении и разрешите доступ к микрофону. В Windows разрешите доступ в частной сети.");
        Resources["UiStepThree"] = L.T("3. Настройте игру.");
        Resources["UiHelpThree"] = L.T(" Откройте «Настройки APO» и установите эффект на микрофон или используйте CABLE Output. В игре выберите такой же вход.");
        Resources["UiStepFour"] = L.T("4. Слушайте в наушниках.");
        Resources["UiHelpFour"] = L.T(" Подключите Buds к телефону. Включите «Звук Windows» на телефоне и ПК. На ПК выберите выход игры. Звук дублируется. Для стерео используйте микрофон телефона.");
        Resources["UiOk"] = L.T("Понятно");
        Resources["UiEffect"] = L.T("Системный эффект микрофона");
        Resources["UiEffectInfo"] = L.T("Если эффект уже подключён, выберите «APO» в VoxLane и тот же микрофон в игре. Иначе подключите совместимый вход Windows. MixDeck 1.3 и новее работает с этим же эффектом.");
        Resources["UiManage"] = L.T("Выбрать микрофон и управлять APO");
        Resources["UiInclude"] = L.T("Подмешивать исходный микрофон");
        Resources["UiWarning"] = L.T("Эта настройка действует только во время передачи голоса. При паузе, разрыве связи или отключении голоса исходный микрофон снова слышен. Чтобы выключить оба, используйте кнопку в игре.");
        Resources["UiOther"] = L.T("Другие программы через CABLE Input");
        Resources["UiCable"] = L.T("В режиме APO выберите CABLE Input как выход нужной программы. Весь звук этого кабеля попадёт в микрофон. Не направляйте туда саму игру.");
        Resources["UiLanguage"] = L.T("Язык");
        RefreshUpdates();
        int previous = Latency.SelectedIndex;
        bool running = ready;
        ready = false;
        Latency.ItemsSource = buffers.Select(ms => ms + L.T(" мс")).ToArray();
        Latency.SelectedIndex = Math.Max(0,previous);
        if (!running) return;
        int route = Routes.SelectedIndex;
        RefreshRouteLabels();
        Routes.SelectedIndex = route;
        ready = true;
        headline = "";
        ShowPairing();
        UpdateMute();
        Apply();
        Tick();
    }

    private void ReadSettings()
    {
        try
        {
            string[] lines = File.ReadAllLines(settings);
            if (lines.Length < 3) return;
            if (lines.Length >= 4) savedRoute = lines[3];
            toTray = lines.ElementAtOrDefault(4) == "1";
            preferredIp = lines.ElementAtOrDefault(5);
            preferredSpeaker = lines.ElementAtOrDefault(6);
            consentFingerprint = lines.ElementAtOrDefault(7);
            consentSpeaker = lines.ElementAtOrDefault(8);
            if (lines.Length >= 10) IncludeMic.IsChecked = lines[9] != "0";
            if (int.TryParse(lines[0], out int v)) Volume.Value = Math.Clamp(v,-24,24);
            Gate.IsChecked = lines[1] == "1";
            if (int.TryParse(lines[2], out int b) && b >= 0 && b < buffers.Length) Latency.SelectedIndex = b;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal void Start()
    {
        if (started || closing) return;
        started = true;
        if (!test)
        {
            var handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook(Message);
            hotkey = RegisterHotKey(handle,ShortcutId,0x4003,0x4D);
            if (!hotkey) Shortcut.Visibility = Visibility.Collapsed;
            NetworkChange.NetworkAddressChanged += NetworkEvent;
            if (toTray && !EnsureTray()) toTray = false;
        }
        InitializeDevices();
        timer.Start();
        if (!test) StartUpdates();
    }
    private IntPtr Message(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
    {
        // WM_SETTINGCHANGE / WM_THEMECHANGED. Keep the receiver and audio graph running.
        if (msg is 0x001A or 0x031A) Dispatcher.InvokeAsync(FollowWindows, DispatcherPriority.Background);
        if (msg == 0x0218 && wp.ToInt32() is 7 or 18) QueueNetworkCheck();
        if (msg == 0x0312 && wp.ToInt32() == ShortcutId)
        { handled = true; ToggleMute(this,new RoutedEventArgs()); }
        return IntPtr.Zero;
    }
    private void InitializeDevices()
    {
        var previousRoute = savedRoute;
        ready = false;
        StopSharing();
        StopCapture();
        rx?.Dispose(); rx = null;
        StopApps();
        engine?.Dispose(); engine = null;
        warning = audioProblem = "";
        try
        {
            var names = AudioEngine.Devices();
            cable = AudioEngine.FindCable();
            outputIndex = Enumerable.Range(0,names.Length).Where(i => i != cable && !DesktopCapture.IsCable(names[i])).ToArray();
            Sources.ItemsSource = outputIndex.Select(i => names[i]).ToArray();
            int preferred = Array.IndexOf(outputIndex,DesktopCapture.DefaultDevice());
            int saved = Sources.Items.IndexOf(preferredSpeaker);
            if (saved >= 0) preferred = saved;
            Sources.SelectedIndex = preferred >= 0 ? preferred : outputIndex.Length > 0 ? 0 : -1;
        }
        catch (Exception) { cable = -1; }
        apoName = MixDeckOutput.DeviceName();
        RefreshRouteLabels();
        Routes.SelectedIndex = 0;
        if (cable >= 0 && (apoName == null || apoName != previousRoute)) OpenRoute(false);
        else audioProblem = apoName==null ? L.T("Откройте «Настройки APO» и выберите микрофон.") : L.T("Выберите микрофон с APO в списке.");
        try { networks = test ? [new Adapter(IPAddress.Loopback,"Loopback",1)] : Adapter.List(); }
        catch { networks = []; }
        Networks.ItemsSource = networks.Select(n => n.Address.ToString()).ToArray();
        int selected = Array.FindIndex(networks, n => n.Address.ToString() == preferredIp);
        Networks.SelectedIndex = selected >= 0 ? selected : networks.Length > 0 ? 0 : -1;
        ready = true;
        if (!test && apoName != null && apoName == previousRoute) Routes.SelectedIndex=1;
        Mute.IsEnabled = engine != null;
        Apply();
        Restart();
    }
    private void OpenRoute(bool useApo)
    {
        IMicOutput? prior = engine;
        try
        {
            IMicOutput? next = useApo ? new MixDeckOutput() : cable >= 0 ? new AudioEngine(cable) : null;
            if (next != null)
            {
                next.Muted = muted; next.GainDb = Volume.Value; next.Gate = Gate.IsChecked == true;
                next.BufferMs = buffers[Math.Max(0,Latency.SelectedIndex)];
                if (next is MixDeckOutput mixer) mixer.IncludeOriginal = IncludeMic.IsChecked == true;
            }
            StopApps();
            engine = next;
            prior?.Dispose();
            savedRoute = useApo ? apoName : null;
            audioProblem = next != null ? "" : L.T("Микрофон недоступен. Выберите APO или включите VB-CABLE.");
            warning = "";
            Mute.IsEnabled = next != null;
            UpdateMute();
        }
        catch (Exception ex)
        {
            audioProblem = ex is InvalidOperationException ? L.T(ex.Message) : L.T("Не удалось открыть выход. Закройте старый MixDeck и повторите.");
            ready = false;
            Routes.SelectedIndex = prior is MixDeckOutput ? 1 : 0;
            ready = true;
        }
    }
    private void RouteChanged(object sender,SelectionChangedEventArgs args)
    {
        if (!ready) return;
        if (Routes.SelectedIndex==1 && apoName == null)
        {
            Routes.SelectedIndex=0;
            ApoPanel.Visibility=Visibility.Visible;
            return;
        }
        OpenRoute(Routes.SelectedIndex==1);
        SaveSettings();
    }
    private void ApoHelp(object s,RoutedEventArgs e) =>
        ApoPanel.Visibility = ApoPanel.IsVisible ? Visibility.Collapsed : Visibility.Visible;
    private void ManageApo(object s, RoutedEventArgs e)
    {
        if (test) return;
        bool paused = false, previous = engine is MixDeckOutput;
        var dialog = new SetupWindow(this, () =>
        {
            paused = true;
            StopApps();
            StopCapture();
            var old = engine;
            engine = null;
            old?.Dispose();
        });
        dialog.ShowDialog();
        if (dialog.Changed)
        {
            savedRoute = dialog.Installed ? MixDeckOutput.DeviceName() : null;
            ApoPanel.Visibility = Visibility.Collapsed;
            InitializeDevices();
        }
        else if (paused) OpenRoute(previous);
    }
    private void StopApps()
    {
        Apps.IsChecked=false;
        applicationInput?.Dispose(); applicationInput=null;
    }
    private void AppsClick(object s,RoutedEventArgs e)
    {
        if(Apps.IsChecked!=true || engine is not MixDeckOutput || cable<0) { StopApps(); return; }
        try { applicationInput=new ApplicationInput(cable); warning=""; }
        catch { StopApps(); warning=L.T("Не удалось подключить CABLE Input к общему микшеру."); }
    }
    private void Restart()
    {
        StopSharing();
        StopCapture();
        rx?.Dispose(); rx = null;
        warning = "";
        if (Networks.SelectedIndex >= 0)
        {
            var adapter = networks[Networks.SelectedIndex];
            Networks.ToolTip = adapter.Name;
            try { rx = new Receiver(adapter.Address,() => engine, useTrusted: !test, allowPairing: !background); }
            catch (Exception e) { warning = L.F("Не удалось открыть порт 46781 (0x{0:X8}).", e.HResult); }
        }
        else warning = L.T("Подключитесь к локальной сети и обновите устройства.");
        connected = false;
        if (rx == null && !test) QueueNetworkCheck();
        RefreshPreferences(false);
        ShowPairing();
        Tick();
    }
    internal static BitmapImage QrImage(string data)
    {
        using var qrData = QRCodeGenerator.GenerateQrCode(data,QRCodeGenerator.ECCLevel.M);
        using var renderer = new PngByteQRCode(qrData);
        using var stream = new MemoryStream(renderer.GetGraphic(8));
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit(); image.Freeze();
        return image;
    }
    private void ShowPairing()
    {
        if (background) return;
        bool showApk = share != null;
        bool display = rx != null && (!connected || showApk);
        Paired.Visibility = display ? Visibility.Collapsed : Visibility.Visible;
        QrFrame.Visibility = display ? Visibility.Visible : Visibility.Collapsed;
        RefreshCode.Visibility = connected || showApk ? Visibility.Collapsed : Visibility.Visible;
        Networks.IsEnabled = !connected && !showApk;
        Transfer.IsEnabled = rx != null;
        Code.Text = rx == null || connected || showApk ? "··· ···" : rx.Pin.Insert(3," ");
        Qr.Source = display ? QrImage(share?.Url ?? rx!.PairUri) : null;
        PairHead.Text = showApk ? L.T("Установка на Android") : connected ? L.T("Соединение") : L.T("Подключение");
        PairText.Text = showApk ? L.T("Наведите обычную камеру на код и скачайте APK в домашней сети.")
          : connected ? L.T("Чтобы завершить сеанс, отключите телефон здесь или в приложении.")
          : rx == null ? L.T("Проверьте соединение и нажмите «Обновить устройства».")
          : L.T("Сканируйте код в приложении VoxLane на телефоне в той же сети.");
        PeerName.Text = connected ? L.T("Телефон подключён") : L.T("Нет соединения");
        PeerIp.Text = connected ? "Android   ·   "+rx?.Peer : L.T("Проверьте локальную сеть");
        PairIcon.Text = connected ? "\uE8EA" : "\uE783";
        Transfer.SetResourceReference(BackgroundProperty, connected ? "Soft" : "Mint");
        Transfer.SetResourceReference(ForegroundProperty, connected ? "Red" : "Base");
        TransferText.Text = showApk ? L.T("К подключению") : connected ? L.T("Отключить телефон") : L.T("Скачать APK на телефон");
        TransferIcon.Text = showApk ? "\uE72B" : connected ? "\uE711" : "\uE896";
    }
    private void NetworkChanged(object s,SelectionChangedEventArgs e)
    {
        if (!ready || Networks.SelectedIndex < 0) return;
        preferredIp = networks[Networks.SelectedIndex].Address.ToString();
        SaveSettings();
        Restart();
    }
    private void NewCode(object s,RoutedEventArgs e) => Restart();
    private void StopSharing() { share?.Dispose(); share = null; }
    private void TransferClick(object s,RoutedEventArgs e)
    {
        if (share != null) StopSharing();
        else if (connected) { Restart(); return; }
        else if (rx != null)
        {
            try { share = new ApkShare(rx.Address); warning = ""; }
            catch { warning = L.T("Загрузка недоступна. Перенесите файл VoxLane.apk по USB."); }
        }
        ShowPairing();
    }
    private void Apply()
    {
        if (!ready) return;
        GainValue.Content = Volume.Value.ToString("+0;-0;0")+L.T(" дБ");
        if (engine != null)
        {
            engine.GainDb = Volume.Value;
            engine.Gate = Gate.IsChecked == true;
            engine.BufferMs = buffers[Math.Max(0,Latency.SelectedIndex)];
            engine.Muted = muted;
            if (engine is MixDeckOutput mixer) mixer.IncludeOriginal = IncludeMic.IsChecked==true;
        }
    }
    private void SettingsChanged(object s,RoutedPropertyChangedEventArgs<double> e) => Apply();
    private void ResetGain(object s,RoutedEventArgs e) => Volume.Value = 0;
    private void EffectClick(object s,RoutedEventArgs e) => Apply();
    private void BufferChanged(object s,SelectionChangedEventArgs e) => Apply();
    private void ToggleMute(object s,RoutedEventArgs e)
    {
        if (engine == null) return;
        muted = !muted;
        UpdateMute();
        Apply();
    }
    private void UpdateMute()
    {
        MuteText.Text = engine is MixDeckOutput ? muted ? L.T("Включить голос телефона") : L.T("Выключить голос телефона")
             : muted ? L.T("Включить микрофон") : L.T("Выключить микрофон");
        MuteIcon.Text = muted ? "\uE720" : "\uE74F";
        MuteIcon.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Mint" : "Ink");
        MuteText.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Mint" : "Ink");
    }

    private void StopCapture()
    {
        Listen.IsChecked = false;
        authorized = null;
        capture?.Dispose(); capture = null;
        SystemMeter.Level = 0;
    }
    private void ListenChanged(object s,RoutedEventArgs e)
    {
        warning = "";
        bool enable = Listen.IsChecked == true;
        StopCapture();
        if (!enable || rx?.ReturnPath is not {} channel || Sources.SelectedIndex < 0) return;
        BeginCapture(channel);
    }
    private void BeginCapture(Downlink channel)
    {
        if (rx?.ReturnPath != channel || Sources.SelectedIndex < 0) return;
        try
        {
            capture = new DesktopCapture(outputIndex[Sources.SelectedIndex],channel.Submit);
            authorized = channel;
            Listen.IsChecked = true;
        }
        catch { warning = L.T("Выход Windows недоступен. Выберите другое устройство."); }
    }
    private void SourceChanged(object s,SelectionChangedEventArgs e)
    {
        if (!ready) return;
        preferredSpeaker = Sources.SelectedItem as string;
        if (preferredSpeaker != consentSpeaker) consentFingerprint = consentSpeaker = null;
        SaveSettings();
        if (Listen.IsChecked == true) ListenChanged(this,new RoutedEventArgs());
    }

    private static string RateLabel(int rate) => (rate / 1000.0).ToString("0.#") + L.T(" кГц");
    private void Tick()
    {
        if (closing || !ready) return;
        int rate = rx?.Rate ?? 0;
        if (connected != (rate != 0))
        {
            connected = rate != 0;
            StopSharing(); ShowPairing();
            RefreshPreferences(false);
            RefreshUpdates();
        }
        if (share != null && Environment.TickCount64 > share.Deadline) { StopSharing(); ShowPairing(); }
        if (capture != null && (rx?.ReturnPath != authorized || capture.Error != null))
        {
            if (capture.Error != null) warning = L.T("Звук Windows недоступен. Проверьте выбранное устройство.");
            StopCapture();
        }
        SessionTick();
        if (applicationInput?.Error != null) { warning=applicationInput.Error; StopApps(); }
        if (background) return;
        Listen.IsEnabled = rx?.ReturnPath != null && Sources.SelectedIndex >= 0;
        var peak = engine?.Peak ?? 0;
        VoiceMeter.Level = peak; VoiceHalo.Opacity = Math.Min(1, Math.Sqrt(Math.Max(0, peak)) * 1.6);
        SystemMeter.Level = capture?.Peak ?? 0;
        if (++ticks % 3 != 1 && headline != "") return;
        MicLevel.Text = peak > .001 ? Math.Round(20 * Math.Log10(peak)).ToString("0") + L.T(" дБ") : L.T("–∞ дБ");
        bool quiet = muted || rx?.PhoneMuted == true;
        var mixer=engine as MixDeckOutput;
        Apps.IsEnabled = mixer!=null && cable>=0 && apoName?.Contains("CABLE Output",StringComparison.OrdinalIgnoreCase)==false;
        ApoState.Text = apoName==null ? L.T("Установка доступна прямо в VoxLane, без MixDeck и VB-CABLE.")
            : mixer==null ? L.T("Выберите APO в списке микрофонов, чтобы включить общий вход.")
            : mixer.Mixing ? L.T("Голос после обработки VoxLane поступает в микрофон.")
            : mixer.Active ? L.T("Игра открыла вход. Ожидается голос с телефона.") : L.T("Общий микшер готов. Откройте микрофон в игре.");
        string state = connected ? quiet ? mixer != null ? L.T("Голос телефона выключен") : L.T("Микрофон выключен") : L.T("Подключено") : rx == null ? L.T("Нет сети") : L.T("Ожидание телефона");
        if (headline != state)
        {
            Status.Text = headline = state;
            string color = connected ? quiet ? "Red" : "Mint" : "Lilac";
            Status.SetResourceReference(TextBlock.ForegroundProperty, color);
            Led.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, color);
        }
        MicState.Text = rx?.PhoneMuted == true ? L.T("Выключен на телефоне") : connected ? RateLabel(rate) + L.T("  ·  моно") : L.T("Телефон → ПК");
        SystemInfo.Text = Sources.SelectedIndex < 0 ? L.T("Не найдено устройство воспроизведения.")
            : !connected ? L.T("После подключения включите передачу звука на телефон.")
            : rx?.ReturnPath == null ? L.T("Включите «Звук Windows» в приложении до подключения.")
            : capture == null ? L.T("Выберите выход игры и включите переключатель справа.")
            : L.T("Передача на телефон  ·  48 кГц  ·  стерео  ·  Звук дублируется");
        SystemInfo.Foreground = (Brush)FindResource(capture != null ? "Lilac" : "Sub");
        string issue = engine?.Error ?? (warning != "" ? warning : audioProblem != "" ? audioProblem : rx?.Error ?? "");
        string line = L.T(issue);
        if (line == "" && share != null)
        {
            var left = TimeSpan.FromMilliseconds(Math.Max(0,share.Deadline-Environment.TickCount64));
            line = "APK  ·  " + L.T("Ссылка действует ещё ") + $"{left.Minutes}:{left.Seconds:00}";
        }
        else if (line == "" && mixer != null)
            line = "MixDeck APO  ·  " + (quiet ? L.T("Исходный микрофон не отключён") : mixer.Mixing ? L.T("Голос подмешивается") :
                mixer.Active ? L.T("Микрофон открыт") : L.T("Ожидание открытия микрофона в игре")) + (applicationInput!=null ? L.T("  ·  CABLE Input включён") : "");
        else if (line == "" && connected)
            line = "TLS  ·  " + L.T("Буфер") + $" {engine?.QueuedMs ?? 0}" + L.T(" мс") + "  ·  " + L.T("Звук Windows") + " " + (capture == null ? L.T("выключен") : L.T("включён"));
        else if (line == "" && Networks.SelectedIndex >= 0)
            line = L.T("Локальная сеть  ·  TLS") + "  ·  " + networks[Networks.SelectedIndex].Name;
        Foot.Foreground = (Brush)FindResource(issue.Length == 0 ? "Sub" : "Red");
        Foot.Text = line;
        Foot.ToolTip = line;
    }
    private void HeaderDown(object s,MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed && !LanguageChoice.IsMouseOver && !ThemeChoice.IsMouseOver) DragMove(); }
    private void Help(object s,RoutedEventArgs e) => Overlay.Visibility = Overlay.IsVisible ? Visibility.Collapsed : Visibility.Visible;
    private void OpenSound(object s,RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:sound"){ UseShellExecute = true }); }
        catch { warning = L.T("Откройте настройки звука через меню «Пуск»."); }
    }
    private void Reload(object s,RoutedEventArgs e)
    {
        if (connected && MessageBox.Show(this,L.T("Обновление устройств отключит телефон. Продолжить?"),
          "VoxLane",MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        InitializeDevices();
    }
    private void MinimizeWindow(object s,RoutedEventArgs e)
    {
        if (toTray) HideToTray();
        else WindowState = WindowState.Minimized;
    }
    private void CloseWindow(object s,RoutedEventArgs e) => Close();
    internal void Shutdown()
    {
        if (closing) return;
        closing = true;
        if (!test) NetworkChange.NetworkAddressChanged -= NetworkEvent;
        networkTimer.Stop();
        tray?.Dispose(); tray = null;
        StopUpdates();
        timer.Stop();
        if (hotkey) UnregisterHotKey(new WindowInteropHelper(this).Handle,ShortcutId);
        StopSharing(); StopCapture(); StopApps(); rx?.Dispose(); engine?.Dispose();
        SaveSettings();
    }
    private bool SaveSettings()
    {
        if (test) return true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
            string temp = settings + ".new";
            File.WriteAllLines(temp,[((int)Volume.Value).ToString(),Gate.IsChecked == true ? "1" : "0",
                Latency.SelectedIndex.ToString(), savedRoute ?? "", toTray ? "1" : "0", preferredIp ?? "",
                preferredSpeaker ?? "", consentFingerprint ?? "", consentSpeaker ?? "", IncludeMic.IsChecked == true ? "1" : "0"]);
            File.Move(temp, settings, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
public sealed class LevelMeter : FrameworkElement
{
    private int on;
    public bool Purple { get; set; }
    public double Level
    {
        set
        {
            int n = (int)Math.Clamp(Math.Ceiling(50 + 20*Math.Log10(Math.Max(.00001,value))),0,50);
            if (n != on) { on = n; InvalidateVisual(); }
        }
    }
    protected override void OnRender(DrawingContext dc)
    {
        var empty = (Brush)FindResource("Meter");
        var active = (Brush)FindResource(Purple ? "Audio" : "Mint");
        var amber = (Brush)FindResource("Loud");
        var red = (Brush)FindResource("Clip");
        double size = (ActualWidth + 3)/50;
        for (int i=0;i<50;i++)
            dc.DrawRoundedRectangle(i>=on ? empty : i>=48 ? red : i>=43 ? amber : active,
                null,new Rect(i*size,0,Math.Max(0,size-3),ActualHeight),1.6,1.6);
    }
}
