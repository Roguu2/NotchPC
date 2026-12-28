using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NotchPC.App.Updates;

/// <summary>
/// Embedded "What's New" showcase section rendered directly inside Settings -> Updates.
/// Styled in clean neutral Windows 11 dark card tones matching the rest of SettingsWindow,
/// with 4 crisp 60 FPS looping animations that automatically pause when not visible.
/// </summary>
public sealed class WhatsNewPanel : UserControl
{
    private readonly DispatcherTimer _animTimer;
    private DateTime _startedAt = DateTime.UtcNow;

    // Stage 1: Umbra Smoked Glass
    private TranslateTransform? _glassSweepTransform;
    private Ellipse? _glassBhHalo;

    // Stage 2: Drag-to-Pin Orbs + In-Notch Trash + Animated Pointer
    private Border? _demoNotch;
    private Border? _demoNotchTrash;
    private Border? _demoLeftOrb;
    private Border? _demoRightOrb;
    private ScaleTransform? _demoRightScale;
    private Path? _orbsCursor;

    // Stage 3: Eyedropper (#HEX) + Crosshair Cursor + Click Ripple
    private Grid? _demoCrosshair;
    private Ellipse? _demoCrossRipple;
    private Border? _demoLoupe;
    private Ellipse? _demoLoupeDot;
    private TextBlock? _demoLoupeHex;
    private Border? _demoCopiedPill;
    private Ellipse? _demoCopiedDot;
    private TextBlock? _demoCopiedHex;

    // Stage 4: Download MB/s & Interactive Wellness Click Demo
    private TextBlock? _demoDlIcon;
    private TextBlock? _demoDlText;
    private Border? _demoDlPill;
    private Border? _demoWellPill;
    private TextBlock? _demoWellIcon;
    private TextBlock? _demoWellText;
    private Path? _wellCursor;
    private Ellipse? _wellClickRipple;

