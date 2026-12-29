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

    private AudioDocument? document { get => documentSession.ActiveDocument; set => documentSession.ActiveDocument = value; }
    private List<AudioDocument> openDocuments => documentSession.OpenDocuments;
    private int nextUntitledNumber { get => documentSession.NextUntitledNumber; set => documentSession.NextUntitledNumber = value; }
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
    private Dictionary<AudioDocument, AudioDocument> independentCopies => documentSession.IndependentCopies;
    private Dictionary<AudioDocument, Guid> documentRecoveryIds => documentSession.DocumentRecoveryIds;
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

    public MainWindow()
    {
        InitializeComponent();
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
                catch { }
            });
            RefreshLiveMidiDevices();
            RefreshBrowserFilter();
            ApplyUiLanguage();
            if (startupFile is null && !appSettings.HideWelcomeOnStartup)
                await ShowWelcomeDialogAsync();
        };
    }

    private void Welcome_Click(object sender, RoutedEventArgs e) => _ = ShowWelcomeDialogAsync();

    private async Task ShowWelcomeDialogAsync()
    {
        var dialog = new WelcomeWindow(
            this,
            appSettings.HideWelcomeOnStartup,
            lang => SetUiLanguage(lang),
            () => AudioHardware_Click(this, new RoutedEventArgs()));
        dialog.ShowDialog();
        if (dialog.DontShowAgain != appSettings.HideWelcomeOnStartup)
        {
            var fresh = AppSettings.Load();
            fresh.HideWelcomeOnStartup = dialog.DontShowAgain;
            fresh.Save();
            appSettings = fresh;
        }
        switch (dialog.SelectedAction)
        {
            case WelcomeAction.OpenAudioFile:
                EditView_Click(this, new RoutedEventArgs());
                Open_Click(this, new RoutedEventArgs());
                break;
            case WelcomeAction.NewMultitrackProject:
                NewProject_Click(this, new RoutedEventArgs());
                break;
            case WelcomeAction.OpenProject:
                OpenProject_Click(this, new RoutedEventArgs());
                break;
            case WelcomeAction.OpenDemoProject:
                try
                {
                    var demoPath = await DemoProjectBuilder.CreateOrLoadDemoProjectAsync();
                    await OpenProjectPathAsync(demoPath);
                    MultitrackView_Click(this, new RoutedEventArgs());
                    HintText.Content = UiLocalization.GetResource("MainWindow_DemoProjectLoadedPress");
                }
                catch (Exception ex)
                {
                    AppDialog.ShowWarning(this, ex.Message, UiLocalization.GetResource("MainWindow_DemoProject"));
                }
                break;
        }
    }

    private bool DisposeRecorderForClose()
    {
        try
        {
            recorder.Dispose();
            return true;
        }
        catch (Exception error)
        {
            // A confirmed stop permits normal application exit with the native driver
            // still owned by the process. An unconfirmed stop must keep the window live.
            var canClose = recorder.CanCloseWithRetainedCapture && !recorder.IsFinalizationPending;
            var message = canClose
                ? UiLocalization.GetResource("MainWindow_Dialog_DriverStoppedRetained")
                : UiLocalization.GetResource("MainWindow_Dialog_RecordingNotSafeToClose");
            MessageBox.Show(this, $"{message}\n\n{error.Message}", UiLocalization.GetResource("MainWindow_Dialog_RecordingTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return canClose;
        }
    }

    private void SequencerHorizontalIn_Click(object sender, RoutedEventArgs e) => Sequencer.ZoomHorizontal(1.25);
    private void SequencerHorizontalOut_Click(object sender, RoutedEventArgs e) => Sequencer.ZoomHorizontal(1 / 1.25);
    private void SequencerVerticalIn_Click(object sender, RoutedEventArgs e) => Sequencer.ZoomVertical(1.25);
    private void SequencerVerticalOut_Click(object sender, RoutedEventArgs e) => Sequencer.ZoomVertical(1 / 1.25);

    private void JumpToStart_Click(object sender, RoutedEventArgs e) => JumpToBoundary(false);
    private void JumpToEnd_Click(object sender, RoutedEventArgs e) => JumpToBoundary(true);

    private void JumpToBoundary(bool end)
    {
        if (!ProjectIoAvailable()) return;
        StopPlayback();
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var frame = end ? multitrack.TimelineFrames : 0;
            Sequencer.PositionSeconds = frame / (double)multitrack.SampleRate;
            multitrack.CursorPosition = frame;
            multitrackDirty = true;
        }
        else if (document is not null)
        {
            Waveform.SetCursor(end ? document.FrameCount : 0);
        }
        UpdateSelectionText();
        HintText.Content = end ? "Cursor am Ende." : "Cursor am Anfang.";
    }

    private void Open_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => ShowContextOpenAsync(
            (MultitrackPanel.Visibility == Visibility.Visible || clipEditSession is not null) &&
            selectedTrack?.IsInstrumentTrack == false ? selectedTrack.Id : null), nameof(Open_Click), this);

    private void NewProject_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => CreateNewProjectAsync(), nameof(NewProject_Click), this);

    private async Task<bool> CreateNewProjectAsync(bool keepOpenDocuments = false)
    {
        if (!ProjectIoAvailable()) return false;

        var targetDir = !string.IsNullOrWhiteSpace(multitrackProjectPath) && Directory.Exists(Path.GetDirectoryName(multitrackProjectPath))
            ? Path.GetDirectoryName(multitrackProjectPath)!
            : (!string.IsNullOrWhiteSpace(appSettings.ProjectsDirectory)
                ? appSettings.ProjectsDirectory
                : Path.Combine(AppContext.BaseDirectory, "Projekte"));

        var idx = 1;
        string defaultName;
        string candidatePath;
        do
        {
            defaultName = UiLocalization.Format("MainWindow_NewProject", idx++);
            candidatePath = Path.Combine(targetDir, defaultName + ".wbproj");
        }
        while (File.Exists(candidatePath));

        var win = new Window
        {
            Title = UiLocalization.GetResource("MainWindow_CreateNewProject"),
            Width = 360,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindow_ProjectName"), Margin = new Thickness(0, 0, 0, 6) });
        var nameBox = new TextBox { Text = defaultName, MaxLength = 200, Margin = new Thickness(0, 0, 0, 12) };
        nameBox.SelectAll();
        panel.Children.Add(nameBox);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.GetResource("MainWindow_Create"), Width = 95, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.GetResource("MainWindow_Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        panel.Children.Add(btns);
        win.Content = panel;
        nameBox.Focus();
        win.Loaded += (_, _) => { nameBox.Focus(); nameBox.SelectAll(); };
        if (win.ShowDialog() != true) return false;

        var projectName = string.IsNullOrWhiteSpace(nameBox.Text) ? defaultName : nameBox.Text.Trim();
        var fileBase = SanitizeFileName(projectName);
        if (string.IsNullOrWhiteSpace(fileBase)) fileBase = SanitizeFileName(defaultName);
        var newPath = Path.Combine(targetDir, fileBase + ".wbproj");
        var suffix = 2;
        while (File.Exists(newPath))
            newPath = Path.Combine(targetDir, $"{fileBase}_{suffix++}.wbproj");

        if (!keepOpenDocuments && !await ConfirmProjectDiscardAsync()) return false;
        if (!await StopForProjectAsync()) return false;
        var previousPath = multitrackProjectPath;

        try
        {
            var independentDocuments = keepOpenDocuments ? null : IndependentDocuments();
            await RunProjectIoAsync(async token => { await projectWorkspace.CreateAsync(newPath, token); return true; });
            if (!string.IsNullOrWhiteSpace(previousPath) && !sessionProjectPaths.Contains(previousPath, StringComparer.OrdinalIgnoreCase))
                sessionProjectPaths.Add(previousPath);
            selectedTrack = null;
            if (independentDocuments is not null) ResetOpenDocumentsForProject(independentDocuments);
            loopPlaybackEnabled = false; LoopButton.IsChecked = false; loopStartFrame = 0; loopFrameCount = 0;
            RecordRecentProject(newPath);
            RefreshMultitrack();
            MultitrackView_Click(this, new RoutedEventArgs());
            RefreshEditingContext();
            HintText.Content = UiLocalization.Format("MainWindow_Project_NewCreated", multitrack.Name);
            return true;
        }
        catch (OperationCanceledException)
        {
            HintText.Content = UiLocalization.GetResource("Ui_ProjectCreationCancelledCurrent");
            return false;
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_CouldNotCreateNew", exception.Message));
            return false;
        }
    }

    private sealed record ProjectListItem(string FullPath, string DisplayName, bool IsActiveInTrackView = false)
    {
        public override string ToString() => DisplayName;
    }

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

    private static void RecordRecentEntry(string storePath, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        try
        {
            var full = Path.GetFullPath(path);
            var list = new List<string> { full };
            if (File.Exists(storePath))
            {
                foreach (var line in File.ReadAllLines(storePath))
                {
                    if (!string.IsNullOrWhiteSpace(line) && !list.Contains(line, StringComparer.OrdinalIgnoreCase) && File.Exists(line))
                        list.Add(line);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(storePath)!);
            File.WriteAllLines(storePath, list.Take(10));
        }
        catch { }
    }

    private void RefreshRecentMenu()
    {
        if (RecentMenuItem is null) return;
        RecentMenuItem.Items.Clear();
        var projects = File.Exists(RecentProjectsFilePath)
            ? File.ReadAllLines(RecentProjectsFilePath).Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p) && !appSettings.IsProjectHidden(p)).Take(5).ToArray()
            : Array.Empty<string>();
        var files = File.Exists(RecentFilesPath)
            ? File.ReadAllLines(RecentFilesPath).Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).Take(5).ToArray()
            : Array.Empty<string>();

        foreach (var p in projects)
        {
            var item = new MenuItem { Header = $"📁 {Path.GetFileName(p)}", ToolTip = UiLocalization.Format("MainWindow_Recent_ProjectTip", p) };
            item.Click += async (_, _) => await OpenProjectPathAsync(p);
            RecentMenuItem.Items.Add(item);
        }
        if (projects.Length > 0 && files.Length > 0) RecentMenuItem.Items.Add(new Separator());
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
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<ProjectListItem>();
        void AddFile(string file)
        {
            try
            {
                var full = Path.GetFullPath(file);
                if (!File.Exists(full) || appSettings.IsProjectHidden(full) || !seen.Add(full)) return;
                var name = Path.GetFileNameWithoutExtension(full);
                var isActive = !string.IsNullOrWhiteSpace(multitrackProjectPath)
                    && string.Equals(full, Path.GetFullPath(multitrackProjectPath), StringComparison.OrdinalIgnoreCase);
                items.Add(new ProjectListItem(full, name, isActive));
            }
            catch { }
        }

        foreach (var p in sessionProjectPaths)
            AddFile(p);
        if (!string.IsNullOrWhiteSpace(multitrackProjectPath))
            AddFile(multitrackProjectPath);

        if (projectsListScanned)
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
            foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "*.wbproj", SearchOption.TopDirectoryOnly)
                        .OrderByDescending(File.GetLastWriteTimeUtc))
                        AddFile(f);
                }
                catch { }
            }
        }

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

    private void OpenProject_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(OpenProjectAsync, nameof(OpenProject_Click), this);

    private async Task OpenProjectAsync()
    {
        if (!await ConfirmProjectDiscardAsync()) return;
        var dialog = new OpenFileDialog
        {
            Title = UiLocalization.GetResource("MainWindow_OpenProject"),
            Filter = UiLocalization.GetResource("MainWindow_WaveBenchProjectWbproj")
        };
        var initialProjDir = Directory.Exists(appSettings.LastOpenedProjectDirectory) ? appSettings.LastOpenedProjectDirectory
            : (Directory.Exists(appSettings.ProjectsDirectory) ? appSettings.ProjectsDirectory : null);
        if (initialProjDir is not null) dialog.InitialDirectory = initialProjDir;
        if (dialog.ShowDialog(this) != true) return;
        await OpenProjectPathAsync(dialog.FileName);
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => SaveProjectAsync(false), nameof(SaveProject_Click), this);
    private void SaveProjectAs_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => SaveProjectAsync(true), nameof(SaveProjectAs_Click), this);
    private void SaveProjectPortable_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => SaveProjectAsync(true, ProjectSaveMode.Portable), nameof(SaveProjectPortable_Click), this);
    private async Task<bool> SaveProjectAsync(bool saveAs, ProjectSaveMode? selectedMode = null)
    {
        if (clipEditSession is not null && !await ResolveClipSessionAsync(true, true)) return false;
        if (!ProjectIoAvailable()) return false;
        var path = multitrackProjectPath; var mode = selectedMode ?? projectWorkspace.Mode;
        if (saveAs || string.IsNullOrWhiteSpace(multitrackProjectPath))
        {
            if (!saveAs && !string.IsNullOrWhiteSpace(appSettings.ProjectsDirectory))
            {
                Directory.CreateDirectory(appSettings.ProjectsDirectory);
                path = Path.Combine(appSettings.ProjectsDirectory, SanitizeFileName(multitrack.Name) + ".wbproj");
            }
            else
            {
                var initialDir = Directory.Exists(appSettings.ProjectsDirectory) ? appSettings.ProjectsDirectory
                    : (Directory.Exists(appSettings.LastOpenedProjectDirectory) ? appSettings.LastOpenedProjectDirectory
                       : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
                var isPortable = selectedMode == ProjectSaveMode.Portable || (selectedMode is null && projectWorkspace.Mode == ProjectSaveMode.Portable);
                var dialog = new ProjectSaveAsDialog(this, initialDir, multitrack.Name + ".wbproj", isPortable);
                if (dialog.ShowDialog() != true || dialog.SelectedPath is null) return false;
                path = dialog.SelectedPath;
            }
        }
        try
        {
            if (mode == ProjectSaveMode.Portable)
            {
                var bytes = multitrack.Tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).Distinct().Sum(source => checked(source.FrameCount * (long)source.Channels * 4));
                if (bytes > 64L * 1024 * 1024 && AppDialog.ConfirmYesNo(this, UiLocalization.Format("MainWindow_ThePortableCopyRequires", bytes / 1048576d), UiLocalization.GetResource("MainWindow_PortableProject")) != MessageBoxResult.Yes) return false;
            }
            CaptureProjectView();
            HintText.Content = UiLocalization.GetResource("Ui_SavingProject");
            await RunProjectIoAsync(async token => { await projectWorkspace.SaveAsync(path!, mode, token); return true; });
            RecordRecentProject(multitrackProjectPath);
            RefreshEditingContext();
            HintText.Content = UiLocalization.GetResource("MainWindow_Project_SavedPrefix") + Path.GetFileName(multitrackProjectPath); return true;
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_ProjectSaveCancelledPrevious"); return false; }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.GetResource("MainWindow_ProjectCouldNotSaved") + exception.Message, UiLocalization.GetResource("MainWindow_SaveProject")); return false; }
    }

    private async Task<bool> ConfirmProjectDiscardAsync()
    {
        if (clipEditSession is not null && !await ResolveClipSessionAsync(true, false)) return false;
        if (!ProjectIoAvailable()) return false;
        if (!multitrackDirty || (multitrack.Tracks.Count == 0 && multitrackProjectPath is null)) return true;
        var answer = AppDialog.ConfirmYesNoCancel(this, UiLocalization.GetResource("MainWindow_TheMultitrackProjectHas"), UiLocalization.GetResource("MainWindow_Project"), MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Cancel) return false;
        if (answer == MessageBoxResult.Yes) return await SaveProjectAsync(false) && !multitrackDirty;
        try { await ProjectRecovery.ResolveAsync(multitrack.Id, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { HintText.Content = UiLocalization.GetResource("MainWindow_Recovery_CleanupDeferred") + exception.Message; }
        return true;
    }

    private bool ProjectIoAvailable()
    {
        if (!projectWorkspace.IsBusy && !recoverySaving && !recorder.IsRecording && !recorder.IsFinalizationPending && !hardwareLifetime.HasPending && !recordingStopPending && !preparingMultitrack && !isMidiTrackRecording && !midiFinalizing) return true;
        HintText.Content = UiLocalization.GetResource("Ui_PleaseFinishActiveProject"); return false;
    }
    private void CaptureProjectView()
    { Sequencer.CaptureProjectView(); multitrack.LoopPlaybackEnabled = loopPlaybackEnabled; multitrack.LoopStartFrame = loopStartFrame; multitrack.LoopFrameCount = loopFrameCount; }
    private void ResetOpenDocumentsForProject(IReadOnlyList<AudioDocument>? nextDocuments = null)
    {
        var keep = nextDocuments is { Count: > 0 } ? new HashSet<AudioDocument>(nextDocuments) : new HashSet<AudioDocument>();
        foreach (var oldDoc in openDocuments)
        {
            if (!keep.Contains(oldDoc))
                oldDoc.Dispose();
        }
        openDocuments.Clear();
        if (nextDocuments != null)
        {
            foreach (var doc in nextDocuments)
            {
                if (!openDocuments.Contains(doc))
                    openDocuments.Add(doc);
            }
        }
        if (openDocuments.Count == 0)
        {
            document = null;
            Waveform.SetAudio(Array.Empty<float>(), 1, 44100);
            RefreshDocumentTabs();
            StartText.Content = UiLocalization.GetResource("Selection_StartEmpty");
            EndText.Content = UiLocalization.GetResource("Selection_EndEmpty");
            SelectionText.Content = UiLocalization.GetResource("Selection_DurationEmpty");
            SampleText.Content = UiLocalization.GetResource("Selection_SamplesEmpty");
            RefreshDocumentInfo();
            RefreshFileList();
            UpdateUndoRedoState();
        }
        else
        {
            ActivateDocument(openDocuments[0]);
            RefreshDocumentTabs();
            RefreshFileList();
        }
    }

    private void ActivateLoadedProject(ProjectStorage.LoadedProject loaded)
    {
        selectedTrack = multitrack.Tracks.FirstOrDefault(); loopPlaybackEnabled = multitrack.LoopPlaybackEnabled;
        loopStartFrame = multitrack.LoopStartFrame; loopFrameCount = multitrack.LoopFrameCount; LoopButton.IsChecked = loopPlaybackEnabled;
        ResetOpenDocumentsForProject(loaded.Documents);
        RefreshMultitrack(); MultitrackView_Click(this, new RoutedEventArgs()); Sequencer.ZoomToFit();
    }
    private Task<IReadOnlyDictionary<Guid, string>?> RelinkProjectSourcesAsync(IReadOnlyList<ProjectStorage.SourceIssue> issues, CancellationToken token)
        => Dispatcher.InvokeAsync(() =>
        {
            token.ThrowIfCancellationRequested(); var dialog = new ProjectRelinkDialog(projectProgressOwner ?? this, issues);
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }).Task;
    private async Task OpenProjectPathAsync(string path)
    {
        if (!ProjectIoAvailable()) return;
        try
        {
            if (!await StopForProjectAsync()) return;
            var loaded = await RunProjectIoAsync(token => projectWorkspace.OpenAsync(path, RelinkProjectSourcesAsync, token));
            ActivateLoadedProject(loaded);
            RecordRecentProject(path);
            var projDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrWhiteSpace(projDir) && !string.Equals(appSettings.LastOpenedProjectDirectory, projDir, StringComparison.OrdinalIgnoreCase))
            {
                appSettings.LastOpenedProjectDirectory = projDir;
                appSettings.Save();
            }
            HintText.Content = loaded.Relinked ? "Projekt geöffnet; neue Quellenzuordnung bitte speichern." : "Projekt geöffnet.";
            if (loaded.Warnings.Count > 0) HintText.Content += " " + string.Join(" · ", loaded.Warnings);
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_ProjectOpenCancelledCurrent"); }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.GetResource("MainWindow_CouldNotOpenProject") + exception.Message); }
    }
    private void RecoverProject_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(OfferProjectRecoveryAsync, nameof(RecoverProject_Click), this);
    private async Task OfferProjectRecoveryAsync()
    {
        if (!ProjectIoAvailable()) return;
        try
        {
            var candidates = ProjectRecovery.Find(); if (candidates.Count == 0) return;
            var dialog = new ProjectRecoveryDialog(this, candidates); dialog.ShowDialog();
            if (dialog.Selected is not { } selected || dialog.Choice == RecoveryChoice.Later) return;
            if (dialog.Choice == RecoveryChoice.Discard) { await ProjectRecovery.ResolveAsync(selected.ProjectId, CancellationToken.None); return; }
            using var selectedLease = ProjectRecovery.Lease(selected);
            if (selected.IsStandalone)
            {
                var recovered = await RunProjectIoAsync(async token =>
                {
                    var recoveredProject = await ProjectStorage.LoadReferenceAsync(selected.ProjectPath, token);
                    try
                    {
                        if (recoveredProject.Documents.Count != 1) throw new InvalidDataException("Ungültige Einzeldatei-Wiederherstellung.");
                        return await AudioWorkingCopy.CreateAsync(recoveredProject.Documents[0], token);
                    }
                    finally { foreach (var source in recoveredProject.Documents) source.Dispose(); }
                });
                recovered.DetachFileIdentity("Wiederhergestellt – " + recovered.DisplayName);
                ActivateDocument(recovered); EditView_Click(this, new RoutedEventArgs());
                await ProjectRecovery.ResolveAsync(selected.ProjectId, CancellationToken.None);
                HintText.Content = UiLocalization.GetResource("Ui_SingleFileRecoveredPlease");
                return;
            }
            if (!await ConfirmProjectDiscardAsync()) return;
            if (!await StopForProjectAsync()) return;
            var loaded = await RunProjectIoAsync(token => projectWorkspace.RecoverAsync(selected, RelinkProjectSourcesAsync, token));
            ActivateLoadedProject(loaded); HintText.Content = UiLocalization.GetResource("Ui_ProjectRecoveredChangesNot");
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_RecoveryCancelled"); }
        catch (Exception exception) { MessageBox.Show(this, exception.Message, UiLocalization.GetResource("MainWindow_Dialog_ProjectRecoveryTitle"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private async Task<T> RunProjectIoAsync<T>(Func<CancellationToken, Task<T>> operation)
    {
        using var cancellation = new CancellationTokenSource();
        var progress = new Window { Owner = this, Title = UiLocalization.GetResource("MainWindow_ProjectFile_Title"), Width = 390, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize };
        var content = new StackPanel { Margin = new Thickness(18) }; content.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindow_ProjectFile_Processing") });
        content.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 16, Margin = new Thickness(0, 12, 0, 12) });
        var cancel = new Button { Content = UiLocalization.GetResource("Common_Cancel") }; cancel.Click += (_, _) => { cancellation.Cancel(); cancel.IsEnabled = false; }; content.Children.Add(cancel); progress.Content = content;
        var finished = false; progress.Closing += (_, args) => { if (!finished) { cancellation.Cancel(); args.Cancel = true; cancel.IsEnabled = false; } };
        IsEnabled = false; projectProgressOwner = progress; progress.Show();
        try { return await operation(cancellation.Token); }
        finally { finished = true; projectProgressOwner = null; IsEnabled = true; progress.Close(); }
    }
    private async Task<bool> StopForProjectAsync()
    {
        StopPlayback();
        if (await Task.WhenAny(blockStopPending, Task.Delay(2500)) != blockStopPending || !await blockStopPending || hardwareLifetime.HasPending)
        { HintText.Content = UiLocalization.GetResource("Ui_AudioReleaseNotYet"); return false; }
        return true;
    }

    private async Task OpenClipEditorAsync(MultitrackTrack track, MultitrackClip clip)
    {
        if (clipEditSession is not null) { HintText.Content = UiLocalization.GetResource("Ui_PleaseApplyDiscardCurrent"); return; }
        if (!ProjectIoAvailable()) return;
        var project = multitrack;
        var position = Sequencer.PositionSeconds;
        CaptureProjectView();
        try
        {
            if (!await StopForProjectAsync()) return;
            var session = await RunProjectIoAsync(token => ClipEditSession.OpenAsync(project, track, clip, token));
            if (!ReferenceEquals(project, multitrack)) { session.Dispose(); return; }
            clipSessionPreviousDocument = document;
            clipSessionVerticalOffset = Sequencer.VerticalOffset;
            clipEditSession = session;
            clipWorkflowDocuments.Add(session.OriginalSource); clipWorkflowDocuments.Add(session.WorkingDocument);
            if (!openDocuments.Contains(session.WorkingDocument))
            {
                var originalIndex = openDocuments.IndexOf(session.OriginalSource);
                if (originalIndex >= 0) openDocuments.Insert(originalIndex, session.WorkingDocument);
            }
            ActivateDocument(session.WorkingDocument);
            EditView_Click(this, new RoutedEventArgs());
            var sourceFrame = (int)Math.Clamp(Math.Round((position * project.SampleRate - clip.StartFrame) / clip.DurationScale * clip.Source.SampleRate / project.SampleRate), 0, session.WorkingDocument.FrameCount);
            Waveform.SetCursor(sourceFrame);
            if (project.SelectionStart is { } selectionStart && project.SelectionEnd is { } selectionEnd && selectionEnd > selectionStart)
            {
                int Map(long frame) => (int)Math.Clamp(Math.Round((frame - clip.StartFrame) / clip.DurationScale * clip.Source.SampleRate / project.SampleRate), 0, session.WorkingDocument.FrameCount);
                if (Map(selectionEnd) > Map(selectionStart)) Waveform.SetSelection(Map(selectionStart), Map(selectionEnd));
            }
            ClipEditLabel.Text = clip.DisplayName;
            ClipEditBar.Visibility = Visibility.Visible;
            RefreshEditingContext();
            HintText.Content = UiLocalization.GetResource("Ui_EditingClipBackMultitrack");
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_OpeningClipEditCancelled"); }
        catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_EditClip")); }
    }

    private void ApplyClipEdit_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => ResolveClipSessionAsync(true, true), nameof(ApplyClipEdit_Click), this);
    private void DiscardClipEdit_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => ResolveClipSessionAsync(false, true), nameof(DiscardClipEdit_Click), this);
    private void ContinueClipEdit_Click(object sender, RoutedEventArgs e) => HintText.Content = UiLocalization.GetResource("Ui_ContinueEditingChangesNot");

    private async Task<bool> ResolveClipSessionAsync(bool? apply, bool returnToMultitrack)
    {
        var session = clipEditSession;
        if (session is null) return true;
        if (!ProjectIoAvailable()) return false;
        if (apply is null && session.HasChanges)
        {
            var choice = AppDialog.ConfirmYesNoCancel(this, UiLocalization.GetResource("MainWindow_ApplyClipEditsYes"), UiLocalization.GetResource("MainWindow_EditClip"));
            if (choice == MessageBoxResult.Cancel) return false;
            apply = choice == MessageBoxResult.Yes;
        }
        try
        {
            if (!await StopForProjectAsync() || !ReferenceEquals(clipEditSession, session)) return false;
            var changed = apply == true && session.Apply(multitrack);
            if (changed) multitrackDirty = true;
            var working = session.WorkingDocument;
            clipEditSession = null; ClipEditBar.Visibility = Visibility.Collapsed;
            if (!session.WasApplied) openDocuments.Remove(working);
            else
            {
                projectManagedDocuments.Add(working);
                if (!multitrack.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, session.OriginalSource))))
                {
                    openDocuments.Remove(session.OriginalSource);
                    projectWorkspace.RetireDocument(session.OriginalSource);
                }
            }
            session.Dispose();
            session.RestoreView(multitrack);
            loopPlaybackEnabled = multitrack.LoopPlaybackEnabled; LoopButton.IsChecked = loopPlaybackEnabled;
            loopStartFrame = multitrack.LoopStartFrame; loopFrameCount = multitrack.LoopFrameCount;
            document = session.WasApplied ? working : clipSessionPreviousDocument is { } previous && openDocuments.Contains(previous) ? previous : openDocuments.FirstOrDefault();
            clipSessionPreviousDocument = null;
            if (document is not null) ActivateDocument(document);
            else Waveform.SetAudio(Array.Empty<float>(), 1, 44100);
            selectedTrack = multitrack.Tracks.FirstOrDefault(track => track.Id == session.TrackId);
            RefreshMultitrack();
            Sequencer.SetProject(multitrack, restoreView: true);
            var selected = selectedTrack?.Clips.FirstOrDefault(clip => clip.Id == session.ClipId);
            if (selectedTrack is not null) Sequencer.SelectTrack(selectedTrack, selected);
            RefreshFileList(); RefreshDocumentTabs();
            if (returnToMultitrack)
            {
                MultitrackView_Click(this, new RoutedEventArgs());
                session.RestoreView(multitrack);
                Sequencer.SetProject(multitrack, restoreView: true);
                if (selectedTrack is not null) Sequencer.SelectTrack(selectedTrack, selected);
                Sequencer.RestoreVerticalOffset(clipSessionVerticalOffset);
            }
            HintText.Content = changed ? "Clipbearbeitung als ein Projektschritt übernommen. Andere Platzierungen bleiben unverändert." : "Zurück in Mehrspur; der ursprüngliche Clip blieb unverändert.";
            return true;
        }
        catch (Exception exception)
        { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_ApplyClip")); return false; }
    }

    private void EditView_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(EditViewAsync, nameof(EditView_Click), this);

    private async Task EditViewAsync()
    {
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = UiLocalization.GetResource("Ui_PleaseStopLiveRecording"); return; }
        DisposeLiveTrackInstrument();
        StopPlayback();
        if (clipEditSession is null && MultitrackPanel.Visibility == Visibility.Visible && Sequencer.ActiveTrack is { } editTrack && editTrack.Clips.Count > 0)
        {
            await OpenClipEditorAsync(editTrack, Sequencer.ActiveClip ?? editTrack.Clips.Last());
            return;
        }
        if (document == null && DisplayedDocuments.Count > 0)
        {
            var targetIndex = Math.Clamp(FileList.SelectedIndex >= 0 ? FileList.SelectedIndex : 0, 0, DisplayedDocuments.Count - 1);
            await ActivateStandaloneAsync(DisplayedDocuments[targetIndex]);
        }
        else if (document != null)
        {
            await ActivateStandaloneAsync(document);
        }
        ShowEditView();
    }

    private void ShowEditView()
    {
        EditorPanel.Visibility = Visibility.Visible;
        MultitrackPanel.Visibility = Visibility.Collapsed;
        RefreshFileList();
        EditViewButton.Style = (Style)FindResource("ViewTabActiveButton");
        MultitrackViewButton.Style = (Style)FindResource("TabSelectButton");
        Waveform.InvalidateVisual();
        UpdateSelectionText();
        RefreshEditingContext();
        UpdateUndoRedoState();
    }

    private void MultitrackView_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(MultitrackViewAsync, nameof(MultitrackView_Click), this);

    private async Task MultitrackViewAsync()
    {
        if (clipEditSession is not null) { await ResolveClipSessionAsync(true, true); return; }
        StopPlayback();
        EditorPanel.Visibility = Visibility.Collapsed;
        MultitrackPanel.Visibility = Visibility.Visible;
        EditViewButton.Style = (Style)FindResource("TabSelectButton");
        MultitrackViewButton.Style = (Style)FindResource("ViewTabActiveButton");
        RefreshMultitrack();
        RefreshFileList();
        RefreshEditingContext();
        UpdateUndoRedoState();
        if (!isPlaying && !preparingMultitrack) ArmLiveTrackInstrument();
    }

    private async Task ActivateStandaloneAsync(AudioDocument candidate)
    {
        if (ReferenceEquals(clipEditSession?.WorkingDocument, candidate)) return;
        if (clipEditSession is not null && !await ResolveClipSessionAsync(true, false))
        {
            RefreshFileList();
            return;
        }
        if (!multitrack.Tracks.Any(t => t.Clips.Any(c => ReferenceEquals(c.Source, candidate))))
        { ActivateDocument(candidate); return; }
        var placement = multitrack.Tracks.SelectMany(track => track.Clips.Select(clip => (track, clip)))
            .FirstOrDefault(pair => ReferenceEquals(pair.clip, Sequencer.ActiveClip) && ReferenceEquals(pair.clip.Source, candidate));
        if (placement.clip is null) placement = multitrack.Tracks.SelectMany(track => track.Clips.Select(clip => (track, clip)))
            .First(pair => ReferenceEquals(pair.clip.Source, candidate));
        await OpenClipEditorAsync(placement.track, placement.clip);
    }

    private void RefreshEditingContext()
    {
        if (EditingContextText is null || ProjectContextText is null) return;
        RefreshSidebar();
        var changed = document?.IsModified == true
            ? UiLocalization.GetResource("MainWindow_Modified")
            : UiLocalization.GetResource("MainWindow_Unchanged");
        var track = clipEditSession is null ? selectedTrack : multitrack.Tracks.FirstOrDefault(t => t.Id == clipEditSession.TrackId);
        var clip = clipEditSession is null ? Sequencer.ActiveClip : track?.Clips.FirstOrDefault(c => c.Id == clipEditSession.ClipId);
        var projectName = multitrack.Name == "Unbenanntes Projekt"
            ? UiLocalization.GetResource("MainWindow_UntitledProject")
            : multitrack.Name;
        EditingContextText.Text = clipEditSession is null
            ? UiLocalization.GetResource("MainWindow_StandaloneFile") + (document?.DisplayName ?? UiLocalization.GetResource("MainWindow_NoFile")) + changed
            : UiLocalization.Format("MainWindow_EditClip_2", projectName, track?.Name, changed);
        EditingContextText.ToolTip = clipEditSession is null ? document?.SourcePath : UiLocalization.Format("MainWindow_ProjectTrackClipSource", multitrack.Id, clipEditSession.TrackId, clipEditSession.ClipId, clipEditSession.OriginalSource.DisplayName);
        ProjectContextText.Text = projectName + (multitrackDirty ? " *" : "");
        ProjectContextText.ToolTip = ProjectContextText.Text;
        UpdateFileTransferButton();
        if (EditEmptyOverlay is not null)
            EditEmptyOverlay.Visibility = document is null ? Visibility.Visible : Visibility.Collapsed;
        if (MultitrackEmptyOverlay is not null)
            MultitrackEmptyOverlay.Visibility = multitrack.Tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (EditEffectRackButton is not null) EditEffectRackButton.IsEnabled = document is { FrameCount: > 0 };
        RefreshVstEffectStatus();
    }

    private void FileList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        BeginFileListDrag(FileList, e, DisplayedDocuments);

    private void OtherOpenFilesList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        BeginFileListDrag(OtherOpenFilesList, e, IndependentDocuments());

    private void OtherOpenFilesList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => OtherOpenFilesListDoubleClickAsync(e), nameof(OtherOpenFilesList_MouseDoubleClick), this);

    private async Task OtherOpenFilesListDoubleClickAsync(System.Windows.Input.MouseButtonEventArgs e)
    {
        var independent = IndependentDocuments();
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        var index = item is null ? -1 : OtherOpenFilesList.ItemContainerGenerator.IndexFromContainer(item);
        if (index >= 0 && index < independent.Length)
        {
            await ActivateStandaloneAsync(independent[index]);
            EditView_Click(this, new RoutedEventArgs());
        }
    }

    private void BeginFileListDrag(ListBox sourceList, System.Windows.Input.MouseButtonEventArgs e, IReadOnlyList<AudioDocument> items)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        var index = item is null ? -1 : sourceList.ItemContainerGenerator.IndexFromContainer(item);
        dragSourceDocument = index >= 0 && index < items.Count ? items[index] : null;
        dragStartPoint = e.GetPosition(FileList);
        if (dragSourceDocument is not null && MultitrackPanel.Visibility == Visibility.Visible)
        {
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0) { dragSourceDocument = null; return; }
            if (!item!.IsSelected) sourceList.SelectedIndex = index;
            draggingDocuments = sourceList.SelectedItems.OfType<FileEntry>().Select(entry => entry.Document).ToArray();
            if (draggingDocuments.Count == 0) draggingDocuments = new[] { dragSourceDocument };
            isDocumentDragging = false;
            System.Windows.Input.Mouse.Capture(this, System.Windows.Input.CaptureMode.SubTree);
            e.Handled = true;
        }
    }

    private void FileList_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (dragSourceDocument is null || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        var distance = e.GetPosition(FileList) - dragStartPoint;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        if (MultitrackPanel.Visibility != Visibility.Visible) return;
        isDocumentDragging = true;
        var target = e.GetPosition(Sequencer);
        Sequencer.UpdateDocumentDropPreview(target.X >= 0 && target.Y >= 0 && target.X < Sequencer.ActualWidth && target.Y < Sequencer.ActualHeight ? target : null);
        Cursor = System.Windows.Input.Cursors.Hand;
        HintText.Content = UiLocalization.Format("MainWindow_Drag_DropRight", dragSourceDocument.DisplayName);
    }

    private void DocumentDrag_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var source = dragSourceDocument;
        var dragging = isDocumentDragging;
        dragSourceDocument = null;
        isDocumentDragging = false;
        Cursor = null;
        Sequencer.UpdateDocumentDropPreview(null);
        if (System.Windows.Input.Mouse.Captured == this) System.Windows.Input.Mouse.Capture(null);
        if (!dragging || source is null) return;
        var point = e.GetPosition(Sequencer);
        if (point.X >= 0 && point.Y >= 0 && point.X < Sequencer.ActualWidth && point.Y < Sequencer.ActualHeight)
        {
            if (draggingDocuments.Count > 1)
            {
                var target = Sequencer.InsertionTarget(point);
                if (multitrack.Tracks.Any(track => track.Id == target.TrackId && track.IsInstrumentTrack))
                { HintText.Content = UiLocalization.GetResource("Ui_DragAudioSamplesOnto"); return; }
                ImportDocuments(draggingDocuments, target.TrackId, target.Frame);
            }
            else Sequencer.PlaceDocument(source, point);
            draggingDocuments = Array.Empty<AudioDocument>();
            e.Handled = true;
        }
    }

    private Point vstiDragStartPoint;
    private Vst3InstrumentDescriptor? dragSourceVsti;

    private void VstInstrumentsList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        dragSourceVsti = item?.DataContext as Vst3InstrumentDescriptor;
        vstiDragStartPoint = e.GetPosition(VstInstrumentsList);
    }

    private void VstInstrumentsList_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (dragSourceVsti is null || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        var distance = e.GetPosition(VstInstrumentsList) - vstiDragStartPoint;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var vsti = dragSourceVsti;
        dragSourceVsti = null;
        HintText.Content = UiLocalization.Format("MainWindow_Drag_InstrumentHint", vsti.DisplayName);
        var data = new DataObject("WaveBench.Vst3Instrument", vsti);
        DragDrop.DoDragDrop(VstInstrumentsList, data, DragDropEffects.Copy);
    }

    private void AddTrack_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(AddTrackAsync, nameof(AddTrack_Click), this);

    private async Task AddTrackAsync()
    {
        if (!ProjectIoAvailable() || !await EnsureImportProjectAsync()) return;
        projectWorkspace.ExecuteProject(new("add_track"));
        selectedTrack = multitrack.Tracks.Last();
        RefreshMultitrack();
        Sequencer.SelectTrack(selectedTrack);
        HintText.Content = UiLocalization.GetResource("Ui_NewEmptyTrackCreated");
    }

    private void ApplyBpm_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(BpmText.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var bpm))
        { HintText.Content = UiLocalization.GetResource("Ui_PleaseEnterBPMAs"); return; }
        try
        {
            if (Math.Abs(multitrack.Bpm - bpm) < 0.0001) return;
            StopPlayback();
            multitrack.SetBpm(bpm);
            multitrackDirty = true;
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
            RefreshMultitrack();
            HintText.Content = UiLocalization.Format("MainWindow_Grid_BpmSet", multitrack.Bpm);
        }
        catch (ArgumentOutOfRangeException) { HintText.Content = UiLocalization.GetResource("Ui_BPMMustBetween30"); }
    }

    private void Bpm_LostFocus(object sender, RoutedEventArgs e) => ApplyBpm_Click(sender, e);

    private void Bpm_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        ApplyBpm_Click(sender, new RoutedEventArgs());
    }

    private void TrackLane_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("WaveBench.AudioDocument") ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void TrackLane_Drop(object sender, DragEventArgs e)
    {
        if (sender is not Canvas lane || lane.DataContext is not MultitrackTrack track || e.Data.GetData("WaveBench.AudioDocument") is not AudioDocument source) return;
        const double pixelsPerBeat = 80;
        var beat = Math.Round(Math.Max(0, e.GetPosition(lane).X / pixelsPerBeat));
        multitrack.PutClipOnBeat(track, source, beat);
        selectedTrack = track;
        RefreshMultitrack();
        HintText.Content = UiLocalization.Format("MainWindow_Clip_PlacedOnTrack", source.DisplayName, track.Name, beat + 1);
        e.Handled = true;
    }

    private void RemoveTrack_Click(object sender, RoutedEventArgs e)
    {
        if (selectedTrack is null) { HintText.Content = UiLocalization.GetResource("Ui_PleaseClickTrackFirst"); return; }
        multitrack.Remove(selectedTrack);
        selectedTrack = multitrack.Tracks.LastOrDefault();
        RefreshMultitrack();
    }

    private void TrackMute_Click(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { selectedTrack = track; RefreshMultitrack(); } }
    private void TrackSolo_Click(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { selectedTrack = track; RefreshMultitrack(); } }
    private void TrackGain_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { track.Gain = e.NewValue; selectedTrack = track; } }
    private void TrackPan_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) { if (sender is FrameworkElement { DataContext: MultitrackTrack track }) { track.Pan = e.NewValue; selectedTrack = track; } }
    private void Track_Selected(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MultitrackTrack track })
        {
            selectedTrack = track;
            HintText.Content = UiLocalization.Format("MainWindow_Track_Selected", track.Name);
        }
    }

    private bool CheckProjectMediaBeforeExport()
    {
        var issues = ProjectStorage.ValidateProjectMedia(multitrack);
        if (issues.Count == 0) return true;
        var summary = string.Join("\n", issues.Take(8).Select(i => UiLocalization.Format("MainWindow_Dialog_MediaIssueLine", i.TrackName, i.ClipIndex, i.ClipName, i.Reason)));
        var more = issues.Count > 8 ? UiLocalization.Format("MainWindow_Dialog_MediaIssueMore", issues.Count - 8) : "";
        MessageBox.Show(this, UiLocalization.Format("MainWindow_Dialog_ExportBlocked", summary, more), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Warning);
        HintText.Content = UiLocalization.GetResource("Ui_ExportStoppedDueMissing");
        return false;
    }

    private void Mixdown_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(MixdownAsync, nameof(Mixdown_Click), this);

    private async Task MixdownAsync()
    {
        if (preparingMultitrack) return;
        if (!CheckProjectMediaBeforeExport()) return;
        StopPlayback();
        var workspace = Content as UIElement;
        if (workspace is not null) workspace.IsEnabled = false;
        HintText.Content = UiLocalization.GetResource("Ui_RenderingMultitrackMixdown");
        try
        {
            var samples = await Task.Run(() => multitrack.RenderMixdown());
            var mix = AudioDocument.FromSamples(samples, 2, multitrack.SampleRate, "Mixdown.wav");
            openDocuments.Add(mix);
            ActivateDocument(mix);
            await EditViewAsync();
            HintText.Content = UiLocalization.GetResource("Ui_MixdownCreatedOriginalTracks");
        }
        catch (Exception exception)
        {
            var cleanup = exception.Data["MixdownCleanupError"] as string;
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_MixdownFailed", exception.Message, (cleanup is null ? "" : $"\n\n{cleanup}")), "Mixdown");
        }
        finally { if (workspace is not null) workspace.IsEnabled = true; }
    }

    private void StreamingMixdown_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(StreamingMixdownAsync, nameof(StreamingMixdown_Click), this);

    private async Task StreamingMixdownAsync()
    {
        if (preparingMultitrack) return;
        if (!CheckProjectMediaBeforeExport()) return;
        var filter = "WAV-Audio (*.wav)|*.wav";
#if !BETA_PROFILE || COMPRESSED_AUDIO
        filter += "|MP3-Audio (*.mp3)|*.mp3|FLAC-Audio (*.flac)|*.flac|OGG Vorbis (*.ogg)|*.ogg|Opus (*.opus)|*.opus";
#endif
        var dialog = new SaveFileDialog { Filter = filter, FileName = "Mixdown.wav", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        StopPlayback();
        using var cancellation = new CancellationTokenSource();
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 18, Margin = new Thickness(16) };
        var cancel = new Button { Content = UiLocalization.GetResource("Common_Cancel"), Width = 110, Margin = new Thickness(16) };
        var panel = new StackPanel();
        panel.Children.Add(bar);
        panel.Children.Add(cancel);
        var progressWindow = new Window { Title = UiLocalization.GetResource("MainWindow_Mixdown_ProgressTitle"), Owner = this, Width = 360, Height = 150, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Content = panel };
        cancel.Click += (_, _) => { cancel.IsEnabled = false; cancellation.Cancel(); };
        var finished = false;
        progressWindow.Closing += (_, args) => { if (!finished) { args.Cancel = true; cancellation.Cancel(); cancel.IsEnabled = false; } };
        var workspace = Content as UIElement;
        if (workspace is not null) workspace.IsEnabled = false;
        preparingMultitrack = true;
        progressWindow.Show();
        var targetExt = Path.GetExtension(dialog.FileName).ToLowerInvariant();
        var writePath = targetExt == ".wav"
            ? dialog.FileName
            : Path.Combine(Path.GetTempPath(), $"wb-mixdown-{Guid.NewGuid():N}.wav");
        try
        {
            var progress = new Progress<double>(value => bar.Value = value * 100);
            await Task.Run(() => BlockMixdownRenderer.WriteWave(multitrack, writePath, cancellation.Token, progress));
            if (targetExt != ".wav")
            {
                await Task.Run(() =>
                {
                    using var mixDoc = AudioDocument.Load(writePath);
                    switch (targetExt)
                    {
                        case ".mp3": mixDoc.SaveAsMp3(dialog.FileName); break;
                        case ".flac": mixDoc.SaveAsFlac(dialog.FileName); break;
                        case ".ogg": mixDoc.SaveAsOgg(dialog.FileName); break;
                        case ".opus": mixDoc.SaveAsOpus(dialog.FileName); break;
                        default: throw new NotSupportedException($"Format '{targetExt}' wird nicht unterstützt.");
                    }
                }, cancellation.Token);
            }
            HintText.Content = UiLocalization.Format("MainWindow_Mixdown_SavedFormat", targetExt.TrimStart('.').ToUpperInvariant());
        }
        catch (OperationCanceledException exception)
        {
            HintText.Content = UiLocalization.GetResource("Ui_MixdownCancelled");
            if (exception.Data["MixdownCleanupError"] is string cleanup)
                AppDialog.ShowWarning(this, cleanup, "Mixdown");
        }
        catch (Exception exception)
        {
            var cleanup = exception.Data["MixdownCleanupError"] as string;
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_MixdownFailed", exception.Message, (cleanup is null ? "" : $"\n\n{cleanup}")), "Mixdown");
        }
        finally
        {
            if (targetExt != ".wav") try { if (File.Exists(writePath)) File.Delete(writePath); } catch { }
            finished = true;
            progressWindow.Close();
            preparingMultitrack = false;
            if (workspace is not null) workspace.IsEnabled = true;
        }
    }

    private void PlayMultitrack_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => PlayMultitrackAsync(sender, e), nameof(PlayMultitrack_Click), this);

    private async Task PlayMultitrackAsync(object sender, RoutedEventArgs e)
    {
        if (preparingMultitrack) return;
        if (isPlaying) return;
        if (useExperimentalBlockPlayback && liveTrackPreview is null) { await PlayBlockMultitrackAsync(); return; }
        try
        {
            preparingMultitrack = true;
            var workspace = Content as UIElement;
            if (workspace is not null) workspace.IsEnabled = false;
            Sequencer.IsEnabled = false;
            FileList.IsEnabled = false;
            BpmText.IsEnabled = false;
            var version = ++playbackPreparationVersion;
            HintText.Content = UiLocalization.GetResource("Ui_PreparingMultitrackPlayback");
            var activeOverlay = liveTrackPreview;
            var extendForRecording = isMidiTrackRecording;
            var provider = await Task.Run(() => new MultitrackWaveProvider(multitrack, liveOverlay: activeOverlay, extendForRecording: extendForRecording));
            if (version != playbackPreparationVersion) return;
            if (provider.FrameCount == 0 && !extendForRecording)
            { Sequencer.PositionSeconds = 0; multitrack.CursorPosition = 0; HintText.Content = UiLocalization.GetResource("Ui_NoAudioClipsPlay"); return; }
            StopPreview();
            var range = Sequencer.GetPlaybackRange();
            var cursorFrame = (long)Math.Max(0, Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate));
            var resumeAtCursor = resumeMultitrackPosition; resumeMultitrackPosition = false;
            var start = isMidiTrackRecording ? midiRecordStartFrame
                : provider.FrameCount == 0 ? 0 : (resumeAtCursor ? cursorFrame : range?.Start ?? (cursorFrame < provider.FrameCount ? cursorFrame : 0));
            if (range.HasValue && start >= provider.FrameCount && !isMidiTrackRecording) throw new InvalidOperationException("Die Auswahl liegt hinter dem letzten Sample. Bitte einen Bereich mit Audio markieren.");
            var count = Math.Max(0, Math.Min(range.HasValue && resumeAtCursor ? range.Value.Start + range.Value.Count - start : range?.Count ?? (provider.FrameCount - start), provider.FrameCount - start));
            if (isMidiTrackRecording)
                provider.ConfigurePlayback(start, Math.Max(1, provider.FrameCount - start), loop: false);
            else if (provider.FrameCount > 0)
            {
                if (range.HasValue)
                {
                    provider.ConfigurePlayback(range.Value.Start, Math.Min(range.Value.Count, provider.FrameCount - range.Value.Start), loopPlaybackEnabled);
                    if (start > range.Value.Start) provider.Seek(start);
                }
                else
                {
                    provider.ConfigurePlayback(0, provider.FrameCount, loopPlaybackEnabled);
                    if (start > 0) provider.Seek(start);
                }
            }
            multitrackMixer = provider;
            provider.MetronomeEnabled = MetronomeButton?.IsChecked == true;
            multitrackPlaybackDocument = AudioDocument.FromSamples(new float[2], 2, multitrack.SampleRate);
            loopSelection = false; // Multitrack mixer wraps internally and accepts live range updates.
            if (isMidiTrackRecording && activeOverlay is not null && midiRecordTrack is not null)
            {
                midiAudioTake = new LiveInstrumentTake(multitrack.SampleRate);
                activeOverlay.StartAudioRecording(midiAudioTake);
                Sequencer.BeginRecordingPreview(midiRecordTrack.Id, midiRecordStartFrame, midiAudioTake);
            }
            StartPlayback(start, count, multitrackPlaybackDocument, provider);
            var status = loopPlaybackEnabled ? "Mehrspur-Schleife läuft." : "Mehrspurprojekt wird gemeinsam wiedergegeben.";
            HintText.Content = provider.PreparationWarnings.Count == 0
                ? status
                : $"{status} Hinweis: {string.Join(" | ", provider.PreparationWarnings)}";
        }
        catch (NotSupportedException) when (liveTrackPreview is null)
        {
            preparingMultitrack = false;
            Sequencer.IsEnabled = !isMidiTrackRecording && !midiFinalizing; FileList.IsEnabled = !isMidiTrackRecording && !midiFinalizing; BpmText.IsEnabled = !isMidiTrackRecording && !midiFinalizing;
            if (Content is UIElement ws) ws.IsEnabled = true;
            await PlayBlockMultitrackAsync();
            return;
        }
        catch (Exception exception)
        {
            StopPlayback();
            if (isMidiTrackRecording) await FinishMidiTrackRecordingAsync();
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_MultitrackPlaybackCouldNot", exception.Message), UiLocalization.GetResource("MainWindow_Playback"));
        }
        finally
        {
            preparingMultitrack = false;
            Sequencer.IsEnabled = !isMidiTrackRecording && !midiFinalizing; FileList.IsEnabled = !isMidiTrackRecording && !midiFinalizing; BpmText.IsEnabled = !isMidiTrackRecording && !midiFinalizing;
            if (Content is UIElement workspace) workspace.IsEnabled = true;
        }
    }

    private void RestartBlockPlayback() =>
        UiAsyncRunner.FireAndForget(RestartBlockPlaybackAsync, nameof(RestartBlockPlayback), this);

    private async Task RestartBlockPlaybackAsync()
    {
        if (blockPlayback is null || preparingMultitrack) return;
        var cursor = (long)(Sequencer.PositionSeconds * multitrack.SampleRate);
        StopPlayback();
        await PlayBlockMultitrackAsync(cursor);
    }
    private void BlockPlaybackFailed(PreparedMultitrackPlayback source, Exception exception)
    {
        if (!ReferenceEquals(blockPlayback, source)) return;
        StopPlayback();
        HintText.Content = UiLocalization.Format("MainWindow_Render_ErrorWithFallback", exception.GetBaseException().Message);
    }
    private async Task PlayBlockMultitrackAsync(long? cursor = null)
    {
        if (preparingMultitrack) return;
        var resumeFromPause = resumeMultitrackPosition; resumeMultitrackPosition = false;
        preparingMultitrack = true;
        var version = ++playbackPreparationVersion;
        using var cancellation = new CancellationTokenSource();
        blockPreparationCancellation = cancellation;
        PreparedMultitrackSession? session = null;
        PreparedMultitrackPlayback? prepared = null;
        var cancel = new Button { Content = UiLocalization.GetResource("Common_Cancel"), Margin = new Thickness(12), MinWidth = 100 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindow_PreparePlayback_Text"), Margin = new Thickness(12) });
        panel.Children.Add(cancel);
        var progress = new Window
        {
            Owner = this,
            Title = UiLocalization.GetResource("MainWindow_PreparePlayback_Title"),
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var finished = false;
        Exception? preparationError = null;
        cancel.Click += (_, _) => { cancellation.Cancel(); cancel.IsEnabled = false; };
        progress.Closing += (_, args) => { if (!finished) { args.Cancel = true; cancellation.Cancel(); cancel.IsEnabled = false; } };
        try
        {
            if (!await blockStopPending && retiringBlock is { } previous &&
                !await previous.StopAsync(TimeSpan.FromSeconds(2)))
                throw new TimeoutException("Die vorherige Wiedergabe ist noch nicht beendet. Bitte den blockierten Geräte- oder Dateizugriff prüfen.");
            retiringBlock = null;
            if (await Task.WhenAny(unpublishedPreparationCleanup, Task.Delay(TimeSpan.FromSeconds(2))) != unpublishedPreparationCleanup)
                throw new TimeoutException("Die vorherige Audiovorbereitung hält noch Ressourcen.");
            await unpublishedPreparationCleanup;
            var snapshot = multitrack.Snapshot();
            var controls = multitrack.Tracks.ToArray();
            if (Content is UIElement workspace) workspace.IsEnabled = false;
            progress.Show();
            session = await Task.Run(() => new PreparedMultitrackSession(snapshot, controls, cancellation.Token));
            cancellation.Token.ThrowIfCancellationRequested();
            if (version != playbackPreparationVersion) return;
            prepared = new PreparedMultitrackPlayback(session, bufferBlocks: blockBufferBlocks);
            session = null;
            var range = Sequencer.GetPlaybackRange();
            var start = !resumeFromPause && range.HasValue ? range.Value.Start : Math.Clamp(cursor ?? (long)(Sequencer.PositionSeconds * multitrack.SampleRate), 0, prepared.FrameCount - 1);
            var count = Math.Min(range?.Count ?? prepared.FrameCount - start, prepared.FrameCount - start);
            var configuring = range.HasValue
                ? prepared.ConfigurePlaybackAsync(range.Value.Start, Math.Min(range.Value.Count, prepared.FrameCount - range.Value.Start), loopPlaybackEnabled, start, cancellation.Token)
                : prepared.ConfigurePlaybackAsync(0, prepared.FrameCount, loopPlaybackEnabled, start, cancellation.Token);
            try { await configuring.WaitAsync(cancellation.Token); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // The transport still owns an opening/blocked reader. Retire it
                // below, without making the Cancel button wait for native I/O.
                _ = ObservePlaybackCleanupAsync(configuring);
                throw;
            }
            cancellation.Token.ThrowIfCancellationRequested();
            if (version != playbackPreparationVersion) return;
            blockPlayback = prepared;
            multitrackPlaybackDocument = AudioDocument.FromSamples(new float[2], 2, multitrack.SampleRate);
            loopSelection = false;
            StartPlayback(start, count, multitrackPlaybackDocument, prepared);
            prepared = null;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { HintText.Content = UiLocalization.GetResource("Ui_AudioPreparationCancelled"); }
        catch (Exception exception)
        {
            preparationError = exception;
            try { StopPlayback(); } catch (Exception cleanup) { exception.Data["PlaybackStopError"] = cleanup; }
        }
        finally
        {
            preparationError = PlaybackPreparationCleanup.Run(preparationError,
                () => RetireUnpublishedPlayback(prepared, session),
                () =>
                {
                    if (ReferenceEquals(blockPreparationCancellation, cancellation)) blockPreparationCancellation = null;
                    preparingMultitrack = false;
                },
                () => { if (Content is UIElement workspace) workspace.IsEnabled = true; },
                () => { finished = true; progress.Close(); });
            if (preparationError is not null)
                MessageBox.Show(this, UiLocalization.Format("MainWindow_Dialog_ExperimentalPlaybackFailed", preparationError.Message, preparationError.Data["PlaybackCleanupError"]),
                    "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RetireUnpublishedPlayback(PreparedMultitrackPlayback? prepared, PreparedMultitrackSession? session)
    {
        if (prepared is not null)
        {
            prepared.Dispose();
            retiringBlock = prepared;
            blockStopPending = prepared.StopAsync(TimeSpan.FromSeconds(2));
            _ = ObservePlaybackCleanupAsync(blockStopPending);
        }
        if (session is not null)
        {
            unpublishedPreparationCleanup = Task.Run(async () =>
            {
                session.Dispose();
                await session.Completion.ConfigureAwait(false);
            });
            _ = ObservePlaybackCleanupAsync(unpublishedPreparationCleanup);
        }
    }
    private async Task ObservePlaybackCleanupAsync(Task completion)
    {
        try { await completion; }
        catch (OperationCanceledException) { }
        catch (Exception error) { HintText.Content = UiLocalization.Format("MainWindow_AudioRelease_Error", error.GetBaseException().Message); }
    }

    private void UpdateMultitrackPlaybackRange() =>
        UiAsyncRunner.FireAndForget(UpdateMultitrackPlaybackRangeAsync, nameof(UpdateMultitrackPlaybackRange), this);

    private async Task UpdateMultitrackPlaybackRangeAsync()
    {
        if (blockPlayback is { } active)
        {
            var selected = Sequencer.GetPlaybackRange();
            var selectedStart = selected?.Start ?? 0;
            var selectedCount = Math.Min(selected?.Count ?? active.FrameCount, active.FrameCount - selectedStart);
            try { await active.ConfigurePlaybackAsync(selectedStart, selectedCount, loopPlaybackEnabled); }
            catch (Exception exception) { BlockPlaybackFailed(active, exception); }
            return;
        }
        if (multitrackMixer is not { } mixer) return;
        var range = Sequencer.GetPlaybackRange();
        var start = range?.Start ?? 0;
        var count = range?.Count ?? mixer.FrameCount;
        mixer.ConfigurePlayback(start, count, loopPlaybackEnabled);
    }

    private void RefreshMultitrack()
    {
        Sequencer.SetProject(multitrack);
        if (MultitrackEmptyOverlay is not null)
            MultitrackEmptyOverlay.Visibility = multitrack.Tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshFileList(); RefreshDocumentTabs();
        if (!BpmText.IsKeyboardFocusWithin)
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        MultitrackInfo.Text = multitrack.Tracks.Count == 0
            ? UiLocalization.GetResource("MainWindow_NoTracksYet")
            : UiLocalization.Format("MainWindow_TrackSBPMHz", multitrack.Tracks.Count, multitrack.Bpm, multitrack.SampleRate);
        UpdateSelectionText();
        RefreshEditingContext();
        UpdateUndoRedoState();
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void OpenAudio(string fileName, bool switchToEditView = true)
    {
        if (clipEditSession is not null) { HintText.Content = UiLocalization.GetResource("Ui_PleaseApplyDiscardClip_2"); return; }
        var fullPath = Path.GetFullPath(fileName);
        var audioDir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(audioDir) && !string.Equals(appSettings.LastOpenedAudioDirectory, audioDir, StringComparison.OrdinalIgnoreCase))
        {
            appSettings.LastOpenedAudioDirectory = audioDir;
            appSettings.Save();
        }
        var existing = openDocuments.FirstOrDefault(d => !string.IsNullOrWhiteSpace(d.SourcePath) &&
            string.Equals(Path.GetFullPath(d.SourcePath), fullPath, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            ActivateDocument(existing);
            if (switchToEditView) EditView_Click(this, new RoutedEventArgs());
            HintText.Content = UiLocalization.Format("MainWindow_Document_AlreadyOpen", existing.DisplayName);
            return;
        }
        try
        {
            StopPlayback();
            var loaded = AudioDocument.Load(fullPath);
            var stem = Path.GetFileNameWithoutExtension(fullPath);
            if (stem.Length == 64 && stem.All(Uri.IsHexDigit))
            {
                var friendly = TryResolveLibraryDisplayName(fullPath, stem);
                if (!string.IsNullOrWhiteSpace(friendly)) loaded.DisplayName = friendly;
            }
            openDocuments.Add(loaded);
            ActivateDocument(loaded);
            RecordRecentAudio(fullPath);
            if (switchToEditView) EditView_Click(this, new RoutedEventArgs());
            HintText.Content = UiLocalization.Format("MainWindow_AudioLoadedDragMouse", loaded.DisplayName);
        }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.Format("MainWindow_TheFileCouldNot", exception.Message), UiLocalization.GetResource("MainWindow_OpenFile")); }
    }

    private string? TryResolveLibraryDisplayName(string fullPath, string hash)
    {
        try
        {
            var parent1 = Path.GetDirectoryName(fullPath);
            var parent2 = parent1 is null ? null : Path.GetDirectoryName(parent1);
            var parent3 = parent2 is null ? null : Path.GetDirectoryName(parent2);
            var candidates = new[] { parent2, parent3, appSettings.SampleLibrary?.LocalPath }
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var rootDir in candidates)
            {
                var metaPath = Path.Combine(rootDir!, "Knowledge", "InstrumentCatalog", $"{hash}.json");
                if (!File.Exists(metaPath)) continue;
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(metaPath));
                if (doc.RootElement.TryGetProperty("source", out var src) &&
                    src.ValueKind == System.Text.Json.JsonValueKind.Object &&
                    src.TryGetProperty("fileName", out var fn) &&
                    fn.GetString() is { Length: > 0 } fileName)
                    return fileName;
                if (doc.RootElement.TryGetProperty("relativePath", out var rel) &&
                    rel.GetString() is { Length: > 0 } relPath)
                {
                    var relName = Path.GetFileName(relPath);
                    if (!string.Equals(Path.GetFileNameWithoutExtension(relName), hash, StringComparison.OrdinalIgnoreCase))
                        return relName;
                }
                if (doc.RootElement.TryGetProperty("origin", out var origin) &&
                    origin.GetString() is { Length: > 0 } originName &&
                    originName != "unknown" && originName != "export")
                    return $"{originName}_{hash[..8]}.wav";
            }
        }
        catch (Exception ex) { AppDialog.TraceCatch(ex, "ResolveLibraryDisplayName"); }
        return null;
    }

    private void EditorPanel_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void EditorPanel_Drop(object sender, DragEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => EditorPanelDropAsync(e), nameof(EditorPanel_Drop), this);

    private async Task EditorPanelDropAsync(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            e.Handled = true;
            await OpenContextFilesAsync(files);
        }
    }

    private void ActivateDocument(AudioDocument documentToActivate)
    {
        if (clipEditSession is not null && !ReferenceEquals(clipEditSession.WorkingDocument, documentToActivate))
        { HintText.Content = UiLocalization.GetResource("Ui_PleaseApplyDiscardClip_2"); RefreshFileList(); return; }
        if (!openDocuments.Contains(documentToActivate)) openDocuments.Add(documentToActivate);
        isActivatingDocument = true;
        StopPlayback();
        document = documentToActivate;
        documentToActivate.PeakCacheReady -= Document_PeakCacheReady;
        documentToActivate.PeakCacheReady += Document_PeakCacheReady;
        documentToActivate.SpectrogramReady -= Document_SpectrogramReady;
        documentToActivate.SpectrogramReady += Document_SpectrogramReady;
        if (documentToActivate.IsStreaming)
            Waveform.SetStreamingPreview(documentToActivate.WaveformSamples, documentToActivate.Channels, documentToActivate.SampleRate, documentToActivate.FrameCount);
        else
            Waveform.SetAudio(documentToActivate.Samples, documentToActivate.Channels, documentToActivate.SampleRate);
        Waveform.SetPeakCache(documentToActivate.PeakCache);
        Waveform.SetSpectrogram(documentToActivate.Spectrogram);
        Waveform.SetMarkers(documentToActivate.Markers);
        Waveform.ShowAll();
        if (SpectrogramMenuItem.IsChecked) documentToActivate.RequestSpectrogram();
        RefreshDocumentTabs();
        RefreshDocumentInfo();
        RefreshFileList();
        UpdateSelectionText();
        UpdateUndoRedoState();
        isActivatingDocument = false;
        RefreshEditingContext();
    }

    private void RefreshDocumentInfo()
    {
        RefreshEditingContext();
        if (document is null)
        {
            DurationText.Text = UiLocalization.GetResource("MainWindow_Length000000");
            FormatText.Text = UiLocalization.GetResource("MainWindow_RateChannels");
            ViewRangeText.Text = "0:00.000 – 0:00.000";
            return;
        }
        DurationText.Text = UiLocalization.Format("MainWindow_Length", FormatTime(document.Duration));
        FormatText.Text = $"{document.SampleRate:N0} Hz · {ChannelText(document.Channels)} · 32-bit float";
        ViewRangeText.Text = $"0:00.000 – {FormatTime(document.Duration)}";
    }

    private static void ReplaceItemsSource(System.Windows.Controls.ListBox list, System.Collections.IEnumerable source)
    {
        list.ItemsSource = null;
        list.Items.Clear();
        list.ItemsSource = source;
    }

    private static void ReplaceItemsSource(System.Windows.Controls.ItemsControl itemsControl, System.Collections.IEnumerable source)
    {
        itemsControl.ItemsSource = null;
        itemsControl.Items.Clear();
        itemsControl.ItemsSource = source;
    }

    private readonly HashSet<AudioDocument> clipWorkflowDocuments = new();
    private IReadOnlyList<AudioDocument> DisplayedDocuments => VisibleDocuments();
    private readonly HashSet<AudioDocument> projectManagedDocuments = new();

    private void RefreshDocumentTabs()
    {
        ReplaceItemsSource(DocumentTabs, DisplayedDocuments.Select(d => new DocumentTabItem(d, ReferenceEquals(d, document))).ToList());
    }

    private void RefreshFileList()
    {
        isRefreshingFileList = true;
        var displayItems = DisplayedDocuments.Select(d => new FileEntry(d)).ToList();
        if (displayItems.Count == 0)
            ReplaceItemsSource(FileList, new[] { new ListBoxItem { Content = UiLocalization.GetResource("MainWindow_NoFileOpen"), Foreground = TryFindResource("Muted") as Brush ?? Brushes.Gray, IsHitTestVisible = false } });
        else
            ReplaceItemsSource(FileList, displayItems);
        var currentIndex = document is null ? -1 : DisplayedDocuments.ToList().IndexOf(document);
        if (currentIndex >= 0 && currentIndex < displayItems.Count) FileList.SelectedIndex = currentIndex;
        RefreshOtherOpenFiles();
        RefreshDocumentTabs();
        isRefreshingFileList = false;
        RefreshEditingContext();
    }

    private void NewDocument_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(NewDocumentAsync, nameof(NewDocument_Click), this);

    private async Task NewDocumentAsync()
    {
        if (!await ResolveClipSessionAsync(true, false)) return;
        var name = UiLocalization.Format("MainWindow_UntitledWav", nextUntitledNumber++);
        var newDoc = AudioDocument.CreateEmpty(2, 44100, name);
        openDocuments.Add(newDoc);
        ActivateDocument(newDoc);
        ShowEditView();
        HintText.Content = UiLocalization.Format("MainWindow_Document_NewCreated", name);
    }

    private void NewFromSelection_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(NewFromSelectionAsync, nameof(NewFromSelection_Click), this);

    private async Task NewFromSelectionAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) return;
        if (document is null || Waveform.GetSelection() is not Selection selection || selection.Length <= 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindow_PleaseSelectRangeWaveform"));
            return;
        }
        StopPlayback();
        var extracted = document.Extract(selection);
        if (!await ResolveClipSessionAsync(true, false)) return;
        var newDocument = AudioDocument.FromSamples(extracted.Samples, extracted.Channels, extracted.SampleRate);
        newDocument.DisplayName = UiLocalization.Format("MainWindow_Untitled", nextUntitledNumber++);
        newDocument.MarkModified();
        openDocuments.Add(newDocument);
        ActivateDocument(newDocument);
        HintText.Content = UiLocalization.Format("MainWindow_Document_CreatedFromSelection", newDocument.DisplayName, selection.Length);
    }

    private void SplitAtCursor_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(SplitAtCursorAsync, nameof(SplitAtCursor_Click), this);

    private async Task SplitAtCursorAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var project = multitrack;
            var track = selectedTrack;
            var splitFrame = (long)Math.Round(Sequencer.PositionSeconds * project.SampleRate);
            var clip = Sequencer.ActiveClip ?? track?.Clips.LastOrDefault(c => splitFrame > c.StartFrame && splitFrame < c.StartFrame +
                (long)Math.Round(c.SourceFrameCount * c.DurationScale * project.SampleRate / c.Source.SampleRate));
            if (track is null || clip is null || !track.Clips.Contains(clip) || splitFrame <= clip.StartFrame ||
                splitFrame >= clip.StartFrame + (long)Math.Round(clip.SourceFrameCount * clip.DurationScale * project.SampleRate / clip.Source.SampleRate))
            { HintText.Content = UiLocalization.GetResource("Ui_ClickInsideDesiredClip"); return; }
            if (!ProjectIoAvailable()) return;
            try
            {
                if (!await StopForProjectAsync() || !ReferenceEquals(project, multitrack) || !project.Tracks.Contains(track) || !track.Clips.Contains(clip)) return;
                var result = projectWorkspace.Execute(new("split", track.Id, clip.Id, Frame: splitFrame));
                foreach (var part in result.Documents) openDocuments.Add(part);
                RefreshMultitrack(); RefreshFileList(); RefreshDocumentTabs();
                Sequencer.PositionSeconds = splitFrame / (double)project.SampleRate;
                HintText.Content = UiLocalization.GetResource("Ui_ClipSplitAtCursor");
            }
            catch (Exception exception)
            { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_SplitAtCursor")); }
            return;
        }
        if (clipEditSession is not null)
        { HintText.Content = UiLocalization.GetResource("Ui_ApplyReturnFromClip"); return; }
        if (document is null) return;
        var frame = Waveform.CursorSample;
        if (frame <= 0 || frame >= document.FrameCount)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindow_PleasePositionCursorInside"), UiLocalization.GetResource("MainWindow_SplitAtCursor_2"));
            return;
        }
        if (!ProjectIoAvailable() || !await StopForProjectAsync()) return;
        try
        {
            var parts = DocumentSplit.CopyAtCursor(document, frame);
            openDocuments.Add(parts.Left); openDocuments.Add(parts.Right);
            ActivateDocument(parts.Right);
            Waveform.SetCursor(0);
            HintText.Content = UiLocalization.GetResource("Ui_CreatedTwoSeparateDocuments");
        }
        catch (Exception exception)
        {
            AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_SplitFileAtCursor"));
        }
    }

    private void KeepSelection_Click(object sender, RoutedEventArgs e)
    {
        if (document is null || Waveform.GetSelection() is not Selection selection || selection.Length <= 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindow_PleaseSelectRangeWaveform"), UiLocalization.GetResource("MainWindow_TrimSelection"));
            return;
        }
        StopPlayback();
        document.Keep(selection);
        RefreshAfterEdit();
        Waveform.ShowAll();
        HintText.Content = UiLocalization.Format("MainWindow_Edit_TrimmedToSelection", selection.Length);
    }

    private void RestoreLastSelection_Click(object sender, RoutedEventArgs e)
    {
        if (Waveform.RestoreLastSelection())
            HintText.Content = UiLocalization.GetResource("Ui_LastSelectionRestored");
        else
            HintText.Content = UiLocalization.GetResource("Ui_NoPreviousSelectionRestore");
    }

    private void CloseDocument_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(CloseDocumentAsync, nameof(CloseDocument_Click), this);

    private async Task CloseDocumentAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            if (!await ConfirmProjectDiscardAsync()) return;
            if (!await StopForProjectAsync()) return;
            projectWorkspace.New();
            selectedTrack = null;
            ResetOpenDocumentsForProject();
            RefreshMultitrack();
            EditView_Click(this, new RoutedEventArgs());
            HintText.Content = UiLocalization.GetResource("Ui_ProjectClosed");
            return;
        }
        CloseDocument();
    }

    private void DocumentTab_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is DocumentTabItem item)
            UiAsyncRunner.FireAndForget(() => ActivateStandaloneAsync(item.Document), nameof(DocumentTab_Click), this);
    }

    private void DocumentTabClose_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => DocumentTabCloseAsync(sender), nameof(DocumentTabClose_Click), this);

    private async Task DocumentTabCloseAsync(object sender)
    {
        if ((sender as Button)?.Tag is DocumentTabItem item)
        {
            if (ReferenceEquals(clipEditSession?.WorkingDocument, item.Document)) await ResolveClipSessionAsync(true, true);
            else RequestCloseDocument(item.Document);
        }
    }

    private bool CloseDocument()
    {
        if (document is null) return true;
        return RequestCloseDocument(document);
    }

    private SavePromptResult ShowSavePrompt(string displayName)
    {
        var dialog = new Window
        {
            Title = "WaveBench Pro",
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 360,
            ShowInTaskbar = false,
            Background = (Brush)FindResource("Surface"),
            Foreground = (Brush)FindResource("Text"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13
        };
        var result = SavePromptResult.Cancel;
        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock
        {
            Text = UiLocalization.Format("MainWindow_CloseWhatWouldYou", displayName),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 16)
        });
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var saveButton = new Button { Content = UiLocalization.GetResource("MainWindow_Save"), IsDefault = true, MinWidth = 100, FontSize = 13, Margin = new Thickness(0, 0, 8, 0) };
        var discardButton = new Button
        {
            Content = UiLocalization.GetResource("MainWindow_Close"),
            MinWidth = 100,
            FontSize = 13,
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = UiLocalization.GetResource("MainWindow_CloseWithoutSaving")
        };
        var cancelButton = new Button { Content = UiLocalization.GetResource("MainWindow_Cancel"), IsCancel = true, MinWidth = 100, FontSize = 13 };
        saveButton.Click += (_, _) => { result = SavePromptResult.Save; dialog.DialogResult = true; };
        discardButton.Click += (_, _) => { result = SavePromptResult.Discard; dialog.DialogResult = true; };
        cancelButton.Click += (_, _) => { result = SavePromptResult.Cancel; dialog.DialogResult = false; };
        buttons.Children.Add(saveButton);
        buttons.Children.Add(discardButton);
        buttons.Children.Add(cancelButton);
        root.Children.Add(buttons);
        dialog.Content = root;
        dialog.ShowDialog();
        return result;
    }

    private bool ConfirmCloseAllDocuments()
    {
        foreach (var candidate in openDocuments.ToList())
        {
            if (multitrack.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, candidate))) || projectWorkspace.RetainsSource(candidate)) continue;
            if (!candidate.IsModified) continue;
            var prompt = ShowSavePrompt(candidate.DisplayName);
            if (prompt == SavePromptResult.Cancel) return false;
            if (prompt == SavePromptResult.Save)
            {
                ActivateDocument(candidate);
                if (!SaveCurrent()) return false;
            }
        }
        foreach (var candidate in openDocuments) ResolveDocumentRecovery(candidate);
        return true;
    }

    private bool ConfirmDocumentClose(AudioDocument documentToClose)
    {
        if (ReferenceEquals(clipEditSession?.WorkingDocument, documentToClose))
        { HintText.Content = UiLocalization.GetResource("Ui_ChooseBackMultitrackDiscard"); return false; }
        if (recorder.IsRecording && ReferenceEquals(documentToClose, recordingTargetDocument))
        {
            HintText.Content = UiLocalization.GetResource("Ui_TheRecordingTargetDocument");
            return false;
        }
        if (documentToClose.IsModified && !projectManagedDocuments.Contains(documentToClose))
        {
            var prompt = ShowSavePrompt(documentToClose.DisplayName);
            if (prompt == SavePromptResult.Cancel) return false;
            if (prompt == SavePromptResult.Save)
            {
                ActivateDocument(documentToClose);
                if (!SaveCurrent()) return false;
            }
        }
        return true;
    }
    private bool RequestCloseDocument(AudioDocument documentToClose, bool removeProjectClips = false, bool alreadyConfirmed = false)
    {
        if (!alreadyConfirmed && !ConfirmDocumentClose(documentToClose)) return false;
        var index = openDocuments.IndexOf(documentToClose);
        if (index < 0) return true;
        ResolveDocumentRecovery(documentToClose);
        StopPlayback();
        if (removeProjectClips && multitrack.RemoveSource(documentToClose) > 0)
        {
            if (selectedTrack is not null && !multitrack.Tracks.Contains(selectedTrack)) selectedTrack = multitrack.Tracks.FirstOrDefault();
            multitrackDirty = true;
            RefreshMultitrack();
        }
        openDocuments.RemoveAt(index);
        Sequencer.ClearCopiedSource(documentToClose);
        var isUsedInMultitrack = multitrack?.Tracks.Any(t => t.Clips.Any(c => ReferenceEquals(c.Source, documentToClose))) == true;
        if (isUsedInMultitrack || projectWorkspace.RetainsSource(documentToClose))
            projectWorkspace.RetireDocument(documentToClose);
        else
        {
            documentToClose.Dispose();
        }
        if (openDocuments.Count == 0)
        {
            document = null;
            Waveform.SetAudio(Array.Empty<float>(), 1, 44100);
            RefreshDocumentTabs();
            StartText.Content = UiLocalization.GetResource("Selection_StartEmpty");
            EndText.Content = UiLocalization.GetResource("Selection_EndEmpty");
            SelectionText.Content = UiLocalization.GetResource("Selection_DurationEmpty");
            SampleText.Content = UiLocalization.GetResource("Selection_SamplesEmpty");
            RefreshDocumentInfo();
            RefreshFileList();
            UpdateUndoRedoState();
        }
        else
        {
            var nextIndex = Math.Clamp(index, 0, openDocuments.Count - 1);
            ActivateDocument(openDocuments[nextIndex]);
        }
        return true;
    }

    private void Document_PeakCacheReady(object? sender, EventArgs e)
    {
        if (sender is not AudioDocument source) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (ReferenceEquals(document, source)) Waveform.SetPeakCache(source.PeakCache);
        }));
    }

    private void Document_SpectrogramReady(object? sender, EventArgs e)
    {
        if (sender is not AudioDocument source) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (ReferenceEquals(document, source)) Waveform.SetSpectrogram(source.Spectrogram);
        }));
    }

    private void Save_Click(object sender, RoutedEventArgs e) => SaveCurrent();

    private void ToolbarSave_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(ToolbarSaveAsync, nameof(ToolbarSave_Click), this);

    private async Task ToolbarSaveAsync()
    {
        if (clipEditSession is not null)
        { if (await ResolveClipSessionAsync(true, true)) await SaveProjectAsync(false); return; }
        if (MultitrackPanel.Visibility == Visibility.Visible)
            await SaveProjectAsync(false);
        else
            SaveCurrent();
    }

    private void ResolveDocumentRecovery(AudioDocument savedOrClosed) =>
        UiAsyncRunner.FireAndForget(() => ResolveDocumentRecoveryAsync(savedOrClosed), nameof(ResolveDocumentRecovery), this);

    private async Task ResolveDocumentRecoveryAsync(AudioDocument savedOrClosed)
    {
        if (!documentRecoveryIds.Remove(savedOrClosed, out var identity)) return;
        try { await ProjectRecovery.ResolveAsync(identity, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { HintText.Content = UiLocalization.Format("MainWindow_Recovery_Incomplete", exception.Message); }
    }

    private bool SaveCurrent()
    {
        if (document is null)
        {
            HintText.Content = UiLocalization.GetResource("MainWindow_NoFileLoaded");
            return false;
        }
        var extension = Path.GetExtension(document.SourcePath);
        if (!string.IsNullOrWhiteSpace(document.SourcePath) &&
            string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                document.SaveInSourceWaveFormat(document.SourcePath);
                document.MarkSaved();
                ResolveDocumentRecovery(document);
                RefreshFileList();
                HintText.Content = UiLocalization.Format("MainWindow_File_SavedPath", document.SourcePath);
                return true;
            }
            catch (Exception exception)
            {
                AppDialog.ShowError(this, UiLocalization.Format("MainWindow_SaveFailed", exception.Message));
                return false;
            }
        }
        if (string.IsNullOrWhiteSpace(document.SourcePath) && !string.IsNullOrWhiteSpace(appSettings.WavesDirectory))
        {
            try
            {
                Directory.CreateDirectory(appSettings.WavesDirectory);
                // Generated names may contain an extension before a suffix ("loop.wav – Teil 2").
                // GetFileNameWithoutExtension would collapse all such parts to "loop".
                var name = StandaloneSaveNaming.WaveBaseName(document.DisplayName);
                var target = Path.Combine(appSettings.WavesDirectory, SanitizeFileName(name) + ".wav");
                if (File.Exists(target)) return SaveAsCurrent();
                document.SaveAsWave(target, 24);
                document.UpdateSourcePath(target);
                document.MarkSaved();
                ResolveDocumentRecovery(document);
                RecordRecentAudio(target);
                RefreshFileList();
                HintText.Content = UiLocalization.Format("MainWindow_File_SavedPath", target);
                return true;
            }
            catch (Exception exception)
            {
                AppDialog.ShowError(this, UiLocalization.Format("MainWindow_SaveFailed", exception.Message));
                return false;
            }
        }
        return SaveAsCurrent();
    }

    private void SaveAs_Click(object sender, RoutedEventArgs e) => SaveAsCurrent();

    private bool SaveAsCurrent()
    {
        if (document is null)
        {
            HintText.Content = UiLocalization.GetResource("MainWindow_NoFileLoaded");
            return false;
        }
        var editedSuffix = UiLocalization.GetResource("MainWindow_EditedWav");
#if BETA_PROFILE && !COMPRESSED_AUDIO
        var dialog = new SaveFileDialog { Filter = "WAV 16-Bit PCM|*.wav|WAV 24-Bit PCM|*.wav|WAV 32-Bit Float|*.wav", FilterIndex = 2, FileName = $"{Path.GetFileNameWithoutExtension(document.DisplayName)}{editedSuffix}" };
#else
        var dialog = new SaveFileDialog { Filter = "WAV 16-Bit PCM|*.wav|WAV 24-Bit PCM|*.wav|WAV 32-Bit Float|*.wav|MP3 192 kBit/s|*.mp3|MP3 320 kBit/s|*.mp3|FLAC|*.flac|OGG Vorbis|*.ogg|Opus|*.opus", FilterIndex = 2, FileName = $"{Path.GetFileNameWithoutExtension(document.DisplayName)}{editedSuffix}" };
#endif
        if (Directory.Exists(appSettings.WavesDirectory)) dialog.InitialDirectory = appSettings.WavesDirectory;
        AddLibraryPlaces(dialog);
        if (dialog.ShowDialog(this) != true) return false;
        try
        {
            switch (dialog.FilterIndex)
            {
                case 4: document.SaveAsMp3(dialog.FileName, 192); break;
                case 5: document.SaveAsMp3(dialog.FileName, 320); break;
                case 6: document.SaveAsFlac(dialog.FileName); break;
                case 7: document.SaveAsOgg(dialog.FileName); break;
                case 8: document.SaveAsOpus(dialog.FileName); break;
                default:
                    var bits = dialog.FilterIndex switch { 1 => 16, 3 => 32, _ => 24 };
                    document.SaveAsWave(dialog.FileName, bits);
                    break;
            }
            document.UpdateSourcePath(dialog.FileName);
            document.MarkSaved();
            ResolveDocumentRecovery(document);
            RefreshFileList();
            HintText.Content = UiLocalization.Format("MainWindow_File_SavedName", Path.GetFileName(dialog.FileName));
            return true;
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_TheFileCouldNot_2", exception.Message));
            return false;
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e) => ExportCurrent();

    private void ExportCurrent() =>
        UiAsyncRunner.FireAndForget(ExportCurrentAsync, nameof(ExportCurrent), this);

    private async Task ExportCurrentAsync()
    {
        if (document is null)
        {
            HintText.Content = UiLocalization.GetResource("MainWindow_NoFileLoaded");
            return;
        }
        var exportDocument = document;
        var selection = Waveform.GetSelection();
        var dialog = new ExportDialog(this, exportDocument, selection);
        if (dialog.ShowDialog() != true) return;
        // Snapshot WPF control values on their dispatcher before rendering off-thread.
        var format = dialog.Format;
        var exportSelection = dialog.ExportSelection;
        var targetPath = dialog.TargetPath;
        var bitRate = dialog.BitRate;
        var vbrQuality = dialog.VbrQuality;
        var bitsPerSample = dialog.BitsPerSample;
        var saveToLibrary = dialog.SaveToLibrary;
        StopPlayback();
        var workspace = Content as UIElement;
        if (workspace is not null) workspace.IsEnabled = false;
        HintText.Content = UiLocalization.GetResource("Ui_RenderingExport");
        try
        {
            await Task.Run(() =>
            {
                switch (format)
                {
                    case ExportFormat.Mp3:
                        if (exportSelection) exportDocument.SaveRangeAsMp3(targetPath, selection!.Value.StartSample, selection.Value.Length, bitRate);
                        else exportDocument.SaveAsMp3(targetPath, bitRate);
                        break;
                    case ExportFormat.Flac:
                        if (exportSelection) exportDocument.SaveRangeAsFlac(targetPath, selection!.Value.StartSample, selection.Value.Length);
                        else exportDocument.SaveAsFlac(targetPath);
                        break;
                    case ExportFormat.Ogg:
                        if (exportSelection) exportDocument.SaveRangeAsOgg(targetPath, selection!.Value.StartSample, selection.Value.Length, vbrQuality);
                        else exportDocument.SaveAsOgg(targetPath, vbrQuality);
                        break;
                    case ExportFormat.Opus:
                        if (exportSelection) exportDocument.SaveRangeAsOpus(targetPath, selection!.Value.StartSample, selection.Value.Length, vbrQuality);
                        else exportDocument.SaveAsOpus(targetPath, vbrQuality);
                        break;
                    default:
                        if (exportSelection) exportDocument.SaveRangeAsWave(targetPath, selection!.Value.StartSample, selection.Value.Length, bitsPerSample);
                        else exportDocument.SaveAsWave(targetPath, bitsPerSample);
                        break;
                }
            });
            HintText.Content = UiLocalization.Format("MainWindow_File_ExportedName", Path.GetFileName(targetPath));
            if (saveToLibrary) HintText.Content = await SaveToLibraryAsync(targetPath);
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_ExportFailed", exception.Message));
            HintText.Content = UiLocalization.GetResource("Ui_ExportFailed");
        }
        finally { if (workspace is not null) workspace.IsEnabled = true; }
    }


    private void Cut_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { Sequencer.CopySelectedClip(cut: true); return; }
        CopySelection(); DeleteSelection();
    }
    private void Copy_Click(object sender, RoutedEventArgs e) => CopySelection();
    private void CopySelection()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { Sequencer.CopySelectedClip(); return; }
        if (document is null || Waveform.GetSelection() is not Selection selection) return;
        StudioClipboard.SetAudio(document.Extract(selection)); HintText.Content = UiLocalization.GetResource("Ui_SelectionCopied");
    }

    private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelection();
    private void DeleteSelection()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            _ = DeleteMultitrackSelectionAsync();
            return;
        }
        if (document is null || Waveform.GetSelection() is not Selection selection) return;
        StopPlayback(); document.Delete(selection); RefreshAfterEdit(selection.StartSample);
    }

    private async Task DeleteMultitrackSelectionAsync()
    {
        var project = multitrack;
        var track = selectedTrack;
        var range = Sequencer.HasEditRangeSelection ? Sequencer.GetPlaybackRange() : null;
        var selectedClip = Sequencer.ActiveClip;
        if (track is null || range is null && selectedClip is null)
        { HintText.Content = UiLocalization.GetResource("Ui_ClickClipShiftDrag"); return; }
        if (!ProjectIoAvailable()) return;
        try
        {
            if (!await StopForProjectAsync() || !ReferenceEquals(project, multitrack) || !project.Tracks.Contains(track)) return;
            if (range is null)
            {
                if (selectedClip is null || !track.Clips.Contains(selectedClip)) return;
                if (!Sequencer.DeleteSelectedClip()) return;
                multitrackDirty = true;
                RefreshMultitrack();
                Sequencer.SelectTrack(track);
                HintText.Content = UiLocalization.GetResource("Ui_SelectedClipRemovedUndo");
                return;
            }
            var result = ClipEditing.RemoveRange(track, range.Value.Start, checked(range.Value.Start + range.Value.Count));
            if (result.AffectedClips == 0) { HintText.Content = UiLocalization.GetResource("Ui_NoAudioThisTrack"); return; }
            foreach (var source in result.Documents) if (!openDocuments.Contains(source)) openDocuments.Add(source);
            multitrackDirty = true;
            Sequencer.ClearPlaybackRange();
            Sequencer.PositionSeconds = range.Value.Start / (double)project.SampleRate;
            RefreshMultitrack(); RefreshFileList(); RefreshDocumentTabs();
            HintText.Content = UiLocalization.GetResource("Ui_SelectedRangeRemovedOther");
        }
        catch (Exception exception)
        { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_RemoveRange")); }
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { Sequencer.PasteCopiedClip(selectedTrack, CurrentInsertFrame); return; }
        if (document is null || StudioClipboard.Audio is not AudioSelectionData audio) return;
        try
        {
            StopPlayback();
            var point = Waveform.CursorSample;
            var previousLength = document.FrameCount;
            document.Insert(point, audio);
            RefreshAfterEdit(point + document.FrameCount - previousLength);
            RefreshFileList();
        }
        catch (Exception exception) { AppDialog.ShowInfo(this, UiLocalization.Format("MainWindow_PasteFailed", exception.Message)); }
    }

    private void Undo_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(UndoAsync, nameof(Undo_Click), this);

    private async Task UndoAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { await RestoreProjectHistoryAsync(false); return; }
        if (document?.CanUndo == true) { StopPlayback(); document.Undo(); RefreshAfterEdit(); }
    }
    private void Redo_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(RedoAsync, nameof(Redo_Click), this);

    private async Task RedoAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { await RestoreProjectHistoryAsync(true); return; }
        if (document?.CanRedo == true) { StopPlayback(); document.Redo(); RefreshAfterEdit(); }
    }
    private async Task RestoreProjectHistoryAsync(bool redo)
    {
        if (!ProjectIoAvailable()) return;
        if (redo ? !projectWorkspace.CanRedo : !projectWorkspace.CanUndo)
        { HintText.Content = redo ? "Kein Projektschritt zum Wiederholen." : "Kein Projektschritt zum Rückgängigmachen."; return; }
        var trackId = Sequencer.ActiveTrack?.Id; var clipId = Sequencer.ActiveClip?.Id;
        try
        {
            if (!await StopForProjectAsync()) return;
            if (redo) projectWorkspace.Redo(); else projectWorkspace.Undo();
            foreach (var source in multitrack.Tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).Distinct())
                if (!openDocuments.Contains(source)) openDocuments.Add(source);
            selectedTrack = multitrack.Tracks.FirstOrDefault(track => track.Id == trackId) ?? multitrack.Tracks.FirstOrDefault();
            RefreshMultitrack();
            if (selectedTrack is not null) Sequencer.SelectTrack(selectedTrack, selectedTrack.Clips.FirstOrDefault(clip => clip.Id == clipId));
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
            loopPlaybackEnabled = multitrack.LoopPlaybackEnabled;
            loopStartFrame = multitrack.LoopStartFrame; loopFrameCount = multitrack.LoopFrameCount;
            LoopButton.IsChecked = loopPlaybackEnabled;
            RefreshFileList(); RefreshDocumentTabs();
            HintText.Content = redo ? "Projektschritt wiederholt." : "Projektschritt rückgängig gemacht.";
        }
        catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_ProjectHistory")); }
    }
    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        SelectAllForContext();
    }
    private void PreciseSelection_Click(object sender, RoutedEventArgs e)
    {
        if (document is null) return;
        var dialog = new SelectionDialog(this, document.SampleRate, document.FrameCount, Waveform.GetSelection());
        if (dialog.ShowDialog() != true) return;
        Waveform.SetSelection(dialog.Result.StartSample, dialog.Result.EndSample);
        HintText.Content = UiLocalization.GetResource("Ui_SelectionSetPrecisely");
    }
    private void ZoomIn_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomHorizontal(1.25); else Waveform.ZoomIn(); }
    private void ZoomOut_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomHorizontal(1 / 1.25); else Waveform.ZoomOut(); }
    private void ZoomVerticalIn_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomVertical(1.25); else Waveform.ZoomVerticalIn(); }
    private void ZoomVerticalOut_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomVertical(1 / 1.25); else Waveform.ZoomVerticalOut(); }
    private void ResetHorizontalZoom_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ResetHorizontalZoom(); else Waveform.ResetHorizontalZoom(); }
    private void ResetVerticalZoom_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ResetVerticalZoom(); else Waveform.ResetVerticalZoom(); }
    private void ShowAll_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomToFit(); else Waveform.ShowAll(); }
    private void ZoomToSelection_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) return;
        if (Waveform.ZoomToSelection()) HintText.Content = UiLocalization.GetResource("Ui_ZoomedSelection");
        else HintText.Content = UiLocalization.GetResource("Ui_PleaseSelectRangeFirst");
    }
    private void RestorePreviousZoom_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) return;
        if (Waveform.RestorePreviousZoom()) HintText.Content = UiLocalization.GetResource("Ui_PreviousZoomRestored");
        else HintText.Content = UiLocalization.GetResource("Ui_NoPreviousZoomHistory");
    }

    private void AddMarker_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var frame = (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate);
            var name = PromptMarkerName($"Marker {multitrack.Markers.Count + 1}");
            if (name is null) return;
            multitrack.AddMarker(name, frame);
            multitrackDirty = true;
            Sequencer.SetProject(multitrack);
            HintText.Content = UiLocalization.Format("MainWindow_Marker_SetAtTime", name, FormatTime(TimeSpan.FromSeconds(Sequencer.PositionSeconds)));
            return;
        }
        if (document is null) return;
        var docFrame = Waveform.CursorSample;
        var docName = PromptMarkerName($"Marker {document.Markers.Count + 1}");
        if (docName is null) return;
        document.Markers.Add(new ProjectMarker(Guid.NewGuid(), docName, docFrame));
        document.Markers.Sort((a, b) => a.Frame.CompareTo(b.Frame));
        Waveform.SetMarkers(document.Markers);
        HintText.Content = UiLocalization.Format("MainWindow_Marker_SetAtSample", docName, docFrame);
    }

    private void NextMarker_Click(object sender, RoutedEventArgs e) => JumpToMarker(next: true);
    private void PreviousMarker_Click(object sender, RoutedEventArgs e) => JumpToMarker(next: false);

    private void JumpToMarker(bool next)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var cur = (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate);
            var target = next ? multitrack.NextMarker(cur) : multitrack.PreviousMarker(cur);
            if (target is null) { HintText.Content = next ? "Kein weiterer Marker." : "Kein vorheriger Marker."; return; }
            Sequencer.PositionSeconds = target.Frame / (double)multitrack.SampleRate;
            HintText.Content = UiLocalization.Format("MainWindow_Marker_Selected", target.Name);
            return;
        }
        if (document is null) return;
        var docCur = Waveform.CursorSample;
        var docTarget = next
            ? document.Markers.FirstOrDefault(m => m.Frame > docCur)
            : document.Markers.LastOrDefault(m => m.Frame < docCur);
        if (docTarget is null) { HintText.Content = next ? "Kein weiterer Marker." : "Kein vorheriger Marker."; return; }
        Waveform.SetCursor((int)Math.Clamp(docTarget.Frame, 0, document.FrameCount));
        HintText.Content = UiLocalization.Format("MainWindow_Marker_Selected", docTarget.Name);
    }

    private void RemoveMarkerAtCursor_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var cur = (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate);
            var nearest = multitrack.Markers.OrderBy(m => Math.Abs(m.Frame - cur)).FirstOrDefault();
            if (nearest is null || Math.Abs(nearest.Frame - cur) > multitrack.SampleRate / 2)
            {
                HintText.Content = UiLocalization.GetResource("Ui_NoMarkerFoundAt");
                return;
            }
            multitrack.RemoveMarker(nearest.Id);
            multitrackDirty = true;
            Sequencer.SetProject(multitrack);
            HintText.Content = UiLocalization.Format("MainWindow_Marker_Removed", nearest.Name);
            return;
        }
        if (document is null) return;
        var docCur = Waveform.CursorSample;
        var docNearest = document.Markers.OrderBy(m => Math.Abs(m.Frame - docCur)).FirstOrDefault();
        if (docNearest is null || Math.Abs(docNearest.Frame - docCur) > document.SampleRate / 2)
        {
            HintText.Content = UiLocalization.GetResource("Ui_NoMarkerFoundAt");
            return;
        }
        document.Markers.Remove(docNearest);
        Waveform.SetMarkers(document.Markers);
        HintText.Content = UiLocalization.Format("MainWindow_Marker_Removed", docNearest.Name);
    }

    private void ClearMarkers_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            multitrack.ClearMarkers();
            multitrackDirty = true;
            Sequencer.SetProject(multitrack);
            HintText.Content = UiLocalization.GetResource("Ui_AllProjectMarkersDeleted");
            return;
        }
        if (document is null) return;
        document.Markers.Clear();
        Waveform.SetMarkers(document.Markers);
        HintText.Content = UiLocalization.GetResource("Ui_AllMarkersDeleted");
    }

    private string? PromptMarkerName(string defaultName) =>
        PromptTextInput(
            UiLocalization.GetResource("MainWindow_AddMarker"),
            UiLocalization.GetResource("MainWindow_MarkerName"),
            defaultName);

    private void Normalize_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.Normalize, "Normalisierung abgeschlossen."); }
    private void FadeIn_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.FadeIn, "Einblenden angewendet."); }
    private void FadeOut_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.FadeOut, "Ausblenden angewendet."); }
    private void SilenceSelection_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.Silence, "Bereich durch Stille ersetzt."); }
    private void InvertPolarity_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.InvertPolarity, "Polarität umgekehrt."); }
    private void Reverse_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.Reverse, "Audio rückwärts angeordnet."); }
    private void RemoveDcOffset_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.RemoveDcOffset, "DC-Offset entfernt."); }

    private void InsertSilence_Click(object sender, RoutedEventArgs e)
    {
        if (document is null) return;
        var input = PromptTextInput(
            UiLocalization.GetResource("MainWindow_InsertSilence"),
            UiLocalization.GetResource("MainWindow_DurationSecondsEG"),
            "1.0");
        if (input is null) return;
        if (!double.TryParse(input.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) || seconds <= 0 || seconds > 600)
        {
            AppDialog.ShowWarning(this, UiLocalization.GetResource("MainWindow_PleaseEnterValidDuration"), UiLocalization.GetResource("MainWindow_InsertSilence"));
            return;
        }
        StopPlayback();
        var cursor = Waveform.CursorSample;
        document.InsertSilence(cursor, seconds);
        RefreshAfterEdit(cursor);
        HintText.Content = UiLocalization.Format("MainWindow_Edit_SilenceInserted", seconds);
    }

    private string? PromptTextInput(string title, string label, string defaultText)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 340,
            Height = 145,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6) });
        var box = new TextBox { Text = defaultText, Margin = new Thickness(0, 0, 0, 10) };
        box.SelectAll();
        panel.Children.Add(box);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "OK", Width = 75, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.GetResource("MainWindow_Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { dialog.DialogResult = true; dialog.Close(); };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        box.Focus();
        return dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(box.Text) ? box.Text.Trim() : null;
    }
    private void ApplyEffect(Action<Selection?>? effect, string message)
    {
        if (document is null || effect is null) return;
        StopPlayback(); effect(Waveform.GetSelection()); RefreshAfterEdit(); HintText.Content = message;
    }

    private void Gain_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.Gain);
    private void Equalizer_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.Equalizer);
    private void HighPass_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.HighPass);
    private void LowPass_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.LowPass);
    private void Compressor_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.Compressor);
    private void Limiter_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.Limiter);

    private void OpenNativeEffect(NativeEffectKind kind)
    {
        if (document is null)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindow_PleaseOpenAudioFile"));
            return;
        }
        var dialog = new EffectDialog(this, kind);
        dialog.PreviewRequested += settings => PreviewNativeEffect(kind, settings);
        try
        {
            if (dialog.ShowDialog() != true) return;
            StopPlayback();
            document.ApplyNativeEffect(Waveform.GetSelection(), kind, dialog.Settings);
            RefreshAfterEdit();
            HintText.Content = UiLocalization.Format("MainWindow_Effect_Applied", NativeEffects.DisplayName(kind));
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_TheEffectCouldNot", exception.Message));
        }
        finally { StopPreview(); }
    }

    private void PreviewNativeEffect(NativeEffectKind kind, EffectSettings settings)
    {
        if (document is null) return;
        StopPreview();
        try
        {
            var selection = Waveform.GetSelection();
            var start = selection?.StartSample ?? 0;
            var frames = selection?.Length ?? document.FrameCount;
            if (frames <= 0) return;
            var block = new float[frames * document.Channels];
            Array.Copy(document.Samples, start * document.Channels, block, 0, block.Length);
            var processed = NativeEffects.Process(settings, block, document.Channels, document.SampleRate, kind);
            previewPlayer = CreatePlayer();
            previewPlayer.Init(new ArrayWaveProvider(processed, 0, processed.Length, WaveFormat.CreateIeeeFloatWaveFormat(document.SampleRate, document.Channels)));
            previewPlayer.Play();
            HintText.Content = UiLocalization.Format("MainWindow_Effect_Preview", NativeEffects.DisplayName(kind));
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_PreviewCouldNotStarted", exception.Message));
        }
    }


    private bool isUpdatingWaveformScrollBar;

    private void Waveform_SelectionChanged(object? sender, EventArgs e)
    {
        UpdateSelectionText();
        RefreshMenuState();
    }
    private void Waveform_ViewportChanged(object? sender, EventArgs e)
    {
        var frameCount = Waveform.FrameCount;
        var viewportFrames = Waveform.ViewportFrames;
        var viewportStart = Waveform.ViewportStart;
        var visible = viewportFrames < frameCount && frameCount > 0;
        WaveformScrollBar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible) return;
        isUpdatingWaveformScrollBar = true;
        try
        {
            WaveformScrollBar.Minimum = 0;
            WaveformScrollBar.Maximum = Math.Max(viewportStart, frameCount - viewportFrames);
            WaveformScrollBar.ViewportSize = Math.Max(1, viewportFrames);
            WaveformScrollBar.SmallChange = Math.Max(1, viewportFrames / 20);
            WaveformScrollBar.LargeChange = Math.Max(1, viewportFrames);
            WaveformScrollBar.Value = viewportStart;
        }
        finally { isUpdatingWaveformScrollBar = false; }
    }

    private void WaveformScrollBar_ValueChanged(object? sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (isUpdatingWaveformScrollBar || Waveform.FrameCount == 0) return;
        Waveform.SetViewportStart((int)e.NewValue);
    }
    private void UpdateSelectionText()
    {
        UpdateTransportTime();
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var range = Sequencer.GetPlaybackRange();
            StartText.Content = range is { } r ? $"Start: {FormatTime(TimeSpan.FromSeconds(r.Start / (double)multitrack.SampleRate))}" : "Start: —";
            EndText.Content = range is { } end ? $"Ende: {FormatTime(TimeSpan.FromSeconds((end.Start + end.Count) / (double)multitrack.SampleRate))}" : "Ende: —";
            SelectionText.Content = range is { } length ? $"Dauer: {FormatTime(TimeSpan.FromSeconds(length.Count / (double)multitrack.SampleRate))}" : "Dauer: —";
            if (range is { } loop)
            {
                var startBeat = loop.Start / (double)multitrack.FramesPerBeat;
                var endBeat = (loop.Start + loop.Count) / (double)multitrack.FramesPerBeat;
                var bStart = (int)(startBeat / 4) + 1;
                var bEnd = (int)Math.Ceiling(endBeat / 4);
                SampleText.Content = UiLocalization.Format("MainWindow_LoopBar", bStart, bEnd);
            }
            else
            {
                SampleText.Content = loopPlaybackEnabled ? UiLocalization.GetResource("Selection_LoopEntireSong") : UiLocalization.GetResource("Selection_LoopOff");
            }
            return;
        }
        if (document is null || Waveform.GetSelection() is not Selection selection) { StartText.Content = UiLocalization.GetResource("Selection_StartEmpty"); EndText.Content = UiLocalization.GetResource("Selection_EndEmpty"); SelectionText.Content = UiLocalization.GetResource("Selection_DurationEmpty"); SampleText.Content = UiLocalization.Format("Selection_SamplesNone", Waveform.CursorSample.ToString("N0")); return; }
        StartText.Content = UiLocalization.Format("Selection_StartValue", FormatTime(TimeSpan.FromSeconds(selection.StartSample / (double)document.SampleRate)));
        EndText.Content = UiLocalization.Format("Selection_EndValue", FormatTime(TimeSpan.FromSeconds(selection.EndSample / (double)document.SampleRate)));
        SelectionText.Content = UiLocalization.Format("Selection_DurationValue", FormatTime(TimeSpan.FromSeconds(selection.Length / (double)document.SampleRate)));
        SampleText.Content = $"Samples: {selection.StartSample:N0} – {selection.EndSample:N0} ({selection.Length:N0})";
    }

    internal void UpdateUndoRedoState()
    {
        var ctx = CaptureEditingContext();
        var projectView = ctx.ActiveView == EditingViewKind.MultitrackView;
        if (UndoButton is not null)
        {
            UndoButton.IsEnabled = ctx.CanExecute(EditingCommandKind.Undo);
            RedoButton.IsEnabled = ctx.CanExecute(EditingCommandKind.Redo);
            UndoButton.ToolTip = projectView
                ? UiLocalization.GetResource("MainWindow_UndoProjectAction")
                : UiLocalization.Format("MainWindowxa_UndoTooltip", document?.LastUndoDescription ?? UiLocalization.GetResource("MainWindowxa_NothingToUndo"));
            RedoButton.ToolTip = projectView
                ? UiLocalization.GetResource("MainWindow_RedoProjectAction")
                : UiLocalization.Format("MainWindowxa_RedoTooltip", document?.LastRedoDescription ?? UiLocalization.GetResource("MainWindowxa_NothingToRedo"));
        }
        if (projectView) return;
        if (document is null) { HintText.Content = UiLocalization.GetResource("MainWindow_NoFileLoaded"); return; }
        HintText.Content = document.CanUndo ? UiLocalization.GetResource("MainWindow_UndoAvailable") : UiLocalization.GetResource("MainWindow_NothingUndo");
    }

    private void AudioHardware_Click(object sender, RoutedEventArgs e)
    {
        if (recorder.IsRecording || recordingStopPending || preparingMultitrack)
        { HintText.Content = UiLocalization.GetResource("Ui_PleaseStopRecordingPreparation"); return; }
        StopPlayback();
        if (hardwareLifetime.HasPending) return;
        var dialog = new AudioHardwareWindow { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            HintText.Content = UiLocalization.GetResource("Ui_AudioHardwareAssignmentSaved");
            HardwareStatusText.Text = UiLocalization.Format("MainWindow_Hardware_SelectedPendingRestart", AudioHardwareSettings.Output.Backend);
        }
    }
    private void HardwareChanged(AudioDeviceChange change)
    {
        if (recorder.IsRecording && recorder.HardwareStatus is { } input && AudioDeviceChangePolicy.RequiresStop(change, AudioHardwareSettings.Input, input, AudioDirection.Input))
        {
            AudioHardwareSettings.RequireReselection(AudioDirection.Input);
            recorder.DeviceLost(new IOException("Das Aufnahmegerät wurde entfernt oder sein Format geändert. Teilaufnahme sichern; Gerät erneut auswählen."));
        }
        var active = player as IAudioPlayback ?? previewPlayer as IAudioPlayback;
        if (active is not null && AudioDeviceChangePolicy.RequiresStop(change, AudioHardwareSettings.Output, active.Status, AudioDirection.Output))
        {
            AudioHardwareSettings.RequireReselection(AudioDirection.Output);
            StopPlayback();
            HardwareStatusText.Text = UiLocalization.GetResource("MainWindow_Hardware_DeviceChanged");
        }
    }
    private void About_Click(object sender, RoutedEventArgs e)
    {
        new AboutDiagnosticsWindow(this).ShowDialog();
    }
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
    private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UiAsyncRunner.FireAndForget(FileListSelectionChangedAsync, nameof(FileList_SelectionChanged), this);

    private async Task FileListSelectionChangedAsync()
    {
        RefreshSidebar();
        UpdateFileTransferButton();
        if (isRefreshingFileList || isActivatingDocument || MultitrackPanel.Visibility == Visibility.Visible) return;
        var index = FileList.SelectedIndex;
        if (index < 0 || index >= DisplayedDocuments.Count) return;
        var selected = DisplayedDocuments[index];
        if (!ReferenceEquals(selected, document)) await ActivateStandaloneAsync(selected);
    }

    private void FileList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => FileListDoubleClickAsync(e), nameof(FileList_MouseDoubleClick), this);

    private async Task FileListDoubleClickAsync(System.Windows.Input.MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        var index = item is null ? -1 : FileList.ItemContainerGenerator.IndexFromContainer(item);
        if (index >= 0 && index < DisplayedDocuments.Count)
        {
            await ActivateStandaloneAsync(DisplayedDocuments[index]);
            EditView_Click(this, new RoutedEventArgs());
        }
    }

    private void FileListRemove_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(FileListRemoveAsync, nameof(FileListRemove_Click), this);

    private async Task FileListRemoveAsync()
    {
        var index = FileList.SelectedIndex;
        if (index < 0 || index >= openDocuments.Count) return;
        var source = openDocuments[index];
        var removeProjectClips = false; // Edit View closes documents; the project sidebar has its own removal command.
        if (removeProjectClips && (!ProjectIoAvailable() || !await StopForProjectAsync())) return;
        if (RequestCloseDocument(source, removeProjectClips))
            HintText.Content = removeProjectClips
                ? "Datei und ihre Clips aus dem Projekt entfernt. Die Originaldatei bleibt gespeichert."
                : "Datei geschlossen. Die Originaldatei bleibt gespeichert.";
    }

    private void MainWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.F2 && ProjectsList.IsKeyboardFocusWithin && projectNameEditor is null)
        { BeginProjectRename(); e.Handled = true; return; }
        if (e.Key == System.Windows.Input.Key.F2 && FileList.IsKeyboardFocusWithin && fileNameEditor is null)
        { BeginFileRename(); e.Handled = true; return; }
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;
        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        var key = e.Key;
        if (key == Key.N && modifiers == ModifierKeys.Control)
        {
            NewDocument_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.R && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            Record_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.M && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            MeterMenuItem.IsChecked = !MeterMenuItem.IsChecked;
            MeterToggle_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.O && modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            Open_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.W && modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            CloseDocument();
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.S && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            ExecuteEditingCommand(modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift) ? EditingCommandKind.SaveAs : EditingCommandKind.Save);
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.E && modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            ExecuteEditingCommand(EditingCommandKind.Export);
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.N && modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift))
        {
            NewFromSelection_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.Space)
        {
            Play_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (key == System.Windows.Input.Key.F2)
        {
            JumpToMarker(next: !modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift));
            e.Handled = true;
            return;
        }

        if (key == System.Windows.Input.Key.Delete)
        {
            if (MultitrackPanel.Visibility == Visibility.Visible && Sequencer.IsKeyboardFocusWithin && Sequencer.RequestSelectedTrackRemoval())
            { e.Handled = true; return; }
            DeleteSelection(); e.Handled = true; return;
        }
        if (MultitrackPanel.Visibility == Visibility.Visible && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control) &&
            (key == System.Windows.Input.Key.Z || key == System.Windows.Input.Key.Y))
        {
            if (key == System.Windows.Input.Key.Y || modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)) Redo_Click(this, new RoutedEventArgs());
            else Undo_Click(this, new RoutedEventArgs());
            e.Handled = true; return;
        }
        if (modifiers == ModifierKeys.Control && key is Key.C or Key.X or Key.V)
        {
            ExecuteEditingCommand(key == Key.C ? EditingCommandKind.Copy : key == Key.X ? EditingCommandKind.Cut : EditingCommandKind.Paste);
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.A && modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            ExecuteEditingCommand(EditingCommandKind.SelectAll);
            e.Handled = true;
            return;
        }
        if (document is null) return;

        if (key == System.Windows.Input.Key.Z && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)) Redo_Click(this, new RoutedEventArgs());
            else Undo_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (key == System.Windows.Input.Key.Y && modifiers == System.Windows.Input.ModifierKeys.Control) { Redo_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (key == System.Windows.Input.Key.Left || key == System.Windows.Input.Key.Right)
        {
            var step = key == System.Windows.Input.Key.Right ? 1 : -1;
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control)) step *= 100;
            Waveform.MoveCursor(step, modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift));
            e.Handled = true;
        }
        else if (key == System.Windows.Input.Key.Home) { Waveform.SetCursor(0); e.Handled = true; }
        else if (key == System.Windows.Input.Key.End) { Waveform.SetCursor(document.FrameCount); e.Handled = true; }
    }

    private static string FormatTime(TimeSpan duration) => duration.TotalHours >= 1 ? duration.ToString(@"h\:mm\:ss\.fff") : duration.ToString(@"m\:ss\.fff");
    private static string ChannelText(int channels) => channels == 1 ? "Mono" : channels == 2 ? "Stereo" : $"{channels} Kanäle";

    internal MultitrackProject CurrentMultitrackProject => multitrack;
    internal ProjectWorkspace SharedProjectWorkspace => projectWorkspace;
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

    private void MasterEffects_Click(object sender, RoutedEventArgs e)
    {
        if (!ProjectIoAvailable() || clipEditSession is not null) return;
        var restoreLive = liveTrackPreview is not null;
        var restartBlock = blockPlayback is not null;
        var restartCursor = Sequencer.PositionSeconds;
        if (isPlaying || preparingMultitrack) StopEffectsPreview();
        var dialog = new TrackEffectsWindow(this, multitrack,
            () => { multitrackDirty = true; multitrackMixer?.UpdateMasterEffects(multitrack); RestartBlockPlayback(); Sequencer.SetProject(multitrack); },
            () => { if (!isPlaying) PlayMultitrack_Click(this, new RoutedEventArgs()); },
            StopEffectsPreview, vstEffects, plugin =>
            {
                if (plugin is null) { StopPreview(); return; }
                var selection = Sequencer.GetPlaybackRange();
                var start = selection?.Start ?? CurrentInsertFrame;
                StopEffectsPreview();
                StartLiveVstPreview(plugin, MasterEffectPreview.Render(multitrack, start, selection?.Count), multitrack.SampleRate);
                Sequencer.PositionSeconds = start / (double)multitrack.SampleRate;
            });
        dialog.ShowDialog();
        Sequencer.SetProject(multitrack);
        if (restartBlock) _ = PlayBlockMultitrackAsync((long)(restartCursor * multitrack.SampleRate));
        else if (restoreLive && !isPlaying) ArmLiveTrackInstrument();
    }

    private void InstallMcpClient_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || item.Tag is not string tag || !Enum.TryParse<WaveBenchPro.Mcp.McpClientTarget>(tag, out var target))
            return;
        try
        {
            var preview = WaveBenchPro.Mcp.McpClientInstaller.PreviewInstall(target);
            var confirm = AppDialog.ConfirmYesNo(this,
                UiLocalization.Format("MainWindow_ConfigureWaveBenchProMCP", preview.ClientName, preview.ConfigPath, preview.CommandLine),
                UiLocalization.GetResource("MainWindow_ConfigureAIMCPServer"));
            if (confirm != MessageBoxResult.Yes) return;

            var result = WaveBenchPro.Mcp.McpClientInstaller.Install(target);
            HintText.Content = UiLocalization.Format("MainWindow_Mcp_Configured", result.ClientName, result.ConfigPath);
            AppDialog.ShowInfo(this,
                UiLocalization.Format("MainWindow_WaveBenchProMCPServer", result.ClientName, result.ConfigPath, result.CommandLine),
                UiLocalization.GetResource("MainWindow_AIMCPServer"));
        }
        catch (Exception ex)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_MCPSetupFailed", ex.Message), UiLocalization.GetResource("MainWindow_AIMCPServer"));
        }
    }

    private void McpServerDialog_Click(object sender, RoutedEventArgs e)
    {
        var window = new McpServerWindow { Owner = this };
        window.ShowDialog();
    }
}