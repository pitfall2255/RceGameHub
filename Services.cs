using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Microsoft.Win32;

namespace RceGameHub;

// =====================================================================
//  Opslag
// =====================================================================

public class AppState
{
    /// <summary>Games die de app zelf in de videofeed heeft gevonden.</summary>
    public List<Game> Discovered { get; set; } = new();
    public List<Video> Videos { get; set; } = new();
    public List<NewsItem> News { get; set; } = new();
    public Dictionary<int, StoreInfo> Store { get; set; } = new();
    public HashSet<string> Favorites { get; set; } = new();
    public HashSet<string> Hidden { get; set; } = new();
    public DateTimeOffset? LastVisit { get; set; }
    public DateTime PlaylistsUpdated { get; set; }
    public DateTime NewsUpdated { get; set; }
}

public static class StateStore
{
    /// <summary>RCEGAMEHUB_DATA wijst tijdens testen naar een andere map.</summary>
    public static readonly string Folder = Environment.GetEnvironmentVariable("RCEGAMEHUB_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RceGameHub");
    static readonly string FilePath = Path.Combine(Folder, "state.json");
    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static AppState Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppState>(File.ReadAllText(FilePath), Opts) ?? new();
        }
        catch (Exception e)
        {
            Log("state.json onleesbaar: " + e.Message);
            try { File.Copy(FilePath, FilePath + ".kapot-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); } catch { }
        }
        return new();
    }

    public static void Save(AppState s)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, Opts));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) { Log("opslaan mislukt: " + e.Message); }
    }

    public static void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.AppendAllText(Path.Combine(Folder, "fouten.log"), $"{DateTime.Now:s} {text}\n");
        }
        catch { }
    }

    public static List<Game> Builtin()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("games.json")!;
        var list = JsonSerializer.Deserialize<List<Game>>(s)!;
        foreach (var g in list) g.Builtin = true;
        return list;
    }
}

// =====================================================================
//  Web en plaatjes
// =====================================================================

public static class Web
{
    public static readonly HttpClient Http = Create();

    static HttpClient Create()
    {
        var h = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(20) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) RceGameHub/1.0");
        return h;
    }

    /// <summary>Opent alleen http(s)-adressen in de standaardbrowser.</summary>
    public static void Open(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http")) return;
        Shell(u.AbsoluteUri);
    }

    /// <summary>Start een adres dat de app zelf heeft samengesteld (steam:// of Epic).</summary>
    public static void Shell(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception e) { StateStore.Log($"openen mislukt {uri}: {e.Message}"); }
    }
}

public static class Images
{
    static readonly string Dir = Path.Combine(StateStore.Folder, "img");
    static readonly SemaphoreSlim Gate = new(6);

    /// <summary>Plaatje van schijf, of eenmalig gedownload. Null als het niet lukt.</summary>
    public static async Task<ImageSource?> Get(string? url, int width)
    {
        if (string.IsNullOrEmpty(url)) return null;
        await Gate.WaitAsync();
        try
        {
            return await Task.Run(async () =>
            {
                Directory.CreateDirectory(Dir);
                var file = Path.Combine(Dir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url))) + ".img");
                if (!File.Exists(file))
                {
                    var bytes = await Web.Http.GetByteArrayAsync(url);
                    var tmp = file + "." + Guid.NewGuid().ToString("N");
                    await File.WriteAllBytesAsync(tmp, bytes);
                    File.Move(tmp, file, true);
                }
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.UriSource = new Uri(file);
                bi.DecodePixelWidth = width;
                bi.EndInit();
                bi.Freeze();
                return (ImageSource?)bi;
            });
        }
        catch { return null; }
        finally { Gate.Release(); }
    }
}

// =====================================================================
//  Geïnstalleerde games
// =====================================================================

