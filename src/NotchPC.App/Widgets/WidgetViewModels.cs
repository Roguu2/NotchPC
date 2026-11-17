using System.Globalization;
using System.Media;
using System.Net.Http;
using System.Windows.Threading;
using NotchPC.App.Infrastructure;
using NotchPC.Core.Localization;
using NotchPC.Core.Widgets;
using NotchPC.Platform.Security;

namespace NotchPC.App.Widgets;

/// <summary>
/// Base for desktop widget view models. <see cref="SetOnScreen"/> tells whether the widget can actually be seen
/// (not covered by windows, session not locked); live refreshing only happens while it is.
/// </summary>
internal abstract class WidgetViewModel : ObservableObject, IDisposable
{
    protected WidgetViewModel()
    {
        Loc.CultureChanged += OnCultureChanged;
    }

    /// <summary>Asks the window to re-check whether it is still uncovered (cheap; returns the new state).</summary>
    public Func<bool>? RecheckOnScreen { get; set; }

    public bool IsOnScreen { get; private set; }

    public void SetOnScreen(bool onScreen)
    {
        if (onScreen == IsOnScreen)
        {
            return;
        }

        IsOnScreen = onScreen;
        OnScreenChanged(onScreen);
    }

    public virtual void Dispose() => Loc.CultureChanged -= OnCultureChanged;

    protected abstract void OnScreenChanged(bool onScreen);

    protected virtual void OnCulture()
    {
    }

    private void OnCultureChanged(object? sender, EventArgs e) => OnCulture();
}

/// <summary>Focus timer widget (25 + 5 by default).</summary>
internal sealed class FocusTimerViewModel : WidgetViewModel
{
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _phaseEnd;
    private readonly DispatcherTimer _ui;
    private FocusTimer _timer;

    public FocusTimerViewModel(SettingsService settings)
    {
        _settings = settings;
        _timer = NewTimer();
        // One-shot at the end of the running phase: works while the widget is hidden, no polling.
        _phaseEnd = new DispatcherTimer(DispatcherPriority.Normal);
        _phaseEnd.Tick += (_, _) => OnPhaseEnd();
        _ui = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(1) };
        _ui.Tick += (_, _) =>
        {
            if (RecheckOnScreen?.Invoke() == false)
            {
                return; // SetOnScreen(false) already stopped us
            }

            Refresh();
        };
        _settings.Changed += OnSettingsChanged;
        Refresh();
    }

    public string TimeText { get; private set; } = "";

    public double Progress { get; private set; }

    public string Title { get; private set; } = "";

    public string LengthsText { get; private set; } = "";

    public bool IsRunning => _timer.State == FocusState.Running;

    public string PlayGlyph => IsRunning ? "" : "";

    public void Toggle()
    {
        _timer.Toggle(DateTimeOffset.Now);
        ScheduleEnd();
        UpdateUiTimer();
        Refresh();
    }

    public void Adjust(int sign)
    {
        _timer.Adjust(sign * FocusTimer.Step, DateTimeOffset.Now);
        var focus = (int)_timer.FocusLength.TotalMinutes;
        var pause = (int)_timer.BreakLength.TotalMinutes;
        _settings.Update(s =>
        {
            s.Widgets.FocusMinutes = focus;
            s.Widgets.BreakMinutes = pause;
        });
        ScheduleEnd();
        Refresh();
    }

    public void Reset()
    {
        _timer.Reset();
        ScheduleEnd();
        UpdateUiTimer();
        Refresh();
    }

    public override void Dispose()
    {
        _phaseEnd.Stop();
        _ui.Stop();
        _settings.Changed -= OnSettingsChanged;
        base.Dispose();
    }

    protected override void OnScreenChanged(bool onScreen)
    {
        UpdateUiTimer();
        if (onScreen)
        {
            Refresh();
        }
    }

    protected override void OnCulture() => Refresh();

    private FocusTimer NewTimer() => new(
        TimeSpan.FromMinutes(_settings.Current.Widgets.FocusMinutes),
        TimeSpan.FromMinutes(_settings.Current.Widgets.BreakMinutes));

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        // New lengths from the settings window apply right away to an idle timer.
        var w = _settings.Current.Widgets;
        if (_timer.State == FocusState.Idle &&
            (w.FocusMinutes != (int)_timer.FocusLength.TotalMinutes || w.BreakMinutes != (int)_timer.BreakLength.TotalMinutes))
        {
            _timer = NewTimer();
            Refresh();
        }
    }

    private void OnPhaseEnd()
    {
        _phaseEnd.Stop();
        if (_timer.CompleteIfDue(DateTimeOffset.Now) is not null)
        {
            SystemSounds.Exclamation.Play();
        }

        ScheduleEnd();
        Refresh();
    }

    private void ScheduleEnd()
    {
        _phaseEnd.Stop();
        if (_timer.State != FocusState.Running)
        {
            return;
        }

        var wait = _timer.EndsAt - DateTimeOffset.Now;
        _phaseEnd.Interval = wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(1);
        _phaseEnd.Start();
    }

    private void UpdateUiTimer()
    {
        var run = IsOnScreen && IsRunning;
        if (run && !_ui.IsEnabled)
        {
            _ui.Start();
        }
        else if (!run && _ui.IsEnabled)
        {
            _ui.Stop();
        }
    }

    private void Refresh()
    {
        var now = DateTimeOffset.Now;
        TimeText = FocusTimer.Format(_timer.Remaining(now));
        Progress = _timer.State == FocusState.Idle ? 0 : _timer.Progress(now);
        Title = Loc.Get(_timer.Phase == FocusPhase.Focus ? "Widget.Timer.Focus" : "Widget.Timer.Break");
        LengthsText = Loc.Format("Widget.Timer.Lengths", (int)_timer.FocusLength.TotalMinutes, (int)_timer.BreakLength.TotalMinutes);
        Raise(nameof(TimeText));
        Raise(nameof(Progress));
        Raise(nameof(Title));
        Raise(nameof(LengthsText));
        Raise(nameof(IsRunning));
        Raise(nameof(PlayGlyph));
    }
}

