using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NotchPC.App.Apps;
using NotchPC.App.Notch;
using NotchPC.Core.Layout;
using NotchPC.Core.Localization;
using NotchPC.Platform.Shell;

namespace NotchPC.App.QuickSettings;

/// <summary>Quick settings tab of the notch.</summary>
public partial class QuickSettingsPanel : UserControl
{
    public QuickSettingsPanel()
    {
        InitializeComponent();
    }

    private bool _busy;
    private string? _dragOrbId;
    private Point _dragStart;
    private bool _isDraggingOrb;
    private Popup? _ghostPopup;
    private Border? _ghostBorder;

    /// <summary>Screenshots, snips and recordings (set by the notch).</summary>
    internal CaptureService? Capture { get; set; }

    /// <summary>Eyedropper (#HEX) picker callback (set by the app via the notch).</summary>
    internal Action? PickColor { get; set; }

    /// <summary>Fired when the user drags a Quick Settings button outside the Notch to pin it as a satellite orb.</summary>
    internal Action<string>? PinOrbRequested { get; set; }

    internal void RunOrbAction(string id)
    {
        switch (id)
        {
            case "record":
                OnRecord(this, new RoutedEventArgs());
                break;
            case "snip":
                _ = CaptureAsync(snip: true);
                break;
            case "screenshot":
                _ = CaptureAsync(snip: false);
                break;
            case "eyedropper":
                PickColor?.Invoke();
                break;
            case "mic":
                if (Vm is { HasMic: true } vmMic) vmMic.MicOn = !vmMic.MicOn;
                break;
            case "awake":
                if (Vm is { } vmAwake) vmAwake.KeepAwake = !vmAwake.KeepAwake;
                break;
        }
    }

