using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace NotchPC.App.Controls;

/// <summary>
/// Progress bar whose played part is a sine wave while playing and a flat line when paused (ref/Notch.jpg),
/// with a pill thumb. Click or drag to seek.
/// The wave is deliberately static: animating its phase forced a full redraw of the transparent notch window
/// every frame (~16% of a core at 30 fps), so only the short wave/flat transition is animated.
/// </summary>
public sealed class WaveProgressBar : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(WaveProgressBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty IsWavyProperty = DependencyProperty.Register(
        nameof(IsWavy), typeof(bool), typeof(WaveProgressBar),
        new PropertyMetadata(false, (d, _) => ((WaveProgressBar)d).UpdateAmplitude()));

    public static readonly DependencyProperty CanSeekProperty = DependencyProperty.Register(
        nameof(CanSeek), typeof(bool), typeof(WaveProgressBar), new PropertyMetadata(false));

    private const double WaveLength = 14;
    private const double Amplitude = 2.6;

    private readonly Rectangle _rest = new() { Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)) };
    private readonly Canvas _clip = new() { ClipToBounds = true };
    private readonly Path _wave = new() { Stroke = Brushes.White, StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round };
    private readonly Border _thumb = new() { Width = 4, Height = 14, CornerRadius = new CornerRadius(2), Background = Brushes.White };
    private readonly ScaleTransform _scale = new(1, 0);
    private readonly VisualCollection _children;
    private double _dragProgress = -1;
    private double _builtForWidth = -1;

    public WaveProgressBar()
    {
        _wave.RenderTransform = _scale;
        _clip.Children.Add(_wave);
        _children = new VisualCollection(this) { _rest, _clip, _thumb };
        Cursor = Cursors.Hand;
    }

    public event EventHandler<double>? SeekRequested;

    /// <summary>0..1.</summary>
    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>True = sine wave (playing), false = flat line (paused).</summary>
    public bool IsWavy
    {
        get => (bool)GetValue(IsWavyProperty);
        set => SetValue(IsWavyProperty, value);
    }

    public bool CanSeek
    {
        get => (bool)GetValue(CanSeekProperty);
        set => SetValue(CanSeekProperty, value);
    }

    protected override int VisualChildrenCount => _children.Count;

    protected override Visual GetVisualChild(int index) => _children[index];

    protected override Size MeasureOverride(Size availableSize)
    {
        _thumb.Measure(availableSize);
        _rest.Measure(availableSize);
        return new Size(double.IsInfinity(availableSize.Width) ? 100 : availableSize.Width, 20);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var w = finalSize.Width;
        var h = finalSize.Height;
        var p = Math.Clamp(_dragProgress >= 0 ? _dragProgress : Progress, 0, 1);
        var x = Math.Round(w * p);

        if (Math.Abs(_builtForWidth - w) > 0.5)
        {
            _wave.Data = BuildWave(w);
            _builtForWidth = w;
        }

        _clip.Arrange(new Rect(0, 0, Math.Max(0, x - 3), h));
        Canvas.SetTop(_wave, h / 2);
        _rest.Arrange(new Rect(Math.Min(w, x + 3), (h - 3) / 2, Math.Max(0, w - x - 3), 3));
        _thumb.Arrange(new Rect(Math.Clamp(x - 2, 0, Math.Max(0, w - 4)), (h - 14) / 2, 4, 14));
        return finalSize;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!CanSeek || ActualWidth <= 0)
        {
            return;
        }

        CaptureMouse();
        _dragProgress = Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1);
        InvalidateArrange();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured && ActualWidth > 0)
        {
            _dragProgress = Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1);
            InvalidateArrange();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured)
        {
            return;
        }

        ReleaseMouseCapture();
        var target = _dragProgress;
        _dragProgress = -1;
        if (target >= 0)
        {
            SetCurrentValue(ProgressProperty, target);
            SeekRequested?.Invoke(this, target);
        }

        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragProgress = -1;
        InvalidateArrange();
    }

    private static StreamGeometry BuildWave(double width)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(0, 0), isFilled: false, isClosed: false);
            var points = new List<Point>();
            for (double x = 1; x <= width; x += 1)
            {
                points.Add(new Point(x, Amplitude * Math.Sin(2 * Math.PI * x / WaveLength)));
            }

            ctx.PolyLineTo(points, isStroked: true, isSmoothJoin: true);
        }

        g.Freeze();
        return g;
    }

    private void UpdateAmplitude()
    {
        var target = IsWavy ? 1.0 : 0.0;
        if (!IsVisible)
        {
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _scale.ScaleY = target;
            return;
        }

        var a = new DoubleAnimation(target, TimeSpan.FromMilliseconds(250)) { EasingFunction = new CubicEase() };
        a.Completed += (_, _) =>
        {
            // Drop the clock once finished so nothing stays attached to the render loop.
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _scale.ScaleY = target;
        };
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }
}
