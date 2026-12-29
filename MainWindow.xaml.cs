using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Midi;
using NAudio.Vst3;
using NAudio.Wave;
using System.Diagnostics;
using System.Windows.Input;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WaveBenchPro;

public partial class MainWindow : Window
{
    private readonly DocumentSessionController documentSession = new();
    private readonly PlaybackSessionController playbackSession = new();
    private readonly RecordingSessionController recordingSession = new();
    private readonly VstCatalogController vstCatalog = new();

    private AudioDocument? document { get => documentsViewModel.ActiveDocument; set => documentsViewModel.ActiveDocument = value; }
    private List<AudioDocument> openDocuments => documentsViewModel.OpenDocuments;
    private int nextUntitledNumber { get => documentsViewModel.NextUntitledNumber; set => documentsViewModel.NextUntitledNumber = value; }
    private bool isRefreshingFileList;
    private bool isActivatingDocument;
    private IWavePlayer? player { get => playbackSession.Player; set => playbackSession.Player = value; }
    private AudioPlaybackLifetime hardwareLifetime => playbackSession.HardwareLifetime;
    private IDisposable? playbackProvider { get => playbackSession.PlaybackProvider; set => playbackSession.PlaybackProvider = value; }
    private MeteringWaveProvider? playbackMeter { get => playbackSession.PlaybackMeter; set => playbackSession.PlaybackMeter = value; }
    private AudioDocument? playbackDocument { get => playbackSession.PlaybackDocument; set => playbackSession.PlaybackDocument = value; }
    private AudioDocument? multitrackPlaybackDocument { get => playbackSession.MultitrackPlaybackDocument; set => playbackSession.MultitrackPlaybackDocument = value; }
    private MultitrackWaveProvider? multitrackMixer { get => playbackSession.MultitrackMixer; set => playbackSession.MultitrackMixer = value; }
    private PreparedMultitrackPlayback? blockPlayback { get => playbackSession.BlockPlayback; set => playbackSession.BlockPlayback = value; }
    private CancellationTokenSource? blockPreparationCancellation { get => playbackSession.BlockPreparationCancellation; set => playbackSession.BlockPreparationCancellation = value; }
    private int blockBufferBlocks { get => playbackSession.BlockBufferBlocks; set => playbackSession.BlockBufferBlocks = value; }
    private bool useExperimentalBlockPlayback { get => playbackSession.UseExperimentalBlockPlayback; set => playbackSession.UseExperimentalBlockPlayback = value; }
    private Task<bool> blockStopPending { get => playbackSession.BlockStopPending; set => playbackSession.BlockStopPending = value; }
    private PreparedMultitrackPlayback? retiringBlock { get => playbackSession.RetiringBlock; set => playbackSession.RetiringBlock = value; }
    private Task unpublishedPreparationCleanup { get => playbackSession.UnpublishedPreparationCleanup; set => playbackSession.UnpublishedPreparationCleanup = value; }
    private IWavePlayer? previewPlayer { get => playbackSession.PreviewPlayer; set => playbackSession.PreviewPlayer = value; }
    private Vst3PatternSequencerProvider? activeInstrumentPreviewProvider { get => playbackSession.ActiveInstrumentPreviewProvider; set => playbackSession.ActiveInstrumentPreviewProvider = value; }
    private bool isPlaying { get => playbackSession.IsPlaying; set => playbackSession.IsPlaying = value; }
    // Render priority prevents cursor and meters from lagging behind less important UI work on large waveforms.
    private readonly DispatcherTimer playbackTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private Stopwatch playbackClock => playbackSession.PlaybackClock;
    private long playbackStartFrame { get => playbackSession.PlaybackStartFrame; set => playbackSession.PlaybackStartFrame = value; }
    private long playbackFrameCount { get => playbackSession.PlaybackFrameCount; set => playbackSession.PlaybackFrameCount = value; }
    private long lastMeterFrame { get => playbackSession.LastMeterFrame; set => playbackSession.LastMeterFrame = value; }
    private long playbackSeekBaseOffset { get => playbackSession.PlaybackSeekBaseOffset; set => playbackSession.PlaybackSeekBaseOffset = value; }
    private float[]? meterPeaksScratch { get => playbackSession.MeterPeaksScratch; set => playbackSession.MeterPeaksScratch = value; }
    private float[]? meterRmsScratch { get => playbackSession.MeterRmsScratch; set => playbackSession.MeterRmsScratch = value; }
    private const int OutputLatencyMs = PlaybackSessionController.OutputLatencyMs;
    private bool loopSelection { get => playbackSession.LoopSelection; set => playbackSession.LoopSelection = value; }
    private bool loopPlaybackEnabled { get => playbackSession.LoopPlaybackEnabled; set => playbackSession.LoopPlaybackEnabled = value; }
    private long loopStartFrame { get => playbackSession.LoopStartFrame; set => playbackSession.LoopStartFrame = value; }
    private long loopFrameCount { get => playbackSession.LoopFrameCount; set => playbackSession.LoopFrameCount = value; }
    private RecordingEngine recorder => recordingSession.Recorder;
    private AudioDeviceMonitor? hardwareMonitor { get => recordingSession.HardwareMonitor; set => recordingSession.HardwareMonitor = value; }
    private bool recordingStopPending { get => recordingSession.RecordingStopPending; set => recordingSession.RecordingStopPending = value; }
    private bool closeAfterRecording { get => recordingSession.CloseAfterRecording; set => recordingSession.CloseAfterRecording = value; }
    private AudioDocument? recordingTargetDocument { get => recordingSession.TargetDocument; set => recordingSession.TargetDocument = value; }
    private int recordingTargetFrame { get => recordingSession.TargetFrame; set => recordingSession.TargetFrame = value; }
    private Guid? recordingProjectId { get => recordingSession.ProjectId; set => recordingSession.ProjectId = value; }
    private Guid? recordingTrackId { get => recordingSession.TrackId; set => recordingSession.TrackId = value; }
    private long recordingProjectFrame { get => recordingSession.ProjectFrame; set => recordingSession.ProjectFrame = value; }
    private IReadOnlyList<Vst3EffectDescriptor> vstEffects { get => vstCatalog.Effects; set => vstCatalog.Effects = value; }
    private bool isScanningVst { get => vstCatalog.IsScanningEffects; set => vstCatalog.IsScanningEffects = value; }
    private IReadOnlyList<Vst3InstrumentDescriptor> vstInstruments { get => vstCatalog.Instruments; set => vstCatalog.Instruments = value; }
    private bool isScanningVsti { get => vstCatalog.IsScanningInstruments; set => vstCatalog.IsScanningInstruments = value; }
    private readonly ProjectWorkspace projectWorkspace = new();
    private AppSettings appSettings = AppSettings.Load();
    private MultitrackProject multitrack => projectWorkspace.Project;
    private string? multitrackProjectPath => projectWorkspace.Path;
    private bool multitrackDirty { get => projectWorkspace.IsDirty; set { if (value) projectWorkspace.MarkDirty(); else projectWorkspace.MarkClean(); } }
    private MultitrackTrack? selectedTrack;
    private AudioDocument? dragSourceDocument;
    private Point dragStartPoint;
    private bool isDocumentDragging;
    private bool preparingMultitrack { get => playbackSession.PreparingMultitrack; set => playbackSession.PreparingMultitrack = value; }
    private int playbackPreparationVersion { get => playbackSession.PlaybackPreparationVersion; set => playbackSession.PlaybackPreparationVersion = value; }
    private readonly DispatcherTimer projectRecoveryTimer = new() { Interval = TimeSpan.FromMinutes(2) };
    private bool recoverySaving;
    private Window? projectProgressOwner;
    private ClipEditSession? clipEditSession;
    private Dictionary<AudioDocument, AudioDocument> independentCopies => documentsViewModel.IndependentCopies;
    private Dictionary<AudioDocument, Guid> documentRecoveryIds => documentsViewModel.DocumentRecoveryIds;
    private AudioDocument? clipSessionPreviousDocument;
    private double clipSessionVerticalOffset;

