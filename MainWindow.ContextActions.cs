using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace WellenEditor;

public partial class MainWindow
{
#if BETA_PROFILE
    private const string AudioOpenFilter = "WAV und WaveBench-Projekte|*.wav;*.wbproj|WaveBench-Projekt|*.wbproj";
#else
    private const string AudioOpenFilter = "Audio und WaveBench-Projekte|*.wav;*.flac;*.mp3;*.ogg;*.opus;*.m4a;*.aac;*.wma;*.wbproj|WaveBench-Projekt|*.wbproj|Alle Dateien|*.*";
#endif

    private async void ImportAudio_Click(object sender, RoutedEventArgs e) =>
        await ShowContextOpenAsync(selectedTrack?.IsInstrumentTrack == false ? selectedTrack.Id : null, CurrentInsertFrame);

    private long CurrentInsertFrame => (long)Math.Max(0, Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate));

    private async Task ShowContextOpenAsync(Guid? trackId = null, long? frame = null)
    {
        if (clipEditSession is not null || !ProjectIoAvailable())
        { HintText.Content = "Bitte die laufende Bearbeitung zuerst abschließen."; return; }
        var dialog = new OpenFileDialog { Filter = AudioOpenFilter, Multiselect = true };
        AddLibraryPlaces(dialog);
        if (Directory.Exists(appSettings.LastOpenedAudioDirectory)) dialog.InitialDirectory = appSettings.LastOpenedAudioDirectory;
        else if (Directory.Exists(appSettings.SamplesDirectory)) dialog.InitialDirectory = appSettings.SamplesDirectory;
        else if (Directory.Exists(appSettings.WavesDirectory)) dialog.InitialDirectory = appSettings.WavesDirectory;
        if (dialog.ShowDialog(this) == true) await OpenContextFilesAsync(dialog.FileNames, trackId, frame);
    }

    internal async Task OpenContextFilesAsync(IEnumerable<string> paths, Guid? trackId = null, long? frame = null)
    {
        if (clipEditSession is not null || !ProjectIoAvailable()) return;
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
        catch (Exception exception) { MessageBox.Show(this, exception.Message, "Datei öffnen / einfügen", MessageBoxButton.OK, MessageBoxImage.Warning); }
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
        HintText.Content = $"{sources.Count} Audiodatei(en) direkt ins Mehrspurprojekt eingefügt. Rückgängig entfernt den gesamten Import.";
    }

    private Vst3InstrumentDescriptor? ChooseInstrument()
    {
        if (vstInstruments.Count == 0)
        {
            MessageBox.Show(this, "Keine VST3-Instrumente im Katalog. Bitte über VSTi scannen den vorhandenen Katalog aktualisieren.", "Instrument hinzufügen");
            return null;
        }
        var picker = new Window { Owner = this, Title = "VST-Instrument hinzufügen", Width = 480, Height = 410,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background, Foreground = Foreground };
        var panel = new DockPanel { Margin = new Thickness(12) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "Hinzufügen", IsDefault = true, Margin = new Thickness(4), Padding = new Thickness(12, 4, 12, 4) };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(4), Padding = new Thickness(12, 4, 12, 4) };
        buttons.Children.Add(ok); buttons.Children.Add(cancel); DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var list = new ListBox { ItemsSource = vstInstruments, DisplayMemberPath = "DisplayName", SelectedIndex = 0 };
        ok.Click += (_, _) => { if (list.SelectedItem is Vst3InstrumentDescriptor) picker.DialogResult = true; };
        list.MouseDoubleClick += (_, _) => { if (list.SelectedItem is Vst3InstrumentDescriptor) picker.DialogResult = true; };
        panel.Children.Add(list); picker.Content = panel;
        return picker.ShowDialog() == true ? list.SelectedItem as Vst3InstrumentDescriptor : null;
    }

    private async void AddInstrument_Click(object sender, RoutedEventArgs e) => await AddInstrumentAsync(null);

    private async Task AddInstrumentAsync(Guid? targetId, Vst3InstrumentDescriptor? descriptor = null)
    {
        if (clipEditSession is not null || !ProjectIoAvailable()) return;
        descriptor ??= ChooseInstrument();
        if (descriptor is null || !await EnsureImportProjectAsync()) return;
        // Audio and existing instruments are preserved; only an empty audio track is reused.
        var target = multitrack.Tracks.FirstOrDefault(t => t.Id == targetId && t.Clips.Count == 0 && !t.IsInstrumentTrack);
        var position = Sequencer.PositionSeconds;
        StopPlayback(); DisposeLiveTrackInstrument();
        projectWorkspace.ExecuteProject(new("assign_instrument", TargetId: target?.Id,
            Payload: new ProjectWorkspace.AssignInstrumentPayload(descriptor)));
        selectedTrack = target ?? multitrack.Tracks.Last();
        RefreshMultitrack(); Sequencer.PositionSeconds = position; Sequencer.SelectTrack(selectedTrack);
        HintText.Content = $"Instrument '{descriptor.Name}' hinzugefügt. MIDI-Eingang oben wählen; ● nimmt MIDI auf, VSTi öffnet das Instrument.";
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
