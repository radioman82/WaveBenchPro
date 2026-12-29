using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Vst3;

namespace WaveBenchPro;

public static partial class SampleFactory
{
    public static async Task<IReadOnlyList<SampleFactoryManifestEntry>> ExecuteBatchAsync(
        string outputDirectory,
        IReadOnlyList<SampleFactoryJob> jobs,
        bool overwrite = false,
        int sampleRate = 44100,
        IProgress<SampleFactoryProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var report = await ExecuteBatchWithReportAsync(
            outputDirectory, jobs, overwrite, sampleRate, progress, cancellationToken).ConfigureAwait(false);
        return report.Accepted;
    }

    public static async Task<SampleFactoryBatchResult> ExecuteBatchWithReportAsync(
        string outputDirectory,
        IReadOnlyList<SampleFactoryJob> jobs,
        bool overwrite = false,
        int sampleRate = 44100,
        IProgress<SampleFactoryProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var catalog = Vst3InstrumentCatalog.LoadCache();
        if (catalog.Count == 0) catalog = Vst3InstrumentCatalog.Scan();

        var procPath = Environment.ProcessPath;
        var isTestHost = string.IsNullOrWhiteSpace(procPath)
            || procPath.EndsWith("testhost.exe", StringComparison.OrdinalIgnoreCase)
            || procPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase);

        if (isTestHost)
        {
            return await ExecuteBatchInternalWithReportAsync(
                outputDirectory,
                jobs,
                catalog,
                (desc, sr) => new Vst3SampleRenderTarget(desc, sr),
                overwrite,
                sampleRate,
                progress,
                cancellationToken).ConfigureAwait(false);
        }

