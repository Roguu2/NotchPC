using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using NotchPC.App.Apps;
using NotchPC.App.Infrastructure;
using NotchPC.App.Notch;
using NotchPC.App.QuickSettings;
using NotchPC.Platform.Shell;

namespace NotchPC.App.Satellites;

/// <summary>
/// Full-width transparent horizontal rail aligned with the Notch.
/// Each pinned action orb has its own independent horizontal offset (left or right of the Notch, anywhere along the top bar!),
/// stays laser-level with the Notch, dynamically glides aside whenever the Notch expands, and can be dragged individually
/// onto the Notch to unpin it. Dynamic pills (Download speed, Wellness "Woda · Oczy", Color #HEX) appear cleanly beside the Notch.
/// </summary>
internal sealed class SatelliteOrbsWindow : Window, IDisposable
{
    public static readonly string[] SupportedOrbIds = ["record", "snip", "screenshot", "eyedropper", "mic", "awake"];

    private const double OrbSize = 32.0;
    private const double OrbTopInRail = 4.0;
    private const double RailHeight = 40.0;
    private const double DownloadStartThresholdBytesPerSec = 5_000_000; // 5.0 MB/s sustained (ignores YouTube/web bursts)
    private const double DownloadStopThresholdBytesPerSec = 800_000;    // 0.8 MB/s
    private const int WmHotkey = 0x0312;
    private const int ColorHotkeyId = 0xC010;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint VkC = 0x43;
    private static readonly TimeSpan WellnessInterval = TimeSpan.FromMinutes(50);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public event EventHandler? ColorPickerRequested;
    public event EventHandler<string>? ActionRequested;

    private readonly SettingsService _settings;
    private readonly NotchWindow _notch;
    private readonly FullscreenWatcher _fullscreen;
    private readonly QuickSettingsViewModel _quick;
    private readonly CaptureService _capture;
    private readonly Canvas _canvas;
    private readonly Dictionary<string, (Border Orb, TextBlock? Glyph)> _pinnedVisuals = new(StringComparer.Ordinal);
    private IntPtr _hwnd;

    // Dynamic pills container (Download / Wellness / Color) docked cleanly to the right of the Notch
    private readonly StackPanel _dynamicRow;
    private readonly Border _dlOrb;
    private readonly TextBlock _dlIcon;
    private readonly TextBlock _dlText;
    private readonly DispatcherTimer _netTimer;
    private readonly Dictionary<string, long> _lastBytesByAdapter = new(StringComparer.Ordinal);
    private DateTime _lastNetSample = DateTime.UtcNow;
    private double _smoothedBytesPerSec;
    private int _highSpeedTicks;
    private int _lowSpeedTicks;
    private bool _downloadActive;
    private readonly DispatcherTimer _dlHideTimer;

    private readonly Border _wellOrb;
    private readonly TextBlock _wellIcon;
    private readonly TextBlock _wellLabel;
    private readonly DispatcherTimer _wellTimer;
    private bool _wellnessVisible;

    private readonly Border _colorOrb;
    private readonly Ellipse _colorDot;
    private readonly TextBlock _colorText;
    private readonly DispatcherTimer _colorHideTimer;
    private string? _lastHex;

    // Per-orb drag state
    private Point _dragStartLocal;
    private bool _dragging;
    private string? _draggingPinnedId;
    private Popup? _dragGhostPopup;
    private Border? _dragGhostBorder;
    private bool _overTrash;
    private bool _fullscreenHidden;
    private bool _disposed;

    public SatelliteOrbsWindow(SettingsService settings, NotchWindow notch, QuickSettingsViewModel quick, CaptureService capture)
    {
        _settings = settings;
        _notch = notch;
        _fullscreen = notch.Fullscreen;
        _quick = quick;
        _capture = capture;

        Title = "NotchPC Satellites";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent; // Empty canvas areas are 100% click-through!
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        Height = RailHeight;
        FontFamily = (FontFamily)FindResource("UiFont");

        _canvas = new Canvas { Background = null };
        Content = _canvas;

        // --- Dynamic Pills Row (Download / Wellness / Color) ---
        _dynamicRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Canvas.SetTop(_dynamicRow, OrbTopInRail);
        _canvas.Children.Add(_dynamicRow);

        _dlIcon = new TextBlock
        {
            Text = "\uE896",
            FontFamily = (FontFamily)FindResource("IconFont"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)),
            Margin = new Thickness(0, 0, 6, 0),
        };
        _dlText = new TextBlock
        {
            Text = "0.0 MB/s",
            FontFamily = (FontFamily)FindResource("MonoFont"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)FindResource("IslandForeground"),
        };
        _dlOrb = CreatePillOrb(new StackPanel { Orientation = Orientation.Horizontal, Children = { _dlIcon, _dlText } }, "Pobieranie w tle");
        _dlOrb.Visibility = Visibility.Collapsed;
        _dynamicRow.Children.Add(_dlOrb);

