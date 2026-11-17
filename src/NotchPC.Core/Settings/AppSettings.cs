namespace NotchPC.Core.Settings;

/// <summary>All user settings persisted to %AppData%\NotchPC\settings.json.</summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Culture name ("pl", "en") or empty for the Windows display language.</summary>
    public string Language { get; set; } = "";

    public bool StartWithWindows { get; set; }

    public NotchSettings Notch { get; set; } = new();

    public MusicSettings Music { get; set; } = new();

    public WidgetSettings Widgets { get; set; } = new();

    /// <summary>Tabs in display order. Unknown ids are dropped and missing ones appended on load.</summary>
    public List<TabSetting> Tabs { get; set; } = TabIds.DefaultOrder.Select(id => new TabSetting(id, true)).ToList();
}

public sealed class NotchSettings
{
    /// <summary>Device name of the target monitor (e.g. \\.\DISPLAY1); empty = primary monitor.</summary>
    public string Monitor { get; set; } = "";

    /// <summary>How long the cursor has to rest on the pill before it expands.</summary>
    public int HoverDelayMs { get; set; } = 120;

    /// <summary>How long the cursor has to be away before the panel collapses.</summary>
    public int CollapseDelayMs { get; set; } = 350;

    public bool HideOnFullscreen { get; set; } = true;

    /// <summary>Gap between the top edge of the screen and the pill, in DIPs.</summary>
    public int TopOffset { get; set; } = 6;
}

public sealed class MusicSettings
{
    /// <summary>Widen the collapsed pill to show the cover and an equalizer while music plays.</summary>
    public bool ShowMiniPlayer { get; set; } = true;

    /// <summary>Animate the pill equalizer (costs a little CPU while playing); off = static bars.</summary>
    public bool AnimateMiniPlayer { get; set; } = true;

    /// <summary>Scroll a title that does not fit in the pill (a few passes after each track change).</summary>
    public bool ScrollLongTitles { get; set; } = true;

    /// <summary>The lyrics card was open when the app last ran.</summary>
    public bool LyricsOpen { get; set; }

    /// <summary>Where the user dragged the lyrics card; null = under the notch.</summary>
    public CardPosition? LyricsPosition { get; set; }
}

/// <summary>Desktop widgets (stage 3).</summary>
public sealed class WidgetSettings
{
    public bool TimerEnabled { get; set; } = true;

    public bool WeatherEnabled { get; set; } = true;

    public bool CalendarEnabled { get; set; } = true;

    public bool StatsEnabled { get; set; } = true;

    /// <summary>Widgets cannot be dragged (no accidental moves).</summary>
    public bool Locked { get; set; }

    /// <summary><see cref="WidgetLayoutModes.Grid"/> (snap to cells, no overlaps) or <see cref="WidgetLayoutModes.Free"/>.</summary>
    public string LayoutMode { get; set; } = WidgetLayoutModes.Grid;

    /// <summary>Grid cell size in DIPs.</summary>
    public int GridCell { get; set; } = 16;

    /// <summary>Distance between the grid and the edges of the screen's work area, in DIPs.</summary>
    public int GridMargin { get; set; } = 24;

    /// <summary>Show the dotted grid while a widget is being moved or resized.</summary>
    public bool ShowGridWhileMoving { get; set; } = true;

    public int FocusMinutes { get; set; } = 25;

    public int BreakMinutes { get; set; } = 5;

    /// <summary>Chosen place for the weather; null until the user picks a city.</summary>
    public string? WeatherPlace { get; set; }

    public double? WeatherLatitude { get; set; }

    public double? WeatherLongitude { get; set; }

    /// <summary>What a large weather widget shows below the current conditions: "hourly" or "daily".</summary>
    public string WeatherForecast { get; set; } = "hourly";

    /// <summary>Day (yyyy-MM-dd) the focus counters below belong to; they reset on a new day.</summary>
    public string? FocusStatsDay { get; set; }

    public int FocusSessionsToday { get; set; }

    public int FocusMinutesToday { get; set; }

    /// <summary>iCal link encrypted with DPAPI for the current Windows user (base64); never stored in plain text.</summary>
    public string? CalendarUrlProtected { get; set; }

    /// <summary>Where each widget was dragged (key = widget id); missing = default stack on the primary monitor.</summary>
    public Dictionary<string, CardPosition> Positions { get; set; } = [];
}

public static class WidgetLayoutModes
{
    public const string Grid = "grid";
    public const string Free = "free";
}

/// <summary>Top-left (and optionally size) of a floating card, in DIPs relative to the top-left of a monitor.</summary>
public sealed class CardPosition
{
    /// <summary>Device name of the monitor (\\.\DISPLAYn).</summary>
    public string Monitor { get; set; } = "";

    public double X { get; set; }

    public double Y { get; set; }

    /// <summary>Size chosen by the user (DIPs); null = the card's natural size.</summary>
    public double? Width { get; set; }

    public double? Height { get; set; }
}

public sealed record TabSetting(string Id, bool Enabled);
