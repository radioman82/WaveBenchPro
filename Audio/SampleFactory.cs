using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Vst3;

namespace WellenEditor;

public sealed record SampleFactoryJob(
    string Id,
    string InstrumentName,
    string OutputFileName,
    string Role,
    string Style,
    double Bpm,
    string? Key,
    InstrumentPattern? Pattern = null,
    IReadOnlyList<MidiNoteEvent>? Notes = null,
    byte[]? PresetState = null,
    double TailSeconds = 0.5);

public sealed record SampleFactoryManifestEntry(
    string Id,
    string FileName,
    string RelativePath,
    string InstrumentName,
    string InstrumentClassId,
    string Role,
    string Style,
    double Bpm,
    string? Key,
    string? Pattern,
    int NoteCount,
    int SampleRate,
    int Channels,
    double DurationSeconds,
    double PeakDbfs,
    double? DetectedBpm,
    double BpmConfidence,
    string? DetectedKey,
    double KeyConfidence,
    string Sha256,
    DateTime CreatedUtc,
    SampleCategory? Category = null,
    LoopValidationStatus? ValidationStatus = null,
    long? DownbeatFrame = null,
    double? PhaseConfidence = null);

public sealed record SampleFactoryPlan(
    string OutputDirectory,
    int TotalJobs,
    int SkippedExisting,
    IReadOnlyList<SampleFactoryJob> JobsToRender);

public sealed record SampleFactoryProgress(int Completed, int Total, string CurrentFile);

