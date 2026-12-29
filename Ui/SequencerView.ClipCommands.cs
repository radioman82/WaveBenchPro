using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WaveBenchPro;

/// <summary>Spurköpfe links, gemeinsame Zeitleiste rechts. Clips referenzieren Audiodokumente.</summary>
public sealed partial class SequencerView
{
    internal void StyleContextMenu(ContextMenu menu)
    {
        menu.Style = TryFindResource(typeof(ContextMenu)) as Style;
        // ItemContainerStyle also targets Separator containers and breaks popup layout.
        if (TryFindResource(typeof(MenuItem)) is Style itemStyle)
            menu.Resources[typeof(MenuItem)] = itemStyle;
    }
    internal MenuItem CreateEditCommand(MultitrackTrack track, MultitrackClip? clip = null)
    {
        var frame = (long)Math.Round(PositionSeconds * (project?.SampleRate ?? 44100));
        clip ??= track.Clips.LastOrDefault(c => frame >= c.StartFrame && frame < c.StartFrame +
            (long)Math.Round(c.SourceFrameCount * c.DurationScale * track.ProjectSampleRate / c.Source.SampleRate));
        var target = clip;
        var item = new MenuItem
        {
            Header = UiLocalization.GetResource("Sequencer_Clip_EditInEditView"),
            IsEnabled = project?.Tracks.Contains(track) == true && target is not null,
            ToolTip = UiLocalization.GetResource("Sequencer_Clip_EditToolTip")
        };
        item.Click += (_, _) => { if (target is not null) { SelectTrack(track, target); ClipOpenRequested?.Invoke(track, target); } };
        return item;
    }
    internal MenuItem CreateSplitCommand(MultitrackTrack track, MultitrackClip? selectedClip = null)
    {
        var currentProject = project;
        var frame = currentProject is null ? 0 : (long)Math.Round(PositionSeconds * currentProject.SampleRate);
        bool ContainsCursor(MultitrackClip clip) => currentProject is not null && frame > clip.StartFrame &&
            frame < clip.StartFrame + (long)Math.Round(clip.SourceFrameCount * clip.DurationScale * currentProject.SampleRate / clip.Source.SampleRate);
        var clip = selectedClip ?? track.Clips.LastOrDefault(ContainsCursor);
        var enabled = currentProject is not null && currentProject.Tracks.Contains(track) &&
            clip is not null && track.Clips.Contains(clip) && ContainsCursor(clip);
        var command = new MenuItem
        {
            Header = track.IsInstrumentTrack ? "Gerenderten Audioclip am Cursor trennen" : "Ausgewählten Clip am Cursor trennen",
            IsEnabled = enabled,
            ToolTip = enabled ? (track.IsInstrumentTrack ?
                "Gerendertes Audio teilen. Instrument, Preset und MIDI-Noten bleiben unverändert. Erneutes Rendern ersetzt die Audiobearbeitung." :
                "Nur diesen Clip an der sichtbaren Cursorlinie teilen.") :
                "Zuerst innerhalb eines Audioclips auf dieser Spur klicken. Am Clipanfang oder -ende ist keine Teilung möglich."
        };
        ToolTipService.SetShowOnDisabled(command, true);
        command.Click += (_, _) =>
        {
            if (!enabled || currentProject is null || clip is null || !ReferenceEquals(project, currentProject) || !track.Clips.Contains(clip)) return;
            try
            {
                ClipEditStarting?.Invoke();
                var result = ClipOperations.Execute(currentProject, new("split", track.Id, clip.Id, Frame: frame));
                foreach (var part in result.Documents) DocumentCreated?.Invoke(part);
                SelectTrack(track, track.Clips.FirstOrDefault(c => ReferenceEquals(c.Source, result.Documents[0])));
                SetProject(currentProject); ProjectChanged?.Invoke();
            }
            catch (Exception exception) { MessageBox.Show(Window.GetWindow(this), exception.Message, UiLocalization.GetResource("Sequencer_Dialog_SplitClipTitle")); }
        };
        return command;
    }
    internal bool DeleteSelectedClip()
    {
        if (!HasEditRangeSelection && project is not null && SelectedClips.Count > 1)
        {
            foreach (var item in SelectedClips) item.Track.RemoveClip(item.Clip);
            selectedClipIds.Clear(); ActiveClip = null; return true;
        }
        if (HasEditRangeSelection || project is null || ActiveTrack is not { } track || ActiveClip is not { } clip ||
            !project.Tracks.Contains(track) || !track.Clips.Contains(clip)) return false;
        ClipOperations.Execute(project, new("delete", track.Id, clip.Id));
        SelectTrack(track);
        return true;
    }
    internal void ClearCopiedSource(AudioDocument source)
    {
        if (ReferenceEquals(copiedClip?.Source, source)) copiedClip = null;
        if (copiedClips.Any(entry => ReferenceEquals(entry.Clip.Source, source))) copiedClips = [];
        StudioClipboard.ClearClipsMatching(source);
    }
    public event Action? ViewChanged;
    public event Action? PlaybackRangeChanged;
    public event Action<long>? SeekRequested;
    public bool IsPlaybackRunning { get; set; }
    internal bool HasEditRangeSelection { get; set; }
    public bool IsDraggingPlayhead => timeline.IsDraggingPlayhead;