        // Production path: run one isolated --vst-batch worker process per instrument so a plugin crash
        // never takes down the main application or remaining instruments.
        return await ExecuteBatchViaWorkersAsync(
            outputDirectory, jobs, catalog, overwrite, sampleRate, progress, cancellationToken).ConfigureAwait(false);
    }

    internal static Vst3InstrumentDescriptor? ResolveInstrumentDescriptor(
        IReadOnlyList<Vst3InstrumentDescriptor> catalog,
        SampleFactoryJob job)
    {
        if (!string.IsNullOrWhiteSpace(job.InstrumentClassId))
        {
            return catalog.FirstOrDefault(d =>
                string.Equals(d.ClassInfo.ClassId, job.InstrumentClassId, StringComparison.OrdinalIgnoreCase));
        }

        var byClassId = catalog.FirstOrDefault(d =>
            string.Equals(d.ClassInfo.ClassId, job.InstrumentName, StringComparison.OrdinalIgnoreCase));
        if (byClassId is not null) return byClassId;

        var exactNameMatches = catalog
            .Where(d => string.Equals(d.Name, job.InstrumentName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return exactNameMatches.Count == 1 ? exactNameMatches[0] : null;
    }

    public static IReadOnlyList<string> FindUnregisteredWavs(string outputDirectory)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory) || !Directory.Exists(outputDirectory))
            return Array.Empty<string>();
        var manifest = LoadManifest(Path.Combine(outputDirectory, "sample_manifest.json"));
        var registered = new HashSet<string>(manifest.Select(e => e.FileName), StringComparer.OrdinalIgnoreCase);
        return Directory.EnumerateFiles(outputDirectory, "*.wav", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .Where(n => !string.IsNullOrWhiteSpace(n) && !registered.Contains(n!))
            .Select(n => n!)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<SampleFactoryBatchResult> ExecuteBatchViaWorkersAsync(
        string outputDirectory,
        IReadOnlyList<SampleFactoryJob> jobs,
        IReadOnlyList<Vst3InstrumentDescriptor> catalog,
        bool overwrite,
        int sampleRate,
        IProgress<SampleFactoryProgress>? progress,
        CancellationToken cancellationToken)
    {
        var plan = BuildPlan(outputDirectory, jobs, overwrite, sampleRate);
        if (!plan.HasSufficientDiskSpace)
            throw new InvalidOperationException(plan.DiskSpaceWarning ?? "Batch-Plan überschreitet Speicher- oder Dateilimit.");

        Directory.CreateDirectory(plan.OutputDirectory);
        var manifestPath = Path.Combine(plan.OutputDirectory, "sample_manifest.json");
        var rejectedPath = Path.Combine(plan.OutputDirectory, "rejected.json");
        var indexPath = Path.Combine(plan.OutputDirectory, "sample_index.json");

        var existingEntries = LoadManifest(manifestPath).ToDictionary(e => e.FileName, StringComparer.OrdinalIgnoreCase);
        var knownAudioHashes = new HashSet<string>(
            existingEntries.Values
                .SelectMany(e => new[] { e.AudioHash, e.Sha256 })
                .Where(h => !string.IsNullOrWhiteSpace(h))!,
            StringComparer.OrdinalIgnoreCase);

        var renderedEntries = new List<SampleFactoryManifestEntry>();
        var rejections = LoadRejections(rejectedPath).ToList();
        int completedCount = 0;

        async Task CheckpointAsync()
        {
            var ordered = existingEntries.Values.OrderBy(e => e.FileName).ToList();
            await WriteManifestAsync(manifestPath, ordered, CancellationToken.None).ConfigureAwait(false);
            await WriteJsonAsync(indexPath, BuildSampleIndex(ordered), CancellationToken.None).ConfigureAwait(false);
            if (rejections.Count > 0)
                await WriteJsonAsync(rejectedPath, rejections, CancellationToken.None).ConfigureAwait(false);
        }

        var grouped = new Dictionary<string, (Vst3InstrumentDescriptor Descriptor, List<SampleFactoryJob> Jobs)>(StringComparer.OrdinalIgnoreCase);
        foreach (var job in plan.JobsToRender)
        {
            var desc = ResolveInstrumentDescriptor(catalog, job);
            if (desc is null)
            {
                rejections.Add(new SampleFactoryRejection(
                    job.OutputFileName, job.InstrumentName, job.ProgramName, job.PresetIndex,
                    $"instrument_not_found_or_ambiguous: {job.InstrumentName} ({job.InstrumentClassId ?? "no ClassId"})",
                    -120, -120, 0, 0, null, DateTime.UtcNow));
                completedCount++;
                await CheckpointAsync().ConfigureAwait(false);
                continue;
            }
            if (!grouped.TryGetValue(desc.ClassInfo.ClassId, out var bucket))
            {
                bucket = (desc, new List<SampleFactoryJob>());
                grouped[desc.ClassInfo.ClassId] = bucket;
            }
            bucket.Jobs.Add(job);
        }

        foreach (var (_, (descriptor, groupJobs)) in grouped)
        {
            if (cancellationToken.IsCancellationRequested) break;
            progress?.Report(new SampleFactoryProgress(completedCount, plan.JobsToRender.Count, descriptor.Name));

            var tempFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var workerRequests = new List<WaveBenchPro.Mcp.VstJobRequest>(groupJobs.Count);
                foreach (var job in groupJobs)
                {
                    var tmpWav = Path.Combine(Path.GetTempPath(), $"wb_sf_{Guid.NewGuid():N}.tmp.wav");
                    tempFiles[job.Id] = tmpWav;
                    workerRequests.Add(new WaveBenchPro.Mcp.VstJobRequest
                    {
                        Kind = "render_instrument_clip",
                        PluginPath = descriptor.Path,
                        ClassId = descriptor.ClassInfo.ClassId,
                        PluginName = descriptor.Name,
                        Vendor = descriptor.Vendor,
                        SampleRate = sampleRate,
                        Bpm = job.Bpm,
                        Pattern = job.Pattern?.ToString(),
                        TotalDurationSeconds = job.TailSeconds == 0.0 && job.Bars is > 0
                            ? job.Bars.Value * 4.0 * (60.0 / Math.Clamp(job.Bpm, 30, 300))
                            : null,
                        SeamlessLoop = job.TailSeconds == 0.0 && job.Bars is > 0,
                        Notes = job.Notes?.Select(n => new WaveBenchPro.Mcp.VstJobNote { Pitch = n.Pitch, Velocity = n.Velocity, StartSec = n.StartSeconds, DurSec = n.DurationSeconds }).ToList(),
                        PresetPath = job.PresetPath,
                        PresetState = job.PresetState,
                        ProgramIndex = job.PresetIndex,
                        ProgramName = job.ProgramName,
                        OutputWavPath = tmpWav
                    });
                }

                var batchReq = new WaveBenchPro.Mcp.VstBatchJobRequest
                {
                    PluginPath = descriptor.Path,
                    ClassId = descriptor.ClassInfo.ClassId,
                    PluginName = descriptor.Name,
                    SampleRate = sampleRate,
                    Jobs = workerRequests
                };

                int baseCompleted = completedCount;
                var batchRes = await WaveBenchPro.Mcp.VstJobRunner.RunBatchAsync(
                    batchReq,
                    idleTimeoutMs: 90_000,
                    onProgress: (cur, _, label) =>
                        progress?.Report(new SampleFactoryProgress(Math.Min(baseCompleted + cur, plan.JobsToRender.Count), plan.JobsToRender.Count, label)),
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                for (int i = 0; i < groupJobs.Count; i++)
                {
                    if (cancellationToken.IsCancellationRequested) break;
                    var job = groupJobs[i];
                    var tmpWav = tempFiles[job.Id];
                    completedCount++;
                    progress?.Report(new SampleFactoryProgress(completedCount, plan.JobsToRender.Count, job.OutputFileName));

                    var jobRes = i < batchRes.Results.Count ? batchRes.Results[i] : null;
                    if (jobRes is null || !jobRes.Success || !File.Exists(tmpWav))
                    {
                        rejections.Add(new SampleFactoryRejection(
                            job.OutputFileName, descriptor.Name, job.ProgramName, job.PresetIndex,
                            $"worker_render_failed: {jobRes?.Error ?? batchRes.Error ?? "no output produced"}",
                            -120, -120, 0, 0, null, DateTime.UtcNow));
                        await CheckpointAsync().ConfigureAwait(false);
                        continue;
                    }

                    using var tempDoc = AudioDocument.Load(tmpWav);
                    var renderedSamples = tempDoc.Samples;
                    double expectedDur = job.Notes is { Count: > 0 }
                        ? job.Notes.Max(n => n.StartSeconds + n.DurationSeconds)
                        : (job.Bars ?? 2) * 4.0 * (60.0 / Math.Clamp(job.Bpm, 30, 300));
                    var audioHash = ComputeFloatBufferSha256(renderedSamples);
                    var gateRole = string.Equals(job.Style, "OneShot", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(job.Style, "Chords", StringComparison.OrdinalIgnoreCase)
                        ? "OneShot"
                        : (job.Bucket ?? job.Role);
                    var gate = SampleGate.Evaluate(renderedSamples, sampleRate, gateRole, expectedDur, job.Bpm);
                    if (!gate.Accepted)
                    {
                        rejections.Add(new SampleFactoryRejection(
                            job.OutputFileName, descriptor.Name, job.ProgramName, job.PresetIndex,
                            gate.Reason ?? "quality_gate_failed", gate.PeakDbfs, gate.RmsDbfs, gate.DcOffset, gate.DurationSeconds,
                            audioHash, DateTime.UtcNow));
                        await CheckpointAsync().ConfigureAwait(false);
                        continue;
                    }
                    if (!knownAudioHashes.Add(audioHash))
                    {
                        rejections.Add(new SampleFactoryRejection(
                            job.OutputFileName, descriptor.Name, job.ProgramName, job.PresetIndex,
                            "duplicate_audio: identical audio hash already exists in library",
                            gate.PeakDbfs, gate.RmsDbfs, gate.DcOffset, gate.DurationSeconds, audioHash, DateTime.UtcNow));
                        await CheckpointAsync().ConfigureAwait(false);
                        continue;
                    }

                    var targetPath = Path.Combine(plan.OutputDirectory, job.OutputFileName);
                    File.Move(tmpWav, targetPath, overwrite);
                    var analysis = AudioAnalysis.Analyze(tempDoc);
                    var loopAnalysis = LoopAnalyzer.Analyze(renderedSamples, 2, sampleRate, manualBpm: job.Bpm);
                    var fileSha256 = ComputeSha256(targetPath);
                    var presetHash = ComputePresetHash(job.PresetPath, job.PresetState);

                    var entry = new SampleFactoryManifestEntry(
                        job.Id, job.OutputFileName, job.OutputFileName, descriptor.Name, descriptor.ClassInfo.ClassId,
                        job.Role, job.Style, job.Bpm, job.Key, job.Pattern?.ToString(), job.Notes?.Count ?? 0,
                        tempDoc.SampleRate, tempDoc.Channels, analysis.DurationSeconds, analysis.PeakDbfs,
                        loopAnalysis.Bpm ?? analysis.EstimatedBpm, Math.Max(analysis.BpmConfidence, loopAnalysis.TempoConfidence),
                        loopAnalysis.EstimatedKey ?? analysis.EstimatedKey, Math.Max(analysis.KeyConfidence, loopAnalysis.KeyConfidence),
                        fileSha256, DateTime.UtcNow, loopAnalysis.Category, loopAnalysis.ValidationStatus,
                        loopAnalysis.DownbeatFrame, loopAnalysis.PhaseConfidence,
                        Bucket: job.Bucket, ProgramName: job.ProgramName, ProgramIndex: job.PresetIndex,
                        PresetPath: job.PresetPath, PresetHash: presetHash, Register: job.Register,
                        Bars: job.Bars, AudioHash: audioHash, Tags: job.Tags);

                    existingEntries[entry.FileName] = entry;
                    renderedEntries.Add(entry);
                    await CheckpointAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                foreach (var tmp in tempFiles.Values)
                    if (File.Exists(tmp)) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new SampleFactoryProgress(plan.JobsToRender.Count, plan.JobsToRender.Count, "Fertig"));
        return new SampleFactoryBatchResult(renderedEntries, rejections, plan.SkippedExisting, rejections.Count > 0 ? rejectedPath : null);
    }

    internal static async Task<IReadOnlyList<SampleFactoryManifestEntry>> ExecuteBatchInternalAsync(
        string outputDirectory,
        IReadOnlyList<SampleFactoryJob> jobs,
        IReadOnlyList<Vst3InstrumentDescriptor> catalog,
        Func<Vst3InstrumentDescriptor, int, ISampleRenderTarget> targetFactory,
        bool overwrite = false,
        int sampleRate = 44100,
        IProgress<SampleFactoryProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var report = await ExecuteBatchInternalWithReportAsync(
            outputDirectory, jobs, catalog, targetFactory, overwrite, sampleRate, progress, cancellationToken).ConfigureAwait(false);
        return report.Accepted;
    }

    internal static async Task<SampleFactoryBatchResult> ExecuteBatchInternalWithReportAsync(
        string outputDirectory,
        IReadOnlyList<SampleFactoryJob> jobs,
        IReadOnlyList<Vst3InstrumentDescriptor> catalog,
        Func<Vst3InstrumentDescriptor, int, ISampleRenderTarget> targetFactory,
        bool overwrite = false,
        int sampleRate = 44100,
        IProgress<SampleFactoryProgress>? progress = null,
        CancellationToken cancellationToken = default,
        bool applyQualityGates = true)
    {
        var plan = BuildPlan(outputDirectory, jobs, overwrite, sampleRate);
        if (!plan.HasSufficientDiskSpace)
            throw new InvalidOperationException(plan.DiskSpaceWarning ?? "Batch-Plan überschreitet Speicher- oder Dateilimit.");

        Directory.CreateDirectory(plan.OutputDirectory);

        var manifestPath = Path.Combine(plan.OutputDirectory, "sample_manifest.json");
        var rejectedPath = Path.Combine(plan.OutputDirectory, "rejected.json");
        var indexPath = Path.Combine(plan.OutputDirectory, "sample_index.json");

        var existingEntries = LoadManifest(manifestPath).ToDictionary(e => e.FileName, StringComparer.OrdinalIgnoreCase);
        var knownAudioHashes = new HashSet<string>(
            existingEntries.Values
                .SelectMany(e => new[] { e.AudioHash, e.Sha256 })
                .Where(h => !string.IsNullOrWhiteSpace(h))!,
            StringComparer.OrdinalIgnoreCase);

        var renderedEntries = new List<SampleFactoryManifestEntry>();
        var rejections = LoadRejections(rejectedPath).ToList();

        for (var i = 0; i < plan.JobsToRender.Count; i++)
        {
            if (cancellationToken.IsCancellationRequested) break;

            var job = plan.JobsToRender[i];
            progress?.Report(new SampleFactoryProgress(i, plan.JobsToRender.Count, job.OutputFileName));

            var descriptor = ResolveInstrumentDescriptor(catalog, job);
            if (descriptor is null)
            {
                rejections.Add(new SampleFactoryRejection(
                    job.OutputFileName, job.InstrumentName, job.ProgramName, job.PresetIndex,
                    $"instrument_not_found_or_ambiguous: {job.InstrumentName} ({job.InstrumentClassId ?? "no ClassId"})",
                    -120, -120, 0, 0, null, DateTime.UtcNow));
                var orderedMiss = existingEntries.Values.OrderBy(e => e.FileName).ToList();
                await WriteManifestAsync(manifestPath, orderedMiss, CancellationToken.None).ConfigureAwait(false);
                await WriteJsonAsync(indexPath, BuildSampleIndex(orderedMiss), CancellationToken.None).ConfigureAwait(false);
                await WriteJsonAsync(rejectedPath, rejections, CancellationToken.None).ConfigureAwait(false);
                continue;
            }

            var targetPath = Path.Combine(plan.OutputDirectory, job.OutputFileName);
            var tempPath = targetPath + $".{Guid.NewGuid():N}.tmp";

            try
            {
                var renderedSamples = await Task.Run(() =>
                {
                    using var target = targetFactory(descriptor, sampleRate);
                    if (job.PresetState is { Length: > 0 }) target.LoadState(job.PresetState);
                    if (!string.IsNullOrWhiteSpace(job.PresetPath))
                    {
                        if (!File.Exists(job.PresetPath))
                            throw new FileNotFoundException($"Preset-Datei nicht gefunden: {job.PresetPath}");
                        target.LoadPreset(job.PresetPath);
                    }
                    else if (job.PresetIndex.HasValue)
                    {
                        target.SendProgramChange(job.PresetIndex.Value, 0);
                    }

                    if (job.Notes is { Count: > 0 })
                    {
                        var totalSec = job.TailSeconds == 0.0 && job.Bars is > 0
                            ? (float)(job.Bars.Value * 4.0 * (60.0 / Math.Clamp(job.Bpm, 30, 300)))
                            : (float)(job.Notes.Max(n => n.StartSeconds + n.DurationSeconds) + job.TailSeconds);
                        return target.RenderNotes(sampleRate, job.Notes, totalSec);
                    }
                    return target.RenderPattern(sampleRate, job.Pattern ?? InstrumentPattern.NoteC3Mid, job.Bpm);
                }, cancellationToken).ConfigureAwait(false);

                double expectedDur = job.Notes is { Count: > 0 }
                    ? job.Notes.Max(n => n.StartSeconds + n.DurationSeconds)
                    : (job.Bars ?? 2) * 4.0 * (60.0 / Math.Clamp(job.Bpm, 30, 300));
                var audioHash = ComputeFloatBufferSha256(renderedSamples);

                if (applyQualityGates)
                {
                    var gateRole = string.Equals(job.Style, "OneShot", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(job.Style, "Chords", StringComparison.OrdinalIgnoreCase)
                        ? "OneShot"
                        : (job.Bucket ?? job.Role);
                    var gate = SampleGate.Evaluate(renderedSamples, sampleRate, gateRole, expectedDur, job.Bpm);
                    if (!gate.Accepted)
                    {
                        rejections.Add(new SampleFactoryRejection(
                            job.OutputFileName, descriptor.Name, job.ProgramName, job.PresetIndex,
                            gate.Reason ?? "quality_gate_failed", gate.PeakDbfs, gate.RmsDbfs, gate.DcOffset, gate.DurationSeconds,
                            audioHash, DateTime.UtcNow));
                        continue;
                    }

                    if (!knownAudioHashes.Add(audioHash))
                    {
                        rejections.Add(new SampleFactoryRejection(
                            job.OutputFileName, descriptor.Name, job.ProgramName, job.PresetIndex,
                            "duplicate_audio: identical audio hash already exists in library",
                            gate.PeakDbfs, gate.RmsDbfs, gate.DcOffset, gate.DurationSeconds, audioHash, DateTime.UtcNow));
                        continue;
                    }
                }

                using var doc = AudioDocument.FromSamples(renderedSamples, 2, sampleRate, job.OutputFileName);
                doc.SaveAsWave(tempPath);
                File.Move(tempPath, targetPath, overwrite);

                var analysis = AudioAnalysis.Analyze(doc);
                var loopAnalysis = LoopAnalyzer.Analyze(renderedSamples, 2, sampleRate, manualBpm: job.Bpm);
                var fileSha256 = ComputeSha256(targetPath);
                var presetHash = ComputePresetHash(job.PresetPath, job.PresetState);

                var entry = new SampleFactoryManifestEntry(
                    job.Id,
                    job.OutputFileName,
                    job.OutputFileName,
                    descriptor.Name,
                    descriptor.ClassInfo.ClassId,
                    job.Role,
                    job.Style,
                    job.Bpm,
                    job.Key,
                    job.Pattern?.ToString(),
                    job.Notes?.Count ?? 0,
                    doc.SampleRate,
                    doc.Channels,
                    analysis.DurationSeconds,
                    analysis.PeakDbfs,
                    loopAnalysis.Bpm ?? analysis.EstimatedBpm,
                    Math.Max(analysis.BpmConfidence, loopAnalysis.TempoConfidence),
                    loopAnalysis.EstimatedKey ?? analysis.EstimatedKey,
                    Math.Max(analysis.KeyConfidence, loopAnalysis.KeyConfidence),
                    fileSha256,
                    DateTime.UtcNow,
                    loopAnalysis.Category,
                    loopAnalysis.ValidationStatus,
                    loopAnalysis.DownbeatFrame,
                    loopAnalysis.PhaseConfidence,
                    Bucket: job.Bucket,
                    ProgramName: job.ProgramName,
                    ProgramIndex: job.PresetIndex,
                    PresetPath: job.PresetPath,
                    PresetHash: presetHash,
                    Register: job.Register,
                    Bars: job.Bars,
                    AudioHash: audioHash,
                    Tags: job.Tags);

                existingEntries[entry.FileName] = entry;
                renderedEntries.Add(entry);
                // Checkpoint after every accepted job so a crash never leaves unrecorded outputs.
                var orderedCp = existingEntries.Values.OrderBy(e => e.FileName).ToList();
                await WriteManifestAsync(manifestPath, orderedCp, CancellationToken.None).ConfigureAwait(false);
                await WriteJsonAsync(indexPath, BuildSampleIndex(orderedCp), CancellationToken.None).ConfigureAwait(false);
                if (rejections.Count > 0)
                    await WriteJsonAsync(rejectedPath, rejections, CancellationToken.None).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                rejections.Add(new SampleFactoryRejection(
                    job.OutputFileName, descriptor.Name, job.ProgramName, job.PresetIndex,
                    $"render_error: {ex.Message}", -120, -120, 0, 0, null, DateTime.UtcNow));
                await WriteJsonAsync(rejectedPath, rejections, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                if (File.Exists(tempPath)) try { File.Delete(tempPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        var orderedEntries = existingEntries.Values.OrderBy(e => e.FileName).ToList();
        await WriteManifestAsync(manifestPath, orderedEntries, CancellationToken.None).ConfigureAwait(false);
        await WriteJsonAsync(indexPath, BuildSampleIndex(orderedEntries), CancellationToken.None).ConfigureAwait(false);
        if (rejections.Count > 0)
            await WriteJsonAsync(rejectedPath, rejections, CancellationToken.None).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new SampleFactoryProgress(plan.JobsToRender.Count, plan.JobsToRender.Count, "Fertig"));
        return new SampleFactoryBatchResult(renderedEntries, rejections, plan.SkippedExisting, rejections.Count > 0 ? rejectedPath : null);
    }
}