/// <summary>
/// Batch sample generation and manifest/index management on top of Vst3OfflineRenderer and AudioAnalysis.
/// </summary>
public static class SampleFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public static SampleFactoryPlan BuildPlan(
        string outputDirectory, IReadOnlyList<SampleFactoryJob> jobs, bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(jobs);

        var toRender = new List<SampleFactoryJob>();
        int skipped = 0;
        foreach (var job in jobs)
        {
            if (string.IsNullOrWhiteSpace(job.OutputFileName) || Path.GetFileName(job.OutputFileName) != job.OutputFileName ||
                job.OutputFileName.Contains(':') || !job.OutputFileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Sample Factory benötigt einfache WAV-Dateinamen innerhalb des Zielordners.");
            var targetPath = Path.Combine(outputDirectory, job.OutputFileName);
            if (!overwrite && File.Exists(targetPath)) skipped++;
            else toRender.Add(job);
        }
        return new SampleFactoryPlan(Path.GetFullPath(outputDirectory), jobs.Count, skipped, toRender);
    }

    public static async Task<IReadOnlyList<SampleFactoryManifestEntry>> ExecuteBatchAsync(
        string outputDirectory,
        IReadOnlyList<SampleFactoryJob> jobs,
        bool overwrite = false,
        int sampleRate = 44100,
        IProgress<SampleFactoryProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var plan = BuildPlan(outputDirectory, jobs, overwrite);
        Directory.CreateDirectory(plan.OutputDirectory);

        var catalog = Vst3InstrumentCatalog.LoadCache();
        if (catalog.Count == 0) catalog = Vst3InstrumentCatalog.Scan();

        var manifestPath = Path.Combine(plan.OutputDirectory, "sample_manifest.json");
        var existingEntries = LoadManifest(manifestPath).ToDictionary(e => e.FileName, StringComparer.OrdinalIgnoreCase);
        var renderedEntries = new List<SampleFactoryManifestEntry>();

        for (var i = 0; i < plan.JobsToRender.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var job = plan.JobsToRender[i];
            progress?.Report(new SampleFactoryProgress(i, plan.JobsToRender.Count, job.OutputFileName));

            var descriptor = catalog.FirstOrDefault(d =>
                d.Name.Contains(job.InstrumentName, StringComparison.OrdinalIgnoreCase) ||
                d.ClassInfo.ClassId.Equals(job.InstrumentName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"VST3-Instrument nicht gefunden: {job.InstrumentName}");

            var targetPath = Path.Combine(plan.OutputDirectory, job.OutputFileName);
            var tempPath = targetPath + $".{Guid.NewGuid():N}.tmp";

            try
            {
                var renderedSamples = await Task.Run(() =>
                {
                    using var module = Vst3Module.Load(descriptor.Path);
                    var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                    using var plugin = module.CreatePlugin(classInfo, sampleRate, 512);
                    if (job.PresetState is { Length: > 0 }) plugin.LoadState(job.PresetState);
                    if (job.Notes is { Count: > 0 })
                    {
                        var totalSec = (float)(job.Notes.Max(n => n.StartSeconds + n.DurationSeconds) + job.TailSeconds);
                        return Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, job.Notes, totalSec);
                    }
                    return Vst3OfflineRenderer.RenderInstrumentPattern(plugin, sampleRate, job.Pattern ?? InstrumentPattern.NoteC3Mid, job.Bpm);
                }, cancellationToken).ConfigureAwait(false);

                using var doc = AudioDocument.FromSamples(renderedSamples, 2, sampleRate, job.OutputFileName);
                doc.SaveAsWave(tempPath);
                File.Move(tempPath, targetPath, overwrite);

                var analysis = AudioAnalysis.Analyze(doc);
                var loopAnalysis = LoopAnalyzer.Analyze(renderedSamples, 2, sampleRate, manualBpm: job.Bpm);
                var sha256 = ComputeSha256(targetPath);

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
                    sha256,
                    DateTime.UtcNow,
                    loopAnalysis.Category,
                    loopAnalysis.ValidationStatus,
                    loopAnalysis.DownbeatFrame,
                    loopAnalysis.PhaseConfidence);

                existingEntries[entry.FileName] = entry;
                renderedEntries.Add(entry);
            }
            finally
            {
                if (File.Exists(tempPath)) try { File.Delete(tempPath); } catch { }
            }
        }

        await WriteManifestAsync(manifestPath, existingEntries.Values.OrderBy(e => e.FileName).ToList(), cancellationToken).ConfigureAwait(false);
        progress?.Report(new SampleFactoryProgress(plan.JobsToRender.Count, plan.JobsToRender.Count, "Fertig"));
        return renderedEntries;
    }

    public static IReadOnlyList<SampleFactoryManifestEntry> LoadManifest(string manifestPath)
    {
        if (!File.Exists(manifestPath)) return Array.Empty<SampleFactoryManifestEntry>();
        var json = File.ReadAllText(manifestPath);
        return JsonSerializer.Deserialize<List<SampleFactoryManifestEntry>>(json, JsonOptions) ?? new List<SampleFactoryManifestEntry>();
    }

    public static IReadOnlyList<SampleFactoryManifestEntry> FilterLibrary(
        string directory, string? style = null, string? role = null, double? minBpm = null, double? maxBpm = null, string? key = null, bool validatedOnly = false)
    {
        var manifestPath = Path.Combine(directory, "sample_manifest.json");
        var entries = LoadManifest(manifestPath);
        return entries.Where(e =>
            (string.IsNullOrWhiteSpace(style) || e.Style.Contains(style, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(role) || e.Role.Contains(role, StringComparison.OrdinalIgnoreCase)) &&
            (!minBpm.HasValue || e.Bpm >= minBpm.Value) &&
            (!maxBpm.HasValue || e.Bpm <= maxBpm.Value) &&
            (string.IsNullOrWhiteSpace(key) || string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(e.DetectedKey, key, StringComparison.OrdinalIgnoreCase)) &&
            (!validatedOnly || e.ValidationStatus == LoopValidationStatus.Validated)).ToList();
    }

    private static async Task WriteManifestAsync(string path, List<SampleFactoryManifestEntry> entries, CancellationToken ct)
    {
        var temp = path + $".{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(entries, JsonOptions);
        await File.WriteAllTextAsync(temp, json, ct).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    private static string ComputeSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
    }
}
