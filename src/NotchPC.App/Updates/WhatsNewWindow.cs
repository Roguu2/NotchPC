using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NotchPC.App.Updates;

/// <summary>
/// Clean, modern "What's New" showcase modal with 4 live 60 FPS looping vector animations
/// demonstrating the headline features of NotchPC v0.4.0 without bloated video files.
/// </summary>
internal sealed class WhatsNewWindow : Window
{
    private readonly DispatcherTimer _animTimer;
    private readonly DateTime _startedAt = DateTime.UtcNow;

    // Stage 1: Umbra Smoked Glass
    private TranslateTransform? _glassSweepTransform;
    private Ellipse? _glassBhHalo;

    // Stage 2: Drag-to-Pin Orbs + In-Notch Trash
    private Border? _demoNotch;
    private Border? _demoNotchTrash;
    private Border? _demoLeftOrb;
    private Border? _demoRightOrb;

    // Stage 3: Eyedropper (#HEX)
    private Border? _demoLoupe;
    private Ellipse? _demoLoupeDot;
    private TextBlock? _demoLoupeHex;
    private Border? _demoCopiedPill;
    private Ellipse? _demoCopiedDot;
    private TextBlock? _demoCopiedHex;

    // Stage 4: Download MB/s & Wellness
    private TextBlock? _demoDlIcon;
    private TextBlock? _demoDlText;
    private Border? _demoDlPill;
    private Border? _demoWellPill;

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
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(10, 3, 10, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 8),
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
        var c3 = BuildCard("Pipeta kolorów #HEX (Ctrl+Alt+C)", "Złap kolor dowolnego piksela z lupą pod kursorem — kod #HEX od razu trafia do schowka z krótką kulką potwierdzenia.", BuildEyedropperStage());
        var c4 = BuildCard("Pobieranie MB/s i „Woda · Oczy”", "Pigułka pobierania włącza się tylko przy realnym ruchu (> 5 MB/s) i znika po ukończeniu. Przypominajka co 50 min poza grami.", BuildSatellitesStage());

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
            Height = 114,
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
        var c = new Canvas { Width = 350, Height = 114 };

