namespace NotchPC.Core.Music;

/// <summary>One app that Windows' media controls know about (playing or paused), for the player switcher.</summary>
public sealed record MediaPlayerInfo
{
    /// <summary>The session's AppUserModelID ("Spotify.exe", "com.spotitube.app", "Brave.UserData.Profile2" …).</summary>
    public string Id { get; init; } = "";

    public string Title { get; init; } = "";

    public string Artist { get; init; } = "";

    public bool IsPlaying { get; init; }

    /// <summary>The notch shows this one now.</summary>
    public bool IsShown { get; init; }
}

/// <summary>
/// The player the user picked in the notch. It stays shown while it plays, and while paused until another app
/// starts playing (apps that were already playing when it was picked do not take it away).
/// </summary>
public sealed class PlayerPin
{
    private readonly HashSet<string> _alreadyPlaying = new(StringComparer.OrdinalIgnoreCase);

    public string? Id { get; private set; }

    public void Set(string id, IEnumerable<string> playingNow)
    {
        Id = id;
        _alreadyPlaying.Clear();
        foreach (var other in playingNow)
        {
            if (!string.Equals(other, id, StringComparison.OrdinalIgnoreCase))
            {
                _alreadyPlaying.Add(other);
            }
        }
    }

    public void Clear()
    {
        Id = null;
        _alreadyPlaying.Clear();
    }

    /// <summary>The picked player if it still wins, else null (and the pin is dropped).</summary>
    public string? Resolve(IReadOnlyCollection<(string Id, bool Playing)> sessions)
    {
        if (Id is not { } id)
        {
            return null;
        }

        if (!sessions.Any(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            Clear();
            return null;
        }

        // An app that pauses stops counting as "already playing": if it starts again, that is a new start.
        _alreadyPlaying.RemoveWhere(other => !sessions.Any(s => s.Playing && string.Equals(s.Id, other, StringComparison.OrdinalIgnoreCase)));

        var pinnedPlays = sessions.Any(s => s.Playing && string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        var newStart = sessions.Any(s => s.Playing && !string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase) && !_alreadyPlaying.Contains(s.Id));
        if (!pinnedPlays && newStart)
        {
            Clear();
            return null;
        }

        return id;
    }
}
