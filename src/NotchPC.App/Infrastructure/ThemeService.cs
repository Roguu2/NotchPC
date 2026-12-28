using System.Windows;
using System.Windows.Media;
using NotchPC.Core.Settings;

namespace NotchPC.App.Infrastructure;

/// <summary>
/// Paints the shared brushes of the notch and the widgets (NotchStyles.xaml) with the chosen theme. The brushes are
/// changed in place, so every window that uses them follows at once, without a restart.
/// </summary>
internal static class ThemeService
{
    private static string? _applied;

    public static void Apply(ThemeSettings theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var accent = ThemePalette.ParseAccent(theme.Accent) ?? WindowsAccent();
        var signature = $"{theme.Style}|{theme.Accent}|{theme.Opacity}|{theme.Corners}|{accent:X6}";
        if (signature == _applied || Application.Current is not { } app)
        {
            return;
        }

        _applied = signature;
        var isUmbra = ThemeStyles.Normalize(theme.Style) == ThemeStyles.Umbra;
        var opacity = Math.Clamp(theme.Opacity, 60, 100) / 100.0;

        foreach (var (key, argb) in ThemePalette.For(theme, accent))
        {
            // Umbra uses multi-stop Smoked Obsidian Glass gradients for Island/Widget surfaces & borders
            if (isUmbra && key is "IslandBackground" or "IslandBorder" or "WidgetBackground" or "WidgetBorder")
            {
                continue;
            }

            var color = Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
            if (app.TryFindResource(key) is SolidColorBrush { IsFrozen: false } brush)
            {
                brush.Color = color;
            }
            else
            {
                app.Resources[key] = new SolidColorBrush(color);
            }
        }

        if (isUmbra)
        {
            ApplyUmbraSmokedGlass(app, opacity, accent, isDefaultWhite: accent == 0xFFFFFFu);
        }
        else
        {
            app.Resources["WidgetSpecularHighlight"] = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
        }
    }

    private static void ApplyUmbraSmokedGlass(Application app, double opacity, uint accentRgb, bool isDefaultWhite)
    {
        static byte A(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        var acR = (byte)((accentRgb >> 16) & 0xFF);
        var acG = (byte)((accentRgb >> 8) & 0xFF);
        var acB = (byte)(accentRgb & 0xFF);

        // Notch: translucent smoked obsidian crystal with subtle amethyst top sheen
        var islandBg = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0.25, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(A(0.74 * opacity), 0x22, 0x16, 0x3A), 0.0),
                new GradientStop(Color.FromArgb(A(0.64 * opacity), 0x0A, 0x08, 0x14), 0.45),
                new GradientStop(Color.FromArgb(A(0.72 * opacity), 0x06, 0x05, 0x0D), 1.0),
            },
        };
        islandBg.Freeze();
        app.Resources["IslandBackground"] = islandBg;

        // Notch rim: default White -> signature eclipse gold/amethyst/cyan; custom accent -> tinted with chosen accent!
        var islandBorder = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(isDefaultWhite ? Color.FromArgb(0x8A, 0xF0, 0xC9, 0x75) : Color.FromArgb(0xAA, acR, acG, acB), 0.0),
                new GradientStop(isDefaultWhite ? Color.FromArgb(0x66, 0xB4, 0x72, 0xFA) : Color.FromArgb(0x66, acR, acG, acB), 0.52),
                new GradientStop(Color.FromArgb(0x4A, 0x38, 0xBD, 0xF8), 1.0),
            },
        };
        islandBorder.Freeze();
        app.Resources["IslandBorder"] = islandBorder;

        // Desktop widgets: ultra-airy smoked obsidian glass so stars & black hole breathe through
        var widgetBg = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(A(0.54 * opacity), 0x2A, 0x1B, 0x48), 0.0),
                new GradientStop(Color.FromArgb(A(0.42 * opacity), 0x0D, 0x0A, 0x18), 0.48),
                new GradientStop(Color.FromArgb(A(0.56 * opacity), 0x07, 0x05, 0x0F), 1.0),
            },
        };
        widgetBg.Freeze();
        app.Resources["WidgetBackground"] = widgetBg;

        // Widget prism rim
        var widgetBorder = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(isDefaultWhite ? Color.FromArgb(0x78, 0xF5, 0xD9, 0x8E) : Color.FromArgb(0x96, acR, acG, acB), 0.0),
                new GradientStop(isDefaultWhite ? Color.FromArgb(0x40, 0xB4, 0x72, 0xFA) : Color.FromArgb(0x4A, acR, acG, acB), 0.5),
                new GradientStop(Color.FromArgb(0x28, 0x38, 0xBD, 0xF8), 1.0),
            },
        };
        widgetBorder.Freeze();
        app.Resources["WidgetBorder"] = widgetBorder;

        // Top-edge 1px glass catchlight hairline
        var sheen = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x00, acR, acG, acB), 0.0),
                new GradientStop(isDefaultWhite ? Color.FromArgb(0x4D, 0xF5, 0xD9, 0x8E) : Color.FromArgb(0x5E, acR, acG, acB), 0.35),
                new GradientStop(isDefaultWhite ? Color.FromArgb(0x42, 0xD8, 0xB4, 0xFE) : Color.FromArgb(0x42, acR, acG, acB), 0.65),
                new GradientStop(Color.FromArgb(0x00, 0x38, 0xBD, 0xF8), 1.0),
            },
        };
        sheen.Freeze();
        app.Resources["WidgetSpecularHighlight"] = sheen;
    }

    private static uint WindowsAccent()
    {
        var c = Notifications.GlowColorResolver.Resolve(Core.Notifications.GlowColors.Accent);
        return ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
    }
}
