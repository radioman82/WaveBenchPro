using System.Windows;
using System.Windows.Controls;

namespace WellenEditor;
public partial class MainWindow
{
    private void StopEffectsPreview()
    {
        var cursor = Sequencer.PositionSeconds;
        StopPlayback(); DisposeLiveTrackInstrument(); Sequencer.PositionSeconds = cursor;
    }
    internal async Task<bool> RemoveProjectMediumAsync(AudioDocument source)
    {
        if (clipEditSession is not null || !ProjectIoAvailable() || !multitrack.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, source)))) return false;
        if (!await StopForProjectAsync()) return false;
        projectWorkspace.ExecuteProject(new("remove_source", Payload: new ProjectWorkspace.RemoveSourcePayload(source)));
        if (selectedTrack is not null && !multitrack.Tracks.Contains(selectedTrack)) selectedTrack = multitrack.Tracks.FirstOrDefault();
        // Keep the open Edit View document and original file; history retains the placements for undo.
        RefreshMultitrack(); RefreshFileList();
        HintText.Content = "Medium aus dem Projekt entfernt. Datei bleibt geöffnet und gespeichert; Rückgängig stellt die Platzierungen wieder her.";
        return true;
    }

    internal async Task<bool> CloseSidebarProjectAsync()
    {
        if (!ProjectIoAvailable() || !await ConfirmProjectDiscardAsync() || !await StopForProjectAsync()) return false;
        var closedPath = multitrackProjectPath;
        var projectSources = multitrack.Tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).ToHashSet();
        var independent = openDocuments.Where(source => !projectSources.Contains(source)).ToList();
        projectWorkspace.New(); selectedTrack = null;
        if (!string.IsNullOrWhiteSpace(closedPath))
            sessionProjectPaths.RemoveAll(p => string.Equals(p, closedPath, StringComparison.OrdinalIgnoreCase));
        ResetOpenDocumentsForProject(independent);
        loopPlaybackEnabled = false; LoopButton.IsChecked = false;
        Sequencer.ClearPlaybackRange(); Sequencer.PositionSeconds = 0;
        RefreshMultitrack(); RefreshProjectsList(); RefreshRecentMenu();
        HintText.Content = UiLocalization.T("Projekt geschlossen. Eigenständige geöffnete Dateien bleiben erhalten.", "Project closed. Independent open files remain available.");
        return true;
    }

    private void TrackEffectsMenu_Click(object sender, RoutedEventArgs e)
    {
        if (selectedTrack is not null) ShowTrackEffects(selectedTrack);
    }

    private void ShowTrackEffects(MultitrackTrack track)
    {
            if (!ProjectIoAvailable() || clipEditSession is not null) return;
            var restoreLive = liveTrackPreview is not null;
            var restartBlock = blockPlayback is not null;
            var restartCursor = Sequencer.PositionSeconds;
            if (restartBlock) StopPlayback();
            var dialog = new TrackEffectsWindow(this, track,
                () => { multitrackDirty = true; multitrackMixer?.UpdateTrackEffects(track); RestartBlockPlayback(); Sequencer.SetProject(multitrack); },
                () => { if (!isPlaying) PlayMultitrack_Click(this, new RoutedEventArgs()); },
                StopEffectsPreview, vstEffects,
                livePlugin =>
                {
                    if (livePlugin is null) StopPreview();
                    else StartLiveVstPreview(livePlugin, MultitrackWaveProvider.RenderTrackDry(track, track.ProjectSampleRate), track.ProjectSampleRate);
                });
            dialog.ShowDialog();
            Sequencer.SetProject(multitrack);
            if (restartBlock) _ = PlayBlockMultitrackAsync((long)(restartCursor * multitrack.SampleRate));
            else if (restoreLive && !isPlaying) ArmLiveTrackInstrument();
    }
}
