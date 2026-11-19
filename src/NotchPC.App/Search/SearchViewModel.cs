using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.Http;
using System.Windows.Media;
using NotchPC.App.Infrastructure;
using NotchPC.Core.Localization;
using NotchPC.Core.Search;
using NotchPC.Core.Web;

namespace NotchPC.App.Search;

internal enum SearchKind
{
    Calculation,
    Currency,
    App,
    Web,
}

/// <summary>One result row.</summary>
internal sealed class SearchResult : ObservableObject
{
    private ImageSource? _icon;
    private bool _selected;

    public required SearchKind Kind { get; init; }

    public required string Title { get; init; }

    public string Subtitle { get; init; } = "";

    public string Glyph { get; init; } = "";

    /// <summary>The value copied (calculation, currency) or the app's parsing name / the search text.</summary>
    public string Value { get; init; } = "";

    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Raise(nameof(Icon));
            Raise(nameof(HasIcon));
        }
    }

    public bool HasIcon => _icon is not null;

    public bool IsSelected
    {
        get => _selected;
        set => Set(ref _selected, value);
    }
}

/// <summary>
/// The search tab: a calculator, currency conversion (NBP rates), apps from the Start menu (all of them, also Store
/// apps) and a web search, as you type. Enter runs the selected result: copies a result, starts an app, searches.
/// </summary>
internal sealed class SearchViewModel : ObservableObject
{
    private static readonly TimeSpan RatesFor = TimeSpan.FromHours(6);

    private readonly HttpClient _http;
    private readonly Action<string> _openWeb;
    private readonly Action _done;
    private IReadOnlyList<AppEntry> _apps = [];
    private DateTime _appsLoaded;
    private IReadOnlyDictionary<string, double>? _rates;
    private DateTime _ratesLoaded;
    private string _query = "";
    private int _selected;
    private int _version;

    public SearchViewModel(HttpClient http, Action<string> openWeb, Action done)
    {
        _http = http;
        _openWeb = openWeb;
        _done = done;
    }

    public ObservableCollection<SearchResult> Results { get; } = [];

    public bool IsEmpty => _query.Trim().Length == 0;

    public string Query
    {
        get => _query;
        set
        {
            if (value == _query)
            {
                return;
            }

            _query = value ?? "";
            Raise(nameof(Query));
            Raise(nameof(IsEmpty));
            _ = UpdateAsync();
        }
    }

    /// <summary>The tab opened: refresh the app list now and then (new installs).</summary>
    public async Task WarmUpAsync()
    {
        if (DateTime.UtcNow - _appsLoaded > TimeSpan.FromMinutes(10))
        {
            _appsLoaded = DateTime.UtcNow;
            _apps = await AppIndex.LoadAsync().ConfigureAwait(true);
        }
    }

    public void Move(int delta)
    {
        if (Results.Count == 0)
        {
            return;
        }

        Select(Math.Clamp(_selected + delta, 0, Results.Count - 1));
    }

