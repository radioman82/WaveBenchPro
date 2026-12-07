using System.Text.Json;

namespace WellenEditor;

/// <summary>Session history for project structure, inserts and immutable media references.</summary>
internal sealed class ProjectHistory
{
    private readonly Stack<MultitrackProject> undo = new();
    private readonly Stack<MultitrackProject> redo = new();
    private MultitrackProject? baseline;
    private string? signature;
    internal bool CanUndo => undo.Count > 0;
    internal bool CanRedo => redo.Count > 0;

    internal void Reset(MultitrackProject project)
    { undo.Clear(); redo.Clear(); baseline = project.Snapshot(); signature = Signature(project); }

    internal void Record(MultitrackProject project)
    {
        if (baseline is null || baseline.Id != project.Id) { Reset(project); return; }
        var current = Signature(project);
        if (current != signature) { undo.Push(baseline); redo.Clear(); }
        baseline = project.Snapshot(); signature = current;
    }

    internal MultitrackProject Undo(MultitrackProject current)
    {
        Record(current);
        if (!CanUndo) return current;
        redo.Push(current.Snapshot());
        return Adopt(undo.Pop());
    }
    internal MultitrackProject Redo(MultitrackProject current)
    {
        if (!CanRedo) return current;
        undo.Push(current.Snapshot());
        return Adopt(redo.Pop());
    }
    private MultitrackProject Adopt(MultitrackProject project)
    { baseline = project.Snapshot(); signature = Signature(project); return project; }

    internal bool Retains(AudioDocument source) => undo.Concat(redo).Append(baseline)
        .Where(project => project is not null).Any(project => project!.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, source))));

    private static string Signature(MultitrackProject project) => JsonSerializer.Serialize(new
    {
        project.Id, project.SampleRate, project.Bpm, project.Metadata,
        Tracks = project.Tracks.Select(track => new
        {
            track.Id, track.Name, track.Gain, track.Pan, track.Muted, track.Solo, track.EffectsBypassed,
            track.Instrument, track.MissingInstrument, track.InstrumentState, track.InstrumentPattern, track.InstrumentCustomNotes, track.InstrumentBpm,
            Effects = track.Effects,
            Clips = track.Clips.Select(clip => new
            {
                clip.Id, Source = project.SourceId(clip.Source), clip.StartFrame, clip.DurationScale, clip.SourceOffsetFrames, clip.SourceLengthFrames,
                clip.Name, clip.ColorHex, clip.GainDb, clip.FadeInMs, clip.FadeOutMs,
                clip.SourceBpm, clip.TargetBpm, clip.FollowProjectTempo
            })
        }),
        project.MasterEffects, project.MasterEffectsBypassed, project.Markers
    });
}