    private enum SavePromptResult { Save, Discard, Cancel }

    private sealed class DocumentTabItem
    {
        public DocumentTabItem(AudioDocument audioDocument, bool isActive)
        {
            Document = audioDocument;
            IsActive = isActive;
        }

        public AudioDocument Document { get; }
        public bool IsActive { get; }
        public string DisplayName => Document.DisplayName + (Document.IsModified ? " *" : "");
    }

    private readonly StatusReporter statusReporter = new();
    private readonly ProjectsService projectsService = new();
    private readonly WpfDialogService dialogService;
    private MainWindowViewModel viewModel = null!;
    private ProjectWorkspaceViewModel projectsViewModel => viewModel.Projects;
    private DocumentSessionViewModel documentsViewModel => viewModel.Documents;

    public MainWindow()
    {
        dialogService = new WpfDialogService(() => this);
        viewModel = new MainWindowViewModel(projectsService, statusReporter, dialogService, documentSession);
        statusReporter.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IStatusReporter.HintText))
                HintText.Content = statusReporter.HintText;
            else if (args.PropertyName == nameof(IStatusReporter.HardwareStatusText))
                HardwareStatusText.Text = statusReporter.HardwareStatusText;
        };
        projectsViewModel.RefreshRequested += RefreshProjectsList;
        InitializeComponent();
        DataContext = viewModel;
        Title = $"WaveBench Pro {BuildIdentity.Version}";
        RegisterEditingCommandBindings();
        UiLocalization.CurrentLanguage = string.Equals(appSettings.UiLanguage, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "de";
        ApplyUiLanguage();
        InitializeBrowserLayout();
        InitializeLayoutOptions();
        recorder.RecordingFaulted += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
        {
            AudioHardwareSettings.RequireReselection(AudioDirection.Input);
            if (recorder.IsRecording && !recordingStopPending) Record_Click(this, new RoutedEventArgs());
        }));
        try
        {
            hardwareMonitor = new AudioDeviceMonitor();
            hardwareMonitor.Changed += change => Dispatcher.BeginInvoke(new Action(() => HardwareChanged(change)));
        }
        catch (Exception e) { HardwareStatusText.Text = UiLocalization.GetResource("MainWindow_DeviceMonitoringUnavailable") + e.Message; }
        Closed += (_, _) => { deferredTrackActivation.Dispose(); hardwareMonitor?.Dispose(); projectWorkspace.Dispose(); projectRecoveryTimer.Stop(); };
        PreviewMouseMove += FileList_PreviewMouseMove;
        PreviewMouseLeftButtonUp += DocumentDrag_MouseUp;
        RefreshRecentMenu();
        Sequencer.TrackSelected += track =>
        {
            deferredTrackActivation.Cancel();
            selectedTrack = track;
            RefreshEditingContext();
        };
        Sequencer.LiveTrackActivationRequested += track =>
        {
            // Selection is raised during PreviewMouseDown. Native plugin loading can
            // pump messages before ButtonBase has captured the mouse for its Click.
            deferredTrackActivation.Schedule(() =>
            {
                if (ReferenceEquals(selectedTrack, track) && multitrack.Tracks.Contains(track) &&
                    !isPlaying && !preparingMultitrack && !isMidiTrackRecording && !midiFinalizing)
                    ArmLiveTrackInstrument();
            });
        };
        Sequencer.ClipEditStarting += () => Stop_Click(this, new RoutedEventArgs());
        Sequencer.SelectionDeleteRequested += track => { selectedTrack = track; DeleteSelection(); };
        Sequencer.ClipOpenRequested += async (track, clip) => await OpenClipEditorAsync(track, clip);
        Sequencer.DocumentCreated += doc =>
        {
            if (!openDocuments.Contains(doc)) openDocuments.Add(doc);
            RefreshFileList(); RefreshDocumentTabs();
        };
        Sequencer.InstrumentRequested += async track =>
        {
            if (track.IsInstrumentTrack) OpenOrEditTrackInstrument(track);
            else await ShowContextOpenAsync(track.Id, CurrentInsertFrame, samplesOnly: true);
        };
        Sequencer.AudioInsertRequested += async (trackId, frame) => await ShowContextOpenAsync(trackId, frame, samplesOnly: true);
        Sequencer.InstrumentInsertRequested += async trackId => await AddInstrumentAsync(trackId);
        Sequencer.RecordingTrackRequested += async (trackId, frame) => await PrepareRecordingTrackAsync(trackId, frame);
        Sequencer.EmptyTrackRequested += () => AddTrack_Click(this, new RoutedEventArgs());
        Sequencer.FilesInsertRequested += async (files, trackId, frame) => await OpenContextFilesAsync(files, trackId, frame);
        Sequencer.DocumentsInsertRequested += async (sources, trackId, frame) =>
        {
            if (!ProjectIoAvailable() || !await EnsureImportProjectAsync()) return;
            var project = multitrack;
            try { if (await StopForProjectAsync() && ReferenceEquals(project, multitrack)) ImportDocuments(sources, trackId, frame); }
            catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_InsertAudio")); }
        };
        Sequencer.InstrumentDropped += async (descriptor, target) => await HandleInstrumentDropAsync(descriptor, target);
        Sequencer.EffectDropped += async (descriptor, target) => await AppendBrowserEffectAsync(descriptor, target, false);
        Sequencer.InstrumentChangeRequested += async track =>
        {
            if (track.IsInstrumentTrack) await ChooseTrackInstrumentAsync(track);
            else await ShowContextOpenAsync(track.Id, CurrentInsertFrame, samplesOnly: true);
        };
        Sequencer.TrackRecordRequested += track => { selectedTrack = track; Record_Click(this, new RoutedEventArgs()); };
        Sequencer.TrackQuantizeRequested += (track, gridBeats) => { selectedTrack = track; _ = QuantizeTrackAsync(track, gridBeats); };
        Sequencer.PositionChanged += seconds => UpdateTransportTime(seconds);
        Waveform.InstrumentDropped += descriptor => HintText.Content = UiLocalization.GetResource("Ui_DragInstrumentsOntoInstrument_2");
        Sequencer.EffectsRequested += ShowTrackEffects;
        Sequencer.PlaybackRangeChanged += () =>
        {
            multitrackDirty = true;
            var range = Sequencer.GetPlaybackRange();
            if (range.HasValue)
            {
                loopPlaybackEnabled = true;
                LoopButton.IsChecked = true;
                HintText.Content = UiLocalization.GetResource("Ui_LoopRangeSetLoop");
            }
            else
            {
                loopPlaybackEnabled = false;
                LoopButton.IsChecked = false;
                HintText.Content = UiLocalization.GetResource("Ui_LoopRangeCleared");
            }
            UpdateMultitrackPlaybackRange();
            UpdateSelectionText();
        };
        Waveform.PlaybackCursorSeekRequested += SeekWaveformPlayback;
        Sequencer.SeekRequested += async frame =>
        {
            multitrack.CursorPosition = frame;
            multitrackDirty = true;
            if (blockPlayback is not { } active) { multitrackMixer?.Seek(frame); return; }
            try { await active.SeekAsync(frame); }
            catch (Exception exception) { BlockPlaybackFailed(active, exception); }
        };
        Sequencer.RemoveTrackRequested += async track => await RemoveTrackSafelyAsync(track.Id);
        Sequencer.ProjectChanged += () =>
        {
            multitrackDirty = true;
            RestartBlockPlayback();
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
            MultitrackInfo.Text = UiLocalization.Format("MainWindow_TracksBPM", multitrack.Tracks.Count, multitrack.Bpm);
            UpdateSelectionText();
            HintText.Content = UiLocalization.GetResource("Ui_ClipPlacedBeatGrid");
        };
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("WaveBench.Vst3Instrument"))
                e.Effects = DragDropEffects.Copy;
            else
                e.Effects = DragDropEffects.None;
        };
        Drop += async (_, e) =>
        {
            if (e.Data.GetDataPresent("WaveBench.Vst3Instrument"))
            { HintText.Content = UiLocalization.GetResource("Ui_DragInstrumentsOntoInstrument_2"); e.Handled = true; return; }
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            { e.Handled = true; await OpenContextFilesAsync(files); }
        };
        Closing += async (_, e) =>
        {
            if (closeAfterRecording) return;
            e.Cancel = true;
            if (isMidiTrackRecording || midiFinalizing)
            {
                if (isMidiTrackRecording) Stop_Click(this, new RoutedEventArgs());
                HintText.Content = UiLocalization.GetResource("Ui_FinishingLiveRecordingWindow");
                return;
            }
            DisposeLiveTrackInstrument();
            StopPlayback();
            hardwareLifetime.Retry();
            if (projectWorkspace.IsBusy || recoverySaving)
            {
                HintText.Content = UiLocalization.GetResource("Ui_ProjectStillSavingPlease");
                return;
            }
            if (hardwareLifetime.HasPending)
            {
                e.Cancel = true;
                AppDialog.ShowWarning(this, UiLocalization.GetResource("MainWindow_AnAudioDeviceNot"), UiLocalization.GetResource("MainWindow_AudioHardware"));
                return;
            }
            if (recordingStopPending || preparingMultitrack)
            {
                e.Cancel = true;
                HintText.Content = UiLocalization.GetResource("Ui_PleaseWaitCurrentOperation");
                return;
            }
            if (recorder.IsFinalizationPending)
            {
                e.Cancel = true;
                AppDialog.ShowWarning(this, UiLocalization.GetResource("MainWindow_RecordingStillFinalizingPlease"), UiLocalization.GetResource("MainWindow_Recording"));
                return;
            }
            if (!await ConfirmProjectDiscardAsync())
            {
                e.Cancel = true;
                return;
            }
            if (!ConfirmCloseAllDocuments())
            {
                e.Cancel = true;
                return;
            }
            StopPlayback();
            if (recorder.IsRecording)
            {
                e.Cancel = true;
                recordingStopPending = true;
                try { await Task.Run(recorder.Cancel); }
                catch (Exception exception)
                {
                    AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_Recording"));
                    return;
                }
                finally { recordingStopPending = false; }
                if (!DisposeRecorderForClose()) return;
                projectRecoveryTimer.Stop();
                playbackTimer.Stop();
                closeAfterRecording = true;
                _ = Dispatcher.BeginInvoke(new Action(Close));
                return;
            }
            if (!DisposeRecorderForClose()) return;
            if (hardwareLifetime.HasPending)
            {
                AppDialog.ShowWarning(this, UiLocalization.GetResource("MainWindow_AnAudioDeviceStill"), UiLocalization.GetResource("MainWindow_AudioHardware"));
                return;
            }
            projectRecoveryTimer.Stop();
            playbackTimer.Stop();
            closeAfterRecording = true;
            _ = Dispatcher.BeginInvoke(new Action(Close));
        };
        playbackTimer.Tick += PlaybackTimer_Tick;
        projectRecoveryTimer.Tick += async (_, _) =>
        {
            if (recoverySaving || projectWorkspace.IsBusy || recorder.IsRecording || preparingMultitrack) return;
            recoverySaving = true;
            try
            {
                CaptureProjectView();
                if (multitrack.Tracks.Count > 0 && (multitrackDirty || clipEditSession?.HasChanges == true))
                {
                    MultitrackProject recoveryProject;
                    try { recoveryProject = clipEditSession?.RecoverySnapshot(multitrack) ?? multitrack; }
                    catch (InvalidOperationException) when (clipEditSession is { HasChanges: true } conflict)
                    {
                        if (!documentRecoveryIds.TryGetValue(conflict.WorkingDocument, out var identity))
                            documentRecoveryIds[conflict.WorkingDocument] = identity = Guid.NewGuid();
                        await DocumentRecovery.SaveAsync(conflict.WorkingDocument, identity, CancellationToken.None);
                        recoveryProject = multitrack;
                    }
                    await ProjectRecovery.SaveAsync(recoveryProject, multitrackProjectPath, CancellationToken.None);
                }
                if (clipEditSession is null && document is { IsModified: true, FrameCount: > 0 } standalone &&
                    !multitrack.Tracks.Any(t => t.Clips.Any(c => ReferenceEquals(c.Source, standalone))))
                {
                    if (!documentRecoveryIds.TryGetValue(standalone, out var identity)) documentRecoveryIds[standalone] = identity = Guid.NewGuid();
                    await DocumentRecovery.SaveAsync(standalone, identity, CancellationToken.None);
                }
            }
            catch { HintText.Content = UiLocalization.GetResource("Ui_ProjectAutosaveFailedPlease"); }
            finally { recoverySaving = false; }
        };
        projectRecoveryTimer.Start();
        Loaded += async (_, _) =>
        {
            var startupFile = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(File.Exists);
            if (startupFile is not null)
            {
                if (Path.GetExtension(startupFile).Equals(".wbproj", StringComparison.OrdinalIgnoreCase)) await OpenProjectPathAsync(startupFile);
                else OpenAudio(startupFile);
            }
            else await OfferProjectRecoveryAsync();
            // Gespeicherte VST3-Plugins sofort in die Liste laden (kein Neuscan nötig).
            var cached = Vst3EffectCatalog.LoadCache();
            if (cached.Count > 0)
            {
                vstEffects = cached;
                ReplaceItemsSource(VstEffectsList, cached);
                HintText.Content = UiLocalization.Format("MainWindow_Vst_CachedEffectsLoaded", cached.Count);
            }

            var cachedInstruments = Vst3InstrumentCatalog.LoadCache();
            if (cachedInstruments.Count > 0)
            {
                vstInstruments = cachedInstruments;
                ReplaceItemsSource(VstInstrumentsList, cachedInstruments);
            }
            // Ohne Projekt bleibt die Liste leer; ein beim Start geöffnetes oder
            // wiederhergestelltes Projekt muss nach der Initialisierung sichtbar bleiben.
            RefreshProjectsList();
            RefreshFileList();
            // SampleFactory Zero-Config: Ordner/Blueprints anlegen & leisen Delta-Scan im Hintergrund starten.
            _ = Task.Run(async () =>
            {
                try
                {
                    SampleFactoryWorkspace.EnsureInitialized();
                    await SampleFactoryWorkspace.RunDeltaScanAsync(force: false).ConfigureAwait(false);
                }
                catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactory.StartupDeltaScan"); }
            });
            RefreshLiveMidiDevices();
            RefreshBrowserFilter();
            ApplyUiLanguage();
            if (startupFile is null && !appSettings.HideWelcomeOnStartup)
                await ShowWelcomeDialogAsync();
        };
    }


    private void About_Click(object sender, RoutedEventArgs e)
    {
        new AboutDiagnosticsWindow(this).ShowDialog();
    }
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
    internal async Task<bool> PrepareSharedEditAsync() => ProjectIoAvailable() && await StopForProjectAsync();
    internal void RefreshSharedEdit(IEnumerable<AudioDocument> sources)
    {
        foreach (var source in sources) if (!openDocuments.Contains(source)) openDocuments.Add(source);
        selectedTrack = multitrack.Tracks.FirstOrDefault(t => t.Id == selectedTrack?.Id);
        RefreshMultitrack(); RefreshFileList(); RefreshDocumentTabs(); RefreshEditingContext();
    }

    internal void McpCreateProject(MultitrackProject project)
    {
        Dispatcher.Invoke(() =>
        {
            projectWorkspace.SetProject(project);
            selectedTrack = null;
            RefreshMultitrack();
            MultitrackView_Click(this, new RoutedEventArgs());
            Title = $"WaveBench Pro - {project.Name} [MCP AI]";
        });
    }

    internal void McpRefreshUi()
    {
        Dispatcher.Invoke(() =>
        {
            RefreshMultitrack();
            RefreshFileList();
        });
    }

    internal void McpAddDocument(AudioDocument doc)
    {
        Dispatcher.Invoke(() =>
        {
            if (!openDocuments.Contains(doc))
            {
                openDocuments.Add(doc);
                RefreshFileList();
            }
        });
    }

    internal void McpPlay()
    {
        Dispatcher.Invoke(() =>
        {
            if (!isPlaying) PlayMultitrack_Click(this, new RoutedEventArgs());
        });
    }

    internal void McpStop()
    {
        Dispatcher.Invoke(() =>
        {
            if (isPlaying) StopPlayback();
        });
    }

}