using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using NotchPC.Core.Layout;
using NotchPC.Core.Localization;
using NotchPC.Platform.Shell;

namespace NotchPC.App.Widgets;

/// <summary>
/// Transparent, borderless window hosting one widget card on the desktop (below all normal windows, see
/// <see cref="DesktopPinner"/>). Drag anywhere on the card to move it (unless widgets are locked).
/// </summary>
internal sealed class DesktopWidgetWindow : Window
{
    public const double CardWidth = 230;

    private readonly DesktopPinner _pinner;
    private readonly Func<bool> _isLocked;
    private IntPtr _hwnd;
    private ScreenRect? _pendingRect;
    private bool _onScreen;

    public DesktopWidgetWindow(string id, FrameworkElement content, WidgetViewModel viewModel, DesktopPinner pinner, Func<bool> isLocked)
    {
        Id = id;
        ViewModel = viewModel;
        _pinner = pinner;
        _isLocked = isLocked;

        Title = "NotchPC widget " + id;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        FontFamily = (System.Windows.Media.FontFamily)FindResource("UiFont");

        content.DataContext = viewModel;
        Content = new Border
        {
            Width = CardWidth,
            CornerRadius = new CornerRadius(16),
            Background = (System.Windows.Media.Brush)FindResource("WidgetBackground"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("WidgetBorder"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 12, 14, 12),
            Child = content,
        };

        viewModel.RecheckOnScreen = CheckOnScreen;
        UpdateDragHint();
        Loc.CultureChanged += (_, _) => UpdateDragHint();
    }

    /// <summary>The user dropped the widget somewhere else.</summary>
    public event EventHandler? MovedByUser;

    public string Id { get; }

    public WidgetViewModel ViewModel { get; }

    public ScreenRect? Bounds => _hwnd == IntPtr.Zero ? null : WindowHelper.GetBounds(_hwnd);

    public void PlaceAt(ScreenRect rect)
    {
        if (_hwnd == IntPtr.Zero)
        {
            _pendingRect = rect;
            return;
        }

        // Keep our own size (SizeToContent): move only.
        var current = WindowHelper.GetBounds(_hwnd);
        var moved = current is { } c ? ScreenRect.FromSize(rect.Left, rect.Top, c.Width, c.Height) : rect;
        if (current != moved)
        {
            WindowHelper.Place(_hwnd, moved);
        }
    }

    /// <summary>Re-evaluates whether the card can be seen and tells the view model. Returns the new state.</summary>
    public bool CheckOnScreen(bool sessionLocked = false)
    {
        var on = !sessionLocked && _hwnd != IntPtr.Zero && IsVisible && DesktopPinner.IsUncovered(_hwnd);
        if (on != _onScreen)
        {
            _onScreen = on;
            ViewModel.SetOnScreen(on);
        }

        return on;
    }

    public void UpdateDragHint() => ToolTip = _isLocked() ? null : Loc.Get("Widget.DragHint");

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        _pinner.Register(_hwnd);
        if (_pendingRect is { } r)
        {
            _pendingRect = null;
            PlaceAt(r);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled || _isLocked())
        {
            return;
        }

        var before = Bounds;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        if (Bounds != before)
        {
            MovedByUser?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _pinner.Unregister(_hwnd);
        ViewModel.SetOnScreen(false);
        ViewModel.RecheckOnScreen = null;
        base.OnClosed(e);
    }

    private bool CheckOnScreen() => CheckOnScreen(sessionLocked: false);

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        _pinner.HandleMessage(hwnd, msg, lParam);
        return IntPtr.Zero;
    }
}
