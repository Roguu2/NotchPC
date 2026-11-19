using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotchPC.App.Infrastructure;
using NotchPC.Core.Games;
using NotchPC.Core.Localization;

namespace NotchPC.App.Games;

/// <summary>One game in the tab: its cover (Steam) or exe icon, name and how long it was played this week.</summary>
internal sealed class GameTile : ObservableObject
{
    private ImageSource? _cover;
    private ImageSource? _icon;
    private string _subtitle = "";

    public GameTile(InstalledGame game) => Game = game;

    public InstalledGame Game { get; private set; }

    public string Name => Game.Name;

    public string Subtitle
    {
        get => _subtitle;
        set => Set(ref _subtitle, value);
    }

    public ImageSource? Cover
    {
        get => _cover;
        set
        {
            _cover = value;
            Raise(nameof(Cover));
            Raise(nameof(ShowIcon));
        }
    }

    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Raise(nameof(Icon));
            Raise(nameof(ShowIcon));
        }
    }

    public bool ShowIcon => _cover is null && _icon is not null;

    public bool ImageRequested { get; set; }

    public void Replace(InstalledGame game) => Game = game;
}

/// <summary>
/// The games desktop widget: installed games (Steam, Epic, GOG) to start with one click, most recently played first, play
/// time this week and the last session (time, average and low FPS).
/// </summary>
internal sealed class GamesViewModel : NotchPC.App.Widgets.WidgetViewModel
{
    private readonly GameLibraryService _library;
    private readonly GameHistoryStore _history;
    private readonly Dictionary<string, GameTile> _tiles = [];
    private bool _loading;

    public GamesViewModel(GameLibraryService library, GameHistoryStore history)
    {
        _library = library;
        _history = history;
        _history.Changed += OnHistoryChanged;
        RefreshTexts();
        _ = RefreshAsync();
    }

    public ObservableCollection<GameTile> Games { get; } = [];

    public string WeekText { get; private set; } = "";

    public string LastTitle { get; private set; } = "";

    public string LastDetail { get; private set; } = "";

    public bool HasLast { get; private set; }

    public bool IsLoading
    {
        get => _loading;
        private set
        {
            Set(ref _loading, value);
            Raise(nameof(IsEmpty));
        }
    }

    public bool IsEmpty => !_loading && Games.Count == 0;

    /// <summary>The tab opened: re-read the libraries (cached for a moment) and update the list.</summary>
    public async Task RefreshAsync(bool fresh = false)
    {
        IsLoading = Games.Count == 0;
        var games = await _library.GetAsync(fresh).ConfigureAwait(true);
        IsLoading = false;

        var history = _history.Sessions;
        var ordered = games
            .Select(g => (Game: g, Last: Max(g.LastPlayed, GameSessions.LastPlayed(history, g.Name))))
            .OrderByDescending(x => x.Last ?? DateTimeOffset.MinValue)
            .ThenBy(x => x.Game.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Game)
            .ToList();

        var keys = ordered.Select(Key).ToList();
        if (!keys.SequenceEqual(Games.Select(t => Key(t.Game))))
        {
            Games.Clear();
            foreach (var g in ordered)
            {
                if (!_tiles.TryGetValue(Key(g), out var tile))
                {
                    _tiles[Key(g)] = tile = new GameTile(g);
                }
                else
                {
                    tile.Replace(g);
                }

                Games.Add(tile);
            }
        }

        Raise(nameof(IsEmpty));
        RefreshTexts();
        foreach (var tile in Games.Where(t => !t.ImageRequested))
        {
            tile.ImageRequested = true;
            _ = LoadImageAsync(tile);
        }
    }

    public static void Launch(GameTile tile)
    {
        var g = tile.Game;
        try
        {
            Process.Start(new ProcessStartInfo(g.Launch, g.LaunchArgs ?? "")
            {
                UseShellExecute = true,
                WorkingDirectory = g.WorkingDir ?? "",
            })?.Dispose();
            AppLog.Info($"Starting game {g.Name} ({g.Source})");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            AppLog.Error($"Starting {g.Name} failed", ex);
        }
    }

