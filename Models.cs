using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace RceGameHub;

public class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));

    /// <summary>Alles opnieuw laten lezen (na nieuwe winkel- of scangegevens).</summary>
    public void RaiseAll() => PropertyChanged?.Invoke(this, new(""));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

/// <summary>Winkelgegevens van Steam; wordt bewaard zodat de app ook zonder internet iets toont.</summary>
public class StoreInfo
{
    public string Price { get; set; } = "";
    public string OldPrice { get; set; } = "";
    public int Discount { get; set; }
    public bool Free { get; set; }
    public bool Soon { get; set; }
    public string Description { get; set; } = "";
    public string? Cover { get; set; }
    public string? Hero { get; set; }
}

public class Game : Observable
{
    // ---- vast (games.json of state.json)
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int? AppId { get; set; }
    public string? Playlist { get; set; }
    public string? Url { get; set; }
    public List<string> Aliases { get; set; } = new();
    /// <summary>Laatste keer dat de app deze game op Steam zocht zonder hem te vinden.</summary>
    public DateTime? Searched { get; set; }

    // ---- tijdens het draaien
    [JsonIgnore] public bool Builtin { get; set; }
    [JsonIgnore] public StoreInfo? Store { get; set; }
    [JsonIgnore] public string? LaunchUri { get; set; }
    [JsonIgnore] public int Minutes { get; set; }
    [JsonIgnore] public DateTimeOffset? LastVideo { get; set; }
    [JsonIgnore] public List<Video> Videos { get; set; } = new();

    bool _favorite, _hidden;
    [JsonIgnore] public bool Favorite { get => _favorite; set => Set(ref _favorite, value); }
    [JsonIgnore] public bool Hidden { get => _hidden; set { if (Set(ref _hidden, value)) Raise(nameof(HideText)); } }

    ImageSource? _cover, _hero;
    [JsonIgnore] public ImageSource? Cover { get => _cover; set { if (Set(ref _cover, value)) Raise(nameof(HasCover)); } }
    [JsonIgnore] public ImageSource? Hero { get => _hero; set => Set(ref _hero, value); }
    [JsonIgnore] public bool HasCover => Cover != null;

    [JsonIgnore] public bool Installed => LaunchUri != null;
    [JsonIgnore] public bool Owned => Installed || Minutes > 0;
    [JsonIgnore] public bool OnSale => !Installed && Store is { Discount: > 0 };
    [JsonIgnore] public string DiscountText => OnSale ? $"-{Store!.Discount}%" : "";
    [JsonIgnore] public bool HasOldPrice => OnSale && Store!.OldPrice.Length > 0;
    [JsonIgnore] public string OldPrice => Store?.OldPrice ?? "";
    [JsonIgnore] public string StatusText =>
        Installed ? L.T("Installed")
        : AppId == null ? L.T("NotOnSteam")
        : Store == null ? ""
        : Store.Free ? L.T("Free")
        : Store.Price.Length > 0 ? Store.Price
        : Store.Soon ? L.T("ComingSoon") : "";
    [JsonIgnore] public bool HasStatus => StatusText.Length > 0;
    [JsonIgnore] public string Description => Store?.Description ?? "";
    [JsonIgnore] public string PlaytimeText => Minutes <= 0 ? "" : Minutes < 60 ? L.F("PlayedMin", Minutes) : L.F("PlayedHours", Minutes / 60);
    [JsonIgnore] public bool HasPlaytime => Minutes > 0;
    [JsonIgnore] public string LastVideoText => LastVideo is { } d ? L.F("LastVideo", d.ToLocalTime().ToString("d MMM yyyy", L.Culture)) : "";
    [JsonIgnore] public bool HasLastVideo => LastVideo != null;
    [JsonIgnore] public bool HasVideos => Videos.Count > 0;
    [JsonIgnore] public List<Video> TopVideos => Videos.Take(8).ToList();

    [JsonIgnore] public string PrimaryText =>
        Installed ? L.T("Play") : Owned && AppId != null ? L.T("Install") : AppId != null ? L.T("ViewOnSteam") : L.T("Website");
    [JsonIgnore] public bool HasPrimary => AppId != null || Installed || Url != null;
    [JsonIgnore] public bool HasSteamPage => AppId != null && Owned;
    [JsonIgnore] public string HideText => L.T(Hidden ? "Unhide" : "Hide");

    public bool Matches(string tag) => Key == tag || Aliases.Contains(tag);
    public override string ToString() => Name;
}

public class Video : Observable
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset Date { get; set; }
    public long Views { get; set; }
    public string? GameKey { get; set; }

    [JsonIgnore] public string Url => "https://www.youtube.com/watch?v=" + Id;
    [JsonIgnore] public string ThumbUrl => $"https://i.ytimg.com/vi/{Id}/mqdefault.jpg";
    [JsonIgnore] public Game? Game { get; set; }
    [JsonIgnore] public string GameName => Game?.Name ?? "";
    [JsonIgnore] public bool HasGame => Game != null;
    [JsonIgnore] public bool IsNew { get; set; }
    [JsonIgnore] public string Meta
    {
        get
        {
            var d = Date.ToLocalTime().ToString("d MMM yyyy", L.Culture);
            return Views > 0 ? $"{d}  ·  {L.F("Views", Views.ToString("N0", L.Culture))}" : d;
        }
    }

    ImageSource? _thumb;
    [JsonIgnore] public ImageSource? Thumb { get => _thumb; set => Set(ref _thumb, value); }
    public override string ToString() => Title;
}

public class NewsItem : Observable
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string Summary { get; set; } = "";
    public string GameKey { get; set; } = "";
    public DateTimeOffset Date { get; set; }

    [JsonIgnore] public Game? Game { get; set; }
    [JsonIgnore] public string Meta => $"{Game?.Name}  ·  {Date.ToLocalTime().ToString("d MMM yyyy", L.Culture)}";
    public override string ToString() => Title;
}

public record Link(string Name, string Description, string Url)
{
    public override string ToString() => Name;
}
