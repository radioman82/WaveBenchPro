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

    private static string Signature(MultitrackProject project)
    {
        var sb = new System.Text.StringBuilder(512);
        sb.Append(project.Id).Append('|').Append(project.SampleRate).Append('|').Append(project.Bpm).Append('|');
        sb.Append(project.MasterEffectsBypassed ? '1' : '0').Append('|');
        sb.Append(project.Markers.Count).Append(':');
        foreach (var m in project.Markers)
        {
            sb.Append(m.Id).Append(',').Append(m.Frame).Append(',').Append(m.Name).Append(';');
        }
        sb.Append('|').Append(project.MasterEffects.Length).Append(':');
        foreach (var e in project.MasterEffects)
        {
            AppendEffect(sb, e);
        }
        sb.Append('|').Append(project.Tracks.Count).Append(':');
        foreach (var t in project.Tracks)
        {
            sb.Append(t.Id).Append(',').Append(t.Name).Append(',').Append(t.Gain).Append(',').Append(t.Pan).Append(',')
              .Append(t.Muted ? '1' : '0').Append(',').Append(t.Solo ? '1' : '0').Append(',')
              .Append(t.EffectsBypassed ? '1' : '0').Append(',').Append(t.Instrument?.Path).Append(',')
              .Append(t.InstrumentState is null ? 0 : Fnv(t.InstrumentState)).Append(',')
              .Append(t.InstrumentPattern).Append(',').Append(t.InstrumentBpm).Append(',')
              .Append(t.InstrumentCustomNotes is null ? 0 : Fnv(t.InstrumentCustomNotes)).Append(',')
              .Append(t.Effects.Length).Append('[');
            foreach (var te in t.Effects)
            {
                AppendEffect(sb, te);
            }
            sb.Append(']').Append(t.Clips.Count).Append('{');
            foreach (var c in t.Clips)
            {
                sb.Append(c.Id).Append(',').Append(project.SourceId(c.Source)).Append(',')
                  .Append(c.StartFrame).Append(',').Append(c.DurationScale).Append(',')
                  .Append(c.SourceOffsetFrames).Append(',').Append(c.SourceLengthFrames).Append(',')
                  .Append(c.GainDb).Append(',').Append(c.FadeInMs).Append(',').Append(c.FadeOutMs).Append(',')
                  .Append(c.SourceBpm).Append(',').Append(c.TargetBpm).Append(',')
                  .Append(c.FollowProjectTempo ? '1' : '0').Append(',')
                  .Append(c.Name is null ? 0 : Fnv(c.Name)).Append(',')
                  .Append(c.ColorHex is null ? 0 : Fnv(c.ColorHex)).Append(';');
            }
            sb.Append('}');
        }
        return sb.ToString();
    }

    /// <summary>Appends the identity-relevant fields of one insert slot without serializing plugin state.</summary>
    private static void AppendEffect(System.Text.StringBuilder sb, TrackEffectSlot effect)
    {
        sb.Append(effect.Id).Append(':').Append(effect.Kind).Append(':')
          .Append(effect.Enabled ? '1' : '0').Append(':')
          .Append(effect.Settings).Append(':')
          .Append(effect.Vst?.Path).Append(':')
          .Append(effect.VstState is null ? 0 : Fnv(effect.VstState));
    }

    /// <summary>Stable FNV-1a hash of a byte payload (state blobs and note text), used instead of full serialization.</summary>
    private static uint Fnv(string text) => Fnv(System.Text.Encoding.UTF8.GetBytes(text));

    private static uint Fnv(byte[] bytes)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var b in bytes) { hash ^= b; hash *= 16777619u; }
            return hash;
        }
    }
}