    public void Run(SearchResult? result = null)
    {
        result ??= _selected < Results.Count ? Results[_selected] : null;
        if (result is null)
        {
            return;
        }

        switch (result.Kind)
        {
            case SearchKind.Calculation or SearchKind.Currency:
                try
                {
                    System.Windows.Clipboard.SetText(result.Value);
                }
                catch (System.Runtime.InteropServices.COMException)
                {
                }

                break;
            case SearchKind.App:
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + result.Value) { UseShellExecute = true })?.Dispose();
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    AppLog.Error("Starting an app from search failed", ex);
                }

                break;
            case SearchKind.Web:
                _openWeb(result.Value);
                break;
        }

        Query = "";
        _done();
    }

    /// <summary>Esc on an empty box: close the notch.</summary>
    public void Close() => _done();

    private void Select(int index)
    {
        for (var i = 0; i < Results.Count; i++)
        {
            Results[i].IsSelected = i == index;
        }

        _selected = index;
    }

    private async Task UpdateAsync()
    {
        var version = ++_version;
        var q = _query.Trim();
        var list = new List<SearchResult>();
        if (q.Length > 0)
        {
            var culture = Loc.Culture;
            if (Calculator.TryEvaluate(q, out var value))
            {
                var text = Calculator.Format(value, culture);
                list.Add(new SearchResult { Kind = SearchKind.Calculation, Title = "= " + text, Subtitle = Loc.Get("Search.Copy"), Glyph = "", Value = text });
            }

            if (Currency.TryParse(q, out var cq))
            {
                var rates = await RatesAsync().ConfigureAwait(true);
                if (version != _version)
                {
                    return;
                }

                if (rates is not null && Currency.Convert(cq, rates) is { } converted)
                {
                    var text = converted.ToString("#,0.00", culture);
                    list.Add(new SearchResult
                    {
                        Kind = SearchKind.Currency,
                        Title = $"{cq.Amount.ToString("#,0.##", culture)} {cq.From} = {text} {cq.To}",
                        Subtitle = Loc.Get("Search.Currency.Source"),
                        Glyph = "",
                        Value = text,
                    });
                }
            }

            foreach (var app in _apps
                         .Select(a => (App: a, Score: AppSearch.Score(a.Name, q)))
                         .Where(x => x.Score > 0)
                         .OrderByDescending(x => x.Score)
                         .ThenBy(x => x.App.Name.Length)
                         .Take(6))
            {
                list.Add(new SearchResult { Kind = SearchKind.App, Title = app.App.Name, Subtitle = Loc.Get("Search.App"), Glyph = "", Value = app.App.Id });
            }

            list.Add(new SearchResult
            {
                Kind = SearchKind.Web,
                Title = Loc.Format("Search.Web", q),
                Subtitle = WebAddress.Resolve(q)?.Host ?? "",
                Glyph = "",
                Value = q,
            });
        }

        if (version != _version)
        {
            return;
        }

        Results.Clear();
        foreach (var r in list)
        {
            Results.Add(r);
        }

        Select(0);
        foreach (var r in list.Where(r => r.Kind == SearchKind.App))
        {
            _ = LoadIconAsync(r);
        }
    }

    private static async Task LoadIconAsync(SearchResult r) =>
        r.Icon = await ShellImageLoader.LoadAsync(@"shell:AppsFolder\" + r.Value, 32, iconOnly: true).ConfigureAwait(true);

    /// <summary>NBP's table A, cached for a few hours. Only the table is requested: nothing typed leaves the PC.</summary>
    private async Task<IReadOnlyDictionary<string, double>?> RatesAsync()
    {
        if (_rates is not null && DateTime.UtcNow - _ratesLoaded < RatesFor)
        {
            return _rates;
        }

        try
        {
            var json = await _http.GetStringAsync(Currency.RatesUrl).ConfigureAwait(true);
            _rates = Currency.ParseRates(json);
            _ratesLoaded = DateTime.UtcNow;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            AppLog.Info($"Currency rates unavailable: {ex.Message}");
        }

        return _rates;
    }
}

/// <summary>An app from the Start menu: its name and its AppsFolder parsing name (to start it).</summary>
internal sealed record AppEntry(string Name, string Id);

/// <summary>
/// All apps Windows lists in Start (desktop and Store apps), read from the shell's Apps folder on a background STA
/// thread (~0.2 s), the same list as "All apps".
/// </summary>
internal static class AppIndex
{
    public static Task<IReadOnlyList<AppEntry>> LoadAsync()
    {
        var done = new TaskCompletionSource<IReadOnlyList<AppEntry>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(Read());
            }
#pragma warning disable CA1031 // A failing shell must not take the search down: no apps then.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                AppLog.Error("Reading the app list failed", ex);
                done.SetResult([]);
            }
        })
        {
            IsBackground = true,
            Name = "NotchPC app index",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static List<AppEntry> Read()
    {
        var type = Type.GetTypeFromProgID("Shell.Application");
        if (type is null)
        {
            return [];
        }

        dynamic shell = Activator.CreateInstance(type)!;
        dynamic? folder = shell.NameSpace("shell:AppsFolder");
        if (folder is null)
        {
            return [];
        }

        var list = new List<AppEntry>();
        foreach (var item in folder.Items())
        {
            string name = item.Name;
            string id = item.Path;
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(id))
            {
                list.Add(new AppEntry(name, id));
            }
        }

        return list.GroupBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Select(g => g.First()).ToList();
    }
}
