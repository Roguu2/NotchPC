using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NotchPC.App.Infrastructure;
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
    private const double CollapsedHeight = 32;
    private const double CollapsedRadius = 16;
    private const double ExpandedWidth = 470;
    private const double ExpandedHeight = 190;
    private const double ExpandedRadius = 28;
    private const double CanvasWidth = ExpandedWidth + 90;   // room for spring overshoot
    private const double CanvasHeight = 64 + ExpandedHeight + 24; // 64 = max top offset
    private const int WmDisplayChange = 0x007E;

    private static readonly Duration ExpandDuration = TimeSpan.FromMilliseconds(460);
    private static readonly Duration CollapseDuration = TimeSpan.FromMilliseconds(300);

    private readonly SettingsService _settings;
    private readonly FullscreenWatcher _fullscreen = new();
    private readonly ObservableCollection<NotchTab> _tabs = [];
    private readonly DispatcherTimer _expandTimer;
    private readonly DispatcherTimer _collapseTimer;
    private IntPtr _hwnd;
    private bool _expanded;
    private bool _userHidden;
    private int _animationGeneration;

    internal NotchWindow(SettingsService settings)
    {
        _settings = settings;
        InitializeComponent();

        Width = CanvasWidth;
        Height = CanvasHeight;
        TabBar.ItemsSource = _tabs;
        Island.CornerRadius = new CornerRadius(IslandRadius); // the DP callback only fires on changes
        ExpandedContent.Width = ExpandedWidth - 2;
        ExpandedContent.Height = ExpandedHeight - 2;

        // Timers only run for the few hundred ms between a hover change and the reaction.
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

        MouseEnter += OnPointerEnter;
        MouseLeave += OnPointerLeave;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Reposition, DispatcherPriority.Background);
        _fullscreen.Changed += (_, _) => UpdateVisibility();
        _fullscreen.Trace = AppLog.Info;
        _settings.Changed += OnSettingsChanged;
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
        Loc.CultureChanged -= OnCultureChanged;
        _fullscreen.Dispose();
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

        var rect = NotchLayout.TopCenter(monitor, CanvasWidth, CanvasHeight);
        if (WindowHelper.GetBounds(_hwnd) != rect)
        {
            WindowHelper.PlaceTopmost(_hwnd, rect);
        }

        _fullscreen.SetTargetMonitor(monitor.Bounds);
    }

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
        WindowHelper.BringToTopmost(_hwnd);
        SetHotZone(expanded: true);
        ExpandedContent.Visibility = Visibility.Visible;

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
        AnimateContentOpacity(0, TimeSpan.Zero, TimeSpan.FromMilliseconds(90));
        AnimateIsland(CollapsedWidth, CollapsedHeight, CollapsedRadius, new SpringEase { Damping = 1, Frequency = 9 }, CollapseDuration, () =>
        {
            if (!_expanded)
            {
                ExpandedContent.Visibility = Visibility.Collapsed;
            }
        });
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

        Island.Width = CollapsedWidth;
        Island.Height = CollapsedHeight;
        IslandRadius = CollapsedRadius;
        ExpandedContent.Opacity = 0;
        ExpandedContent.Visibility = Visibility.Collapsed;
        ApplyTopOffset();
        SetHotZone(expanded: false);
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
            HotZone.Width = CollapsedWidth + 40;
            HotZone.Height = top + CollapsedHeight + 10;
        }
    }

    private void ApplyTopOffset() => Island.Margin = new Thickness(0, _settings.Current.Notch.TopOffset, 0, 0);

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
    }

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        foreach (var t in _tabs)
        {
            t.RefreshTexts();
        }
    }
}
