using System.Windows;
using System.Windows.Controls;

namespace NotchPC.App.Games;

/// <summary>Games tab of the notch: click a game to start it.</summary>
public partial class GamesPanel : UserControl
{
    public GamesPanel()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && Vm is { } vm)
            {
                _ = vm.RefreshAsync();
            }
        };
    }

    private GamesViewModel? Vm => DataContext as GamesViewModel;

    private void OnLaunch(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is GameTile tile)
        {
            Vm?.Launch(tile);
        }
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => _ = Vm?.RefreshAsync(fresh: true);
}
