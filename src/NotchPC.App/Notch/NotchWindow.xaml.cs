using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using NotchPC.App.Infrastructure;
using NotchPC.App.Music;
using NotchPC.App.Widgets;
using NotchPC.Core.Layout;
using NotchPC.Core.Localization;
using NotchPC.Core.Settings;
using NotchPC.Platform.Monitors;
using NotchPC.Platform.Shell;

namespace NotchPC.App.Notch;

/// <summary>
/// The island at the top of the screen. The window itself has a fixed size (big enough for the expanded panel
/// plus spring overshoot) and is fully transparent, so everything except the island is click-through.
/// Only the island's size and corner radius are animated; the HWND never resizes during animation.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Disposed in OnClosed (WPF window lifecycle).")]
public partial class NotchWindow : Window
{
    public static readonly DependencyProperty IslandRadiusProperty = DependencyProperty.Register(
        nameof(IslandRadius), typeof(double), typeof(NotchWindow),
        new PropertyMetadata(CollapsedRadius, (d, e) => ((NotchWindow)d).Island.CornerRadius = new CornerRadius((double)e.NewValue)));

    public static readonly DependencyProperty SelectedTabProperty = DependencyProperty.Register(
        nameof(SelectedTab), typeof(NotchTab), typeof(NotchWindow), new PropertyMetadata(null));

    // Sizes in DIPs.
    private const double CollapsedWidth = 180;
    private const double MiniPlayerWidth = 330;
    private const double CollapsedHeight = 32;
    private const double CollapsedRadius = 16;
    private const double ExpandedWidth = 470;
    private const double ExpandedHeight = 190;
    private const double ExpandedRadius = 28;
    // The window is resized between two fixed "canvases" (never during an animation). WPF redraws and copies the
    // whole transparent window on every animation frame, so the small collapsed canvas keeps the pill's equalizer cheap.
    private const double CanvasWidth = ExpandedWidth + 90;   // room for spring overshoot
    private const double CanvasHeight = 64 + ExpandedHeight + 24; // 64 = max top offset
    private const double CollapsedCanvasWidth = MiniPlayerWidth + 64;
    private const double CollapsedCanvasExtraHeight = CollapsedHeight + 14;
    private const double LyricsGap = 12;
    private const int WmDisplayChange = 0x007E;

    private static readonly Duration ExpandDuration = TimeSpan.FromMilliseconds(460);
    private static readonly Duration CollapseDuration = TimeSpan.FromMilliseconds(300);
    private static readonly double[] EqualizerPeriods = [0.42, 0.58, 0.36, 0.5];

    private readonly SettingsService _settings;
    private readonly MusicViewModel _music;
    private readonly FullscreenWatcher _fullscreen = new();
    private readonly ObservableCollection<NotchTab> _tabs = [];
    private readonly DispatcherTimer _expandTimer;
    private readonly DispatcherTimer _collapseTimer;
    private readonly DispatcherTimer _miniOffTimer;
    private readonly Brush _defaultBackground;
    private LyricsWindow? _lyricsWindow;
    private MonitorDescriptor? _monitor;
    private IntPtr _hwnd;
    private bool _expanded;
    private bool _userHidden;
    private bool _miniActive;
    private bool _equalizerRunning;
    private bool _largeCanvas;
    private int _animationGeneration;

    internal NotchWindow(SettingsService settings, MusicViewModel music)
    {
        _settings = settings;
        _music = music;
        InitializeComponent();

        Width = CollapsedCanvasWidth;
        Height = CollapsedCanvasExtraHeight + _settings.Current.Notch.TopOffset;
        TabBar.ItemsSource = _tabs;
        Island.CornerRadius = new CornerRadius(IslandRadius); // the DP callback only fires on changes
        ExpandedContent.Width = ExpandedWidth - 2;
        ExpandedContent.Height = ExpandedHeight - 2;
        MusicPanel.DataContext = music;
        WidgetsPanel.DataContext = new WidgetsTabViewModel(settings);
        _defaultBackground = Island.Background;

        // Timers only run for the short moment between a hover change and the reaction.
        _expandTimer = new DispatcherTimer(DispatcherPriority.Input);
        _expandTimer.Tick += (_, _) =>
        {
            _expandTimer.Stop();
            Expand();
        };
        _collapseTimer = new DispatcherTimer(DispatcherPriority.Input);
        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            Collapse();
        };
        // Players briefly report "paused" between tracks: wait before shrinking the pill.
        _miniOffTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _miniOffTimer.Tick += (_, _) =>
        {
            _miniOffTimer.Stop();
            SetMiniActive(false);
        };