internal enum FeedState
{
    NotSet,
    Loading,
    Ready,
    Error,
}

/// <summary>Weather widget: refreshed every 30 minutes (network only, no UI timer).</summary>
internal sealed class WeatherViewModel : WidgetViewModel
{
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

    private readonly SettingsService _settings;
    private readonly OpenMeteoClient _client;
    private readonly DispatcherTimer _refresh;
    private (double, double)? _loadedFor;
    private WeatherNow? _now;

    public WeatherViewModel(SettingsService settings, HttpClient http)
    {
        _settings = settings;
        _client = new OpenMeteoClient(http);
        _refresh = new DispatcherTimer(DispatcherPriority.Background);
        _refresh.Tick += async (_, _) => await LoadAsync();
        _settings.Changed += OnSettingsChanged;
        _ = LoadAsync();
    }

    public FeedState State { get; private set; } = FeedState.NotSet;

    public string TemperatureText => _now is { } n ? $"{Math.Round(n.TemperatureC):0}°" : "—";

    public WeatherKind Kind => _now?.Kind ?? WeatherKind.Cloudy;

    public bool IsDay => _now?.IsDay ?? true;

    public string Summary => State switch
    {
        FeedState.NotSet => Loc.Get("Widget.Weather.NotSet"),
        FeedState.Loading when _now is null => Loc.Get("Widget.Weather.Loading"),
        FeedState.Error when _now is null => Loc.Get("Widget.Weather.Error"),
        _ => $"{Description} · {PlaceShort}",
    };

    public string HighText => _now is { } n ? $"{Math.Round(n.MaxC):0}°" : "";

    public string LowText => _now is { } n ? $"{Math.Round(n.MinC):0}°" : "";

    public bool HasData => _now is not null;

    private string PlaceShort => (_settings.Current.Widgets.WeatherPlace ?? "").Split(',')[0].Trim();

    private string Description => _now is not { } n ? "" : Loc.Get(n.Kind switch
    {
        WeatherKind.Clear => n.IsDay ? "Weather.Sunny" : "Weather.ClearNight",
        _ => "Weather." + n.Kind,
    });

    /// <summary>Called after resume from sleep.</summary>
    public Task RefreshNowAsync() => LoadAsync();

    public override void Dispose()
    {
        _refresh.Stop();
        _settings.Changed -= OnSettingsChanged;
        base.Dispose();
    }

    protected override void OnScreenChanged(bool onScreen)
    {
        // Data is refreshed on a 30-minute schedule; if it went stale while hidden, refresh when shown again.
        if (onScreen && _now is { } n && DateTimeOffset.UtcNow - n.FetchedAt > RefreshEvery)
        {
            _ = LoadAsync();
        }
    }

