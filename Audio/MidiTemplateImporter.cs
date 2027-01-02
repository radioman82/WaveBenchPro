using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WaveBenchPro;

public sealed record MidiTrackMatchUpdate(
    Guid TrackId,
    string TrackName,
    string MidiTrackName,
    int NoteCount,
    string CustomNotesJson,
    double Bpm,
    AudioDocument RenderedAudio,
    bool RenderedWithVst,
    string? RenderWarning);

public sealed record MidiTemplateImportPlan(
    double? DetectedBpm,
    double EffectiveBpm,
    IReadOnlyList<MidiTrackMatchUpdate> MatchedTracks,
    IReadOnlyList<string> IgnoredMidiTracks,
    IReadOnlyList<string> UnmatchedProjectTracks);

/// <summary>
/// Imports a multi-track Standard MIDI File into already-existing named tracks of a project
/// (e.g. a regular WaveBenchPro project used as a template with preconfigured VSTi tracks).
/// Existing VSTi plugins, presets, effect chains, gain, pan, and routing are strictly preserved.
/// </summary>
public static class MidiTemplateImporter
{
    public static async Task<MidiTemplateImportPlan> PrepareAsync(
        MultitrackProject project,
        string midiPath,
        Func<MultitrackTrack, IReadOnlyList<MidiNoteEvent>, double, int, Task<AudioDocument?>>? vstRenderer = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(midiPath);
        if (!File.Exists(midiPath))
            throw new FileNotFoundException($"MIDI-Datei nicht gefunden: {midiPath}", midiPath);

        var sampleRate = project.SampleRate > 0 ? project.SampleRate : MidiAudioRenderer.DefaultSampleRate;
        var midiTracks = await Task.Run(() => MidiAudioRenderer.RenderTracks(midiPath, sampleRate), cancellationToken).ConfigureAwait(false);

        var detectedBpm = midiTracks.Select(t => t.DetectedBpm).FirstOrDefault(b => b.HasValue);
        if (detectedBpm is { } rawBpm && (!double.IsFinite(rawBpm) || rawBpm is < 30 or > 300))
            detectedBpm = null;
        var effectiveBpm = detectedBpm ?? (project.Bpm is >= 30 and <= 300 ? project.Bpm : 120.0);

        // Map existing project tracks by normalized (trimmed, case-insensitive) name
        var tracksByName = new Dictionary<string, MultitrackTrack>(StringComparer.OrdinalIgnoreCase);
        foreach (var track in project.Tracks)
        {
            var key = track.Name.Trim();
            if (!string.IsNullOrEmpty(key) && !tracksByName.ContainsKey(key))
                tracksByName[key] = track;
        }

        var matched = new List<MidiTrackMatchUpdate>();
        var ignored = new List<string>();
        var matchedTrackIds = new HashSet<Guid>();

        foreach (var midiTrack in midiTracks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var midiNameKey = midiTrack.Name.Trim();
            if (!tracksByName.TryGetValue(midiNameKey, out var targetTrack))
            {
                ignored.Add(midiTrack.Name);
                System.Diagnostics.Trace.TraceInformation($"[MidiTemplateImporter] Ignoriere MIDI-Spur '{midiTrack.Name}' (keine passende Spur im Projekt).");
                continue;
            }

            AudioDocument? renderedDoc = null;
            var renderedWithVst = false;
            string? warning = null;

            if (targetTrack.Instrument is not null && vstRenderer is not null)
            {
                try
                {
                    renderedDoc = await vstRenderer(targetTrack, midiTrack.Notes, effectiveBpm, sampleRate).ConfigureAwait(false);
                    renderedWithVst = renderedDoc is not null;
                }
                catch (Exception ex)
                {
                    warning = $"VST3-Render für '{targetTrack.Name}' ({targetTrack.Instrument.Name}) fehlgeschlagen, Fallback auf internen MIDI-Synth: {ex.Message}";
                    DiagnosticsLog.TraceCatch(ex, $"MidiTemplateImporter.VstRender.{targetTrack.Name}");
                }
            }

            if (renderedDoc is null)
            {
                renderedDoc = AudioDocument.FromSamples(midiTrack.Samples, midiTrack.Channels, midiTrack.SampleRate);
                renderedDoc.DisplayName = $"{targetTrack.Name} (MIDI).wav";
            }

            matchedTrackIds.Add(targetTrack.Id);
            matched.Add(new MidiTrackMatchUpdate(
                targetTrack.Id,
                targetTrack.Name,
                midiTrack.Name,
                midiTrack.Notes.Count,
                midiTrack.CustomNotesJson,
                effectiveBpm,
                renderedDoc,
                renderedWithVst,
                warning));
        }

        var unmatchedProjectTracks = project.Tracks
            .Where(t => !matchedTrackIds.Contains(t.Id))
            .Select(t => t.Name)
            .ToList();

        return new MidiTemplateImportPlan(detectedBpm, effectiveBpm, matched, ignored, unmatchedProjectTracks);
    }

    /// <summary>
    /// Applies a prepared import plan to the project: updates project BPM (if MIDI had SetTempo)
    /// and replaces only MIDI notes + clips on matched tracks while keeping all VSTi plugins,
    /// presets, effects, volume, pan, mute/solo, and routing intact.
    /// </summary>
    public static void ApplyToProject(MultitrackProject project, MidiTemplateImportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(plan);

        if (plan.DetectedBpm is { } bpm && double.IsFinite(bpm) && bpm is >= 30 and <= 300)
            project.SetBpm(bpm);

        foreach (var update in plan.MatchedTracks)
        {
            var track = project.Tracks.FirstOrDefault(t => t.Id == update.TrackId);
            if (track is null) continue;

            // Strictly preserve Instrument, MissingInstrument, InstrumentState, Effects, EffectsBypassed, Gain, Pan, Muted, Solo, Name.
            track.InstrumentCustomNotes = update.CustomNotesJson;
            track.InstrumentPattern = InstrumentPattern.CustomNotes;
            track.InstrumentBpm = update.Bpm;
            track.ReplaceClip(update.RenderedAudio, 0);
        }
    }

    /// <summary>
    /// Default offline VST3 renderer for headless/MCP use (renders notes through the track's existing VST3 &amp; saved preset).
    /// </summary>
    public static Task<AudioDocument?> RenderTrackWithExistingVstAsync(
        MultitrackTrack track,
        IReadOnlyList<MidiNoteEvent> notes,
        double bpm,
        int sampleRate,
        CancellationToken cancellationToken = default)
    {
        if (track.Instrument is not { } descriptor || !File.Exists(descriptor.Path) || notes.Count == 0)
            return Task.FromResult<AudioDocument?>(null);

        var state = track.InstrumentState;
        var totalDuration = (float)Math.Max(1.0, notes.Max(n => n.StartSeconds + n.DurationSeconds) + 0.5);

        return Task.Run<AudioDocument?>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
            using var plugin = module.CreatePlugin(classInfo, sampleRate, 1024);
            if (state is { Length: > 0 }) plugin.LoadState(state);
            var rendered = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, notes, totalDuration);
            Vst3OfflineRenderer.NormalizePeak(rendered);
            var doc = AudioDocument.FromSamples(rendered, 2, sampleRate);
            doc.DisplayName = $"{track.Name} ({descriptor.Name}).wav";
            return doc;
        }, cancellationToken);
    }
}
