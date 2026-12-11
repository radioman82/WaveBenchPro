using System.Windows;

namespace WellenEditor;

public partial class MainWindow
{
    private void InitializeLayoutOptions()
    {
        UiTheme.Apply(appSettings.DarkTheme);
        Sequencer.RefreshTheme(); Waveform.RefreshTheme(); StereoMeter.RefreshTheme();
        ApplyLeftPaneLayout();
    }
    internal void ApplyLeftPaneLayout()
    {
        if (ProjectsPane is null || FilesPane is null) return;
        var projects = appSettings.ProjectsPaneVisible && MultitrackPanel.Visibility == Visibility.Visible;
        var files = appSettings.FilesPaneVisible;
        ProjectsPane.Visibility = projects ? Visibility.Visible : Visibility.Collapsed;
        FilesPane.Visibility = files ? Visibility.Visible : Visibility.Collapsed;
        var multitrack = MultitrackPanel.Visibility == Visibility.Visible;
        ProjectsPaneReopen.Visibility = multitrack && !projects ? Visibility.Visible : Visibility.Collapsed;
        FilesPaneReopen.Visibility = !files ? Visibility.Visible : Visibility.Collapsed;
        LeftProjectsColumn.Width = projects ? new GridLength(1, GridUnitType.Star) : new GridLength(multitrack ? 32 : 0);
        LeftFilesColumn.Width = files ? new GridLength(1, GridUnitType.Star) : new GridLength(32);
        LeftPanesColumn.Width = new GridLength(multitrack ? projects && files ? 260 : projects || files ? 192 : 64 : files ? 160 : 32);
        LeftSplitterColumn.Width = new GridLength(8);
        SidebarRoot.Visibility = LeftSplitter.Visibility = Visibility.Visible;
        FooterVerticalZoom.Visibility = multitrack ? Visibility.Collapsed : Visibility.Visible;
        ProjectsPaneMenu.IsChecked = appSettings.ProjectsPaneVisible;
        ProjectsPaneMenu.IsEnabled = MultitrackPanel.Visibility == Visibility.Visible;
        FilesPaneMenu.IsChecked = files;
    }
    private void SaveLayoutOptions()
    {
        var fresh = AppSettings.Load();
        fresh.ProjectsPaneVisible = appSettings.ProjectsPaneVisible; fresh.FilesPaneVisible = appSettings.FilesPaneVisible; fresh.DarkTheme = appSettings.DarkTheme;
        fresh.Save(); appSettings = fresh;
    }
    private void ToggleProjectsPane_Click(object sender, RoutedEventArgs e)
    { appSettings.ProjectsPaneVisible = !appSettings.ProjectsPaneVisible; ApplyLeftPaneLayout(); SaveLayoutOptions(); }
    private void ToggleFilesPane_Click(object sender, RoutedEventArgs e)
    { appSettings.FilesPaneVisible = !appSettings.FilesPaneVisible; ApplyLeftPaneLayout(); SaveLayoutOptions(); }
    private void LightTheme_Click(object sender, RoutedEventArgs e) => SetTheme(false);
    private void DarkTheme_Click(object sender, RoutedEventArgs e) => SetTheme(true);
    internal void SetTheme(bool dark)
    {
        appSettings.DarkTheme = dark; UiTheme.Apply(dark);
        Sequencer.RefreshTheme(); Waveform.RefreshTheme(); StereoMeter.RefreshTheme();
        SaveLayoutOptions();
    }
}
