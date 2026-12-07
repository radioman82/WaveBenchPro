namespace WellenEditor;

/// <summary>GUI and MCP share target validation, audio rendering and mutation semantics.</summary>
internal static class ClipOperations
{
    internal sealed record Request(string Action, Guid TrackId, Guid ClipId, long? Frame = null,
        double? DurationScale = null, AudioDocument? Source = null, double? GainDb = null,
        double? FadeInMs = null, double? FadeOutMs = null, long? SourceOffset = null, long? SourceLength = null);
    internal sealed record Result(Guid OperationId, Guid ProjectId, Guid TrackId, Guid ClipId,
        string Action, long SourceVersion, long ResultVersion, string Scope, string Status,
        IReadOnlyList<AudioDocument> Documents);

    internal static Result Execute(MultitrackProject project, Request request)
    {
        var track = project.Tracks.FirstOrDefault(t => t.Id == request.TrackId)
            ?? throw new InvalidOperationException("Zielspur gehört nicht zum Projekt.");
        var clip = track.Clips.FirstOrDefault(c => c.Id == request.ClipId)
            ?? throw new InvalidOperationException("Zielclip gehört nicht zur Spur.");
        var version = clip.Source.ContentVersion;
        var documents = new List<AudioDocument>();
        switch (request.Action)
        {
            case "split":
                var parts = ClipEditing.Split(track, clip, request.Frame ?? throw new ArgumentException("Schnittposition fehlt."));
                documents.Add(parts.Left); documents.Add(parts.Right); break;
            case "move":
                var frame = request.Frame ?? throw new ArgumentException("Zielposition fehlt.");
                if (frame < 0) throw new ArgumentOutOfRangeException(nameof(request.Frame));
                clip.StartFrame = frame; break;
            case "delete": track.RemoveClip(clip); break;
            case "duplicate":
                var destination = request.Frame ?? checked(clip.StartFrame + (long)Math.Round(clip.SourceFrameCount * clip.DurationScale * project.SampleRate / clip.Source.SampleRate));
                if (destination < 0) throw new ArgumentOutOfRangeException(nameof(request.Frame));
                track.InsertClip(clip.CopyAt(destination)); break;
            case "stretch":
                var scale = request.DurationScale ?? throw new ArgumentException("Dauerfaktor fehlt.");
                if (!double.IsFinite(scale) || scale <= 0 || scale > 100) throw new ArgumentOutOfRangeException(nameof(request.DurationScale));
                clip.DurationScale = scale; break;
            case "replace":
                var source = request.Source ?? throw new ArgumentException("Neue Medienversion fehlt.");
                track.ReplacePlacement(clip, clip.CopyWithSource(source)); break;
            case "parameters":
                if (request.GainDb is { } gain && (!double.IsFinite(gain) || gain < -60 || gain > 24) ||
                    request.FadeInMs is { } fadeIn && (!double.IsFinite(fadeIn) || fadeIn < 0 || fadeIn > 600000) ||
                    request.FadeOutMs is { } fadeOut && (!double.IsFinite(fadeOut) || fadeOut < 0 || fadeOut > 600000))
                    throw new ArgumentOutOfRangeException(nameof(request));
                if (request.GainDb.HasValue) clip.GainDb = request.GainDb.Value;
                if (request.FadeInMs.HasValue) clip.FadeInMs = request.FadeInMs.Value;
                if (request.FadeOutMs.HasValue) clip.FadeOutMs = request.FadeOutMs.Value;
                break;
            case "trim":
                var offset = request.SourceOffset ?? throw new ArgumentException("Quellanfang fehlt.");
                var length = request.SourceLength ?? throw new ArgumentException("Quelllänge fehlt.");
                if (offset < 0 || length <= 0 || offset > clip.Source.FrameCount || length > clip.Source.FrameCount - offset)
                    throw new ArgumentOutOfRangeException(nameof(request.SourceOffset), "Trim muss innerhalb der Quelle liegen.");
                var start = checked(clip.StartFrame + (long)Math.Round((offset - clip.SourceOffsetFrames) * clip.DurationScale * project.SampleRate / clip.Source.SampleRate));
                clip.SourceOffsetFrames = offset; clip.SourceLengthFrames = length; clip.StartFrame = Math.Max(0, start);
                break;
            case "crossfade":
                var next = track.Clips.Where(c => c.StartFrame > clip.StartFrame).OrderBy(c => c.StartFrame).FirstOrDefault()
                    ?? throw new InvalidOperationException("Auf dieser Spur folgt kein zweiter Clip.");
                var milliseconds = request.FadeOutMs ?? throw new ArgumentException("Überblenddauer fehlt.");
                if (!double.IsFinite(milliseconds) || milliseconds <= 0 || milliseconds > 600000) throw new ArgumentOutOfRangeException(nameof(request.FadeOutMs));
                var overlap = (long)Math.Round(milliseconds * project.SampleRate / 1000);
                var clipFrames = (long)Math.Round(clip.SourceFrameCount * clip.DurationScale * project.SampleRate / clip.Source.SampleRate);
                var nextFrames = (long)Math.Round(next.SourceFrameCount * next.DurationScale * project.SampleRate / next.Source.SampleRate);
                if (overlap < 1 || overlap >= clipFrames || overlap >= nextFrames) throw new ArgumentOutOfRangeException(nameof(request.FadeOutMs), "Überblendung muss kürzer als beide Clips sein.");
                next.StartFrame = checked(clip.StartFrame + clipFrames - overlap);
                clip.FadeOutMs = milliseconds; next.FadeInMs = milliseconds;
                break;
            default: throw new ArgumentException("Unbekannte Clipoperation: " + request.Action);
        }
        return new(Guid.NewGuid(), project.Id, track.Id, clip.Id, request.Action, version,
            request.Source?.ContentVersion ?? documents.FirstOrDefault()?.ContentVersion ?? clip.Source.ContentVersion,
            request.Action == "crossfade" ? "clip_pair" : "selected_clip", "applied", documents);
    }
}
