namespace WaveBenchPro;

/// <summary>Shared split path for edited audio and timeline clips; inserts remain on the track.</summary>
internal static class ClipEditing
{
    internal sealed record RangeRemoval(int AffectedClips, IReadOnlyList<AudioDocument> Documents);

    /// <summary>Split-delete in project frames: keep the gap and all other clip positions.</summary>
    internal static RangeRemoval RemoveRange(MultitrackTrack track, long start, long end)
    {
        if (start < 0 || end <= start) throw new ArgumentOutOfRangeException(nameof(start));
        // Every placement has an AudioDocument, including cached VSTi renders.
        // Editing that audio does not alter the track's instrument or MIDI data.
        var plan = new List<(MultitrackClip Original, List<MultitrackClip> Remaining)>();
        var documents = new List<AudioDocument>();
        try
        {
            foreach (var clip in track.Clips)
            {
                var frames = (long)Math.Round(clip.SourceFrameCount * clip.DurationScale * track.ProjectSampleRate / clip.Source.SampleRate);
                var clipEnd = checked(clip.StartFrame + frames);
                var from = Math.Max(start, clip.StartFrame); var to = Math.Min(end, clipEnd);
                if (from >= to) continue;
                var remaining = new List<MultitrackClip>();
                plan.Add((clip, remaining));
                if (from == clip.StartFrame && to == clipEnd) continue;
                if (frames * 8d > 128 * 1024 * 1024 || clip.SourceFrameCount * (double)clip.Source.Channels * 4 > 128 * 1024 * 1024)
                    throw new NotSupportedException("Dieser Clip ist für die Bereichsbearbeitung zu groß (128 MiB). Bitte einen kürzeren Clip verwenden.");
                var audio = MultitrackWaveProvider.PrepareClip(clip, track.ProjectSampleRate);
                void Keep(int firstSample, int sampleCount, long position, string suffix)
                {
                    if (sampleCount <= 0) return;
                    var document = AudioDocument.FromSamples(audio.AsSpan(firstSample, sampleCount).ToArray(), 2, track.ProjectSampleRate);
                    document.DisplayName = clip.DisplayName + suffix; document.MarkModified(); documents.Add(document);
                    var tempo = clip.SourceBpm / clip.DurationScale;
                    remaining.Add(new MultitrackClip(document, position)
                    {
                        Name = document.DisplayName,
                        ColorHex = clip.ColorHex,
                        SourceBpm = tempo is >= 30 and <= 300 ? tempo : null,
                        TargetBpm = tempo is >= 30 and <= 300 ? tempo : null,
                        FollowProjectTempo = clip.FollowProjectTempo && tempo is >= 30 and <= 300
                    });
                }
                Keep(0, checked((int)(from - clip.StartFrame) * 2), clip.StartFrame, " (links)");
                var rightOffset = checked((int)(to - clip.StartFrame) * 2);
                Keep(rightOffset, audio.Length - rightOffset, to, " (rechts)");
            }
        }
        catch { foreach (var document in documents) document.Dispose(); throw; }
        foreach (var item in plan)
        {
            track.RemoveClip(item.Original);
            foreach (var clip in item.Remaining) track.InsertClip(clip);
        }
        return new(plan.Count, documents);
    }

    internal static (AudioDocument Left, AudioDocument Right) Split(MultitrackTrack track, MultitrackClip clip, long atFrame)
    {
        if (!track.Clips.Contains(clip))
            throw new InvalidOperationException("Bitte einen Audioclip dieser Spur auswählen.");
        var frames = (long)Math.Round(clip.SourceFrameCount * clip.DurationScale * track.ProjectSampleRate / clip.Source.SampleRate);
        var split = atFrame - clip.StartFrame;
        if (split <= 0 || split >= frames) throw new ArgumentOutOfRangeException(nameof(atFrame), "Der Cursor muss innerhalb des Clips liegen.");
        if (frames * 8d > 128 * 1024 * 1024 || clip.SourceFrameCount * (double)clip.Source.Channels * 4 > 128 * 1024 * 1024)
            throw new NotSupportedException("Dieser Clip ist für das Teilen mit gesichertem Klangverlauf zu groß (128 MiB). Bitte einen kürzeren Bereich verwenden.");
        // Render the clip's dry audio exactly once, including stretch and fades, then
        // split the result. Track/master inserts are intentionally not baked here.
        var audio = MultitrackWaveProvider.PrepareClip(clip, track.ProjectSampleRate);
        var offset = checked((int)split * 2);
        var left = AudioDocument.FromSamples(audio[..offset], 2, track.ProjectSampleRate);
        var right = AudioDocument.FromSamples(audio[offset..], 2, track.ProjectSampleRate);
        left.DisplayName = clip.DisplayName + " (Teil 1)"; right.DisplayName = clip.DisplayName + " (Teil 2)";
        left.MarkModified(); right.MarkModified();
        track.RemoveClip(clip);
        var renderedTempo = clip.SourceBpm / clip.DurationScale;
        MultitrackClip Part(AudioDocument source, long position) => new(source, position)
        {
            Name = source.DisplayName,
            ColorHex = clip.ColorHex,
            SourceBpm = renderedTempo is >= 30 and <= 300 ? renderedTempo : null,
            TargetBpm = renderedTempo is >= 30 and <= 300 ? renderedTempo : null,
            FollowProjectTempo = clip.FollowProjectTempo && renderedTempo is >= 30 and <= 300
        };
        track.InsertClip(Part(left, clip.StartFrame));
        track.InsertClip(Part(right, atFrame));
        return (left, right);
    }
}