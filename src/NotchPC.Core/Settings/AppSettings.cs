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

    /// <summary>The lyrics card was open when the app last ran.</summary>
    public bool LyricsOpen { get; set; }

    /// <summary>Where the user dragged the lyrics card; null = under the notch.</summary>
    public CardPosition? LyricsPosition { get; set; }
}

/// <summary>Top-left of a floating card, in DIPs relative to the top-left of a monitor.</summary>
public sealed class CardPosition
{
    /// <summary>Device name of the monitor (\\.\DISPLAYn).</summary>
    public string Monitor { get; set; } = "";

    public double X { get; set; }

    public double Y { get; set; }
}

public sealed record TabSetting(string Id, bool Enabled);
