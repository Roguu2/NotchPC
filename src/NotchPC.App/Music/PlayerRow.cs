using System.ComponentModel;
using System.Windows.Media;
using NotchPC.Core.Localization;
using NotchPC.Core.Music;

namespace NotchPC.App.Music;

/// <summary>One app in the player switcher of the music tab.</summary>
internal sealed class PlayerRow : INotifyPropertyChanged
{
    private MediaPlayerInfo _player;
    private string _name;
    private ImageSource? _icon;

    public PlayerRow(MediaPlayerInfo player, string name)
    {
        _player = player;
        _name = name;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id => _player.Id;

    public string Name => _name;

    /// <summary>"Title · Artist", or empty when the app has nothing loaded.</summary>
    public string Track => _player.Title.Length == 0 ? Loc.Get("Music.NothingLoaded")
        : _player.Artist.Length == 0 ? _player.Title : $"{_player.Title} · {_player.Artist}";

    public bool IsPlaying => _player.IsPlaying;

    public bool IsShown => _player.IsShown;

    public string PlayPauseGlyph => _player.IsPlaying ? "" : "";

    public ImageSource? Icon => _icon;

    public bool HasIcon => _icon is not null;

    public void Update(MediaPlayerInfo player)
    {
        if (player == _player)
        {
            return;
        }

        _player = player;
        Raise(nameof(Track), nameof(IsPlaying), nameof(IsShown), nameof(PlayPauseGlyph));
    }

    public void SetName(string name)
    {
        if (name != _name)
        {
            _name = name;
            Raise(nameof(Name));
        }
    }

    public void SetIcon(ImageSource? icon)
    {
        _icon = icon;
        Raise(nameof(Icon), nameof(HasIcon));
    }

    private void Raise(params string[] names)
    {
        foreach (var n in names)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        }
    }
}
