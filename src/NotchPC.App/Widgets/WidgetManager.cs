using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using NotchPC.App.Infrastructure;
using NotchPC.Core.Layout;
using NotchPC.Core.Settings;
using NotchPC.Platform.Monitors;
using NotchPC.Platform.Shell;

namespace NotchPC.App.Widgets;

public static class WidgetIds
{
    public const string Timer = "timer";
    public const string Weather = "weather";
    public const string Calendar = "calendar";
    public const string Stats = "stats";

    public static IReadOnlyList<string> DefaultOrder { get; } = [Timer, Weather, Calendar, Stats];
}

/// <summary>
/// Creates/destroys the desktop widgets according to settings, places them (saved per-monitor position or a
/// default column at the right of the primary monitor) and tracks whether each one can actually be seen.
/// Visibility is re-checked on window events (focus, minimise, move/resize, Win+D, lock), never on a timer.
/// </summary>
internal sealed class WidgetManager : IDisposable
{
    private const double DefaultTop = 110;
    private const double DefaultRightMargin = 28;
    private const double Gap = 12;

    private readonly SettingsService _settings;
    private readonly HttpClient _http;
    private readonly SensorsClient _sensors;
    private readonly DesktopPinner _pinner = new();
    private readonly Dictionary<string, DesktopWidgetWindow> _windows = [];
    private readonly DispatcherTimer _recheck;
    private readonly DispatcherTimer _desktopFollowUp;
    private bool _sessionLocked;

    public WidgetManager(SettingsService settings, HttpClient http, SensorsClient sensors)
    {
        _settings = settings;
        _http = http;
        _sensors = sensors;

        // Windows animate when minimising/restoring: check a moment after the event, coalescing bursts.
        _recheck = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
        _recheck.Tick += (_, _) =>
        {
            _recheck.Stop();
            RecheckAll();
        };
        _pinner.WindowsRearranged += (_, _) => ScheduleRecheck();

        // Show-desktop raises the desktop window after its animation: push the widgets above it again
        // a little later (two one-shot attempts; nothing runs otherwise).
        _desktopFollowUp = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
        _desktopFollowUp.Tick += (_, _) =>
        {
            _pinner.PushAllAboveDesktop();
            if (_desktopFollowUp!.Interval.TotalMilliseconds < 500)
            {
                _desktopFollowUp.Interval = TimeSpan.FromMilliseconds(900);
            }
            else
            {
                _desktopFollowUp.Stop();
            }

            ScheduleRecheck();
        };
        _pinner.DesktopActivated += (_, _) =>
        {
            _desktopFollowUp.Stop();
            _desktopFollowUp.Interval = TimeSpan.FromMilliseconds(350);
            _desktopFollowUp.Start();
        };
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        _settings.Changed += (_, _) => Sync();
    }

    public void Start() => Sync();

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _recheck.Stop();
        _desktopFollowUp.Stop();
        foreach (var w in _windows.Values.ToList())
        {
            CloseWidget(w);
        }

