using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Midi;
using NAudio.Vst3;
using NAudio.Wave;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace WaveBenchPro;

public partial class MainWindow
{
    private sealed record ProjectListItem(string FullPath, string DisplayName, bool IsActiveInTrackView = false)
    {
        public override string ToString() => DisplayName;
    }

    private readonly ProjectsService projectsService = new();
    private readonly List<string> sessionProjectPaths = new();
    private bool projectsListScanned;
    private bool suppressProjectsSelectionChanged;

    private void ClearProjectsListToEmpty()
    {
        suppressProjectsSelectionChanged = true;
        try
        {
            ReplaceItemsSource(ProjectsList, new[]
            {
                new ListBoxItem { Content = UiLocalization.GetResource("MainWindow_NoProjectsOpen"), Foreground = (TryFindResource("Muted") as Brush) ?? UiTheme.Brush("Muted"), IsEnabled = false }
            });
            ProjectsList.SelectedItem = null;
        }
        finally { suppressProjectsSelectionChanged = false; }
    }

    private static string RecentProjectsFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "recent_projects.txt");

    private static string RecentFilesPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "recent_files.txt");

    private void RecordRecentAudio(string? path)
    {
        RecordRecentEntry(RecentFilesPath, path);
        RefreshRecentMenu();
    }

    private void RecordRecentEntry(string storePath, string? path) =>
        projectsService.RecordRecentEntry(storePath, path);

    private void RefreshRecentMenu()
    {
        if (RecentMenuItem is null) return;
        RecentMenuItem.Items.Clear();
        var projects = projectsService.GetRecentEntries(RecentProjectsFilePath, 5, appSettings.IsProjectHidden);
        var files = projectsService.GetRecentEntries(RecentFilesPath, 5);

        foreach (var p in projects)
        {
            var item = new MenuItem { Header = $"📁 {Path.GetFileName(p)}", ToolTip = UiLocalization.Format("MainWindow_Recent_ProjectTip", p) };
            item.Click += async (_, _) => await OpenProjectPathAsync(p);
            RecentMenuItem.Items.Add(item);
        }
        if (projects.Count > 0 && files.Count > 0) RecentMenuItem.Items.Add(new Separator());
        foreach (var f in files)
        {
            var item = new MenuItem { Header = $"🎵 {Path.GetFileName(f)}", ToolTip = UiLocalization.Format("MainWindow_Recent_AudioTip", f) };
            item.Click += async (_, _) => await OpenContextFilesAsync(new[] { f });
            RecentMenuItem.Items.Add(item);
        }
        RecentMenuItem.IsEnabled = RecentMenuItem.Items.Count > 0;
    }

    private void RecordRecentProject(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            appSettings.ShowProject(path);
            appSettings.Save();
        }
        RecordRecentEntry(RecentProjectsFilePath, path);
        if (!string.IsNullOrWhiteSpace(path))
        {
            var full = Path.GetFullPath(path);
            if (!sessionProjectPaths.Contains(full, StringComparer.OrdinalIgnoreCase))
                sessionProjectPaths.Add(full);
        }
        RefreshProjectsList();
        RefreshRecentMenu();
    }

    private void RefreshProjectsList()
    {
        var dirs = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "Projekte"),
            Path.Combine(Environment.CurrentDirectory, "Projekte"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WaveBench Pro")
        };
        if (!string.IsNullOrWhiteSpace(appSettings.ProjectsDirectory))
            dirs.Insert(0, appSettings.ProjectsDirectory);
        if (!string.IsNullOrWhiteSpace(multitrackProjectPath))
        {
            var currentDir = Path.GetDirectoryName(multitrackProjectPath);
            if (!string.IsNullOrWhiteSpace(currentDir)) dirs.Insert(0, currentDir);
        }

        var items = projectsService
            .BuildProjectList(sessionProjectPaths, multitrackProjectPath, appSettings.IsProjectHidden, projectsListScanned, dirs)
            .Select(entry => new ProjectListItem(entry.FullPath, entry.DisplayName, entry.IsActiveInTrackView))
            .ToList();

        suppressProjectsSelectionChanged = true;
        try
        {
            if (items.Count > 0)
            {
                ReplaceItemsSource(ProjectsList, items);
                ProjectsList.SelectedItem = items.FirstOrDefault(item => item.IsActiveInTrackView);
            }
            else
            {
                ClearProjectsListToEmpty();
            }
        }
        finally { suppressProjectsSelectionChanged = false; }
    }

    private void RefreshProjectsList_Click(object sender, RoutedEventArgs e)
    {
        projectsListScanned = false;
        RefreshProjectsList();
        HintText.Content = UiLocalization.GetResource("Ui_SessionProjectListUpdated");
    }

    private void ProjectsListRemove_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(ProjectsListRemoveAsync, nameof(ProjectsListRemove_Click), this);

    private async Task ProjectsListRemoveAsync()
    {
        var path = (ProjectsList.SelectedItem as ProjectListItem)?.FullPath ?? multitrackProjectPath;
        if (string.IsNullOrWhiteSpace(path)) { HintText.Content = UiLocalization.GetResource("Ui_PleaseSelectProjectList"); return; }
        if (!ProjectIoAvailable()) return;
        try
        {
            if (string.Equals(multitrackProjectPath, path, StringComparison.OrdinalIgnoreCase))
            {
                if (!await ConfirmProjectDiscardAsync() || !await StopForProjectAsync()) return;
                projectWorkspace.New(); selectedTrack = null;
                ResetOpenDocumentsForProject();
                loopPlaybackEnabled = false; LoopButton.IsChecked = false;
                Sequencer.ClearPlaybackRange(); Sequencer.PositionSeconds = 0;
                RefreshMultitrack();
            }
            sessionProjectPaths.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            appSettings.HideProject(path);
            appSettings.Save();
            RefreshProjectsList(); RefreshRecentMenu();
            HintText.Content = UiLocalization.GetResource("MainWindow_ProjectRemovedProjectFile");
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.GetResource("MainWindow_CouldNotRemoveProject") + exception.Message);
        }
    }

    private void ProjectsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressProjectsSelectionChanged) return;
        // Selection alone never changes the active project. Double-click opens it.
    }

    private void ProjectsList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiAsyncRunner.FireAndForget(ProjectsListDoubleClickAsync, nameof(ProjectsList_MouseDoubleClick), this);

    private async Task ProjectsListDoubleClickAsync()
    {
        if (projectNameEditor is not null) return;
        if (ProjectsList.SelectedItem is not ProjectListItem item) return;
        if (string.Equals(multitrackProjectPath, item.FullPath, StringComparison.OrdinalIgnoreCase))
        {
            MultitrackView_Click(this, new RoutedEventArgs());
            return;
        }
        if (!await ConfirmProjectDiscardAsync()) return;
        await OpenProjectPathAsync(item.FullPath);
    }

}
