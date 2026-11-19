namespace NotchPC.Core.Settings;

/// <summary>Stable identifiers of notch tabs (stored in settings, never rename).</summary>
public static class TabIds
{
    public const string Music = "music";
    public const string Web = "web";
    public const string Notifications = "notifications";
    public const string Files = "files";
    public const string Clipboard = "clipboard";
    public const string Widgets = "widgets";
    public const string QuickSettings = "quick-settings";
    public const string Apps = "apps";
    public const string Phone = "phone";
    public const string Audio = "audio";
    public const string Settings = "settings";
    public const string Search = "search";
    public const string Notes = "notes";
    public const string Games = "games";

    public static IReadOnlyList<string> DefaultOrder { get; } =
    [
        Music, Search, Web, Notifications, Files, Clipboard, Notes, Widgets, Games, QuickSettings, Apps, Phone, Audio, Settings,
    ];
}