    protected override void OnCulture() => RaiseAll();

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        var w = _settings.Current.Widgets;
        var target = w.WeatherLatitude is { } lat && w.WeatherLongitude is { } lon ? (lat, lon) : ((double, double)?)null;
        if (target != _loadedFor)
        {
            _now = null;
            _ = LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        _refresh.Stop();
        var w = _settings.Current.Widgets;
        if (w.WeatherLatitude is not { } lat || w.WeatherLongitude is not { } lon)
        {
            _loadedFor = null;
            State = FeedState.NotSet;
            RaiseAll();
            return;
        }

        _loadedFor = (lat, lon);
        State = FeedState.Loading;
        RaiseAll();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            _now = await _client.GetCurrentAsync(lat, lon, cts.Token);
            State = FeedState.Ready;
            _refresh.Interval = RefreshEvery;
        }
        catch (WeatherUnavailableException ex)
        {
            AppLog.Error("Weather refresh failed", ex);
            State = FeedState.Error;
            _refresh.Interval = RetryAfter;
        }
        catch (OperationCanceledException)
        {
            State = FeedState.Error;
            _refresh.Interval = RetryAfter;
        }

        _refresh.Start();
        RaiseAll();
    }

    private void RaiseAll()
    {
        Raise(nameof(State));
        Raise(nameof(TemperatureText));
        Raise(nameof(Kind));
        Raise(nameof(IsDay));
        Raise(nameof(Summary));
        Raise(nameof(HighText));
        Raise(nameof(LowText));
        Raise(nameof(HasData));
    }
}

/// <summary>Calendar widget: today's date, ISO week and the next event from the user's iCal link.</summary>
internal sealed class CalendarViewModel : WidgetViewModel
{
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

    private readonly SettingsService _settings;
    private readonly HttpClient _http;
    private readonly DispatcherTimer _refresh;
    private readonly DispatcherTimer _minute;
    private readonly Func<DateTime> _clock = () => DateTime.Now;
    private IReadOnlyList<CalendarEvent> _events = [];
    private string? _loadedFor;

    public CalendarViewModel(SettingsService settings, HttpClient http)
    {
        _settings = settings;
        _http = http;
        _refresh = new DispatcherTimer(DispatcherPriority.Background);
        _refresh.Tick += async (_, _) => await LoadAsync();
        // Once a minute while on screen: date rollover, "now" for a running event, day progress.
        _minute = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        _minute.Tick += (_, _) => RaiseAll();
        _settings.Changed += OnSettingsChanged;
        _ = LoadAsync();
    }

    public FeedState State { get; private set; } = FeedState.NotSet;

    private DateTime Now => _clock();

    public string DayNumber => Now.Day.ToString(Loc.Culture);

    public string DayName => Loc.Culture.DateTimeFormat.GetAbbreviatedDayName(Now.DayOfWeek).TrimEnd('.').ToUpper(Loc.Culture);

    public string MonthName => Loc.Culture.DateTimeFormat.GetAbbreviatedMonthName(Now.Month).TrimEnd('.').ToUpper(Loc.Culture);

    public string WeekText => Loc.Format("Widget.Calendar.Week", ISOWeek.GetWeekOfYear(Now));

    /// <summary>Share of the day that has passed (thin line under the event, as in the reference).</summary>
    public double DayProgress => Now.TimeOfDay.TotalMinutes / (24 * 60) * 100;

    public bool HasEvent => NextEvent is not null;

    public string EventTitle => NextEvent?.Title ?? State switch
    {
        FeedState.NotSet => Loc.Get("Widget.Calendar.NotSet"),
        FeedState.Error => Loc.Get("Widget.Calendar.Error"),
        FeedState.Loading => Loc.Get("Widget.Weather.Loading"),
        _ => Loc.Get("Widget.Calendar.NoEvents"),
    };

    public string EventTime
    {
        get
        {
            if (NextEvent is not { } e)
            {
                return "";
            }

            var now = Now;
            if (e.AllDay)
            {
                return e.StartLocal.Date <= now.Date ? Loc.Get("Widget.Calendar.AllDay") : DayLabel(e.StartLocal);
            }

            if (e.StartLocal <= now)
            {
                return Loc.Get("Widget.Calendar.Now");
            }

            var time = e.StartLocal.ToString("t", Loc.Culture);
            return e.StartLocal.Date == now.Date ? time : $"{DayLabel(e.StartLocal)} {time}";
        }
    }

    private CalendarEvent? NextEvent => IcsCalendar.Next(_events, Now);

    /// <summary>Called after resume from sleep.</summary>
    public Task RefreshNowAsync() => LoadAsync();

    public override void Dispose()
    {
        _refresh.Stop();
        _minute.Stop();
        _settings.Changed -= OnSettingsChanged;
        base.Dispose();
    }

    protected override void OnScreenChanged(bool onScreen)
    {
        if (onScreen)
        {
            RaiseAll();
            _minute.Start();
        }
        else
        {
            _minute.Stop();
        }
    }