        _wellIcon = new TextBlock
        {
            Text = "\uE706",
            FontFamily = (FontFamily)FindResource("IconFont"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)),
        };
        _wellLabel = new TextBlock
        {
            Text = "Woda · Oczy",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)FindResource("IslandForeground"),
            Margin = new Thickness(6, 0, 0, 0),
        };
        _wellOrb = CreatePillOrb(new StackPanel { Orientation = Orientation.Horizontal, Children = { _wellIcon, _wellLabel } }, "Czas na łyk wody i chwilę dla oczu — kliknij, aby odhaczyć");
        _wellOrb.Visibility = Visibility.Collapsed;
        _wellOrb.Cursor = Cursors.Hand;
        _wellOrb.MouseLeftButtonUp += OnWellnessClicked;
        _dynamicRow.Children.Add(_wellOrb);

        _colorDot = new Ellipse
        {
            Width = 12,
            Height = 12,
            Stroke = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0),
        };
        _colorText = new TextBlock
        {
            Text = "#B472FA",
            FontFamily = (FontFamily)FindResource("MonoFont"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)FindResource("IslandForeground"),
        };
        _colorOrb = CreatePillOrb(new StackPanel { Orientation = Orientation.Horizontal, Children = { _colorDot, _colorText } }, "Skopiowano #HEX — kliknij, aby skopiować ponownie");
        _colorOrb.Visibility = Visibility.Collapsed;
        _colorOrb.Cursor = Cursors.Hand;
        _colorOrb.MouseLeftButtonUp += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_lastHex))
            {
                try { System.Windows.Clipboard.SetText(_lastHex); } catch { }
            }
        };
        _dynamicRow.Children.Add(_colorOrb);

        // Timers
        _dlHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        _dlHideTimer.Tick += (_, _) =>
        {
            _dlHideTimer.Stop();
            HideOrb(_dlOrb);
        };

        _colorHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
        _colorHideTimer.Tick += (_, _) =>
        {
            _colorHideTimer.Stop();
            HideOrb(_colorOrb);
        };

        _netTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _netTimer.Tick += (_, _) => SampleNetwork();
        _netTimer.Start();

        _wellTimer = new DispatcherTimer { Interval = WellnessInterval };
        _wellTimer.Tick += (_, _) => TriggerWellnessReminder();
        _wellTimer.Start();

        _fullscreen.Changed += OnFullscreenChanged;
        _notch.IslandLayoutChanged += (_, _) => LayoutAllOrbs();
        _notch.TuckedChanged += OnNotchTuckedChanged;
        _settings.Changed += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            RebuildPinnedOrbs();
            SyncWindowVisibility();
            LayoutAllOrbs();
        });
        _quick.PropertyChanged += OnQuickPropertyChanged;
        _capture.RecordingChanged += OnRecordingChanged;

        RebuildPinnedOrbs();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        WindowHelper.MakeOverlay(_hwnd, noActivate: true);
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        RegisterHotKey(_hwnd, ColorHotkeyId, ModControl | ModAlt, VkC);
        LayoutAllOrbs();
        SyncWindowVisibility();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == ColorHotkeyId)
        {
            handled = true;
            ColorPickerRequested?.Invoke(this, EventArgs.Empty);
        }
        return IntPtr.Zero;
    }

    public void PinOrb(string id)
    {
        if (!SupportedOrbIds.Contains(id)) return;
        _settings.Update(s =>
        {
            s.Notch.PinnedOrbs ??= [];
            s.Notch.PinnedOrbOffsets ??= new Dictionary<string, double>(StringComparer.Ordinal);
            if (!s.Notch.PinnedOrbs.Contains(id))
            {
                s.Notch.PinnedOrbs.Add(id);
                if (!s.Notch.PinnedOrbOffsets.ContainsKey(id))
                {
                    // Place neatly to the right of existing right-side orbs
                    double nextOffset = 116.0;
                    var existingRight = s.Notch.PinnedOrbOffsets.Values.Where(v => v >= 0).OrderBy(v => v).ToList();
                    while (existingRight.Any(v => Math.Abs(v - nextOffset) < 34.0))
                    {
                        nextOffset += 40.0;
                    }
                    s.Notch.PinnedOrbOffsets[id] = nextOffset;
                }
            }
        });
    }

    public void UnpinOrb(string id)
    {
        _settings.Update(s =>
        {
            s.Notch.PinnedOrbs?.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
            s.Notch.PinnedOrbOffsets?.Remove(id);
        });
    }

    private void RebuildPinnedOrbs()
    {
        var ids = (_settings.Current.Notch.PinnedOrbs ?? [])
            .Where(id => SupportedOrbIds.Contains(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (var (_, (orb, _)) in _pinnedVisuals)
        {
            _canvas.Children.Remove(orb);
        }
        _pinnedVisuals.Clear();

        foreach (var id in ids)
        {
            var (orb, glyph) = CreatePinnedActionOrb(id);
            _pinnedVisuals[id] = (orb, glyph);
            Canvas.SetTop(orb, OrbTopInRail);
            _canvas.Children.Add(orb);
        }

        UpdateLiveToggleVisuals();
        LayoutAllOrbs();
        SyncWindowVisibility();
    }

    private (Border Orb, TextBlock? Glyph) CreatePinnedActionOrb(string id)
    {
        UIElement icon;
        TextBlock? glyphBlock = null;
        string tooltip;

        if (id == "record")
        {
            icon = BuildRecordIcon(_capture.IsRecording);
            tooltip = "Nagrywanie ekranu — przeciągnij poziomo lub wrzuć na Notcha, aby usunąć";
        }
        else
        {
            var (glyph, tip) = id switch
            {
                "snip" => ("\uE8C6", "Wycinek ekranu — przeciągnij poziomo lub wrzuć na Notcha"),
                "screenshot" => ("\uE722", "Zrzut ekranu — przeciągnij poziomo lub wrzuć na Notcha"),
                "eyedropper" => ("\uEF3C", "Pipeta kolorów #HEX — przeciągnij poziomo lub wrzuć na Notcha"),
                "mic" => ("\uE720", "Mikrofon — kliknij, aby wyciszyć/włączyć"),
                "awake" => ("\uEC32", "Nie usypiaj komputera"),
                _ => ("\uE734", id),
            };
            glyphBlock = new TextBlock
            {
                Text = glyph,
                FontFamily = (FontFamily)FindResource("IconFont"),
                FontSize = 13.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("IslandForeground"),
            };
            icon = glyphBlock;
            tooltip = tip;
        }

        var orb = new Border
        {
            Width = OrbSize,
            Height = OrbSize,
            CornerRadius = new CornerRadius(OrbSize / 2.0),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Child = icon,
        };
        orb.SetResourceReference(Border.BackgroundProperty, "IslandBackground");
        orb.SetResourceReference(Border.BorderBrushProperty, "IslandBorder");

        var menu = new ContextMenu();
        var unpinItem = new MenuItem { Header = "Odepnij kulkę" };
        unpinItem.Click += (_, _) => UnpinOrb(id);
        menu.Items.Add(unpinItem);
        orb.ContextMenu = menu;

        AttachSingleOrbDrag(orb, id);
        return (orb, glyphBlock);
    }

    private void AttachSingleOrbDrag(Border orb, string id)
    {
        orb.MouseLeftButtonDown += (_, e) =>
        {
            _dragging = false;
            _draggingPinnedId = id;
            _overTrash = false;
            _dragStartLocal = e.GetPosition(this);
            orb.CaptureMouse();
        };

        orb.MouseMove += (_, e) =>
        {
            if (!orb.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed || _draggingPinnedId != id) return;
            var localPos = e.GetPosition(this);
            var dx = localPos.X - _dragStartLocal.X;
            var dy = localPos.Y - _dragStartLocal.Y;

            if (!_dragging && Math.Sqrt(dx * dx + dy * dy) > 6)
            {
                _dragging = true;
                orb.Opacity = 0.25;
                ShowSingleOrbGhost(id, localPos);
                _notch.SetOrbTrashMode(active: true, hovered: false);
            }

            if (_dragging && _dragGhostPopup is not null)
            {
                _dragGhostPopup.HorizontalOffset = localPos.X - 16;
                _dragGhostPopup.VerticalOffset = localPos.Y - 16;

                var screenPt = PointToScreen(localPos);
                var nowOver = _notch.IsScreenPointOverIsland(screenPt);
                if (nowOver != _overTrash)
                {
                    _overTrash = nowOver;
                    _notch.SetOrbTrashMode(active: true, hovered: _overTrash);
                    if (_dragGhostBorder is not null)
                    {
                        _dragGhostBorder.Opacity = _overTrash ? 0.55 : 1.0;
                        _dragGhostBorder.BorderBrush = _overTrash
                            ? new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A))
                            : new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75));
                    }
                }
            }
        };

        orb.MouseLeftButtonUp += (_, e) =>
        {
            if (orb.IsMouseCaptured) orb.ReleaseMouseCapture();
            var wasDragging = _dragging;
            var shouldDelete = wasDragging && _overTrash;
            _dragging = false;
            _draggingPinnedId = null;
            _overTrash = false;
            CloseSingleOrbGhost();
            _notch.SetOrbTrashMode(active: false, hovered: false);
            orb.Opacity = 1.0;

            if (!wasDragging)
            {
                ActionRequested?.Invoke(this, id);
                return;
            }

            if (shouldDelete)
            {
                UnpinOrb(id);
                return;
            }

            // Save ONLY this single orb's independent horizontal offset from the Notch center!
            var localX = e.GetPosition(this).X;
            var notchCenterInRail = _notch.IslandCenterDip - Left;
            var newOffset = localX - notchCenterInRail;

            // Keep outside the idle notch pill so it sits cleanly on left or right
            if (Math.Abs(newOffset) < 110.0)
            {
                newOffset = newOffset < 0 ? -116.0 : 116.0;
            }

            _settings.Update(s =>
            {
                s.Notch.PinnedOrbOffsets ??= new Dictionary<string, double>(StringComparer.Ordinal);
                s.Notch.PinnedOrbOffsets[id] = Math.Round(newOffset, 1);
            });
            LayoutAllOrbs();
        };
    }

    private void ShowSingleOrbGhost(string id, Point pos)
    {
        CloseSingleOrbGhost();
        UIElement icon = id == "record"
            ? BuildRecordIcon(_capture.IsRecording)
            : new TextBlock
            {
                Text = id switch
                {
                    "snip" => "\uE8C6",
                    "screenshot" => "\uE722",
                    "eyedropper" => "\uEF3C",
                    "mic" => _quick.MicOn ? "\uE720" : "\uEC54",
                    "awake" => "\uEC32",
                    _ => "\uE734",
                },
                FontFamily = (FontFamily)FindResource("IconFont"),
                FontSize = 13.5,
                Foreground = (Brush)FindResource("IslandForeground"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

        _dragGhostBorder = new Border
        {
            Width = OrbSize,
            Height = OrbSize,
            CornerRadius = new CornerRadius(OrbSize / 2.0),
            Background = new SolidColorBrush(Color.FromArgb(0xDC, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1.4),
            IsHitTestVisible = false,
            Child = icon,
        };

        _dragGhostPopup = new Popup
        {
            AllowsTransparency = true,
            Placement = PlacementMode.Relative,
            PlacementTarget = this,
            HorizontalOffset = pos.X - 16,
            VerticalOffset = pos.Y - 16,
            IsHitTestVisible = false,
            StaysOpen = true,
            Child = _dragGhostBorder,
            IsOpen = true,
        };
    }

    private void CloseSingleOrbGhost()
    {
        if (_dragGhostPopup is not null)
        {
            _dragGhostPopup.IsOpen = false;
            _dragGhostPopup = null;
            _dragGhostBorder = null;
        }
    }

    private static UIElement BuildRecordIcon(bool isRecording)
    {
        var red = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A));
        if (!isRecording)
        {
            return new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = red,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        var bars = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        bars.Children.Add(new Rectangle { Width = 3.2, Height = 11, RadiusX = 1.4, RadiusY = 1.4, Fill = red, Margin = new Thickness(0, 0, 2.8, 0) });
        bars.Children.Add(new Rectangle { Width = 3.2, Height = 11, RadiusX = 1.4, RadiusY = 1.4, Fill = red });
        return bars;
    }

    private void OnRecordingChanged(object? sender, bool isRecording) =>
        Dispatcher.BeginInvoke(() =>
        {
            UpdateLiveToggleVisuals();
            SyncWindowVisibility();
        });

    private void OnQuickPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(QuickSettingsViewModel.MicOn) or nameof(QuickSettingsViewModel.KeepAwake))
        {
            Dispatcher.BeginInvoke(UpdateLiveToggleVisuals);
        }
    }

    private void UpdateLiveToggleVisuals()
    {
        if (_pinnedVisuals.TryGetValue("record", out var rec))
        {
            rec.Orb.Child = BuildRecordIcon(_capture.IsRecording);
            if (_capture.IsRecording)
            {
                rec.Orb.BorderBrush = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0x45, 0x3A));
            }
            else
            {
                rec.Orb.SetResourceReference(Border.BorderBrushProperty, "IslandBorder");
            }
        }

        if (_pinnedVisuals.TryGetValue("mic", out var mic) && mic.Glyph is not null)
        {
            mic.Glyph.Text = _quick.MicOn ? "\uE720" : "\uEC54";
            mic.Glyph.Foreground = _quick.MicOn
                ? (Brush)FindResource("IslandForeground")
                : new SolidColorBrush(Color.FromRgb(0xF4, 0x6B, 0x7E));
        }

        if (_pinnedVisuals.TryGetValue("awake", out var awake) && awake.Glyph is not null)
        {
            awake.Glyph.Foreground = _quick.KeepAwake
                ? new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75))
                : (Brush)FindResource("IslandForeground");
        }
    }

    private static Border CreatePillOrb(UIElement content, string tooltip)
    {
        var orb = new Border
        {
            Height = OrbSize,
            CornerRadius = new CornerRadius(OrbSize / 2.0),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 0, 12, 0),
            Margin = new Thickness(4, 0, 4, 0),
            ToolTip = tooltip,
            Opacity = 0,
            Child = content,
        };
        orb.SetResourceReference(Border.BackgroundProperty, "IslandBackground");
        orb.SetResourceReference(Border.BorderBrushProperty, "IslandBorder");
        return orb;
    }

    public void ShowColorCopied(Color color, string hex)
    {
        _lastHex = hex;
        _colorDot.Fill = new SolidColorBrush(color);
        _colorText.Text = $"{hex} ✓";
        _colorHideTimer.Stop();
        ShowOrb(_colorOrb);
        _colorHideTimer.Start();
    }

    public void ShowPreviewDemo()
    {
        TriggerWellnessReminder(force: true);
        _dlHideTimer.Stop();
        _dlIcon.Text = "\uE896";
        _dlIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
        _dlText.Text = "42.8 MB/s";
        ShowOrb(_dlOrb);
        _dlHideTimer.Start();
    }

    private void TriggerWellnessReminder(bool force = false)
    {
        if (!force && (_fullscreenHidden || _fullscreen.IsFullscreen)) return;
        _wellnessVisible = true;
        _wellIcon.Text = "\uE706";
        _wellIcon.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75));
        _wellLabel.Text = "Woda · Oczy";
        ShowOrb(_wellOrb);
    }

    private void OnWellnessClicked(object sender, MouseButtonEventArgs e)
    {
        if (!_wellnessVisible) return;
        _wellnessVisible = false;
        _wellIcon.Text = "\uE73E";
        _wellIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x5C, 0xD6, 0xA0));
        _wellLabel.Text = "Super!";

        _wellTimer.Stop();
        _wellTimer.Start();

        var hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(950) };
        hide.Tick += (_, _) =>
        {
            hide.Stop();
            HideOrb(_wellOrb);
        };
        hide.Start();
    }

    private static bool IsPhysicalAdapter(NetworkInterface ni)
    {
        if (ni.OperationalStatus != OperationalStatus.Up) return false;
        if (ni.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)) return false;

        var desc = ni.Description ?? "";
        var name = ni.Name ?? "";
        string[] virtualKeywords = ["virtual", "hyper-v", "vethernet", "wsl", "loopback", "tap-", "tun", "vmware", "virtualbox", "bluetooth", "npcap", "miniport", "zerotier", "tailscale", "hamachi", "radmin"];
        foreach (var kw in virtualKeywords)
        {
            if (desc.Contains(kw, StringComparison.OrdinalIgnoreCase) || name.Contains(kw, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    private void SampleNetwork()
    {
        if (_disposed) return;

        var now = DateTime.UtcNow;
        var elapsed = (now - _lastNetSample).TotalSeconds;
        _lastNetSample = now;

        double maxAdapterBytesPerSec = 0;
        bool hadPrevious = false;

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (!IsPhysicalAdapter(ni)) continue;
                var rx = ni.GetIPStatistics().BytesReceived;
                if (_lastBytesByAdapter.TryGetValue(ni.Id, out var prev))
                {
                    hadPrevious = true;
                    if (elapsed > 0.25 && rx >= prev)
                    {
                        var bps = (rx - prev) / elapsed;
                        if (bps < 2_500_000_000 && bps > maxAdapterBytesPerSec)
                        {
                            maxAdapterBytesPerSec = bps;
                        }
                    }
                }
                _lastBytesByAdapter[ni.Id] = rx;
            }
        }
        catch
        {
            return;
        }

        if (!hadPrevious || elapsed <= 0.25) return;

        _smoothedBytesPerSec = _smoothedBytesPerSec <= 0
            ? maxAdapterBytesPerSec
            : (_smoothedBytesPerSec * 0.35 + maxAdapterBytesPerSec * 0.65);

        var bytesPerSec = _smoothedBytesPerSec;

        if (bytesPerSec >= DownloadStartThresholdBytesPerSec)
        {
            _lowSpeedTicks = 0;
            _highSpeedTicks++;
            if (_highSpeedTicks >= 4)
            {
                _downloadActive = true;
                _dlHideTimer.Stop();
                _dlIcon.Text = "\uE896";
                _dlIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                _dlText.Text = $"{bytesPerSec / (1024.0 * 1024.0):0.0} MB/s";
                if (!_fullscreenHidden) ShowOrb(_dlOrb);
            }
        }
        else if (_downloadActive)
        {
            if (bytesPerSec <= DownloadStopThresholdBytesPerSec)
            {
                _lowSpeedTicks++;
                if (_lowSpeedTicks >= 2)
                {
                    _downloadActive = false;
                    _highSpeedTicks = 0;
                    _lowSpeedTicks = 0;
                    _smoothedBytesPerSec = 0;
                    _dlIcon.Text = "\uE73E";
                    _dlIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x5C, 0xD6, 0xA0));
                    _dlText.Text = "Gotowe";
                    _dlHideTimer.Stop();
                    _dlHideTimer.Start();
                }
            }
            else
            {
                _dlText.Text = $"{bytesPerSec / (1024.0 * 1024.0):0.0} MB/s";
            }
        }
        else
        {
            _highSpeedTicks = 0;
        }
    }

    private bool HasAnyVisibleOrb =>
        _pinnedVisuals.Values.Any(v => v.Orb.Visibility == Visibility.Visible) ||
        _dlOrb.Visibility == Visibility.Visible ||
        _wellOrb.Visibility == Visibility.Visible ||
        _colorOrb.Visibility == Visibility.Visible;

    private void OnNotchTuckedChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(SyncWindowVisibility);
    }

    private void SyncWindowVisibility()
    {
        if (_disposed) return;

        var tucked = _notch.IsTucked;
        foreach (var (id, (orb, _)) in _pinnedVisuals)
        {
            var showOrb = !tucked || (id == "record" && _capture.IsRecording);
            orb.Visibility = showOrb ? Visibility.Visible : Visibility.Collapsed;
        }

        if (!_fullscreenHidden && HasAnyVisibleOrb)
        {
            if (!IsVisible) Show();
            LayoutAllOrbs();
        }
        else if (IsVisible)
        {
            Hide();
        }
    }

    private void ShowOrb(Border orb)
    {
        orb.Visibility = Visibility.Visible;
        SyncWindowVisibility();
        orb.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(220)));
        LayoutAllOrbs();
    }

    private void HideOrb(Border orb)
    {
        var anim = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
        anim.Completed += (_, _) =>
        {
            orb.Visibility = Visibility.Collapsed;
            SyncWindowVisibility();
        };
        orb.BeginAnimation(OpacityProperty, anim);
    }

    private void OnFullscreenChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _fullscreenHidden = _fullscreen.IsFullscreen && _settings.Current.Notch.HideOnFullscreen;
            SyncWindowVisibility();
        });
    }

    public void LayoutAllOrbs()
    {
        if (_disposed || !HasAnyVisibleOrb || _fullscreenHidden) return;

        // Span the full width of the monitor hosting the Notch, aligned vertically with the Notch pill
        var notchCenter = _notch.IslandCenterDip;
        var monWidth = SystemParameters.PrimaryScreenWidth;
        var monLeft = 0.0;
        if (_notch.Monitor is { } mon)
        {
            var scale = VisualTreeHelper.GetDpi(_notch).DpiScaleX;
            monLeft = mon.Bounds.Left / scale;
            monWidth = mon.Bounds.Width / scale;
        }

        var targetTop = _notch.Top + _settings.Current.Notch.TopOffset - OrbTopInRail;
        // NEVER touch Window bounds unless they actually changed (avoids costly 2560px layered-window reallocation at 60 FPS!)
        if (Math.Abs(Left - monLeft) > 0.5) Left = monLeft;
        if (Math.Abs(Top - targetTop) > 0.5) Top = targetTop;
        if (Math.Abs(Width - monWidth) > 0.5) Width = monWidth;
        if (Math.Abs(Height - RailHeight) > 0.5) Height = RailHeight;

        var centerX = notchCenter - monLeft;
        var islandLeftX = _notch.IslandLeftDip - monLeft;
        var islandRightX = _notch.IslandRightDip - monLeft;

        var offsets = _settings.Current.Notch.PinnedOrbOffsets ?? new Dictionary<string, double>();
        double defaultRight = 116.0;

        var leftOrbs = new List<(Border Orb, double DesiredX)>();
        var rightOrbs = new List<(Border Orb, double DesiredX)>();

        foreach (var (id, (orb, _)) in _pinnedVisuals)
        {
            double off = offsets.TryGetValue(id, out var saved) ? saved : defaultRight;
            if (!offsets.ContainsKey(id)) defaultRight += 40.0;

            var desiredLeft = centerX + off - OrbSize / 2.0;
            if (off < 0) leftOrbs.Add((orb, desiredLeft));
            else rightOrbs.Add((orb, desiredLeft));
        }

        static void MoveIfChanged(UIElement el, double targetX)
        {
            var cur = Canvas.GetLeft(el);
            if (double.IsNaN(cur) || Math.Abs(cur - targetX) > 0.5)
            {
                Canvas.SetLeft(el, targetX);
            }
        }

        double maxRightAllowed = islandLeftX - 10.0;
        foreach (var (orb, desiredX) in leftOrbs.OrderByDescending(o => o.DesiredX))
        {
            var x = Math.Min(desiredX, maxRightAllowed - OrbSize);
            x = Math.Max(8.0, x);
            MoveIfChanged(orb, x);
            maxRightAllowed = x - 8.0;
        }

        double minLeftAllowed = islandRightX + 10.0;
        foreach (var (orb, desiredX) in rightOrbs.OrderBy(o => o.DesiredX))
        {
            var x = Math.Max(desiredX, minLeftAllowed);
            x = Math.Min(monWidth - OrbSize - 8.0, x);
            MoveIfChanged(orb, x);
            minLeftAllowed = x + OrbSize + 8.0;
        }

        double dynamicX = islandRightX + 10.0;
        foreach (var (orb, _) in rightOrbs)
        {
            var ox = Canvas.GetLeft(orb);
            if (ox >= dynamicX - 6 && ox < dynamicX + 150)
            {
                dynamicX = ox + OrbSize + 8.0;
            }
        }
        MoveIfChanged(_dynamicRow, Math.Min(monWidth - 140.0, dynamicX));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseSingleOrbGhost();
        _notch.SetOrbTrashMode(active: false, hovered: false);
        if (_hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, ColorHotkeyId);
            _hwnd = IntPtr.Zero;
        }
        _netTimer.Stop();
        _wellTimer.Stop();
        _dlHideTimer.Stop();
        _colorHideTimer.Stop();
        _fullscreen.Changed -= OnFullscreenChanged;
        _notch.TuckedChanged -= OnNotchTuckedChanged;
        _quick.PropertyChanged -= OnQuickPropertyChanged;
        _capture.RecordingChanged -= OnRecordingChanged;
        Close();
    }
}
