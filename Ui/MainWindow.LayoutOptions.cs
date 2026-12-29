using System.Windows;

namespace WaveBenchPro;

public partial class MainWindow
{
    private const double MinLeftPanesWidth = WorkspaceLayoutViewModel.MinLeftPanesWidth;
    private const double MaxLeftPanesWidth = WorkspaceLayoutViewModel.MaxLeftPanesWidth;
    private double customLeftPanesWidth { get => layoutViewModel.LeftPanesWidth; set => layoutViewModel.LeftPanesWidth = value; }

    private void InitializeLayoutOptions()
    {
        layoutViewModel.LoadFromSettings(appSettings);
        UiTheme.Apply(layoutViewModel.DarkTheme);
        Sequencer.RefreshTheme(); Waveform.RefreshTheme(); StereoMeter.RefreshTheme();
        ApplyLeftPaneLayout();
    }
    internal void ApplyLeftPaneLayout()
    {
        if (ProjectsPane is null || FilesPane is null) return;
        var multitrack = MultitrackPanel.Visibility == Visibility.Visible;
        layoutViewModel.IsMultitrackView = multitrack;
        var projects = layoutViewModel.ProjectsPaneVisible && multitrack;
        var files = layoutViewModel.FilesPaneVisible;
        ProjectsPane.Visibility = projects ? Visibility.Visible : Visibility.Collapsed;
        FilesPane.Visibility = files ? Visibility.Visible : Visibility.Collapsed;
        ProjectsPaneReopen.Visibility = multitrack && !projects ? Visibility.Visible : Visibility.Collapsed;
        FilesPaneReopen.Visibility = !files ? Visibility.Visible : Visibility.Collapsed;
        LeftProjectsColumn.Width = projects ? new GridLength(1, GridUnitType.Star) : new GridLength(multitrack ? 32 : 0);
        LeftFilesColumn.Width = files ? new GridLength(1, GridUnitType.Star) : new GridLength(32);
        // Keep the user-resized sidebar width across selections, view switches and pane toggles.
        LeftPanesColumn.Width = new GridLength(layoutViewModel.ComputeEffectiveLeftPanesWidth(multitrack));
        LeftSplitterColumn.Width = new GridLength(8);
        SidebarRoot.Visibility = LeftSplitter.Visibility = Visibility.Visible;
        FooterVerticalZoom.Visibility = multitrack ? Visibility.Collapsed : Visibility.Visible;
        ProjectsPaneMenu.IsChecked = layoutViewModel.ProjectsPaneVisible;
        ProjectsPaneMenu.IsEnabled = multitrack;
        FilesPaneMenu.IsChecked = files;
    }
    private void LeftSplitter_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) =>
        ApplyCustomLeftPanesWidth(LeftPanesColumn.ActualWidth);
    internal void ApplyCustomLeftPanesWidth(double width, bool persist = true)
    {
        var normalized = WorkspaceLayoutViewModel.NormalizeLeftPanesWidth(width);
        if (normalized <= 0) return;
        customLeftPanesWidth = normalized;
        LeftPanesColumn.Width = new GridLength(normalized);
        if (persist) SaveLayoutOptions();
    }
    private void SaveLayoutOptions()
    {
        var fresh = AppSettings.Load();
        layoutViewModel.ApplyToSettings(fresh);
        fresh.Save(); appSettings = fresh;
    }
    private void ToggleProjectsPane_Click(object sender, RoutedEventArgs e)
    { layoutViewModel.ToggleProjectsPane(); appSettings.ProjectsPaneVisible = layoutViewModel.ProjectsPaneVisible; ApplyLeftPaneLayout(); SaveLayoutOptions(); }
    private void ToggleFilesPane_Click(object sender, RoutedEventArgs e)
    { layoutViewModel.ToggleFilesPane(); appSettings.FilesPaneVisible = layoutViewModel.FilesPaneVisible; ApplyLeftPaneLayout(); SaveLayoutOptions(); }
    private void LightTheme_Click(object sender, RoutedEventArgs e) => SetTheme(false);
    private void DarkTheme_Click(object sender, RoutedEventArgs e) => SetTheme(true);
    internal void SetTheme(bool dark)
    {
        layoutViewModel.SetTheme(dark); appSettings.DarkTheme = dark; UiTheme.Apply(dark);
        Sequencer.RefreshTheme(); Waveform.RefreshTheme(); StereoMeter.RefreshTheme();
        SaveLayoutOptions();
    }
}