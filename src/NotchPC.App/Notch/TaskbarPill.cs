using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using NotchPC.App.Infrastructure;
using NotchPC.App.Music;
using NotchPC.Core.Layout;
using NotchPC.Core.Settings;
using NotchPC.Platform.Monitors;
using NotchPC.Platform.Shell;

namespace NotchPC.App.Notch;

/// <summary>
/// Experiment (R8): a small now-playing pill laid over the taskbar, just left of the clock. Windows 11 has no API
/// to add something to the taskbar, so this is a topmost window on top of it; after a click on the taskbar Windows
/// raises the taskbar again, so the pill is lifted back on every foreground change. Only for a bottom taskbar that
/// is not auto-hidden, only while something plays, hidden in fullscreen. Clicking it opens the music tab.
/// </summary>
internal sealed class TaskbarPill : IDisposable
{
    private const double WidthDip = 260;
    private const double HeightDip = 36;
    private const double GapDip = 10;

    private readonly SettingsService _settings;
    private readonly MusicViewModel _music;
    private readonly FullscreenWatcher _watcher;
    private readonly Action _openMusic;
    private readonly System.Windows.Threading.DispatcherTimer _settle;
    private readonly Queue<long> _lifts = new();
    private ExplorerEvents? _explorer;
    private Window? _window;
    private IntPtr _hwnd;
    private Image? _cover;
    private TextBlock? _title;
    private Button? _play;
    private bool _dragging;
    private (int X, int Y) _dragStartCursor;
    private int _dragStartLeftPx;
    private ScreenRect _currentRect;

