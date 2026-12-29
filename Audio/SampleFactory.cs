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

namespace WaveBenchPro;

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
    double TailSeconds = 0.5,
    int? PresetIndex = null,
    string? PresetPath = null,
    string? ProgramName = null,
    string? Bucket = null,
    string? Register = null,
    int? Bars = null,
    string[]? Tags = null,
    string? InstrumentClassId = null);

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
    double? PhaseConfidence = null,
    string? Bucket = null,
    string? ProgramName = null,
    int? ProgramIndex = null,
    string? PresetPath = null,
    string? PresetHash = null,
    string? Register = null,
    int? Bars = null,
    string? AudioHash = null,
    string[]? Tags = null);

internal interface ISampleRenderTarget : IDisposable
{
    void LoadState(byte[] state);
    void LoadPreset(string presetPath);
    void SendProgramChange(int programIndex, int channel = 0);
    float[] RenderNotes(int sampleRate, IReadOnlyList<MidiNoteEvent> notes, float totalSeconds);
    float[] RenderPattern(int sampleRate, InstrumentPattern pattern, double bpm);
}

internal sealed class Vst3SampleRenderTarget : ISampleRenderTarget
{
    private readonly Vst3Plugin plugin;

    public Vst3SampleRenderTarget(Vst3InstrumentDescriptor descriptor, int sampleRate)
    {
        var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
        plugin = module.CreatePlugin(classInfo, sampleRate, 512);
    }

    public void LoadState(byte[] state)
    {
        plugin.LoadState(state);
        Vst3OfflineRenderer.WarmupPlugin(plugin, plugin.SampleRate, blocks: 3);
    }
    public void LoadPreset(string presetPath)
    {
        plugin.LoadPreset(presetPath);
        Vst3OfflineRenderer.WarmupPlugin(plugin, plugin.SampleRate, blocks: 3);
    }
    public void SendProgramChange(int programIndex, int channel = 0)
    {
        plugin.SendProgramChange(programIndex, channel);
        Vst3OfflineRenderer.WarmupPlugin(plugin, plugin.SampleRate, blocks: 3);
    }
    public float[] RenderNotes(int sampleRate, IReadOnlyList<MidiNoteEvent> notes, float totalSeconds) =>
        Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, notes, totalSeconds);
    public float[] RenderPattern(int sampleRate, InstrumentPattern pattern, double bpm) =>
        Vst3OfflineRenderer.RenderInstrumentPattern(plugin, sampleRate, pattern, bpm);
    public void Dispose() => plugin.Dispose();
}

public sealed record SampleFactoryPlan(
    string OutputDirectory,
    int TotalJobs,
    int SkippedExisting,
    IReadOnlyList<SampleFactoryJob> JobsToRender,
    long EstimatedBytes = 0,
    double EstimatedDurationSeconds = 0,
    bool HasSufficientDiskSpace = true,
    string? DiskSpaceWarning = null);

public sealed record SampleFactoryProgress(int Completed, int Total, string CurrentFile);

public sealed record CatalogBatchProgress(
    int Completed,
    int Total,
    int Saved,
    int Skipped,
    int Silent,
    int Failed,
    string CurrentLabel);

public sealed record CatalogBatchResult(
    int TotalJobs,
    int Saved,
    int Skipped,
    int Silent,
    int Failed,
    IReadOnlyList<string> Errors,
    string OutputDirectory);

public sealed record SampleFactoryBatchRequest(
    IReadOnlyList<string>? Buckets = null,
    IReadOnlyList<string>? InstrumentNames = null,
    string Key = "C",
    double Bpm = 120.0,
    int? MaxPerBucket = 20,
    int? Bars = null,
    bool ExcludeDuplicates = true,
    string Style = "Generated",
    IReadOnlyDictionary<string, InstrumentPattern>? PatternOverridesByBucket = null);

