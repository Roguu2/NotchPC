using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NotchPC.App.Updates;

/// <summary>
/// Clean, modern "What's New" showcase modal with 4 live 60 FPS looping vector animations
/// demonstrating the headline features of NotchPC v0.4.0.
/// </summary>
internal sealed class WhatsNewWindow : Window
{
    private readonly DispatcherTimer _animTimer;
    private readonly DateTime _startedAt = DateTime.UtcNow;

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

    public WhatsNewWindow(string version)
    {
        Title = $"Co nowego w NotchPC v{version}";
        Width = 840;
        Height = 650;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        FontFamily = (FontFamily)TryFindResource("UiFont") ?? new FontFamily("Segoe UI Variable, Segoe UI");

        var rootBorder = new Border
        {
            CornerRadius = new CornerRadius(24),
            BorderThickness = new Thickness(1.2),
            Padding = new Thickness(28, 24, 28, 24),
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0xF6, 0x10, 0x0C, 0x1D), 0.0),
                    new GradientStop(Color.FromArgb(0xFA, 0x07, 0x06, 0x0C), 0.55),
                    new GradientStop(Color.FromArgb(0xFC, 0x05, 0x04, 0x09), 1.0),
                },
            },
            BorderBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x99, 0xF0, 0xC9, 0x75), 0.0),
                    new GradientStop(Color.FromArgb(0x70, 0xB4, 0x72, 0xFA), 0.5),
                    new GradientStop(Color.FromArgb(0x55, 0x38, 0xBD, 0xF8), 1.0),
                },
            },
        };

        var main = new DockPanel();
        rootBorder.Child = main;

        // --- Header ---
        var header = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };

        var titleStack = new StackPanel();
        var badge = new Border
        {
            CornerRadius = new CornerRadius(10), // Clean pill radius (never 999 in WPF!)
            Padding = new Thickness(12, 4, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10),
            Background = new SolidColorBrush(Color.FromArgb(0x28, 0xB4, 0x72, 0xFA)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xE8, 0xB9, 0x5C)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = $"NOWOŚCI • WERSJA v{version}",
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)),
            },
        };
        titleStack.Children.Add(badge);
        titleStack.Children.Add(new TextBlock
        {
            Text = "Co nowego w NotchPC",
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xEE, 0xFA)),
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = "Motyw Umbra Smoked Glass, niezależne kulki Satelitów, Pipeta #HEX i zero migotania.",
            FontSize = 12.5,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0x9E, 0xC0)),
        });

        var closeBtn = new Button
        {
            Content = "\uE711",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 13,
            Width = 32,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0x9E, 0xC0)),
            Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0),
        };
        closeBtn.Click += (_, _) => Close();
        header.Children.Add(titleStack);
        header.Children.Add(closeBtn);
        DockPanel.SetDock(header, Dock.Top);
        main.Children.Add(header);

        // --- Footer ---
        var footer = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        var fixesText = new TextBlock
        {
            Text = "Ponadto: brak 1-klatkowego przeskoku przy zwijaniu Notcha • kolor akcentu barwiący ramki Umbra • płynne powiadomienia 60 FPS.",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 570,
            HorizontalAlignment = HorizontalAlignment.Left,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x7F, 0xA8)),
        };

        var okBtn = new Button
        {
            Content = "Świetnie, zaczynamy!",
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(20, 9, 20, 9),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(0x0B, 0x07, 0x14)),
            Background = new LinearGradientBrush(
                Color.FromRgb(0xF0, 0xC9, 0x75),
                Color.FromRgb(0xC0, 0x84, 0xFC),
                0.0),
            BorderThickness = new Thickness(0),
        };
        okBtn.Click += (_, _) => Close();
        footer.Children.Add(fixesText);
        footer.Children.Add(okBtn);
        DockPanel.SetDock(footer, Dock.Bottom);
        main.Children.Add(footer);

        // --- 2x2 Feature Cards Grid ---
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(14) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var c1 = BuildCard("Motyw Umbra Smoked Glass", "Przydymione szkło OLED, gradientowa krawędź światłocienia (złoto → ametyst → błękit) i żywa reakcja na Kolor akcentu.", BuildUmbraStage());
        var c2 = BuildCard("Niezależne kulki Drag-to-Pin", "Wyciągaj akcje z Szybkich Ustawień na lewo lub prawo od Notcha. Odsuwają się przy rozwijaniu, a wrzutka na Notcha je usuwa.", BuildOrbsStage());
        var c3 = BuildCard("Pipeta kolorów #HEX (Ctrl+Alt+C)", "Złap kolor dowolnego piksela krzyżykiem z lupą pod kursorem — kod #HEX od razu trafia do schowka z kulką potwierdzenia.", BuildEyedropperStage());
        var c4 = BuildCard("Pobieranie MB/s i „Woda · Oczy”", "Pigułka pobierania włącza się przy > 5 MB/s i mruga Gotowe. Przypominajkę „Woda · Oczy” (co 50 min) odklikujesz jednym klikiem.", BuildSatellitesStage());

        Grid.SetRow(c1, 0); Grid.SetColumn(c1, 0);
        Grid.SetRow(c2, 0); Grid.SetColumn(c2, 2);
        Grid.SetRow(c3, 2); Grid.SetColumn(c3, 0);
        Grid.SetRow(c4, 2); Grid.SetColumn(c4, 2);

        grid.Children.Add(c1);
        grid.Children.Add(c2);
        grid.Children.Add(c3);
        grid.Children.Add(c4);
        main.Children.Add(grid);

        Content = rootBorder;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };

        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _animTimer.Tick += (_, _) => TickAnimations();
        _animTimer.Start();
        Closed += (_, _) => _animTimer.Stop();
    }

    private static Path CreatePointerCursor() => new()
    {
        Data = Geometry.Parse("M 0,0 L 0,14 L 3.8,10.8 L 6.6,16 L 8.6,15 L 5.8,9.8 L 10.5,9.8 Z"),
        Fill = Brushes.White,
        Stroke = new SolidColorBrush(Color.FromRgb(0x0B, 0x07, 0x14)),
        StrokeThickness = 1.1,
        IsHitTestVisible = false,
    };

    private static Border BuildCard(string title, string desc, UIElement stage)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14),
            Background = new SolidColorBrush(Color.FromArgb(0x99, 0x11, 0x0D, 0x1E)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xE8, 0xB9, 0x5C)),
        };

        var stack = new DockPanel();
        var stageFrame = new Border
        {
            Height = 116,
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 0, 10),
            Background = new SolidColorBrush(Color.FromRgb(0x04, 0x03, 0x08)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xB4, 0x72, 0xFA)),
            BorderThickness = new Thickness(1),
            Child = stage,
        };
        DockPanel.SetDock(stageFrame, Dock.Top);
        stack.Children.Add(stageFrame);

        var textStack = new StackPanel();
        textStack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xEE, 0xFA)),
            Margin = new Thickness(0, 0, 0, 4),
        });
        textStack.Children.Add(new TextBlock
        {
            Text = desc,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0x9E, 0xC0)),
        });
        stack.Children.Add(textStack);
        card.Child = stack;
        return card;
    }

    private Canvas BuildUmbraStage()
    {
        var c = new Canvas { Width = 350, Height = 116 };

        _glassBhHalo = new Ellipse
        {
            Width = 112,
            Height = 112,
            Fill = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x88, 0xF0, 0xC9, 0x75), 0.25),
                    new GradientStop(Color.FromArgb(0x55, 0xB4, 0x72, 0xFA), 0.55),
                    new GradientStop(Color.FromArgb(0x00, 0x04, 0x03, 0x08), 1.0),
                },
            },
        };
        Canvas.SetLeft(_glassBhHalo, 119);
        Canvas.SetTop(_glassBhHalo, 5);
        c.Children.Add(_glassBhHalo);

        var bhCore = new Ellipse { Width = 44, Height = 44, Fill = Brushes.Black, Stroke = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)), StrokeThickness = 1.4 };
        Canvas.SetLeft(bhCore, 153);
        Canvas.SetTop(bhCore, 39);
        c.Children.Add(bhCore);

        var glassCard = new Border
        {
            Width = 210,
            Height = 62,
            CornerRadius = new CornerRadius(14),
            ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromArgb(0x88, 0x12, 0x0D, 0x22)),
            BorderBrush = new LinearGradientBrush(Color.FromRgb(0xF0, 0xC9, 0x75), Color.FromRgb(0x38, 0xBD, 0xF8), 25),
            BorderThickness = new Thickness(1.2),
        };
        var inner = new Grid();
        var sweep = new Rectangle
        {
            Width = 55,
            Height = 90,
            Fill = new LinearGradientBrush(
                Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x30, 0xF5, 0xD9, 0x8E),
                0),
            RenderTransform = new TransformGroup
            {
                Children = { new SkewTransform(-22, 0), (_glassSweepTransform = new TranslateTransform(-120, 0)) },
            },
        };
        inner.Children.Add(sweep);
        inner.Children.Add(new TextBlock
        {
            Text = "UMBRA SMOKED GLASS",
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        glassCard.Child = inner;
        Canvas.SetLeft(glassCard, 70);
        Canvas.SetTop(glassCard, 27);
        c.Children.Add(glassCard);

        return c;
    }

    private Canvas BuildOrbsStage()
    {
        var c = new Canvas { Width = 350, Height = 116 };

        _demoNotch = new Border
        {
            Width = 116,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x0C, 0x09, 0x16)),
            BorderBrush = new LinearGradientBrush(Color.FromRgb(0xF0, 0xC9, 0x75), Color.FromRgb(0xB4, 0x72, 0xFA), 0),
            BorderThickness = new Thickness(1.1),
        };
        _demoNotchTrash = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0x98, 0x52, 0x0D, 0x1A)),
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
        Canvas.SetLeft(_demoNotch, 117);
        Canvas.SetTop(_demoNotch, 42);
        c.Children.Add(_demoNotch);

        _demoLeftOrb = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xB4, 0x72, 0xFA)),
            BorderThickness = new Thickness(1.1),
            Child = new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)) },
        };
        Canvas.SetLeft(_demoLeftOrb, 78);
        Canvas.SetTop(_demoLeftOrb, 42);
        c.Children.Add(_demoLeftOrb);

        _demoRightScale = new ScaleTransform(1, 1);
        _demoRightOrb = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _demoRightScale,
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, 0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1.2),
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
        Canvas.SetLeft(_demoRightOrb, 244);
        Canvas.SetTop(_demoRightOrb, 42);
        c.Children.Add(_demoRightOrb);

        // Live pointer cursor grabbing & dropping the orb into the Notch trash!
        _orbsCursor = CreatePointerCursor();
        _orbsCursor.Opacity = 0;
        Canvas.SetLeft(_orbsCursor, 260);
        Canvas.SetTop(_orbsCursor, 80);
        c.Children.Add(_orbsCursor);

        return c;
    }

    private Canvas BuildEyedropperStage()
    {
        var c = new Canvas { Width = 350, Height = 116 };

        (double X, Color Col)[] swatches =
        [
            (54, Color.FromRgb(0xB4, 0x72, 0xFA)),
            (142, Color.FromRgb(0xE8, 0xB9, 0x5C)),
            (230, Color.FromRgb(0x38, 0xBD, 0xF8)),
        ];
        foreach (var (x, col) in swatches)
        {
            var tile = new Border
            {
                Width = 60,
                Height = 36,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(col),
                Opacity = 0.88,
            };
            Canvas.SetLeft(tile, x);
            Canvas.SetTop(tile, 66);
            c.Children.Add(tile);
        }

        // Crosshair click ripple
        _demoCrossRipple = new Ellipse
        {
            Width = 22,
            Height = 22,
            Stroke = Brushes.White,
            StrokeThickness = 1.5,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        Canvas.SetLeft(_demoCrossRipple, 73);
        Canvas.SetTop(_demoCrossRipple, 73);
        c.Children.Add(_demoCrossRipple);

        // Crisp Crosshair (+) cursor hovering right over the swatches
        _demoCrosshair = new Grid { Width = 18, Height = 18, IsHitTestVisible = false };
        _demoCrosshair.Children.Add(new Rectangle { Width = 16, Height = 1.6, Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 0.35 });
        _demoCrosshair.Children.Add(new Rectangle { Width = 1.6, Height = 16, Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 0.35 });
        Canvas.SetLeft(_demoCrosshair, 75);
        Canvas.SetTop(_demoCrosshair, 75);
        c.Children.Add(_demoCrosshair);

        // Floating loupe pill tracking the crosshair
        _demoLoupeDot = new Ellipse { Width = 13, Height = 13, Fill = new SolidColorBrush(Color.FromRgb(0xB4, 0x72, 0xFA)), Margin = new Thickness(0, 0, 7, 0) };
        _demoLoupeHex = new TextBlock
        {
            Text = "#B472FA",
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _demoLoupe = new Border
        {
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(8, 5, 10, 5),
            Background = new SolidColorBrush(Color.FromArgb(0xEC, 0x0C, 0x09, 0x16)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1.2),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoLoupeDot, _demoLoupeHex } },
        };
        Canvas.SetLeft(_demoLoupe, 44);
        Canvas.SetTop(_demoLoupe, 16);
        c.Children.Add(_demoLoupe);

        // Confirmation pill
        _demoCopiedDot = new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(0xB4, 0x72, 0xFA)), Margin = new Thickness(0, 0, 6, 0) };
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
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(8, 4, 9, 4),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x77, 0x5C, 0xD6, 0xA0)),
            BorderThickness = new Thickness(1),
            Opacity = 0,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoCopiedDot, _demoCopiedHex } },
        };
        Canvas.SetLeft(_demoCopiedPill, 224);
        Canvas.SetTop(_demoCopiedPill, 14);
        c.Children.Add(_demoCopiedPill);

        return c;
    }

    private Canvas BuildSatellitesStage()
    {
        var c = new Canvas { Width = 350, Height = 116 };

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
            Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _demoDlPill = new Border
        {
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(11, 0, 12, 0),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x77, 0x38, 0xBD, 0xF8)),
            BorderThickness = new Thickness(1.1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoDlIcon, _demoDlText } },
        };
        Canvas.SetLeft(_demoDlPill, 34);
        Canvas.SetTop(_demoDlPill, 42);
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
            Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _demoWellPill = new Border
        {
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(11, 0, 12, 0),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x77, 0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1.1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoWellIcon, _demoWellText } },
        };
        Canvas.SetLeft(_demoWellPill, 184);
        Canvas.SetTop(_demoWellPill, 42);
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
        Canvas.SetLeft(_wellClickRipple, 224);
        Canvas.SetTop(_wellClickRipple, 46);
        c.Children.Add(_wellClickRipple);

        _wellCursor = CreatePointerCursor();
        _wellCursor.Opacity = 0;
        Canvas.SetLeft(_wellCursor, 265);
        Canvas.SetTop(_wellCursor, 85);
        c.Children.Add(_wellCursor);

        return c;
    }

    private void TickAnimations()
    {
        var t = (DateTime.UtcNow - _startedAt).TotalSeconds;

        // 1. Umbra Glass specular sweep + gentle halo breath
        if (_glassSweepTransform is not null && _glassBhHalo is not null)
        {
            var p = (t % 3.2) / 3.2;
            _glassSweepTransform.X = -130 + p * 380;
            _glassBhHalo.Opacity = 0.72 + 0.28 * Math.Sin(t * 2.1);
        }

        // 2. Orbs expand with Notch + pointer cursor grabs right orb and drops it into Notch trash (5.6s loop)
        if (_demoNotch is not null && _demoNotchTrash is not null && _demoLeftOrb is not null &&
            _demoRightOrb is not null && _demoRightScale is not null && _orbsCursor is not null)
        {
            var phase = t % 5.6;
            // Subtle floating life on left orb
            Canvas.SetTop(_demoLeftOrb, 42 + Math.Sin(t * 2.4) * 1.6);

            if (phase < 1.6)
            {
                var k = Math.Sin((phase / 1.6) * Math.PI);
                var w = 116 + k * 74;
                _demoNotch.Width = w;
                Canvas.SetLeft(_demoNotch, 175 - w / 2.0);
                Canvas.SetLeft(_demoLeftOrb, 175 - w / 2.0 - 38);
                Canvas.SetLeft(_demoRightOrb, 175 + w / 2.0 + 10);
                Canvas.SetTop(_demoRightOrb, 42 + Math.Cos(t * 2.4) * 1.6);
                _demoRightOrb.Opacity = 1;
                _demoRightScale.ScaleX = _demoRightScale.ScaleY = 1.0;
                _demoNotchTrash.Opacity = 0;
                _orbsCursor.Opacity = 0;
            }
            else if (phase < 2.2)
            {
                // Cursor glides in onto right orb
                var k = (phase - 1.6) / 0.6;
                var ease = 1 - Math.Pow(1 - k, 3);
                _demoNotch.Width = 116;
                Canvas.SetLeft(_demoNotch, 117);
                Canvas.SetLeft(_demoLeftOrb, 78);
                Canvas.SetLeft(_demoRightOrb, 244);
                Canvas.SetTop(_demoRightOrb, 42);
                _orbsCursor.Opacity = Math.Min(1, k * 2.2);
                Canvas.SetLeft(_orbsCursor, 290 - ease * 32);
                Canvas.SetTop(_orbsCursor, 88 - ease * 32);
                _demoRightScale.ScaleX = _demoRightScale.ScaleY = 1.0 + (k > 0.8 ? 0.1 : 0);
                _demoNotchTrash.Opacity = 0;
            }
            else if (phase < 3.6)
            {
                // Cursor drags right orb smoothly into the Notch center -> red trash lights up!
                var k = Math.Clamp((phase - 2.2) / 1.1, 0, 1);
                var ease = 1 - Math.Pow(1 - k, 3);
                var orbX = 244 - ease * 83;
                var orbY = 42 - Math.Sin(k * Math.PI) * 8;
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
                // Released: orb vanished, cursor fades away, then respawns cleanly
                _demoNotch.Width = 116;
                Canvas.SetLeft(_demoNotch, 117);
                Canvas.SetLeft(_demoLeftOrb, 78);
                Canvas.SetLeft(_demoRightOrb, 244);
                Canvas.SetTop(_demoRightOrb, 42);
                _demoRightScale.ScaleX = _demoRightScale.ScaleY = 1.0;
                _demoNotchTrash.Opacity = Math.Max(0, 1 - (phase - 3.6) * 2.8);
                _orbsCursor.Opacity = Math.Max(0, 1 - (phase - 3.6) * 2.4);
                _demoRightOrb.Opacity = Math.Clamp((phase - 4.7) / 0.5, 0, 1);
            }
        }

        // 3. Eyedropper crosshair (+) hovering over each swatch + click ripple + loupe (4.8s loop)
        if (_demoCrosshair is not null && _demoCrossRipple is not null && _demoLoupe is not null &&
            _demoLoupeDot is not null && _demoLoupeHex is not null &&
            _demoCopiedPill is not null && _demoCopiedDot is not null && _demoCopiedHex is not null)
        {
            var phase = t % 4.8;
            int idx = phase < 1.6 ? 0 : (phase < 3.2 ? 1 : 2);
            (double SwatchCenterX, Color Col, string Hex)[] items =
            [
                (84, Color.FromRgb(0xB4, 0x72, 0xFA), "#B472FA"),
                (172, Color.FromRgb(0xE8, 0xB9, 0x5C), "#E8B95C"),
                (260, Color.FromRgb(0x38, 0xBD, 0xF8), "#38BDF8"),
            ];

            var targetCx = items[idx].SwatchCenterX;
            var curCx = Canvas.GetLeft(_demoCrosshair) + 9;
            var nextCx = curCx + (targetCx - curCx) * 0.16;
            Canvas.SetLeft(_demoCrosshair, nextCx - 9);
            Canvas.SetTop(_demoCrosshair, 75);

            // Loupe tracks slightly above-left/right of the crosshair
            var loupeX = Math.Clamp(nextCx - 42, 16, 128);
            Canvas.SetLeft(_demoLoupe, loupeX);
            _demoLoupeDot.Fill = new SolidColorBrush(items[idx].Col);
            _demoLoupeHex.Text = items[idx].Hex;

            var localT = phase % 1.6;
            // Click ripple at localT = 0.55..0.95
            if (localT >= 0.52 && localT <= 0.95)
            {
                var rp = (localT - 0.52) / 0.43;
                var size = 14 + rp * 20;
                _demoCrossRipple.Width = size;
                _demoCrossRipple.Height = size;
                Canvas.SetLeft(_demoCrossRipple, nextCx - size / 2.0);
                Canvas.SetTop(_demoCrossRipple, 84 - size / 2.0);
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

        // 4. Download MB/s -> Gotowe + Cursor clicking "Woda · Oczy" -> "✓ Super!" (5.0s loop)
        if (_demoDlIcon is not null && _demoDlText is not null && _demoDlPill is not null &&
            _demoWellPill is not null && _demoWellIcon is not null && _demoWellText is not null &&
            _wellCursor is not null && _wellClickRipple is not null)
        {
            var phase = t % 5.0;

            // Download pill animation
            if (phase < 3.1)
            {
                var speed = 28.4 + 76.2 * Math.Sin((phase / 3.1) * Math.PI * 0.85);
                _demoDlIcon.Text = "\uE896";
                _demoDlIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                _demoDlText.Text = $"{speed:0.0} MB/s";
                _demoDlPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x77, 0x38, 0xBD, 0xF8));
            }
            else
            {
                _demoDlIcon.Text = "\uE73E";
                _demoDlIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x5C, 0xD6, 0xA0));
                _demoDlText.Text = "Gotowe";
                _demoDlPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, 0x5C, 0xD6, 0xA0));
            }

            // Wellness orb: cursor glides in, clicks it -> turns emerald "✓ Super!" -> fades & resets
            if (phase < 1.6)
            {
                _demoWellIcon.Text = "\uE706";
                _demoWellIcon.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75));
                _demoWellText.Text = "Woda · Oczy";
                _demoWellPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xF0, 0xC9, 0x75));
                _demoWellPill.Opacity = 0.85 + 0.15 * Math.Sin(t * 3.0);
                _wellCursor.Opacity = 0;
                _wellClickRipple.Opacity = 0;
            }
            else if (phase < 2.35)
            {
                var k = (phase - 1.6) / 0.75;
                var ease = 1 - Math.Pow(1 - k, 3);
                _wellCursor.Opacity = Math.Min(1, k * 2.2);
                Canvas.SetLeft(_wellCursor, 280 - ease * 44);
                Canvas.SetTop(_wellCursor, 92 - ease * 34);
                _wellClickRipple.Opacity = 0;
            }
            else if (phase < 3.9)
            {
                // Clicked! Turns emerald "✓ Super!" with click ripple
                _demoWellIcon.Text = "\uE73E";
                _demoWellIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x5C, 0xD6, 0xA0));
                _demoWellText.Text = "Super!";
                _demoWellPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0xAA, 0x5C, 0xD6, 0xA0));
                _wellCursor.Opacity = Math.Max(0, 1 - (phase - 2.6) * 2.2);

                if (phase < 2.8)
                {
                    var rp = (phase - 2.35) / 0.45;
                    var sz = 14 + rp * 22;
                    _wellClickRipple.Width = sz;
                    _wellClickRipple.Height = sz;
                    Canvas.SetLeft(_wellClickRipple, 236 - sz / 2.0);
                    Canvas.SetTop(_wellClickRipple, 57 - sz / 2.0);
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
                // Smooth fade back in as fresh reminder
                _demoWellIcon.Text = "\uE706";
                _demoWellIcon.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75));
                _demoWellText.Text = "Woda · Oczy";
                _demoWellPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xF0, 0xC9, 0x75));
                _demoWellPill.Opacity = Math.Clamp((phase - 4.2) / 0.6, 0, 1);
                _wellCursor.Opacity = 0;
                _wellClickRipple.Opacity = 0;
            }
        }
    }
}
