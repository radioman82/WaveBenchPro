namespace WaveBenchPro;

/// <summary>Root composition ViewModel for MainWindow (grows phase by phase across B-05).</summary>
internal sealed class MainWindowViewModel : ObservableObject
{
    internal MainWindowViewModel(
        ProjectsService projectsService,
        IStatusReporter statusReporter,
        IDialogService dialogService,
        DocumentSessionController? documentSession = null)
    {
        Status = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
        Projects = new ProjectWorkspaceViewModel(projectsService, statusReporter, dialogService);
        Documents = new DocumentSessionViewModel(documentSession);
    }

    public IStatusReporter Status { get; }
    public ProjectWorkspaceViewModel Projects { get; }
    public DocumentSessionViewModel Documents { get; }
}