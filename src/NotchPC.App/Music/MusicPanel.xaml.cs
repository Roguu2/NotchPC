using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace NotchPC.App.Music;

/// <summary>Music tab of the expanded notch (layout follows ref/Notch.jpg).</summary>
public partial class MusicPanel : UserControl
{
    public MusicPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged old)
            {
                old.PropertyChanged -= OnViewModelChanged;
            }

            if (e.NewValue is INotifyPropertyChanged now)
            {
                now.PropertyChanged += OnViewModelChanged;
            }

            UpdateWave();
        };
        IsVisibleChanged += (_, _) => UpdateWave();
    }

    private MusicViewModel? ViewModel => DataContext as MusicViewModel;

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MusicViewModel.IsPlaying))
        {
            UpdateWave();
        }
    }

    /// <summary>Wavy while playing, flat when paused.</summary>
    private void UpdateWave() => Wave.IsWavy = ViewModel?.IsPlaying ?? false;

    private async void OnPlayPause(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm)
        {
            await vm.PlayPauseAsync();
        }
    }

    private async void OnNext(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm)
        {
            await vm.NextAsync();
        }
    }

    private async void OnPrevious(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm)
        {
            await vm.PreviousAsync();
        }
    }

    private async void OnSeek(object? sender, double fraction)
    {
        if (ViewModel is { } vm)
        {
            await vm.SeekAsync(fraction);
        }
    }

    private void OnMic(object sender, RoutedEventArgs e) => ViewModel?.ToggleMic();

    private void OnMuteOutput(object sender, RoutedEventArgs e) => ViewModel?.ToggleOutputMute();

    private void OnLyrics(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm)
        {
            vm.LyricsOpen = !vm.LyricsOpen;
        }
    }
}
