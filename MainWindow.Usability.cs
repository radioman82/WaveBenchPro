using System.Windows;
using System.Windows.Input;

namespace WellenEditor;

public partial class MainWindow
{
    private sealed record FileEntry(AudioDocument Document)
    {
        public string DisplayName => Document.DisplayName;
        public string LabelText => Document.DisplayName + (Document.IsModified ? " *" : "");
        public string FullPath => Document.SourcePath;
        public override string ToString() => Document.DisplayName + (Document.IsModified ? " *" : "");
    }
    private IReadOnlyList<AudioDocument> draggingDocuments = Array.Empty<AudioDocument>();

    internal void ToggleAllTrackState(bool solo)
    {
        if (multitrack.Tracks.Count == 0) return;
        var target = !multitrack.Tracks.All(track => solo ? track.Solo : track.Muted);
        projectWorkspace.ExecuteProject(new("set_all_track_state", Payload: new ProjectWorkspace.SetAllTrackStatePayload(solo, target)));
        RefreshMultitrack();
    }
    private void AllMute_Click(object sender, RoutedEventArgs e) => ToggleAllTrackState(false);
    private void AllSolo_Click(object sender, RoutedEventArgs e) => ToggleAllTrackState(true);
    private void RefreshGlobalTrackState()
    {
        if (AllMuteButton is null || AllSoloButton is null) return;
        var total = multitrack.Tracks.Count;
        var muted = multitrack.Tracks.Count(track => track.Muted);
        var solo = multitrack.Tracks.Count(track => track.Solo);
        AllMuteButton.IsEnabled = AllSoloButton.IsEnabled = total > 0;
        AllMuteButton.IsChecked = muted == 0 ? false : muted == total ? true : null;
        AllSoloButton.IsChecked = solo == 0 ? false : solo == total ? true : null;
        AllMuteButton.ToolTip = UiLocalization.T($"Alle Spuren stumm ein/aus ({muted}/{total} stumm)", $"Toggle mute all tracks ({muted}/{total} muted)");
        AllSoloButton.ToolTip = UiLocalization.T($"Alle Spuren Solo ein/aus ({solo}/{total} Solo)", $"Toggle solo all tracks ({solo}/{total} solo)");
    }
    private long? pausedAudioFrame;
    private AudioDocument? pausedAudioDocument;
    private bool resumeMultitrackPosition;

    private IReadOnlyList<AudioDocument> VisibleDocuments()
    {
        var sources = multitrack.Tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).ToHashSet();
        if (clipEditSession is { } session)
            return openDocuments.Where(source => !ReferenceEquals(source, session.OriginalSource) &&
                (!clipWorkflowDocuments.Contains(source) || sources.Contains(source) ||
                 ReferenceEquals(source, session.WorkingDocument))).ToArray();
        if (MultitrackPanel.Visibility == Visibility.Visible && appSettings.HideUnusedProjectFiles)
            return openDocuments.Where(sources.Contains).Distinct().ToArray();
        return openDocuments.Where(source => !clipWorkflowDocuments.Contains(source) || sources.Contains(source)).ToArray();
    }

    private AudioDocument[] IndependentDocuments()
    {
        var sources = multitrack.Tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).ToHashSet();
        return openDocuments.Where(source => !sources.Contains(source) && !clipWorkflowDocuments.Contains(source)).ToArray();
    }

    private void RefreshOtherOpenFiles()
    {
        if (OtherOpenFilesExpander is null || OtherOpenFilesList is null) return;
        var show = MultitrackPanel.Visibility == Visibility.Visible && appSettings.HideUnusedProjectFiles;
        var independent = show ? IndependentDocuments() : Array.Empty<AudioDocument>();
        ReplaceItemsSource(OtherOpenFilesList, independent.Select(doc => new FileEntry(doc)).ToList());
        OtherOpenFilesExpander.Visibility = independent.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task<bool> CompleteClipBeforeMediaActionAsync()
    {
        if (clipEditSession is null) return true;
        return await ResolveClipSessionAsync(true, true);
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (isMidiTrackRecording || midiFinalizing || recorder.IsRecording)
        { HintText.Content = "Aufnahme läuft – mit Stopp abschließen. Pause gilt für die Wiedergabe."; return; }
        if (!isPlaying) return;
        var multitrackMode = MultitrackPanel.Visibility == Visibility.Visible;
        var frame = playbackDocument is not null ? CurrentAudibleFrame() : 0;
        var position = blockPlayback is not null ? Sequencer.PositionSeconds : frame / (double)(playbackDocument?.SampleRate ?? multitrack.SampleRate);
        var source = document;
        StopPlayback(); liveTrackPreview?.Panic();
        if (multitrackMode)
        {
            resumeMultitrackPosition = true;
            Sequencer.PositionSeconds = position;
            multitrack.CursorPosition = (long)Math.Round(position * multitrack.SampleRate);
        }
        else if (source is not null)
        {
            pausedAudioFrame = frame; pausedAudioDocument = source;
            Waveform.SetStoppedCursor((int)Math.Clamp(frame, 0, source.FrameCount));
        }
        UpdateTransportTime(multitrackMode ? position : frame / (double)(source?.SampleRate ?? 44100));
        HintText.Content = "Pausiert – Play setzt an dieser Cursorposition fort.";
    }

    private void SelectAllForContext()
    {
        if (FileList.IsKeyboardFocusWithin) { FileList.SelectAll(); return; }
        if (MultitrackPanel.Visibility == Visibility.Visible) { Sequencer.SelectAllClips(); return; }
        Waveform.SelectAll();
    }
}
