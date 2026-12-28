namespace NotchPC.Core.Settings;

/// <summary>Look of the notch and the widgets (stage 14).</summary>
public sealed class ThemeSettings
{
    /// <summary>dark (default), oled (pure black) or glass (see-through).</summary>
    public string Style { get; set; } = ThemeStyles.Dark;

    /// <summary>"accent" (Windows accent colour), "white" or #RRGGBB: sliders, the selected tab, highlights.</summary>
    public string Accent { get; set; } = "white";

    /// <summary>How opaque the notch and the widgets are, 60–100 %.</summary>
    public int Opacity { get; set; } = 95;

    /// <summary>round (pill) or soft (smaller corners).</summary>
    public string Corners { get; set; } = ThemeCorners.Round;
}

public static class ThemeStyles
{
    public const string Dark = "dark";
    public const string Oled = "oled";
    public const string Glass = "glass";
    public const string Umbra = "umbra";

    public static IReadOnlyList<string> All { get; } = [Dark, Oled, Glass, Umbra];

    public static string Normalize(string? s) => All.Contains(s ?? "") ? s! : Dark;
}

public static class ThemeCorners
{
    public const string Round = "round";
    public const string Soft = "soft";

    public static IReadOnlyList<string> All { get; } = [Round, Soft];

    public static string Normalize(string? s) => All.Contains(s ?? "") ? s! : Round;

    /// <summary>Corner radii (closed pill, open panel, notification banner) in DIPs.</summary>
    public static (double Collapsed, double Expanded, double Banner) Radii(string corners) =>
        Normalize(corners) == Soft ? (9, 16, 14) : (16, 28, 26);
}

public static class ThemeAccents
{
    public const string Windows = "accent";
    public const string White = "white";

    public static IReadOnlyList<string> All { get; } = [White, Windows, "#B472FA", "#E8B95C", "#5AC8FA", "#BF5AF2", "#FF375F", "#FF9F0A", "#30D158"];

    public static string Normalize(string? s) =>
        All.FirstOrDefault(a => string.Equals(a, s, StringComparison.OrdinalIgnoreCase)) ?? White;
}

/// <summary>
/// The colours of a theme as ARGB values, by resource key (the brushes in NotchStyles.xaml). Pure: the app paints the
/// brushes with them, so everything that uses them changes at once, without a restart.
/// </summary>
public static class ThemePalette
{
    /// <param name="accentRgb">The accent colour already resolved (Windows accent → its RGB).</param>
    public static IReadOnlyDictionary<string, uint> For(ThemeSettings theme, uint accentRgb)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var opacity = Math.Clamp(theme.Opacity, 60, 100) / 100.0;
        var style = ThemeStyles.Normalize(theme.Style);
        var isUmbra = style == ThemeStyles.Umbra;
        var (islandRgb, widgetRgb, opacityScale, border) = style switch
        {
            ThemeStyles.Oled => (0x000000u, 0x000000u, 1.0, 0x14u),
            ThemeStyles.Glass => (0x1C1C22u, 0x1C1C22u, 0.72, 0x40u),
            ThemeStyles.Umbra => (0x090710u, 0x0E0A18u, 0.62, 0x58u),
            _ => (0x0B0B0Du, 0x141416u, 1.0, 0x1Fu),
        };

        var island = Alpha(opacity * opacityScale) | islandRgb;
        var widget = Alpha(opacity * opacityScale * 0.95) | widgetRgb;
        var resolvedAccent = isUmbra && accentRgb == 0xFFFFFFu ? 0xE8B95Cu : (accentRgb & 0xFFFFFFu);
        var calendarAccent = isUmbra && accentRgb == 0xFFFFFFu
            ? 0xB472FAu
            : (accentRgb == 0xFFFFFFu ? 0x4C8DFFu : accentRgb & 0xFFFFFFu);

        return new Dictionary<string, uint>(StringComparer.Ordinal)
        {
            ["IslandBackground"] = island,
            ["IslandBorder"] = isUmbra ? 0x4DB472FAu : ((border << 24) | 0xFFFFFFu),
            ["IslandForeground"] = isUmbra ? 0xFFEBE6F5u : 0xFFFFFFFFu,
            ["IslandForegroundMuted"] = isUmbra ? 0xFFA89EC0u : 0x99FFFFFFu,
            ["IslandForegroundDim"] = isUmbra ? 0xFF756A91u : 0x66FFFFFFu,
            ["IslandHover"] = isUmbra ? 0x26B472FAu : 0x1AFFFFFFu,
            ["IslandPressed"] = isUmbra ? 0x3DB472FAu : 0x29FFFFFFu,
            ["IslandSeparator"] = isUmbra ? 0x38E8B95Cu : 0x33FFFFFFu,
            ["WidgetBackground"] = widget,
            ["WidgetBorder"] = isUmbra ? 0x3DE8B95Cu : (((border + 7) << 24) | 0xFFFFFFu),
            ["StatsCpuBrush"] = isUmbra ? 0xFFF0C975u : 0xFFFFFFFFu,
            ["StatsGpuBrush"] = isUmbra ? 0xFFB472FAu : 0xFFB07CFFu,
            ["StatsRamBrush"] = isUmbra ? 0xFF5CD6A0u : 0xFFFFA94Du,
            ["NotchAccent"] = 0xFF000000u | resolvedAccent,
            ["CalendarAccentBrush"] = 0xFF000000u | calendarAccent,
        };
    }

    private static uint Alpha(double fraction) => (uint)Math.Round(Math.Clamp(fraction, 0, 1) * 255) << 24;

    /// <summary>"#5AC8FA" → 0x5AC8FA; "white" → 0xFFFFFF; null for "accent" (the app asks Windows).</summary>
    public static uint? ParseAccent(string accent)
    {
        var a = ThemeAccents.Normalize(accent);
        if (a == ThemeAccents.White)
        {
            return 0xFFFFFFu;
        }

        if (a == ThemeAccents.Windows)
        {
            return null;
        }

        return uint.TryParse(a.AsSpan(1), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var rgb) ? rgb : 0xFFFFFFu;
    }
}