    public WhatsNewPanel()
    {
        var ver = typeof(WhatsNewPanel).Assembly.GetName().Version?.ToString(3) ?? "0.4.0";

        var root = new StackPanel();

        // Section header
        var headerRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var badge = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 2, 9, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = $"v{ver}",
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF)),
            },
        };
        var titleWrap = new StackPanel { Orientation = Orientation.Horizontal };
        titleWrap.Children.Add(new TextBlock
        {
            Text = "Co nowego w tej wersji",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF)),
        });
        titleWrap.Children.Add(badge);
        headerRow.Children.Add(titleWrap);
        root.Children.Add(headerRow);

        // 2x2 Grid of neutral Windows 11 dark cards
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var c1 = BuildCard("Motyw Umbra Smoked Glass", "Przydymione szkło OLED, gradientowa krawędź światłocienia i żywa reakcja na Kolor akcentu.", BuildUmbraStage());
        var c2 = BuildCard("Niezależne kulki Drag-to-Pin", "Wyciągaj akcje z Szybkich Ustawień na lewo lub prawo od Notcha. Odsuwają się przy rozwijaniu, a wrzutka na Notcha je usuwa.", BuildOrbsStage());
        var c3 = BuildCard("Pipeta kolorów #HEX (Ctrl+Alt+C)", "Złap kolor dowolnego piksela krzyżykiem z lupą pod kursorem — kod #HEX od razu trafia do schowka.", BuildEyedropperStage());
        var c4 = BuildCard("Pobieranie MB/s i „Woda · Oczy”", "Pigułka pobierania włącza się przy > 5 MB/s i mruga Gotowe. Przypominajkę (co 50 min) odklikujesz jednym klikiem.", BuildSatellitesStage());

        Grid.SetRow(c1, 0); Grid.SetColumn(c1, 0);
        Grid.SetRow(c2, 0); Grid.SetColumn(c2, 2);
        Grid.SetRow(c3, 2); Grid.SetColumn(c3, 0);
        Grid.SetRow(c4, 2); Grid.SetColumn(c4, 2);

        grid.Children.Add(c1);
        grid.Children.Add(c2);
        grid.Children.Add(c3);
        grid.Children.Add(c4);
        root.Children.Add(grid);

        // Compact polish note
        root.Children.Add(new TextBlock
        {
            Text = "Ponadto: usunięto 1-klatkowy przeskok przy zwijaniu Notcha, naprawiono zmianę ramki przy przełączaniu stylów oraz zoptymalizowano powiadomienia (60 FPS).",
            FontSize = 11.5,
            Margin = new Thickness(2, 10, 2, 0),
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
        });

        Content = root;

        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _animTimer.Tick += (_, _) => TickAnimations();

        IsVisibleChanged += (_, _) => SyncAnimationState();
        Loaded += (_, _) => SyncAnimationState();
        Unloaded += (_, _) => _animTimer.Stop();
    }

    private void SyncAnimationState()
    {
        if (IsVisible && IsLoaded)
        {
            _startedAt = DateTime.UtcNow;
            if (!_animTimer.IsEnabled) _animTimer.Start();
        }
        else
        {
            _animTimer.Stop();
        }
    }

    private static Path CreatePointerCursor() => new()
    {
        Data = Geometry.Parse("M 0,0 L 0,14 L 3.8,10.8 L 6.6,16 L 8.6,15 L 5.8,9.8 L 10.5,9.8 Z"),
        Fill = Brushes.White,
        Stroke = new SolidColorBrush(Color.FromRgb(0x11, 0x11, 0x14)),
        StrokeThickness = 1.1,
        IsHitTestVisible = false,
    };

    private static Border BuildCard(string title, string desc, UIElement stage)
    {
        // Neutral Windows 11 dark card matching Wpf.Ui CardControl
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12),
            Background = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
        };

        var stack = new StackPanel();
        var stageFrame = new Border
        {
            Height = 104,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 0, 9),
            Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x0E, 0x11)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = new Viewbox { Stretch = Stretch.Uniform, Child = stage },
        };
        stack.Children.Add(stageFrame);

        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
            Margin = new Thickness(0, 0, 0, 3),
        });
        stack.Children.Add(new TextBlock
        {
            Text = desc,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16,
            Foreground = new SolidColorBrush(Color.FromArgb(0xA6, 0xFF, 0xFF, 0xFF)),
        });

        card.Child = stack;
        return card;
    }

    private Canvas BuildUmbraStage()
    {
        var c = new Canvas { Width = 320, Height = 104 };

        _glassBhHalo = new Ellipse
        {
            Width = 100,
            Height = 100,
            Fill = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x88, 0xF0, 0xC9, 0x75), 0.25),
                    new GradientStop(Color.FromArgb(0x55, 0xB4, 0x72, 0xFA), 0.55),
                    new GradientStop(Color.FromArgb(0x00, 0x0E, 0x0E, 0x11), 1.0),
                },
            },
        };
        Canvas.SetLeft(_glassBhHalo, 110);
        Canvas.SetTop(_glassBhHalo, 2);
        c.Children.Add(_glassBhHalo);

        var bhCore = new Ellipse { Width = 40, Height = 40, Fill = Brushes.Black, Stroke = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)), StrokeThickness = 1.4 };
        Canvas.SetLeft(bhCore, 140);
        Canvas.SetTop(bhCore, 32);
        c.Children.Add(bhCore);

        var glassCard = new Border
        {
            Width = 196,
            Height = 56,
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromArgb(0x88, 0x12, 0x0D, 0x22)),
            BorderBrush = new LinearGradientBrush(Color.FromRgb(0xF0, 0xC9, 0x75), Color.FromRgb(0x38, 0xBD, 0xF8), 25),
            BorderThickness = new Thickness(1.2),
        };
        var inner = new Grid();
        var sweep = new Rectangle
        {
            Width = 50,
            Height = 80,
            Fill = new LinearGradientBrush(
                Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x30, 0xF5, 0xD9, 0x8E),
                0),
            RenderTransform = new TransformGroup
            {
                Children = { new SkewTransform(-22, 0), (_glassSweepTransform = new TranslateTransform(-110, 0)) },
            },
        };
        inner.Children.Add(sweep);
        inner.Children.Add(new TextBlock
        {
            Text = "UMBRA SMOKED GLASS",
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        glassCard.Child = inner;
        Canvas.SetLeft(glassCard, 62);
        Canvas.SetTop(glassCard, 24);
        c.Children.Add(glassCard);

        return c;
    }

    private Canvas BuildOrbsStage()
    {
        var c = new Canvas { Width = 320, Height = 104 };

        _demoNotch = new Border
        {
            Width = 110,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x18, 0x18, 0x1C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
        };
        _demoNotchTrash = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0xA0, 0x52, 0x0D, 0x1A)),
            Opacity = 0,
            Child = new TextBlock
            {
                Text = "\uE74D",
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x6E)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        _demoNotch.Child = _demoNotchTrash;
        Canvas.SetLeft(_demoNotch, 105);
        Canvas.SetTop(_demoNotch, 38);
        c.Children.Add(_demoNotch);

        _demoLeftOrb = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1A, 0x1A, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x45, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)) },
        };
        Canvas.SetLeft(_demoLeftOrb, 66);
        Canvas.SetTop(_demoLeftOrb, 38);
        c.Children.Add(_demoLeftOrb);

        _demoRightScale = new ScaleTransform(1, 1);
        _demoRightOrb = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _demoRightScale,
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1A, 0x1A, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = "\uEF3C",
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 12,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        Canvas.SetLeft(_demoRightOrb, 226);
        Canvas.SetTop(_demoRightOrb, 38);
        c.Children.Add(_demoRightOrb);

        _orbsCursor = CreatePointerCursor();
        _orbsCursor.Opacity = 0;
        Canvas.SetLeft(_orbsCursor, 244);
        Canvas.SetTop(_orbsCursor, 74);
        c.Children.Add(_orbsCursor);

        return c;
    }

    private Canvas BuildEyedropperStage()
    {
        var c = new Canvas { Width = 320, Height = 104 };

        (double X, Color Col)[] swatches =
        [
            (46, Color.FromRgb(0xB4, 0x72, 0xFA)),
            (130, Color.FromRgb(0xE8, 0xB9, 0x5C)),
            (214, Color.FromRgb(0x38, 0xBD, 0xF8)),
        ];
        foreach (var (x, col) in swatches)
        {
            var tile = new Border
            {
                Width = 58,
                Height = 34,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(col),
                Opacity = 0.9,
            };
            Canvas.SetLeft(tile, x);
            Canvas.SetTop(tile, 58);
            c.Children.Add(tile);
        }

        _demoCrossRipple = new Ellipse
        {
            Width = 22,
            Height = 22,
            Stroke = Brushes.White,
            StrokeThickness = 1.5,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        Canvas.SetLeft(_demoCrossRipple, 64);
        Canvas.SetTop(_demoCrossRipple, 64);
        c.Children.Add(_demoCrossRipple);

        _demoCrosshair = new Grid { Width = 18, Height = 18, IsHitTestVisible = false };
        _demoCrosshair.Children.Add(new Rectangle { Width = 16, Height = 1.6, Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 0.35 });
        _demoCrosshair.Children.Add(new Rectangle { Width = 1.6, Height = 16, Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 0.35 });
        Canvas.SetLeft(_demoCrosshair, 66);
        Canvas.SetTop(_demoCrosshair, 66);
        c.Children.Add(_demoCrosshair);

        _demoLoupeDot = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(0xB4, 0x72, 0xFA)), Margin = new Thickness(0, 0, 7, 0) };
        _demoLoupeHex = new TextBlock
        {
            Text = "#B472FA",
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _demoLoupe = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 4, 10, 4),
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x1A, 0x1A, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoLoupeDot, _demoLoupeHex } },
        };
        Canvas.SetLeft(_demoLoupe, 36);
        Canvas.SetTop(_demoLoupe, 14);
        c.Children.Add(_demoLoupe);

        _demoCopiedDot = new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.FromRgb(0xB4, 0x72, 0xFA)), Margin = new Thickness(0, 0, 6, 0) };
        _demoCopiedHex = new TextBlock
        {
            Text = "#B472FA ✓",
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x5C, 0xD6, 0xA0)),
        };
        _demoCopiedPill = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 4, 9, 4),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1A, 0x1A, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x77, 0x5C, 0xD6, 0xA0)),
            BorderThickness = new Thickness(1),
            Opacity = 0,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoCopiedDot, _demoCopiedHex } },
        };
        Canvas.SetLeft(_demoCopiedPill, 204);
        Canvas.SetTop(_demoCopiedPill, 14);
        c.Children.Add(_demoCopiedPill);

        return c;
    }

    private Canvas BuildSatellitesStage()
    {
        var c = new Canvas { Width = 320, Height = 104 };

        _demoDlIcon = new TextBlock
        {
            Text = "\uE896",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        _demoDlText = new TextBlock
        {
            Text = "98,4 MB/s",
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _demoDlPill = new Border
        {
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10, 0, 11, 0),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1A, 0x1A, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x38, 0xBD, 0xF8)),
            BorderThickness = new Thickness(1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoDlIcon, _demoDlText } },
        };
        Canvas.SetLeft(_demoDlPill, 26);
        Canvas.SetTop(_demoDlPill, 38);
        c.Children.Add(_demoDlPill);

        _demoWellIcon = new TextBlock
        {
            Text = "\uE706",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        _demoWellText = new TextBlock
        {
            Text = "Woda · Oczy",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _demoWellPill = new Border
        {
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10, 0, 11, 0),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1A, 0x1A, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoWellIcon, _demoWellText } },
        };
        Canvas.SetLeft(_demoWellPill, 168);
        Canvas.SetTop(_demoWellPill, 38);
        c.Children.Add(_demoWellPill);

        _wellClickRipple = new Ellipse
        {
            Width = 22,
            Height = 22,
            Stroke = new SolidColorBrush(Color.FromRgb(0x5C, 0xD6, 0xA0)),
            StrokeThickness = 1.5,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        Canvas.SetLeft(_wellClickRipple, 208);
        Canvas.SetTop(_wellClickRipple, 42);
        c.Children.Add(_wellClickRipple);

        _wellCursor = CreatePointerCursor();
        _wellCursor.Opacity = 0;
        Canvas.SetLeft(_wellCursor, 250);
        Canvas.SetTop(_wellCursor, 78);
        c.Children.Add(_wellCursor);

        return c;
    }

    private void TickAnimations()
    {
        var t = (DateTime.UtcNow - _startedAt).TotalSeconds;

        // 1. Umbra Glass sweep
        if (_glassSweepTransform is not null && _glassBhHalo is not null)
        {
            var p = (t % 3.2) / 3.2;
            _glassSweepTransform.X = -120 + p * 350;
            _glassBhHalo.Opacity = 0.72 + 0.28 * Math.Sin(t * 2.1);
        }

        // 2. Orbs + pointer grabbing & dropping into Notch trash (5.6s loop)
        if (_demoNotch is not null && _demoNotchTrash is not null && _demoLeftOrb is not null &&
            _demoRightOrb is not null && _demoRightScale is not null && _orbsCursor is not null)
        {
            var phase = t % 5.6;
            Canvas.SetTop(_demoLeftOrb, 38 + Math.Sin(t * 2.4) * 1.5);

            if (phase < 1.6)
            {
                var k = Math.Sin((phase / 1.6) * Math.PI);
                var w = 110 + k * 68;
                _demoNotch.Width = w;
                Canvas.SetLeft(_demoNotch, 160 - w / 2.0);
                Canvas.SetLeft(_demoLeftOrb, 160 - w / 2.0 - 38);
                Canvas.SetLeft(_demoRightOrb, 160 + w / 2.0 + 10);
                Canvas.SetTop(_demoRightOrb, 38 + Math.Cos(t * 2.4) * 1.5);
                _demoRightOrb.Opacity = 1;
                _demoRightScale.ScaleX = _demoRightScale.ScaleY = 1.0;
                _demoNotchTrash.Opacity = 0;
                _orbsCursor.Opacity = 0;
            }
            else if (phase < 2.2)
            {
                var k = (phase - 1.6) / 0.6;
                var ease = 1 - Math.Pow(1 - k, 3);
                _demoNotch.Width = 110;
                Canvas.SetLeft(_demoNotch, 105);
                Canvas.SetLeft(_demoLeftOrb, 66);
                Canvas.SetLeft(_demoRightOrb, 226);
                Canvas.SetTop(_demoRightOrb, 38);
                _orbsCursor.Opacity = Math.Min(1, k * 2.2);
                Canvas.SetLeft(_orbsCursor, 272 - ease * 32);
                Canvas.SetTop(_orbsCursor, 82 - ease * 30);
                _demoRightScale.ScaleX = _demoRightScale.ScaleY = 1.0 + (k > 0.8 ? 0.1 : 0);
                _demoNotchTrash.Opacity = 0;
            }
            else if (phase < 3.6)
            {
                var k = Math.Clamp((phase - 2.2) / 1.1, 0, 1);
                var ease = 1 - Math.Pow(1 - k, 3);
                var orbX = 226 - ease * 80;
                var orbY = 38 - Math.Sin(k * Math.PI) * 7;
                Canvas.SetLeft(_demoRightOrb, orbX);
                Canvas.SetTop(_demoRightOrb, orbY);
                Canvas.SetLeft(_orbsCursor, orbX + 14);
                Canvas.SetTop(_orbsCursor, orbY + 14);
                _orbsCursor.Opacity = 1;
                _demoRightScale.ScaleX = _demoRightScale.ScaleY = 1.1;
                _demoNotchTrash.Opacity = Math.Clamp((phase - 2.35) / 0.45, 0, 1);
                _demoRightOrb.Opacity = phase > 3.25 ? Math.Max(0, 1 - (phase - 3.25) * 3.0) : 0.85;
            }
            else
            {
                _demoNotch.Width = 110;
                Canvas.SetLeft(_demoNotch, 105);
                Canvas.SetLeft(_demoLeftOrb, 66);
                Canvas.SetLeft(_demoRightOrb, 226);
                Canvas.SetTop(_demoRightOrb, 38);
                _demoRightScale.ScaleX = _demoRightScale.ScaleY = 1.0;
                _demoNotchTrash.Opacity = Math.Max(0, 1 - (phase - 3.6) * 2.8);
                _orbsCursor.Opacity = Math.Max(0, 1 - (phase - 3.6) * 2.4);
                _demoRightOrb.Opacity = Math.Clamp((phase - 4.7) / 0.5, 0, 1);
            }
        }

        // 3. Eyedropper crosshair (+) + click ripple + loupe
        if (_demoCrosshair is not null && _demoCrossRipple is not null && _demoLoupe is not null &&
            _demoLoupeDot is not null && _demoLoupeHex is not null &&
            _demoCopiedPill is not null && _demoCopiedDot is not null && _demoCopiedHex is not null)
        {
            var phase = t % 4.8;
            int idx = phase < 1.6 ? 0 : (phase < 3.2 ? 1 : 2);
            (double SwatchCenterX, Color Col, string Hex)[] items =
            [
                (75, Color.FromRgb(0xB4, 0x72, 0xFA), "#B472FA"),
                (159, Color.FromRgb(0xE8, 0xB9, 0x5C), "#E8B95C"),
                (243, Color.FromRgb(0x38, 0xBD, 0xF8), "#38BDF8"),
            ];

            var targetCx = items[idx].SwatchCenterX;
            var curCx = Canvas.GetLeft(_demoCrosshair) + 9;
            var nextCx = curCx + (targetCx - curCx) * 0.16;
            Canvas.SetLeft(_demoCrosshair, nextCx - 9);
            Canvas.SetTop(_demoCrosshair, 66);

            var loupeX = Math.Clamp(nextCx - 42, 14, 114);
            Canvas.SetLeft(_demoLoupe, loupeX);
            _demoLoupeDot.Fill = new SolidColorBrush(items[idx].Col);
            _demoLoupeHex.Text = items[idx].Hex;

            var localT = phase % 1.6;
            if (localT >= 0.52 && localT <= 0.95)
            {
                var rp = (localT - 0.52) / 0.43;
                var size = 14 + rp * 20;
                _demoCrossRipple.Width = size;
                _demoCrossRipple.Height = size;
                Canvas.SetLeft(_demoCrossRipple, nextCx - size / 2.0);
                Canvas.SetTop(_demoCrossRipple, 75 - size / 2.0);
                _demoCrossRipple.Opacity = (1 - rp) * 0.9;
            }
            else
            {
                _demoCrossRipple.Opacity = 0;
            }

            _demoCopiedPill.Opacity = localT > 0.58 && localT < 1.42 ? 1 : 0;
            _demoCopiedDot.Fill = new SolidColorBrush(items[idx].Col);
            _demoCopiedHex.Text = $"{items[idx].Hex} ✓";
        }

        // 4. Download MB/s -> Gotowe + Cursor clicking "Woda · Oczy" -> "✓ Super!"
        if (_demoDlIcon is not null && _demoDlText is not null && _demoDlPill is not null &&
            _demoWellPill is not null && _demoWellIcon is not null && _demoWellText is not null &&
            _wellCursor is not null && _wellClickRipple is not null)
        {
            var phase = t % 5.0;

            if (phase < 3.1)
            {
                var speed = 28.4 + 76.2 * Math.Sin((phase / 3.1) * Math.PI * 0.85);
                _demoDlIcon.Text = "\uE896";
                _demoDlIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                _demoDlText.Text = $"{speed:0.0} MB/s";
                _demoDlPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x38, 0xBD, 0xF8));
            }
            else
            {
                _demoDlIcon.Text = "\uE73E";
                _demoDlIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x5C, 0xD6, 0xA0));
                _demoDlText.Text = "Gotowe";
                _demoDlPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, 0x5C, 0xD6, 0xA0));
            }

            if (phase < 1.6)
            {
                _demoWellIcon.Text = "\uE706";
                _demoWellIcon.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75));
                _demoWellText.Text = "Woda · Oczy";
                _demoWellPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x77, 0xF0, 0xC9, 0x75));
                _demoWellPill.Opacity = 0.85 + 0.15 * Math.Sin(t * 3.0);
                _wellCursor.Opacity = 0;
                _wellClickRipple.Opacity = 0;
            }
            else if (phase < 2.35)
            {
                var k = (phase - 1.6) / 0.75;
                var ease = 1 - Math.Pow(1 - k, 3);
                _wellCursor.Opacity = Math.Min(1, k * 2.2);
                Canvas.SetLeft(_wellCursor, 262 - ease * 42);
                Canvas.SetTop(_wellCursor, 84 - ease * 32);
                _wellClickRipple.Opacity = 0;
            }
            else if (phase < 3.9)
            {
                _demoWellIcon.Text = "\uE73E";
                _demoWellIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x5C, 0xD6, 0xA0));
                _demoWellText.Text = "Super!";
                _demoWellPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0xAA, 0x5C, 0xD6, 0xA0));
                _wellCursor.Opacity = Math.Max(0, 1 - (phase - 2.6) * 2.2);

                if (phase < 2.8)
                {
                    var rp = (phase - 2.35) / 0.45;
                    var sz = 14 + rp * 20;
                    _wellClickRipple.Width = sz;
                    _wellClickRipple.Height = sz;
                    Canvas.SetLeft(_wellClickRipple, 220 - sz / 2.0);
                    Canvas.SetTop(_wellClickRipple, 52 - sz / 2.0);
                    _wellClickRipple.Opacity = (1 - rp) * 0.9;
                }
                else
                {
                    _wellClickRipple.Opacity = 0;
                }

                _demoWellPill.Opacity = phase > 3.4 ? Math.Max(0, 1 - (phase - 3.4) * 2.0) : 1.0;
            }
            else
            {
                _demoWellIcon.Text = "\uE706";
                _demoWellIcon.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75));
                _demoWellText.Text = "Woda · Oczy";
                _demoWellPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x77, 0xF0, 0xC9, 0x75));
                _demoWellPill.Opacity = Math.Clamp((phase - 4.2) / 0.6, 0, 1);
                _wellCursor.Opacity = 0;
                _wellClickRipple.Opacity = 0;
            }
        }
    }
}