public sealed record SampleFactoryRejection(
    string FileName,
    string InstrumentName,
    string? ProgramName,
    int? ProgramIndex,
    string Reason,
    double PeakDbfs,
    double RmsDbfs,
    double DcOffset,
    double DurationSeconds,
    string? AudioHash,
    DateTime RejectedUtc);

public sealed record SampleFactoryBatchResult(
    IReadOnlyList<SampleFactoryManifestEntry> Accepted,
    IReadOnlyList<SampleFactoryRejection> Rejected,
    int SkippedExisting,
    string? RejectionReportPath);

public sealed record SampleIndex(
    int SchemaVersion,
    DateTime GeneratedUtc,
    int TotalCount,
    IReadOnlyDictionary<string, int> ByBucket,
    IReadOnlyDictionary<string, int> ByInstrument,
    IReadOnlyDictionary<string, int> ByKey,
    IReadOnlyDictionary<string, int> ByBpmRange);

public sealed record SampleSearchHit(
    string FileName,
    string Path,
    string InstrumentName,
    string Bucket,
    string Role,
    string? Key,
    double Bpm,
    string? Register,
    int? Bars,
    double DurationSeconds,
    string? ProgramName,
    string[]? Tags);

/// <summary>
/// Batch sample generation and manifest/index management on top of Vst3OfflineRenderer and AudioAnalysis.
/// </summary>
public static class SampleFactory
{
    public const int DefaultMaxFilesPerBatch = 500;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public static IReadOnlyList<SampleFactoryJob> BuildJobsFromCatalog(
        CuratedPresetCatalog catalog,
        SampleFactoryBatchRequest request,
        string? presetsBaseDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);

        var requestedBuckets = request.Buckets is { Count: > 0 }
            ? new HashSet<string>(request.Buckets, StringComparer.OrdinalIgnoreCase)
            : null;
        var requestedInstruments = request.InstrumentNames is { Count: > 0 }
            ? new HashSet<string>(request.InstrumentNames, StringComparer.OrdinalIgnoreCase)
            : null;

