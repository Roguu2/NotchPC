using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NotchPC.App.Widgets;

public partial class TimerWidget : UserControl
{
    public TimerWidget()
    {
        InitializeComponent();
    }

    private FocusTimerViewModel? ViewModel => DataContext as FocusTimerViewModel;

    private void OnToggle(object sender, RoutedEventArgs e) => ViewModel?.Toggle();

    private void OnMinus(object sender, RoutedEventArgs e) => ViewModel?.Adjust(-1);

    private void OnPlus(object sender, RoutedEventArgs e) => ViewModel?.Adjust(+1);

    private void OnDialMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ViewModel?.Reset();
            e.Handled = true;
        }
    }
}

public partial class WeatherWidget : UserControl
{
    public WeatherWidget()
    {
        InitializeComponent();
    }
}

public partial class CalendarWidget : UserControl
{
    public CalendarWidget()
    {
        InitializeComponent();
    }
}

public partial class StatsWidget : UserControl
{
    public StatsWidget()
    {
        InitializeComponent();
    }
}
