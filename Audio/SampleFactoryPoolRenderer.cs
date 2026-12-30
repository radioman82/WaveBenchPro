using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace WaveBenchPro;

/// <summary>
/// Isolated SamplePool renderer:
/// starts ONE short-lived child process per .vst3 plugin (WaveBenchPro.exe --vst-batch),
/// enforces buffer_size=512 + START_PAD=0.05s + peak normalize (-1 dBFS) + 25 ms fade-out,
/// writes preset_index.json per slot, and supports instant single-chord preview playback.
/// </summary>
public static class SampleFactoryPoolRenderer
{
    public const int DefaultSampleRate = 44100;
    public const double StartPadSeconds = 0.05;
    public const double NormalizeDb = -1.0;
    public const double FadeOutMs = 25.0;
    public const int DefaultVelocity = 110;

    private static WaveOut? activePreviewOut;
    private static AudioFileReader? activePreviewReader;
    private static readonly object PreviewLock = new();

    public static async Task<(int RenderedSlots, int ReusedSlots, int FailedSlots, List<string> Errors)> BuildMissingSlotsAsync(
        StyleBlueprint blueprint,
        StyleManifest manifest,
        IReadOnlyCollection<string>? forceRoles = null,
        IProgress<StyleRenderProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        ArgumentNullException.ThrowIfNull(manifest);

        SampleFactoryWorkspace.EnsureInitialized();
        var forceSet = forceRoles is { Count: > 0 }
            ? new HashSet<string>(forceRoles, StringComparer.OrdinalIgnoreCase)
            : null;
        var slotBpMap = blueprint.Slots.ToDictionary(s => s.Role, StringComparer.OrdinalIgnoreCase);

        var pending = new List<(StyleSlotBlueprint Blueprint, StyleRenderProfile EffectiveProfile, StyleManifestSlot Slot, string RelativeDir, List<(string Key, string FileName, int[] MidiNotes)> Items)>();
        int reusedSlots = 0;

        foreach (var slot in manifest.Slots)
        {
            if (slot.Disabled || slot.Selected is null) continue;
            if (!slotBpMap.TryGetValue(slot.Role, out var bp)) continue;

            var effProfile = SampleFactoryMatcher.ResolveEffectiveProfile(bp.RenderProfile, slot.BaseMidiOverride);
            var relDir = slot.PoolRelativeDir
                ?? SampleFactoryWorkspace.BuildPoolRelativeDir(slot.Selected.Instrument, slot.Selected.PresetName, effProfile);
            slot.PoolRelativeDir = relDir;

            bool force = forceSet?.Contains(slot.Role) == true;
            if (!force && SampleFactoryWorkspace.IsPoolSlotReady(relDir, effProfile))
            {
                reusedSlots++;
                continue;
            }

            var items = SampleFactoryWorkspace.BuildExpectedRenderJobs(effProfile);
            pending.Add((bp, effProfile, slot, relDir, items));
        }

        if (pending.Count == 0)
        {
            progress?.Report(new StyleRenderProgress("job_done", "", "", "", 0, 0, "Alle Slots bereits im SamplePool vorhanden."));
            return (0, reusedSlots, 0, new List<string>());
        }

        var vstCatalog = Vst3InstrumentCatalog.LoadCache();
        if (vstCatalog.Count == 0) vstCatalog = Vst3InstrumentCatalog.Scan();

        int totalWavs = pending.Sum(p => p.Items.Count);
        int doneWavs = 0;
        int renderedSlots = 0;
        int failedSlots = 0;
        var errors = new List<string>();

        // CRITICAL: group by VST3 path -> 1 separate child process per plugin!
        var byPlugin = pending.GroupBy(p => p.Slot.Selected!.Vst3Path, StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var pluginGroup in byPlugin)
        {
            if (cancellationToken.IsCancellationRequested) break;
            var vstPath = pluginGroup.Key;
            var instName = pluginGroup.First().Slot.Selected!.Instrument;
            var descriptor = vstCatalog.FirstOrDefault(d => string.Equals(d.Path, vstPath, StringComparison.OrdinalIgnoreCase))
                ?? vstCatalog.FirstOrDefault(d => string.Equals(d.Name, instName, StringComparison.OrdinalIgnoreCase));

            if (descriptor is null)
            {
                var err = $"VST3 nicht im WaveBench-Scan gefunden: {instName} ({vstPath})";
                errors.Add(err);
                failedSlots += pluginGroup.Count();
                doneWavs += pluginGroup.Sum(x => x.Items.Count);
                progress?.Report(new StyleRenderProgress("error", instName, "", "", doneWavs, totalWavs, err));
                continue;
            }

            progress?.Report(new StyleRenderProgress("loading_plugin", descriptor.Name, "", "", doneWavs, totalWavs,
                $"Starting isolated worker for {descriptor.Name}…"));

            var jobRequests = new List<WaveBenchPro.Mcp.VstJobRequest>();
            var jobMeta = new List<(StyleSlotBlueprint Bp, StyleManifestSlot Slot, string RelDir, string Key, string FileName)>();

            foreach (var (bp, effProfile, slot, relDir, items) in pluginGroup)
            {
                var absDir = Path.Combine(SampleFactoryWorkspace.SamplePoolDir, relDir);
                Directory.CreateDirectory(absDir);
                bool force = forceSet?.Contains(slot.Role) == true;
                double holdSec = Math.Clamp(effProfile.HoldSec, 0.2, 12.0);
                double totalSec = Math.Max(holdSec + 0.15, Math.Clamp(effProfile.TotalSec, 0.4, 15.0));
                float vel = DefaultVelocity / 127.0f;
                bool isRaw = !slot.Selected!.LocalPresetPath.EndsWith(".vstpreset", StringComparison.OrdinalIgnoreCase);

                foreach (var (key, fileName, midiNotes) in items)
                {
                    var outWav = Path.Combine(absDir, fileName);
                    jobRequests.Add(new WaveBenchPro.Mcp.VstJobRequest
                    {
                        Kind = "render_instrument_clip",
                        PluginPath = descriptor.Path,
                        ClassId = descriptor.ClassInfo.ClassId,
                        PluginName = descriptor.Name,
                        Vendor = descriptor.Vendor,
                        SampleRate = DefaultSampleRate,
                        Bpm = blueprint.DefaultBpm > 0 ? blueprint.DefaultBpm : 120.0,
                        TotalDurationSeconds = StartPadSeconds + totalSec,
                        Notes = midiNotes.Select(n => new WaveBenchPro.Mcp.VstJobNote
                        {
                            Pitch = n,
                            Velocity = vel,
                            StartSec = StartPadSeconds,
                            DurSec = holdSec
                        }).ToList(),
                        RawPresetPath = isRaw ? slot.Selected.LocalPresetPath : null,
                        PresetPath = !isRaw ? slot.Selected.LocalPresetPath : null,
                        ProgramName = slot.Selected.PresetName,
                        OutputWavPath = outWav,
                        ApplyPostProcess = true,
                        StartPadSeconds = StartPadSeconds,
                        NormalizeDb = NormalizeDb,
                        FadeOutMs = FadeOutMs,
                        SkipExisting = !force,
                        SilencePeakThreshold = 1e-3f
                    });
                    jobMeta.Add((bp, slot, relDir, key, fileName));
                }
            }

            var batchReq = new WaveBenchPro.Mcp.VstBatchJobRequest
            {
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                SampleRate = DefaultSampleRate,
                Jobs = jobRequests
            };

            int baseDone = doneWavs;
            var batchRes = await WaveBenchPro.Mcp.VstJobRunner.RunBatchAsync(
                batchReq,
                idleTimeoutMs: 90_000,
                onProgress: (cur, _, label) =>
                {
                    progress?.Report(new StyleRenderProgress("progress", descriptor.Name, "", "", Math.Min(baseDone + cur, totalWavs), totalWavs, label));
                },
                cancellationToken: cancellationToken).ConfigureAwait(false);

            // Build preset_index.json per slot in this plugin group.
            int cursor = 0;
            foreach (var (bp, effProfile, slot, relDir, items) in pluginGroup)
            {
                var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                int slotFailed = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    int idx = cursor + i;
                    var res = idx < batchRes.Results.Count ? batchRes.Results[idx] : null;
                    var (key, fileName, _) = items[i];
                    var absWav = Path.Combine(SampleFactoryWorkspace.SamplePoolDir, relDir, fileName);
                    if (res is { Success: true, Silent: false } && File.Exists(absWav))
                    {
                        entries[key] = fileName;
                    }
                    else if (res is not null && !res.Success)
                    {
                        slotFailed++;
                        errors.Add($"{slot.Role}/{slot.Selected!.PresetName}/{key}: {res.Error}");
                    }
                }
                cursor += items.Count;

                if (entries.Count > 0)
                {
                    SampleFactoryWorkspace.SavePresetIndex(relDir, new PresetIndexFile
                    {
                        Instrument = slot.Selected!.Instrument,
                        PresetName = slot.Selected.PresetName,
                        Mode = effProfile.Mode,
                        BaseMidi = effProfile.BaseMidi,
                        Octaves = Math.Max(1, effProfile.Octaves),
                        SampleRate = DefaultSampleRate,
                        CreatedUtc = DateTime.UtcNow,
                        Entries = entries
                    });
                    renderedSlots++;
                }
                else
                {
                    failedSlots++;
                    if (slotFailed == 0)
                        errors.Add($"{slot.Role}/{slot.Selected!.PresetName}: {batchRes.Error ?? "no audible samples generated"}");
                }

                progress?.Report(new StyleRenderProgress("task_done", descriptor.Name, slot.Selected!.PresetName, slot.Role, baseDone + cursor, totalWavs,
                    $"{slot.Label}: {entries.Count}/{items.Count} samples ready"));
            }

            doneWavs += jobRequests.Count;
        }

