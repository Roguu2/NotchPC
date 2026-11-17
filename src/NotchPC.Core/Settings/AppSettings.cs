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

public sealed record TabSetting(string Id, bool Enabled);