public static class Library
{
    /// <summary>Steam: app-id naar startadres. Epic: genormaliseerde naam naar startadres. Minuten: speeltijd per app-id.</summary>
    public record Found(Dictionary<int, string> Steam, Dictionary<string, string> Epic, Dictionary<int, int> Minutes);

    public static Found Scan()
    {
        var root = SteamRoot();
        return new(Steam(root), Epic(), Minutes(root));
    }

    static string? SteamRoot()
    {
        var p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
             ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        p = p?.Replace('/', '\\');
        return p != null && Directory.Exists(p) ? p : null;
    }

    static string? Vdf(string text, string key)
    {
        var m = Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    static Dictionary<int, string> Steam(string? root)
    {
        var result = new Dictionary<int, string>();
        if (root == null) return result;
        var libs = new List<string> { root };
        try
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(root, "steamapps", "libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\""))
                libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch { }
        foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                try
                {
                    var t = File.ReadAllText(acf);
                    if (int.TryParse(Vdf(t, "appid"), out var id) && Vdf(t, "installdir") is { } dir
                        && Directory.Exists(Path.Combine(apps, "common", dir)))
                        result[id] = $"steam://rungameid/{id}";
                }
                catch { /* kapot manifest overslaan */ }
            }
        }
        return result;
    }

    static Dictionary<string, string> Epic()
    {
        var result = new Dictionary<string, string>();
        var dir = Environment.ExpandEnvironmentVariables(@"%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(dir)) return result;
        foreach (var f in Directory.EnumerateFiles(dir, "*.item"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                var r = doc.RootElement;
                if (r.Str("DisplayName") is { } name && r.Str("AppName") is { } app && Directory.Exists(r.Str("InstallLocation")))
                    result[Detect.Norm(name)] = $"com.epicgames.launcher://apps/{Uri.EscapeDataString(app)}?action=launch&silent=true";
            }
            catch { }
        }
        return result;
    }

    /// <summary>Speeltijd in minuten uit localconfig.vdf van het laatst gebruikte Steam-account.</summary>
    static Dictionary<int, int> Minutes(string? root)
    {
        var result = new Dictionary<int, int>();
        try
        {
            if (root == null) return result;
            var file = Directory.GetDirectories(Path.Combine(root, "userdata"))
                .Select(d => Path.Combine(d, "config", "localconfig.vdf")).Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (file == null) return result;
            foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(\\d{3,9})\"\\s*\\{(?:[^{}]|\\{[^{}]*\\})*?\"Playtime\"\\s*\"(\\d+)\""))
                if (int.TryParse(m.Groups[1].Value, out var id) && int.TryParse(m.Groups[2].Value, out var min))
                    result[id] = Math.Max(min, result.GetValueOrDefault(id));
        }
        catch { }
        return result;
    }
}

// =====================================================================
//  Welke game hoort bij een video? (hashtags in de beschrijving)
// =====================================================================

public static class Detect
{
    /// <summary>Hashtags die nooit een game zijn.</summary>
    static readonly HashSet<string> Generic = new()
    {
        "realcivilengineer", "rce", "engineering", "engineer", "civilengineering", "civilengineer", "gaming", "game", "games",
        "gameplay", "shorts", "short", "ad", "sponsored", "sponsor", "citybuilder", "indie", "indiegame", "indiegames",
        "simulator", "funny", "letsplay", "steam", "civildraft", "tcg", "livestream", "live", "stream", "architect",
    };

