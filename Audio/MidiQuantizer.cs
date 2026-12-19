namespace WellenEditor;

/// <summary>Richtet MIDI-Noten und Audio-Clips am musikalischen Taktraster aus.</summary>
internal static class MidiQuantizer
{
    public static List<MidiNoteEvent> QuantizeNotes(IReadOnlyList<MidiNoteEvent> notes, double bpm, double gridBeats)
    {
        ArgumentNullException.ThrowIfNull(notes);
        var safeBpm = Math.Clamp(double.IsFinite(bpm) && bpm > 0 ? bpm : 120.0, 20.0, 400.0);
        var safeGrid = Math.Clamp(double.IsFinite(gridBeats) && gridBeats > 0 ? gridBeats : 0.25, 0.0625, 4.0);
        var gridSeconds = (60.0 / safeBpm) * safeGrid;

        return notes
            .Select(note =>
            {
                var snapped = Math.Max(0.0, Math.Round(note.StartSeconds / gridSeconds) * gridSeconds);
                return note with { StartSeconds = snapped };
            })
            .OrderBy(note => note.StartSeconds)
            .ToList();
    }

    public static IReadOnlyList<(Guid ClipId, long StartFrame)> QuantizeClipStarts(MultitrackTrack track, double framesPerBeat, double gridBeats)
    {
        ArgumentNullException.ThrowIfNull(track);
        var safeGrid = Math.Clamp(double.IsFinite(gridBeats) && gridBeats > 0 ? gridBeats : 0.25, 0.0625, 4.0);
        var gridFrames = Math.Max(1.0, framesPerBeat * safeGrid);

        return track.Clips
            .Select(clip => (clip.Id, Math.Max(0L, (long)Math.Round(Math.Round(clip.StartFrame / gridFrames) * gridFrames))))
            .ToArray();
    }

    public static string GridLabel(double gridBeats) => gridBeats switch
    {
        >= 0.99 => "1/4",
        >= 0.49 => "1/8",
        >= 0.24 => "1/16",
        _ => "1/32"
    };
}
