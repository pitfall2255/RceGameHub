using System.Globalization;
using System.Reflection;
using System.Windows.Markup;

namespace RceGameHub;

/// <summary>
/// Vertalingen. Volgt de taal van Windows; ontbreekt die taal, dan Engels.
/// Taalbestanden: ingebouwd (Lang\xx.txt) of los naast de exe in een map Lang (gaat voor).
/// Testen met een andere taal: RceGameHub.exe --lang=de
/// </summary>
public static class L
{
    static readonly Dictionary<string, string> English;
    static readonly Dictionary<string, string> Current;
    public static string Language { get; }

    /// <summary>Cultuur bij de gekozen taal (voor datums); valt terug op de systeemcultuur.</summary>
    public static System.Globalization.CultureInfo Culture
    {
        get { try { return System.Globalization.CultureInfo.GetCultureInfo(Language); } catch { return System.Globalization.CultureInfo.CurrentCulture; } }
    }

    static L()
    {
        English = Load("en") ?? new();
        var (lang, dict) = Pick();
        Language = lang;
        Current = dict ?? English;
    }

    static (string, Dictionary<string, string>?) Pick()
    {
        var arg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase));
        var candidates = new List<string>();
        if (arg != null) candidates.Add(arg[7..]);

        var ui = CultureInfo.CurrentUICulture;
        candidates.Add(ui.Name);                     // bijv. pt-BR
        candidates.Add(ui.TwoLetterISOLanguageName); // bijv. pt
        if (ui.TwoLetterISOLanguageName is "no" or "nn") candidates.Add("nb");

        foreach (var c in candidates.Where(c => !string.IsNullOrWhiteSpace(c)))
        {
            var d = Load(c);
            if (d != null) return (c, d);
        }
        return ("en", null);
    }

    static Dictionary<string, string>? Load(string code)
    {
        try
        {
            string? text = null;
            var external = Path.Combine(AppContext.BaseDirectory, "Lang", code + ".txt");
            if (File.Exists(external)) text = File.ReadAllText(external);
            else
            {
                using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Lang.{code}.txt");
                if (s != null) text = new StreamReader(s).ReadToEnd();
            }
            if (text == null) return null;

            var d = new Dictionary<string, string>();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith('#')) continue;
                var i = line.IndexOf('=');
                if (i <= 0) continue;
                d[line[..i].Trim()] = line[(i + 1)..];
            }
            return d;
        }
        catch { return null; }
    }

    public static string T(string key) =>
        Current.TryGetValue(key, out var v) ? v :
        English.TryGetValue(key, out var e) ? e : key;

    public static bool Has(string key) => Current.ContainsKey(key) || English.ContainsKey(key);

    public static string F(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(key), args);
}

/// <summary>XAML: Text="{local:T MyGames}"</summary>
public class TExtension : MarkupExtension
{
    public TExtension(string key) { Key = key; }
    public string Key { get; set; }
    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(Key);
}
