using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WaveBenchPro.Mcp;

namespace WaveBenchPro;

/// <summary>
/// Vendor-blind drum extraction orchestrator.
/// Knows nothing about specific vendors — operates strictly on NeutralDrumPresetJob entries:
/// - Preflight check (soft-delete missing plugins/presets as available=false, never aborts batch)
/// - Per-plugin single isolated subprocess batching (minimize load time & contain memory leaks)
/// - Hard timeout watchdog + quarantine.json blacklist
/// - Atomic temp writes + silence/peak/NaN/Inf validation + max duration cap + trim + -1 dBFS normalize
/// - Idempotency via config_hash in drum_extraction_manifest.json
/// </summary>
public static class DrumExtractionOrchestrator
{
    public const int DefaultSampleRate = 44100;
    public const double DefaultMaxOneShotSec = 6.0;

    public static string DrumLibraryRoot => Path.Combine(SampleFactoryWorkspace.SamplePoolDir, "DrumLibrary");
    public static string ManifestPath => Path.Combine(SampleFactoryWorkspace.RootDir, "manifests", "drum_extraction_manifest.json");
    public static string QuarantinePath => Path.Combine(SampleFactoryWorkspace.RootDir, "quarantine.json");
    public static string LogsDir => Path.Combine(SampleFactoryWorkspace.RootDir, "logs");

    public static async Task<DrumExtractionSummary> ExecuteAsync(
        IReadOnlyList<NeutralDrumPresetJob> jobs,
        int sampleRate = DefaultSampleRate,
        double maxOneShotSec = DefaultMaxOneShotSec,
        int perPluginIdleTimeoutMs = 90_000,
        Action<string>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(DrumLibraryRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath)!);
        Directory.CreateDirectory(LogsDir);

        var manifest = LoadManifest();
        var quarantine = LoadQuarantine();
        var logLines = new List<string> { $"=== DrumExtraction Run {DateTime.Now:yyyy-MM-dd HH:mm:ss} ({jobs.Count} jobs) ===" };

        int ok = 0, skippedIdemp = 0, skippedStrategy = 0, missing = 0, failed = 0, quarantined = 0;

        // Preflight & strategy filtering before starting any subprocess.
        var oneShotQueue = new List<NeutralDrumPresetJob>();
        var keyScanQueue = new List<NeutralDrumPresetJob>();

