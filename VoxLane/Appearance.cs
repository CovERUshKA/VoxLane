using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace VoxLane;

internal enum Appearance { System, Light, Dark }

/// <summary>One dictionary swap updates the window, its templates and open popups.</summary>
internal sealed class Palette : ResourceDictionary
{
    internal bool Dark { get; }
    private Palette(bool dark)
    {
        Dark = dark;
        Color Tone(string light, string night) => (Color)ColorConverter.ConvertFromString(dark ? night : light);
        void Paint(string key, string light, string night)
        {
            var brush = new SolidColorBrush(Tone(light, night));
            brush.Freeze();
            Add(key, brush);
        }
        Paint("CanvasBrush", "#EFF1FD", "#10121E");
        Paint("Base",        "#FFFFFF", "#1C2031");
        Paint("Ink",         "#181934", "#F5F5FF");
        Paint("Sub",         "#575C78", "#C0C5DE");
        Paint("Mint",        "#4744ED", "#B6B4FF");
        Paint("Lilac",       "#4744D6", "#C5BFFF");
        Paint("Red",         "#B93245", "#FF9FAF");
        Paint("Warning",     "#A03E23", "#FFBE90");
        Paint("Soft",        "#EFEEFF", "#323553");
        Paint("Field",       "#F7F8FE", "#25293F");
        Paint("Line",        "#DCE0F0", "#434A65");
        Paint("Arrow",       "#626688", "#BBC2DF");
        Paint("Rail",        "#B2B7CE", "#555F81");
        Paint("Highlight",   "#EFEFFF", "#3B3E61");
        Paint("Disabled",    "#F0F1F8", "#222639");
        Paint("CodeTile",    "#EDECFF", "#35345C");
        Paint("PairTile",    "#ECECFF", "#36365E");
        Paint("UpdateTile",  "#F0F1FF", "#292D49");
        Paint("Progress",    "#D7DAFA", "#4B5278");
        Paint("Disc",        "#78FFFFFF", "#407E85EF");
        Paint("Glow",        "#7167FF", "#AAA7FF");
        Paint("Meter",       "#D4D8F1", "#494F71");
        Paint("Audio",       "#1A8B83", "#61DCCE");
        Paint("Loud",        "#F7932C", "#FFBD6D");
        Paint("Clip",        "#C63C50", "#FF7D97");
        Paint("Shade",       "#BA090C14", "#CF080A14");
        var stage = new LinearGradientBrush { StartPoint = new Point(0,0), EndPoint = new Point(1,1) };
        stage.GradientStops.Add(new GradientStop(Tone("#DEE1FF","#32386C"), 0));
        stage.GradientStops.Add(new GradientStop(Tone("#F3F4FF","#282D49"), .72));
        stage.GradientStops.Add(new GradientStop(Tone("#F3F1FF","#302945"), 1));
        stage.Freeze();
        Add("Stage", stage);
    }

    internal static void Apply(Window window, bool dark)
    {
        var merged = window.Resources.MergedDictionaries;
        var previous = merged.OfType<Palette>().FirstOrDefault();
        if (previous?.Dark == dark) return;
        if (previous == null)
        {
            merged.Add(new Palette(dark));
            if (window.WindowStyle != WindowStyle.None)
                window.SourceInitialized += (_, _) => SetCaption(window, merged.OfType<Palette>().Single().Dark);
        }
        else
        {
            merged[merged.IndexOf(previous)] = new Palette(dark);
            if (window.WindowStyle != WindowStyle.None) SetCaption(window, dark);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static void SetCaption(Window window, bool dark)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        int value = dark ? 1 : 0;
        if (hwnd != IntPtr.Zero && DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, 19, ref value, sizeof(int));
    }
}

public partial class MainWindow
{
    private static readonly string ThemeFile = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "VoxLane", "theme.txt");

    private sealed record ThemeOption(Appearance Mode, string Name, string Icon)
    {
        public override string ToString() => Name;
    }

    private Appearance preference;
    internal bool DarkTheme { get; private set; }

    private void InitTheme()
    {
        if (!test)
        {
            try
            {
                preference = File.ReadAllText(ThemeFile).Trim() switch {
                    "dark" => Appearance.Dark, "light" => Appearance.Light, _ => Appearance.System };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        RefreshTheme();
        Activated += (_, _) => FollowWindows();
    }

    private void TranslateTheme()
    {
        ThemeChoice.ItemsSource = new[] {
            new ThemeOption(Appearance.System, L.T("Как в системе"), "\uE7F4"),
            new ThemeOption(Appearance.Light, L.T("Светлая"), "\uE706"),
            new ThemeOption(Appearance.Dark, L.T("Тёмная"), "\uE708")
        };
        ThemeChoice.SelectedIndex = (int)preference;
    }

    private void ChooseTheme(object sender, SelectionChangedEventArgs args)
    {
        if (ThemeChoice.SelectedItem is not ThemeOption selected) return;
        ThemeChoice.ToolTip = L.T("Тема") + " · " + selected.Name;
        AutomationProperties.SetName(ThemeChoice, L.T("Тема"));
        if (selected.Mode == preference) return;
        preference = selected.Mode;
        RefreshTheme();
        if (test) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ThemeFile)!);
            File.WriteAllText(ThemeFile, preference.ToString().ToLowerInvariant());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void FollowWindows()
    {
        if (!closing && preference == Appearance.System) RefreshTheme();
    }

    private static bool WindowsIsDark()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private void RefreshTheme()
    {
        DarkTheme = preference == Appearance.Dark || preference == Appearance.System && WindowsIsDark();
        Palette.Apply(this, DarkTheme);
        foreach (Window dialog in OwnedWindows) Palette.Apply(dialog, DarkTheme);
        VoiceMeter.InvalidateVisual();
        SystemMeter.InvalidateVisual();
    }
}
