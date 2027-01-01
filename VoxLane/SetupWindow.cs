using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VoxLane;

internal sealed class SetupWindow : Window
{
    private readonly ComboBox inputs = new() { Height = 42 };
    private readonly TextBlock reason = Paragraph("");
    private readonly Button action = new() { MinWidth = 162, Height = 42 };
    private readonly Button refresh = new() { Content = L.T("Обновить список") };
    private readonly Button close = new() { Content = L.T("Закрыть"), IsCancel = true, MinWidth = 100 };
    private readonly Action pause;
    private bool busy;
    public bool Changed { get; private set; }
    public bool Installed { get; private set; }

    private static TextBlock Paragraph(string text) => new()
    {
        Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 21,
        Margin = new Thickness(0, 7, 0, 7)
    };

    public SetupWindow(MainWindow owner, Action pause)
    {
        Owner = owner;
        this.pause = pause;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/VoxLane;component/Styles.xaml", UriKind.Relative) });
        Palette.Apply(this, owner.DarkTheme);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = L.T("VoxLane  ·  Системный эффект микрофона");
        Width = Math.Min(556, SystemParameters.WorkArea.Width - 16);
        MaxHeight = SystemParameters.WorkArea.Height - 16;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        SetResourceReference(BackgroundProperty, "Base");
        SetResourceReference(ForegroundProperty, "Ink");
        FontFamily = new FontFamily("Segoe UI");
        ShowInTaskbar = false;
        var body = new StackPanel { Margin = new Thickness(24,18,24,22) };
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        body.Children.Add(new TextBlock { Text = L.T("Микрофон для игры"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(Paragraph(L.T("VoxLane добавит голос телефона в существующий вход Windows через встроенный эффект MixDeckMic v2. Отдельные программы не требуются.")));
        var row = new Grid { Margin = new Thickness(0,5,0,4) };
        var label = new TextBlock { Text = L.T("Устройство записи"), FontSize = 14 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
        row.Children.Add(label);
        refresh.HorizontalAlignment = HorizontalAlignment.Right;
        refresh.Style = (Style)FindResource("Plain");
        refresh.SetResourceReference(ForegroundProperty, "Lilac");
        row.Children.Add(refresh);
        body.Children.Add(row);
        body.Children.Add(inputs);
        reason.MinHeight = 46;
        body.Children.Add(reason);
        var notice = Paragraph(L.T("Закройте игры, звонки и MixDeck. После подтверждения Windows Audio перезапустится у всех пользователей, а телефон потребуется подключить заново. Удаление отключит общий эффект и для других программ."));
        notice.SetResourceReference(TextBlock.ForegroundProperty, "Red");
        body.Children.Add(notice);
        body.Children.Add(Paragraph(L.T("Потребуются права администратора той же учётной записи Windows.")));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,12,0,0) };
        close.Margin = new Thickness(0,0,12,0);
        buttons.Children.Add(close);
        buttons.Children.Add(action);
        body.Children.Add(buttons);
        refresh.Click += (_,_) => Reload();
        inputs.SelectionChanged += (_,_) => Update();
        action.Click += Run;
        Closing += (_,e) => { if (busy) e.Cancel = true; };
        Reload();
    }

    private void Reload()
    {
        try
        {
            inputs.ItemsSource = ApoSetup.List();
            inputs.SelectedIndex = inputs.Items.Count == 0 ? -1 : 0;
            Update();
        }
        catch (Exception ex) { action.IsEnabled = false; reason.Text = ex.Message; }
    }

    private void Update()
    {
        var device = inputs.SelectedItem as ApoSetup.Input;
        inputs.ToolTip = device?.Name;
        action.Content = device?.Attached == true ? L.T("Удалить эффект") : L.T("Установить эффект");
        action.SetResourceReference(BackgroundProperty, device?.Attached == true ? "Red" : "Mint");
        action.SetResourceReference(ForegroundProperty, "Base");
        action.IsEnabled = device?.Allowed == true;
        reason.SetResourceReference(TextBlock.ForegroundProperty, action.IsEnabled ? "Mint" : "Sub");
        reason.Text = device?.Reason ?? L.T("Нет активных устройств записи. Подключите микрофон или включите его в настройках звука Windows.");
    }

    private async void Run(object sender, RoutedEventArgs args)
    {
        if (busy || inputs.SelectedItem is not ApoSetup.Input { Allowed: true } device) return;
        busy = true;
        inputs.IsEnabled = action.IsEnabled = close.IsEnabled = refresh.IsEnabled = false;
        reason.Text = L.T("Ожидаем подтверждение Windows…");
        try
        {
            var launch = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException(L.T("Запустите VoxLane.exe.")))
            { UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory };
            launch.ArgumentList.Add("--setup-apo");
            launch.ArgumentList.Add(device.Attached ? "remove" : "install");
            launch.ArgumentList.Add(device.Id.ToString("D"));
            launch.ArgumentList.Add(ApoSetup.UserId);
            pause();
            using var child = Process.Start(launch) ?? throw new InvalidOperationException(L.T("Не удалось запустить настройку."));
            reason.Text = L.T("Ожидаем завершение настройки звука…");
            await child.WaitForExitAsync();
            Changed = child.ExitCode is 0 or 2;
            Installed = Changed && !device.Attached;
            if (child.ExitCode == 0)
                MessageBox.Show(this, Installed ? L.T("Эффект установлен. Выберите этот же микрофон в игре и снова подключите телефон.") :
                    L.T("Общий эффект удалён. При необходимости снова подключите телефон."), "VoxLane", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "VoxLane", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { busy = false; Close(); }
    }
}