    internal MenuItem[] CreateInsertionCommands(MultitrackTrack? track, long frame)
    {
        var audio = new MenuItem { Header = UiLocalization.GetResource("SequencerView_InsertAudioFile"), IsEnabled = track?.IsInstrumentTrack != true };
        audio.Click += (_, _) => AudioInsertRequested?.Invoke(track?.Id, frame);
        var instrument = new MenuItem { Header = UiLocalization.GetResource("SequencerView_AddVSTInstrument") };
        instrument.Click += (_, _) => InstrumentInsertRequested?.Invoke(track?.Id);
        var record = new MenuItem { Header = UiLocalization.GetResource("SequencerView_ArmTrackRecording"), IsEnabled = track?.IsInstrumentTrack != true };
        record.Click += (_, _) => RecordingTrackRequested?.Invoke(track?.Id, frame);
        var empty = new MenuItem { Header = UiLocalization.GetResource("SequencerView_AddEmptyTrack") };
        empty.Click += (_, _) => EmptyTrackRequested?.Invoke();
        var paste = new MenuItem { Header = UiLocalization.GetResource("SequencerView_Paste"), IsEnabled = CanPasteClip && track?.IsInstrumentTrack != true };
        paste.Click += (_, _) => PasteCopiedClip(track, frame);
        return new[] { audio, instrument, record, empty, paste };
    }

    internal void PasteCopiedClip(MultitrackTrack? track, long frame)
    {
        if (project is null || track?.IsInstrumentTrack == true || track is not null && !project.Tracks.Contains(track)) return;
        var entries = copiedClips.Length > 0 ? copiedClips : copiedClip is not null ? new[] { new ClipBatchOperations.Entry(0, copiedClip) } : [];
        if (entries.Length == 0) return;
        var targetRow = track is null ? project.Tracks.Count : project.Tracks.ToList().IndexOf(track);
        if (entries.Any(entry => targetRow + entry.RelativeTrack < project.Tracks.Count && project.Tracks[targetRow + entry.RelativeTrack].IsInstrumentTrack)) return;
        ClipEditStarting?.Invoke();
        var added = ClipBatchOperations.Paste(project, entries, track, frame);
        SetProject(project); selectedClipIds.Clear();
        foreach (var item in added) selectedClipIds.Add(item.Clip.Id);
        if (added.Count > 0) SelectTrack(added[0].Track, added[0].Clip, preserveClipSelection: true);
        ProjectChanged?.Invoke();
    }

    internal bool CopySelectedClip(bool cut = false)
    {
        if (project is null) return false;
        var selected = SelectedClips;
        if (selected.Count == 0 && ActiveTrack is { } track && ActiveClip is { } clip) selected = new[] { (track, clip) };
        if (selected.Count == 0) return false;
        copiedClips = ClipBatchOperations.Copy(project, selected); copiedClip = copiedClips[0].Clip;
        StudioClipboard.SetClips(copiedClips);
        if (cut)
        {
            ClipEditStarting?.Invoke();
            foreach (var item in selected) item.Track.RemoveClip(item.Clip);
            SetProject(project); SelectTrack(ActiveTrack); ProjectChanged?.Invoke();
        }
        return true;
    }

    private sealed partial class SequencerTimeline
    {
        private void DuplicateClip(MultitrackTrack track, MultitrackClip clip, int additionalCopies, int sampleRate)
        {
            if (additionalCopies <= 0) return;
            var clipLenFrames = (long)Math.Max(1, Math.Round(clip.SourceFrameCount * clip.DurationScale * sampleRate / clip.Source.SampleRate));
            var baseStart = clip.StartFrame;
            var placed = 0;
            var step = 1;
            while (placed < additionalCopies && step < 256)
            {
                var nextStart = baseStart + step * clipLenFrames;
                step++;
                if (track.Clips.Any(c => Math.Abs(c.StartFrame - nextStart) < clipLenFrames / 4)) continue;
                if (owner.project is { } project) ClipOperations.Execute(project, new("duplicate", track.Id, clip.Id, Frame: nextStart));
                placed++;
            }
        }

        private bool HitResizeHandle(MultitrackClip clip, double rowTop, double rowHeight, Point p)
        {
            var rightEdge = X(clip.StartFrame) + Math.Max(3, clip.SourceDuration.TotalSeconds * clip.DurationScale * PixelsPerSecond);
            var midY = rowTop + rowHeight / 2.0;
            return Math.Abs(p.X - rightEdge) <= 6 && Math.Abs(p.Y - midY) <= 7;
        }

        private bool IsOverResizeHandle(Point p)
        {
            if (owner.project is not { } project || p.Y < 28) return false;
            var row = owner.RowAt(p.Y);
            if (row < 0 || row >= project.Tracks.Count) return false;
            var rowTop = 28d;
            for (var r = 0; r < row; r++) rowTop += owner.TrackHeight(project.Tracks[r]);
            var track = project.Tracks[row];
            var rowHeight = owner.TrackHeight(track);
            return track.Clips.Any(c => HitResizeHandle(c, rowTop, rowHeight, p));
        }

    }
}
