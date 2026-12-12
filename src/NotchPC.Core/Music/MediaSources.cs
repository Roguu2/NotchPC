namespace NotchPC.Core.Music;

/// <summary>Matching a media session's AppUserModelID to a program by name (pure logic).</summary>
public static class MediaSources
{
    private static readonly HashSet<string> NoiseTokens = new(StringComparer.Ordinal)
    {
        "com", "app", "exe", "net", "org", "userdata", "profile", "default", "microsoft", "windows", "desktop", "player",
    };

    private static readonly Dictionary<string, string> KnownNames = new(StringComparer.Ordinal)
    {
        ["msedge"] = "Edge",
        ["zunemusic"] = "Media Player",
        ["zunevideo"] = "Movies & TV",
        ["spotifymusic"] = "Spotify",
    };

    /// <summary>
    /// A readable name from the ID alone, for when Windows cannot name the app: "com.spotitube.app" → "Spotitube",
    /// "Brave.UserData.Profile2" → "Brave", "MSEdge" → "Edge", "…!Spotify" → "Spotify".
    /// </summary>
    public static string DisplayName(string appUserModelId)
    {
        var id = (appUserModelId ?? "").Trim();
        if (id.Length == 0)
        {
            return "";
        }

        // Firefox registers a 16-digit hex hash of its install folder.
        if (id.Length == 16 && id.All(char.IsAsciiHexDigit))
        {
            return "Firefox";
        }

        var bang = id.LastIndexOf('!');
        var part = bang >= 0 && bang < id.Length - 1 ? id[(bang + 1)..] : id;
        foreach (var token in part.Split(['.', '_', '-', ' ', '\\', '/'], StringSplitOptions.RemoveEmptyEntries))
        {
            var lower = token.ToLowerInvariant();
            if (KnownNames.TryGetValue(lower, out var known))
            {
                return known;
            }

            if (lower.Length >= 3 && !NoiseTokens.Contains(lower))
            {
                return token.All(char.IsLower) ? char.ToUpperInvariant(token[0]) + token[1..] : token;
            }
        }

        return id;
    }

    /// <summary>"Brave.UserData.Profile2" ~ brave.exe, "com.spotitube.app" ~ SpotiTube.exe, "MSEdge" ~ msedge.exe.</summary>
    public static bool NameMatches(string appUserModelId, string exePath)
    {
        var exe = Path.GetFileNameWithoutExtension(exePath ?? "").ToLowerInvariant();
        if (exe.Length == 0 || string.IsNullOrWhiteSpace(appUserModelId))
        {
            return false;
        }

        var tokens = appUserModelId.ToLowerInvariant()
            .Split(['.', '_', '!', '-', ' ', '\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 3 && !NoiseTokens.Contains(t));
        return tokens.Any(t => t == exe
                               || (t.Length >= 5 && exe.StartsWith(t, StringComparison.Ordinal))
                               || (exe.Length >= 5 && t.StartsWith(exe, StringComparison.Ordinal)));
    }
}
