using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    string RenderEngine,
    float PeakLevel,
    bool IsSilent,
    string? RenderWarning);

public sealed record MidiTemplateImportPlan(
    double? DetectedBpm,
    double EffectiveBpm,
    IReadOnlyList<MidiTrackMatchUpdate> MatchedTracks,
    IReadOnlyList<string> IgnoredMidiTracks,
    IReadOnlyList<string> UnmatchedProjectTracks,
    IReadOnlyList<string> DiagnosticLines);

/// <summary>
/// Imports a multi-track Standard MIDI File into already-existing named tracks of a project
/// (e.g. a regular WaveBenchPro project used as a template with preconfigured VSTi tracks).
/// Existing VSTi plugins, presets, effect chains, gain, pan, and routing are strictly preserved.
/// </summary>
public static class MidiTemplateImporter
{
    public const float SilenceThreshold = 1e-5f;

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

        // Two-pass matching: Pass 1 = exact name match, Pass 2 = role-alias fallback for still-unmatched tracks
        var matchedTrackIds = new HashSet<Guid>();
        var trackAssignments = new Dictionary<int, MultitrackTrack>();

        for (int i = 0; i < midiTracks.Count; i++)
        {
            var midiNameKey = midiTracks[i].Name.Trim();
            if (tracksByName.TryGetValue(midiNameKey, out var exactTrack) && matchedTrackIds.Add(exactTrack.Id))
                trackAssignments[i] = exactTrack;
        }

        for (int i = 0; i < midiTracks.Count; i++)
        {
            if (trackAssignments.ContainsKey(i)) continue;
            var aliasMatch = FindRoleAliasTrack(midiTracks[i].Name, project.Tracks, matchedTrackIds);
            if (aliasMatch is not null && matchedTrackIds.Add(aliasMatch.Id))
                trackAssignments[i] = aliasMatch;
        }

        var matched = new List<MidiTrackMatchUpdate>();
        var ignored = new List<string>();
        var diagnostics = new List<string>();