        // Subtle black hole glow behind glass
        _glassBhHalo = new Ellipse
        {
            Width = 110,
            Height = 110,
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
        Canvas.SetLeft(_glassBhHalo, 120);
        Canvas.SetTop(_glassBhHalo, 6);
        c.Children.Add(_glassBhHalo);

        var bhCore = new Ellipse { Width = 44, Height = 44, Fill = Brushes.Black, Stroke = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)), StrokeThickness = 1.4 };
        Canvas.SetLeft(bhCore, 153);
        Canvas.SetTop(bhCore, 39);
        c.Children.Add(bhCore);

        // Floating smoked-glass widget preview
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
        Canvas.SetTop(glassCard, 26);
        c.Children.Add(glassCard);

        return c;
    }

    private Canvas BuildOrbsStage()
    {
        var c = new Canvas { Width = 350, Height = 114 };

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
            Background = new SolidColorBrush(Color.FromArgb(0x90, 0x4A, 0x0D, 0x18)),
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

        _demoRightOrb = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1.1),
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

        return c;
    }

    private Canvas BuildEyedropperStage()
    {
        var c = new Canvas { Width = 350, Height = 114 };

        // 3 vibrant palette tiles to sample
        (double X, Color Col)[] swatches =
        [
            (62, Color.FromRgb(0xB4, 0x72, 0xFA)),
            (148, Color.FromRgb(0xE8, 0xB9, 0x5C)),
            (234, Color.FromRgb(0x38, 0xBD, 0xF8)),
        ];
        foreach (var (x, col) in swatches)
        {
            var tile = new Border
            {
                Width = 54,
                Height = 32,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(col),
                Opacity = 0.85,
            };
            Canvas.SetLeft(tile, x);
            Canvas.SetTop(tile, 66);
            c.Children.Add(tile);
        }

        // Floating loupe pill
        _demoLoupeDot = new Ellipse { Width = 14, Height = 14, Fill = new SolidColorBrush(Color.FromRgb(0xB4, 0x72, 0xFA)), Margin = new Thickness(0, 0, 7, 0) };
        _demoLoupeHex = new TextBlock
        {
            Text = "#B472FA",
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _demoLoupe = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8, 5, 10, 5),
            Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x0C, 0x09, 0x16)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1.2),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _demoLoupeDot, _demoLoupeHex } },
        };
        Canvas.SetLeft(_demoLoupe, 50);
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
            CornerRadius = new CornerRadius(12),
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
        var c = new Canvas { Width = 350, Height = 114 };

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
        Canvas.SetLeft(_demoDlPill, 42);
        Canvas.SetTop(_demoDlPill, 42);
        c.Children.Add(_demoDlPill);

        _demoWellPill = new Border
        {
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(11, 0, 12, 0),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x10, 0x0C, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x77, 0xF0, 0xC9, 0x75)),
            BorderThickness = new Thickness(1.1),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock
                    {
                        Text = "\uE706",
                        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                        FontSize = 12,
                        Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0x75)),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 6, 0),
                    },
                    new TextBlock
                    {
                        Text = "Woda · Oczy",
                        FontSize = 11.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(0xEB, 0xE6, 0xF5)),
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                },
            },
        };
        Canvas.SetLeft(_demoWellPill, 186);
        Canvas.SetTop(_demoWellPill, 42);
        c.Children.Add(_demoWellPill);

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

        // 2. Orbs expand with Notch + single orb drag into Notch trash (5.2s loop)
        if (_demoNotch is not null && _demoNotchTrash is not null && _demoLeftOrb is not null && _demoRightOrb is not null)
        {
            var phase = t % 5.2;
            if (phase < 1.6)
            {
                // Notch expands -> both orbs glide outward cleanly
                var k = Math.Sin((phase / 1.6) * Math.PI);
                var w = 116 + k * 76;
                _demoNotch.Width = w;
                Canvas.SetLeft(_demoNotch, 175 - w / 2.0);
                Canvas.SetLeft(_demoLeftOrb, 175 - w / 2.0 - 38);
                Canvas.SetLeft(_demoRightOrb, 175 + w / 2.0 + 10);
                _demoRightOrb.Opacity = 1;
                _demoNotchTrash.Opacity = 0;
            }
            else if (phase < 3.6)
            {
                // Right orb drags into Notch center -> trash lights up crimson!
                var k = Math.Clamp((phase - 1.6) / 1.2, 0, 1);
                var ease = 1 - Math.Pow(1 - k, 3);
                _demoNotch.Width = 116;
                Canvas.SetLeft(_demoNotch, 117);
                Canvas.SetLeft(_demoLeftOrb, 78);
                Canvas.SetLeft(_demoRightOrb, 244 - ease * 83);
                _demoNotchTrash.Opacity = Math.Clamp((phase - 1.8) / 0.5, 0, 1);
                _demoRightOrb.Opacity = phase > 2.85 ? Math.Max(0, 1 - (phase - 2.85) * 2.4) : 1;
            }
            else
            {
                // Reset smoothly
                _demoNotch.Width = 116;
                Canvas.SetLeft(_demoNotch, 117);
                Canvas.SetLeft(_demoLeftOrb, 78);
                Canvas.SetLeft(_demoRightOrb, 244);
                _demoNotchTrash.Opacity = 0;
                _demoRightOrb.Opacity = Math.Clamp((phase - 4.3) / 0.5, 0, 1);
            }
        }

        // 3. Eyedropper loupe gliding across swatches (4.5s loop)
        if (_demoLoupe is not null && _demoLoupeDot is not null && _demoLoupeHex is not null && _demoCopiedPill is not null && _demoCopiedDot is not null && _demoCopiedHex is not null)
        {
            var phase = t % 4.5;
            int idx = phase < 1.5 ? 0 : (phase < 3.0 ? 1 : 2);
            (double X, Color Col, string Hex)[] items =
            [
                (44, Color.FromRgb(0xB4, 0x72, 0xFA), "#B472FA"),
                (130, Color.FromRgb(0xE8, 0xB9, 0x5C), "#E8B95C"),
                (216, Color.FromRgb(0x38, 0xBD, 0xF8), "#38BDF8"),
            ];
            var targetX = items[idx].X;
            var curX = Canvas.GetLeft(_demoLoupe);
            Canvas.SetLeft(_demoLoupe, curX + (targetX - curX) * 0.14);
            _demoLoupeDot.Fill = new SolidColorBrush(items[idx].Col);
            _demoLoupeHex.Text = items[idx].Hex;

            var localT = phase % 1.5;
            _demoCopiedPill.Opacity = localT > 0.55 && localT < 1.35 ? 1 : 0;
            _demoCopiedDot.Fill = new SolidColorBrush(items[idx].Col);
            _demoCopiedHex.Text = $"{items[idx].Hex} ✓";
        }

        // 4. Download MB/s -> Gotowe & Wellness pulse (4.6s loop)
        if (_demoDlIcon is not null && _demoDlText is not null && _demoDlPill is not null && _demoWellPill is not null)
        {
            var phase = t % 4.6;
            if (phase < 3.0)
            {
                var speed = 28.4 + 74.2 * Math.Sin((phase / 3.0) * Math.PI * 0.85);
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
            _demoWellPill.Opacity = 0.72 + 0.28 * Math.Sin(t * 2.4);
        }
    }
}
