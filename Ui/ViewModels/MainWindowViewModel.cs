namespace WaveBenchPro;

/// <summary>Root composition ViewModel for MainWindow (grows phase by phase across B-05).</summary>
internal sealed class MainWindowViewModel : ObservableObject
{
    internal MainWindowViewModel(
        ProjectsService projectsService,
        IStatusReporter statusReporter,
        IDialogService dialogService,
        DocumentSessionController? documentSession = null,
        PlaybackSessionController? playbackSession = null)
    {
        Status = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
        Projects = new ProjectWorkspaceViewModel(projectsService, statusReporter, dialogService);
        Documents = new DocumentSessionViewModel(documentSession);
        Playback = new PlaybackViewModel(statusReporter, dialogService, playbackSession);
        Tracks = new TrackListViewModel(statusReporter);
    }

    public IStatusReporter Status { get; }
    public ProjectWorkspaceViewModel Projects { get; }
    public DocumentSessionViewModel Documents { get; }
    public PlaybackViewModel Playback { get; }
    public TrackListViewModel Tracks { get; }
}