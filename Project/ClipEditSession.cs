using System.IO;
using System.Text.Json;

namespace WaveBenchPro;

/// <summary>Isolated media editing; only Apply can replace the selected project placement.</summary>
internal sealed class ClipEditSession : IDisposable
{
    private readonly Guid projectId, trackId, clipId;
    private readonly AudioDocument originalSource;
    private readonly long originalVersion;
    private readonly string originalClipState;
    private bool adopted;
    private readonly ProjectFileFormat.View returnView;
    internal AudioDocument WorkingDocument { get; }
    internal bool HasChanges => WorkingDocument.ContentVersion != 0;
    internal bool WasApplied => adopted;
    internal Guid TrackId => trackId;
    internal Guid ClipId => clipId;
    internal Guid ProjectId => projectId;
    internal AudioDocument OriginalSource => originalSource;

    private ClipEditSession(MultitrackProject project, MultitrackTrack track, MultitrackClip clip, AudioDocument working)
    {
        projectId = project.Id; trackId = track.Id; clipId = clip.Id;
        originalSource = clip.Source; originalVersion = originalSource.ContentVersion;
        originalClipState = ClipState(clip); WorkingDocument = working;
        returnView = new(project.SelectionStart, project.SelectionEnd, project.CursorPosition,
            project.VerticalZoom, project.ViewportStart, project.ViewportFrames,
            project.LoopPlaybackEnabled, project.LoopStartFrame, project.LoopFrameCount, project.HorizontalZoom);
    }

    internal static async Task<ClipEditSession> OpenAsync(MultitrackProject project, MultitrackTrack track, MultitrackClip clip, CancellationToken token, string? cacheRoot = null)
    {
        if (!project.Tracks.Contains(track) || !track.Clips.Contains(clip))
            throw new InvalidOperationException("Bitte einen Audioclip wählen.");
        var state = ClipState(clip); var version = clip.Source.ContentVersion;
        var working = await AudioWorkingCopy.CreateAsync(clip.Source, token, cacheRoot, clip.SourceOffsetFrames, clip.SourceFrameCount);
        try
        {
            if (!track.Clips.Contains(clip) || version != clip.Source.ContentVersion || state != ClipState(clip))
                throw new InvalidOperationException("Der Clip wurde während des Öffnens verändert. Bitte erneut öffnen.");
            working.DisplayName = clip.DisplayName;
            return new(project, track, clip, working);
        }
        catch { working.Dispose(); throw; }
    }

    internal bool Apply(MultitrackProject project)
    {
        var (track, clip) = ValidateTarget(project);
        if (!HasChanges || AudioWorkingCopy.ContentEquals(originalSource, WorkingDocument, clip.SourceOffsetFrames, clip.SourceFrameCount)) return false;
        WorkingDocument.MarkModified();
        ClipOperations.Execute(project, new("replace", trackId, clipId, Source: WorkingDocument));
        adopted = true;
        return true;
    }

    private (MultitrackTrack Track, MultitrackClip Clip) ValidateTarget(MultitrackProject project)
    {
        var track = project.Tracks.FirstOrDefault(track => track.Id == trackId);
        var clip = track?.Clips.FirstOrDefault(clip => clip.Id == clipId);
        if (project.Id != projectId || track is null || clip is null || !ReferenceEquals(clip.Source, originalSource) ||
            originalSource.ContentVersion != originalVersion || originalClipState != ClipState(clip))
            throw new InvalidOperationException("Der ursprüngliche Clip wurde inzwischen verändert. Die Bearbeitung wurde nicht übernommen; die Kopie bleibt geöffnet.");
        return (track, clip);
    }

    internal void RestoreView(MultitrackProject project)
    {
        if (project.Id != projectId) return;
        project.SelectionStart = returnView.SelectionStart; project.SelectionEnd = returnView.SelectionEnd;
        project.CursorPosition = returnView.CursorFrame; project.VerticalZoom = returnView.VerticalZoom;
        project.ViewportStart = returnView.ViewportStart; project.ViewportFrames = returnView.ViewportFrames;
        project.HorizontalZoom = returnView.HorizontalZoom;
        project.LoopPlaybackEnabled = returnView.LoopPlaybackEnabled;
        project.LoopStartFrame = returnView.LoopStartFrame; project.LoopFrameCount = returnView.LoopFrameCount;
    }

    internal MultitrackProject RecoverySnapshot(MultitrackProject project)
    {
        ValidateTarget(project);
        var copy = project.Snapshot();
        var track = copy.Tracks.FirstOrDefault(t => t.Id == trackId);
        var clip = track?.Clips.FirstOrDefault(c => c.Id == clipId);
        if (copy.Id != projectId || track is null || clip is null)
            throw new InvalidOperationException("Clipbearbeitung kann diesem Projekt nicht mehr zugeordnet werden.");
        if (HasChanges) track.ReplacePlacement(clip, clip.CopyWithSource(WorkingDocument));
        return copy;
    }

    private static string ClipState(MultitrackClip clip) => JsonSerializer.Serialize(new
    {
        clip.Id,
        clip.StartFrame,
        clip.DurationScale,
        clip.SourceOffsetFrames,
        clip.SourceLengthFrames,
        clip.GainDb,
        clip.FadeInMs,
        clip.FadeOutMs,
        clip.Name,
        clip.ColorHex,
        clip.SourceBpm,
        clip.TargetBpm,
        clip.FollowProjectTempo
    });
    public void Dispose() { if (!adopted) WorkingDocument.Dispose(); }
}