    public static string Norm(string s) => Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]", "");

    public static List<string> Tags(string description) =>
        Regex.Matches(description, @"#(\w+)").Select(m => Norm(m.Groups[1].Value))
            .Where(t => t.Length > 2 && !Generic.Contains(t)).Distinct().ToList();

    /// <summary>Zoekt de hashtag als losse woorden terug: "dirttown" wordt "Dirt Town".</summary>
    public static string? Spaced(string tag, string text)
    {
        text = Regex.Replace(text, @"#\w+|https?://\S+", " ");
        var words = Regex.Matches(text, @"[\p{L}\p{N}'’:&.\-]+").Select(m => m.Value).ToList();
        for (int i = 0; i < words.Count; i++)
        {
            var s = "";
            for (int j = i; j < words.Count && j < i + 10; j++)
            {
                s += Norm(words[j]);
                if (s == tag)
                {
                    var name = string.Join(' ', words.Skip(i).Take(j - i + 1)).Trim(':', '.', '-', '\'', '’', ' ');
                    return name == name.ToLowerInvariant() ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name) : name;
                }
                if (!tag.StartsWith(s, StringComparison.Ordinal)) break;
            }
        }
        return null;
    }
}

// =====================================================================
//  YouTube: alleen de openbare RSS-feeds, geen sleutel nodig
// =====================================================================

public static class Channel
{
    public const string Id = "UCeP4Yv3s4RvS0-6d9OInRMw";
    public const string Home = "https://www.youtube.com/@RealCivilEngineerGaming";

    static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    static readonly XNamespace Yt = "http://www.youtube.com/xml/schemas/2015";
    static readonly XNamespace Media = "http://search.yahoo.com/mrss/";

    public record Entry(Video Video, string Description);

    public static Task<List<Entry>> Latest() => Feed("channel_id=" + Id);
    public static Task<List<Entry>> Playlist(string id) => Feed("playlist_id=" + id);

    static async Task<List<Entry>> Feed(string query)
    {
        var xml = XDocument.Parse(await Web.Http.GetStringAsync("https://www.youtube.com/feeds/videos.xml?" + query));
        var list = new List<Entry>();
        foreach (var e in xml.Descendants(Atom + "entry"))
        {
            // in afspeellijsten kan een video van een ander kanaal staan
            if ((string?)e.Element(Yt + "channelId") != Id) continue;
            var group = e.Element(Media + "group");
            long.TryParse((string?)group?.Element(Media + "community")?.Element(Media + "statistics")?.Attribute("views"), out var views);
            DateTimeOffset.TryParse((string?)e.Element(Atom + "published"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date);
            list.Add(new(new Video
            {
                Id = (string?)e.Element(Yt + "videoId") ?? "",
                Title = (string?)e.Element(Atom + "title") ?? "",
                Date = date,
                Views = views,
            }, (string?)group?.Element(Media + "description") ?? ""));
        }
        return list;
    }

    public static string SearchUrl(string game) => Home + "/search?query=" + Uri.EscapeDataString(game);
}

// =====================================================================
//  Steam: zoeken, prijzen + covers, nieuws
// =====================================================================

public static class Steam
{
    static readonly string Country = Region();
    static readonly string Language = L.Language[..2] switch
    {
        "nl" => "dutch", "de" => "german", "fr" => "french", "es" => "spanish", "it" => "italian", "pt" => "portuguese",
        "pl" => "polish", "sv" => "swedish", "da" => "danish", "nb" => "norwegian", "fi" => "finnish", _ => "english",
    };

    static string Region()
    {
        // het land uit de Windows-instellingen; de taal (bijv. en-GB) zegt niets over de winkel
        var geo = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\International\Geo", "Name", null) as string;
        return geo is { Length: 2 } ? geo : RegionInfo.CurrentRegion.TwoLetterISORegionName;
    }

    /// <summary>Zoekt een game op naam; alleen een exacte naam telt, anders liever niets dan de verkeerde.</summary>
    public static async Task<(int id, string name)?> Find(string term, string tag)
    {
        var url = $"https://store.steampowered.com/api/storesearch/?l=english&cc={Country}&term={Uri.EscapeDataString(term)}";
        using var doc = JsonDocument.Parse(await Web.Http.GetStringAsync(url));
        if (!doc.RootElement.TryGetProperty("items", out var items)) return null;
        var hits = items.EnumerateArray().Select(i => (id: i.GetProperty("id").GetInt32(), name: i.Str("name") ?? "")).ToList();
        foreach (var test in new Func<string, bool>[] { n => n == tag, n => n == "the" + tag || "the" + n == tag })
            foreach (var h in hits)
                if (test(Detect.Norm(h.name))) return h;
        return null;
    }