        var bucketCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var jobs = new List<SampleFactoryJob>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var preset in catalog.Presets)
        {
            if (string.IsNullOrWhiteSpace(preset.PluginName))
                continue;
            if (requestedInstruments is not null && !requestedInstruments.Contains(preset.PluginName))
                continue;

            var bucket = NormalizeBucketName(preset.Category);
            if (requestedBuckets is not null && !requestedBuckets.Contains(bucket))
                continue;

            if (request.MaxPerBucket is int maxPer && maxPer > 0)
            {
                bucketCounts.TryGetValue(bucket, out int curCount);
                if (curCount >= maxPer) continue;
                bucketCounts[bucket] = curCount + 1;
            }

            InstrumentPattern? chosenPattern = null;
            string? patternSuffix = null;
            if (request.PatternOverridesByBucket is not null &&
                request.PatternOverridesByBucket.TryGetValue(bucket, out var userPattern))
            {
                chosenPattern = userPattern;
                patternSuffix = userPattern.ToString();
            }

            var resolved = SampleRoleMatrix.Resolve(
                bucket,
                request.Bpm,
                requestedPattern: chosenPattern,
                requestedRegister: null,
                requestedBars: request.Bars);

            var presetPath = PresetCatalogStore.ResolvePresetFilePath(preset, presetsBaseDirectory);
            var fileName = BuildSampleFileName(
                preset.PluginName,
                preset.Name,
                null,
                bucket,
                request.Key,
                request.Bpm,
                patternSuffix);

            if (!usedNames.Add(fileName))
            {
                var shortHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(preset.Id)))[..6];
                fileName = BuildSampleFileName(
                    preset.PluginName,
                    preset.Name,
                    null,
                    bucket,
                    request.Key,
                    request.Bpm,
                    string.IsNullOrWhiteSpace(patternSuffix) ? shortHash : $"{patternSuffix}_{shortHash}");
            }

            var tags = new List<string> { "curated", bucket.ToLowerInvariant() };
            if (!string.IsNullOrWhiteSpace(preset.Character)) tags.Add(preset.Character);

            jobs.Add(new SampleFactoryJob(
                Id: $"sf_{SanitizeSlug(preset.Id, "preset")}",
                InstrumentName: preset.PluginName,
                OutputFileName: fileName,
                Role: bucket,
                Style: request.Style,
                Bpm: request.Bpm,
                Key: request.Key,
                Pattern: resolved.Pattern,
                Notes: null,
                TailSeconds: bucket.Equals("Drums", StringComparison.OrdinalIgnoreCase) ? 0.5 : 0.5,
                PresetIndex: null,
                PresetPath: presetPath,
                ProgramName: preset.Name,
                Bucket: bucket,
                Register: resolved.Register,
                Bars: resolved.Bars,
                Tags: tags.ToArray()));
        }

        return jobs;
    }

    private static string NormalizeBucketName(string? category) => category?.Trim().ToLowerInvariant() switch
    {
        "drums" => "Drums",
        "bass" => "Bass",
        "pad" => "Pad",
        "keys" => "Keys",
        "lead" => "Lead",
        "pluck" => "Pluck",
        _ => "Keys"
    };

    private static readonly (string Name, string FileSlug, int Semitone)[] ChromaticRoots =
    [
        ("C", "C", 0), ("C#", "Cs", 1), ("D", "D", 2), ("D#", "Ds", 3),
        ("E", "E", 4), ("F", "F", 5), ("F#", "Fs", 6), ("G", "G", 7),
        ("G#", "Gs", 8), ("A", "A", 9), ("A#", "As", 10), ("B", "B", 11)
    ];

    /// <summary>
    /// Builds 24 jobs (12 major + 12 minor triads) across all chromatic keys for a single sound/preset.
    /// </summary>
    public static IReadOnlyList<SampleFactoryJob> BuildChordAllKeysJobs(
        string instrumentName,
        string? instrumentClassId,
        string bucket,
        double bpm,
        int bars = 2,
        string? presetPath = null,
        string? programName = null,
        string style = "Chords")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instrumentName);
        var normBucket = NormalizeBucketName(bucket);
        var clampedBpm = Math.Clamp(bpm > 0 ? bpm : 120.0, 30.0, 300.0);
        var effectiveBars = Math.Clamp(bars, 1, 8);
        var chordDurationSec = effectiveBars * 4.0 * (60.0 / clampedBpm);
        int baseOctaveMidi = normBucket.Equals("Bass", StringComparison.OrdinalIgnoreCase) ? 36 : 60; // C2 for Bass, C4 otherwise
        var presetLabel = string.IsNullOrWhiteSpace(programName) ? "ActiveSound" : programName;

        var jobs = new List<SampleFactoryJob>(24);
        foreach (var (rootName, rootSlug, semi) in ChromaticRoots)
        {
            foreach (var isMinor in new[] { false, true })
            {
                var chordName = isMinor ? $"{rootName}m" : rootName;
                var chordSlug = isMinor ? $"{rootSlug}m" : rootSlug;
                int rootMidi = baseOctaveMidi + semi;
                int thirdMidi = rootMidi + (isMinor ? 3 : 4);
                int fifthMidi = rootMidi + 7;

                var notes = new List<MidiNoteEvent>
                {
                    new(rootMidi, 0.85f, 0.0, Math.Max(0.25, chordDurationSec - 0.05)),
                    new(thirdMidi, 0.82f, 0.0, Math.Max(0.25, chordDurationSec - 0.05)),
                    new(fifthMidi, 0.82f, 0.0, Math.Max(0.25, chordDurationSec - 0.05))
                };

                var fileName = BuildSampleFileName(instrumentName, presetLabel, null, normBucket, chordSlug, clampedBpm, "Chord");
                var idSeed = $"{instrumentClassId ?? instrumentName}|{presetPath ?? presetLabel}|{normBucket}|chord|{chordName}|{Math.Round(clampedBpm):0}|{effectiveBars}";
                var idHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(idSeed)))[..8];

                jobs.Add(new SampleFactoryJob(
                    Id: $"sf_chord_{SanitizeSlug(instrumentName, "inst")}_{chordSlug}_{idHash}",
                    InstrumentName: instrumentName,
                    OutputFileName: fileName,
                    Role: normBucket,
                    Style: style,
                    Bpm: clampedBpm,
                    Key: chordName,
                    Pattern: InstrumentPattern.CustomNotes,
                    Notes: notes,
                    TailSeconds: 0.5,
                    PresetPath: presetPath,
                    ProgramName: presetLabel,
                    Bucket: normBucket,
                    Register: normBucket.Equals("Bass", StringComparison.OrdinalIgnoreCase) ? "C2" : "C4",
                    Bars: effectiveBars,
                    Tags: ["chord", chordName, normBucket.ToLowerInvariant()],
                    InstrumentClassId: instrumentClassId));
            }
        }
        return jobs;
    }

    /// <summary>
    /// Builds chromatic one-shot jobs for every semitone in the target range for a single sound/preset.
    /// </summary>
    public static IReadOnlyList<SampleFactoryJob> BuildOneShotAllNotesJobs(
        string instrumentName,
        string? instrumentClassId,
        string bucket,
        double bpm,
        string? presetPath = null,
        string? programName = null,
        int? startMidi = null,
        int? endMidi = null,
        string style = "OneShot")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instrumentName);
        var normBucket = NormalizeBucketName(bucket);
        var clampedBpm = Math.Clamp(bpm > 0 ? bpm : 120.0, 30.0, 300.0);
        int minPitch = Math.Clamp(startMidi ?? (normBucket.Equals("Bass", StringComparison.OrdinalIgnoreCase) ? 36 : 48), 24, 96); // C2..B3 for Bass, C3..C5 otherwise
        int maxPitch = Math.Clamp(endMidi ?? (normBucket.Equals("Bass", StringComparison.OrdinalIgnoreCase) ? 59 : 72), minPitch, 108);
        double noteDurSec = Math.Clamp(60.0 / clampedBpm, 0.35, 1.0);
        var presetLabel = string.IsNullOrWhiteSpace(programName) ? "ActiveSound" : programName;

        var jobs = new List<SampleFactoryJob>(maxPitch - minPitch + 1);
        for (int pitch = minPitch; pitch <= maxPitch; pitch++)
        {
            var noteName = MidiTrackAnalyzer.MidiToNoteName(pitch);
            var noteSlug = noteName.Replace('#', 's');
            var notes = new List<MidiNoteEvent> { new(pitch, 0.88f, 0.0, noteDurSec) };
            var fileName = BuildSampleFileName(instrumentName, presetLabel, null, normBucket, noteSlug, clampedBpm, "OneShot");
            var idSeed = $"{instrumentClassId ?? instrumentName}|{presetPath ?? presetLabel}|{normBucket}|oneshot|{pitch}|{Math.Round(clampedBpm):0}";
            var idHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(idSeed)))[..8];

            jobs.Add(new SampleFactoryJob(
                Id: $"sf_shot_{SanitizeSlug(instrumentName, "inst")}_{noteSlug}_{idHash}",
                InstrumentName: instrumentName,
                OutputFileName: fileName,
                Role: normBucket,
                Style: style,
                Bpm: clampedBpm,
                Key: noteName,
                Pattern: InstrumentPattern.CustomNotes,
                Notes: notes,
                TailSeconds: 0.5,
                PresetPath: presetPath,
                ProgramName: presetLabel,
                Bucket: normBucket,
                Register: noteName,
                Bars: 1,
                Tags: ["oneshot", noteName, normBucket.ToLowerInvariant()],
                InstrumentClassId: instrumentClassId));
        }
        return jobs;
    }

    public static IReadOnlyList<SampleFactoryJob> BuildJobs(
        PresetInventory inventory,
        SampleFactoryBatchRequest request)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(request);

        var filtered = PresetInventoryStore.FilterInventory(
            inventory,
            new PresetInventoryFilter(
                Buckets: null,
                InstrumentNames: request.InstrumentNames,
                MaxPerBucket: null,
                ExcludeDuplicates: request.ExcludeDuplicates,
                ExcludeSilent: true));

        var requestedBuckets = request.Buckets is { Count: > 0 }
            ? new HashSet<string>(request.Buckets, StringComparer.OrdinalIgnoreCase)
            : null;
        var bucketCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        var jobs = new List<SampleFactoryJob>(filtered.Count);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in filtered)
        {
            var (bucket, hintedPattern) = SampleRoleMatrix.InferPresetHint(
                item.Entry.ProgramName,
                item.Entry.VendorFolder,
                item.Entry.Bucket!);
            if (requestedBuckets is not null && !requestedBuckets.Contains(bucket))
                continue;
            if (request.MaxPerBucket is int maxPer && maxPer > 0)
            {
                bucketCounts.TryGetValue(bucket, out int curCount);
                if (curCount >= maxPer) continue;
                bucketCounts[bucket] = curCount + 1;
            }

            InstrumentPattern? chosenPattern = hintedPattern;
            string? patternSuffix = null;
            if (request.PatternOverridesByBucket is not null &&
                request.PatternOverridesByBucket.TryGetValue(bucket, out var userPattern))
            {
                chosenPattern = userPattern;
                patternSuffix = userPattern.ToString();
            }

            var isSeamlessLoopPattern = chosenPattern is InstrumentPattern.BassSequencer1451
                or InstrumentPattern.DrumKick4x4
                or InstrumentPattern.DrumSnare8ths
                or InstrumentPattern.DrumHiHat16ths;
            var requestedBarsForPattern = chosenPattern == InstrumentPattern.BassSequencer1451
                ? 2
                : isSeamlessLoopPattern ? 1 : request.Bars;
            var resolved = SampleRoleMatrix.Resolve(
                bucket,
                request.Bpm,
                requestedPattern: chosenPattern,
                requestedRegister: item.Entry.BestRegister,
                requestedBars: requestedBarsForPattern);

            IReadOnlyList<MidiNoteEvent>? customNotes = null;
            if (isSeamlessLoopPattern)
            {
                var baseNotes = Vst3OfflineRenderer.GetPatternNotes(resolved.Pattern, request.Bpm, out _);
                customNotes = resolved.Pattern == InstrumentPattern.BassSequencer1451
                    ? MidiKeyTranspose.Transpose(baseNotes, MidiKeyTranspose.GetBassSemitoneOffset(request.Key))
                    : baseNotes;
            }

            var baseName = BuildSampleFileName(
                item.Instrument.InstrumentName,
                item.Entry.ProgramName,
                item.Entry.ProgramIndex,
                bucket,
                request.Key,
                request.Bpm,
                patternSuffix);

            var fileName = baseName;
            if (!usedNames.Add(fileName))
            {
                var hashSeed = $"{item.Instrument.InstrumentKey}|{item.Entry.Id}|{item.Entry.PresetPath}|{resolved.Pattern}";
                var shortHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(hashSeed)))[..6];
                var combinedSuffix = string.IsNullOrWhiteSpace(patternSuffix) ? shortHash : $"{patternSuffix}_{shortHash}";
                fileName = BuildSampleFileName(
                    item.Instrument.InstrumentName,
                    item.Entry.ProgramName,
                    item.Entry.ProgramIndex,
                    bucket,
                    request.Key,
                    request.Bpm,
                    combinedSuffix);
                int counter = 2;
                while (!usedNames.Add(fileName))
                {
                    fileName = BuildSampleFileName(
                        item.Instrument.InstrumentName,
                        item.Entry.ProgramName,
                        item.Entry.ProgramIndex,
                        bucket,
                        request.Key,
                        request.Bpm,
                        $"{combinedSuffix}_{counter++}");
                }
            }

            var idSeed = $"{item.Instrument.InstrumentKey}|{item.Entry.Id}|{bucket}|{resolved.Pattern}|{request.Key}|{Math.Round(request.Bpm):0}|{resolved.Bars}";
            var idHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(idSeed)))[..8];
            var jobId = $"sf_{SanitizeSlug(item.Instrument.InstrumentName, "inst")}_{idHash}";

            var tags = new List<string>();
            if (!string.IsNullOrWhiteSpace(item.Entry.VendorFolder)) tags.Add(item.Entry.VendorFolder);
            if (!string.IsNullOrWhiteSpace(item.Entry.SuggestedRole)) tags.Add(item.Entry.SuggestedRole);

            jobs.Add(new SampleFactoryJob(
                jobId,
                item.Instrument.InstrumentName,
                fileName,
                bucket,
                request.Style,
                request.Bpm,
                request.Key,
                resolved.Pattern,
                Notes: customNotes,
                TailSeconds: isSeamlessLoopPattern ? 0.0 : 0.5,
                PresetIndex: item.Entry.ProgramIndex,
                PresetPath: item.Entry.PresetPath,
                ProgramName: item.Entry.ProgramName,
                Bucket: bucket,
                Register: resolved.Register,
                Bars: resolved.Bars,
                Tags: tags.Count > 0 ? tags.ToArray() : null,
                InstrumentClassId: item.Instrument.InstrumentKey));
        }

        return jobs;
    }

    public static SampleFactoryPlan BuildPlan(
        string outputDirectory, IReadOnlyList<SampleFactoryJob> jobs, bool overwrite = false, int sampleRate = 44100, int maxFilesLimit = DefaultMaxFilesPerBatch)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(jobs);

        var toRender = new List<SampleFactoryJob>();
        int skipped = 0;
        double estSeconds = 0.0;
        long estBytes = 0;

        foreach (var job in jobs)
        {
            if (string.IsNullOrWhiteSpace(job.OutputFileName) || Path.GetFileName(job.OutputFileName) != job.OutputFileName ||
                job.OutputFileName.Contains(':') || !job.OutputFileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Sample Factory benötigt einfache WAV-Dateinamen innerhalb des Zielordners.");
            var targetPath = Path.Combine(outputDirectory, job.OutputFileName);
            if (!overwrite && File.Exists(targetPath))
            {
                skipped++;
            }
            else
            {
                toRender.Add(job);
                double sec = job.Notes is { Count: > 0 }
                    ? job.Notes.Max(n => n.StartSeconds + n.DurationSeconds) + job.TailSeconds
                    : (job.Bars ?? 2) * 4.0 * (60.0 / Math.Clamp(job.Bpm, 30, 300)) + job.TailSeconds;
                estSeconds += sec;
                // 32-bit stereo WAV ~ sampleRate * 2 * 4 bytes/sec + header
                estBytes += (long)(sec * sampleRate * 8) + 4096;
            }
        }

        var fullDir = Path.GetFullPath(outputDirectory);
        bool hasSpace = true;
        string? warning = null;

        if (toRender.Count > maxFilesLimit)
        {
            hasSpace = false;
            warning = $"Batch überschreitet das Limit von {maxFilesLimit} Dateien ({toRender.Count} geplant).";
        }
        else if (estBytes > 0)
        {
            try
            {
                var root = Path.GetPathRoot(fullDir);
                if (!string.IsNullOrWhiteSpace(root))
                {
                    var drive = new DriveInfo(root);
                    if (drive.IsReady && drive.AvailableFreeSpace < (long)(estBytes * 1.1))
                    {
                        hasSpace = false;
                        warning = $"Nicht genügend freier Speicher auf {root}: benötigt ~{estBytes / (1024.0 * 1024.0):0.0} MB, frei {drive.AvailableFreeSpace / (1024.0 * 1024.0):0.0} MB.";
                    }
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning($"[SampleFactory.DriveSpaceCheck] {ex.GetType().Name}: {ex.Message}");
            }
        }

        return new SampleFactoryPlan(fullDir, jobs.Count, skipped, toRender, estBytes, estSeconds, hasSpace, warning);
    }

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