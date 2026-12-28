using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;

namespace NotchPC.App.Satellites;

/// <summary>
/// Lightweight full-screen pixel color picker (#HEX) with a floating smoked-glass loupe next to the cursor.
/// Left-click copies #RRGGBB to clipboard; Right-click or Esc cancels.
/// </summary>
internal sealed class ColorPickerWindow : Window
{
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private readonly Bitmap _snapshot;
    private readonly int _virtualLeft;
    private readonly int _virtualTop;
    private readonly Border _loupe;
    private readonly Ellipse _swatch;
    private readonly TextBlock _hexLabel;
    private readonly TextBlock _rgbLabel;
    private readonly TaskCompletionSource<(Color Color, string Hex)?> _tcs = new();
    private Color _currentColor = Colors.White;
    private string _currentHex = "#FFFFFF";

    private ColorPickerWindow(Bitmap snapshot, int vLeft, int vTop, double dipLeft, double dipTop, double dipWidth, double dipHeight)
    {
        _snapshot = snapshot;
        _virtualLeft = vLeft;
        _virtualTop = vTop;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // Catch mouse clicks everywhere
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = dipLeft;
        Top = dipTop;
        Width = dipWidth;
        Height = dipHeight;
        Cursor = Cursors.Cross;

        _swatch = new Ellipse
        {
            Width = 22,
            Height = 22,
            Stroke = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = 1.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };

        _hexLabel = new TextBlock
        {
            Text = "#FFFFFF",
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
        };

        _rgbLabel = new TextBlock
        {
            Text = "255, 255, 255",
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0x9E, 0xC0)),
        };

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(_hexLabel);
        textStack.Children.Add(_rgbLabel);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_swatch);
        row.Children.Add(textStack);

        _loupe = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10, 7, 12, 7),
            Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x0C, 0x09, 0x16)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, 0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1.2),
            IsHitTestVisible = false,
            Child = row,
        };

        var canvas = new Canvas();
        canvas.Children.Add(_loupe);
        Content = canvas;

        MouseMove += (_, e) => UpdateSample(e.GetPosition(this));
        MouseLeftButtonDown += (_, _) =>
        {
            _tcs.TrySetResult((_currentColor, _currentHex));
            Close();
        };
        MouseRightButtonDown += (_, _) =>
        {
            _tcs.TrySetResult(null);
            Close();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _tcs.TrySetResult(null);
                Close();
            }
        };
        Closed += (_, _) =>
        {
            _tcs.TrySetResult(null);
            _snapshot.Dispose();
        };
    }

    public static async Task<(Color Color, string Hex)?> PickAsync()
    {
        var vLeft = (int)SystemParameters.VirtualScreenLeft;
        var vTop = (int)SystemParameters.VirtualScreenTop;

        // Capture full virtual desktop in physical pixels
        var screens = System.Windows.Forms.Screen.AllScreens;
        int minX = screens.Min(s => s.Bounds.Left);
        int minY = screens.Min(s => s.Bounds.Top);
        int maxX = screens.Max(s => s.Bounds.Right);
        int maxY = screens.Max(s => s.Bounds.Bottom);
        int w = Math.Max(1, maxX - minX);
        int h = Math.Max(1, maxY - minY);

        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(minX, minY, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
        }

        var win = new ColorPickerWindow(
            bmp,
            minX,
            minY,
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight
        );
        win.Show();
        win.Activate();
        win.UpdateSample(new Point(200, 200));
        return await win._tcs.Task;
    }

    private void UpdateSample(Point dipPos)
    {
        if (GetCursorPos(out var pt))
        {
            int sx = Math.Clamp(pt.X - _virtualLeft, 0, _snapshot.Width - 1);
            int sy = Math.Clamp(pt.Y - _virtualTop, 0, _snapshot.Height - 1);
            var px = _snapshot.GetPixel(sx, sy);
            _currentColor = Color.FromRgb(px.R, px.G, px.B);
            _currentHex = $"#{px.R:X2}{px.G:X2}{px.B:X2}";

            _swatch.Fill = new SolidColorBrush(_currentColor);
            _hexLabel.Text = _currentHex;
            _rgbLabel.Text = $"{px.R}, {px.G}, {px.B}";
        }

        double lx = dipPos.X + 20;
        double ly = dipPos.Y + 20;
        if (lx + 155 > Width) lx = dipPos.X - 165;
        if (ly + 60 > Height) ly = dipPos.Y - 65;
        Canvas.SetLeft(_loupe, lx);
        Canvas.SetTop(_loupe, ly);
    }
}
