using System.Collections.ObjectModel;
using System.IO;

namespace WaveBenchPro;

/// <summary>
/// Presentation logic and state for the Projects sidebar and Recent menu.
/// Free of WPF control/window/dialog dependencies for direct unit testing.
/// </summary>
internal sealed class ProjectWorkspaceViewModel : ObservableObject
{
    private readonly ProjectsService projectsService;
    private readonly IStatusReporter statusReporter;
    private readonly IDialogService dialogService;
    private readonly List<string> sessionProjectPaths = new();
    private ProjectListEntry? selectedProject;
    private bool projectsListScanned;

    internal ProjectWorkspaceViewModel(
        ProjectsService projectsService,
        IStatusReporter statusReporter,
        IDialogService dialogService)
    {
        this.projectsService = projectsService ?? throw new ArgumentNullException(nameof(projectsService));
        this.statusReporter = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
        this.dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));

        RefreshProjectsCommand = new RelayCommand(() =>
        {
            ProjectsListScanned = false;
            RefreshRequested?.Invoke();
            statusReporter.ReportHint(RefreshCompletedHint);
        });
    }

    public ObservableCollection<ProjectListEntry> Projects { get; } = new();
    public ObservableCollection<string> RecentProjects { get; } = new();
    public ObservableCollection<string> RecentFiles { get; } = new();

    public IReadOnlyList<string> SessionProjectPaths => sessionProjectPaths;

    public bool HasProjects => Projects.Count > 0;
    public bool IsEmpty => Projects.Count == 0;
    public bool HasRecentItems => RecentProjects.Count > 0 || RecentFiles.Count > 0;

    public string RefreshCompletedHint { get; set; } = string.Empty;

    public bool ProjectsListScanned
    {
        get => projectsListScanned;
        set => SetProperty(ref projectsListScanned, value);
    }

    public ProjectListEntry? SelectedProject
    {
        get => selectedProject;
        set => SetProperty(ref selectedProject, value);
    }

    public RelayCommand RefreshProjectsCommand { get; }

    public event Action? RefreshRequested;

    public void AddSessionProject(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var full = Path.GetFullPath(path);
        if (!sessionProjectPaths.Contains(full, StringComparer.OrdinalIgnoreCase))
            sessionProjectPaths.Add(full);
    }

    public void RemoveSessionProject(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        sessionProjectPaths.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
    }

    public void RenameSessionProject(string oldPath, string newPath)
    {
        if (string.IsNullOrWhiteSpace(oldPath) || string.IsNullOrWhiteSpace(newPath)) return;
        for (var i = 0; i < sessionProjectPaths.Count; i++)
        {
            if (string.Equals(sessionProjectPaths[i], oldPath, StringComparison.OrdinalIgnoreCase))
                sessionProjectPaths[i] = newPath;
        }
    }

    public void RecordRecentEntry(string storePath, string? path) =>
        projectsService.RecordRecentEntry(storePath, path);

    public IReadOnlyList<ProjectListEntry> RefreshProjects(
        string? activeProjectPath,
        Func<string, bool> isHidden,
        IEnumerable<string> searchDirectories)
    {
        var entries = projectsService.BuildProjectList(
            sessionProjectPaths,
            activeProjectPath,
            isHidden,
            projectsListScanned,
            searchDirectories);

        Projects.Clear();
        foreach (var entry in entries)
            Projects.Add(entry);

        SelectedProject = Projects.FirstOrDefault(p => p.IsActiveInTrackView);
        OnPropertyChanged(nameof(HasProjects));
        OnPropertyChanged(nameof(IsEmpty));
        return entries;
    }

    public void RefreshRecent(
        string recentProjectsStorePath,
        string recentFilesStorePath,
        Func<string, bool> isProjectHidden,
        int maxPerCategory = 5)
    {
        var projects = projectsService.GetRecentEntries(recentProjectsStorePath, maxPerCategory, isProjectHidden);
        var files = projectsService.GetRecentEntries(recentFilesStorePath, maxPerCategory);

        RecentProjects.Clear();
        foreach (var p in projects) RecentProjects.Add(p);

        RecentFiles.Clear();
        foreach (var f in files) RecentFiles.Add(f);

        OnPropertyChanged(nameof(HasRecentItems));
    }

    public async Task<bool> RemoveProjectAsync(
        string? targetPath,
        string? activeProjectPath,
        Func<bool> isProjectIoAvailable,
        Func<Task<bool>> confirmDiscardAndStopActiveAsync,
        Action resetActiveProject,
        Action<string> hideProject,
        string selectHintMessage,
        string removedHintMessage,
        string errorPrefix)
    {
        var path = targetPath ?? activeProjectPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            statusReporter.ReportHint(selectHintMessage);
            return false;
        }
        if (!isProjectIoAvailable())
            return false;

        try
        {
            if (string.Equals(activeProjectPath, path, StringComparison.OrdinalIgnoreCase))
            {
                if (!await confirmDiscardAndStopActiveAsync().ConfigureAwait(false))
                    return false;
                resetActiveProject();
            }

            RemoveSessionProject(path);
            hideProject(path);
            statusReporter.ReportHint(removedHintMessage);
            return true;
        }
        catch (Exception ex)
        {
            dialogService.ShowError(errorPrefix + ex.Message);
            return false;
        }
    }
}