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
    string[]? Tags = null,
    string? CriticStatus = null,
    string[]? CriticIssues = null);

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
public static partial class SampleFactory
{
    public const int DefaultMaxFilesPerBatch = 500;

    /// <summary>
    /// Evaluates a rendered one-shot via Stage-1 <see cref="AudioCritic"/> DSP rules.
    /// Failed candidates receive status <c>review</c> instead of automatic promotion into production kits.
    /// </summary>
    public static (string Status, string[] Issues) EvaluateOneShotWithCritic(
        float[] samples,
        int channels,
        int sampleRate,
        string? expectedRole,
        ClapCritiqueResult? clap = null)
    {
        var report = AudioCritic.Evaluate(
            samples,
            channels,
            sampleRate,
            new AudioCriticRequest(Mode: "oneshot", ExpectedRole: expectedRole),
            clap);
        return (report.Pass ? "accepted" : "review", report.Issues.ToArray());
    }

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

}