    public static async Task<Dictionary<int, StoreInfo>> Details(IEnumerable<int> appIds)
    {
        var result = new Dictionary<int, StoreInfo>();
        foreach (var chunk in appIds.Distinct().Chunk(50))
        {
            var input = JsonSerializer.Serialize(new
            {
                ids = chunk.Select(a => new { appid = a }),
                context = new { language = Language, country_code = Country },
                data_request = new { include_assets = true, include_basic_info = true, include_release = true },
            });
            using var doc = JsonDocument.Parse(await Web.Http.GetStringAsync(
                "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(input)));
            if (!doc.RootElement.GetProperty("response").TryGetProperty("store_items", out var items)) continue;
            foreach (var i in items.EnumerateArray())
            {
                if (!i.TryGetProperty("appid", out var id)) continue;
                var s = new StoreInfo { Free = i.Bool("is_free"), Soon = i.Bool("is_coming_soon") };
                if (i.TryGetProperty("release", out var rel)) s.Soon |= rel.Bool("is_coming_soon");
                if (i.TryGetProperty("basic_info", out var bi))
                    s.Description = Regex.Replace(WebUtility.HtmlDecode(bi.Str("short_description") ?? ""), @"\s+", " ").Trim();
                if (i.TryGetProperty("best_purchase_option", out var p))
                {
                    s.Price = p.Str("formatted_final_price") ?? "";
                    s.OldPrice = p.Str("formatted_original_price") ?? "";
                    if (p.TryGetProperty("discount_pct", out var d)) s.Discount = d.GetInt32();
                }
                if (i.TryGetProperty("assets", out var a) && a.Str("asset_url_format") is { } fmt)
                {
                    string? Asset(params string[] names) => names.Select(n => a.Str(n)).FirstOrDefault(v => v != null) is { } file
                        ? "https://shared.fastly.steamstatic.com/store_item_assets/" + fmt.Replace("${FILENAME}", file) : null;
                    s.Cover = Asset("library_capsule_2x", "library_capsule");
                    s.Hero = Asset("library_hero", "main_capsule", "header");
                }
                result[id.GetInt32()] = s;
            }
        }
        return result;
    }

    public static async Task<List<NewsItem>> News(Game g, int count)
    {
        var url = $"https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid={g.AppId}&count={count}&maxlength=500&feeds=steam_community_announcements&format=json";
        using var doc = JsonDocument.Parse(await Web.Http.GetStringAsync(url));
        if (!doc.RootElement.TryGetProperty("appnews", out var an) || !an.TryGetProperty("newsitems", out var items)) return new();
        return items.EnumerateArray().Select(i => new NewsItem
        {
            Title = WebUtility.HtmlDecode(i.Str("title") ?? ""),
            Url = i.Str("url") ?? "",
            Date = DateTimeOffset.FromUnixTimeSeconds(i.GetProperty("date").GetInt64()),
            Summary = Clean(i.Str("contents") ?? ""),
            GameKey = g.Key,
        }).ToList();
    }

    static string Clean(string s)
    {
        s = Regex.Replace(s, @"\{STEAM_CLAN_[A-Z_]+\}\S*|https?://\S+", " ");
        s = Regex.Replace(s, @"\[/?[a-zA-Z0-9*]+[^\]]*\]|<[^>]+>", " ");
        s = Regex.Replace(WebUtility.HtmlDecode(s), @"\s+", " ").Replace(@"\[", "[").Trim();
        return s.Length > 260 ? s[..260].TrimEnd() + "…" : s;
    }
}

static class JsonExt
{
    public static string? Str(this JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static bool Bool(this JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
}
