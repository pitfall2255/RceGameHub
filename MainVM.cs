using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;

namespace RceGameHub;

public class MainVM : Observable
{
    readonly AppState _state = StateStore.Load();
    readonly DateTimeOffset? _previousVisit;
    Library.Found _library = new(new(), new(), new());

    public ObservableCollection<Game> Games { get; } = new();
    public ObservableCollection<Video> Videos { get; } = new();
    public ObservableCollection<NewsItem> News { get; } = new();
    public ICollectionView GamesView { get; }
    public ICollectionView VideosView { get; }
    public ICollectionView NewsView { get; }

    public List<Link> Links { get; } = new()
    {
        new("YouTube", L.T("LinkYouTube"), Channel.Home),
        new("Stream Archive", L.T("LinkArchive"), "https://www.youtube.com/channel/UClktduM8LupB3Jep7l0nlLA"),
        new("Paddy", L.T("LinkPaddy"), "https://www.youtube.com/channel/UCcGn_Cyb-0-jI1xI_nrq7iA"),
        new("Twitch", L.T("LinkTwitch"), "https://www.twitch.tv/realcivilengineer"),
        new("Discord", L.T("LinkDiscord"), "https://discord.gg/realcivilengineer"),
        new("Reddit", L.T("LinkReddit"), "https://www.reddit.com/r/realcivilengineer/"),
        new("Patreon", L.T("LinkPatreon"), "https://www.patreon.com/Realcivilengineer"),
        new("Merch", L.T("LinkMerch"), "https://realcivilengineer.com"),
        new("Civil Draft", L.T("LinkDraft"), "https://creocards.com/civildraft"),
    };

    public MainVM()
    {
        _previousVisit = _state.LastVisit;
        GamesView = CollectionViewSource.GetDefaultView(Games);
        GamesView.Filter = o => o is Game g && ShowGame(g);
        VideosView = CollectionViewSource.GetDefaultView(Videos);
        VideosView.Filter = o => o is Video v && Contains(v.Title, v.GameName);
        NewsView = CollectionViewSource.GetDefaultView(News);
        NewsView.Filter = o => o is NewsItem n && Contains(n.Title, n.Game?.Name);
        Sort = "recent";
    }

    // ------------------------------------------------------------ weergave

    string _tab = "games", _filter = "all", _sort = "", _search = "", _status = "";
    bool _busy, _newsBusy;
    Game? _selected;

    public string Tab
    {
        get => _tab;
        set
        {
            if (!Set(ref _tab, value)) return;
            Raise(nameof(IsGames)); Raise(nameof(IsVideos)); Raise(nameof(IsNews)); Raise(nameof(IsLinks)); Raise(nameof(CanSearch));
            RaiseEmpty();
            if (value == "news") _ = LoadNewsAsync(false);
        }
    }
    public bool IsGames { get => Tab == "games"; set { if (value) Tab = "games"; } }
    public bool IsVideos { get => Tab == "videos"; set { if (value) Tab = "videos"; } }
    public bool IsNews { get => Tab == "news"; set { if (value) Tab = "news"; } }
    public bool IsLinks { get => Tab == "links"; set { if (value) Tab = "links"; } }
    public bool CanSearch => Tab != "links";

    public string Filter { get => _filter; set { if (Set(ref _filter, value)) RefreshGames(); } }

    public string Sort
    {
        get => _sort;
        set
        {
            if (!Set(ref _sort, value)) return;
            using (GamesView.DeferRefresh())
            {
                GamesView.SortDescriptions.Clear();
                if (value == "recent") GamesView.SortDescriptions.Add(new(nameof(Game.LastVideo), ListSortDirection.Descending));
                if (value == "played") GamesView.SortDescriptions.Add(new(nameof(Game.Minutes), ListSortDirection.Descending));
                GamesView.SortDescriptions.Add(new(nameof(Game.Name), ListSortDirection.Ascending));
            }
        }
    }

    public string Search
    {
        get => _search;
        set { if (Set(ref _search, value)) { VideosView.Refresh(); NewsView.Refresh(); RefreshGames(); } }
    }

