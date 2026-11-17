using System.Windows.Controls;
using NotchPC.App.Infrastructure;

namespace NotchPC.App.Widgets;

/// <summary>Widgets tab of the notch: quick on/off for each desktop widget and the position lock.</summary>
public partial class WidgetsPanel : UserControl
{
    public WidgetsPanel()
    {
        InitializeComponent();
    }
}

/// <summary>Thin bindable view over the widget settings for the notch tab.</summary>
internal sealed class WidgetsTabViewModel : ObservableObject
{
    private readonly SettingsService _settings;

    public WidgetsTabViewModel(SettingsService settings)
    {
        _settings = settings;
        _settings.Changed += (_, _) =>
        {
            // The settings window may have changed the same switches.
            Raise(nameof(TimerEnabled));
            Raise(nameof(WeatherEnabled));
            Raise(nameof(CalendarEnabled));
            Raise(nameof(StatsEnabled));
            Raise(nameof(Locked));
        };
    }

    public bool TimerEnabled
    {
        get => _settings.Current.Widgets.TimerEnabled;
        set => _settings.Update(s => s.Widgets.TimerEnabled = value);
    }

    public bool WeatherEnabled
    {
        get => _settings.Current.Widgets.WeatherEnabled;
        set => _settings.Update(s => s.Widgets.WeatherEnabled = value);
    }

    public bool CalendarEnabled
    {
        get => _settings.Current.Widgets.CalendarEnabled;
        set => _settings.Update(s => s.Widgets.CalendarEnabled = value);
    }

    public bool StatsEnabled
    {
        get => _settings.Current.Widgets.StatsEnabled;
        set => _settings.Update(s => s.Widgets.StatsEnabled = value);
    }

    public bool Locked
    {
        get => _settings.Current.Widgets.Locked;
        set => _settings.Update(s => s.Widgets.Locked = value);
    }
}
