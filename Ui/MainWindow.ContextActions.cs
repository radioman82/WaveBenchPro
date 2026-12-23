using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace WellenEditor;

public partial class MainWindow
{
#if BETA_PROFILE && !COMPRESSED_AUDIO
    private const string AudioOpenFilter = "WAV und WaveBench-Projekte|*.wav;*.wbproj|WaveBench-Projekt|*.wbproj";
#else
    private const string AudioOpenFilter = "Audio und WaveBench-Projekte|*.wav;*.flac;*.mp3;*.ogg;*.opus;*.m4a;*.aac;*.wma;*.wbproj|WaveBench-Projekt|*.wbproj|Alle Dateien|*.*";
#endif

    private long CurrentInsertFrame => (long)Math.Max(0, Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate));
    internal Func<OpenFileDialog, bool>? AudioOpenDialog { get; set; }

    private async Task ShowContextOpenAsync(Guid? trackId = null, long? frame = null, bool samplesOnly = false)
    {
        try
        {
            var dialog = samplesOnly ? AudioSamplePicker.Create(appSettings) : new OpenFileDialog { Filter = AudioOpenFilter, Multiselect = true };
            AddLibraryPlaces(dialog);
            if (!samplesOnly)
            {
                if (Directory.Exists(appSettings.LastOpenedAudioDirectory)) dialog.InitialDirectory = appSettings.LastOpenedAudioDirectory;
                else if (Directory.Exists(appSettings.SamplesDirectory)) dialog.InitialDirectory = appSettings.SamplesDirectory;
                else if (Directory.Exists(appSettings.WavesDirectory)) dialog.InitialDirectory = appSettings.WavesDirectory;
            }
            if ((AudioOpenDialog is { } choose ? choose(dialog) : dialog.ShowDialog(this) == true))
                await OpenContextFilesAsync(dialog.FileNames, trackId, frame);
        }
        catch (Exception exception)
        {
            AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Dateiauswahl öffnen", "Open File Dialog"));
        }
    }

    internal async Task OpenContextFilesAsync(IEnumerable<string> paths, Guid? trackId = null, long? frame = null)
    {
        if (!await CompleteClipBeforeMediaActionAsync() || !ProjectIoAvailable()) return;
        try
        {
            var request = ContextOpenRequest.Create(paths);
            if (request.IsProject)
            {
                if (await ConfirmProjectDiscardAsync()) await OpenProjectPathAsync(request.Files[0]);
                return;
            }
            var available = new List<string>();
            var library = new SampleLibrary(appSettings.SampleLibrary ?? new());
            if (appSettings.SampleLibrary?.Enabled == true) await RunProjectIoAsync(async token =>
            {
                foreach (var file in request.Files) available.Add(await Task.Run(() => library.PreparePathAsync(file, token), token));
                return true;
            });
            else available.AddRange(request.Files);
            if (MultitrackPanel.Visibility != Visibility.Visible)
            {
                foreach (var file in available) OpenAudio(file);
                return;
            }
            var previousPosition = Sequencer.PositionSeconds;
            var insertAt = frame ?? CurrentInsertFrame;
            if (!await EnsureImportProjectAsync()) return;
            var project = multitrack;
            // Decode all files before the single project transaction. A failed file leaves no partial import.
            var loaded = new List<AudioDocument>();
            var adopted = false;
            try
            {
                if (!await StopForProjectAsync()) return;
                await RunProjectIoAsync(token => Task.Run(() =>
                {
                    foreach (var file in available) { token.ThrowIfCancellationRequested(); loaded.Add(AudioDocument.Load(file)); }
                    return true;
                }, token));
                if (!ReferenceEquals(project, multitrack)) return;
                ImportDocuments(loaded, trackId, insertAt);
                adopted = true;
                foreach (var file in request.Files) RecordRecentAudio(file);
                appSettings.LastOpenedAudioDirectory = Path.GetDirectoryName(request.Files[^1]) ?? "";
                appSettings.Save();
            }
            finally
            {
                if (!adopted)
                {
                    foreach (var source in loaded)
                        if (!projectWorkspace.RetainsSource(source) && !multitrack.Tracks.Any(t => t.Clips.Any(c => ReferenceEquals(c.Source, source)))) source.Dispose();
                    if (ReferenceEquals(project, multitrack)) Sequencer.PositionSeconds = previousPosition;
                }
            }
        }
        catch (OperationCanceledException) { HintText.Content = "Öffnen abgebrochen; Projekt unverändert."; }
        catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Datei öffnen / einfügen", "Open / Insert File")); }
    }

    private async Task<bool> EnsureImportProjectAsync() => multitrackProjectPath is not null || multitrack.Tracks.Count > 0 ||
        await CreateNewProjectAsync(keepOpenDocuments: true);

    internal void ImportDocuments(IReadOnlyList<AudioDocument> sources, Guid? trackId, long frame)
    {
        projectWorkspace.ExecuteProject(new("import_audio", Payload: new ProjectWorkspace.ImportAudioPayload(sources, trackId, frame)));
        foreach (var source in sources) if (!openDocuments.Contains(source)) openDocuments.Add(source);
        selectedTrack = trackId is { } id ? multitrack.Tracks.First(t => t.Id == id) : multitrack.Tracks.Last();
        RefreshMultitrack();
        Sequencer.SelectTrack(selectedTrack, selectedTrack.Clips.Last());
        Sequencer.PositionSeconds = frame / (double)multitrack.SampleRate;
        RefreshFileList(); RefreshDocumentTabs();
        HintText.Content = UiLocalization.T(
            $"{sources.Count} Audiodatei(en) direkt ins Mehrspurprojekt eingefügt. Rückgängig entfernt den gesamten Import.",
            $"{sources.Count} audio file(s) inserted directly into the multitrack project. Undo removes the entire import.");
    }

    private IReadOnlyList<Vst3InstrumentDescriptor> ChooseInstruments()
    {
        if (vstInstruments.Count == 0)
        {
            AppDialog.ShowInfo(this,
                UiLocalization.T("Keine VST3-Instrumente im Katalog. Bitte über VSTi scannen den vorhandenen Katalog aktualisieren.", "No VST3 instruments in catalog. Please refresh the catalog via Scan VST3 Instruments."),
                UiLocalization.T("Instrument hinzufügen", "Add Instrument"));
            return Array.Empty<Vst3InstrumentDescriptor>();
        }
        var picker = new InstrumentPickerWindow(vstInstruments) { Owner = this, Background = Background, Foreground = Foreground };
        return picker.ShowDialog() == true ? picker.SelectedInstruments : Array.Empty<Vst3InstrumentDescriptor>();
    }

    private void AddInstrument_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => AddInstrumentAsync(null), nameof(AddInstrument_Click), this);

    private async Task AddInstrumentAsync(Guid? targetId, Vst3InstrumentDescriptor? descriptor = null)
    {
        if (clipEditSession is not null || !ProjectIoAvailable()) return;
        var descriptors = descriptor is null ? ChooseInstruments() : new[] { descriptor };
        if (descriptors.Count == 0 || !await EnsureImportProjectAsync()) return;
        InsertInstruments(descriptors, targetId);
    }

    internal void InsertInstruments(IReadOnlyList<Vst3InstrumentDescriptor> descriptors, Guid? targetId = null)
    {
        if (descriptors.Count == 0) return;
        // Audio and existing instruments are preserved; only an empty audio track is reused.
        var target = multitrack.Tracks.FirstOrDefault(t => t.Id == targetId && t.Clips.Count == 0 && !t.IsInstrumentTrack);
        var position = Sequencer.PositionSeconds;
        StopPlayback(); DisposeLiveTrackInstrument();
        projectWorkspace.ExecuteProject(new("assign_instruments", TargetId: target?.Id,
            Payload: new ProjectWorkspace.AssignInstrumentsPayload(descriptors)));
        selectedTrack = descriptors.Count == 1 && target is not null ? target : multitrack.Tracks.Last();
        RefreshMultitrack(); Sequencer.PositionSeconds = position; Sequencer.SelectTrack(selectedTrack);
        deferredTrackActivation.Cancel();
        HintText.Content = descriptors.Count == 1
            ? $"Instrument '{descriptors[0].Name}' hinzugefügt. MIDI-Eingang oben wählen; ● nimmt MIDI auf, VSTi öffnet das Instrument."
            : $"{descriptors.Count} Instrumente als eigene Spuren hinzugefügt. Rückgängig entfernt die gesamte Auswahl.";
    }

    private async Task PrepareRecordingTrackAsync(Guid? targetId, long frame)
    {
        if (!ProjectIoAvailable() || !await EnsureImportProjectAsync()) return;
        selectedTrack = multitrack.Tracks.FirstOrDefault(t => t.Id == targetId && !t.IsInstrumentTrack);
        if (selectedTrack is null)
        {
            projectWorkspace.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("Aufnahmespur")));
            selectedTrack = multitrack.Tracks.Last();
        }
        RefreshMultitrack(); Sequencer.SelectTrack(selectedTrack); Sequencer.PositionSeconds = frame / (double)multitrack.SampleRate;
        HintText.Content = "Audiospur für Aufnahme ausgewählt. ● startet die Aufnahme an der Cursorposition.";
    }
}