        cancellationToken.ThrowIfCancellationRequested();
        SampleFactoryWorkspace.SaveManifest(manifest);
        progress?.Report(new StyleRenderProgress("job_done", "", "", "", totalWavs, totalWavs,
            $"Fertig: {renderedSlots} gerendert, {reusedSlots} aus SamplePool wiederverwendet, {failedSlots} fehlgeschlagen."));
        return (renderedSlots, reusedSlots, failedSlots, errors);
    }

    public static async Task<string?> RenderPreviewAsync(
        SlotCandidate candidate,
        StyleRenderProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(profile);

        var vstCatalog = Vst3InstrumentCatalog.LoadCache();
        if (vstCatalog.Count == 0) vstCatalog = Vst3InstrumentCatalog.Scan();
        var descriptor = vstCatalog.FirstOrDefault(d => string.Equals(d.Path, candidate.Vst3Path, StringComparison.OrdinalIgnoreCase))
            ?? vstCatalog.FirstOrDefault(d => string.Equals(d.Name, candidate.Instrument, StringComparison.OrdinalIgnoreCase));
        if (descriptor is null)
            throw new FileNotFoundException($"VST3 nicht gefunden: {candidate.Instrument}");

        var previewWav = Path.Combine(Path.GetTempPath(), $"wb_sf_preview_{Guid.NewGuid():N}.wav");
        int baseMidi = Math.Clamp(profile.BaseMidi, 24, 84);
        var midiNotes = string.Equals(profile.Mode, "single_notes", StringComparison.OrdinalIgnoreCase)
            ? new[] { baseMidi }
            : new[] { baseMidi, baseMidi + 4, baseMidi + 7 }; // C major triad
        bool isRaw = !candidate.LocalPresetPath.EndsWith(".vstpreset", StringComparison.OrdinalIgnoreCase);

        var batchReq = new WaveBenchPro.Mcp.VstBatchJobRequest
        {
            PluginPath = descriptor.Path,
            ClassId = descriptor.ClassInfo.ClassId,
            PluginName = descriptor.Name,
            SampleRate = DefaultSampleRate,
            Jobs =
            [
                new WaveBenchPro.Mcp.VstJobRequest
                {
                    Kind = "render_instrument_clip",
                    PluginPath = descriptor.Path,
                    ClassId = descriptor.ClassInfo.ClassId,
                    PluginName = descriptor.Name,
                    Vendor = descriptor.Vendor,
                    SampleRate = DefaultSampleRate,
                    Bpm = 120.0,
                    TotalDurationSeconds = StartPadSeconds + 1.8,
                    Notes = midiNotes.Select(n => new WaveBenchPro.Mcp.VstJobNote
                    {
                        Pitch = n,
                        Velocity = DefaultVelocity / 127.0f,
                        StartSec = StartPadSeconds,
                        DurSec = 1.0
                    }).ToList(),
                    RawPresetPath = isRaw ? candidate.LocalPresetPath : null,
                    PresetPath = !isRaw ? candidate.LocalPresetPath : null,
                    ProgramName = candidate.PresetName,
                    OutputWavPath = previewWav,
                    ApplyPostProcess = true,
                    StartPadSeconds = StartPadSeconds,
                    NormalizeDb = NormalizeDb,
                    FadeOutMs = FadeOutMs,
                    SkipExisting = false,
                    SilencePeakThreshold = 1e-3f
                }
            ]
        };

        var res = await WaveBenchPro.Mcp.VstJobRunner.RunBatchAsync(batchReq, idleTimeoutMs: 60_000, cancellationToken: cancellationToken).ConfigureAwait(false);
        var first = res.Results.FirstOrDefault();
        if (first is null || !first.Success)
            throw new InvalidOperationException(first?.Error ?? res.Error ?? "Preview failed.");
        if (first.Silent || !File.Exists(previewWav))
            return null;

        PlayPreviewFile(previewWav);
        return previewWav;
    }

    public static void PlayPreviewFile(string wavPath)
    {
        StopPreview();
        if (!File.Exists(wavPath)) return;
        lock (PreviewLock)
        {
            var reader = new AudioFileReader(wavPath);
            var waveOut = new WaveOut();
            waveOut.Init(reader);
            waveOut.PlaybackStopped += (_, _) =>
            {
                WaveOut? toDisposeOut = null;
                AudioFileReader? toDisposeReader = null;
                lock (PreviewLock)
                {
                    if (ReferenceEquals(activePreviewOut, waveOut))
                    {
                        toDisposeOut = activePreviewOut;
                        toDisposeReader = activePreviewReader;
                        activePreviewOut = null;
                        activePreviewReader = null;
                    }
                }
                try { toDisposeOut?.Dispose(); } catch (Exception ex) { System.Diagnostics.Trace.TraceWarning($"[SampleFactoryPoolRenderer.PlaybackStopped.DisposeOut] {ex.GetType().Name}: {ex.Message}"); }
                try { toDisposeReader?.Dispose(); } catch (Exception ex) { System.Diagnostics.Trace.TraceWarning($"[SampleFactoryPoolRenderer.PlaybackStopped.DisposeReader] {ex.GetType().Name}: {ex.Message}"); }
            };
            activePreviewReader = reader;
            activePreviewOut = waveOut;
            waveOut.Play();
        }
    }

    public static void StopPreview()
    {
        WaveOut? toStopOut;
        AudioFileReader? toDisposeReader;
        lock (PreviewLock)
        {
            toStopOut = activePreviewOut;
            toDisposeReader = activePreviewReader;
            activePreviewOut = null;
            activePreviewReader = null;
        }
        if (toStopOut is null && toDisposeReader is null) return;
        // Stop/Dispose OUTSIDE lock so PlaybackStopped cannot deadlock against PreviewLock.
        try { toStopOut?.Stop(); } catch (Exception ex) { System.Diagnostics.Trace.TraceWarning($"[SampleFactoryPoolRenderer.StopPreview.StopOut] {ex.GetType().Name}: {ex.Message}"); }
        try { toStopOut?.Dispose(); } catch (Exception ex) { System.Diagnostics.Trace.TraceWarning($"[SampleFactoryPoolRenderer.StopPreview.DisposeOut] {ex.GetType().Name}: {ex.Message}"); }
        try { toDisposeReader?.Dispose(); } catch (Exception ex) { System.Diagnostics.Trace.TraceWarning($"[SampleFactoryPoolRenderer.StopPreview.DisposeReader] {ex.GetType().Name}: {ex.Message}"); }
    }
}