using System.Windows;
using System.Windows.Controls;

namespace NotchPC.App.Notifications;

/// <summary>Notifications tab of the notch.</summary>
public partial class NotificationsPanel : UserControl
{
    public NotificationsPanel()
    {
        InitializeComponent();
    }

    private NotificationsViewModel? Vm => DataContext as NotificationsViewModel;

    private void OnDismiss(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is NotificationItem item)
        {
            Vm?.Dismiss(item);
        }
    }

    private void OnClear(object sender, RoutedEventArgs e) => Vm?.ClearAll();
}
