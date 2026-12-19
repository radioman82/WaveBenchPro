namespace WellenEditor;

internal static class ClipBatchOperations
{
    internal sealed record Entry(int RelativeTrack, MultitrackClip Clip);
    internal static Entry[] Copy(MultitrackProject project, IReadOnlyList<(MultitrackTrack Track, MultitrackClip Clip)> selected)
    {
        if (selected.Count == 0) return [];
        foreach (var item in selected)
            if (!project.Tracks.Contains(item.Track) || !item.Track.Clips.Contains(item.Clip)) throw new InvalidOperationException("Clipauswahl gehört nicht zum Projekt.");
        var firstTrack = selected.Min(item => project.Tracks.ToList().IndexOf(item.Track));
        var firstFrame = selected.Min(item => item.Clip.StartFrame);
        return selected.Select(item => new Entry(project.Tracks.ToList().IndexOf(item.Track) - firstTrack, item.Clip.CopyAt(item.Clip.StartFrame - firstFrame))).ToArray();
    }
    internal static IReadOnlyList<(MultitrackTrack Track, MultitrackClip Clip)> Paste(MultitrackProject project, IReadOnlyList<Entry> entries, MultitrackTrack? target, long frame)
    {
        if (entries.Count == 0) return [];
        if (frame < 0 || target is not null && !project.Tracks.Contains(target)) throw new ArgumentException("Ungültiges Einfügeziel.");
        var row = target is null ? project.Tracks.Count : project.Tracks.ToList().IndexOf(target);
        foreach (var entry in entries)
        {
            if (entry.RelativeTrack < 0) throw new ArgumentException("Ungültiger Spurabstand.");
            _ = checked(frame + entry.Clip.StartFrame);
            var destination = row + entry.RelativeTrack;
            if (destination < project.Tracks.Count && project.Tracks[destination].IsInstrumentTrack)
                throw new InvalidOperationException("Audioclips bitte auf Audiospuren einfügen.");
        }
        var result = new List<(MultitrackTrack, MultitrackClip)>();
        foreach (var entry in entries)
        {
            while (project.Tracks.Count <= row + entry.RelativeTrack) project.AddEmptyTrack();
            var track = project.Tracks[row + entry.RelativeTrack]; var clip = entry.Clip.CopyAt(checked(frame + entry.Clip.StartFrame));
            track.InsertClip(clip); result.Add((track, clip));
        }
        return result;
    }
    internal static void Move(IReadOnlyList<(MultitrackClip Clip, long OriginalFrame)> entries, long delta)
    {
        if (entries.Count == 0) return;
        delta = Math.Max(delta, -entries.Min(item => item.OriginalFrame));
        var positions = entries.Select(item => checked(item.OriginalFrame + delta)).ToArray();
        for (var index = 0; index < entries.Count; index++) entries[index].Clip.StartFrame = positions[index];
    }
}
