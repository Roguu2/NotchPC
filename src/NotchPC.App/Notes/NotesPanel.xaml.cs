using System.Windows;
using System.Windows.Controls;

namespace NotchPC.App.Notes;

/// <summary>Quick note tab of the notch.</summary>
public partial class NotesPanel : UserControl
{
    public NotesPanel()
    {
        InitializeComponent();
    }

    private NotesViewModel? Vm => DataContext as NotesViewModel;

    /// <summary>The text box to give the keyboard to (the notch takes keyboard focus first).</summary>
    public Control Input => Editor;

    private void OnCopy(object sender, RoutedEventArgs e) => Vm?.Copy();

    private void OnClear(object sender, RoutedEventArgs e) => Vm?.Clear();
}
