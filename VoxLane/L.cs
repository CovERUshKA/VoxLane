using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace VoxLane;

internal static class L
{
    internal static readonly Dictionary<string,string> Languages = new()
    {
        ["ru"]="Русский", ["en"]="English", ["de"]="Deutsch", ["es"]="Español",
        ["fr"]="Français", ["pt-BR"]="Português", ["uk"]="Українська",
        ["ja"]="日本語", ["ko"]="한국어", ["zh-CN"]="简体中文"
    };

    static readonly string FileName = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"VoxLane","language.txt");
    static readonly Dictionary<string,Dictionary<string,string>> Messages = ReadMessages();
    static volatile string active = Detect();

    static Dictionary<string,Dictionary<string,string>> ReadMessages()
    {
        var t = new Dictionary<string,Dictionary<string,string>>(StringComparer.Ordinal);
        var a = typeof(L).Assembly;
        foreach (var name in a.GetManifestResourceNames().Where(n=>n.Contains(".Languages.") && n.EndsWith(".json")))
        {
            using var stream = a.GetManifestResourceStream(name)!;
            var content = JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,string>>>(stream)!;
            foreach (var item in content) t.TryAdd(item.Key, item.Value);
        }
        return t;
    }

    static string Detect()
    {
        try {
            string code = File.ReadAllText(FileName).Trim();
            if (Languages.ContainsKey(code)) return code;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Languages.Keys.FirstOrDefault(k => k.Split('-')[0] == system) ?? "en";
    }

    internal static string Current => active;
    internal static void Select(string code, bool remember)
    {
        if (!Languages.ContainsKey(code)) return;
        active = code;
        if (!remember) return;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName, code);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal static string T(string key)
    {
        string code = active;
        return code != "ru" && Messages.TryGetValue(key,out var row)
            ? row.GetValueOrDefault(code) ?? row.GetValueOrDefault("en") ?? key : key;
    }
    internal static string F(string key, params object?[] values) =>
        string.Format(CultureInfo.CurrentCulture, T(key), values);
}