    public override void Dispose()
    {
        _history.Changed -= OnHistoryChanged;
        base.Dispose();
    }

    protected override void OnScreenChanged(bool onScreen)
    {
        if (onScreen)
        {
            _ = RefreshAsync(); // new installs, play time
        }
    }

    protected override void OnCulture() => RefreshTexts();

    private void OnHistoryChanged(object? sender, EventArgs e) => RefreshTexts();

    private static string Key(InstalledGame g) => g.Source + ":" + g.Id;

    private static DateTimeOffset? Max(DateTimeOffset? a, DateTimeOffset? b) =>
        a is null ? b : b is null ? a : a > b ? a : b;

    /// <summary>"avg 87 FPS · low 61", or null without readings.</summary>
    private static string? FpsText(GameSession s)
    {
        var culture = Loc.Culture;
        return GameSessions.Fps(s.AvgFps, culture) is { } avg
            ? Loc.Format("Games.Fps", avg, GameSessions.Fps(s.LowFps, culture) ?? "—")
            : null;
    }

    private static async Task LoadImageAsync(GameTile tile)
    {
        if (tile.Game.Image is not { } path)
        {
            return;
        }

        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            tile.Icon = await ShellImageLoader.LoadAsync(path, 128, iconOnly: true).ConfigureAwait(true);
            return;
        }

        var (image, small) = await Task.Run(() => LoadPicture(path)).ConfigureAwait(true);
        if (small)
        {
            tile.Icon = image;
        }
        else
        {
            tile.Cover = image;
        }
    }

    /// <summary>A cover (decoded small enough for the tile) or, for tiny pictures, an icon.</summary>
    private static (ImageSource? Image, bool Small) LoadPicture(string path)
    {
        try
        {
            // An .ico holds several sizes: take the biggest (sharp icon and a smooth blurred backdrop).
            var frame = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames
                .OrderByDescending(f => f.PixelWidth).First();
            if (frame.PixelWidth <= 64 || path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            {
                frame.Freeze();
                return (frame, true);
            }

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = 300;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return (image, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            return (null, false);
        }
    }

    private void RefreshTexts()
    {
        var history = _history.Sessions;
        var now = DateTimeOffset.Now;
        var weekStart = GameSessions.WeekStart(now);
        var week = GameSessions.MinutesSince(history, weekStart);
        WeekText = week >= 1 ? Loc.Format("Games.Week", GameSessions.Duration(week)) : Loc.Get("Games.Week.None");

        if (history.Count > 0)
        {
            var last = history[^1];
            var when = last.Start.Date == now.Date ? last.Start.ToString("t", Loc.Culture) : last.Start.ToString("d MMM", Loc.Culture);
            LastTitle = $"{last.Game} · {when}";
            LastDetail = FpsText(last) is { } fps ? $"{GameSessions.Duration(last.Minutes)} · {fps}" : GameSessions.Duration(last.Minutes);
            HasLast = true;
        }

        foreach (var tile in Games)
        {
            var minutes = GameSessions.MinutesSince(history, weekStart, tile.Name);
            tile.Subtitle = minutes >= 1 ? Loc.Format("Games.Game.Week", GameSessions.Duration(minutes)) : GameSources.DisplayName(tile.Game.Source);
        }

        Raise(nameof(WeekText));
        Raise(nameof(LastTitle));
        Raise(nameof(LastDetail));
        Raise(nameof(HasLast));
    }
}

/// <summary>Text of the notch flash after a game: "Cyberpunk 2077 · 2 h 14 min · 87 FPS".</summary>
internal static class GameSessionText
{
    public static string Flash(GameSession s) =>
        GameSessions.Fps(s.AvgFps, Loc.Culture) is { } fps
            ? Loc.Format("Games.Flash.Fps", s.Game, GameSessions.Duration(s.Minutes), fps)
            : Loc.Format("Games.Flash", s.Game, GameSessions.Duration(s.Minutes));
}