        for (int i = 0; i < midiTracks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var midiTrack = midiTracks[i];
            if (!trackAssignments.TryGetValue(i, out var targetTrack))
            {
                ignored.Add(midiTrack.Name);
                var msg = $"[MidiTemplateImporter] Ignoriert: MIDI-Spur '{midiTrack.Name}' ({midiTrack.Notes.Count} Noten) – keine passende Spur im Projekt.";
                diagnostics.Add(msg);
                Trace.TraceInformation(msg);
                continue;
            }

            AudioDocument? renderedDoc = null;
            var renderedWithVst = false;
            string renderEngine = "Interner Fallback-Synth";
            string? warning = null;

            if (targetTrack.Instrument is not null)
            {
                if (vstRenderer is not null)
                {
                    try
                    {
                        renderedDoc = await vstRenderer(targetTrack, midiTrack.Notes, effectiveBpm, sampleRate).ConfigureAwait(false);
                        if (renderedDoc is not null)
                        {
                            renderedWithVst = true;
                            renderEngine = $"VST3: {targetTrack.Instrument.Name}";
                        }
                        else
                        {
                            warning = $"VST3 '{targetTrack.Instrument.Name}' nicht verfügbar oder leer – Fallback auf Interner Fallback-Synth.";
                        }
                    }
                    catch (Exception ex)
                    {
                        warning = $"VST3-Render für '{targetTrack.Name}' ({targetTrack.Instrument.Name}) fehlgeschlagen – Fallback auf Interner Fallback-Synth: {ex.Message}";
                        DiagnosticsLog.TraceCatch(ex, $"MidiTemplateImporter.VstRender.{targetTrack.Name}");
                    }
                }
                else
                {
                    warning = $"Kein VST3-Renderer übergeben für '{targetTrack.Instrument.Name}' – Fallback auf Interner Fallback-Synth.";
                }
            }

            if (renderedDoc is null)
            {
                renderedDoc = AudioDocument.FromSamples(midiTrack.Samples, midiTrack.Channels, midiTrack.SampleRate);
                renderedDoc.DisplayName = $"{targetTrack.Name} (MIDI).wav";
                renderEngine = "Interner Fallback-Synth";
            }

            float peak = ComputePeak(renderedDoc.Samples);
            bool isSilent = midiTrack.Notes.Count > 0 && peak < SilenceThreshold;
            if (isSilent)
            {
                var silenceWarn = $"STILLE (Peak 0.0) trotz {midiTrack.Notes.Count} MIDI-Noten gerendert!";
                warning = string.IsNullOrWhiteSpace(warning) ? silenceWarn : $"{warning} | {silenceWarn}";
            }

            string dbText = peak > 1e-6f ? $"{20.0 * Math.Log10(peak):0.0} dBFS" : "-inf dBFS";
            var diagLine = $"[MidiTemplateImporter] Spur '{targetTrack.Name}': {midiTrack.Notes.Count} Noten | Engine: {renderEngine} | Peak: {peak:0.000} ({dbText})"
                + (string.IsNullOrWhiteSpace(warning) ? "" : $" | WARNUNG: {warning}");
            diagnostics.Add(diagLine);
            if (!string.IsNullOrWhiteSpace(warning))
                Trace.TraceWarning(diagLine);
            else
                Trace.TraceInformation(diagLine);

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
                renderEngine,
                peak,
                isSilent,
                warning));
        }

        var unmatchedProjectTracks = project.Tracks
            .Where(t => !matchedTrackIds.Contains(t.Id))
            .Select(t => t.Name)
            .ToList();

        return new MidiTemplateImportPlan(detectedBpm, effectiveBpm, matched, ignored, unmatchedProjectTracks, diagnostics);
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
    /// Renders a track's MIDI notes synchronously on the caller's thread through its existing VST3
    /// plugin &amp; saved InstrumentState. Always normalizes to MIDI Channel 1 (0); for drum tracks,
    /// automatically retries MIDI Channel 10 (9) if Channel 1 produced silence.
    /// </summary>
    public static AudioDocument? RenderTrackWithExistingVstSync(
        MultitrackTrack track,
        IReadOnlyList<MidiNoteEvent> notes,
        double bpm,
        int sampleRate)
    {
        if (track.Instrument is not { } descriptor || !File.Exists(descriptor.Path) || notes.Count == 0)
            return null;

        var state = track.InstrumentState;
        var totalDuration = (float)Math.Max(1.0, notes.Max(n => n.StartSeconds + n.DurationSeconds) + 0.5);
        var isDrumTrack = track.Name.Contains("drum", StringComparison.OrdinalIgnoreCase)
            || track.Name.Contains("beat", StringComparison.OrdinalIgnoreCase)
            || track.Name.Contains("kit", StringComparison.OrdinalIgnoreCase);

        float[] rendered;
        if (VstInstrumentHosting.RequiresRealtimeBusHost(descriptor))
        {
            rendered = RenderViaMultiOut(descriptor, state, sampleRate, bpm, notes, totalDuration, isDrumTrack);
        }
        else
        {
            try
            {
                var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
                var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                using var plugin = module.CreatePlugin(classInfo, sampleRate, 1024);
                if (state is { Length: > 0 }) plugin.LoadState(state);

                // Always normalize to Channel 0 (MIDI Channel 1) first so single-track VST3 synths respond.
                rendered = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, notes, totalDuration, normalize: false, bpm: bpm, midiChannel: 0);
                var peak = ComputePeak(rendered);

                // For drum tracks: if MIDI Channel 1 produced silence, retry on GM Channel 10 (index 9).
                if (peak < SilenceThreshold && isDrumTrack)
                {
                    if (state is { Length: > 0 }) plugin.LoadState(state);
                    var retry = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, notes, totalDuration, normalize: false, bpm: bpm, midiChannel: 9);
                    if (ComputePeak(retry) > peak)
                        rendered = retry;
                }
            }
            catch (Exception ex) when (Vst3MultiOutRenderer.IsMultiOutBusError(ex))
            {
                rendered = RenderViaMultiOut(descriptor, state, sampleRate, bpm, notes, totalDuration, isDrumTrack);
            }
        }

        Vst3OfflineRenderer.NormalizePeak(rendered, 0.95f);
        var doc = AudioDocument.FromSamples(rendered, 2, sampleRate);
        doc.DisplayName = $"{track.Name} ({descriptor.Name}).wav";
        return doc;
    }

    private static float[] RenderViaMultiOut(
        Vst3InstrumentDescriptor descriptor,
        byte[]? state,
        int sampleRate,
        double bpm,
        IReadOnlyList<MidiNoteEvent> notes,
        float totalDuration,
        bool isDrumTrack)
    {
        using var session = Vst3MultiOutRenderer.OpenSession(descriptor.Path, descriptor.ClassInfo.ClassId);
        if (state is { Length: > 0 }) session.LoadState(state);
        int totalFrames = Math.Max(sampleRate / 2, (int)Math.Ceiling(totalDuration * sampleRate));
        var rendered = session.Render(sampleRate, bpm, notes, totalFrames, midiChannel: 0);
        var peak = ComputePeak(rendered);
        if (peak < SilenceThreshold && isDrumTrack)
        {
            if (state is { Length: > 0 }) session.LoadState(state);
            var retry = session.Render(sampleRate, bpm, notes, totalFrames, midiChannel: 9);
            if (ComputePeak(retry) > peak)
                rendered = retry;
        }
        return rendered;
    }

    private static MultitrackTrack? FindRoleAliasTrack(
        string midiTrackName,
        IReadOnlyList<MultitrackTrack> projectTracks,
        HashSet<Guid> alreadyMatchedIds)
    {
        var role = midiTrackName.Trim().ToLowerInvariant();
        string[] keywords = role switch
        {
            "drums" or "drum" => ["drum", "beat", "kit", "perc"],
            "bass" => ["bass", "sub"],
            "chords" or "chord" or "akkorde" => ["chord", "akkord", "piano", "keys", "harp", "synth", "epiano", "organ"],
            "pad" or "pads" => ["pad", "string", "flaeche", "fläche", "atmo", "choir"],
            "lead" or "melodie" or "melody" => ["lead", "melodie", "melody", "solo", "leslie", "vox", "vocal", "hook"],
            _ => Array.Empty<string>()
        };
        if (keywords.Length == 0) return null;

        foreach (var track in projectTracks)
        {
            if (alreadyMatchedIds.Contains(track.Id)) continue;
            var name = track.Name.Trim().ToLowerInvariant();
            if (keywords.Any(k => name.Contains(k, StringComparison.Ordinal)))
                return track;
        }
        return null;
    }

    public static Task<AudioDocument?> RenderTrackWithExistingVstAsync(
        MultitrackTrack track,
        IReadOnlyList<MidiNoteEvent> notes,
        double bpm,
        int sampleRate,
        CancellationToken cancellationToken = default)
    {
        if (track.Instrument is not { } descriptor || !File.Exists(descriptor.Path) || notes.Count == 0)
            return Task.FromResult<AudioDocument?>(null);

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return RenderTrackWithExistingVstSync(track, notes, bpm, sampleRate);
        }, cancellationToken);
    }

    public static float ComputePeak(ReadOnlySpan<float> samples)
    {
        float peak = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float a = MathF.Abs(samples[i]);
            if (a > peak) peak = a;
        }
        return peak;
    }
}