        MouseEnter += OnPointerEnter;
        MouseLeave += OnPointerLeave;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Reposition, DispatcherPriority.Background);
        IsVisibleChanged += (_, _) => OnOverlayVisibilityChanged();
        _fullscreen.Changed += (_, _) => UpdateVisibility();
        _fullscreen.Trace = AppLog.Info;
        _settings.Changed += OnSettingsChanged;
        _music.PropertyChanged += OnMusicChanged;
        Loc.CultureChanged += OnCultureChanged;

        RebuildTabs();
        ApplyCollapsedImmediately();
    }

    public event EventHandler? SettingsRequested;

    /// <summary>Hidden from the tray menu.</summary>
    public bool IsUserHidden
    {
        get => _userHidden;
        set
        {
            _userHidden = value;
            UpdateVisibility();
        }
    }

    public double IslandRadius
    {
        get => (double)GetValue(IslandRadiusProperty);
        set => SetValue(IslandRadiusProperty, value);
    }

    public NotchTab? SelectedTab
    {
        get => (NotchTab?)GetValue(SelectedTabProperty);
        set => SetValue(SelectedTabProperty, value);
    }

    private double CurrentCollapsedWidth => _miniActive ? MiniPlayerWidth : CollapsedWidth;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        WindowHelper.MakeOverlay(_hwnd, noActivate: true);
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        _fullscreen.Attach(_hwnd);
        Reposition();
    }

    protected override void OnClosed(EventArgs e)
    {
        _settings.Changed -= OnSettingsChanged;
        _music.PropertyChanged -= OnMusicChanged;
        Loc.CultureChanged -= OnCultureChanged;
        _fullscreen.Dispose();
        _lyricsWindow?.Close();
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_fullscreen.TryHandleMessage(msg, wParam, lParam))
        {
            handled = true;
        }
        else if (msg == WmDisplayChange)
        {
            Dispatcher.BeginInvoke(Reposition, DispatcherPriority.Background);
        }

        return IntPtr.Zero;
    }

    /// <summary>Centres the window at the top of the configured monitor (physical pixels, per-monitor DPI).</summary>
    private void Reposition()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        var monitor = NotchLayout.SelectMonitor(MonitorService.GetMonitors(), _settings.Current.Notch.Monitor);
        if (monitor is null)
        {
            return;
        }

        _monitor = monitor;
        var rect = _largeCanvas
            ? NotchLayout.TopCenter(monitor, CanvasWidth, CanvasHeight)
            : NotchLayout.TopCenter(monitor, CollapsedCanvasWidth, _settings.Current.Notch.TopOffset + CollapsedCanvasExtraHeight);
        if (WindowHelper.GetBounds(_hwnd) != rect)
        {
            WindowHelper.PlaceTopmost(_hwnd, rect);
        }

        _fullscreen.SetTargetMonitor(monitor.Bounds);
        PlaceLyricsWindow();
    }

    private double LyricsTop => _settings.Current.Notch.TopOffset + ExpandedHeight + LyricsGap;

    private void UpdateVisibility()
    {
        var hiddenByFullscreen = _settings.Current.Notch.HideOnFullscreen && _fullscreen.IsFullscreen;
        var shouldShow = !_userHidden && !hiddenByFullscreen;

        if (shouldShow && !IsVisible)
        {
            Show();
            WindowHelper.BringToTopmost(_hwnd);
        }
        else if (!shouldShow && IsVisible)
        {
            ApplyCollapsedImmediately();
            Hide();
        }
    }

    private void OnOverlayVisibilityChanged()
    {
        UpdateLyricsWindow();
        UpdateEqualizer();
        UpdatePanelVisibility();
    }

    // ---------------------------------------------------------------- hover / expand / collapse

    private void OnPointerEnter(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        if (_expanded)
        {
            return;
        }

        var delay = _settings.Current.Notch.HoverDelayMs;
        if (delay <= 0)
        {
            Expand();
            return;
        }

        _expandTimer.Interval = TimeSpan.FromMilliseconds(delay);
        _expandTimer.Start();
    }

    private void OnPointerLeave(object sender, MouseEventArgs e)
    {
        _expandTimer.Stop();
        if (!_expanded)
        {
            return;
        }

        var delay = _settings.Current.Notch.CollapseDelayMs;
        if (delay <= 0)
        {
            Collapse();
            return;
        }

        _collapseTimer.Interval = TimeSpan.FromMilliseconds(delay);
        _collapseTimer.Start();
    }

    private void Expand()
    {
        if (_expanded)
        {
            return;
        }

        _expanded = true;
        SetCanvas(large: true);
        WindowHelper.BringToTopmost(_hwnd);

        // While music plays the pill is the mini-player: opening it should show the player.
        if (_miniActive && _tabs.FirstOrDefault(t => t.Id == TabIds.Music) is { } musicTab)
        {
            Select(musicTab);
        }

        SetHotZone(expanded: true);
        ExpandedContent.Visibility = Visibility.Visible;
        FadeMiniPlayer(show: false);
        UpdateEqualizer();
        UpdateIslandBackground();
        UpdatePanelVisibility();

        AnimateIsland(ExpandedWidth, ExpandedHeight, ExpandedRadius, new SpringEase { Damping = 0.74, Frequency = 12 }, ExpandDuration, null);
        AnimateContentOpacity(1, TimeSpan.FromMilliseconds(110), TimeSpan.FromMilliseconds(220));
    }

    private void Collapse()
    {
        if (!_expanded)
        {
            return;
        }

        _expanded = false;
        SetHotZone(expanded: false);
        UpdatePanelVisibility();
        AnimateContentOpacity(0, TimeSpan.Zero, TimeSpan.FromMilliseconds(90));
        AnimateIsland(CurrentCollapsedWidth, CollapsedHeight, CollapsedRadius, new SpringEase { Damping = 1, Frequency = 9 }, CollapseDuration, () =>
        {
            if (!_expanded)
            {
                ExpandedContent.Visibility = Visibility.Collapsed;
                UpdateIslandBackground();
                SetCanvas(large: false);
            }
        });
        FadeMiniPlayer(show: _miniActive, delayMs: 160);
        UpdateEqualizer();
    }

    /// <summary>Snaps to the collapsed state without animation (used when hiding for fullscreen apps).</summary>
    private void ApplyCollapsedImmediately()
    {
        _expandTimer.Stop();
        _collapseTimer.Stop();
        _expanded = false;
        _animationGeneration++;

        Island.BeginAnimation(WidthProperty, null);
        Island.BeginAnimation(HeightProperty, null);
        BeginAnimation(IslandRadiusProperty, null);
        ExpandedContent.BeginAnimation(OpacityProperty, null);
        MiniPlayer.BeginAnimation(OpacityProperty, null);

        Island.Width = CurrentCollapsedWidth;
        Island.Height = CollapsedHeight;
        IslandRadius = CollapsedRadius;
        ExpandedContent.Opacity = 0;
        ExpandedContent.Visibility = Visibility.Collapsed;
        MiniPlayer.Opacity = _miniActive ? 1 : 0;
        MiniPlayer.Visibility = _miniActive ? Visibility.Visible : Visibility.Collapsed;
        ApplyTopOffset();
        SetHotZone(expanded: false);
        SetCanvas(large: false);
        UpdateIslandBackground();
        UpdatePanelVisibility();
        UpdateEqualizer();
    }

    private void AnimateIsland(double width, double height, double radius, IEasingFunction ease, Duration duration, Action? completed)
    {
        var generation = ++_animationGeneration;

        var w = new DoubleAnimation(width, duration) { EasingFunction = ease };
        var h = new DoubleAnimation(height, duration) { EasingFunction = ease };
        var r = new DoubleAnimation(radius, duration) { EasingFunction = ease };

        w.Completed += (_, _) =>
        {
            if (generation != _animationGeneration)
            {
                return; // superseded by a newer animation
            }

            // Bake the final values and drop the animation clocks, so nothing keeps ticking when idle.
            Island.Width = width;
            Island.Height = height;
            IslandRadius = radius;
            Island.BeginAnimation(WidthProperty, null);
            Island.BeginAnimation(HeightProperty, null);
            BeginAnimation(IslandRadiusProperty, null);
            completed?.Invoke();
        };

        Island.BeginAnimation(WidthProperty, w, HandoffBehavior.SnapshotAndReplace);
        Island.BeginAnimation(HeightProperty, h, HandoffBehavior.SnapshotAndReplace);
        BeginAnimation(IslandRadiusProperty, r, HandoffBehavior.SnapshotAndReplace);
    }

    private void AnimateContentOpacity(double to, TimeSpan begin, TimeSpan duration)
    {
        var generation = _animationGeneration;
        var a = new DoubleAnimation(to, duration) { BeginTime = begin };
        a.Completed += (_, _) =>
        {
            if (generation != _animationGeneration)
            {
                return;
            }

            ExpandedContent.Opacity = to;
            ExpandedContent.BeginAnimation(OpacityProperty, null);
        };
        ExpandedContent.BeginAnimation(OpacityProperty, a, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>
    /// The hot zone reaches the very top edge of the screen, so throwing the mouse up hits the notch
    /// (and moving into the gap above an expanded panel does not count as leaving it).
    /// </summary>
    private void SetHotZone(bool expanded)
    {
        var top = _settings.Current.Notch.TopOffset;
        if (expanded)
        {
            HotZone.Width = ExpandedWidth;
            HotZone.Height = top + 4;
        }
        else
        {
            HotZone.Width = CurrentCollapsedWidth + 40;
            HotZone.Height = top + CollapsedHeight + 10;
        }
    }

    /// <summary>Switches the window between the small (collapsed) and large (expanded) canvas; never during an animation.</summary>
    private void SetCanvas(bool large)
    {
        if (_largeCanvas == large && _hwnd != IntPtr.Zero)
        {
            return;
        }

        _largeCanvas = large;
        Width = large ? CanvasWidth : CollapsedCanvasWidth;
        Height = large ? CanvasHeight : _settings.Current.Notch.TopOffset + CollapsedCanvasExtraHeight;
        Reposition();
    }

    private void ApplyTopOffset() => Island.Margin = new Thickness(0, _settings.Current.Notch.TopOffset, 0, 0);

    // ---------------------------------------------------------------- tabs

    private void RebuildTabs()
    {
        var previous = SelectedTab?.Id;
        _tabs.Clear();
        foreach (var t in _settings.Current.Tabs.Where(t => t.Enabled))
        {
            _tabs.Add(new NotchTab(t.Id));
        }

        var selected = _tabs.FirstOrDefault(t => t.Id == previous && t.Id != TabIds.Settings)
                       ?? _tabs.FirstOrDefault(t => t.Id != TabIds.Settings);
        Select(selected);
    }

    private void Select(NotchTab? tab)
    {
        foreach (var t in _tabs)
        {
            t.IsSelected = ReferenceEquals(t, tab);
        }

        SelectedTab = tab;
        var isMusic = tab?.Id == TabIds.Music;
        var isWidgets = tab?.Id == TabIds.Widgets;
        MusicPanel.Visibility = isMusic ? Visibility.Visible : Visibility.Collapsed;
        WidgetsPanel.Visibility = isWidgets ? Visibility.Visible : Visibility.Collapsed;
        Placeholder.Visibility = isMusic || isWidgets ? Visibility.Collapsed : Visibility.Visible;
        UpdatePanelVisibility();
        UpdateIslandBackground();
    }

    private void OnTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: NotchTab tab })
        {
            return;
        }

        if (tab.Id == TabIds.Settings)
        {
            SettingsRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        Select(tab);
    }

    // ---------------------------------------------------------------- music

    private bool MusicTabShown => _expanded && IsVisible && SelectedTab?.Id == TabIds.Music;

    private void UpdatePanelVisibility() => _music.SetPanelVisible(MusicTabShown);

    private void OnMusicChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MusicViewModel.IsPlaying):
            case nameof(MusicViewModel.HasMedia):
                UpdateMiniPlayer();
                break;
            case nameof(MusicViewModel.Cover):
                MiniCover.ImageSource = _music.Cover;
                break;
            case nameof(MusicViewModel.Title):
            case nameof(MusicViewModel.ArtistText):
                MiniTitle.Title = _music.Title;
                MiniTitle.Artist = _music.HasMedia && !string.IsNullOrWhiteSpace(_music.ArtistText) ? _music.ArtistText : "";
                break;
            case nameof(MusicViewModel.Accent):
                UpdateIslandBackground();
                break;
            case nameof(MusicViewModel.LyricsOpen):
                UpdateLyricsWindow();
                break;
        }
    }

    private void UpdateMiniPlayer()
    {
        var wanted = _settings.Current.Music.ShowMiniPlayer && _music.HasMedia && _music.IsPlaying;
        if (wanted)
        {
            _miniOffTimer.Stop();
            SetMiniActive(true);
        }
        else if (_miniActive)
        {
            if (!_music.HasMedia || !_settings.Current.Music.ShowMiniPlayer)
            {
                _miniOffTimer.Stop();
                SetMiniActive(false);
            }
            else if (!_miniOffTimer.IsEnabled)
            {
                _miniOffTimer.Start();
            }
        }
    }

    private void SetMiniActive(bool active)
    {
        if (_miniActive == active)
        {
            return;
        }

        _miniActive = active;
        if (!_expanded)
        {
            SetHotZone(expanded: false);
            if (IsVisible)
            {
                AnimateIsland(CurrentCollapsedWidth, CollapsedHeight, CollapsedRadius, new SpringEase { Damping = 0.8, Frequency = 11 }, ExpandDuration, null);
                FadeMiniPlayer(show: active, delayMs: active ? 120 : 0);
            }
            else
            {
                ApplyCollapsedImmediately();
            }
        }

        UpdateEqualizer();
    }

    private void FadeMiniPlayer(bool show, int delayMs = 0)
    {
        if (show)
        {
            MiniPlayer.Visibility = Visibility.Visible;
        }

        var a = new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(show ? 200 : 90)) { BeginTime = TimeSpan.FromMilliseconds(delayMs) };
        a.Completed += (_, _) =>
        {
            var visible = _miniActive && !_expanded;
            MiniPlayer.BeginAnimation(OpacityProperty, null);
            MiniPlayer.Opacity = visible ? 1 : 0;
            MiniPlayer.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        };
        MiniPlayer.BeginAnimation(OpacityProperty, a, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>Equalizer bars animate (15 fps) only while the mini-player is on screen and animation is enabled.</summary>
    private void UpdateEqualizer(bool force = false)
    {
        UpdateMarquee();
        var run = _miniActive && !_expanded && IsVisible && _settings.Current.Music.AnimateMiniPlayer;
        if (run == _equalizerRunning && !force)
        {
            return;
        }

        _equalizerRunning = run;
        for (var i = 0; i < Equalizer.Children.Count; i++)
        {
            if (Equalizer.Children[i] is not Rectangle { RenderTransform: ScaleTransform scale })
            {
                continue;
            }

            if (!run)
            {
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                continue;
            }

            var a = new DoubleAnimation(0.25, 1.0, TimeSpan.FromSeconds(EqualizerPeriods[i % EqualizerPeriods.Length]))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromMilliseconds(-90 * i),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Timeline.SetDesiredFrameRate(a, 15);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
    }

    /// <summary>The pill title scrolls only while the mini-player is actually on screen.</summary>
    private void UpdateMarquee() =>
        MiniTitle.IsActive = _miniActive && !_expanded && IsVisible && _settings.Current.Music.ScrollLongTitles;

    /// <summary>On the music tab the island picks up a glow from the album cover (as in ref/Notch.jpg).</summary>
    private void UpdateIslandBackground()
    {
        if (!_expanded || SelectedTab?.Id != TabIds.Music || _music.Accent is not { } c)
        {
            Island.Background = _defaultBackground;
            return;
        }

        static Color Mix(Color accent, double t, byte alpha)
        {
            const byte baseR = 0x0B, baseG = 0x0B, baseB = 0x0D;
            return Color.FromArgb(alpha,
                (byte)(baseR + ((accent.R - baseR) * t)),
                (byte)(baseG + ((accent.G - baseG) * t)),
                (byte)(baseB + ((accent.B - baseB) * t)));
        }

        Island.Background = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(Mix(c, 0.42, 0xF2), 0),
                new(Mix(c, 0.12, 0xF2), 0.55),
                new(Mix(c, 0.0, 0xF2), 1),
            },
            new Point(0, 0),
            new Point(1, 1));
    }

    private void UpdateLyricsWindow()
    {
        var show = _music.LyricsOpen && IsVisible;
        if (show)
        {
            if (_lyricsWindow is null)
            {
                _lyricsWindow = new LyricsWindow(_music);
                _lyricsWindow.MovedByUser += OnLyricsMovedByUser;
                _lyricsWindow.ResetRequested += (_, _) => _settings.Update(s => s.Music.LyricsPosition = null);
            }

            PlaceLyricsWindow();

            if (!_lyricsWindow.IsVisible)
            {
                _lyricsWindow.Show();
            }

            _music.SetLyricsVisible(true);
        }
        else if (_lyricsWindow is { IsVisible: true })
        {
            _lyricsWindow.Hide();
            _music.SetLyricsVisible(false);
        }
    }

    /// <summary>Where the user left the card (if that monitor is still connected), otherwise under the notch.</summary>
    private void PlaceLyricsWindow()
    {
        if (_lyricsWindow is null)
        {
            return;
        }

        if (_settings.Current.Music.LyricsPosition is { } pos &&
            MonitorService.GetMonitors().FirstOrDefault(m => string.Equals(m.DeviceName, pos.Monitor, StringComparison.OrdinalIgnoreCase)) is { } saved)
        {
            _lyricsWindow.PlaceAt(saved, pos.X, pos.Y);
        }
        else if (_monitor is not null)
        {
            _lyricsWindow.PlaceBelowNotch(_monitor, LyricsTop);
        }
    }

    private void OnLyricsMovedByUser(object? sender, EventArgs e)
    {
        if (_lyricsWindow?.Bounds is not { } r)
        {
            return;
        }

        var centerX = r.Left + (r.Width / 2);
        var centerY = r.Top + (r.Height / 2);
        var monitors = MonitorService.GetMonitors();
        var monitor = monitors.FirstOrDefault(m => centerX >= m.Bounds.Left && centerX < m.Bounds.Right && centerY >= m.Bounds.Top && centerY < m.Bounds.Bottom)
                      ?? NotchLayout.SelectMonitor(monitors, null);
        if (monitor is null)
        {
            return;
        }

        var (x, y) = NotchLayout.OffsetOf(r, monitor);
        _settings.Update(s => s.Music.LyricsPosition = new CardPosition { Monitor = monitor.DeviceName, X = x, Y = y });
    }

    // ---------------------------------------------------------------- settings / language

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        var enabled = _settings.Current.Tabs.Where(t => t.Enabled).Select(t => t.Id);
        if (!enabled.SequenceEqual(_tabs.Select(t => t.Id)))
        {
            RebuildTabs();
        }

        ApplyTopOffset();
        SetHotZone(_expanded);
        Reposition();
        _fullscreen.Evaluate();
        UpdateVisibility();
        UpdateMiniPlayer();
        UpdateEqualizer(force: true); // the animation setting may have changed
    }

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        foreach (var t in _tabs)
        {
            t.RefreshTexts();
        }
    }
}