        foreach (var job in jobs)
        {
            var sampleId = BuildSampleId(job);
            if (job.Strategy is "loop_tempo_sync" or "manual_review" or "skip")
            {
                skippedStrategy++;
                logLines.Add($"SKIP_STRATEGY [{job.Strategy}] {sampleId}");
                continue;
            }

            if (quarantine.Entries.ContainsKey(QuarantineKey(job)))
            {
                quarantined++;
                logLines.Add($"QUARANTINED {sampleId}");
                continue;
            }

            // Idempotency: skip if already rendered with identical config_hash and output still exists.
            if (manifest.Entries.TryGetValue(sampleId, out var prev) &&
                prev.Status == "ok" && prev.Available &&
                string.Equals(prev.ConfigHash, job.ConfigHash, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(prev.RelativePath) &&
                File.Exists(Path.Combine(SampleFactoryWorkspace.SamplePoolDir, prev.RelativePath)))
            {
                skippedIdemp++;
                logLines.Add($"SKIP_IDEMPOTENT {sampleId}");
                continue;
            }

            // Preflight: check vst3_path & preset_ref exist (soft-delete if missing, never abort batch!).
            bool vstMissing = string.IsNullOrWhiteSpace(job.Vst3Path) || !File.Exists(job.Vst3Path);
            bool presetMissing = job.PresetRefType == "file" &&
                                 (string.IsNullOrWhiteSpace(job.PresetRef) || !File.Exists(job.PresetRef));
            if (vstMissing || presetMissing)
            {
                missing++;
                var reason = vstMissing ? $"Missing VST3: {job.Vst3Path}" : $"Missing preset: {job.PresetRef}";
                manifest.Entries[sampleId] = new DrumExtractionManifestEntry
                {
                    SampleId = sampleId,
                    PluginId = job.PluginId,
                    PluginName = job.PluginName,
                    PresetName = job.PresetName,
                    Strategy = job.Strategy,
                    Category = job.SuggestedCategory,
                    RelativePath = prev?.RelativePath ?? "",
                    ConfigHash = job.ConfigHash,
                    Status = "missing",
                    Available = false,
                    Tags = job.Tags,
                    Error = reason,
                    UpdatedUtc = DateTime.UtcNow
                };
                logLines.Add($"MISSING {sampleId} :: {reason}");
                continue;
            }

            if (job.Strategy == "single_one_shot") oneShotQueue.Add(job);
            else if (job.Strategy == "key_scan_kit") keyScanQueue.Add(job);
        }

        // 1. Render single_one_shot grouped by vst3_path (1 isolated child process per VST3!).
        foreach (var group in oneShotQueue.GroupBy(j => j.Vst3Path, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = group.First();
            var groupJobs = group.ToList();
            onProgress?.Invoke($"[one_shot] {first.PluginName}: {groupJobs.Count} presets...");

            var batchReqs = new List<VstJobRequest>();
            var tmpFiles = new List<string>();

            foreach (var j in groupJobs)
            {
                var tmpRaw = Path.Combine(Path.GetTempPath(), $"wb_do_{Guid.NewGuid():N}.tmp.wav");
                tmpFiles.Add(tmpRaw);
                bool isRaw = j.PresetRefType == "file" && !j.PresetRef.EndsWith(".vstpreset", StringComparison.OrdinalIgnoreCase);
                batchReqs.Add(new VstJobRequest
                {
                    Kind = "render_instrument_clip",
                    PluginPath = j.Vst3Path,
                    ClassId = j.ClassId,
                    PluginName = j.PluginName,
                    Vendor = j.Vendor,
                    SampleRate = sampleRate,
                    Bpm = 120.0,
                    TotalDurationSeconds = 0.05 + Math.Min(maxOneShotSec, 3.5),
                    Notes =
                    [
                        new VstJobNote
                        {
                            Pitch = Math.Clamp(j.TriggerNote, 0, 127),
                            Velocity = 120f / 127f,
                            StartSec = 0.05,
                            DurSec = 0.35
                        }
                    ],
                    RawPresetPath = isRaw ? j.PresetRef : null,
                    PresetPath = (j.PresetRefType == "file" && !isRaw) ? j.PresetRef : null,
                    ProgramName = j.PresetName,
                    OutputWavPath = tmpRaw,
                    ApplyPostProcess = false,
                    StartPadSeconds = 0.05,
                    SkipExisting = false,
                    SilencePeakThreshold = 1e-4f
                });
            }

            VstBatchJobResult batchRes;
            try
            {
                batchRes = await VstJobRunner.RunBatchAsync(
                    new VstBatchJobRequest
                    {
                        PluginPath = first.Vst3Path,
                        ClassId = first.ClassId,
                        PluginName = first.PluginName,
                        SampleRate = sampleRate,
                        Jobs = batchReqs
                    },
                    idleTimeoutMs: perPluginIdleTimeoutMs,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                CleanupTemp(tmpFiles);
                throw;
            }
            catch (Exception ex)
            {
                CleanupTemp(tmpFiles);
                foreach (var j in groupJobs)
                {
                    failed++;
                    var sid = BuildSampleId(j);
                    manifest.Entries[sid] = FailEntry(j, sid, ex.Message);
                    RecordQuarantine(quarantine, j, ex.Message);
                    quarantined++;
                    logLines.Add($"FAILED_PLUGIN {sid} :: {ex.Message}");
                }
                continue;
            }

            var handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int resCount = Math.Min(batchRes.Results.Count, groupJobs.Count);
            for (int idx = 0; idx < resCount; idx++)
            {
                var item = batchRes.Results[idx];
                var j = groupJobs[idx];
                var rawPath = tmpFiles[idx];
                var sid = BuildSampleId(j);
                handled.Add(sid);

                if (!item.Success || item.Silent || !File.Exists(rawPath))
                {
                    failed++;
                    var err = item.Silent ? "silent_output" : (item.Error ?? batchRes.Error ?? "render_failed");
                    manifest.Entries[sid] = FailEntry(j, sid, err);
                    logLines.Add($"FAILED {sid} :: {err}");
                    continue;
                }

                try
                {
                    var (relPath, durMs, peakDb) = TrimValidateAndCommitOneShot(rawPath, j, sampleRate, maxOneShotSec);
                    manifest.Entries[sid] = new DrumExtractionManifestEntry
                    {
                        SampleId = sid,
                        PluginId = j.PluginId,
                        PluginName = j.PluginName,
                        PresetName = j.PresetName,
                        Strategy = j.Strategy,
                        Category = j.SuggestedCategory,
                        RelativePath = relPath,
                        ConfigHash = j.ConfigHash,
                        Status = "ok",
                        Available = true,
                        DurationMs = durMs,
                        PeakDb = peakDb,
                        Tags = j.Tags,
                        UpdatedUtc = DateTime.UtcNow
                    };
                    ok++;
                    logLines.Add($"OK {sid} -> {relPath} ({durMs} ms, {peakDb:0.0} dBFS)");
                }
                catch (Exception ex)
                {
                    failed++;
                    manifest.Entries[sid] = FailEntry(j, sid, ex.Message);
                    logLines.Add($"FAILED_VALIDATE {sid} :: {ex.Message}");
                }
            }

            // Any job missing from results (e.g. plugin hang/crash mid-batch) is marked failed & quarantined if timed out.
            foreach (var j in groupJobs)
            {
                var sid = BuildSampleId(j);
                if (handled.Contains(sid)) continue;
                failed++;
                var err = batchRes.Error ?? "missing_batch_result";
                manifest.Entries[sid] = FailEntry(j, sid, err);
                if (err.Contains("Timeout", StringComparison.OrdinalIgnoreCase) || err.Contains("Zeitlimit", StringComparison.OrdinalIgnoreCase) || err.Contains("0xC0000005"))
                {
                    RecordQuarantine(quarantine, j, err);
                    quarantined++;
                }
                logLines.Add($"FAILED_INCOMPLETE {sid} :: {err}");
            }

            CleanupTemp(tmpFiles);
            SaveManifest(manifest);
            SaveQuarantine(quarantine);
        }

        // 2. Render key_scan_kit sequentially in isolated processes (reusing VstKeyMapRunner!).
        foreach (var j in keyScanQueue)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sid = BuildSampleId(j);
            onProgress?.Invoke($"[key_scan_kit] {j.PluginName} / {j.PresetName}...");

            var kitDir = Path.Combine(
                DrumLibraryRoot,
                "drum_kit",
                SampleFactoryWorkspace.SafeSegment(j.PluginName),
                SampleFactoryWorkspace.SafeSegment(j.PresetName),
                "raw");
            var endMidi = j.ExcludeAboveMidi.HasValue ? Math.Min(j.MidiEnd, j.ExcludeAboveMidi.Value) : j.MidiEnd;
            try
            {
                var res = await VstKeyMapRunner.ExtractKeysAsync(new KeyMapExtractJob
                {
                    Experimental = true,
                    SourceType = "preset_file",
                    Vst3Path = j.Vst3Path,
                    ClassId = j.ClassId,
                    Instrument = j.PluginName,
                    KitName = j.PresetName,
                    StatePath = j.PresetRefType == "file" ? j.PresetRef : null,
                    OutDir = kitDir,
                    MidiStart = j.MidiStart,
                    MidiEnd = endMidi,
                    SlotSec = j.SlotSec,
                    SampleRate = sampleRate,
                    BufferSize = 512,
                    NormalizeDb = -1.0,
                    Overwrite = true
                }, cancellationToken: cancellationToken).ConfigureAwait(false);

                if (res.Success && !string.IsNullOrWhiteSpace(res.OutputPath) && File.Exists(res.OutputPath))
                {
                    var relPath = Path.GetRelativePath(SampleFactoryWorkspace.SamplePoolDir, res.OutputPath).Replace('\\', '/');
                    manifest.Entries[sid] = new DrumExtractionManifestEntry
                    {
                        SampleId = sid,
                        PluginId = j.PluginId,
                        PluginName = j.PluginName,
                        PresetName = j.PresetName,
                        Strategy = j.Strategy,
                        Category = "drum_kit",
                        RelativePath = relPath,
                        ConfigHash = j.ConfigHash,
                        Status = "ok",
                        Available = true,
                        Tags = j.Tags,
                        UpdatedUtc = DateTime.UtcNow
                    };
                    ok++;
                    logLines.Add($"OK_KIT {sid} -> {relPath}");
                }
                else
                {
                    failed++;
                    var err = res.Message ?? "key_scan_failed";
                    manifest.Entries[sid] = FailEntry(j, sid, err);
                    if (err.Contains("Zeitlimit", StringComparison.OrdinalIgnoreCase) || err.Contains("0xC0000005"))
                    {
                        RecordQuarantine(quarantine, j, err);
                        quarantined++;
                    }
                    logLines.Add($"FAILED_KIT {sid} :: {err}");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                manifest.Entries[sid] = FailEntry(j, sid, ex.Message);
                RecordQuarantine(quarantine, j, ex.Message);
                quarantined++;
                logLines.Add($"FAILED_KIT_EX {sid} :: {ex.Message}");
            }

            SaveManifest(manifest);
            SaveQuarantine(quarantine);
        }

        manifest.UpdatedUtc = DateTime.UtcNow;
        SaveManifest(manifest);
        SaveQuarantine(quarantine);

        logLines.Add($"=== SUMMARY: ok={ok}, skipped_idempotent={skippedIdemp}, skipped_strategy={skippedStrategy}, missing={missing}, failed={failed}, quarantined={quarantined} ===");
        var logPath = Path.Combine(LogsDir, $"drum_extract_{DateTime.Now:yyyyMMdd_HHmmss}.log");
        SampleFactoryWorkspace.AtomicWriteText(logPath, string.Join(Environment.NewLine, logLines));

        return new DrumExtractionSummary(jobs.Count, ok, skippedIdemp, skippedStrategy, missing, failed, quarantined, ManifestPath, logPath);
    }

    private static (string RelPath, int DurMs, double PeakDb) TrimValidateAndCommitOneShot(
        string rawWavPath,
        NeutralDrumPresetJob job,
        int targetSr,
        double maxDurationSec)
    {
        using var doc = AudioDocument.Load(rawWavPath);
        if (doc.Samples.Length < 32) throw new InvalidDataException("Audio too short.");

        // NaN/Inf check
        float peak = 0f;
        for (int i = 0; i < doc.Samples.Length; i++)
        {
            float v = doc.Samples[i];
            if (!float.IsFinite(v)) throw new InvalidDataException("Audio contains NaN/Inf.");
            float a = MathF.Abs(v);
            if (a > peak) peak = a;
        }
        if (peak < 1e-4f) throw new InvalidDataException("Audio is silent.");

        int sr = doc.SampleRate > 0 ? doc.SampleRate : targetSr;
        int frames = doc.Samples.Length / Math.Max(1, doc.Channels);
        int ch = doc.Channels;

        // Trim leading/trailing silence (start guard 1 ms, tail guard 40 ms, capped at maxDurationSec).
        float startThresh = MathF.Max(peak * 0.005f, 1e-4f);
        float endThresh = MathF.Max(peak * 0.002f, 5e-4f);
        int firstActive = 0;
        for (int f = 0; f < frames; f++)
        {
            if (MathF.Abs(doc.Samples[f * ch]) > startThresh || (ch > 1 && MathF.Abs(doc.Samples[f * ch + 1]) > startThresh))
            { firstActive = f; break; }
        }
        int lastActive = frames - 1;
        for (int f = frames - 1; f >= firstActive; f--)
        {
            if (MathF.Abs(doc.Samples[f * ch]) > endThresh || (ch > 1 && MathF.Abs(doc.Samples[f * ch + 1]) > endThresh))
            { lastActive = f; break; }
        }

        int start = Math.Max(0, firstActive - (int)Math.Round(0.001 * sr));
        int maxFrames = (int)Math.Round(maxDurationSec * sr);
        int end = Math.Min(frames, Math.Min(start + maxFrames, lastActive + (int)Math.Round(0.040 * sr) + 1));
        int outFrames = Math.Max(16, end - start);

        var outBuf = new float[outFrames * 2];
        for (int f = 0; f < outFrames; f++)
        {
            outBuf[f * 2] = doc.Samples[(start + f) * ch];
            outBuf[f * 2 + 1] = ch > 1 ? doc.Samples[(start + f) * ch + 1] : outBuf[f * 2];
        }

        // Normalize to -1.0 dBFS & apply 15 ms linear fade-out.
        SampleFactoryKeyMap.NormalizePeak(outBuf, -1.0);
        int fadeFrames = Math.Min((int)Math.Round(0.015 * sr), outFrames / 4);
        if (fadeFrames > 1)
        {
            int fs = outFrames - fadeFrames;
            for (int f = 0; f < fadeFrames; f++)
            {
                float g = 1.0f - (f / (float)(fadeFrames - 1));
                outBuf[(fs + f) * 2] *= g;
                outBuf[(fs + f) * 2 + 1] *= g;
            }
        }

        var cat = SampleFactoryWorkspace.SafeSegment(string.IsNullOrWhiteSpace(job.SuggestedCategory) ? "perc" : job.SuggestedCategory).ToLowerInvariant();
        var fileName = $"{SampleFactoryWorkspace.SafeSegment(job.PluginName)}_{SampleFactoryWorkspace.SafeSegment(job.PresetName)}.wav";
        var destDir = Path.Combine(DrumLibraryRoot, cat);
        Directory.CreateDirectory(destDir);
        var destPath = Path.Combine(destDir, fileName);

        var tmpOut = Path.Combine(Path.GetTempPath(), $"wb_dcommit_{Guid.NewGuid():N}.tmp.wav");
        try
        {
            using var outDoc = AudioDocument.FromSamples(outBuf, 2, sr, fileName);
            outDoc.SaveAsWave(tmpOut);
            File.Move(tmpOut, destPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmpOut)) try { File.Delete(tmpOut); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        var relPath = Path.GetRelativePath(SampleFactoryWorkspace.SamplePoolDir, destPath).Replace('\\', '/');
        return (relPath, (int)Math.Round(outFrames * 1000.0 / sr), -1.0);
    }

    private static DrumExtractionManifestEntry FailEntry(NeutralDrumPresetJob j, string sid, string error) => new()
    {
        SampleId = sid,
        PluginId = j.PluginId,
        PluginName = j.PluginName,
        PresetName = j.PresetName,
        Strategy = j.Strategy,
        Category = j.SuggestedCategory,
        ConfigHash = j.ConfigHash,
        Status = "failed",
        Available = false,
        Tags = j.Tags,
        Error = error,
        UpdatedUtc = DateTime.UtcNow
    };

    private static string BuildSampleId(NeutralDrumPresetJob j) =>
        $"{SampleFactoryWorkspace.SafeSegment(j.PluginName)}_{SampleFactoryWorkspace.SafeSegment(j.PresetName)}".ToLowerInvariant();

    private static string QuarantineKey(NeutralDrumPresetJob j) => $"{j.PluginId}::{j.PresetRef}";

    private static void RecordQuarantine(DrumQuarantineFile q, NeutralDrumPresetJob j, string reason)
    {
        q.Entries[QuarantineKey(j)] = new DrumQuarantineEntry
        {
            PluginId = j.PluginId,
            PresetRef = j.PresetRef,
            Reason = reason,
            TimestampUtc = DateTime.UtcNow
        };
    }

    private static void CleanupTemp(IEnumerable<string> paths)
    {
        foreach (var p in paths)
            if (File.Exists(p)) try { File.Delete(p); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    public static DrumExtractionManifest LoadManifest()
    {
        if (File.Exists(ManifestPath))
        {
            try { return JsonSerializer.Deserialize<DrumExtractionManifest>(File.ReadAllText(ManifestPath, Encoding.UTF8), SampleFactoryWorkspace.JsonOptions) ?? new DrumExtractionManifest(); }
            catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "DrumExtractionOrchestrator.LoadManifest"); }
        }
        return new DrumExtractionManifest();
    }

    public static void SaveManifest(DrumExtractionManifest m) =>
        SampleFactoryWorkspace.AtomicWriteText(ManifestPath, JsonSerializer.Serialize(m, SampleFactoryWorkspace.JsonOptions));

    public static DrumQuarantineFile LoadQuarantine()
    {
        if (File.Exists(QuarantinePath))
        {
            try { return JsonSerializer.Deserialize<DrumQuarantineFile>(File.ReadAllText(QuarantinePath, Encoding.UTF8), SampleFactoryWorkspace.JsonOptions) ?? new DrumQuarantineFile(); }
            catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "DrumExtractionOrchestrator.LoadQuarantine"); }
        }
        return new DrumQuarantineFile();
    }

    public static void SaveQuarantine(DrumQuarantineFile q) =>
        SampleFactoryWorkspace.AtomicWriteText(QuarantinePath, JsonSerializer.Serialize(q, SampleFactoryWorkspace.JsonOptions));
}