    private void OnOrbDragDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string tag && tag.StartsWith("orb:", StringComparison.Ordinal))
        {
            _dragOrbId = tag.Substring(4);
            _dragStart = e.GetPosition(this);
            _isDraggingOrb = false;
        }
    }

    private void OnOrbDragMove(object sender, MouseEventArgs e)
    {
        if (_dragOrbId is null || e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement fe)
        {
            return;
        }

        var pos = e.GetPosition(this);
        if (!_isDraggingOrb)
        {
            var dx = pos.X - _dragStart.X;
            var dy = pos.Y - _dragStart.Y;
            if (Math.Sqrt(dx * dx + dy * dy) < 14)
            {
                return;
            }

            _isDraggingOrb = true;
            fe.CaptureMouse();
            ShowGhostOrb(_dragOrbId, pos);
        }

        if (_ghostPopup is not null)
        {
            _ghostPopup.HorizontalOffset = pos.X - 18;
            _ghostPopup.VerticalOffset = pos.Y - 18;

            var outside = IsOutsidePanel(pos);
            if (_ghostBorder is not null)
            {
                _ghostBorder.BorderBrush = outside
                    ? new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75))
                    : new SolidColorBrush(Color.FromArgb(0x66, 0xB4, 0x72, 0xFA));
            }
        }
    }

    private void OnOrbDragUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragOrbId is null) return;
        var orbId = _dragOrbId;
        var wasDragging = _isDraggingOrb;
        _dragOrbId = null;
        _isDraggingOrb = false;

        CloseGhostOrb();

        if (wasDragging)
        {
            if (sender is FrameworkElement fe && fe.IsMouseCaptured)
            {
                fe.ReleaseMouseCapture();
            }
            e.Handled = true; // Prevent normal button click after drag!
            if (IsOutsidePanel(e.GetPosition(this)))
            {
                PinOrbRequested?.Invoke(orbId);
            }
        }
    }

    private bool IsOutsidePanel(Point localPos) =>
        localPos.X < -18 || localPos.X > ActualWidth + 18 || localPos.Y < -24 || localPos.Y > ActualHeight + 18;

    private void ShowGhostOrb(string id, Point pos)
    {
        CloseGhostOrb();
        UIElement icon = id == "record"
            ? new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)) }
            : new TextBlock
            {
                Text = id switch
                {
                    "snip" => "\uE8C6",
                    "screenshot" => "\uE722",
                    "eyedropper" => "\uEF3C",
                    "mic" => "\uE720",
                    "awake" => "\uEC32",
                    _ => "\uE734",
                },
                FontFamily = (FontFamily)FindResource("IconFont"),
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

        _ghostBorder = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xB4, 0x72, 0xFA)),
            BorderThickness = new Thickness(1.5),
            IsHitTestVisible = false,
            Child = icon,
        };

        _ghostPopup = new Popup
        {
            AllowsTransparency = true,
            Placement = PlacementMode.Relative,
            PlacementTarget = this,
            HorizontalOffset = pos.X - 18,
            VerticalOffset = pos.Y - 18,
            IsHitTestVisible = false,
            StaysOpen = true,
            Child = _ghostBorder,
            IsOpen = true,
        };
    }

    private void CloseGhostOrb()
    {
        if (_ghostPopup is not null)
        {
            _ghostPopup.IsOpen = false;
            _ghostPopup = null;
            _ghostBorder = null;
        }
    }

    private QuickSettingsViewModel? Vm => DataContext as QuickSettingsViewModel;

    private async void OnScreenshot(object sender, RoutedEventArgs e) => await CaptureAsync(snip: false);

    private async void OnSnip(object sender, RoutedEventArgs e) => await CaptureAsync(snip: true);

    /// <summary>The notch hides itself first, so it is never in the picture.</summary>
    private async Task CaptureAsync(bool snip)
    {
        if (_busy || Capture is not { } capture || Notch is not { Monitor: { } monitor } notch)
        {
            return;
        }

        _busy = true;
        try
        {
            System.Windows.Media.Imaging.BitmapSource? image;
            await notch.HideForCaptureAsync();
            try
            {
                image = CaptureService.Capture(monitor);
                if (snip && image is not null)
                {
                    image = await new SnipWindow(image, monitor).PickAsync();
                    if (image is null)
                    {
                        return; // cancelled
                    }
                }
            }
            finally
            {
                notch.EndCapture();
            }

            var path = image is null ? null : capture.Save(image);
            notch.ShowFlash(path is null ? "\uE7BA" : "\uE722", Loc.Get(path is null ? "Flash.ScreenshotFailed" : "Flash.ScreenshotSaved"));
        }
        finally
        {
            _busy = false;
        }
    }

    private void OnRecord(object sender, RoutedEventArgs e)
    {
        if (Capture is not { } capture || Notch is not { } notch)
        {
            return;
        }

        notch.CollapseNow();
        if (!capture.ToggleRecording())
        {
            notch.ShowFlash("", Loc.Get("Flash.ShareXMissing"));
        }
    }

    private void OnPickColor(object sender, RoutedEventArgs e)
    {
        Notch?.CollapseNow();
        PickColor?.Invoke();
    }

    private NotchWindow? Notch => Window.GetWindow(this) as NotchWindow;

    private void OnToggleMute(object sender, RoutedEventArgs e) => Vm?.ToggleOutputMute();

    private void OnShowDevices(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm)
        {
            vm.ShowDevices = !vm.ShowDevices;
        }
    }

    private void OnHideDevices(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm)
        {
            vm.ShowDevices = false;
        }
    }

    private void OnSelectDevice(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is AudioDeviceItem item)
        {
            Vm?.SelectDevice(item);
        }
    }

    /// <summary>The network tile only shows the state; a click opens the Windows network settings.</summary>
    private void OnNetwork(object sender, RoutedEventArgs e)
    {
        // The click flipped the toggle; show the real state again.
        if (sender is ToggleButton tile)
        {
            BindingOperations.GetBindingExpression(tile, ToggleButton.IsCheckedProperty)?.UpdateTarget();
        }

        Notch?.CollapseNow();
        QuickSettingsViewModel.OpenSettings("ms-settings:network");
    }

    private void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string uri)
        {
            Notch?.CollapseNow();
            QuickSettingsViewModel.OpenSettings(uri);
        }
    }

    private void OnLock(object sender, RoutedEventArgs e)
    {
        Notch?.CollapseNow();
        QuickSettingsViewModel.Lock();
    }
}
