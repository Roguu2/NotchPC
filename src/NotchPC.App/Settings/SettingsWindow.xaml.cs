using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Wpf.Ui.Controls;

namespace NotchPC.App.Settings;

/// <summary>Settings window. Created once; closing only hides it.</summary>
public partial class SettingsWindow : FluentWindow
{
    private readonly SettingsViewModel _viewModel;

    internal SettingsWindow(SettingsViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    public bool AllowClose { get; set; }

    public void ShowAndActivate()
    {
        _viewModel.RefreshMonitors();
        _viewModel.RefreshLyricsMoved();
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    private void OnMonitorDropDownOpened(object? sender, EventArgs e) => _viewModel.RefreshMonitors();

    private void OnResetLyricsPosition(object sender, RoutedEventArgs e) => _viewModel.ResetLyricsPosition();

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        var folder = _viewModel.SettingsFolder;
        if (Directory.Exists(folder))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
    }
}
