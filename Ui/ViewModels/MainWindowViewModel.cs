namespace WaveBenchPro;

/// <summary>Root composition ViewModel for MainWindow (grows phase by phase across B-05).</summary>
internal sealed class MainWindowViewModel : ObservableObject
{
    internal MainWindowViewModel(
        ProjectsService projectsService,
        IStatusReporter statusReporter,
        IDialogService dialogService)
    {
        Status = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
        Projects = new ProjectWorkspaceViewModel(projectsService, statusReporter, dialogService);
    }

    public IStatusReporter Status { get; }
    public ProjectWorkspaceViewModel Projects { get; }
}