    public TaskbarPill(SettingsService settings, MusicViewModel music, FullscreenWatcher watcher, Action openMusic)
    {
        _settings = settings;
        _music = music;
        _watcher = watcher;
        _openMusic = openMusic;

        // Shell events come in bursts (taskbar animations): handle them once, a moment after the last one.
        _settle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();

            // Guard against a tug of war (the taskbar lifting itself again after every lift): at most 5 a second.
            var now = Environment.TickCount64;
            _lifts.Enqueue(now);
            while (_lifts.Count > 0 && now - _lifts.Peek() > 1000)
            {
                _lifts.Dequeue();
            }

            if (_lifts.Count > 5)
            {
                _settle.Interval = TimeSpan.FromSeconds(1);
                _settle.Start();
                return;
            }

            _settle.Interval = TimeSpan.FromMilliseconds(60);
            Update();
        };
        _settings.Changed += OnChanged;
        _music.PropertyChanged += OnMusicChanged;
        _watcher.Evaluated += OnChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnChanged;
        Update();
    }

    public void Dispose()
    {
        _settings.Changed -= OnChanged;
        _music.PropertyChanged -= OnMusicChanged;
        _watcher.Evaluated -= OnChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnChanged;
        StopShellEvents();
        _settle.Stop();
        _window?.Close();
        _window = null;
    }

    /// <summary>
    /// While the pill shows, follow the taskbar itself: Windows lifts the taskbar over windows lying on it (after a
    /// click, a hover preview, a new tray icon…), so the pill is lifted back and re-placed when the tray changes width.
    /// </summary>
    private void StartShellEvents()
    {
        if (_explorer is not null)
        {
            return;
        }

        _explorer = new ExplorerEvents();
        _explorer.Changed += (_, _) =>
        {
            if (!_settle.IsEnabled)
            {
                _settle.Start();
            }
        };
    }

    private void StopShellEvents()
    {
        _explorer?.Dispose();
        _explorer = null;
    }

    private void OnChanged(object? sender, EventArgs e) =>
        Application.Current?.Dispatcher.BeginInvoke(Update);

    private void OnMusicChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MusicViewModel.HasMedia) or nameof(MusicViewModel.Title) or nameof(MusicViewModel.ArtistText)
            or nameof(MusicViewModel.Cover) or nameof(MusicViewModel.IsPlaying))
        {
            Update();
        }
    }

    private void Update()
    {
        var place = _settings.Current.Notch.TaskbarPill && _music.HasMedia && !_watcher.IsFullscreen ? Placement() : null;
        if (place is not { } rect)
        {
            _window?.Hide();
            StopShellEvents();
            return;
        }

        StartShellEvents();

        EnsureWindow();
        _cover!.Source = _music.Cover;
        _title!.Text = string.IsNullOrWhiteSpace(_music.ArtistText) ? _music.Title : $"{_music.Title} · {_music.ArtistText}";
        _play!.Content = _music.PlayPauseGlyph;

        var dpi = VisualTreeHelper.GetDpi(_window!);
        _window!.Width = rect.Width / dpi.DpiScaleX;
        _window.Height = rect.Height / dpi.DpiScaleY;

        if (!_window.IsVisible)
        {
            _window.Show();
        }

        _currentRect = rect;
        WindowHelper.PlaceTopmost(_hwnd, rect); // also lifts it above the taskbar again
    }

    /// <summary>Places the music pill cleanly on the taskbar (supports Windhawk floating taskbars + user drag position).</summary>
    private ScreenRect? Placement()
    {
        var monitors = MonitorService.GetMonitors();
        if (NotchLayout.SelectMonitor(monitors, _settings.Current.Notch.Monitor) is not { } m
            || Taskbar.On(m.Bounds) is not { } bar || bar.AutoHide || !bar.IsBottom(m.Bounds))
        {
            return null;
        }

        var height = (int)Math.Min(bar.Bounds.Height - (8 * m.Scale), HeightDip * m.Scale);
        var width = (int)(WidthDip * m.Scale);
        var pad = (int)(12 * m.Scale);
        var top = bar.Bounds.Top + ((bar.Bounds.Height - height) / 2);

        int left;
        if (_settings.Current.Notch.TaskbarPillX is { } savedDipX)
        {
            left = bar.Bounds.Left + (int)Math.Round(savedDipX * m.Scale);
        }
        else if (bar.TrayLeft is { } trayLeft && trayLeft > bar.Bounds.Left + (bar.Bounds.Width / 2))
        {
            // Standard right-side tray: sit cleanly just left of the tray
            left = trayLeft - (int)(GapDip * m.Scale) - width;
        }
        else
        {
            // Windhawk / custom left-side tray: sit cleanly in the open right area of the taskbar!
            left = bar.Bounds.Right - width - (int)(16 * m.Scale);
        }

        left = Math.Clamp(left, bar.Bounds.Left + pad, Math.Max(bar.Bounds.Left + pad, bar.Bounds.Right - width - pad));
        return height <= 0 ? null : ScreenRect.FromSize(left, top, width, height);
    }

    private void EnsureWindow()
    {
        if (_window is not null)
        {
            return;
        }

        _cover = new Image { Width = 22, Height = 22, Stretch = Stretch.UniformToFill, Clip = new RectangleGeometry(new Rect(0, 0, 22, 22), 6, 6) };
        _title = new TextBlock
        {
            Foreground = Brushes.White,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 6, 0),
        };
        _play = new Button
        {
            Style = (Style)Application.Current.FindResource("NotchSmallIconButton"),
            Focusable = false,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _play.Click += (_, _) => _ = _music.PlayPauseAsync();

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(_play, 2);
        row.Children.Add(_cover);
        row.Children.Add(_title);
        row.Children.Add(_play);

        var pill = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(7, 0, 4, 0),
            Child = row,
            Cursor = Cursors.Hand,
            ToolTip = Core.Localization.Loc.Get("Taskbar.Pill.Hint") + " • Przeciągnij poziomo, aby ustawić (2× klik resetuje)",
        };
        pill.SetResourceReference(Border.BackgroundProperty, "IslandBackground");
        pill.SetResourceReference(Border.BorderBrushProperty, "IslandBorder");

        pill.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && FindButton(d) is not null) return;
            if (e.ClickCount == 2)
            {
                _settings.Update(s => s.Notch.TaskbarPillX = null);
                e.Handled = true;
                return;
            }
            _dragging = false;
            _dragStartCursor = WindowHelper.CursorPosition();
            _dragStartLeftPx = _currentRect.Left;
            pill.CaptureMouse();
        };
        pill.MouseMove += (_, e) =>
        {
            if (!pill.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            var (cx, cy) = WindowHelper.CursorPosition();
            var dx = cx - _dragStartCursor.X;
            if (!_dragging && Math.Abs(dx) > 6)
            {
                _dragging = true;
            }
            if (_dragging)
            {
                var moved = ScreenRect.FromSize(_dragStartLeftPx + dx, _currentRect.Top, _currentRect.Width, _currentRect.Height);
                _currentRect = moved;
                WindowHelper.PlaceTopmost(_hwnd, moved);
            }
        };
        pill.MouseLeftButtonUp += (_, e) =>
        {
            if (pill.IsMouseCaptured) pill.ReleaseMouseCapture();
            if (_dragging)
            {
                _dragging = false;
                var monitors = MonitorService.GetMonitors();
                if (NotchLayout.SelectMonitor(monitors, _settings.Current.Notch.Monitor) is { } m && Taskbar.On(m.Bounds) is { } bar)
                {
                    var dipX = (_currentRect.Left - bar.Bounds.Left) / m.Scale;
                    _settings.Update(s => s.Notch.TaskbarPillX = Math.Round(dipX, 1));
                }
                return;
            }
            if (e.OriginalSource is DependencyObject d && FindButton(d) is null)
            {
                _openMusic();
            }
        };

        _window = new Window
        {
            Style = null,
            MinWidth = 0,
            MinHeight = 0,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Width = WidthDip,
            Height = HeightDip,
            Title = "NotchPC taskbar",
            Content = pill,
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont"),
        };
        _hwnd = new WindowInteropHelper(_window).EnsureHandle();
        WindowHelper.MakeOverlay(_hwnd, noActivate: true);
    }

    private static Button? FindButton(DependencyObject? d)
    {
        for (; d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is Button b)
            {
                return b;
            }
        }

        return null;
    }
}