    protected override void OnCulture() => RaiseAll();

    private string DayLabel(DateTime day) =>
        day.Date == Now.Date.AddDays(1)
            ? Loc.Get("Widget.Calendar.Tomorrow")
            : day.ToString("ddd d.MM", Loc.Culture);

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        if (_settings.Current.Widgets.CalendarUrlProtected != _loadedFor)
        {
            _ = LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        _refresh.Stop();
        var protectedUrl = _settings.Current.Widgets.CalendarUrlProtected;
        _loadedFor = protectedUrl;
        var url = IcsCalendar.NormalizeUrl(Dpapi.TryUnprotect(protectedUrl));
        if (url is null)
        {
            _events = [];
            State = FeedState.NotSet;
            RaiseAll();
            return;
        }

        State = FeedState.Loading;
        RaiseAll();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var ics = await _http.GetStringAsync(url, cts.Token);
            _events = await Task.Run(() => IcsCalendar.Upcoming(ics, DateTime.Now, TimeSpan.FromDays(7), TimeZoneInfo.Local), cts.Token);
            State = FeedState.Ready;
            _refresh.Interval = RefreshEvery;
        }
        catch (Exception ex) when (ex is HttpRequestException or FormatException or OperationCanceledException)
        {
            // Never log the URL itself: it is a secret link to the user's calendar.
            AppLog.Error($"Calendar refresh failed: {ex.GetType().Name}");
            State = FeedState.Error;
            _refresh.Interval = RetryAfter;
        }

        _refresh.Start();
        RaiseAll();
    }

    private void RaiseAll()
    {
        Raise(nameof(State));
        Raise(nameof(DayNumber));
        Raise(nameof(DayName));
        Raise(nameof(MonthName));
        Raise(nameof(WeekText));
        Raise(nameof(DayProgress));
        Raise(nameof(HasEvent));
        Raise(nameof(EventTitle));
        Raise(nameof(EventTime));
    }
}

/// <summary>CPU/GPU/RAM/network widget fed by the sensors helper while on screen.</summary>
internal sealed class StatsViewModel : WidgetViewModel
{
    private readonly SensorsClient _sensors;
    private SensorSnapshot? _last;

    public StatsViewModel(SensorsClient sensors)
    {
        _sensors = sensors;
        _sensors.SnapshotReceived += OnSnapshot;
    }

    public double CpuLoad => _last?.CpuLoad ?? 0;

    public double GpuLoad => _last?.GpuLoad ?? 0;

    public double RamLoad => _last?.RamLoad ?? 0;

    public string CpuText => $"{CpuLoad,3:0}%";

    public string GpuText => _last?.GpuLoad is { } g ? $"{g,3:0}%" : "  —";

    public string RamText => $"{RamLoad,3:0}%";

    public string CpuTempText => Temp(_last?.CpuTemp);

    public string GpuTempText => Temp(_last?.GpuTemp);

    public string DownText => "↓ " + SensorProtocol.FormatRate(_last?.NetDown ?? 0);

    public string UpText => "↑ " + SensorProtocol.FormatRate(_last?.NetUp ?? 0);

    /// <summary>Tooltip on the CPU temperature: why it shows a dash (null = no tooltip).</summary>
    public string? CpuTempHint => _last is { CpuTemp: null } ? Loc.Get("Widget.Stats.CpuTempHint") : null;

    /// <summary>False while paused (covered): values are dimmed.</summary>
    public bool IsLive => IsOnScreen && _last is not null;

    public override void Dispose()
    {
        _sensors.SnapshotReceived -= OnSnapshot;
        _sensors.Release(this);
        base.Dispose();
    }

    protected override void OnScreenChanged(bool onScreen)
    {
        if (onScreen)
        {
            _sensors.Acquire(this);
        }
        else
        {
            _sensors.Release(this);
        }

        Raise(nameof(IsLive));
    }

    private static string Temp(double? t) => t is { } v ? $"{v,3:0}°" : "  —";

    private void OnSnapshot(object? sender, SensorSnapshot s)
    {
        // Piggy-back the "still visible?" check on the 1 Hz data: stops the helper as soon as we are covered.
        if (RecheckOnScreen?.Invoke() == false)
        {
            return;
        }

        _last = s;
        foreach (var p in new[]
                 {
                     nameof(CpuLoad), nameof(GpuLoad), nameof(RamLoad), nameof(CpuText), nameof(GpuText), nameof(RamText),
                     nameof(CpuTempText), nameof(GpuTempText), nameof(DownText), nameof(UpText), nameof(CpuTempHint), nameof(IsLive),
                 })
        {
            Raise(p);
        }
    }
}
