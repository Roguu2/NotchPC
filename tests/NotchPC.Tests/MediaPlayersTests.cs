using NotchPC.Core.Music;

namespace NotchPC.Tests;

public sealed class MediaPlayersTests
{
    [Theory]
    [InlineData("com.spotitube.app", "Spotitube")]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("Brave.UserData.Profile2", "Brave")]
    [InlineData("MSEdge", "Edge")]
    [InlineData("Chrome", "Chrome")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player")]
    [InlineData("308046B0AF4A39CB", "Firefox")]
    [InlineData("", "")]
    public void Player_name_from_its_id(string id, string name) =>
        Assert.Equal(name, MediaSources.DisplayName(id));

    [Fact]
    public void Picked_player_stays_while_the_others_were_already_playing()
    {
        var pin = new PlayerPin();
        pin.Set("spotitube", ["youtube"]);

        // YouTube keeps playing, SpotiTube is paused: still the user's choice.
        Assert.Equal("spotitube", pin.Resolve([("youtube", true), ("spotitube", false)]));
        Assert.Equal("spotitube", pin.Resolve([("youtube", false), ("spotitube", true)]));
    }

    [Fact]
    public void Picked_player_gives_way_when_another_app_starts_playing()
    {
        var pin = new PlayerPin();
        pin.Set("spotitube", []);
        Assert.Equal("spotitube", pin.Resolve([("youtube", false), ("spotitube", false)]));

        Assert.Null(pin.Resolve([("youtube", true), ("spotitube", false)]));
        Assert.Null(pin.Id);
    }

    [Fact]
    public void Paused_then_resumed_app_counts_as_a_new_start()
    {
        var pin = new PlayerPin();
        pin.Set("spotitube", ["youtube"]);
        Assert.Equal("spotitube", pin.Resolve([("youtube", false), ("spotitube", false)]));
        Assert.Null(pin.Resolve([("youtube", true), ("spotitube", false)]));
    }

    [Fact]
    public void Picked_player_that_plays_always_wins_and_a_closed_one_is_dropped()
    {
        var pin = new PlayerPin();
        pin.Set("spotitube", []);
        Assert.Equal("spotitube", pin.Resolve([("youtube", true), ("spotitube", true)]));
        Assert.Null(pin.Resolve([("youtube", true)]));
        Assert.Null(pin.Id);
    }
}
