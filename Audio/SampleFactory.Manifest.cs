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
    public static string SanitizeSlug(string? value, string fallback = "Default")
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Trim().Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray();
        var collapsed = string.Join("_", new string(chars).Split('_', StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(collapsed) ? fallback : collapsed;
    }

    public static string BuildSampleFileName(
        string instrumentName,
        string? programName,
        int? programIndex,
        string role,
        string? key,
        double bpm,
        string? collisionSuffix = null)
    {
        var vstSlug = SanitizeSlug(instrumentName, "Instrument");
        var progBase = !string.IsNullOrWhiteSpace(programName)
            ? SanitizeSlug(programName, "Preset")
            : programIndex.HasValue
                ? $"Prog{programIndex.Value:D3}"
                : "Current";
        // Strip duplicate instrument prefix when the preset filename already starts with "<PluginName>_".
        if (progBase.StartsWith(vstSlug + "_", StringComparison.OrdinalIgnoreCase) && progBase.Length > vstSlug.Length + 1)
            progBase = progBase[(vstSlug.Length + 1)..];
        var progSlug = programIndex.HasValue ? $"P{programIndex.Value:D3}_{progBase}" : progBase;
        var roleSlug = SanitizeSlug(role, "Sample");
        var keySlug = SanitizeSlug(key, "NoKey");
        var bpmSlug = $"{Math.Round(bpm):0}bpm";
        var suffix = string.IsNullOrWhiteSpace(collisionSuffix) ? string.Empty : $"_{SanitizeSlug(collisionSuffix, "x")}";
        return $"{vstSlug}_{progSlug}_{roleSlug}_{keySlug}_{bpmSlug}{suffix}.wav";
    }

    public static async Task<CatalogBatchResult> ExecuteCatalogBatchAsync(
        string outputDirectory,
        IReadOnlyList<VstCatalogRenderItem> renderItems,
        VstCatalogRenderOptions options,
        IReadOnlyList<Vst3InstrumentDescriptor>? instrumentCatalog = null,
        IProgress<CatalogBatchProgress>? progress = null,
        Action<string>? logLine = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(renderItems);
        ArgumentNullException.ThrowIfNull(options);

        var fullOutDir = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(fullOutDir);

        var catalog = instrumentCatalog is { Count: > 0 } ? instrumentCatalog : Vst3InstrumentCatalog.LoadCache();
        if (catalog.Count == 0) catalog = Vst3InstrumentCatalog.Scan();

        int saved = 0, skipped = 0, silent = 0, failed = 0;
        var errors = new List<string>();
        int total = renderItems.Count;

        var grouped = renderItems
            .GroupBy(it => it.Preset.Vst3Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        int completedSoFar = 0;
        foreach (var group in grouped)
        {
            if (cancellationToken.IsCancellationRequested) break;
            var vstPath = group.Key;
            var instName = group.First().Preset.Instrument;
            var items = group.ToList();

            var descriptor = catalog.FirstOrDefault(d => string.Equals(d.Path, vstPath, StringComparison.OrdinalIgnoreCase))
                ?? catalog.FirstOrDefault(d => string.Equals(d.Name, instName, StringComparison.OrdinalIgnoreCase));

            if (descriptor is null)
            {
                var err = $"VST3-Instrument nicht im WaveBench-Scan gefunden: {instName} ({vstPath})";
                errors.Add(err);
                failed += items.Count;
                completedSoFar += items.Count;
                logLine?.Invoke($"✗ {err}");
                progress?.Report(new CatalogBatchProgress(completedSoFar, total, saved, skipped, silent, failed, instName));
                continue;
            }

            double startPad = Math.Clamp(options.StartPadSeconds, 0.0, 0.5);
            double holdSec = Math.Clamp(options.HoldSeconds, 0.1, 15.0);
            double totalSec = Math.Max(holdSec + 0.1, Math.Clamp(options.TotalSeconds, 0.3, 20.0));
            float vel = Math.Clamp(options.Velocity / 127.0f, 0.05f, 1.0f);

            var workerJobs = new List<WaveBenchPro.Mcp.VstJobRequest>(items.Count);
            foreach (var item in items)
            {
                var outPath = Path.Combine(fullOutDir, item.RelativeWavPath);
                var notes = item.MidiNotes
                    .Select(n => new WaveBenchPro.Mcp.VstJobNote { Pitch = n, Velocity = vel, StartSec = startPad, DurSec = holdSec })
                    .ToList();

                workerJobs.Add(new WaveBenchPro.Mcp.VstJobRequest
                {
                    Kind = "render_instrument_clip",
                    PluginPath = descriptor.Path,
                    ClassId = descriptor.ClassInfo.ClassId,
                    PluginName = descriptor.Name,
                    Vendor = descriptor.Vendor,
                    SampleRate = options.SampleRate,
                    Bpm = 120.0,
                    TotalDurationSeconds = startPad + totalSec,
                    Notes = notes,
                    RawPresetPath = item.Preset.IsRawStatePreset ? item.Preset.LocalPresetPath : null,
                    PresetPath = !item.Preset.IsRawStatePreset ? item.Preset.LocalPresetPath : null,
                    ProgramIndex = item.Preset.ProgramIndex,
                    ProgramName = item.Preset.PresetName,
                    OutputWavPath = outPath,
                    ApplyPostProcess = true,
                    StartPadSeconds = startPad,
                    NormalizeDb = options.NormalizeDb,
                    FadeOutMs = options.FadeOutMs,
                    SkipExisting = options.SkipExisting,
                    SilencePeakThreshold = 1e-3f
                });
            }

            var batchReq = new WaveBenchPro.Mcp.VstBatchJobRequest
            {
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                SampleRate = options.SampleRate,
                Jobs = workerJobs
            };

            int groupBase = completedSoFar;
            progress?.Report(new CatalogBatchProgress(groupBase, total, saved, skipped, silent, failed, $"Lade {descriptor.Name}…"));
            logLine?.Invoke($"▶ Starte {descriptor.Name}: {items.Count} Samples …");

            var batchRes = await WaveBenchPro.Mcp.VstJobRunner.RunBatchAsync(
                batchReq,
                idleTimeoutMs: 90_000,
                onProgress: (cur, _, label) =>
                    progress?.Report(new CatalogBatchProgress(Math.Min(groupBase + cur, total), total, saved, skipped, silent, failed, label)),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var res = i < batchRes.Results.Count ? batchRes.Results[i] : null;
                if (res is null)
                {
                    failed++;
                    var err = $"{item.RelativeWavPath}: {batchRes.Error ?? "kein Ergebnis"}";
                    errors.Add(err);
                    logLine?.Invoke($"✗ {err}");
                }
                else if (!res.Success)
                {
                    failed++;
                    var err = $"{item.RelativeWavPath}: {res.Error}";
                    errors.Add(err);
                    logLine?.Invoke($"✗ {err}");
                }
                else if (res.Skipped)
                {
                    skipped++;
                    logLine?.Invoke($"↷ {item.RelativeWavPath} (vorhanden)");
                }
                else if (res.Silent)
                {
                    silent++;
                    logLine?.Invoke($"○ {item.RelativeWavPath} (stille, peak={res.Peak:0.000})");
                }
                else
                {
                    saved++;
                    logLine?.Invoke($"✓ {item.RelativeWavPath}  (peak={res.Peak:0.00})");
                }
            }

            completedSoFar += items.Count;
            progress?.Report(new CatalogBatchProgress(completedSoFar, total, saved, skipped, silent, failed, descriptor.Name));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new CatalogBatchResult(total, saved, skipped, silent, failed, errors, fullOutDir);
    }

    private static string? ComputePresetHash(string? presetPath, byte[]? presetState)
    {
        if (!string.IsNullOrWhiteSpace(presetPath) && File.Exists(presetPath))
            return ComputeSha256(presetPath);
        if (presetState is { Length: > 0 })
            return Convert.ToHexStringLower(SHA256.HashData(presetState));
        return null;
    }

    public static IReadOnlyList<SampleFactoryManifestEntry> LoadManifest(string manifestPath)
    {
        if (!File.Exists(manifestPath)) return Array.Empty<SampleFactoryManifestEntry>();
        try
        {
            var json = File.ReadAllText(manifestPath);
            if (string.IsNullOrWhiteSpace(json)) return Array.Empty<SampleFactoryManifestEntry>();
            return JsonSerializer.Deserialize<List<SampleFactoryManifestEntry>>(json, JsonOptions) ?? new List<SampleFactoryManifestEntry>();
        }
        catch (JsonException)
        {
            return Array.Empty<SampleFactoryManifestEntry>();
        }
    }

    public static IReadOnlyList<SampleFactoryRejection> LoadRejections(string rejectedPath)
    {
        if (!File.Exists(rejectedPath)) return Array.Empty<SampleFactoryRejection>();
        try
        {
            var json = File.ReadAllText(rejectedPath);
            if (string.IsNullOrWhiteSpace(json)) return Array.Empty<SampleFactoryRejection>();
            return JsonSerializer.Deserialize<List<SampleFactoryRejection>>(json, JsonOptions) ?? new List<SampleFactoryRejection>();
        }
        catch (JsonException)
        {
            return Array.Empty<SampleFactoryRejection>();
        }
    }

    public static SampleIndex BuildSampleIndex(IReadOnlyList<SampleFactoryManifestEntry> entries)
    {
        var byBucket = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var byInstrument = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var byKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var byBpmRange = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var e in entries)
        {
            var bucket = string.IsNullOrWhiteSpace(e.Bucket) ? e.Role : e.Bucket;
            byBucket[bucket] = byBucket.GetValueOrDefault(bucket) + 1;
            byInstrument[e.InstrumentName] = byInstrument.GetValueOrDefault(e.InstrumentName) + 1;
            var key = string.IsNullOrWhiteSpace(e.Key) ? (e.DetectedKey ?? "Unknown") : e.Key;
            byKey[key] = byKey.GetValueOrDefault(key) + 1;
            var range = e.Bpm < 95 ? "<95" : e.Bpm < 115 ? "95-114" : e.Bpm < 130 ? "115-129" : ">=130";
            byBpmRange[range] = byBpmRange.GetValueOrDefault(range) + 1;
        }

        return new SampleIndex(1, DateTime.UtcNow, entries.Count, byBucket, byInstrument, byKey, byBpmRange);
    }

    public static IReadOnlyList<SampleFactoryManifestEntry> FilterLibrary(
        string directory,
        string? style = null,
        string? role = null,
        double? minBpm = null,
        double? maxBpm = null,
        string? key = null,
        bool validatedOnly = false,
        string? bucket = null,
        string? register = null,
        int? bars = null,
        string? text = null,
        int? limit = null,
        int? randomSeed = null)
    {
        var manifestPath = Path.Combine(directory, "sample_manifest.json");
        var entries = LoadManifest(manifestPath);
        return FilterEntries(entries, style, role, minBpm, maxBpm, key, validatedOnly, bucket, register, bars, text, limit, randomSeed);
    }

    public static IReadOnlyList<SampleFactoryManifestEntry> FilterEntries(
        IReadOnlyList<SampleFactoryManifestEntry> entries,
        string? style = null,
        string? role = null,
        double? minBpm = null,
        double? maxBpm = null,
        string? key = null,
        bool validatedOnly = false,
        string? bucket = null,
        string? register = null,
        int? bars = null,
        string? text = null,
        int? limit = null,
        int? randomSeed = null)
    {
        IEnumerable<SampleFactoryManifestEntry> query = entries.Where(e =>
            (string.IsNullOrWhiteSpace(style) || (e.Style?.Contains(style, StringComparison.OrdinalIgnoreCase) ?? false)) &&
            (string.IsNullOrWhiteSpace(role) || (e.Role?.Contains(role, StringComparison.OrdinalIgnoreCase) ?? false)) &&
            (string.IsNullOrWhiteSpace(bucket) || string.Equals(e.Bucket ?? e.Role, bucket, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(register) || string.Equals(e.Register, register, StringComparison.OrdinalIgnoreCase)) &&
            (!bars.HasValue || e.Bars == bars.Value) &&
            (!minBpm.HasValue || e.Bpm >= minBpm.Value) &&
            (!maxBpm.HasValue || e.Bpm <= maxBpm.Value) &&
            (string.IsNullOrWhiteSpace(key) || string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(e.DetectedKey, key, StringComparison.OrdinalIgnoreCase)) &&
            (!validatedOnly || e.ValidationStatus == LoopValidationStatus.Validated) &&
            (string.IsNullOrWhiteSpace(text) ||
             e.FileName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
             e.InstrumentName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
             (e.ProgramName?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false) ||
             (e.Tags?.Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase)) ?? false)));

        var list = query.ToList();
        if (randomSeed.HasValue && list.Count > 1)
        {
            var rng = new Random(randomSeed.Value);
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
        if (limit.HasValue && limit.Value >= 0 && list.Count > limit.Value)
            return list.Take(limit.Value).ToList();
        return list;
    }

    public static IReadOnlyList<SampleSearchHit> SearchLibrary(
        string directory,
        string? bucket = null,
        string? role = null,
        string? style = null,
        double? minBpm = null,
        double? maxBpm = null,
        string? key = null,
        string? register = null,
        int? bars = null,
        string? text = null,
        bool validatedOnly = false,
        int? limit = 25,
        int? randomSeed = null)
    {
        var matches = FilterLibrary(directory, style, role, minBpm, maxBpm, key, validatedOnly, bucket, register, bars, text, limit, randomSeed);
        return matches.Select(e => new SampleSearchHit(
            e.FileName,
            Path.Combine(directory, e.RelativePath),
            e.InstrumentName,
            e.Bucket ?? e.Role,
            e.Role,
            e.Key ?? e.DetectedKey,
            e.Bpm,
            e.Register,
            e.Bars,
            e.DurationSeconds,
            e.ProgramName,
            e.Tags)).ToList();
    }

    private static async Task WriteManifestAsync(string path, List<SampleFactoryManifestEntry> entries, CancellationToken ct) =>
        await WriteJsonAsync(path, entries, ct).ConfigureAwait(false);

    private static async Task WriteJsonAsync<T>(string path, T payload, CancellationToken ct)
    {
        var temp = path + $".{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        await File.WriteAllTextAsync(temp, json, ct).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    private static string ComputeFloatBufferSha256(float[] samples)
    {
        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string ComputeSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        return Convert.ToHexStringLower(sha.ComputeHash(fs));
    }
}