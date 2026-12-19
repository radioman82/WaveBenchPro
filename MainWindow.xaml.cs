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

namespace WellenEditor;

public partial class MainWindow : Window
{
    private AudioDocument? document;
    private readonly List<AudioDocument> openDocuments = new();
    private int nextUntitledNumber = 1;
    private bool isRefreshingFileList;
    private bool isActivatingDocument;
    private IWavePlayer? player;
    private readonly AudioPlaybackLifetime hardwareLifetime = new();
    private IDisposable? playbackProvider;
    private MeteringWaveProvider? playbackMeter;
    private AudioDocument? playbackDocument;
    private AudioDocument? multitrackPlaybackDocument;
    private MultitrackWaveProvider? multitrackMixer;
    private PreparedMultitrackPlayback? blockPlayback;
    private CancellationTokenSource? blockPreparationCancellation;
    private int blockBufferBlocks = 8;
    private bool useExperimentalBlockPlayback;
    private Task<bool> blockStopPending = Task.FromResult(true);
    private PreparedMultitrackPlayback? retiringBlock;
    private Task unpublishedPreparationCleanup = Task.CompletedTask;
    private IWavePlayer? previewPlayer;
    private Vst3PatternSequencerProvider? activeInstrumentPreviewProvider;
    private bool isPlaying;
    // Render-Priorität verhindert, dass Cursor und Meter bei einer großen
    // Wellenform erst nach weniger wichtigen UI-Aufgaben aktualisiert werden.
    private readonly DispatcherTimer playbackTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch playbackClock = new();
    private long playbackStartFrame;
    private long playbackFrameCount;
    private long lastMeterFrame;
    private long playbackSeekBaseOffset;
    private float[]? meterPeaksScratch;
    private float[]? meterRmsScratch;
    // Puffergröße des WasapiOut: Anzeige und Cursor werden um diese Latenz
    // gegen das tatsächlich hörbare Signal zurückgerechnet.
    private const int OutputLatencyMs = 50;
    private bool loopSelection;
    private bool loopPlaybackEnabled;
    private long loopStartFrame;
    private long loopFrameCount;
    private readonly RecordingEngine recorder = new();
    private AudioDeviceMonitor? hardwareMonitor;
    private bool recordingStopPending;
    private bool closeAfterRecording;
    private AudioDocument? recordingTargetDocument;
    private int recordingTargetFrame;
    private Guid? recordingProjectId;
    private Guid? recordingTrackId;
    private long recordingProjectFrame;
    private IReadOnlyList<Vst3EffectDescriptor> vstEffects = Array.Empty<Vst3EffectDescriptor>();
    private bool isScanningVst;
    private IReadOnlyList<Vst3InstrumentDescriptor> vstInstruments = Array.Empty<Vst3InstrumentDescriptor>();
    private bool isScanningVsti;
    private readonly ProjectWorkspace projectWorkspace = new();
    private AppSettings appSettings = AppSettings.Load();
    private MultitrackProject multitrack => projectWorkspace.Project;
    private string? multitrackProjectPath => projectWorkspace.Path;
    private bool multitrackDirty { get => projectWorkspace.IsDirty; set { if (value) projectWorkspace.MarkDirty(); else projectWorkspace.MarkClean(); } }
    private MultitrackTrack? selectedTrack;
    private AudioDocument? dragSourceDocument;
    private Point dragStartPoint;
    private bool isDocumentDragging;
    private bool preparingMultitrack;
    private int playbackPreparationVersion;
    private readonly DispatcherTimer projectRecoveryTimer = new() { Interval = TimeSpan.FromMinutes(2) };
    private bool recoverySaving;
    private Window? projectProgressOwner;
    private ClipEditSession? clipEditSession;
    private readonly Dictionary<AudioDocument, AudioDocument> independentCopies = new();
    private readonly Dictionary<AudioDocument, Guid> documentRecoveryIds = new();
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
        RegisterEditingCommandBindings();
        UiLocalization.HookStatusTranslation(HintText);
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
        catch (Exception e) { HardwareStatusText.Text = UiLocalization.T("Geräteüberwachung nicht verfügbar: ", "Device monitoring unavailable: ") + e.Message; }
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
            catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Audio einfügen", "Insert Audio")); }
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
        Waveform.InstrumentDropped += descriptor => HintText.Content = "Instrumente bitte auf eine Instrumentenspur oder freie Mehrspurfläche ziehen.";
        Sequencer.EffectsRequested += ShowTrackEffects;
        Sequencer.PlaybackRangeChanged += () =>
        {
            multitrackDirty = true;
            var range = Sequencer.GetPlaybackRange();
            if (range.HasValue)
            {
                loopPlaybackEnabled = true;
                LoopButton.IsChecked = true;
                HintText.Content = "Loop-Bereich gesetzt – Endlosschleife aktiv.";
            }
            else
            {
                loopPlaybackEnabled = false;
                LoopButton.IsChecked = false;
                HintText.Content = "Loop-Bereich aufgehoben.";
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
            MultitrackInfo.Text = UiLocalization.T(
                $"{multitrack.Tracks.Count} Spuren · {multitrack.Bpm:0.##} BPM",
                $"{multitrack.Tracks.Count} tracks · {multitrack.Bpm:0.##} BPM");
            UpdateSelectionText();
            HintText.Content = "Clip im Beat-Raster platziert. Projekt abspielen startet alle Spuren.";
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
            { HintText.Content = "Instrumente bitte auf eine Instrumentenspur oder freie Mehrspurfläche ziehen."; e.Handled = true; return; }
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
                HintText.Content = "Liveaufnahme wird abgeschlossen. Danach kann das Fenster geschlossen werden.";
                return;
            }
            DisposeLiveTrackInstrument();
            StopPlayback();
            hardwareLifetime.Retry();
            if (projectWorkspace.IsBusy || recoverySaving)
            {
                HintText.Content = "Projekt wird noch gespeichert — bitte einen Moment warten.";
                return;
            }
            if (hardwareLifetime.HasPending)
            {
                e.Cancel = true;
                MessageBox.Show(this, "Ein Audiogerät ist noch nicht sicher freigegeben. Bitte Stopp erneut versuchen; aktive Ressourcen werden nicht parallel freigegeben.", "Audio-Hardware", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (recordingStopPending || preparingMultitrack)
            {
                e.Cancel = true;
                HintText.Content = "Bitte laufenden Vorgang kurz abwarten.";
                return;
            }
            if (recorder.IsFinalizationPending)
            {
                e.Cancel = true;
                MessageBox.Show(this, "Die Aufnahme wird noch abgeschlossen. Bitte das Programm geöffnet lassen, bis der Datenträger wieder reagiert.", "Aufnahme", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                    MessageBox.Show(this, exception.Message, "Aufnahme", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                MessageBox.Show(this, "Ein Audiogerät wird noch freigegeben. Bitte kurz warten und erneut schließen.", "Audio-Hardware", MessageBoxButton.OK, MessageBoxImage.Warning);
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
            catch { HintText.Content = "Projekt-Autosave fehlgeschlagen; bitte manuell speichern."; }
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
                HintText.Content = $"{cached.Count} gespeicherte VST3-Effekte geladen. Doppelklick wendet ein Plugin an.";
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
            RefreshLiveMidiDevices();
            RefreshBrowserFilter();
            ApplyUiLanguage();
        };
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
                ? "Der Treiber ist gestoppt. Seine Ressourcen bleiben bis zum Programmende gebunden."
                : "Die Aufnahme ist noch nicht sicher beendet. Bitte das Programm geöffnet lassen.";
            MessageBox.Show(this, $"{message}\n\n{error.Message}", "Aufnahme", MessageBoxButton.OK, MessageBoxImage.Warning);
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

    private async void Open_Click(object sender, RoutedEventArgs e) =>
        await ShowContextOpenAsync((MultitrackPanel.Visibility == Visibility.Visible || clipEditSession is not null) &&
            selectedTrack?.IsInstrumentTrack == false ? selectedTrack.Id : null);

    private async void NewProject_Click(object sender, RoutedEventArgs e) => await CreateNewProjectAsync();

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
            defaultName = UiLocalization.T($"Neues Projekt {idx++}", $"New Project {idx++}");
            candidatePath = Path.Combine(targetDir, defaultName + ".wbproj");
        }
        while (File.Exists(candidatePath));

        var win = new Window
        {
            Title = UiLocalization.T("Neues Projekt erstellen", "Create New Project"),
            Width = 360,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = UiLocalization.T("Projektname:", "Project name:"), Margin = new Thickness(0, 0, 0, 6) });
        var nameBox = new TextBox { Text = defaultName, MaxLength = 200, Margin = new Thickness(0, 0, 0, 12) };
        nameBox.SelectAll();
        panel.Children.Add(nameBox);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.T("Erstellen", "Create"), Width = 95, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 85, IsCancel = true };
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
            HintText.Content = $"Neues Mehrspurprojekt '{multitrack.Name}' erstellt.";
            return true;
        }
        catch (OperationCanceledException)
        {
            HintText.Content = "Projekterstellung abgebrochen; bisheriges Projekt bleibt erhalten.";
            return false;
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Neues Projekt konnte nicht erstellt werden.\n\n{exception.Message}", $"Could not create new project.\n\n{exception.Message}"));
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
                new ListBoxItem { Content = UiLocalization.T("Keine Projekte geöffnet", "No projects open"), Foreground = (TryFindResource("Muted") as Brush) ?? UiTheme.Brush("Muted"), IsEnabled = false }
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
            var item = new MenuItem { Header = $"📁 {Path.GetFileName(p)}", ToolTip = $"Öffnet das zuletzt verwendete Projekt.\n{p}" };
            item.Click += async (_, _) => await OpenProjectPathAsync(p);
            RecentMenuItem.Items.Add(item);
        }
        if (projects.Length > 0 && files.Length > 0) RecentMenuItem.Items.Add(new Separator());
        foreach (var f in files)
        {
            var item = new MenuItem { Header = $"🎵 {Path.GetFileName(f)}", ToolTip = $"Öffnet oder importiert die zuletzt verwendete Audiodatei.\n{f}" };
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
        HintText.Content = "Liste der in dieser Sitzung geöffneten Projekte aktualisiert.";
    }

    private async void ProjectsListRemove_Click(object sender, RoutedEventArgs e)
    {
        var path = (ProjectsList.SelectedItem as ProjectListItem)?.FullPath ?? multitrackProjectPath;
        if (string.IsNullOrWhiteSpace(path)) { HintText.Content = "Bitte ein Projekt in der Liste auswählen."; return; }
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
            appSettings.HideProject(path);
            appSettings.Save();
            RefreshProjectsList(); RefreshRecentMenu();
            HintText.Content = "Projekt entfernt. Die Projektdatei bleibt gespeichert und kann erneut geöffnet werden.";
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T("Projekt konnte nicht entfernt werden.\n\n", "Could not remove project.\n\n") + exception.Message);
        }
    }

    private void ProjectsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressProjectsSelectionChanged) return;
        // Selection alone never changes the active project. Double-click opens it.
    }

    private async void ProjectsList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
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

    private async void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmProjectDiscardAsync()) return;
        var dialog = new OpenFileDialog { Filter = "WaveBench-Projekt|*.wbproj" };
        var initialProjDir = Directory.Exists(appSettings.LastOpenedProjectDirectory) ? appSettings.LastOpenedProjectDirectory
            : (Directory.Exists(appSettings.ProjectsDirectory) ? appSettings.ProjectsDirectory : null);
        if (initialProjDir is not null) dialog.InitialDirectory = initialProjDir;
        if (dialog.ShowDialog(this) != true) return;
        await OpenProjectPathAsync(dialog.FileName);
    }

    private async void SaveProject_Click(object sender, RoutedEventArgs e) => await SaveProjectAsync(false);
    private async void SaveProjectAs_Click(object sender, RoutedEventArgs e) => await SaveProjectAsync(true);
    private async void SaveProjectPortable_Click(object sender, RoutedEventArgs e) => await SaveProjectAsync(true, ProjectSaveMode.Portable);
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
                var dialog = new SaveFileDialog { Filter = "WaveBench-Projekt|*.wbproj", DefaultExt = ".wbproj", AddExtension = true, FileName = multitrack.Name + ".wbproj" };
                if (Directory.Exists(appSettings.ProjectsDirectory)) dialog.InitialDirectory = appSettings.ProjectsDirectory;
                if (dialog.ShowDialog(this) != true) return false;
                path = dialog.FileName;
            }
        }
        try
        {
            if (mode == ProjectSaveMode.Portable)
            {
                var bytes = multitrack.Tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).Distinct().Sum(source => checked(source.FrameCount * (long)source.Channels * 4));
                if (bytes > 64L * 1024 * 1024 && AppDialog.ConfirmYesNo(this, UiLocalization.T($"Die portable Kopie benötigt ungefähr {bytes / 1048576d:0.0} MiB Audio-Assets. Fortfahren?", $"The portable copy requires approximately {bytes / 1048576d:0.0} MiB of audio assets. Continue?"), UiLocalization.T("Portables Projekt", "Portable Project")) != MessageBoxResult.Yes) return false;
            }
            CaptureProjectView();
            HintText.Content = "Projekt wird gespeichert …";
            await RunProjectIoAsync(async token => { await projectWorkspace.SaveAsync(path!, mode, token); return true; });
            RecordRecentProject(multitrackProjectPath);
            RefreshEditingContext();
            HintText.Content = "Projekt gespeichert: " + Path.GetFileName(multitrackProjectPath); return true;
        }
        catch (OperationCanceledException) { HintText.Content = "Projektspeichern abgebrochen; bisherige Datei bleibt erhalten."; return false; }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.T("Projekt konnte nicht gespeichert werden.\n\n", "Project could not be saved.\n\n") + exception.Message, UiLocalization.T("Projekt speichern", "Save Project")); return false; }
    }

    private async Task<bool> ConfirmProjectDiscardAsync()
    {
        if (clipEditSession is not null && !await ResolveClipSessionAsync(true, false)) return false;
        if (!ProjectIoAvailable()) return false;
        if (!multitrackDirty || (multitrack.Tracks.Count == 0 && multitrackProjectPath is null)) return true;
        var answer = AppDialog.ConfirmYesNoCancel(this, UiLocalization.T("Das Mehrspurprojekt enthält ungespeicherte Änderungen.\n\nSpeichern?", "The multitrack project has unsaved changes.\n\nSave?"), UiLocalization.T("Projekt", "Project"), MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Cancel) return false;
        if (answer == MessageBoxResult.Yes) return await SaveProjectAsync(false) && !multitrackDirty;
        try { await ProjectRecovery.ResolveAsync(multitrack.Id, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { HintText.Content = "Recovery-Aufräumen zurückgestellt: " + exception.Message; }
        return true;
    }

    private bool ProjectIoAvailable()
    {
        if (!projectWorkspace.IsBusy && !recoverySaving && !recorder.IsRecording && !recorder.IsFinalizationPending && !hardwareLifetime.HasPending && !recordingStopPending && !preparingMultitrack && !isMidiTrackRecording && !midiFinalizing) return true;
        HintText.Content = "Bitte laufende Projekt-I/O oder Aufnahme zuerst abschließen."; return false;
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
            StartText.Content = "Start: —";
            EndText.Content = "Ende: —";
            SelectionText.Content = "Dauer: —";
            SampleText.Content = "Samples: —";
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
        catch (OperationCanceledException) { HintText.Content = "Projektöffnen abgebrochen; aktuelles Projekt bleibt erhalten."; }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.T("Projekt konnte nicht geöffnet werden.\n\n", "Could not open project.\n\n") + exception.Message); }
    }
    private async void RecoverProject_Click(object sender, RoutedEventArgs e) => await OfferProjectRecoveryAsync();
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
                HintText.Content = "Einzeldatei wiederhergestellt. Bitte unter neuem Namen speichern; das geöffnete Projekt blieb erhalten.";
                return;
            }
            if (!await ConfirmProjectDiscardAsync()) return;
            if (!await StopForProjectAsync()) return;
            var loaded = await RunProjectIoAsync(token => projectWorkspace.RecoverAsync(selected, RelinkProjectSourcesAsync, token));
            ActivateLoadedProject(loaded); HintText.Content = "Projekt wiederhergestellt; Änderungen sind noch nicht manuell gespeichert.";
        }
        catch (OperationCanceledException) { HintText.Content = "Wiederherstellen abgebrochen."; }
        catch (Exception exception) { MessageBox.Show(this, exception.Message, "Projektwiederherstellung", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private async Task<T> RunProjectIoAsync<T>(Func<CancellationToken, Task<T>> operation)
    {
        using var cancellation = new CancellationTokenSource();
        var progress = new Window { Owner = this, Title = "Projektdatei", Width = 390, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize };
        var content = new StackPanel { Margin = new Thickness(18) }; content.Children.Add(new TextBlock { Text = "Projekt und Quellen werden verarbeitet …" });
        content.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 16, Margin = new Thickness(0, 12, 0, 12) });
        var cancel = new Button { Content = "Abbrechen" }; cancel.Click += (_, _) => { cancellation.Cancel(); cancel.IsEnabled = false; }; content.Children.Add(cancel); progress.Content = content;
        var finished = false; progress.Closing += (_, args) => { if (!finished) { cancellation.Cancel(); args.Cancel = true; cancel.IsEnabled = false; } };
        IsEnabled = false; projectProgressOwner = progress; progress.Show();
        try { return await operation(cancellation.Token); }
        finally { finished = true; projectProgressOwner = null; IsEnabled = true; progress.Close(); }
    }
    private async Task<bool> StopForProjectAsync()
    {
        StopPlayback();
        if (await Task.WhenAny(blockStopPending, Task.Delay(2500)) != blockStopPending || !await blockStopPending || hardwareLifetime.HasPending)
        { HintText.Content = "Audiofreigabe noch nicht abgeschlossen; aktuelles Projekt bleibt erhalten."; return false; }
        return true;
    }

    private async Task OpenClipEditorAsync(MultitrackTrack track, MultitrackClip clip)
    {
        if (clipEditSession is not null) { HintText.Content = "Zuerst die aktuelle Clipbearbeitung übernehmen oder verwerfen."; return; }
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
            HintText.Content = "Clip bearbeiten. Zurück zu MultitrackView übernimmt die Änderung direkt in dieselbe Spur; Verwerfen bleibt möglich.";
        }
        catch (OperationCanceledException) { HintText.Content = "Clipbearbeitung öffnen abgebrochen."; }
        catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Clip bearbeiten", "Edit Clip")); }
    }

    private async void ApplyClipEdit_Click(object sender, RoutedEventArgs e) => await ResolveClipSessionAsync(true, true);
    private async void DiscardClipEdit_Click(object sender, RoutedEventArgs e) => await ResolveClipSessionAsync(false, true);
    private void ContinueClipEdit_Click(object sender, RoutedEventArgs e) => HintText.Content = "Weiterbearbeiten: Änderungen sind noch nicht in Mehrspur übernommen.";

    private async Task<bool> ResolveClipSessionAsync(bool? apply, bool returnToMultitrack)
    {
        var session = clipEditSession;
        if (session is null) return true;
        if (!ProjectIoAvailable()) return false;
        if (apply is null && session.HasChanges)
        {
            var choice = AppDialog.ConfirmYesNoCancel(this, UiLocalization.T("Clipbearbeitung übernehmen?\n\nJa: Übernehmen · Nein: Verwerfen · Abbrechen: Weiterbearbeiten", "Apply clip edits?\n\nYes: Apply · No: Discard · Cancel: Keep editing"), UiLocalization.T("Clip bearbeiten", "Edit Clip"));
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
        { AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Clip übernehmen", "Apply Clip")); return false; }
    }

    private async void EditView_Click(object sender, RoutedEventArgs e)
    {
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = "Bitte die Liveaufnahme zuerst mit Stopp abschließen."; return; }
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

    private async void MultitrackView_Click(object sender, RoutedEventArgs e)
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
            ? UiLocalization.T(" · geändert *", " · modified *")
            : UiLocalization.T(" · unverändert", " · unchanged");
        var track = clipEditSession is null ? selectedTrack : multitrack.Tracks.FirstOrDefault(t => t.Id == clipEditSession.TrackId);
        var clip = clipEditSession is null ? Sequencer.ActiveClip : track?.Clips.FirstOrDefault(c => c.Id == clipEditSession.ClipId);
        var projectName = multitrack.Name == "Unbenanntes Projekt"
            ? UiLocalization.T("Unbenanntes Projekt", "Untitled Project")
            : multitrack.Name;
        EditingContextText.Text = clipEditSession is null
            ? UiLocalization.T("Eigenständige Datei · ", "Standalone File · ") + (document?.DisplayName ?? UiLocalization.T("keine Datei", "no file")) + changed
            : UiLocalization.T($"Clip bearbeiten · {projectName} · {track?.Name}{changed}", $"Edit Clip · {projectName} · {track?.Name}{changed}");
        EditingContextText.ToolTip = clipEditSession is null ? document?.SourcePath : UiLocalization.T($"Projekt {multitrack.Id} · Spur {clipEditSession.TrackId} · Clip {clipEditSession.ClipId} · Quelle: {clipEditSession.OriginalSource.DisplayName}", $"Project {multitrack.Id} · Track {clipEditSession.TrackId} · Clip {clipEditSession.ClipId} · Source: {clipEditSession.OriginalSource.DisplayName}");
        ProjectContextText.Text = projectName + (multitrackDirty ? " *" : "");
        ProjectContextText.ToolTip = ProjectContextText.Text;
        UpdateFileTransferButton();
        if (EditEffectRackButton is not null) EditEffectRackButton.IsEnabled = document is { FrameCount: > 0 };
        RefreshVstEffectStatus();
    }

    private void FileList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        BeginFileListDrag(FileList, e, DisplayedDocuments);

    private void OtherOpenFilesList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        BeginFileListDrag(OtherOpenFilesList, e, IndependentDocuments());

    private async void OtherOpenFilesList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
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
        HintText.Content = $"'{dragSourceDocument.DisplayName}' rechts ablegen – neue Spur oder weiterer Clip.";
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
                { HintText.Content = "Audiosamples auf eine Audiospur oder freie Fläche ziehen."; return; }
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
        HintText.Content = $"'{vsti.DisplayName}' auf eine Instrumentenspur oder freie Mehrspurfläche ziehen.";
        var data = new DataObject("WaveBench.Vst3Instrument", vsti);
        DragDrop.DoDragDrop(VstInstrumentsList, data, DragDropEffects.Copy);
    }

    private async void AddTrack_Click(object sender, RoutedEventArgs e)
    {
        if (!ProjectIoAvailable() || !await EnsureImportProjectAsync()) return;
        projectWorkspace.ExecuteProject(new("add_track"));
        selectedTrack = multitrack.Tracks.Last();
        RefreshMultitrack();
        Sequencer.SelectTrack(selectedTrack);
        HintText.Content = "Neue leere Spur angelegt. Benennen und dann eine Datei links auf die Spur ziehen.";
    }

    private void ApplyBpm_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(BpmText.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var bpm))
        { HintText.Content = "Bitte BPM als Zahl eingeben, z. B. 120."; return; }
        try
        {
            if (Math.Abs(multitrack.Bpm - bpm) < 0.0001) return;
            StopPlayback();
            multitrack.SetBpm(bpm);
            multitrackDirty = true;
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
            RefreshMultitrack();
            HintText.Content = $"Raster auf {multitrack.Bpm:0.##} BPM gesetzt. Clips rasten beim Ablegen auf volle Beats ein.";
        }
        catch (ArgumentOutOfRangeException) { HintText.Content = "BPM muss zwischen 30 und 300 liegen."; }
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
        HintText.Content = $"'{source.DisplayName}' auf '{track.Name}' ab Beat {beat + 1:0} abgelegt.";
        e.Handled = true;
    }

    private void RemoveTrack_Click(object sender, RoutedEventArgs e)
    {
        if (selectedTrack is null) { HintText.Content = "Bitte zuerst eine Spur anklicken."; return; }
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
            HintText.Content = $"Spur ausgewählt: {track.Name}";
        }
    }

    private bool CheckProjectMediaBeforeExport()
    {
        var issues = ProjectStorage.ValidateProjectMedia(multitrack);
        if (issues.Count == 0) return true;
        var summary = string.Join("\n", issues.Take(8).Select(i => $"• Spur '{i.TrackName}', Clip {i.ClipIndex} ({i.ClipName}): {i.Reason}"));
        var more = issues.Count > 8 ? $"\n… und {issues.Count - 8} weitere." : "";
        MessageBox.Show(this, $"Export blockiert – Projektmedien sind unvollständig oder ungültig:\n\n{summary}{more}\n\nBitte fehlende/geänderte Quelldateien zuerst prüfen oder neu laden.", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Warning);
        HintText.Content = "Export wegen fehlender/ungültiger Projektmedien gestoppt.";
        return false;
    }

    private async void Mixdown_Click(object sender, RoutedEventArgs e)
    {
        if (preparingMultitrack) return;
        if (!CheckProjectMediaBeforeExport()) return;
        StopPlayback();
        var workspace = Content as UIElement;
        if (workspace is not null) workspace.IsEnabled = false;
        HintText.Content = "Mehrspur-Mixdown wird gerendert…";
        try
        {
            var samples = await Task.Run(() => multitrack.RenderMixdown());
            var mix = AudioDocument.FromSamples(samples, 2, multitrack.SampleRate, "Mixdown.wav");
            openDocuments.Add(mix);
            ActivateDocument(mix);
            EditView_Click(sender, e);
            HintText.Content = "Mixdown erstellt – die Originalspuren bleiben unverändert.";
        }
        catch (Exception exception)
        {
            var cleanup = exception.Data["MixdownCleanupError"] as string;
            AppDialog.ShowError(this, UiLocalization.T($"Mixdown fehlgeschlagen.\n\n{exception.Message}{(cleanup is null ? "" : $"\n\n{cleanup}")}", $"Mixdown failed.\n\n{exception.Message}{(cleanup is null ? "" : $"\n\n{cleanup}")}"), "Mixdown");
        }
        finally { if (workspace is not null) workspace.IsEnabled = true; }
    }

    private async void StreamingMixdown_Click(object sender, RoutedEventArgs e)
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
        var cancel = new Button { Content = "Abbrechen", Width = 110, Margin = new Thickness(16) };
        var panel = new StackPanel();
        panel.Children.Add(bar);
        panel.Children.Add(cancel);
        var progressWindow = new Window { Title = "Mixdown erstellen", Owner = this, Width = 360, Height = 150, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Content = panel };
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
            HintText.Content = $"Mixdown als {targetExt.TrimStart('.').ToUpperInvariant()} gespeichert.";
        }
        catch (OperationCanceledException exception)
        {
            HintText.Content = "Mixdown abgebrochen.";
            if (exception.Data["MixdownCleanupError"] is string cleanup)
                AppDialog.ShowWarning(this, cleanup, "Mixdown");
        }
        catch (Exception exception)
        {
            var cleanup = exception.Data["MixdownCleanupError"] as string;
            AppDialog.ShowError(this, UiLocalization.T($"Mixdown fehlgeschlagen.\n\n{exception.Message}{(cleanup is null ? "" : $"\n\n{cleanup}")}", $"Mixdown failed.\n\n{exception.Message}{(cleanup is null ? "" : $"\n\n{cleanup}")}"), "Mixdown");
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

    private async void PlayMultitrack_Click(object sender, RoutedEventArgs e) => await PlayMultitrackAsync(sender, e);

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
            HintText.Content = "Mehrspur-Wiedergabe wird vorbereitet…";
            var activeOverlay = liveTrackPreview;
            var extendForRecording = isMidiTrackRecording;
            var provider = await Task.Run(() => new MultitrackWaveProvider(multitrack, liveOverlay: activeOverlay, extendForRecording: extendForRecording));
            if (version != playbackPreparationVersion) return;
            if (provider.FrameCount == 0 && !extendForRecording)
            { Sequencer.PositionSeconds = 0; multitrack.CursorPosition = 0; HintText.Content = "Keine Audioclips zum Abspielen vorhanden."; return; }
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
            AppDialog.ShowError(this, UiLocalization.T($"Mehrspur-Wiedergabe konnte nicht gestartet werden.\n\n{exception.Message}", $"Multitrack playback could not be started.\n\n{exception.Message}"), UiLocalization.T("Wiedergabe", "Playback"));
        }
        finally
        {
            preparingMultitrack = false;
            Sequencer.IsEnabled = !isMidiTrackRecording && !midiFinalizing; FileList.IsEnabled = !isMidiTrackRecording && !midiFinalizing; BpmText.IsEnabled = !isMidiTrackRecording && !midiFinalizing;
            if (Content is UIElement workspace) workspace.IsEnabled = true;
        }
    }

    private async void RestartBlockPlayback()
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
        HintText.Content = $"Renderfehler: {exception.GetBaseException().Message}. Bisherige Engine unter Optionen verfügbar.";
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
        var cancel = new Button { Content = "Abbrechen", Margin = new Thickness(12), MinWidth = 100 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Mehrspur-Audio und Effekte werden vorbereitet…", Margin = new Thickness(12) });
        panel.Children.Add(cancel);
        var progress = new Window { Owner = this, Title = "Wiedergabe vorbereiten", Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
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
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { HintText.Content = "Audiovorbereitung abgebrochen."; }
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
                MessageBox.Show(this, $"Experimentelle Wiedergabe konnte nicht vorbereitet werden.\n\n{preparationError.Message}\n{preparationError.Data["PlaybackCleanupError"]}\n\nDie bisherige Engine kann unter Optionen gewählt werden.",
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
        catch (Exception error) { HintText.Content = $"Fehler bei der Audiofreigabe: {error.GetBaseException().Message}"; }
    }

    private async void UpdateMultitrackPlaybackRange()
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
        RefreshFileList(); RefreshDocumentTabs();
        if (!BpmText.IsKeyboardFocusWithin)
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        MultitrackInfo.Text = multitrack.Tracks.Count == 0
            ? UiLocalization.T("Noch keine Spuren", "No tracks yet")
            : UiLocalization.T(
                $"{multitrack.Tracks.Count} Spur(en) · {multitrack.Bpm:0.##} BPM · {multitrack.SampleRate:N0} Hz",
                $"{multitrack.Tracks.Count} track(s) · {multitrack.Bpm:0.##} BPM · {multitrack.SampleRate:N0} Hz");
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
        if (clipEditSession is not null) { HintText.Content = "Bitte die Clipbearbeitung zuerst übernehmen oder verwerfen."; return; }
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
            HintText.Content = $"Dokument '{existing.DisplayName}' ist bereits geöffnet.";
            return;
        }
        try
        {
            StopPlayback();
            var loaded = AudioDocument.Load(fullPath);
            openDocuments.Add(loaded);
            ActivateDocument(loaded);
            RecordRecentAudio(fullPath);
            if (switchToEditView) EditView_Click(this, new RoutedEventArgs());
            HintText.Content = UiLocalization.T(
                $"Audio geladen: {loaded.DisplayName}. Mit der Maus einen Bereich markieren.",
                $"Audio loaded: {loaded.DisplayName}. Drag with the mouse to select a range.");
        }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.T($"Die Datei konnte nicht geöffnet werden.\n\n{exception.Message}", $"The file could not be opened.\n\n{exception.Message}"), UiLocalization.T("Datei öffnen", "Open File")); }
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

    private async void EditorPanel_Drop(object sender, DragEventArgs e)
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
        { HintText.Content = "Bitte die Clipbearbeitung zuerst übernehmen oder verwerfen."; RefreshFileList(); return; }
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
            DurationText.Text = UiLocalization.T("Länge: 0:00.000", "Length: 0:00.000");
            FormatText.Text = UiLocalization.T("Rate: — · Kanäle: —", "Rate: — · Channels: —");
            ViewRangeText.Text = "0:00.000 – 0:00.000";
            return;
        }
        DurationText.Text = UiLocalization.T($"Länge: {FormatTime(document.Duration)}", $"Length: {FormatTime(document.Duration)}");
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
        ReplaceItemsSource(FileList, displayItems);
        var currentIndex = document is null ? -1 : DisplayedDocuments.ToList().IndexOf(document);
        if (currentIndex >= 0 && currentIndex < displayItems.Count) FileList.SelectedIndex = currentIndex;
        RefreshOtherOpenFiles();
        RefreshDocumentTabs();
        isRefreshingFileList = false;
        RefreshEditingContext();
    }

    private async void NewDocument_Click(object sender, RoutedEventArgs e)
    {
        if (!await ResolveClipSessionAsync(true, false)) return;
        var name = UiLocalization.T($"Unbenannt {nextUntitledNumber++}.wav", $"Untitled {nextUntitledNumber++}.wav");
        var newDoc = AudioDocument.CreateEmpty(2, 44100, name);
        openDocuments.Add(newDoc);
        ActivateDocument(newDoc);
        ShowEditView();
        HintText.Content = $"Neues Dokument '{name}' erstellt.";
    }

    private async void NewFromSelection_Click(object sender, RoutedEventArgs e) => await NewFromSelectionAsync();

    private async Task NewFromSelectionAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) return;
        if (document is null || Waveform.GetSelection() is not Selection selection || selection.Length <= 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst einen Bereich in der Wellenform markieren.", "Please select a range in the waveform first."));
            return;
        }
        StopPlayback();
        var extracted = document.Extract(selection);
        if (!await ResolveClipSessionAsync(true, false)) return;
        var newDocument = AudioDocument.FromSamples(extracted.Samples, extracted.Channels, extracted.SampleRate);
        newDocument.DisplayName = UiLocalization.T($"Unbenannt {nextUntitledNumber++}", $"Untitled {nextUntitledNumber++}");
        newDocument.MarkModified();
        openDocuments.Add(newDocument);
        ActivateDocument(newDocument);
        HintText.Content = $"{newDocument.DisplayName} aus Auswahl erstellt: {selection.Length:N0} Samples.";
    }

    private async void SplitAtCursor_Click(object sender, RoutedEventArgs e)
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
            { HintText.Content = "Einmal innerhalb des gewünschten Clips klicken, dann Trennen am Cursor wählen."; return; }
            if (!ProjectIoAvailable()) return;
            try
            {
                if (!await StopForProjectAsync() || !ReferenceEquals(project, multitrack) || !project.Tracks.Contains(track) || !track.Clips.Contains(clip)) return;
                var result = projectWorkspace.Execute(new("split", track.Id, clip.Id, Frame: splitFrame));
                foreach (var part in result.Documents) openDocuments.Add(part);
                RefreshMultitrack(); RefreshFileList(); RefreshDocumentTabs();
                Sequencer.PositionSeconds = splitFrame / (double)project.SampleRate;
                HintText.Content = "Clip an der Cursorlinie getrennt. Die Teile lassen sich jetzt verschieben.";
            }
            catch (Exception exception)
            { MessageBox.Show(this, exception.Message, "Trennen am Cursor", MessageBoxButton.OK, MessageBoxImage.Warning); }
            return;
        }
        if (clipEditSession is not null)
        { HintText.Content = "Clip erst übernehmen und zurückkehren; Trennen und Verschieben erfolgen in Mehrspur."; return; }
        if (document is null) return;
        var frame = Waveform.CursorSample;
        if (frame <= 0 || frame >= document.FrameCount)
        {
            MessageBox.Show(this, "Bitte den Cursor innerhalb der Audiodatei positionieren.", "Am Cursor teilen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!ProjectIoAvailable() || !await StopForProjectAsync()) return;
        try
        {
            var parts = DocumentSplit.CopyAtCursor(document, frame);
            openDocuments.Add(parts.Left); openDocuments.Add(parts.Right);
            ActivateDocument(parts.Right);
            Waveform.SetCursor(0);
            HintText.Content = "Zwei getrennte Dokumente erstellt. EditView bleibt geöffnet; das Mehrspurprojekt ist unverändert. Teile bei Bedarf bewusst nach Mehrspur ziehen.";
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Datei am Cursor teilen", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void KeepSelection_Click(object sender, RoutedEventArgs e)
    {
        if (document is null || Waveform.GetSelection() is not Selection selection || selection.Length <= 0)
        {
            MessageBox.Show(this, "Bitte zuerst einen Bereich in der Wellenform markieren.", "Auf Auswahl kürzen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        StopPlayback();
        document.Keep(selection);
        RefreshAfterEdit();
        Waveform.ShowAll();
        HintText.Content = $"Auf Auswahl gekürzt ({selection.Length:N0} Samples).";
    }

    private void RestoreLastSelection_Click(object sender, RoutedEventArgs e)
    {
        if (Waveform.RestoreLastSelection())
            HintText.Content = "Letzte Auswahl wiederhergestellt.";
        else
            HintText.Content = "Keine frühere Auswahl zum Wiederherstellen vorhanden.";
    }

    private async void CloseDocument_Click(object sender, RoutedEventArgs e)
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
            HintText.Content = "Projekt geschlossen.";
            return;
        }
        CloseDocument();
    }

    private async void DocumentTab_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is DocumentTabItem item) await ActivateStandaloneAsync(item.Document);
    }

    private async void DocumentTabClose_Click(object sender, RoutedEventArgs e)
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
            Text = $"„{displayName}“ schließen?\n\nWas möchten Sie tun?",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 16)
        });
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var saveButton = new Button { Content = "Speichern", IsDefault = true, MinWidth = 100, FontSize = 13, Margin = new Thickness(0, 0, 8, 0) };
        var discardButton = new Button
        {
            Content = "Schließen",
            MinWidth = 100,
            FontSize = 13,
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "Ohne speichern schließen"
        };
        var cancelButton = new Button { Content = "Abbrechen", IsCancel = true, MinWidth = 100, FontSize = 13 };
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
        { HintText.Content = "Für diesen Clip Übernehmen und zurück oder Verwerfen und zurück wählen."; return false; }
        if (recorder.IsRecording && ReferenceEquals(documentToClose, recordingTargetDocument))
        {
            HintText.Content = "Das Aufnahme-Zieldokument kann erst nach dem Stoppen der Aufnahme geschlossen werden.";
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
            StartText.Content = "Start: —";
            EndText.Content = "Ende: —";
            SelectionText.Content = "Dauer: —";
            SampleText.Content = "Samples: —";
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

    private async void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (clipEditSession is not null)
        { if (await ResolveClipSessionAsync(true, true)) await SaveProjectAsync(false); return; }
        if (MultitrackPanel.Visibility == Visibility.Visible)
            SaveProject_Click(sender, e);
        else
            SaveCurrent();
    }

    private async void ResolveDocumentRecovery(AudioDocument savedOrClosed)
    {
        if (!documentRecoveryIds.Remove(savedOrClosed, out var identity)) return;
        try { await ProjectRecovery.ResolveAsync(identity, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { HintText.Content = $"Wiederherstellung konnte nicht abgeschlossen werden: {exception.Message}"; }
    }

    private bool SaveCurrent()
    {
        if (document is null)
        {
            HintText.Content = "Keine Datei geladen.";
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
                HintText.Content = $"Datei gespeichert: {document.SourcePath}";
                return true;
            }
            catch (Exception exception)
            {
                AppDialog.ShowError(this, UiLocalization.T($"Speichern fehlgeschlagen: {exception.Message}", $"Save failed: {exception.Message}"));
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
                HintText.Content = $"Datei gespeichert: {target}";
                return true;
            }
            catch (Exception exception)
            {
                AppDialog.ShowError(this, UiLocalization.T($"Speichern fehlgeschlagen: {exception.Message}", $"Save failed: {exception.Message}"));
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
            HintText.Content = "Keine Datei geladen.";
            return false;
        }
        var editedSuffix = UiLocalization.T("_bearbeitet.wav", "_edited.wav");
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
            HintText.Content = $"Gespeichert: {Path.GetFileName(dialog.FileName)}";
            return true;
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Die Datei konnte nicht gespeichert werden.\n\n{exception.Message}", $"The file could not be saved.\n\n{exception.Message}"));
            return false;
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e) => ExportCurrent();

    private async void ExportCurrent()
    {
        if (document is null)
        {
            HintText.Content = "Keine Datei geladen.";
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
        HintText.Content = "Export wird gerendert…";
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
            HintText.Content = $"Exportiert: {Path.GetFileName(targetPath)}";
            if (saveToLibrary) HintText.Content = await SaveToLibraryAsync(targetPath);
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Der Export ist fehlgeschlagen.\n\n{exception.Message}", $"Export failed.\n\n{exception.Message}"));
            HintText.Content = "Export fehlgeschlagen.";
        }
        finally { if (workspace is not null) workspace.IsEnabled = true; }
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) { PlayMultitrack_Click(sender, e); return; }
        if (document is null) return;
        if (isPlaying) return;
        var selection = Waveform.GetSelection();
        var resuming = pausedAudioFrame.HasValue && ReferenceEquals(pausedAudioDocument, document) && Waveform.CursorSample == pausedAudioFrame.Value;
        var start = resuming ? (int)pausedAudioFrame!.Value : selection?.StartSample ?? Waveform.CursorSample;
        pausedAudioFrame = null; pausedAudioDocument = null;
        if (start >= document.FrameCount) start = 0;
        var count = selection.HasValue && resuming ? Math.Max(0, selection.Value.StartSample + selection.Value.Length - start) : selection?.Length ?? (document.FrameCount - start);
        if (count <= 0) return;
        loopSelection = loopPlaybackEnabled;
        if (!resuming) { loopStartFrame = start; loopFrameCount = count; }
        try
        {
            StartPlayback(start, count);
            HintText.Content = loopSelection
                ? (selection.HasValue ? "Schleifenwiedergabe der Auswahl." : "Endlosschleife aktiv – Stopp beendet die Wiedergabe.")
                : (selection.HasValue ? "Einmalige Wiedergabe der Auswahl." : "Wiedergabe ab Cursorposition.");
        }
        catch (Exception exception) { StopPlayback(); AppDialog.ShowError(this, UiLocalization.T($"Die Wiedergabe konnte nicht gestartet werden.\n\n{exception.Message}", $"Playback could not be started.\n\n{exception.Message}")); }
    }

    internal Func<int?, bool, IWavePlayer>? AudioOutputFactory { get; set; }
    private IWavePlayer CreatePlayer(int? maxBufferMilliseconds = null, bool preferEventSync = false)
    {
        if (AudioOutputFactory is { } factory) return factory(maxBufferMilliseconds, preferEventSync);
        hardwareLifetime.EnsureReady();
        if (AudioHardwareSettings.OutputReselectionRequired)
            throw new InvalidOperationException("Das Ausgabegerät muss unter Optionen → Audio-Hardware erneut ausgewählt werden.");
        var config = maxBufferMilliseconds.HasValue || preferEventSync
            ? AudioHardwareSettings.Output with
            {
                BufferMilliseconds = maxBufferMilliseconds.HasValue
                    ? Math.Min(AudioHardwareSettings.Output.BufferMilliseconds, maxBufferMilliseconds.Value)
                    : AudioHardwareSettings.Output.BufferMilliseconds,
                PreferEventSync = preferEventSync
            }
            : AudioHardwareSettings.Output;
        return AudioHardwareBackend.Default.CreatePlayback(config);
    }

    private void Player_PlaybackStopped(object? sender, StoppedEventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            if (!ReferenceEquals(sender, player)) return;
            if (blockPlayback is { WorkerError: { } renderError } failed)
            { BlockPlaybackFailed(failed, renderError); return; }
            if (e.Exception is not null)
            {
                AudioHardwareSettings.RequireReselection(AudioDirection.Output);
                StopPlayback();
                HintText.Content = $"Wiedergabefehler: {e.Exception.Message}";
                HardwareStatusText.Text = $"Audiogerät gestoppt: {e.Exception.Message}. Bitte unter Audio-Hardware erneut auswählen.";
            }
            else
            {
                // Der Anzeige-Cursor läuft bewusst um die WASAPI-Pufferlatenz hinter
                // der Stoppuhr. PlaybackStopped trifft daher ein, bevor der letzte
                // Timer-Tick die Endposition erreichen kann. Am natürlichen Ende
                // wird die Position explizit vervollständigt.
                var finalFrame = playbackStartFrame + playbackFrameCount;
                if (ReferenceEquals(playbackDocument, document))
                {
                    Waveform.SetPlaybackCursor(null);
                    if (!Waveform.GetSelection().HasValue)
                        Waveform.SetCursor((int)Math.Clamp(finalFrame, 0, document?.FrameCount ?? 0), notifySelectionChanged: false);
                }
                var finishingMidiRec = isMidiTrackRecording;
                StopPlayback();
                if (MultitrackPanel.Visibility == Visibility.Visible && !finishingMidiRec)
                    multitrack.CursorPosition = 0;
                if (finishingMidiRec)
                    _ = FinishMidiTrackRecordingAsync();
                else if (MultitrackPanel.Visibility == Visibility.Visible && liveTrackPreview is not null && previewPlayer is null)
                    StartStandaloneLiveTrackPreview();
                HintText.Content = "Wiedergabe beendet.";
            }
        });
    }
    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (recordingStopPending || midiFinalizing) return;
        if (recorder.IsRecording) await RecordAsync(sender, e);
        var finishing = isMidiTrackRecording;
        pausedAudioFrame = null; pausedAudioDocument = null; resumeMultitrackPosition = false;
        StopPlayback(); liveTrackPreview?.Panic();
        Sequencer.ResetCursorToStart(); multitrack.CursorPosition = 0;
        if (document is not null) Waveform.SetStoppedCursor(0);
        UpdateTransportTime(0);
        if (!finishing && MultitrackPanel.Visibility == Visibility.Visible && liveTrackPreview is not null && previewPlayer is null)
            StartStandaloneLiveTrackPreview();
        HintText.Content = finishing ? "Aufnahme wird abgeschlossen." : "Gestoppt – Cursor am Anfang.";
    }

    private void MetronomeToggle_Click(object sender, RoutedEventArgs e)
    {
        var enabled = MetronomeButton.IsChecked == true;
        if (multitrackMixer is not null) multitrackMixer.MetronomeEnabled = enabled;
        HintText.Content = enabled
            ? $"Metronom-Klick aktiv ({multitrack.Bpm:0.#} BPM)."
            : "Metronom-Klick ausgeschaltet.";
    }

    private void LoopToggle_Click(object sender, RoutedEventArgs e)
    {
        loopPlaybackEnabled = LoopButton.IsChecked == true;
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            multitrackDirty = true;
            if (loopPlaybackEnabled)
            {
                if (!Sequencer.GetPlaybackRange().HasValue && multitrack != null)
                {
                    var firstClip = multitrack.Tracks.SelectMany(t => t.Clips).FirstOrDefault();
                    if (firstClip != null)
                    {
                        var startBeat = firstClip.StartFrame / (double)multitrack.FramesPerBeat;
                        var durFrames = firstClip.SourceFrameCount * firstClip.DurationScale * multitrack.SampleRate / firstClip.Source.SampleRate;
                        var endBeat = startBeat + durFrames / multitrack.FramesPerBeat;
                        Sequencer.SetPlaybackRangeBeats(Math.Round(startBeat), Math.Round(endBeat));
                    }
                    else
                    {
                        Sequencer.SetPlaybackRangeBeats(0, 16); // 4 Takte (16 Schläge)
                    }
                }
            }
            else
            {
                Sequencer.ClearPlaybackRange();
            }
            UpdateMultitrackPlaybackRange();
        }
        else
        {
            loopSelection = loopPlaybackEnabled;
        }
        HintText.Content = loopPlaybackEnabled
            ? "Endlosschleife aktiviert. Taktleiste oben ziehen oder Rechtsklick für Loop-Länge."
            : "Endlosschleife deaktiviert.";
        UpdateSelectionText();
    }
    private void StopPlayback()
    {
        var retryError = hardwareLifetime.Retry();
        if (retryError is not null) HardwareStatusText.Text = "Audiofreigabe: " + retryError.GetBaseException().Message;
        var retiringBlockPlayback = blockPlayback;
        playbackPreparationVersion++;
        blockPreparationCancellation?.Cancel();
        StopPreview();
        loopSelection = false;
        isPlaying = false;
        playbackClock.Stop(); playbackTimer.Stop();
        DisposePlayer();
        playbackDocument = null;
        multitrackPlaybackDocument = null;
        multitrackMixer = null;
        blockPlayback?.Dispose();
        if (retiringBlockPlayback is not null)
        {
            retiringBlock = retiringBlockPlayback;
            blockStopPending = retiringBlockPlayback.StopAsync(TimeSpan.FromSeconds(2));
            _ = ObservePlaybackCleanupAsync(blockStopPending);
        }
        blockPlayback = null;
        Sequencer.IsPlaybackRunning = false;
        Sequencer.PositionSeconds = 0;
        Waveform.SetPlaybackCursor(null);
        if (!recorder.IsRecording) ResetLevel();
        HintText.Content = hardwareLifetime.HasPending ? "Audiogerät wird noch nicht sicher freigegeben. Neustart gesperrt." : "Wiedergabe gestoppt.";
        if (isMidiTrackRecording) _ = FinishMidiTrackRecordingAsync();
    }

    private async void Record_Click(object sender, RoutedEventArgs e) => await RecordAsync(sender, e);

    internal async Task RecordAsync(object sender, RoutedEventArgs e)
    {
        if (clipEditSession is not null) { HintText.Content = "Bitte die Clipbearbeitung vor einer Aufnahme übernehmen oder verwerfen."; return; }
        if (recordingStopPending || midiFinalizing) return;
        try
        {
            if (isMidiTrackRecording)
            {
                Stop_Click(sender, e);
                return;
            }
            if (MultitrackPanel.Visibility == Visibility.Visible && selectedTrack?.Instrument is not null && !recorder.IsRecording)
            {
                if (!EnsureRecordingMidiInput()) return;
                if (isPlaying || preparingMultitrack) StopPlayback();
                ArmLiveTrackInstrument();
                if (liveTrackPreview is null)
                {
                    HintText.Content = "Instrument nicht spielbereit. Bitte den MIDI-Eingang oben und die Audioausgabe prüfen.";
                    return;
                }
                isMidiTrackRecording = true;
                LiveMidiCombo.IsEnabled = false;
                midiRecordStartFrame = Math.Max(0, (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate));
                midiRecordTrack = selectedTrack;
                Sequencer.SetRecordingTrack(selectedTrack.Id);
                RecordButton.Content = "■";
                RecordButton.ToolTip = "MIDI-Aufnahme beenden und als Clip übernehmen";
                HintText.Content = $"MIDI-Aufnahme auf '{selectedTrack.Name}' läuft – spiele jetzt zum Projekt!";
                await PlayMultitrackAsync(sender, e);
                if (!isPlaying && isMidiTrackRecording) await FinishMidiTrackRecordingAsync();
                return;
            }
            if (recorder.IsRecording)
            {
                recordingStopPending = true;
                RecordButton.IsEnabled = false;
                var finished = await Task.Run(recorder.Finish);
                recordingStopPending = false;
                RecordButton.IsEnabled = true;
                recorder.LevelsChanged -= Recorder_LevelChanged;
                Sequencer.SetRecordingTrack(null);
                RecordButton.Content = "●";
                RecordButton.ToolTip = "Aufnahme starten/stoppen (Strg+R)";
                ResetLevel();
                if (finished is not { } recorded || recorded.Samples.Length == 0)
                {
                    HintText.Content = "Aufnahme leer – keine Audiodaten übernommen.";
                    return;
                }

                var targetDocument = recordingTargetDocument;
                var insertAt = recordingTargetFrame;
                recordingTargetDocument = null;
                if (targetDocument is null)
                {
                    var recordedDocument = AudioDocument.FromSamples(recorded.Samples, recorded.Channels, recorded.SampleRate);
                    recordedDocument.DisplayName = $"Aufnahme {nextUntitledNumber++}";
                    recordedDocument.MarkModified();
                    openDocuments.Add(recordedDocument);
                    if (recordingProjectId == multitrack.Id)
                        ImportDocuments(new[] { recordedDocument }, recordingTrackId, recordingProjectFrame);
                    else ActivateDocument(recordedDocument);
                    recordingProjectId = null; recordingTrackId = null;
                    HintText.Content = "Aufnahme übernommen.";
                }
                else
                {
                    StopPlayback();
                    if (!openDocuments.Contains(targetDocument))
                        throw new InvalidOperationException("Das Zieldokument wurde während der Aufnahme geschlossen. Die Aufnahme wurde nicht eingefügt.");
                    ActivateDocument(targetDocument);
                    var oldFrameCount = targetDocument.FrameCount;
                    targetDocument.Insert(insertAt, recorded);
                    var insertedFrames = targetDocument.FrameCount - oldFrameCount;
                    RefreshAfterEdit((int)Math.Clamp((long)insertAt + insertedFrames, 0, targetDocument.FrameCount));
                    RefreshFileList();
                    HintText.Content = $"Aufnahme an Position {insertAt:N0} eingefügt.";
                }

                RefreshDocumentInfo();
                UpdateSelectionText();
                UpdateUndoRedoState();
                return;
            }

            var recordingInProject = MultitrackPanel.Visibility == Visibility.Visible;
            var projectFrame = CurrentInsertFrame;
            if (recordingInProject && !await EnsureImportProjectAsync()) return;
            StopPlayback();
            if (AudioHardwareSettings.Input.DeviceId is null || AudioHardwareSettings.InputReselectionRequired)
            {
                var hardware = new AudioHardwareWindow { Owner = this };
                if (hardware.ShowDialog() != true || AudioHardwareSettings.Input.DeviceId is null)
                {
                    HintText.Content = "Aufnahme benötigt einen ausgewählten Audioeingang.";
                    return;
                }
            }
            recordingProjectId = recordingInProject ? multitrack.Id : null;
            recordingTrackId = recordingInProject ? selectedTrack?.Id : null;
            recordingProjectFrame = projectFrame;
            recordingTargetDocument = recordingInProject ? null : document;
            recordingTargetFrame = recordingInProject || document is null ? 0 : Waveform.CursorSample;
            recorder.LevelsChanged += Recorder_LevelChanged;
            recorder.Start(AudioHardwareSettings.InputDeviceId);
            Sequencer.SetRecordingTrack(recordingTrackId);
            HardwareStatusText.Text = recorder.HardwareStatus?.ToString() ?? "Aufnahme aktiv";
            RecordButton.Content = "■";
            RecordButton.ToolTip = "Aufnahme stoppen (Strg+R)";
            HintText.Content = $"Aufnahme läuft ({recorder.CaptureFormat?.SampleRate:N0} Hz, {recorder.CaptureFormat?.Channels} Kanäle)"
                + (AudioHardwareSettings.MonitorInput ? " · ASIO-Monitoring aktiv" : "…");
        }
        catch (Exception exception)
        {
            var wasStoppingRecording = recordingStopPending;
            recordingStopPending = false;
            RecordButton.IsEnabled = true;
            try { recorder.Cancel(); } catch (Exception cleanup) { exception.Data["RecordingCleanup"] = cleanup.Message; }
            recordingTargetDocument = null;
            recordingProjectId = null; recordingTrackId = null;
            Sequencer.SetRecordingTrack(null);
            recorder.LevelsChanged -= Recorder_LevelChanged;
            RecordButton.Content = "●";
            ResetLevel();
            var operation = wasStoppingRecording ? "Die Aufnahme konnte nicht abgeschlossen werden." : "Die Aufnahme konnte nicht gestartet werden.";
            AppDialog.ShowError(this, $"{operation}\n\n{exception.Message}");
        }
    }

    private void Recorder_LevelChanged(object? sender, float[] peaks) => Dispatcher.BeginInvoke(new Action(() => SetLevels(peaks)));

    private void SetLevels(IReadOnlyList<float> peaks, IReadOnlyList<float>? rms = null, bool clipped = false) => StereoMeter.SetLevels(peaks, rms, clipped);

    private void ResetLevel() => StereoMeter.Reset();

    private void MeterToggle_Click(object sender, RoutedEventArgs e) =>
        MeterPanel.Visibility = MeterMenuItem.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void SpectrogramToggle_Click(object sender, RoutedEventArgs e)
    {
        var enabled = SpectrogramMenuItem.IsChecked == true;
        Waveform.SetSpectrogramMode(enabled);
        if (enabled && document is not null)
        {
            document.RequestSpectrogram();
            HintText.Content = "Spektrogramm wird berechnet…";
        }
    }

    private void StartPlayback(long start, long count, AudioDocument? sourceDocument = null, IWaveProvider? preparedProvider = null)
    {
        var targetDocument = sourceDocument ?? document ?? throw new InvalidOperationException("Keine Audiodatei geöffnet.");
        DisposePlayer();
        playbackDocument = targetDocument;
        playbackStartFrame = start;
        playbackFrameCount = count;
        lastMeterFrame = start;
        playbackSeekBaseOffset = 0;
        if (ReferenceEquals(targetDocument, document))
            Waveform.SetPlaybackCursor(Math.Clamp(start, 0, targetDocument.FrameCount));
        player = CreatePlayer(maxBufferMilliseconds: liveTrackPreview is not null ? 10 : null, preferEventSync: liveTrackPreview is not null);
        var sourceProvider = preparedProvider ?? targetDocument.CreateWaveProvider((int)Math.Clamp(start, 0, targetDocument.FrameCount), (int)Math.Clamp(count, 0, targetDocument.FrameCount - Math.Clamp(start, 0, targetDocument.FrameCount)));
        var provider = loopSelection && sourceProvider is IRewindableWaveProvider rewindable
            ? new LoopingWaveProvider(rewindable)
            : sourceProvider;
        var meteredProvider = new MeteringWaveProvider(provider);
        playbackMeter = meteredProvider;
        playbackProvider = meteredProvider;
        player.Init(meteredProvider);
        HardwareStatusText.Text = (player as IAudioPlayback)?.Status.ToString() ?? "Wiedergabe aktiv";
        player.PlaybackStopped += Player_PlaybackStopped;
        playbackClock.Restart();
        player.Play();
        isPlaying = true;
        Sequencer.IsPlaybackRunning = ReferenceEquals(targetDocument, multitrackPlaybackDocument);
        playbackTimer.Start();
    }

    private void DisposePlayer()
    {
        var oldPlayer = player;
        player = null;
        var oldProvider = playbackProvider;
        playbackProvider = null;
        playbackMeter = null;
        if (oldPlayer is not null)
        {
            oldPlayer.PlaybackStopped -= Player_PlaybackStopped;
            if (hardwareLifetime.Retire(oldPlayer, oldProvider) is { } error)
            {
                AudioHardwareSettings.RequireReselection(AudioDirection.Output);
                HardwareStatusText.Text = "Fehler bei der Audiofreigabe: " + error.GetBaseException().Message;
            }
        }
        else oldProvider?.Dispose();
    }

    private void StopPreview()
    {
        try { activeInstrumentPreviewProvider?.Stop(); } catch { }
        activeInstrumentPreviewProvider = null;
        var oldPlayer = previewPlayer;
        previewPlayer = null;
        if (oldPlayer is null) return;
        try { oldPlayer.Stop(); } catch { }
        if (hardwareLifetime.Retire(oldPlayer, null) is { } error)
        {
            AudioHardwareSettings.RequireReselection(AudioDirection.Output);
            HardwareStatusText.Text = "Vorschau noch nicht sicher freigegeben: " + error.GetBaseException().Message;
            if (hardwareLifetime.HasPending) throw new InvalidOperationException(HardwareStatusText.Text, error);
        }
    }

    private void SeekWaveformPlayback(int targetFrame)
    {
        if (!isPlaying || document is null || !ReferenceEquals(playbackDocument, document)) return;
        var clamped = Math.Clamp(targetFrame, 0, Math.Max(0, document.FrameCount - 1));
        if (playbackMeter is { } meter &&
            clamped >= playbackStartFrame &&
            clamped < playbackStartFrame + playbackFrameCount &&
            meter.TrySeek(clamped - playbackStartFrame))
        {
            lastMeterFrame = clamped;
            playbackSeekBaseOffset = clamped - playbackStartFrame;
            playbackClock.Restart();
            Waveform.SetPlaybackCursor(clamped);
            return;
        }

        var remaining = document.FrameCount - clamped;
        if (remaining <= 0) return;
        try
        {
            StartPlayback(clamped, remaining);
            Waveform.SetPlaybackCursor(clamped);
        }
        catch (Exception exception)
        {
            StopPlayback();
            HintText.Content = $"Wiedergabefehler: {exception.Message}";
        }
    }

    private void PlaybackTimer_Tick(object? sender, EventArgs e)
    {
        UpdateTransportTime();
        if (playbackDocument is null || !isPlaying) return;
        // Die hörbare Position liegt um die Ausgangspuffer-Latenz hinter der Wanduhr.
        var hardwareLatency = player is IAudioPlayback hardware && hardware.AverageLatency.TotalMilliseconds > 0
            ? hardware.AverageLatency.TotalMilliseconds
            : OutputLatencyMs;
        var elapsed = Math.Max(0d, playbackClock.Elapsed.TotalSeconds - hardwareLatency / 1000d);
        var playedFrames = (long)(elapsed * playbackDocument.SampleRate);
        if (player is IAudioPlayback positioned)
        {
            try
            {
                if (positioned.SourceError is { } sourceError) throw sourceError;
                HardwareStatusText.Text = positioned.Status + $" · Vorlauf-Unterläufe: {positioned.ReadAheadUnderruns}";
            }
            catch (Exception error)
            {
                AudioHardwareSettings.RequireReselection(AudioDirection.Output);
                StopPlayback(); HardwareStatusText.Text = "Audiogerät gestoppt: " + error.Message; return;
            }
        }
        if (blockPlayback is { WorkerError: { } workerError } failed)
        { BlockPlaybackFailed(failed, workerError); return; }
        var audibleOffset = playbackSeekBaseOffset + playedFrames;

        var frame = CurrentAudibleFrame();
        if (isMidiTrackRecording)
        {
            Sequencer.UpdateRecordingPreview(frame);
            if (liveTrackPreview?.LastError is { } liveError || midiAudioTake?.Error is not null || midiAudioTake?.Overflowed == true)
            {
                Stop_Click(this, new RoutedEventArgs());
                HintText.Content = "Liveaufnahme gestoppt; Teilaufnahme wird gesichert.";
                return;
            }
        }
        if (ReferenceEquals(playbackDocument, multitrackPlaybackDocument) && !Sequencer.IsDraggingPlayhead) Sequencer.PositionSeconds = frame / (double)playbackDocument.SampleRate;
        if (ReferenceEquals(playbackDocument, document) && !Waveform.IsDraggingPlaybackCursor)
            Waveform.SetPlaybackCursor(frame);

        if (playbackMeter is { } meter)
        {
            var ch = meter.WaveFormat.Channels;
            if (meterPeaksScratch is null || meterPeaksScratch.Length != ch) meterPeaksScratch = new float[ch];
            if (meterRmsScratch is null || meterRmsScratch.Length != ch) meterRmsScratch = new float[ch];
            var meterFrame = (blockPlayback is not null || multitrackMixer is not null)
                ? meter.AudibleFrame((int)(playbackDocument.SampleRate * hardwareLatency / 1000))
                : audibleOffset;
            var hasBucket = meter.TryGetLevelsAtFrame(meterFrame, meterPeaksScratch, meterRmsScratch, out var bucketClipped);
            if (player is IAudioPlayback hwMeter && hwMeter.TryGetOutputPeakLevels(meterPeaksScratch))
            {
                SetLevels(meterPeaksScratch, hasBucket ? meterRmsScratch : null, hasBucket ? bucketClipped : meter.Clipped);
            }
            else if (hasBucket)
                SetLevels(meterPeaksScratch, meterRmsScratch, bucketClipped);
            else
                SetLevels(meter.Peaks, meter.Rms, meter.Clipped);
        }
        else
        {
            SetLevels(Array.Empty<float>());
        }
        HintText.Content = $"▶ Wiedergabe: {FormatTime(TimeSpan.FromSeconds(frame / (double)playbackDocument.SampleRate))}"
            + (blockPlayback is { } buffered ? $" · Puffer {blockBufferBlocks} × 1024 · Unterläufe: {buffered.UnderrunCount}" : "");
    }

    private long CurrentAudibleFrame()
    {
        if (playbackDocument is null) return 0;
        var latency = player is IAudioPlayback hardware && hardware.AverageLatency.TotalMilliseconds > 0
            ? hardware.AverageLatency.TotalMilliseconds : OutputLatencyMs;
        var offset = playbackSeekBaseOffset + (long)(Math.Max(0, playbackClock.Elapsed.TotalSeconds - latency / 1000d) * playbackDocument.SampleRate);
        return blockPlayback is { } block ? block.AudibleFrame((int)(block.WaveFormat.SampleRate * latency / 1000))
            : multitrackMixer is { } mixer ? mixer.AudibleFrame((int)(mixer.WaveFormat.SampleRate * latency / 1000))
            : loopSelection && playbackFrameCount > 0 ? playbackStartFrame + offset % playbackFrameCount
            : Math.Min(playbackStartFrame + offset, playbackStartFrame + playbackFrameCount);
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
        StudioClipboard.SetAudio(document.Extract(selection)); HintText.Content = "Auswahl kopiert.";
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
        { HintText.Content = "Einen Clip anklicken oder mit Umschalt+Ziehen einen Zeitbereich auf der Spur markieren."; return; }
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
                HintText.Content = "Ausgewählten Clip entfernt. Rückgängig stellt ihn wieder her; Originaldatei bleibt gespeichert.";
                return;
            }
            var result = ClipEditing.RemoveRange(track, range.Value.Start, checked(range.Value.Start + range.Value.Count));
            if (result.AffectedClips == 0) { HintText.Content = "Im markierten Bereich liegt auf dieser Spur kein Audio."; return; }
            foreach (var source in result.Documents) if (!openDocuments.Contains(source)) openDocuments.Add(source);
            multitrackDirty = true;
            Sequencer.ClearPlaybackRange();
            Sequencer.PositionSeconds = range.Value.Start / (double)project.SampleRate;
            RefreshMultitrack(); RefreshFileList(); RefreshDocumentTabs();
            HintText.Content = "Markierter Bereich entfernt. Andere Clips bleiben an ihrer Position; die Lücke bleibt erhalten.";
        }
        catch (Exception exception)
        { AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Bereich entfernen", "Remove Range")); }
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
        catch (Exception exception) { AppDialog.ShowInfo(this, UiLocalization.T($"Einfügen fehlgeschlagen: {exception.Message}", $"Paste failed: {exception.Message}")); }
    }

    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { await RestoreProjectHistoryAsync(false); return; }
        if (document?.CanUndo == true) { StopPlayback(); document.Undo(); RefreshAfterEdit(); }
    }
    private async void Redo_Click(object sender, RoutedEventArgs e)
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
        catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Projektverlauf", "Project History")); }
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
        HintText.Content = "Auswahl präzise gesetzt.";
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
        if (Waveform.ZoomToSelection()) HintText.Content = "Auf Auswahl gezoomt.";
        else HintText.Content = "Bitte zuerst einen Bereich markieren.";
    }
    private void RestorePreviousZoom_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) return;
        if (Waveform.RestorePreviousZoom()) HintText.Content = "Vorheriger Zoom wiederhergestellt.";
        else HintText.Content = "Kein vorheriger Zoom im Verlauf.";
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
            HintText.Content = $"Marker '{name}' bei {FormatTime(TimeSpan.FromSeconds(Sequencer.PositionSeconds))} gesetzt.";
            return;
        }
        if (document is null) return;
        var docFrame = Waveform.CursorSample;
        var docName = PromptMarkerName($"Marker {document.Markers.Count + 1}");
        if (docName is null) return;
        document.Markers.Add(new ProjectMarker(Guid.NewGuid(), docName, docFrame));
        document.Markers.Sort((a, b) => a.Frame.CompareTo(b.Frame));
        Waveform.SetMarkers(document.Markers);
        HintText.Content = $"Marker '{docName}' bei Sample {docFrame:N0} gesetzt.";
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
            HintText.Content = $"Marker: {target.Name}";
            return;
        }
        if (document is null) return;
        var docCur = Waveform.CursorSample;
        var docTarget = next
            ? document.Markers.FirstOrDefault(m => m.Frame > docCur)
            : document.Markers.LastOrDefault(m => m.Frame < docCur);
        if (docTarget is null) { HintText.Content = next ? "Kein weiterer Marker." : "Kein vorheriger Marker."; return; }
        Waveform.SetCursor((int)Math.Clamp(docTarget.Frame, 0, document.FrameCount));
        HintText.Content = $"Marker: {docTarget.Name}";
    }

    private void RemoveMarkerAtCursor_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var cur = (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate);
            var nearest = multitrack.Markers.OrderBy(m => Math.Abs(m.Frame - cur)).FirstOrDefault();
            if (nearest is null || Math.Abs(nearest.Frame - cur) > multitrack.SampleRate / 2)
            {
                HintText.Content = "Kein Marker am Cursor gefunden.";
                return;
            }
            multitrack.RemoveMarker(nearest.Id);
            multitrackDirty = true;
            Sequencer.SetProject(multitrack);
            HintText.Content = $"Marker '{nearest.Name}' entfernt.";
            return;
        }
        if (document is null) return;
        var docCur = Waveform.CursorSample;
        var docNearest = document.Markers.OrderBy(m => Math.Abs(m.Frame - docCur)).FirstOrDefault();
        if (docNearest is null || Math.Abs(docNearest.Frame - docCur) > document.SampleRate / 2)
        {
            HintText.Content = "Kein Marker am Cursor gefunden.";
            return;
        }
        document.Markers.Remove(docNearest);
        Waveform.SetMarkers(document.Markers);
        HintText.Content = $"Marker '{docNearest.Name}' entfernt.";
    }

    private void ClearMarkers_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            multitrack.ClearMarkers();
            multitrackDirty = true;
            Sequencer.SetProject(multitrack);
            HintText.Content = "Alle Projekt-Marker gelöscht.";
            return;
        }
        if (document is null) return;
        document.Markers.Clear();
        Waveform.SetMarkers(document.Markers);
        HintText.Content = "Alle Marker gelöscht.";
    }

    private string? PromptMarkerName(string defaultName) =>
        PromptTextInput(
            UiLocalization.T("Marker setzen", "Add Marker"),
            UiLocalization.T("Marker-Bezeichnung:", "Marker name:"),
            defaultName);

    private void AudioAnalysis_Click(object sender, RoutedEventArgs e)
    {
        AudioAnalysisResult result;
        string title;
        try
        {
            if (MultitrackPanel.Visibility == Visibility.Visible)
            {
                var mix = multitrack.RenderMixdown();
                result = AudioAnalysis.Analyze(mix, 2, multitrack.SampleRate);
                title = $"Audioanalyse – {multitrack.Name} (Mixdown)";
            }
            else if (document is not null)
            {
                var sel = Waveform.GetSelection();
                if (sel is { Length: > 0 } s)
                {
                    var ex = document.Extract(s);
                    result = AudioAnalysis.Analyze(ex.Samples, ex.Channels, ex.SampleRate);
                    title = $"Audioanalyse – {document.DisplayName} (Auswahl)";
                }
                else
                {
                    result = AudioAnalysis.Analyze(document);
                    title = $"Audioanalyse – {document.DisplayName}";
                }
            }
            else
            {
                MessageBox.Show(this, "Bitte zuerst eine Audiodatei oder ein Projekt öffnen.", "Audioanalyse", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Audioanalyse fehlgeschlagen: {ex.Message}", "Audioanalyse", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var report =
            $"Samplerate / Kanäle:   {result.SampleRate} Hz · {ChannelText(result.Channels)} · {result.DurationSeconds:0.###} s\n" +
            $"Peak / True Peak:      {result.PeakDbfs:0.00} dBFS · {result.TruePeakDbtp:0.00} dBTP\n" +
            $"RMS / Int. Loudness:   {result.RmsDbfs:0.00} dBFS · {result.LufsIntegrated:0.00} LUFS\n" +
            $"Crest-Faktor / Clip:   {result.CrestFactorDb:0.00} dB · {result.ClippingSamples} geclippte Samples\n" +
            $"DC-Offset:             {result.DcOffset:0.000000}\n" +
            (result.StereoCorrelation.HasValue
                ? $"Stereo (Bal/M-S/Korr): {result.StereoBalance:0.000} · {result.MidSideRatio:0.000} · {result.StereoCorrelation:0.000}\n"
                : "") +
            $"Spektrum (L / M / H):  {result.LowEnergyRatio:P1} / {result.MidEnergyRatio:P1} / {result.HighEnergyRatio:P1} · Centroid {result.SpectralCentroidHz:0} Hz\n" +
            $"Tempo / Tonart:        {(result.EstimatedBpm.HasValue ? $"{result.EstimatedBpm:0.0} BPM ({result.BpmConfidence:P0})" : "—")} · {result.EstimatedKey ?? "—"} ({result.KeyConfidence:P0})";

        var win = new Window
        {
            Title = title,
            Width = 540,
            Height = 295,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new DockPanel { Margin = new Thickness(14) };
        var ok = new Button { Content = "Schließen", Width = 95, HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true, IsCancel = true, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(ok, Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add(new TextBox
        {
            Text = report,
            IsReadOnly = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            Background = new SolidColorBrush(Color.FromRgb(14, 20, 24)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(1),
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        win.Content = panel;
        win.ShowDialog();
    }

    private void AutoDetectSamples_Click(object sender, RoutedEventArgs e)
    {
        if (document is null || document.FrameCount == 0)
        {
            MessageBox.Show(this, "Bitte zuerst eine Audiodatei in der Wellenform-Ansicht öffnen.", "Sample-Erkennung", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MultitrackPanel.Visibility == Visibility.Visible)
            EditView_Click(this, new RoutedEventArgs());

        var manualHint = MultitrackProject.ReadSampleTempo(document);
        var analysis = LoopAnalyzer.Analyze(document.Samples, document.Channels, document.SampleRate, manualBpm: manualHint);
        var detectedBpm = analysis.Bpm ?? manualHint ?? 120.0;
        var detectedDownbeatMs = analysis.DownbeatFrame * 1000.0 / document.SampleRate;
        var win = new Window
        {
            Title = UiLocalization.T("Samples automatisch erkennen (1 / 2 / 4 / 8 / 16 Takte)", "Auto-Detect Samples (1 / 2 / 4 / 8 / 16 Bars)"),
            Width = 430,
            Height = 330,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock
        {
            Text = UiLocalization.T(
                $"Kategorie: {analysis.Category} · Validierung: {analysis.ValidationStatus}\nTempo-Conf: {analysis.TempoConfidence:P0} · Phase-Conf: {analysis.PhaseConfidence:P0}",
                $"Category: {analysis.Category} · Validation: {analysis.ValidationStatus}\nTempo Conf: {analysis.TempoConfidence:P0} · Phase Conf: {analysis.PhaseConfidence:P0}"),
            Foreground = new SolidColorBrush(Color.FromRgb(165, 214, 167)),
            Margin = new Thickness(0, 0, 0, 8)
        });

        panel.Children.Add(new TextBlock { Text = UiLocalization.T("Taktlänge pro Loop:", "Bar length per loop:"), Margin = new Thickness(0, 0, 0, 4) });
        var barsBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        barsBox.Items.Add(UiLocalization.T("1 Takt", "1 Bar"));
        barsBox.Items.Add(UiLocalization.T("2 Takte", "2 Bars"));
        barsBox.Items.Add(UiLocalization.T("4 Takte", "4 Bars"));
        barsBox.Items.Add(UiLocalization.T("8 Takte", "8 Bars"));
        barsBox.Items.Add(UiLocalization.T("16 Takte", "16 Bars"));
        barsBox.SelectedIndex = 2;
        panel.Children.Add(barsBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.T($"Tempo (BPM, erkannt: {detectedBpm:0.00}):", $"Tempo (BPM, detected: {detectedBpm:0.00}):"), Margin = new Thickness(0, 0, 0, 4) });
        var bpmBox = new TextBox { Text = detectedBpm.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(bpmBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.T($"Downbeat-Offset (ms, erkannt: {detectedDownbeatMs:0.0}):", $"Downbeat offset (ms, detected: {detectedDownbeatMs:0.0}):"), Margin = new Thickness(0, 0, 0, 4) });
        var downbeatBox = new TextBox { Text = detectedDownbeatMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(downbeatBox);

        var exportCb = new CheckBox { Content = UiLocalization.T("Erkannte Loops zusätzlich als WAV-Dateien exportieren", "Also export detected loops as WAV files"), Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 12) };
        panel.Children.Add(exportCb);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.T("Erkennen & Markieren", "Detect & Mark"), Width = 145, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        panel.Children.Add(btns);
        win.Content = panel;
        if (win.ShowDialog() != true) return;

        var bars = barsBox.SelectedIndex switch { 0 => 1, 1 => 2, 2 => 4, 3 => 8, _ => 16 };
        var bpm = double.TryParse(bpmBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedBpm) && parsedBpm is >= 20 and <= 300
            ? parsedBpm
            : detectedBpm;
        long? manualDownbeatFrame = double.TryParse(downbeatBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedDbMs) && parsedDbMs >= 0
            ? Math.Clamp((long)Math.Round(parsedDbMs * document.SampleRate / 1000.0), 0, Math.Max(0, document.FrameCount - 1))
            : null;

        IReadOnlyList<LoopExtractionResult> extractions;
        try
        {
            extractions = LoopAnalyzer.ExtractAndValidateAllLoops(
                document.Samples, document.Channels, document.SampleRate, bars,
                manualBpm: bpm, manualDownbeatFrame: manualDownbeatFrame);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, UiLocalization.T($"Loop-Extraktion fehlgeschlagen: {ex.Message}", $"Loop extraction failed: {ex.Message}"), UiLocalization.T("Sample-Erkennung", "Sample Detection"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        document.Markers.Clear();
        for (var i = 0; i < extractions.Count; i++)
        {
            var ext = extractions[i];
            var barNum = i * bars + 1;
            document.Markers.Add(new ProjectMarker(Guid.NewGuid(), $"L{i + 1} (T{barNum})", ext.DownbeatFrame));
        }
        var lastEndFrame = Math.Min(document.FrameCount, extractions[^1].DownbeatFrame + extractions[^1].ExpectedFrames);
        document.Markers.Add(new ProjectMarker(Guid.NewGuid(), UiLocalization.T("Ende", "End"), lastEndFrame));
        Waveform.SetMarkers(document.Markers);
        Waveform.SetSelection((int)extractions[0].DownbeatFrame, (int)Math.Min(document.FrameCount, extractions[0].DownbeatFrame + extractions[0].ExpectedFrames));

        var validatedCount = extractions.Count(x => x.Validation.Status == LoopValidationStatus.Validated);
        if (validatedCount < extractions.Count)
        {
            var firstIssue = extractions.FirstOrDefault(x => x.Validation.Status != LoopValidationStatus.Validated)?.Validation.Issues.FirstOrDefault() ?? UiLocalization.T("Siehe Validierungsstatus", "See validation status");
            MessageBox.Show(this,
                UiLocalization.T($"{validatedCount} von {extractions.Count} Loops validiert.\nHinweis: {firstIssue}", $"{validatedCount} of {extractions.Count} loops validated.\nNote: {firstIssue}"),
                UiLocalization.T("Loop-Validierung", "Loop Validation"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        if (exportCb.IsChecked == true)
        {
            var preferredDir = !string.IsNullOrWhiteSpace(appSettings.WavesDirectory) ? appSettings.WavesDirectory : appSettings.SamplesDirectory;
            var targetDir = ResolveOrPromptFolder(preferredDir, UiLocalization.T("Zielordner für geschnittene Loops wählen", "Choose destination folder for sliced loops"));
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                var baseName = Path.GetFileNameWithoutExtension(document.DisplayName);
                for (var i = 0; i < extractions.Count; i++)
                {
                    var ext = extractions[i];
                    using var sliceDoc = AudioDocument.FromSamples(ext.StereoSamples, ext.Channels, ext.SampleRate);
                    var outPath = Path.Combine(targetDir, $"{baseName}_{bpm:0.##}bpm_{bars}Takte_L{i + 1:00}_{ext.Validation.Status}.wav");
                    sliceDoc.SaveAsWave(outPath, 24);
                }
            }
        }
        HintText.Content = UiLocalization.T(
            $"{extractions.Count} Loop-Abschnitt(e) ({bars} Takte @ {bpm:0.##} BPM · {validatedCount} Validated) markiert (F2 = nächster Marker).",
            $"{extractions.Count} loop section(s) ({bars} bars @ {bpm:0.##} BPM · {validatedCount} validated) marked (F2 = next marker).");
    }

    private void ProjectMetadata_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = "Projekt-Metadaten",
            Width = 400,
            Height = 285,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var grid = new Grid { Margin = new Thickness(12) };
        for (var i = 0; i < 8; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        TextBox AddField(int r, string label, string val)
        {
            var tb = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
            var box = new TextBox { Text = val, Margin = new Thickness(0, 4, 0, 4) };
            Grid.SetRow(tb, r); Grid.SetColumn(tb, 0);
            Grid.SetRow(box, r); Grid.SetColumn(box, 1);
            grid.Children.Add(tb); grid.Children.Add(box);
            return box;
        }

        var md = multitrack.Metadata;
        var titleBox = AddField(0, "Titel:", md.Title);
        var artistBox = AddField(1, "Künstler:", md.Artist);
        var albumBox = AddField(2, "Album:", md.Album);
        var genreBox = AddField(3, "Genre:", md.Genre);
        var commentBox = AddField(4, "Kommentar:", md.Comment);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = "Speichern", Width = 85, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Abbrechen", Width = 85, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        Grid.SetRow(btns, 5); Grid.SetColumnSpan(btns, 2);
        grid.Children.Add(btns);
        win.Content = grid;
        if (win.ShowDialog() != true) return;

        multitrack.Metadata = new ProjectMetadata(
            titleBox.Text.Trim(), artistBox.Text.Trim(), albumBox.Text.Trim(),
            genreBox.Text.Trim(), commentBox.Text.Trim());
        multitrackDirty = true;
        HintText.Content = "Projekt-Metadaten aktualisiert.";
    }

    private async void BatchConvert_Click(object sender, RoutedEventArgs e)
    {
        var openDlg = new OpenFileDialog
        {
            Title = "Audiodateien für Stapelkonvertierung wählen",
            Multiselect = true,
            Filter = "Audiodateien|*.wav;*.flac;*.ogg;*.opus;*.mp3|Alle Dateien|*.*"
        };
        if (openDlg.ShowDialog(this) != true || openDlg.FileNames.Length == 0) return;

        var targetDir = ResolveOrPromptFolder(appSettings.WavesDirectory, "Zielordner für konvertierte Dateien wählen");
        if (string.IsNullOrWhiteSpace(targetDir)) return;

        var cfgWin = new Window
        {
            Title = $"Stapelkonvertierung ({openDlg.FileNames.Length} Dateien)",
            Width = 360,
            Height = 235,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = "Zielformat:", Margin = new Thickness(0, 0, 0, 4) });
        var fmtBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        fmtBox.Items.Add(".wav");
#if !BETA_PROFILE || COMPRESSED_AUDIO
        fmtBox.Items.Add(".flac");
        fmtBox.Items.Add(".ogg");
        fmtBox.Items.Add(".opus");
        fmtBox.Items.Add(".mp3");
#endif
        fmtBox.SelectedIndex = 0;
        panel.Children.Add(fmtBox);

        panel.Children.Add(new TextBlock { Text = "Samplerate:", Margin = new Thickness(0, 0, 0, 4) });
        var srBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        srBox.Items.Add("Original beibehalten");
        srBox.Items.Add("44100");
        srBox.Items.Add("48000");
        srBox.SelectedIndex = 0;
        panel.Children.Add(srBox);

        var normCb = new CheckBox { Content = "Normalisieren (0.98 Peak)", Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 4) };
        var dcCb = new CheckBox { Content = "DC-Offset entfernen", Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 10) };
        panel.Children.Add(normCb);
        panel.Children.Add(dcCb);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var startBtn = new Button { Content = "Konvertieren", Width = 95, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancelBtn = new Button { Content = "Abbrechen", Width = 85, IsCancel = true };
        startBtn.Click += (_, _) => { cfgWin.DialogResult = true; cfgWin.Close(); };
        btns.Children.Add(startBtn); btns.Children.Add(cancelBtn);
        panel.Children.Add(btns);
        cfgWin.Content = panel;
        if (cfgWin.ShowDialog() != true) return;

        int? targetSr = srBox.SelectedItem is string s && int.TryParse(s, out var parsedSr) ? parsedSr : null;
        var opts = new BatchConvertOptions(targetDir, fmtBox.SelectedItem?.ToString() ?? ".wav", targetSr, 32, normCb.IsChecked == true, dcCb.IsChecked == true);
        HintText.Content = "Stapelkonvertierung läuft...";
        var res = await BatchAudioConverter.ConvertFilesAsync(openDlg.FileNames, opts,
            new Progress<(int Done, int Total, string File)>(p => HintText.Content = $"Konvertiere ({p.Done}/{p.Total}): {p.File}"));
        HintText.Content = $"Stapelkonvertierung abgeschlossen: {res.Succeeded} ok, {res.Failed} Fehler.";
        if (res.Errors.Count > 0)
            MessageBox.Show(this, string.Join("\n", res.Errors.Take(10)), "Stapelkonvertierung – Hinweise", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async void SampleFactory_Click(object sender, RoutedEventArgs e)
    {
        try { await RunSampleFactoryAsync(); }
        catch (OperationCanceledException) { HintText.Content = "Bibliotheksübernahme abgebrochen; lokale Ergebnisse bleiben erhalten."; }
        catch (Exception ex) { HintText.Content = "Sample Factory / Bibliotheksübernahme fehlgeschlagen.";
            AppDialog.ShowWarning(this, ex.Message, "Sample Factory"); }
    }

    private async Task RunSampleFactoryAsync()
    {
        var instruments = Vst3InstrumentCatalog.LoadCache();
        if (instruments.Count == 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.T("Keine VST3-Instrumente im Katalog gefunden. Bitte zuerst unter Werkzeuge → VST3-Instrumente neu scannen.", "No VST3 instruments found in catalog. Please scan VST3 instruments under Tools first."), "Sample Factory");
            return;
        }
        var defaultDir = !string.IsNullOrWhiteSpace(appSettings.SamplesDirectory)
            ? appSettings.SamplesDirectory
            : !string.IsNullOrWhiteSpace(appSettings.WavesDirectory)
                ? appSettings.WavesDirectory
                : appSettings.SampleLibrary?.LocalPath ?? "";

        var win = new Window
        {
            Title = UiLocalization.T("Sample Factory (Batch-Generator)", "Sample Factory (Batch Generator)"),
            Width = 440,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = UiLocalization.T("VST3-Instrument:", "VST3 Instrument:"), Margin = new Thickness(0, 0, 0, 4) });
        var instBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var inst in instruments) instBox.Items.Add(inst.Name);
        instBox.SelectedIndex = 0;
        panel.Children.Add(instBox);

        panel.Children.Add(new TextBlock { Text = "BPM:", Margin = new Thickness(0, 0, 0, 4) });
        var bpmBox = new TextBox { Text = multitrack.Bpm.ToString("0", System.Globalization.CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(bpmBox);

        panel.Children.Add(new TextBlock { Text = UiLocalization.T("Zielordner:", "Output Folder:"), Margin = new Thickness(0, 0, 0, 4) });
        var dirRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var dirBrowse = new Button { Content = UiLocalization.T("Ordner wählen…", "Choose Folder…"), MinWidth = 110, Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(dirBrowse, Dock.Right);
        dirRow.Children.Add(dirBrowse);
        var dirBox = new TextBox { Text = defaultDir };
        dirRow.Children.Add(dirBox);
        dirBrowse.Click += (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = UiLocalization.T("Zielordner für Sample Factory wählen", "Choose destination folder for Sample Factory") };
            if (Directory.Exists(dirBox.Text.Trim())) dlg.InitialDirectory = dirBox.Text.Trim();
            if (dlg.ShowDialog(win) == true) dirBox.Text = dlg.FolderName;
        };
        panel.Children.Add(dirRow);

        var libraryBox = new CheckBox { Content = UiLocalization.T("Ergebnisse in konfigurierte Samplebibliothek übernehmen", "Add results to configured Sample Library"),
            IsEnabled = appSettings.SampleLibrary?.Enabled == true, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(libraryBox);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = UiLocalization.T("Generieren", "Generate"), Width = 95, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        panel.Children.Add(btns);
        win.Content = panel;
        if (win.ShowDialog() != true) return;

        var targetDir = dirBox.Text.Trim();
        if (libraryBox.IsChecked != true)
        {
            if (string.IsNullOrWhiteSpace(targetDir))
            {
                targetDir = ResolveOrPromptFolder(null, UiLocalization.T("Zielordner für Sample Factory wählen", "Choose destination folder for Sample Factory")) ?? "";
                if (string.IsNullOrWhiteSpace(targetDir)) return;
            }
            Directory.CreateDirectory(targetDir);
        }

        var selectedInst = instruments[Math.Max(0, instBox.SelectedIndex)];
        var bpm = double.TryParse(bpmBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b) ? Math.Clamp(b, 30, 300) : 120;
        var jobs = new[]
        {
            new SampleFactoryJob("bass", selectedInst.Name, $"{selectedInst.Name}_Bassline.wav", "Bass", "Electronic", bpm, "Am", InstrumentPattern.Bassline120Bpm),
            new SampleFactoryJob("chords", selectedInst.Name, $"{selectedInst.Name}_Chords.wav", "Chords", "Pop", bpm, "C", InstrumentPattern.ChordProgressionPop),
            new SampleFactoryJob("chord_c", selectedInst.Name, $"{selectedInst.Name}_ChordC.wav", "Pad", "Studio", bpm, "C", InstrumentPattern.ChordCMajor)
        };
        var generationDir = libraryBox.IsChecked == true
            ? SampleLibrary.SafePath(new SampleLibrary(appSettings.SampleLibrary ?? new()).LocalRoot, "Generated/" + Guid.NewGuid().ToString("N"))
            : targetDir;
        HintText.Content = "Sample Factory rendert...";
        var entries = await SampleFactory.ExecuteBatchAsync(generationDir, jobs, overwrite: false, sampleRate: multitrack.SampleRate,
            progress: new Progress<SampleFactoryProgress>(p => HintText.Content = $"Sample Factory ({p.Completed}/{p.Total}): {p.CurrentFile}"));
        HintText.Content = UiLocalization.T(
            $"Sample Factory abgeschlossen: {entries.Count} Datei(en) in {generationDir}",
            $"Sample Factory finished: {entries.Count} file(s) in {generationDir}");
        if (libraryBox.IsChecked == true)
        {
            var results = new List<string>();
            foreach (var entry in entries) results.Add(await SaveToLibraryAsync(Path.Combine(generationDir, entry.RelativePath), entry));
            HintText.Content = string.Join("; ", results);
        }
    }

    private string? ResolveOrPromptFolder(string? configuredDir, string promptTitle)
    {
        if (!string.IsNullOrWhiteSpace(configuredDir))
        {
            Directory.CreateDirectory(configuredDir);
            return configuredDir;
        }
        var dlg = new OpenFolderDialog { Title = promptTitle };
        return dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName) ? dlg.FolderName : null;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(clean) ? UiLocalization.T("Unbenannt", "Untitled") : clean;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = UiLocalization.T("Einstellungen (Standardordner)", "Settings"),
            Width = 640,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = UiTheme.Brush("Surface"),
            Foreground = UiTheme.Brush("Text")
        };
        var grid = new Grid { Margin = new Thickness(14) };
        for (var i = 0; i < 9; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBox AddDirRow(int r, string label, string current)
        {
            var tb = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 8, 6) };
            var box = new TextBox { Text = current, Margin = new Thickness(0, 6, 8, 6) };
            var btn = new Button { Content = UiLocalization.T("Durchsuchen...", "Browse..."), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 6, 0, 6) };
            btn.Click += (_, _) =>
            {
                var dlg = new OpenFolderDialog { Title = label.TrimEnd(':') };
                if (Directory.Exists(box.Text)) dlg.InitialDirectory = box.Text;
                if (dlg.ShowDialog(win) == true) box.Text = dlg.FolderName;
            };
            Grid.SetRow(tb, r); Grid.SetColumn(tb, 0);
            Grid.SetRow(box, r); Grid.SetColumn(box, 1);
            Grid.SetRow(btn, r); Grid.SetColumn(btn, 2);
            grid.Children.Add(tb); grid.Children.Add(box); grid.Children.Add(btn);
            return box;
        }

        var projBox = AddDirRow(0, UiLocalization.T("Ordner für Projekte:", "Projects folder:"), appSettings.ProjectsDirectory);
        var sampBox = AddDirRow(1, UiLocalization.T("Ordner für Samplequellen:", "Samples folder:"), appSettings.SamplesDirectory);
        var waveBox = AddDirRow(2, UiLocalization.T("Ordner für Wave-Dateien:", "Wave files folder:"), appSettings.WavesDirectory);
        var cleanFiles = new CheckBox { Content = UiLocalization.T("Nicht verwendete Projektdateien automatisch aus der Dateiliste ausblenden", "Automatically hide unused project files from the file list"), IsChecked = appSettings.HideUnusedProjectFiles, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(cleanFiles, 4); Grid.SetColumnSpan(cleanFiles, 3); grid.Children.Add(cleanFiles);
        var blockCheck = new CheckBox { Content = UiLocalization.T("Mehrspur: Blockwiedergabe (experimentell, vorbereitetes Audio)", "Multitrack: Block playback (experimental, pre-rendered audio)"), IsChecked = useExperimentalBlockPlayback, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(blockCheck, 5); Grid.SetColumnSpan(blockCheck, 3); grid.Children.Add(blockCheck);
        var bufferLabel = new TextBlock { Text = UiLocalization.T("Wiedergabepuffer:", "Playback buffer:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 8, 0) };
        var bufferCombo = new ComboBox { Margin = new Thickness(0, 8, 8, 0), Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("4 Blöcke", "4 blocks"), Tag = 4 });
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("8 Blöcke (Standard)", "8 blocks (Default)"), Tag = 8 });
        bufferCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("16 Blöcke", "16 blocks"), Tag = 16 });
        bufferCombo.SelectedItem = bufferCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag is int val && val == blockBufferBlocks) ?? bufferCombo.Items[1];
        Grid.SetRow(bufferLabel, 6); Grid.SetColumn(bufferLabel, 0);
        Grid.SetRow(bufferCombo, 6); Grid.SetColumn(bufferCombo, 1); Grid.SetColumnSpan(bufferCombo, 2);
        grid.Children.Add(bufferLabel); grid.Children.Add(bufferCombo);

        var langLabel = new TextBlock { Text = UiLocalization.T("Sprache / Language:", "Language / Sprache:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 8, 0) };
        var langCombo = new ComboBox { Margin = new Thickness(0, 8, 8, 0), Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
        langCombo.Items.Add(new ComboBoxItem { Content = "Deutsch", Tag = "de" });
        langCombo.Items.Add(new ComboBoxItem { Content = "English", Tag = "en" });
        langCombo.SelectedIndex = UiLocalization.IsEnglish ? 1 : 0;
        Grid.SetRow(langLabel, 7); Grid.SetColumn(langLabel, 0);
        Grid.SetRow(langCombo, 7); Grid.SetColumn(langCombo, 1); Grid.SetColumnSpan(langCombo, 2);
        grid.Children.Add(langLabel); grid.Children.Add(langCombo);

        string? scanRequest = null;
        var scans = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var scanEffects = new Button { Content = UiLocalization.T("VST3-Effekte scannen…", "Scan VST3 Effects…"), Margin = new Thickness(0, 0, 8, 0) };
        var scanInstruments = new Button { Content = UiLocalization.T("VST3-Instrumente scannen…", "Scan VST3 Instruments…") };
        scanEffects.Click += (_, _) => { scanRequest = "effects"; win.DialogResult = true; };
        scanInstruments.Click += (_, _) => { scanRequest = "instruments"; win.DialogResult = true; };
        scans.Children.Add(scanEffects); scans.Children.Add(scanInstruments);
        Grid.SetRow(scans, 3); Grid.SetColumnSpan(scans, 3); grid.Children.Add(scans);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var ok = new Button { Content = UiLocalization.T("Speichern", "Save"), Width = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 85, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(ok); btns.Children.Add(cancel);
        Grid.SetRow(btns, 8); Grid.SetColumnSpan(btns, 3);
        grid.Children.Add(btns);
        win.Content = grid;
        if (win.ShowDialog() != true) return;

        var newBlockMode = blockCheck.IsChecked == true;
        var newBuffer = (bufferCombo.SelectedItem as ComboBoxItem)?.Tag as int? ?? 8;
        var selectedLang = (langCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "de";
        if (newBlockMode != useExperimentalBlockPlayback || newBuffer != blockBufferBlocks) StopPlayback();
        useExperimentalBlockPlayback = newBlockMode;
        blockBufferBlocks = newBuffer;
        appSettings.HideUnusedProjectFiles = cleanFiles.IsChecked == true;
        appSettings.ProjectsDirectory = projBox.Text.Trim();
        appSettings.SamplesDirectory = sampBox.Text.Trim();
        appSettings.WavesDirectory = waveBox.Text.Trim();
        if (!string.Equals(UiLocalization.CurrentLanguage, selectedLang, StringComparison.OrdinalIgnoreCase))
            SetUiLanguage(selectedLang);
        else
            appSettings.Save();
        RefreshFileList(); RefreshDocumentTabs(); RefreshProjectsList();
        HintText.Content = UiLocalization.T("Einstellungen (Standardordner) gespeichert.", "Settings saved.");
        if (scanRequest == "effects") ScanVst_Click(this, new RoutedEventArgs());
        else if (scanRequest == "instruments") ScanVsti_Click(this, new RoutedEventArgs());
    }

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
            UiLocalization.T("Stille einfügen", "Insert Silence"),
            UiLocalization.T("Dauer in Sekunden (z. B. 1.5):", "Duration in seconds (e.g. 1.5):"),
            "1.0");
        if (input is null) return;
        if (!double.TryParse(input.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) || seconds <= 0 || seconds > 600)
        {
            AppDialog.ShowWarning(this, UiLocalization.T("Bitte eine gültige Dauer zwischen 0 und 600 Sekunden angeben.", "Please enter a valid duration between 0 and 600 seconds."), UiLocalization.T("Stille einfügen", "Insert Silence"));
            return;
        }
        StopPlayback();
        var cursor = Waveform.CursorSample;
        document.InsertSilence(cursor, seconds);
        RefreshAfterEdit(cursor);
        HintText.Content = $"{seconds:0.###} s Stille eingefügt.";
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
        var cancel = new Button { Content = UiLocalization.T("Abbrechen", "Cancel"), Width = 85, IsCancel = true };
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
            AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst eine Audiodatei öffnen.", "Please open an audio file first."));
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
            HintText.Content = $"{NativeEffects.DisplayName(kind)} angewendet.";
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Der Effekt konnte nicht angewendet werden.\n\n{exception.Message}", $"The effect could not be applied.\n\n{exception.Message}"));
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
            HintText.Content = $"Vorschau: {NativeEffects.DisplayName(kind)}";
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.T($"Die Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", $"Preview could not be started.\n\n{exception.Message}"));
        }
    }

    private void ScanVst_Click(object sender, RoutedEventArgs e) => ScanVstEffects();

    private void ScanVstEffects()
    {
        if (isScanningVst) return;
        isScanningVst = true;
        HintText.Content = "VST3-Scan-Dialog wird geöffnet …";
        try
        {
            var dialog = new VstScanDialog(this, ScanTarget.Effects);
            if (dialog.ShowDialog() != true) { isScanningVst = false; return; }
            if (dialog.Result is { Count: > 0 } plugins)
            {
                var effects = plugins.OfType<Vst3EffectDescriptor>().ToList();
                vstEffects = effects;
                ReplaceItemsSource(VstEffectsList, effects);
                // Übernommene Plugins in die Liste aufnehmen (Cache wurde bereits im Dialog aktualisiert).
                var merged = Vst3EffectCatalog.LoadCache();
                if (merged.Count > effects.Count)
                {
                    vstEffects = merged;
                    ReplaceItemsSource(VstEffectsList, merged);
                }
                HintText.Content = $"{vstEffects.Count} VST3-Effekte verfügbar. Doppelklick auf ein Plugin wendet es auf die geöffnete Audiodatei an.";
            }
            else
            {
                HintText.Content = "Keine VST3-Effekte gefunden.";
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Der VST3-Scan ist fehlgeschlagen.\n\n{exception.Message}", $"VST3 scan failed.\n\n{exception.Message}"));
            HintText.Content = "VST3-Scan fehlgeschlagen.";
        }
        finally { isScanningVst = false; RefreshBrowserFilter(); }
    }

    private void ScanVsti_Click(object sender, RoutedEventArgs e) => ScanVstInstruments();

    private void ScanVstInstruments()
    {
        if (isScanningVsti) return;
        isScanningVsti = true;
        HintText.Content = "VST3-Instrumente Scan-Dialog wird geöffnet …";
        try
        {
            var dialog = new VstScanDialog(this, ScanTarget.Instruments);
            if (dialog.ShowDialog() != true) { isScanningVsti = false; return; }
            if (dialog.Result is { Count: > 0 } plugins)
            {
                var instruments = plugins.OfType<Vst3InstrumentDescriptor>().ToList();
                vstInstruments = instruments;
                ReplaceItemsSource(VstInstrumentsList, instruments);
                var merged = Vst3InstrumentCatalog.LoadCache();
                if (merged.Count > 0)
                {
                    vstInstruments = merged;
                    ReplaceItemsSource(VstInstrumentsList, merged);
                }
                InstrumentCategory.IsExpanded = true;
                SetBrowserVisible(true);
                if (vstInstruments.Count > 0)
                    VstInstrumentsList.SelectedIndex = 0;
                HintText.Content = $"{vstInstruments.Count} VST3-Instrumente verfügbar. Doppelklick oder 'Öffnen' startet das Plugin.";
            }
            else
            {
                HintText.Content = "Keine VST3-Instrumente ausgewählt.";
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Der VST3-Instrumenten-Scan ist fehlgeschlagen.\n\n{exception.Message}", $"VST3 instruments scan failed.\n\n{exception.Message}"));
            HintText.Content = "VST3-Instrumenten-Scan fehlgeschlagen.";
        }
        finally { isScanningVsti = false; RefreshBrowserFilter(); }
    }

    private void OpenVsti_Click(object sender, RoutedEventArgs e)
    {
        if (VstInstrumentsList.SelectedItem is Vst3InstrumentDescriptor descriptor)
        {
            OpenVstInstrument(descriptor);
        }
        else
            AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst ein Instrument aus der Liste auswählen.", "Please select an instrument from the list first."));
    }

    private void RemoveVsti_Click(object sender, RoutedEventArgs e)
    {
        if (VstInstrumentsList.SelectedItem is not Vst3InstrumentDescriptor descriptor)
        {
            AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst ein Instrument aus der Liste auswählen.", "Please select an instrument from the list first."));
            return;
        }
        var removedIndex = VstInstrumentsList.SelectedIndex;
        var updated = vstInstruments.Where(item => !ReferenceEquals(item, descriptor)).ToList();
        vstInstruments = updated;
        Vst3InstrumentCatalog.SaveCache(updated);
        if (updated.Count > 0)
        {
            ReplaceItemsSource(VstInstrumentsList, updated);
            VstInstrumentsList.SelectedIndex = Math.Clamp(removedIndex, 0, updated.Count - 1);
        }
        else
        {
            ReplaceItemsSource(VstInstrumentsList, new[] { new ListBoxItem { Content = "Noch nicht gescannt", Foreground = (Brush)FindResource("Muted") } });
        }
        HintText.Content = $"'{descriptor.DisplayName}' aus der Instrumentenliste entfernt.";
    }

    private void VstInstrumentsList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (VstInstrumentsList.SelectedItem is not Vst3InstrumentDescriptor descriptor) return;
        if (MultitrackPanel.Visibility == Visibility.Visible) { _ = HandleInstrumentDropAsync(descriptor, null); return; }
        OpenVstInstrument(descriptor);
    }

    private void OpenVstInstrument(Vst3InstrumentDescriptor descriptor)
    {
        deferredTrackActivation.Cancel();
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = "Bitte die Liveaufnahme zuerst abschließen."; return; }
        using var editorSession = TryBeginInstrumentEditor();
        if (editorSession is null) return;
        var sampleRate = document?.SampleRate ?? 44100;
        VstPluginDialog dialog;
        try
        {
            dialog = new VstPluginDialog(this, descriptor, sampleRate, multitrack.Bpm);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, BuildFullErrorText($"Das VST3-Instrument '{descriptor.Name}' konnte nicht geladen werden.", ex), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            HintText.Content = "VST3-Instrument konnte nicht geladen werden.";
            return;
        }

        if (dialog.LoadErrorText != null)
        {
            dialog.ShowDialog();
            HintText.Content = "VST3-Instrument konnte nicht geladen werden (Details siehe Dialog).";
            return;
        }

        ConnectInteractivePreview(dialog);
        dialog.LivePreviewRequested += (livePlugin, pattern, customText, bpm) =>
        {
            if (livePlugin is null) StopPreview();
            else StartLiveVstInstrumentPreview(livePlugin, pattern, customText, sampleRate, bpm);
        };
        dialog.LiveSamplesPreviewRequested += (samples, sr) => StartLiveAudioBufferPreview(samples, sr);

        dialog.LiveVolumeChanged += vol =>
        {
            if (activeInstrumentPreviewProvider != null)
                activeInstrumentPreviewProvider.Volume = vol;
        };

        try
        {
            HintText.Content = $"VST3-Instrument '{descriptor.DisplayName}' geöffnet.";
            if (dialog.ShowDialog() != true) return;
            StopPreview();
            if (dialog.RenderedAudio != null)
            {
                if (dialog.InsertIntoMultitrack)
                {
                    var newTrack = multitrack.AddEmptyTrack();
                    newTrack.Name = $"{descriptor.Name} ({dialog.SelectedPatternName})";
                    newTrack.Instrument = descriptor;
                    newTrack.InstrumentState = dialog.ResultState;
                    newTrack.InstrumentPattern = dialog.SelectedPattern;
                    newTrack.InstrumentCustomNotes = dialog.SelectedCustomNotes;
                    newTrack.InstrumentBpm = dialog.CurrentBpm;
                    multitrack.PutClipOnBeat(newTrack, dialog.RenderedAudio, 0);
                    RefreshMultitrack();
                    multitrackDirty = true;
                    MultitrackView_Click(this, new RoutedEventArgs());
                    Sequencer.ZoomToFit();
                    HintText.Content = $"'{descriptor.DisplayName}' als neue Spur in Multitrack View eingefügt.";
                    try { PlayMultitrack_Click(this, new RoutedEventArgs()); } catch { }
                }
                else
                {
                    openDocuments.Add(dialog.RenderedAudio);
                    ActivateDocument(dialog.RenderedAudio);
                    EditView_Click(this, new RoutedEventArgs());
                    HintText.Content = $"VST3-Instrument '{descriptor.DisplayName}' als Audiodatei gerendert und in Edit View geöffnet.";
                    try { StartPlayback(0, dialog.RenderedAudio.FrameCount, dialog.RenderedAudio); } catch { }
                }
            }
            else
            {
                HintText.Content = $"VST3-Instrument '{descriptor.DisplayName}' konfiguriert.";
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, BuildFullErrorText("Fehler beim Öffnen des VST3-Instruments.", exception), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            StopPreview();
        }
    }

    private void OpenOrEditTrackInstrument(MultitrackTrack track, Vst3InstrumentDescriptor? overrideDescriptor = null)
    {
        deferredTrackActivation.Cancel();
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = "Bitte die Liveaufnahme zuerst abschließen."; return; }
        var descriptor = overrideDescriptor ?? track.Instrument;
        if (descriptor is null)
        {
            // Versuche anhand des Spur- oder Dateinamens ein bereits geladenes Instrument zu ermitteln
            descriptor = vstInstruments.FirstOrDefault(i =>
                track.Name.Contains(i.Name, StringComparison.OrdinalIgnoreCase) ||
                (track.Source?.DisplayName?.Contains(i.Name, StringComparison.OrdinalIgnoreCase) ?? false) ||
                track.Clips.Any(c => c.Source.DisplayName.Contains(i.Name, StringComparison.OrdinalIgnoreCase)));
        }

        if (descriptor is null)
        {
            if (vstInstruments.Count == 0)
            {
                MessageBox.Show(this, "Keine VST3-Instrumente verfügbar. Bitte zuerst über 'VSTi scannen' nach Instrumenten suchen.", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (VstInstrumentsList.SelectedItem is Vst3InstrumentDescriptor selected)
            {
                descriptor = selected;
            }
            else
            {
                MessageBox.Show(this,
                    $"Der Spur „{track.Name}“ ist kein VST3-Instrument zugeordnet (oder das gespeicherte Instrument ist nicht mehr im VSTi-Katalog).\n\nBitte wähle links im Tab „Instrumente“ das gewünschte VSTi aus und ziehe es auf die Spur oder klicke erneut auf „VSTi“.",
                    "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }

        using var editorSession = TryBeginInstrumentEditor();
        if (editorSession is null) return;
        var sampleRate = track.ProjectSampleRate > 0 ? track.ProjectSampleRate : (document?.SampleRate ?? 44100);
        VstPluginDialog dialog;
        try
        {
            dialog = new VstPluginDialog(this, descriptor, sampleRate, multitrack.Bpm,
                existingState: track.InstrumentState,
                initialPattern: track.InstrumentPattern,
                initialCustomNotes: track.InstrumentCustomNotes,
                initialBpm: track.InstrumentBpm ?? multitrack.Bpm,
                isEditingTrack: true,
                preferredMidiDevice: SelectedLiveMidiInput);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, BuildFullErrorText($"Das VST3-Instrument '{descriptor.Name}' konnte nicht geöffnet werden.", ex), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (dialog.LoadErrorText != null)
        {
            dialog.ShowDialog();
            return;
        }

        ConnectInteractivePreview(dialog);
        dialog.LivePreviewRequested += (livePlugin, pattern, customText, bpm) =>
        {
            if (livePlugin is null) StopPreview();
            else StartLiveVstInstrumentPreview(livePlugin, pattern, customText, sampleRate, bpm);
        };
        dialog.LiveSamplesPreviewRequested += (samples, sr) => StartLiveAudioBufferPreview(samples, sr);

        dialog.LiveVolumeChanged += vol =>
        {
            if (activeInstrumentPreviewProvider != null)
                activeInstrumentPreviewProvider.Volume = vol;
        };

        try
        {
            HintText.Content = $"VST3-Instrument '{descriptor.DisplayName}' für Spur '{track.Name}' geöffnet.";
            if (dialog.ShowDialog() != true)
            {
                if (dialog.ResultState is { Length: > 0 } chosenState)
                {
                    track.Instrument = descriptor;
                    track.MissingInstrument = null;
                    track.InstrumentState = chosenState;
                    multitrackDirty = true;
                    RefreshMultitrack();
                }
                return;
            }
            StopPreview();
            if (dialog.RenderedAudio != null)
            {
                if (dialog.UpdateExistingTrack && track.Clips.Count > 0)
                {
                    var choice = MessageBox.Show(this,
                        "Neue Instrumentenfassung übernehmen?\n\nJa: Neue Spurversion anlegen; bisherige Spur mit allen Schnitten stumm behalten.\nNein: Bisherige Audiobearbeitung ausdrücklich verwerfen und durch eine neue Fassung ersetzen.\nAbbrechen: Bisherige Fassung unverändert lassen.",
                        "Instrument neu rendern – Audiobearbeitung schützen", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                    if (choice == MessageBoxResult.Cancel) return;
                    track = InstrumentAudioVersions.Apply(multitrack, track, dialog.RenderedAudio, choice == MessageBoxResult.Yes);
                    selectedTrack = track;
                }
                else if (!dialog.UpdateExistingTrack && track.Clips.Count > 0)
                {
                    if (!dialog.InsertIntoMultitrack) return;
                    track = multitrack.AddEmptyTrack();
                    track.Name = $"{descriptor.Name} ({dialog.SelectedPatternName})";
                }
                track.Instrument = descriptor;
                track.MissingInstrument = null;
                track.InstrumentState = dialog.ResultState;
                track.InstrumentPattern = dialog.SelectedPattern;
                track.InstrumentCustomNotes = dialog.SelectedCustomNotes;
                track.InstrumentBpm = dialog.CurrentBpm;
                if (string.IsNullOrWhiteSpace(track.Name) || track.Name.StartsWith("Spur ", StringComparison.OrdinalIgnoreCase))
                    track.Name = $"{descriptor.Name} ({dialog.SelectedPatternName})";

                if (dialog.UpdateExistingTrack || track.Clips.Count == 0)
                {
                    if (track.Clips.Count == 0) track.ReplaceClip(dialog.RenderedAudio, 0);
                    RefreshMultitrack();
                    selectedTrack = track;
                    Sequencer.SelectTrack(track);
                    multitrackDirty = true;
                    HintText.Content = $"Spur '{track.Name}' erfolgreich aktualisiert.";
                }
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, BuildFullErrorText("Fehler beim Bearbeiten des VST3-Instruments.", exception), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            StopPreview();
            selectedTrack = track;
            SelectLiveMidiInput(dialog.SelectedMidiInput);
        }
    }

    private readonly InstrumentEditorLifetime instrumentEditorLifetime = new();
    private IDisposable? TryBeginInstrumentEditor()
    {
        if (instrumentEditorLifetime.IsOpen) return null;
        try
        {
            return instrumentEditorLifetime.Open(() =>
            {
                deferredTrackActivation.Cancel();
                // Stop/join audio before native state capture, disposal and construction
                // of the dialog instance. ConnectInteractivePreview was too late.
                if (isPlaying || preparingMultitrack) StopPlayback();
                else StopPreview();
                if (liveTrackPreview is { } preview && liveTrackTarget is { } target)
                {
                    var state = preview.WithRenderGate(() => liveTrackPlugin?.SaveState() ?? liveTrackMultiOut?.SaveState());
                    if (state is { Length: > 0 } && (target.InstrumentState is null || !state.AsSpan().SequenceEqual(target.InstrumentState)))
                    {
                        target.InstrumentState = state;
                        multitrackDirty = true;
                    }
                }
                DisposeLiveTrackInstrument();
            }, () =>
            {
                if (MultitrackPanel.Visibility == Visibility.Visible && !isPlaying && !preparingMultitrack)
                    ArmLiveTrackInstrument();
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, BuildFullErrorText("Die Live-Instanz konnte vor dem Öffnen des Instruments nicht sicher freigegeben werden.", ex),
                "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
    }

    private readonly DeferredTrackActivation deferredTrackActivation = new();
    private Vst3Plugin? liveTrackPlugin;
    private Vst3MultiOutRenderer.MultiOutSession? liveTrackMultiOut;
    private InteractiveVstPreview? liveTrackPreview;
    private MultitrackTrack? liveTrackTarget;
    private bool isMidiTrackRecording;
    private long midiRecordStartFrame;
    private MultitrackTrack? midiRecordTrack;
    private LiveInstrumentTake? midiAudioTake;
    private bool midiFinalizing;
    private bool suppressLiveMidiCombo;

    private void RefreshLiveMidiDevices()
    {
        if (LiveMidiCombo is null) return;
        suppressLiveMidiCombo = true;
        try
        {
            LiveMidiCombo.Items.Clear();
            for (var i = 0; i < NAudio.Midi.MidiIn.NumberOfDevices; i++)
                LiveMidiCombo.Items.Add(new ComboBoxItem { Content = NAudio.Midi.MidiIn.DeviceInfo(i).ProductName, Tag = i });
            LiveMidiCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("MIDI Aus", "MIDI Off") });
            // Merely opening/editing a project must not open the first MIDI input
            // and start an arbitrary selected plugin without an operator choice.
            LiveMidiCombo.SelectedIndex = LiveMidiCombo.Items.Count - 1;
        }
        catch { }
        finally { suppressLiveMidiCombo = false; }
    }

    private void LiveMidiCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressLiveMidiCombo) return;
        var device = (LiveMidiCombo.SelectedItem as ComboBoxItem)?.Tag as int?;
        if (liveTrackPreview is not null)
        {
            try { liveTrackPreview.SetInput(device); } catch { }
            if (!device.HasValue) DisposeLiveTrackInstrument();
            else if (!isPlaying && !preparingMultitrack) StartStandaloneLiveTrackPreview();
        }
        else if (!isPlaying && !preparingMultitrack)
        {
            ArmLiveTrackInstrument();
        }
    }

    private void StartStandaloneLiveTrackPreview()
    {
        if (liveTrackPreview is null || isPlaying || previewPlayer is not null) return;
        try
        {
            previewPlayer = CreatePlayer(maxBufferMilliseconds: 10, preferEventSync: true);
            previewPlayer.Init((IWaveProvider)liveTrackPreview);
            previewPlayer.Play();
        }
        catch { StopPreview(); }
    }

    private void DisposeLiveTrackInstrument()
    {
        deferredTrackActivation.Cancel();
        if (isMidiTrackRecording || midiFinalizing) return;
        isMidiTrackRecording = false;
        Sequencer.SetRecordingTrack(null);
        midiRecordTrack = null;
        multitrackMixer?.SetLiveOverlay(null);
        if (previewPlayer is not null && liveTrackPreview is not null)
            StopPreview();
        try { liveTrackPreview?.Dispose(); } catch { }
        liveTrackPreview = null;
        try { liveTrackPlugin?.Dispose(); } catch { }
        liveTrackPlugin = null;
        try { liveTrackMultiOut?.Dispose(); } catch { }
        liveTrackMultiOut = null;
        liveTrackTarget = null;
    }

    private void ArmLiveTrackInstrument()
    {
        deferredTrackActivation.Cancel();
        if (instrumentEditorLifetime.IsOpen) return;
        if (MultitrackPanel.Visibility != Visibility.Visible || selectedTrack?.Instrument is not { } desc)
        {
            DisposeLiveTrackInstrument();
            return;
        }
        var device = (LiveMidiCombo?.SelectedItem as ComboBoxItem)?.Tag as int?;
        if (!device.HasValue)
        {
            DisposeLiveTrackInstrument();
            return;
        }
        if (ReferenceEquals(liveTrackTarget, selectedTrack) && liveTrackPreview is not null)
        {
            try { liveTrackPreview.SetInput(device); } catch { }
            StartStandaloneLiveTrackPreview();
            return;
        }
        DisposeLiveTrackInstrument();
        try
        {
            var rate = multitrack.SampleRate > 0 ? multitrack.SampleRate : 44100;
            IMidiInstrument instrument;
            if (VstInstrumentHosting.RequiresRealtimeBusHost(desc) ||
                Vst3MultiOutRenderer.Inspect(desc.Path, desc.ClassInfo.ClassId).AudioOutputBuses > 1)
            {
                liveTrackMultiOut = Vst3MultiOutRenderer.OpenSession(desc.Path, desc.ClassInfo.ClassId);
                if (selectedTrack.InstrumentState is { Length: > 0 } st) liveTrackMultiOut.LoadState(st);
                instrument = liveTrackMultiOut.CreateLiveInstrument(rate, multitrack.Bpm);
            }
            else
            {
                var liveModule = Vst3ModulePool.GetOrLoad(desc.Path);
                var classInfo = Vst3EffectCatalog.ResolveClassInfo(liveModule, desc.ClassInfo.ClassId);
                liveTrackPlugin = liveModule.CreatePlugin(classInfo, rate, 512);
                if (selectedTrack.InstrumentState is { Length: > 0 } st) liveTrackPlugin.LoadState(st);
                instrument = new Vst3MidiInstrument(liveTrackPlugin);
            }
            liveTrackPreview = new InteractiveVstPreview(instrument, Dispatcher)
            { MonitorTrack = selectedTrack, MonitorProject = multitrack };
            liveTrackPreview.SetInput(device);
            liveTrackTarget = selectedTrack;
            StartStandaloneLiveTrackPreview();
            HintText.Content = $"Spur '{selectedTrack.Name}' spielbereit über MIDI-Keyboard (● nimmt zum Projekt auf).";
        }
        catch (Exception ex)
        {
            DisposeLiveTrackInstrument();
            HintText.Content = $"Live-VSTi für Spur nicht bereit: {ex.Message}";
        }
    }

    private async Task FinishMidiTrackRecordingAsync()
    {
        if (midiFinalizing) return;
        midiFinalizing = true;
        isMidiTrackRecording = false;
        Sequencer.SetRecordingTrack(null);
        LiveMidiCombo.IsEnabled = true;
        RecordButton.Content = "●";
        RecordButton.ToolTip = "Aufnahme starten/stoppen (Strg+R)";
        var target = midiRecordTrack ?? selectedTrack;
        midiRecordTrack = null;
        var take = liveTrackPreview?.DetachAudioRecording() ?? midiAudioTake;
        midiAudioTake = null;
        var notes = liveTrackPreview?.StopMidiRecording() ?? Array.Empty<MidiNoteEvent>();
        AudioDocument? recorded = null;
        try
        {
            if (take is null || target is null) return;
            var project = multitrack;
            recorded = await take.CompleteAsync($"{target.Name} (Live-MIDI).wav");
            if (recorded is null)
            { HintText.Content = "Liveaufnahme leer – keine Audiodaten übernommen."; return; }
            if (!ReferenceEquals(project, multitrack) || !project.Tracks.Contains(target))
                throw new InvalidOperationException("Das Aufnahmeziel ist nicht mehr geöffnet. Audio gesichert unter: " + take.Path);
            var state = liveTrackPreview?.WithRenderGate(() => liveTrackPlugin?.SaveState() ?? liveTrackMultiOut?.SaveState());
            var allNotes = new List<MidiNoteEvent>();
            if (!string.IsNullOrWhiteSpace(target.InstrumentCustomNotes))
            {
                allNotes.AddRange(Vst3OfflineRenderer.ParseCustomNotes(target.InstrumentCustomNotes, target.InstrumentBpm ?? project.Bpm, out _));
            }
            var offset = midiRecordStartFrame / (double)multitrack.SampleRate;
            allNotes.AddRange(notes.Select(note => note with { StartSeconds = note.StartSeconds + offset }));
            projectWorkspace.ExecuteProject(new("record_instrument_take", TargetId: target.Id, Payload:
                new ProjectWorkspace.InstrumentTakePayload(recorded, midiRecordStartFrame,
                    System.Text.Json.JsonSerializer.Serialize(allNotes.OrderBy(note => note.StartSeconds)), state)));
            openDocuments.Add(recorded);
            var committed = recorded;
            recorded = null;
            RefreshMultitrack();
            Sequencer.SelectTrack(target, target.Clips.Last(c => ReferenceEquals(c.Source, committed)));
            RefreshFileList(); RefreshDocumentTabs();
            HintText.Content = $"Liveaudio und {notes.Count} MIDI-Noten auf '{target.Name}' übernommen. Kein erneutes Rendern.";
        }
        catch (Exception ex)
        {
            // A completed take remains a standalone document if adoption fails; never lose a performance.
            if (recorded is not null) { openDocuments.Add(recorded); recorded = null; RefreshFileList(); RefreshDocumentTabs(); }
            MessageBox.Show(this, $"Liveaufnahme konnte nicht vollständig übernommen werden: {ex.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Sequencer.EndRecordingPreview();
            recorded?.Dispose();
            if (take is not null) await take.DisposeAsync();
            Sequencer.ResetCursorToStart();
            midiFinalizing = false;
            Sequencer.IsEnabled = true; FileList.IsEnabled = true; BpmText.IsEnabled = true;
            StartStandaloneLiveTrackPreview();
        }
    }

    private static Task<T> RunStaAsync<T>(Func<T> action)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(action()); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    private async Task QuantizeTrackAsync(MultitrackTrack track, double gridBeats)
    {
        try
        {
            if (isMidiTrackRecording || midiFinalizing || recorder.IsRecording || preparingMultitrack)
            {
                HintText.Content = UiLocalization.T("Bitte laufende Aufnahme zuerst abschließen.", "Please finish the active recording first.");
                return;
            }
            StopPlayback();
            StopPreview();

            if (track.IsInstrumentTrack && !string.IsNullOrWhiteSpace(track.InstrumentCustomNotes))
            {
                var sourceNotes = Vst3OfflineRenderer.ParseCustomNotes(track.InstrumentCustomNotes, track.InstrumentBpm ?? multitrack.Bpm, out _);
                var quantized = MidiQuantizer.QuantizeNotes(sourceNotes, multitrack.Bpm, gridBeats);
                if (quantized.Count == 0)
                {
                    HintText.Content = UiLocalization.T($"Spur '{track.Name}' enthält keine MIDI-Noten zum Quantisieren.", $"Track '{track.Name}' contains no MIDI notes to quantize.");
                    return;
                }
                var jsonNotes = System.Text.Json.JsonSerializer.Serialize(quantized);

                if (track.Instrument is null)
                {
                    var clipStarts = MidiQuantizer.QuantizeClipStarts(track, multitrack.FramesPerBeat, gridBeats);
                    projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                        new ProjectWorkspace.QuantizeTrackPayload(jsonNotes, null, clipStarts)));
                    RefreshMultitrack();
                    HintText.Content = UiLocalization.T(
                        $"MIDI-Noten von '{track.Name}' auf {MidiQuantizer.GridLabel(gridBeats)} quantisiert (Plugin fehlt, Clips am Raster ausgerichtet).",
                        $"Quantized MIDI notes of '{track.Name}' to {MidiQuantizer.GridLabel(gridBeats)} (plugin missing, clips aligned to grid).");
                    return;
                }

                DisposeLiveTrackInstrument();
                var totalDuration = (float)Math.Max(1.0, quantized.Max(n => n.StartSeconds + n.DurationSeconds) + 0.5);
                var sampleRate = multitrack.SampleRate;
                var descriptor = track.Instrument;
                var state = track.InstrumentState;
                HintText.Content = UiLocalization.T(
                    $"Quantisiere '{track.Name}' auf {MidiQuantizer.GridLabel(gridBeats)} und rendere VSTi…",
                    $"Quantizing '{track.Name}' to {MidiQuantizer.GridLabel(gridBeats)} and rendering VSTi…");
                var samples = await RunStaAsync(() =>
                {
                    var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
                    var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                    using var plugin = module.CreatePlugin(classInfo, sampleRate, 1024);
                    if (state is { Length: > 0 }) plugin.LoadState(state);
                    var rendered = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, quantized, totalDuration);
                    Vst3OfflineRenderer.NormalizePeak(rendered);
                    return rendered;
                });
                var renderedDoc = AudioDocument.FromSamples(samples, 2, sampleRate, $"{track.Name} (Quantisiert).wav");
                projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                    new ProjectWorkspace.QuantizeTrackPayload(jsonNotes, renderedDoc, null)));
                openDocuments.Add(renderedDoc);
                RefreshMultitrack();
                RefreshFileList();
                RefreshDocumentTabs();
                Sequencer.SelectTrack(track, track.Clips.LastOrDefault());
                HintText.Content = UiLocalization.T(
                    $"'{track.Name}' auf {MidiQuantizer.GridLabel(gridBeats)}-Raster quantisiert ({quantized.Count} MIDI-Noten).",
                    $"Quantized '{track.Name}' to {MidiQuantizer.GridLabel(gridBeats)} grid ({quantized.Count} MIDI notes).");
                return;
            }

            if (track.Clips.Count == 0)
            {
                HintText.Content = UiLocalization.T(
                    $"Spur '{track.Name}' enthält keine Clips oder MIDI-Noten zum Quantisieren.",
                    $"Track '{track.Name}' contains no clips or MIDI notes to quantize.");
                return;
            }

            var starts = MidiQuantizer.QuantizeClipStarts(track, multitrack.FramesPerBeat, gridBeats);
            projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                new ProjectWorkspace.QuantizeTrackPayload(null, null, starts)));
            RefreshMultitrack();
            HintText.Content = UiLocalization.T(
                $"Clips auf '{track.Name}' auf {MidiQuantizer.GridLabel(gridBeats)}-Raster quantisiert.",
                $"Quantized clips on '{track.Name}' to {MidiQuantizer.GridLabel(gridBeats)} grid.");
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this,
                UiLocalization.T($"Quantisierung fehlgeschlagen.\n\n{exception.Message}", $"Quantization failed.\n\n{exception.Message}"),
                UiLocalization.T("Spur quantisieren", "Quantize Track"));
        }
    }

    private void ConnectInteractivePreview(VstPluginDialog dialog)
    {
        DisposeLiveTrackInstrument();
        dialog.InteractivePreviewRequested += source =>
        {
            StopPreview();
            if (source is null) return true;
            try
            {
                StopPlayback();
                previewPlayer = CreatePlayer(maxBufferMilliseconds: 10, preferEventSync: true);
                if (source is IWaveProvider waveProvider) previewPlayer.Init(waveProvider);
                else previewPlayer.Init(source);
                previewPlayer.Play();
                HintText.Content = "VSTi-Vorhören aktiv – Sound wählen und danach übernehmen.";
                return true;
            }
            catch { StopPreview(); throw; }
        };
    }

    private void StartLiveVstInstrumentPreview(Vst3Plugin livePlugin, InstrumentPattern pattern, string? customNotes, int sampleRate, double bpm)
    {
        try
        {
            IReadOnlyList<MidiNoteEvent> notes;
            float duration;
            if (pattern == InstrumentPattern.CustomNotes)
            {
                notes = Vst3OfflineRenderer.ParseCustomNotes(customNotes ?? "", bpm, out duration);
            }
            else
            {
                notes = Vst3OfflineRenderer.GetPatternNotes(pattern, bpm, out duration);
            }

            // Wenn bereits ein Preview-Player für das Plugin läuft: dynamisch das Notenmuster aktualisieren!
            if (activeInstrumentPreviewProvider != null && previewPlayer != null && previewPlayer.PlaybackState == PlaybackState.Playing)
            {
                activeInstrumentPreviewProvider.UpdatePattern(notes, duration);
                HintText.Content = $"Instrument-Vorschau aktiv: {pattern} ({Math.Round(bpm)} BPM). Klänge & Regler im Plugin wirken live.";
                return;
            }

            StopPlayback();
            StopPreview();

            activeInstrumentPreviewProvider = new Vst3PatternSequencerProvider(livePlugin, sampleRate, notes, duration, Dispatcher);
            previewPlayer = CreatePlayer();
            previewPlayer.Init(activeInstrumentPreviewProvider);
            previewPlayer.Play();
            HintText.Content = "Instrument-Vorschau aktiv: Notenmuster läuft in Schleife – Klänge und Regler im Plugin wirken sofort hörbar.";
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.T($"Die Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", $"Preview could not be started.\n\n{exception.Message}"));
        }
    }

    private void StartLiveAudioBufferPreview(float[] stereoSamples, int sampleRate)
    {
        try
        {
            StopPlayback();
            StopPreview();
            if (stereoSamples.Length == 0) return;
            var source = new ArrayWaveProvider(stereoSamples, 0, stereoSamples.Length / 2, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2));
            var looping = new LoopingWaveProvider(source);
            previewPlayer = CreatePlayer();
            previewPlayer.Init(looping);
            previewPlayer.Play();
            HintText.Content = "Multi-Out-Instrument-Vorschau aktiv (Schleife).";
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.T($"Die Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", $"Preview could not be started.\n\n{exception.Message}"));
        }
    }

    private void VstEffectsList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (VstEffectsList.SelectedItem is not Vst3EffectDescriptor descriptor) return;
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { _ = AppendBrowserEffectAsync(descriptor, selectedTrack?.Id, false); return; }
        ApplyVstEffect(descriptor);
    }

    private void ApplyVstEffect(Vst3EffectDescriptor descriptor)
    {
        AddVstEffectToEditRack(descriptor, openRack: true);
    }

    private static string BuildFullErrorText(string prefix, Exception ex)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(prefix);
        sb.AppendLine();
        var current = ex;
        int depth = 0;
        while (current != null)
        {
            if (depth > 0) sb.AppendLine("--- Innere Exception ---");
            sb.AppendLine($"Typ:        {current.GetType().FullName}");
            sb.AppendLine($"Nachricht:  {current.Message}");
            sb.AppendLine($"Source:     {current.Source}");
            if (!string.IsNullOrWhiteSpace(current.StackTrace))
                sb.AppendLine($"StackTrace:\n{current.StackTrace}");
            if (current.Data?.Count > 0)
            {
                sb.AppendLine("Data:");
                foreach (System.Collections.DictionaryEntry entry in current.Data)
                    sb.AppendLine($"  {entry.Key}: {entry.Value}");
            }
            current = current.InnerException;
            depth++;
        }
        return sb.ToString();
    }

    /// <summary>
    /// Live-Vorschau: spielt die Auswahl (bzw. den ganzen Clip) in Endlosschleife durch das
    /// <b>laufende</b> Plugin-Objekt des offenen Dialogs. Regler im Plugin-UI wirken sofort,
    /// weil NAudio die Parameter-Änderungen beim nächsten Process-Block anwendet.
    /// Wichtig: Das Plugin gehört dem Dialog – beim Schließen des Dialogs wird StopPreview()
    /// aufgerufen, BEVOR das Plugin disposed wird (siehe RunApplyVstEffect/finally + OnClosed-Reihenfolge).
    /// </summary>
    private void StartLiveVstPreview(Vst3Plugin? livePlugin)
    {
        if (document is null || livePlugin is null) return;
        try
        {
            var selection = Waveform.GetSelection();
            var start = selection?.StartSample ?? 0;
            var frames = selection?.Length ?? document.FrameCount;
            if (frames <= 0) return;

            // Quell-Samples in Stereo-Puffer kopieren (Renderer-Logik: Mono→Stereo-Duplizierung)
            var stereo = new float[frames * 2];
            var src = document.CreateSampleProvider(start, frames);
            var buf = new float[4096 * document.Channels];
            var written = 0;
            while (written < frames)
            {
                var want = Math.Min(frames - written, 4096);
                var read = src.Read(buf.AsSpan(0, want * document.Channels));
                if (read <= 0) break;
                var readFrames = read / document.Channels;
                for (var f = 0; f < readFrames; f++)
                {
                    var t = (written + f) * 2;
                    if (document.Channels == 1) { stereo[t] = buf[f]; stereo[t + 1] = buf[f]; }
                    else { stereo[t] = buf[f * 2]; stereo[t + 1] = buf[f * 2 + 1]; }
                }
                written += readFrames;
            }
            if (written <= 0) return;
            Array.Resize(ref stereo, written * 2);

            StartLiveVstPreview(livePlugin, stereo, document.SampleRate);
        }
        catch (Exception exception)
        {
            StopPreview();
            MessageBox.Show(this, $"Die Live-Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void StartLiveVstPreview(Vst3Plugin livePlugin, float[] stereo, int sampleRate)
    {
        try
        {
            if (stereo.Length == 0) return;
            StopPlayback();
            StopPreview();
            var frames = stereo.Length / 2;
            var loop = new LoopingSampleProvider(stereo, 2, sampleRate);
            var effect = new Vst3EffectSampleProvider(loop, livePlugin)
            {
                RenderTail = false,
                CompensateLatency = true
            };
            previewPlayer = CreatePlayer();
            previewPlayer.Init(effect);
            previewPlayer.Play();
            HintText.Content = $"Live-Vorschau: {frames / (double)sampleRate:F1}s Schleife durch das Plugin – Regler wirken mit Audiovorlauf. Dialog schließen stoppt.";
        }
        catch (Exception exception)
        {
            StopPreview();
            MessageBox.Show(this, $"Die Live-Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshAfterEdit(int? cursor = null)
    {
        if (document is null) return;
        Waveform.UpdateDocument(document); if (cursor.HasValue) Waveform.SetCursor(cursor.Value);
        DurationText.Text = UiLocalization.T($"Länge: {FormatTime(document.Duration)}", $"Length: {FormatTime(document.Duration)}"); ViewRangeText.Text = $"0:00.000 – {FormatTime(document.Duration)}"; UpdateSelectionText();
        UpdateUndoRedoState();
        RefreshDocumentTabs();
        RefreshEditingContext();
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
                SampleText.Content = $"🔁 Loop: Takt {bStart}–{bEnd}";
            }
            else
            {
                SampleText.Content = loopPlaybackEnabled ? "⟳ Loop: Ganzer Song" : "Loop: Aus";
            }
            return;
        }
        if (document is null || Waveform.GetSelection() is not Selection selection) { StartText.Content = "Start: —"; EndText.Content = "Ende: —"; SelectionText.Content = "Dauer: —"; SampleText.Content = $"Samples: {Waveform.CursorSample:N0} · keine Auswahl"; return; }
        StartText.Content = $"Start: {FormatTime(TimeSpan.FromSeconds(selection.StartSample / (double)document.SampleRate))}";
        EndText.Content = $"Ende: {FormatTime(TimeSpan.FromSeconds(selection.EndSample / (double)document.SampleRate))}";
        SelectionText.Content = $"Dauer: {FormatTime(TimeSpan.FromSeconds(selection.Length / (double)document.SampleRate))}";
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
                ? UiLocalization.T("Projekt rückgängig", "Undo project action")
                : UiLocalization.T($"Rückgängig: {document?.LastUndoDescription ?? "keine Änderung"}", $"Undo: {document?.LastUndoDescription ?? "nothing to undo"}");
            RedoButton.ToolTip = projectView
                ? UiLocalization.T("Projekt wiederholen", "Redo project action")
                : UiLocalization.T($"Wiederholen: {document?.LastRedoDescription ?? "keine Änderung"}", $"Redo: {document?.LastRedoDescription ?? "nothing to redo"}");
        }
        if (projectView) return;
        if (document is null) { HintText.Content = UiLocalization.T("Keine Datei geladen.", "No file loaded."); return; }
        HintText.Content = document.CanUndo ? UiLocalization.T("Rückgängig möglich.", "Undo available.") : UiLocalization.T("Keine Rückgängig-Schritte.", "Nothing to undo.");
    }

    private void AudioHardware_Click(object sender, RoutedEventArgs e)
    {
        if (recorder.IsRecording || recordingStopPending || preparingMultitrack)
        { HintText.Content = "Bitte zuerst Aufnahme bzw. Vorbereitung beenden."; return; }
        StopPlayback();
        if (hardwareLifetime.HasPending) return;
        var dialog = new AudioHardwareWindow { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            HintText.Content = "Audio-Hardwarezuordnung gespeichert.";
            HardwareStatusText.Text = $"Gewählt: {AudioHardwareSettings.Output.Backend} · tatsächliche Gerätewerte nach dem nächsten Start";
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
            HardwareStatusText.Text = "Audiogerät oder Standardzuordnung geändert. Bitte unter Audio-Hardware erneut auswählen; kein automatischer Neustart.";
        }
    }
    private void About_Click(object sender, RoutedEventArgs e)
    {
        new AboutDiagnosticsWindow(this).ShowDialog();
    }
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
    private async void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshSidebar();
        UpdateFileTransferButton();
        if (isRefreshingFileList || isActivatingDocument || MultitrackPanel.Visibility == Visibility.Visible) return;
        var index = FileList.SelectedIndex;
        if (index < 0 || index >= DisplayedDocuments.Count) return;
        var selected = DisplayedDocuments[index];
        if (!ReferenceEquals(selected, document)) await ActivateStandaloneAsync(selected);
    }

    private async void FileList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        var index = item is null ? -1 : FileList.ItemContainerGenerator.IndexFromContainer(item);
        if (index >= 0 && index < DisplayedDocuments.Count)
        {
            await ActivateStandaloneAsync(DisplayedDocuments[index]);
            EditView_Click(this, new RoutedEventArgs());
        }
    }

    private async void FileListRemove_Click(object sender, RoutedEventArgs e)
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
        if (sender is not MenuItem item || item.Tag is not string tag || !Enum.TryParse<WellenEditor.Mcp.McpClientTarget>(tag, out var target))
            return;
        try
        {
            var preview = WellenEditor.Mcp.McpClientInstaller.PreviewInstall(target);
            var confirm = MessageBox.Show(this,
                UiLocalization.T(
                    $"WaveBench Pro MCP-Server für {preview.ClientName} einrichten?\n\nZieldatei:\n{preview.ConfigPath}\n\nStartbefehl:\n{preview.CommandLine}\n\nFalls die Datei bereits existiert, wird zuvor automatisch eine .bak-Sicherung angelegt.",
                    $"Configure WaveBench Pro MCP server for {preview.ClientName}?\n\nTarget file:\n{preview.ConfigPath}\n\nLaunch command:\n{preview.CommandLine}\n\nIf the file already exists, a .bak backup will be created automatically."),
                UiLocalization.T("KI / MCP-Server einrichten", "Configure AI / MCP Server"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            var result = WellenEditor.Mcp.McpClientInstaller.Install(target);
            HintText.Content = $"MCP-Server für {result.ClientName} eingerichtet ({result.ConfigPath}).";
            MessageBox.Show(this,
                UiLocalization.T(
                    $"WaveBench Pro MCP-Server wurde für {result.ClientName} eingerichtet.\n\nKonfiguration:\n{result.ConfigPath}\n\nStartbefehl:\n{result.CommandLine}",
                    $"WaveBench Pro MCP server has been configured for {result.ClientName}.\n\nConfiguration:\n{result.ConfigPath}\n\nLaunch command:\n{result.CommandLine}"),
                UiLocalization.T("KI / MCP-Server", "AI / MCP Server"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppDialog.ShowError(this, UiLocalization.T($"MCP-Einrichtung fehlgeschlagen:\n\n{ex.Message}", $"MCP setup failed:\n\n{ex.Message}"), UiLocalization.T("KI / MCP-Server", "AI / MCP Server"));
        }
    }

    private void McpServerDialog_Click(object sender, RoutedEventArgs e)
    {
        var window = new McpServerWindow { Owner = this };
        window.ShowDialog();
    }
}
