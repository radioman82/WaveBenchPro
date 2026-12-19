namespace WellenEditor;

internal static class InstrumentAudioVersions
{
    /// <summary>A full instrument render is never copied over every edited fragment.</summary>
    internal static MultitrackTrack Apply(MultitrackProject project, MultitrackTrack original,
        AudioDocument rendered, bool preserveOriginal)
    {
        if (!project.Tracks.Contains(original)) throw new InvalidOperationException("Spur gehört nicht zum Projekt.");
        var start = original.Clips.Count == 0 ? 0 : original.Clips.Min(c => c.StartFrame);
        var target = original;
        if (preserveOriginal)
        {
            target = project.AddEmptyTrack();
            target.Name = original.Name + " – neue Version";
            target.Gain = original.Gain; target.Pan = original.Pan;
            target.SetEffects(original.Effects.Select(e => e with { VstState = e.VstState?.ToArray() }));
            target.EffectsBypassed = original.EffectsBypassed;
            target.Instrument = original.Instrument; target.MissingInstrument = original.MissingInstrument;
            target.InstrumentState = original.InstrumentState?.ToArray();
            target.InstrumentPattern = original.InstrumentPattern;
            target.InstrumentCustomNotes = original.InstrumentCustomNotes;
            target.InstrumentBpm = original.InstrumentBpm;
            target.Solo = original.Solo;
            original.Solo = false; original.Muted = true;
        }
        target.ReplaceClip(rendered, start);
        return target;
    }
}
