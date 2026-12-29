namespace WaveBenchPro;

/// <summary>Root composition ViewModel for MainWindow (grows phase by phase across B-05).</summary>
internal sealed class MainWindowViewModel : ObservableObject
{
    internal MainWindowViewModel(
        ProjectsService projectsService,
        IStatusReporter statusReporter,
        IDialogService dialogService,
        DocumentSessionController? documentSession = null,
        PlaybackSessionController? playbackSession = null,
        RecordingSessionController? recordingSession = null,
        VstCatalogController? vstCatalog = null)
    {
        Status = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
        Projects = new ProjectWorkspaceViewModel(projectsService, statusReporter, dialogService);
        Documents = new DocumentSessionViewModel(documentSession);
        Playback = new PlaybackViewModel(statusReporter, dialogService, playbackSession);
        Tracks = new TrackListViewModel(statusReporter);
        Recording = new RecordingViewModel(statusReporter, recordingSession);
        VstBrowser = new VstBrowserViewModel(statusReporter, vstCatalog);
        Layout = new WorkspaceLayoutViewModel();
    }

    public IStatusReporter Status { get; }
    public ProjectWorkspaceViewModel Projects { get; }
    public DocumentSessionViewModel Documents { get; }
    public PlaybackViewModel Playback { get; }
    public TrackListViewModel Tracks { get; }
    public RecordingViewModel Recording { get; }
    public VstBrowserViewModel VstBrowser { get; }
    public WorkspaceLayoutViewModel Layout { get; }
}