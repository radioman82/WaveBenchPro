using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace WaveBenchPro;

public partial class MainWindow
{
#if BETA_PROFILE && !COMPRESSED_AUDIO
    private const string AudioOpenFilter = "WAV, MIDI und WaveBench-Projekte|*.wav;*.mid;*.midi;*.wbproj|MIDI-Dateien (*.mid, *.midi)|*.mid;*.midi|WaveBench-Projekt|*.wbproj";
#else
    private const string AudioOpenFilter = "Audio, MIDI und WaveBench-Projekte|*.wav;*.flac;*.mp3;*.ogg;*.opus;*.m4a;*.aac;*.wma;*.mid;*.midi;*.wbproj|MIDI-Dateien (*.mid, *.midi)|*.mid;*.midi|WaveBench-Projekt|*.wbproj|Alle Dateien|*.*";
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
            AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindowContext_OpenFileDialog"));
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
            var loadedAudio = new List<AudioDocument>();
            var loadedMidi = new List<ProjectWorkspace.ImportedMidiTrackPayload>();
            double? importedMidiBpm = null;
            var adopted = false;
            try
            {
                if (!await StopForProjectAsync()) return;
                await RunProjectIoAsync(token => Task.Run(() =>
                {
                    foreach (var file in available)
                    {
                        token.ThrowIfCancellationRequested();
                        if (MidiAudioRenderer.IsMidiFile(file))
                        {
                            var midiTracks = MidiAudioRenderer.RenderTracks(file, project.SampleRate);
                            foreach (var mt in midiTracks)
                            {
                                token.ThrowIfCancellationRequested();
                                var previewDoc = AudioDocument.FromSamples(mt.Samples, mt.Channels, mt.SampleRate, $"{mt.Name} (MIDI).wav");
                                loadedMidi.Add(new ProjectWorkspace.ImportedMidiTrackPayload(mt.Name, previewDoc, mt.CustomNotesJson, mt.Bpm));
                                importedMidiBpm ??= mt.Bpm;
                            }
                        }
                        else
                        {
                            loadedAudio.Add(AudioDocument.Load(file));
                        }
                    }
                    return true;
                }, token));
                if (!ReferenceEquals(project, multitrack)) return;
                if (loadedMidi.Count > 0)
                    ImportMidiTracks(loadedMidi, trackId, insertAt, importedMidiBpm);
                if (loadedAudio.Count > 0)
                    ImportDocuments(loadedAudio, loadedMidi.Count == 0 ? trackId : null, insertAt);
                adopted = true;
                foreach (var file in request.Files) RecordRecentAudio(file);
                appSettings.LastOpenedAudioDirectory = Path.GetDirectoryName(request.Files[^1]) ?? "";
                appSettings.Save();
            }
            finally
            {
                if (!adopted)
                {
                    foreach (var source in loadedAudio.Concat(loadedMidi.Select(m => m.PreviewAudio)))
                        if (!projectWorkspace.RetainsSource(source) && !multitrack.Tracks.Any(t => t.Clips.Any(c => ReferenceEquals(c.Source, source)))) source.Dispose();
                    if (ReferenceEquals(project, multitrack)) Sequencer.PositionSeconds = previousPosition;
                }
            }
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_OpenCancelledProjectUnchanged"); }
        catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindowContext_OpenInsertFile")); }
    }

    private async Task<bool> EnsureImportProjectAsync() => multitrackProjectPath is not null || multitrack.Tracks.Count > 0 ||
        await CreateNewProjectAsync(keepOpenDocuments: true);

    internal void ImportDocuments(IReadOnlyList<AudioDocument> sources, Guid? trackId, long frame)
    {
        var midiSources = sources.Where(s => MidiAudioRenderer.IsMidiFile(s.SourcePath) && File.Exists(s.SourcePath)).ToArray();
        var audioSources = sources.Where(s => !midiSources.Contains(s)).ToArray();

        if (midiSources.Length > 0)
        {
            var midiPayloads = new List<ProjectWorkspace.ImportedMidiTrackPayload>();
            double? midiBpm = null;
            foreach (var ms in midiSources)
            {
                var midiTracks = MidiAudioRenderer.RenderTracks(ms.SourcePath, multitrack.SampleRate);
                foreach (var mt in midiTracks)
                {
                    var previewDoc = AudioDocument.FromSamples(mt.Samples, mt.Channels, mt.SampleRate, $"{mt.Name} (MIDI).wav");
                    midiPayloads.Add(new ProjectWorkspace.ImportedMidiTrackPayload(mt.Name, previewDoc, mt.CustomNotesJson, mt.Bpm));
                    midiBpm ??= mt.Bpm;
                }
            }
            if (midiPayloads.Count > 0)
                ImportMidiTracks(midiPayloads, trackId, frame, midiBpm);
        }

        if (audioSources.Length == 0) return;

        var audioTrackId = midiSources.Length == 0 ? trackId : null;
        projectWorkspace.ExecuteProject(new("import_audio", Payload: new ProjectWorkspace.ImportAudioPayload(audioSources, audioTrackId, frame)));
        foreach (var source in audioSources) if (!openDocuments.Contains(source)) openDocuments.Add(source);
        selectedTrack = audioTrackId is { } id ? multitrack.Tracks.First(t => t.Id == id) : multitrack.Tracks.Last();
        RefreshMultitrack();
        Sequencer.SelectTrack(selectedTrack, selectedTrack.Clips.Last());
        Sequencer.PositionSeconds = frame / (double)multitrack.SampleRate;
        RefreshFileList(); RefreshDocumentTabs();
        HintText.Content = UiLocalization.Format("MainWindowContext_AudioFileSInserted", audioSources.Length);
    }

    internal void ImportMidiTracks(IReadOnlyList<ProjectWorkspace.ImportedMidiTrackPayload> tracks, Guid? trackId, long frame, double? projectBpm)
    {
        projectWorkspace.ExecuteProject(new("import_midi", Payload: new ProjectWorkspace.ImportMidiPayload(tracks, trackId, frame, projectBpm)));
        foreach (var item in tracks) if (!openDocuments.Contains(item.PreviewAudio)) openDocuments.Add(item.PreviewAudio);
        selectedTrack = multitrack.Tracks.Last();
        RefreshMultitrack();
        Sequencer.SelectTrack(selectedTrack, selectedTrack.Clips.LastOrDefault());
        Sequencer.PositionSeconds = frame / (double)multitrack.SampleRate;
        RefreshFileList(); RefreshDocumentTabs();
        HintText.Content = tracks.Count == 1
            ? $"MIDI-Spur '{tracks[0].Name}' importiert – Klicke auf 'MIDI (Synth)' oder ziehe ein VST3-Instrument auf die Spur."
            : $"{tracks.Count} MIDI-Spuren importiert – Klicke auf 'MIDI (Synth)' oder ziehe ein VST3-Instrument auf eine Spur.";
    }

    private void ImportMidiIntoExistingTracks_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(ImportMidiIntoExistingTracksDialogAsync, nameof(ImportMidiIntoExistingTracks_Click), this);

    private async Task ImportMidiIntoExistingTracksDialogAsync()
    {
        if (!await CompleteClipBeforeMediaActionAsync() || !ProjectIoAvailable()) return;
        if (multitrack.Tracks.Count == 0)
        {
            HintText.Content = "Das aktive Projekt enthält keine Spuren. Bitte zuerst ein Vorlagen-Projekt öffnen.";
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "MIDI in bestehende Spuren laden",
            Filter = "MIDI-Dateien (*.mid, *.midi)|*.mid;*.midi",
            Multiselect = false
        };
        if (Directory.Exists(appSettings.LastOpenedAudioDirectory)) dialog.InitialDirectory = appSettings.LastOpenedAudioDirectory;
        else if (Directory.Exists(appSettings.ProjectsDirectory)) dialog.InitialDirectory = appSettings.ProjectsDirectory;
        if (dialog.ShowDialog(this) != true) return;

        await ImportMidiIntoExistingTracksAsync(dialog.FileName);
    }

    internal async Task<MidiTemplateImportPlan?> ImportMidiIntoExistingTracksAsync(string midiPath)
    {
        if (!await CompleteClipBeforeMediaActionAsync() || !ProjectIoAvailable()) return null;
        var project = multitrack;
        if (project.Tracks.Count == 0) return null;

        MidiTemplateImportPlan? plan = null;
        var adopted = false;
        try
        {
            if (!await StopForProjectAsync() || !ReferenceEquals(project, multitrack)) return null;
            DisposeLiveTrackInstrument();
            HintText.Content = $"Lade MIDI in bestehende Spuren ({Path.GetFileName(midiPath)}) …";

            plan = await MidiTemplateImporter.PrepareAsync(
                project,
                midiPath,
                vstRenderer: async (track, notes, bpm, sampleRate) =>
                {
                    if (track.Instrument is not { } descriptor || !File.Exists(descriptor.Path) || notes.Count == 0)
                        return null;
                    return await RunStaAsync(() => MidiTemplateImporter.RenderTrackWithExistingVstSync(track, notes, bpm, sampleRate));
                });

            if (!ReferenceEquals(project, multitrack)) return null;
            if (plan.MatchedTracks.Count == 0 && !plan.DetectedBpm.HasValue)
            {
                HintText.Content = $"Keine passenden Spurnamen in '{Path.GetFileName(midiPath)}' gefunden (ignoriert: {plan.IgnoredMidiTracks.Count}).";
                return plan;
            }

            projectWorkspace.ExecuteProject(new("import_midi_into_existing_tracks",
                Payload: new ProjectWorkspace.ImportMidiIntoExistingTracksPayload(plan)));
            foreach (var item in plan.MatchedTracks)
                if (!openDocuments.Contains(item.RenderedAudio)) openDocuments.Add(item.RenderedAudio);
            adopted = true;

            MultitrackView_Click(this, new RoutedEventArgs());
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
            RefreshMultitrack();
            RefreshFileList();
            RefreshDocumentTabs();
            Sequencer.PositionSeconds = 0;

            appSettings.LastOpenedAudioDirectory = Path.GetDirectoryName(midiPath) ?? "";
            appSettings.Save();

            var vstCount = plan.MatchedTracks.Count(m => m.RenderedWithVst);
            var fallbackCount = plan.MatchedTracks.Count - vstCount;
            var silentTracks = plan.MatchedTracks.Where(m => m.IsSilent).Select(m => m.TrackName).ToArray();
            var details = new List<string> { $"BPM: {multitrack.Bpm:0.##}", $"VST3: {vstCount}" };
            if (fallbackCount > 0) details.Add($"Fallback-Synth: {fallbackCount}");
            if (plan.IgnoredMidiTracks.Count > 0) details.Add($"ignoriert: {plan.IgnoredMidiTracks.Count}");
            if (silentTracks.Length > 0) details.Add($"WARNUNG Stille: {string.Join(", ", silentTracks)}");
            HintText.Content = $"MIDI geladen: {plan.MatchedTracks.Count} Spur(en) ({string.Join(" | ", details)}).";
            return plan;
        }
        catch (Exception ex)
        {
            AppDialog.ShowWarning(this, ex.Message, "MIDI in bestehende Spuren laden");
            return null;
        }
        finally
        {
            if (!adopted && plan is not null)
            {
                foreach (var item in plan.MatchedTracks)
                    if (!projectWorkspace.RetainsSource(item.RenderedAudio)) item.RenderedAudio.Dispose();
            }
        }
    }

    internal async Task<bool> ReRenderMidiTrackWithVstAsync(MultitrackTrack track)
    {
        if (track.Instrument is not { } descriptor || !track.HasMidiNotes || !ProjectIoAvailable() || clipEditSession is not null)
            return false;
        if (!File.Exists(descriptor.Path))
        {
            HintText.Content = $"VST3-Datei für '{descriptor.Name}' nicht gefunden.";
            return false;
        }
        if (!await StopForProjectAsync()) return false;
        DisposeLiveTrackInstrument();

        try
        {
            var bpm = track.InstrumentBpm ?? multitrack.Bpm;
            var sampleRate = multitrack.SampleRate > 0 ? multitrack.SampleRate : 44100;
            var notes = Vst3OfflineRenderer.ParseCustomNotes(track.InstrumentCustomNotes!, bpm, out _);
            if (notes.Count == 0)
            {
                HintText.Content = $"Spur '{track.Name}' enthält keine MIDI-Noten.";
                return false;
            }

            HintText.Content = $"Rendere MIDI-Spur '{track.Name}' mit VST3 '{descriptor.Name}' neu …";
            var renderedDoc = await RunStaAsync(() => MidiTemplateImporter.RenderTrackWithExistingVstSync(track, notes, bpm, sampleRate));
            if (renderedDoc is null)
            {
                HintText.Content = $"VST3 '{descriptor.Name}' konnte '{track.Name}' nicht rendern.";
                return false;
            }

            float peak = MidiTemplateImporter.ComputePeak(renderedDoc.Samples);
            var preservedState = track.InstrumentState?.ToArray();
            projectWorkspace.ExecuteProject(new("replace_instrument", TargetId: track.Id,
                Payload: new ProjectWorkspace.AssignInstrumentPayload(descriptor, renderedDoc, preservedState)));
            if (!openDocuments.Contains(renderedDoc)) openDocuments.Add(renderedDoc);

            RefreshMultitrack();
            RefreshFileList();
            RefreshDocumentTabs();
            Sequencer.SelectTrack(track, track.Clips.LastOrDefault());

            HintText.Content = peak < MidiTemplateImporter.SilenceThreshold
                ? $"WARNUNG: VST3 '{descriptor.Name}' hat Stille (Peak 0.0) für '{track.Name}' gerendert!"
                : $"MIDI-Spur '{track.Name}' mit VST3 '{descriptor.Name}' neu gerendert ({notes.Count} Noten, Peak: {peak:0.000}).";
            return true;
        }
        catch (Exception ex)
        {
            AppDialog.ShowWarning(this, $"Fehler beim Neu-Rendern von '{track.Name}' ({descriptor.Name}):\n{ex.Message}", "MIDI-Spur mit VSTi neu rendern");
            return false;
        }
    }

    private IReadOnlyList<Vst3InstrumentDescriptor> ChooseInstruments()
    {
        if (vstInstruments.Count == 0)
        {
            AppDialog.ShowInfo(this,
                UiLocalization.GetResource("MainWindowContext_NoVST3InstrumentsCatalog"),
                UiLocalization.GetResource("MainWindowContext_AddInstrument"));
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
        HintText.Content = UiLocalization.GetResource("Ui_AudioTrackSelectedRecording");
    }
}