    public Game? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            Raise(nameof(HasSelected));
            if (value != null) _ = LoadHeroAsync(value);
        }
    }
    public bool HasSelected => Selected != null;
    public string Status { get => _status; set => Set(ref _status, value); }
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) Raise(nameof(NotBusy)); } }
    public bool NotBusy => !Busy;
    public int NewCount => Videos.Count(v => v.IsNew);
    public bool HasNew => NewCount > 0;
    public bool HasHidden => Games.Any(g => g.Hidden);
    public bool NothingFound =>
        (IsGames && GamesView.IsEmpty) || (IsVideos && VideosView.IsEmpty) || (IsNews && NewsView.IsEmpty && !_newsBusy);

    public bool NewsLoading => IsNews && _newsBusy && News.Count == 0;

    bool Contains(params string?[] texts) =>
        Search.Trim().Length == 0 || texts.Any(t => t?.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);

    bool ShowGame(Game g)
    {
        if (!Contains(g.Name)) return false;
        if (Filter == "hidden") return g.Hidden;
        return !g.Hidden && Filter switch
        {
            "installed" => g.Installed,
            "favorites" => g.Favorite,
            "sale" => g.OnSale,
            _ => true,
        };
    }

    void RefreshGames()
    {
        GamesView.Refresh();
        // verbergt het filter de gekozen game, toon dan de eerste die wel zichtbaar is
        if (Selected == null || !GamesView.Contains(Selected)) Selected = GamesView.Cast<Game>().FirstOrDefault();
        RaiseEmpty();
    }
    void RaiseEmpty() { Raise(nameof(NothingFound)); Raise(nameof(NewsLoading)); }

    // ------------------------------------------------------------ laden

    public async Task StartAsync()
    {
        foreach (var g in StateStore.Builtin()) Games.Add(g);
        // een game die inmiddels in de vaste lijst staat, hoeft niet dubbel
        _state.Discovered.RemoveAll(d => Games.Any(g => g.Matches(d.Key) || (g.AppId != null && g.AppId == d.AppId)));
        foreach (var g in _state.Discovered) Games.Add(g);
        _library = await Task.Run(Library.Scan);
        Rebuild();
        Selected = GamesView.Cast<Game>().FirstOrDefault(g => g.Installed) ?? GamesView.Cast<Game>().FirstOrDefault();
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        if (Busy) return;
        Busy = true;
        Status = L.T("Loading");
        var failed = new List<string>();
        try
        {
            _library = await Task.Run(Library.Scan);

            try { await MergeAsync(await Channel.Latest(), null); }
            catch (Exception e) { failed.Add("YouTube"); StateStore.Log("YouTube-feed: " + e.Message); }

            if (_state.PlaylistsUpdated < DateTime.Now.AddDays(-1))
            {
                var ok = true;
                foreach (var g in Games.Where(g => g.Playlist != null).ToList())
                {
                    try { await MergeAsync(await Channel.Playlist(g.Playlist!), g); }
                    catch (Exception e) { ok = false; StateStore.Log($"afspeellijst {g.Name}: {e.Message}"); }
                }
                if (ok) _state.PlaylistsUpdated = DateTime.Now;
            }

            try
            {
                foreach (var (id, info) in await Steam.Details(Games.Where(g => g.AppId != null).Select(g => g.AppId!.Value)))
                    _state.Store[id] = info;
            }
            catch (Exception e) { failed.Add("Steam"); StateStore.Log("Steam-gegevens: " + e.Message); }

            Rebuild();
            // alleen na een gelukte feed, anders raken nieuwe video's ongemerkt hun markering kwijt
            if (!failed.Contains("YouTube")) _state.LastVisit = DateTimeOffset.Now;
            StateStore.Save(_state);
            Status = failed.Count > 0 ? L.F("Offline", string.Join(", ", failed)) : L.F("Updated", DateTime.Now.ToString("HH:mm"));
        }
        finally { Busy = false; RaiseEmpty(); }
        await LoadImagesAsync();
    }

    /// <summary>Voegt video's toe en koppelt ze aan een game; onbekende games komen automatisch in de lijst.</summary>
    async Task MergeAsync(List<Channel.Entry> entries, Game? owner)
    {
        foreach (var (video, description) in entries)
        {
            if (video.Id.Length == 0) continue;
            var known = _state.Videos.FirstOrDefault(v => v.Id == video.Id);
            if (known == null) _state.Videos.Add(known = video);
            else { known.Title = video.Title; known.Views = video.Views; }

            if (owner != null) { known.GameKey = owner.Key; continue; }
            var current = Games.FirstOrDefault(g => known.GameKey != null && g.Matches(known.GameKey));
            var retry = current is { AppId: null, Builtin: false } && !(current.Searched > DateTime.Now.AddDays(-3));
            if (current != null && !retry) continue;
            try { known.GameKey = (await ResolveAsync(video.Title, description))?.Key ?? known.GameKey; }
            catch (Exception e) { StateStore.Log($"game zoeken bij '{video.Title}': {e.Message}"); }
        }
    }

    async Task<Game?> ResolveAsync(string title, string description)
    {
        var tags = Detect.Tags(description);
        Game? ByTag(string t) => Games.FirstOrDefault(g => g.Matches(t));

        if (tags.Select(ByTag).FirstOrDefault(g => g != null && (g.Builtin || g.AppId != null)) is { } hit) return hit;

        Game? fallback = null;
        foreach (var tag in tags)
        {
            var spaced = Detect.Spaced(tag, title + "\n" + description);
            var found = await Steam.Find(spaced ?? tag, tag);
            var existing = ByTag(tag);
            if (found is { } f)
            {
                if (Games.FirstOrDefault(g => g.AppId == f.id) is { } same)
                {
                    if (!same.Matches(tag)) same.Aliases.Add(tag);
                    return same;
                }
                if (existing != null)
                {
                    existing.AppId = f.id; existing.Name = f.name; existing.Searched = null;
                    return existing;
                }
                return Add(new Game { Key = tag, Name = f.name, AppId = f.id });
            }
            if (existing != null) { existing.Searched = DateTime.Now; fallback ??= existing; }
            // niet op Steam: alleen opnemen als de naam ook echt in de tekst staat
            else if (spaced != null) fallback ??= new Game { Key = tag, Name = spaced, Searched = DateTime.Now };
        }
        return fallback == null || Games.Contains(fallback) ? fallback : Add(fallback);
    }

    Game Add(Game g)
    {
        _state.Discovered.Add(g);
        Games.Add(g);
        return g;
    }

    /// <summary>Koppelt installatie, winkelgegevens en video's opnieuw aan de games.</summary>
    void Rebuild()
    {
        var keep = Selected;
        var videos = _state.Videos.OrderByDescending(v => v.Date).ToList();
        foreach (var v in videos)
        {
            v.Game = v.GameKey == null ? null : Games.FirstOrDefault(g => g.Matches(v.GameKey));
            v.IsNew = _previousVisit != null && v.Date > _previousVisit;
        }
        foreach (var g in Games)
        {
            g.Favorite = _state.Favorites.Contains(g.Key);
            g.Hidden = _state.Hidden.Contains(g.Key);
            g.Store = g.AppId is { } id ? _state.Store.GetValueOrDefault(id) : null;
            g.LaunchUri = g.AppId is { } a && _library.Steam.TryGetValue(a, out var s) ? s : _library.Epic.GetValueOrDefault(Detect.Norm(g.Name));
            g.Minutes = g.AppId is { } m ? _library.Minutes.GetValueOrDefault(m) : 0;
            g.Videos = videos.Where(v => v.Game == g).ToList();
            g.LastVideo = g.Videos.FirstOrDefault()?.Date;
            g.RaiseAll();
        }
        if (!Videos.SequenceEqual(videos))
        {
            Videos.Clear();
            foreach (var v in videos) Videos.Add(v);
        }
        else foreach (var v in videos) v.RaiseAll();
        ShowNews();
        GamesView.Refresh();
        if (keep != null) Selected = keep;
        Raise(nameof(NewCount)); Raise(nameof(HasNew)); Raise(nameof(HasHidden));
        RaiseEmpty();
    }

    async Task LoadImagesAsync()
    {
        var work = new List<Task>();
        foreach (var g in Games.Where(g => g.Cover == null && g.Store?.Cover != null)) work.Add(LoadCoverAsync(g));
        foreach (var v in Videos.Where(v => v.Thumb == null)) work.Add(LoadThumbAsync(v));
        if (Selected != null) work.Add(LoadHeroAsync(Selected));
        await Task.WhenAll(work);
    }

    static async Task LoadCoverAsync(Game g) => g.Cover = await Images.Get(g.Store?.Cover, 360);
    static async Task LoadThumbAsync(Video v) => v.Thumb = await Images.Get(v.ThumbUrl, 320);
    static async Task LoadHeroAsync(Game g) => g.Hero ??= await Images.Get(g.Store?.Hero, 900);

    // ------------------------------------------------------------ nieuws

    async Task LoadNewsAsync(bool force)
    {
        if (_newsBusy || (!force && _state.NewsUpdated > DateTime.Now.AddHours(-1))) return;
        _newsBusy = true;
        RaiseEmpty();
        try
        {
            var gate = new SemaphoreSlim(4);
            var failures = 0;
            var results = await Task.WhenAll(Games.Where(g => g.AppId != null && !g.Hidden).Select(async g =>
            {
                await gate.WaitAsync();
                try { return await Steam.News(g, g.Installed || g.Favorite ? 5 : 2); }
                catch (Exception e) { failures++; StateStore.Log($"nieuws {g.Name}: {e.Message}"); return new(); }
                finally { gate.Release(); }
            }));
            var items = results.SelectMany(r => r).OrderByDescending(n => n.Date).ToList();
            if (items.Count == 0) return;
            _state.News = items;
            if (failures == 0) _state.NewsUpdated = DateTime.Now;
            StateStore.Save(_state);
            ShowNews();
        }
        finally { _newsBusy = false; RaiseEmpty(); }
    }

    void ShowNews()
    {
        News.Clear();
        foreach (var n in _state.News)
        {
            n.Game = Games.FirstOrDefault(g => g.Matches(n.GameKey));
            if (n.Game is { Hidden: false }) News.Add(n);
        }
    }

    public async Task ForceRefreshAsync()
    {
        await RefreshAsync();
        if (IsNews) await LoadNewsAsync(true);
    }

    // ------------------------------------------------------------ acties

    public void Primary(Game g)
    {
        if (g.LaunchUri != null) { Web.Shell(g.LaunchUri); Status = L.F("Starting", g.Name); }
        else if (g.AppId != null && g.Owned) Web.Shell($"steam://install/{g.AppId}");
        else if (g.AppId != null) StorePage(g);
        else Web.Open(g.Url);
    }

    public static void StorePage(Game g) => Web.Open($"https://store.steampowered.com/app/{g.AppId}");

    public static void WatchAll(Game g) =>
        Web.Open(g.Playlist != null ? "https://www.youtube.com/playlist?list=" + g.Playlist : Channel.SearchUrl(g.Name));

    public void ToggleFavorite(Game g)
    {
        g.Favorite = !g.Favorite;
        if (g.Favorite) _state.Favorites.Add(g.Key); else _state.Favorites.Remove(g.Key);
        StateStore.Save(_state);
        if (Filter == "favorites") RefreshGames();
    }

    public void ToggleHidden(Game g)
    {
        g.Hidden = !g.Hidden;
        if (g.Hidden) _state.Hidden.Add(g.Key); else _state.Hidden.Remove(g.Key);
        StateStore.Save(_state);
        Raise(nameof(HasHidden));
        if (!HasHidden && Filter == "hidden") Filter = "all"; else RefreshGames();
        ShowNews();
    }

    public void ShowInGames(Game g)
    {
        Search = "";
        Filter = g.Hidden ? "hidden" : "all";
        Tab = "games";
        Selected = g;
    }
}