        _pinner.Dispose();
    }

    private static bool Enabled(WidgetSettings w, string id) => id switch
    {
        WidgetIds.Timer => w.TimerEnabled,
        WidgetIds.Weather => w.WeatherEnabled,
        WidgetIds.Calendar => w.CalendarEnabled,
        WidgetIds.Stats => w.StatsEnabled,
        _ => false,
    };

    /// <summary>Brings windows in line with the settings (enable/disable, lock, positions).</summary>
    private void Sync()
    {
        var w = _settings.Current.Widgets;
        foreach (var id in WidgetIds.DefaultOrder)
        {
            var wanted = Enabled(w, id);
            var exists = _windows.TryGetValue(id, out var window);
            if (wanted && !exists)
            {
                Open(id);
            }
            else if (!wanted && exists)
            {
                CloseWidget(window!);
            }
        }

        foreach (var window in _windows.Values)
        {
            window.UpdateDragHint();
        }

        PlaceAll();
        ScheduleRecheck();
    }

    private void Open(string id)
    {
        (FrameworkElement view, WidgetViewModel vm) = id switch
        {
            WidgetIds.Timer => ((FrameworkElement)new TimerWidget(), (WidgetViewModel)new FocusTimerViewModel(_settings)),
            WidgetIds.Weather => (new WeatherWidget(), new WeatherViewModel(_settings, _http)),
            WidgetIds.Calendar => (new CalendarWidget(), new CalendarViewModel(_settings, _http)),
            _ => (new StatsWidget(), new StatsViewModel(_sensors)),
        };

        var window = new DesktopWidgetWindow(id, view, vm, _pinner, () => _settings.Current.Widgets.Locked);
        window.MovedByUser += OnMovedByUser;
        window.SizeChanged += (_, _) => PlaceAll(); // default stack depends on card heights
        _windows[id] = window;
        window.Show();
    }

    private void CloseWidget(DesktopWidgetWindow window)
    {
        _windows.Remove(window.Id);
        window.MovedByUser -= OnMovedByUser;
        window.Close();
        window.ViewModel.Dispose();
    }

    private void PlaceAll()
    {
        var monitors = MonitorService.GetMonitors();
        var primary = NotchLayout.SelectMonitor(monitors, null);
        if (primary is null)
        {
            return;
        }

        var positions = _settings.Current.Widgets.Positions;
        var stackY = DefaultTop;
        foreach (var id in WidgetIds.DefaultOrder)
        {
            if (!_windows.TryGetValue(id, out var window))
            {
                continue;
            }

            var height = window.ActualHeight > 0 ? window.ActualHeight : 90;
            if (positions.TryGetValue(id, out var saved) &&
                monitors.FirstOrDefault(m => string.Equals(m.DeviceName, saved.Monitor, StringComparison.OrdinalIgnoreCase)) is { } monitor)
            {
                window.PlaceAt(NotchLayout.PlaceCard(monitor, saved.X, saved.Y, DesktopWidgetWindow.CardWidth, height));
            }
            else
            {
                var x = (primary.Bounds.Width / primary.Scale) - DesktopWidgetWindow.CardWidth - DefaultRightMargin;
                window.PlaceAt(NotchLayout.PlaceCard(primary, x, stackY, DesktopWidgetWindow.CardWidth, height));
                stackY += height + Gap;
            }
        }
    }

    private void OnMovedByUser(object? sender, EventArgs e)
    {
        if (sender is not DesktopWidgetWindow { Bounds: { } r } window)
        {
            return;
        }

        var cx = r.Left + (r.Width / 2);
        var cy = r.Top + (r.Height / 2);
        var monitors = MonitorService.GetMonitors();
        var monitor = monitors.FirstOrDefault(m => cx >= m.Bounds.Left && cx < m.Bounds.Right && cy >= m.Bounds.Top && cy < m.Bounds.Bottom)
                      ?? NotchLayout.SelectMonitor(monitors, null);
        if (monitor is null)
        {
            return;
        }

        var (x, y) = NotchLayout.OffsetOf(r, monitor);
        _settings.Update(s => s.Widgets.Positions[window.Id] = new CardPosition { Monitor = monitor.DeviceName, X = x, Y = y });
    }

    private void ScheduleRecheck()
    {
        _recheck.Stop();
        _recheck.Start();
    }

    private void RecheckAll()
    {
        foreach (var w in _windows.Values)
        {
            w.CheckOnScreen(_sessionLocked);
        }
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        _sessionLocked = e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect;
        Application.Current?.Dispatcher.BeginInvoke(RecheckAll);
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume)
        {
            return;
        }

        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            foreach (var w in _windows.Values)
            {
                switch (w.ViewModel)
                {
                    case WeatherViewModel weather:
                        _ = weather.RefreshNowAsync();
                        break;
                    case CalendarViewModel calendar:
                        _ = calendar.RefreshNowAsync();
                        break;
                }
            }

            ScheduleRecheck();
        });
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            PlaceAll();
            ScheduleRecheck();
        });
}
