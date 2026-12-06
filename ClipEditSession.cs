using System.IO;
using System.Text.Json;
using NAudio.Wave;

namespace WellenEditor;

/// <summary>Isolated media editing; only Apply can replace the selected project placement.</summary>
internal sealed class ClipEditSession : IDisposable
{
    private readonly Guid projectId, trackId, clipId;
    private readonly AudioDocument originalSource;
    private readonly long originalVersion;
    private readonly string originalClipState;
    private bool adopted;
    internal AudioDocument WorkingDocument { get; }
    internal bool HasChanges => WorkingDocument.ContentVersion != 0;
    internal bool WasApplied => adopted;
    internal Guid TrackId => trackId;
    internal Guid ClipId => clipId;

    private ClipEditSession(MultitrackProject project, MultitrackTrack track, MultitrackClip clip, AudioDocument working)
    {
        projectId = project.Id; trackId = track.Id; clipId = clip.Id;
        originalSource = clip.Source; originalVersion = originalSource.ContentVersion;
        originalClipState = ClipState(clip); WorkingDocument = working;
    }

    internal static async Task<ClipEditSession> OpenAsync(MultitrackProject project, MultitrackTrack track, MultitrackClip clip, CancellationToken token, string? cacheRoot = null)
    {
        if (!project.Tracks.Contains(track) || !track.Clips.Contains(clip) || track.IsInstrumentTrack)
            throw new InvalidOperationException("Bitte einen Audioclip wählen. MIDI zunächst als Audio rendern.");
        var state = ClipState(clip); var version = clip.Source.ContentVersion;
        using var snapshot = clip.Source.CaptureProjectSource();
        if (snapshot.FrameCount * (double)snapshot.Channels * 4 > uint.MaxValue - 1024d)
            throw new NotSupportedException("Die Bearbeitungskopie überschreitet das WAV-Limit.");
        var directory = Path.Combine(cacheRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "ClipEdits"), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "working.wav");
        try
        {
            await Task.Run(() =>
            {
                using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(snapshot.SampleRate, snapshot.Channels));
                var samples = new float[4096 * snapshot.Channels];
                for (long position = 0; position < snapshot.FrameCount;)
                {
                    token.ThrowIfCancellationRequested();
                    var count = (int)Math.Min(4096, snapshot.FrameCount - position);
                    if (snapshot.ReadFrames(position, samples, 0, count) != count) throw new EndOfStreamException("Bearbeitungskopie unvollständig.");
                    writer.WriteSamples(samples, 0, count * snapshot.Channels); position += count;
                }
            }, token);
            token.ThrowIfCancellationRequested();
            if (!track.Clips.Contains(clip) || version != clip.Source.ContentVersion || state != ClipState(clip))
                throw new InvalidOperationException("Der Clip wurde während des Öffnens verändert. Bitte erneut öffnen.");
            var working = AudioDocument.Load(path);
            working.DisplayName = clip.DisplayName + " (Bearbeitung)";
            working.OwnTemporaryMedia(() => Cleanup(path, directory));
            return new(project, track, clip, working);
        }
        catch { Cleanup(path, directory); throw; }
    }

    internal bool Apply(MultitrackProject project)
    {
        var track = project.Tracks.FirstOrDefault(track => track.Id == trackId);
        var clip = track?.Clips.FirstOrDefault(clip => clip.Id == clipId);
        if (project.Id != projectId || track is null || clip is null || !ReferenceEquals(clip.Source, originalSource) ||
            originalSource.ContentVersion != originalVersion || originalClipState != ClipState(clip))
            throw new InvalidOperationException("Der ursprüngliche Clip wurde inzwischen verändert. Die Bearbeitung wurde nicht übernommen; die Kopie bleibt geöffnet.");
        if (!HasChanges) return false;
        WorkingDocument.MarkModified();
        var replacement = clip.CopyWithSource(WorkingDocument);
        track.ReplacePlacement(clip, replacement);
        adopted = true;
        return true;
    }

    private static string ClipState(MultitrackClip clip) => JsonSerializer.Serialize(new
    {
        clip.Id, clip.StartFrame, clip.DurationScale, clip.GainDb, clip.FadeInMs, clip.FadeOutMs,
        clip.Name, clip.ColorHex, clip.SourceBpm, clip.TargetBpm, clip.FollowProjectTempo
    });
    private static void Cleanup(string path, string directory)
    {
        // Only the exact private file/directory created by this session is removed.
        try { File.Delete(path); Directory.Delete(directory, false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    public void Dispose() { if (!adopted) WorkingDocument.Dispose(); }
}
