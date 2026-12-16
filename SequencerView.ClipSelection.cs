namespace WellenEditor;

public sealed partial class SequencerView
{
    private readonly HashSet<Guid> selectedClipIds = new();
    private ClipBatchOperations.Entry[] copiedClips = [];
    internal bool CanPasteClip => copiedClip is not null || copiedClips.Length > 0;
    internal IReadOnlyList<(MultitrackTrack Track, MultitrackClip Clip)> SelectedClips => project is null ? [] :
        project.Tracks.SelectMany(track => track.Clips.Where(clip => selectedClipIds.Contains(clip.Id)).Select(clip => (track, clip))).ToArray();
    internal bool IsClipSelected(MultitrackClip clip) => selectedClipIds.Contains(clip.Id);
    internal void SelectAllClips()
    {
        if (project is null) return;
        selectedClipIds.Clear();
        foreach (var clip in project.Tracks.SelectMany(track => track.Clips)) selectedClipIds.Add(clip.Id);
        var first = project.Tracks.FirstOrDefault(track => track.Clips.Count > 0);
        if (first is not null) SelectTrack(first, first.Clips[0], preserveClipSelection: true);
        timeline.RefreshDrawing();
    }
    internal void SelectClipForPointer(MultitrackTrack track, MultitrackClip? clip, bool toggle = false)
    {
        if (clip is null) { selectedClipIds.Clear(); SelectTrack(track); return; }
        HasEditRangeSelection = false;
        if (!toggle && !selectedClipIds.Contains(clip.Id)) selectedClipIds.Clear();
        if (toggle && !selectedClipIds.Add(clip.Id)) selectedClipIds.Remove(clip.Id);
        else selectedClipIds.Add(clip.Id);
        SelectTrack(track, clip, preserveClipSelection: true);
        if (!selectedClipIds.Contains(clip.Id))
        {
            var remaining = SelectedClips.LastOrDefault();
            if (remaining.Clip is not null) SelectTrack(remaining.Track, remaining.Clip, preserveClipSelection: true);
            else ActiveClip = null;
        }
        timeline.RefreshDrawing();
    }
    internal void RepeatSelectedPattern(int additionalBars)
    {
        if (project is null || SelectedClips.Count == 0 || additionalBars < 1) return;
        var selected = SelectedClips; var entries = ClipBatchOperations.Copy(project, selected);
        if (selected.Any(item => item.Track.IsInstrumentTrack)) return;
        var first = selected.Min(item => item.Clip.StartFrame);
        var end = selected.Max(item => item.Clip.StartFrame + (long)Math.Round(item.Clip.SourceFrameCount * item.Clip.DurationScale * project.SampleRate / item.Clip.Source.SampleRate));
        var bar = project.FramesPerBeat * 4;
        var span = (long)(Math.Ceiling((end - first) / bar) * bar);
        var target = project.Tracks[selected.Min(item => project.Tracks.ToList().IndexOf(item.Track))];
        ClipEditStarting?.Invoke();
        for (var index = 1; index <= additionalBars; index++) ClipBatchOperations.Paste(project, entries, target, checked(first + span * index));
        SetProject(project); ProjectChanged?.Invoke();
    }
}
