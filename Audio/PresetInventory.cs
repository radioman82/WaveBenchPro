using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using WaveBenchPro.Mcp;

namespace WaveBenchPro;

public sealed record PresetInventoryEntry(
    string Id,
    string SourceKind,
    int? ProgramIndex,
    string? ProgramName,
    string? PresetPath,
    string? VendorFolder,
    string Status,
    string? SuggestedRole,
    string? Bucket,
    string? BestRegister,
    string? RegisterLow,
    string? RegisterHigh,
    double AttackMs,
    double SustainRatio,
    double LowEnergyRatio,
    double HighEnergyRatio,
    double ZeroCrossingRate,
    float Peak,
    float Rms,
    string? AudioHash,
    bool IsSilent,
    string? ErrorMessage = null,
    DateTime? ProbedUtc = null);

public sealed record PresetInventoryInstrument(
    string InstrumentKey,
    string InstrumentName,
    string Vendor,
    string PluginPath,
    DateTime PluginLastWriteUtc,
    string PluginVersion,
    string Status,
    bool ProgramChangeEffective,
    bool PresetFileOnly,
    string? ErrorMessage,
    DateTime LastProbedUtc,
    IReadOnlyList<PresetInventoryEntry> Entries);

public sealed record PresetInventory(
    int SchemaVersion,
    DateTime GeneratedUtc,
    IReadOnlyList<PresetInventoryInstrument> Instruments)
{
    public const int CurrentSchemaVersion = 1;
}

public sealed record PresetInventoryFilter(
    IReadOnlyList<string>? Buckets = null,
    IReadOnlyList<string>? InstrumentNames = null,
    int? MaxPerBucket = null,
    bool ExcludeDuplicates = true,
    bool ExcludeSilent = true);

public sealed record FilteredPresetCandidate(
    PresetInventoryInstrument Instrument,
    PresetInventoryEntry Entry);

public static class PresetInventoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public static string DefaultInventoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WaveBenchPro",
        "preset_inventory.json");

    public static PresetInventory Load(string? path = null)
    {
        var target = path ?? DefaultInventoryPath;
        if (!File.Exists(target))
            return new PresetInventory(PresetInventory.CurrentSchemaVersion, DateTime.UtcNow, Array.Empty<PresetInventoryInstrument>());

        var json = File.ReadAllText(target);
        var loaded = JsonSerializer.Deserialize<PresetInventory>(json, JsonOptions);
        return loaded ?? new PresetInventory(PresetInventory.CurrentSchemaVersion, DateTime.UtcNow, Array.Empty<PresetInventoryInstrument>());
    }

    public static void Save(PresetInventory inventory, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        var target = path ?? DefaultInventoryPath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
        var temp = target + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(inventory, JsonOptions));
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static string BuildCacheKey(string pluginPath, DateTime lastWriteUtc, string pluginVersion) =>
        $"{Path.GetFullPath(pluginPath)}|{lastWriteUtc:O}|{pluginVersion}";

    public static bool CanReuseCachedInstrument(
        PresetInventoryInstrument? cached,
        Vst3InstrumentDescriptor descriptor,
        DateTime currentLastWriteUtc,
        string currentVersion,
        bool forceReprobe)
    {
        if (forceReprobe || cached is null) return false;
        if (string.Equals(cached.Status, "failed", StringComparison.OrdinalIgnoreCase)) return false;
        return string.Equals(cached.PluginPath, descriptor.Path, StringComparison.OrdinalIgnoreCase) &&
               cached.PluginLastWriteUtc == currentLastWriteUtc &&
               string.Equals(cached.PluginVersion, currentVersion, StringComparison.Ordinal);
    }

    public static PresetInventory Merge(
        PresetInventory existing,
        IReadOnlyList<PresetInventoryInstrument> updatedInstruments)
    {
        var byKey = existing.Instruments.ToDictionary(i => i.InstrumentKey, StringComparer.OrdinalIgnoreCase);
        foreach (var inst in updatedInstruments)
            byKey[inst.InstrumentKey] = inst;

        var ordered = byKey.Values
            .OrderBy(i => i.InstrumentName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.InstrumentKey, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new PresetInventory(PresetInventory.CurrentSchemaVersion, DateTime.UtcNow, ordered);
    }

    public static IReadOnlyList<FilteredPresetCandidate> FilterInventory(
        PresetInventory inventory,
        PresetInventoryFilter filter)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(filter);

        var bucketSet = filter.Buckets is { Count: > 0 }
            ? new HashSet<string>(filter.Buckets, StringComparer.OrdinalIgnoreCase)
            : null;
        var instSet = filter.InstrumentNames is { Count: > 0 }
            ? new HashSet<string>(filter.InstrumentNames, StringComparer.OrdinalIgnoreCase)
            : null;

        var candidates = new List<FilteredPresetCandidate>();
        var bucketCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var inst in inventory.Instruments.OrderBy(i => i.InstrumentName, StringComparer.OrdinalIgnoreCase))
        {
            if (instSet is not null && !instSet.Contains(inst.InstrumentName)) continue;
            if (string.Equals(inst.Status, "failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(inst.Status, "unsupported", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var entry in inst.Entries
                .OrderBy(e => e.SourceKind, StringComparer.Ordinal)
                .ThenBy(e => e.ProgramIndex ?? int.MaxValue)
                .ThenBy(e => e.ProgramName ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(e => e.Id, StringComparer.Ordinal))
            {
                if (filter.ExcludeDuplicates && string.Equals(entry.Status, "duplicate-of-first", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (filter.ExcludeSilent && (entry.IsSilent || string.Equals(entry.Status, "silent", StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (string.Equals(entry.Status, "failed", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(entry.Status, "unsupported", StringComparison.OrdinalIgnoreCase))
                    continue;

                var bucket = entry.Bucket ?? SampleBuckets.MapRoleToBucket(entry.SuggestedRole, entry.IsSilent);
                if (string.IsNullOrWhiteSpace(bucket)) continue;
                if (bucketSet is not null && !bucketSet.Contains(bucket)) continue;

                if (filter.MaxPerBucket is int max && max > 0)
                {
                    bucketCounts.TryGetValue(bucket, out int count);
                    if (count >= max) continue;
                    bucketCounts[bucket] = count + 1;
                }

                candidates.Add(new FilteredPresetCandidate(inst, entry with { Bucket = bucket }));
            }
        }

        return candidates;
    }
}

public static class PresetInventoryScanner
{
    public static async Task<PresetInventory> ScanAsync(
        IReadOnlyList<Vst3InstrumentDescriptor>? catalog = null,
        string? inventoryPath = null,
        bool forceReprobe = false,
        int sampleRate = 44100,
        IProgress<(int Completed, int Total, string InstrumentName)>? progress = null,
        CancellationToken cancellationToken = default,
        int maxProgramsPerInstrument = 24,
        Action<int, int, string>? onPresetProgress = null,
        Action<PresetInventory>? onInstrumentCompleted = null)
    {
        var instruments = catalog ?? Vst3InstrumentCatalog.LoadCache();
        if (instruments.Count == 0 && catalog is null)
            instruments = Vst3InstrumentCatalog.Scan();

        return await ScanWithRunnerAsync(
            instruments,
            (req, timeoutMs) => VstJobRunner.RunAsync(req, timeoutMs, onPresetProgress, cancellationToken),
            inventoryPath,
            forceReprobe,
            sampleRate,
            progress,
            cancellationToken,
            maxProgramsPerInstrument,
            onInstrumentCompleted).ConfigureAwait(false);
    }

    internal static async Task<PresetInventory> ScanWithRunnerAsync(
        IReadOnlyList<Vst3InstrumentDescriptor> instruments,
        Func<VstJobRequest, int, Task<VstJobResult>> jobRunner,
        string? inventoryPath = null,
        bool forceReprobe = false,
        int sampleRate = 44100,
        IProgress<(int Completed, int Total, string InstrumentName)>? progress = null,
        CancellationToken cancellationToken = default,
        int maxProgramsPerInstrument = 24,
        Action<PresetInventory>? onInstrumentCompleted = null)
    {
        var existing = PresetInventoryStore.Load(inventoryPath);
        var cachedByKey = existing.Instruments.ToDictionary(i => i.InstrumentKey, StringComparer.OrdinalIgnoreCase);
        var updated = new List<PresetInventoryInstrument>();
        var currentInventory = existing;

        for (int i = 0; i < instruments.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var desc = instruments[i];
            progress?.Report((i, instruments.Count, desc.Name));

            var key = string.IsNullOrWhiteSpace(desc.ClassInfo.ClassId) ? desc.Path : desc.ClassInfo.ClassId;
            var lastWriteUtc = File.Exists(desc.Path) ? File.GetLastWriteTimeUtc(desc.Path) : DateTime.MinValue;
            var version = desc.ClassInfo.SubCategories ?? string.Empty;

            cachedByKey.TryGetValue(key, out var cached);
            if (PresetInventoryStore.CanReuseCachedInstrument(cached, desc, lastWriteUtc, version, forceReprobe))
            {
                updated.Add(cached!);
                continue;
            }

            PresetInventoryInstrument probedInstrument;
            try
            {
                var req = new VstJobRequest
                {
                    Kind = "inventory_instrument",
                    PluginPath = desc.Path,
                    ClassId = desc.ClassInfo.ClassId,
                    PluginName = desc.Name,
                    Vendor = desc.Vendor,
                    SampleRate = sampleRate,
                    IncludePresets = true,
                    MaxPrograms = maxProgramsPerInstrument
                };

                var res = await jobRunner(req, 180_000).ConfigureAwait(false);
                if (res.Success && !string.IsNullOrWhiteSpace(res.ResultJson))
                {
                    var parsed = JsonSerializer.Deserialize<PresetInventoryInstrument>(res.ResultJson);
                    probedInstrument = parsed is not null
                        ? parsed with
                        {
                            InstrumentKey = key,
                            PluginLastWriteUtc = lastWriteUtc,
                            PluginVersion = version
                        }
                        : CreateFailedInstrument(key, desc, lastWriteUtc, version, res.Error ?? "Inventory worker returned invalid JSON.");
                }
                else
                {
                    probedInstrument = CreateFailedInstrument(key, desc, lastWriteUtc, version, res.Error ?? "Inventory worker returned no result.");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                probedInstrument = CreateFailedInstrument(key, desc, lastWriteUtc, version, ex.Message);
            }

            updated.Add(probedInstrument);
            cachedByKey[key] = probedInstrument;
            // Checkpoint after every instrument so cancellation/crash never loses completed probes.
            currentInventory = PresetInventoryStore.Merge(currentInventory, [probedInstrument]);
            PresetInventoryStore.Save(currentInventory, inventoryPath);
            onInstrumentCompleted?.Invoke(currentInventory);
        }

        progress?.Report((instruments.Count, instruments.Count, "Fertig"));
        return currentInventory;
    }

    private static PresetInventoryInstrument CreateFailedInstrument(
        string key,
        Vst3InstrumentDescriptor desc,
        DateTime lastWriteUtc,
        string version,
        string error) =>
        new(
            key,
            desc.Name,
            desc.Vendor,
            desc.Path,
            lastWriteUtc,
            version,
            "failed",
            ProgramChangeEffective: false,
            PresetFileOnly: false,
            ErrorMessage: error,
            LastProbedUtc: DateTime.UtcNow,
            Entries: Array.Empty<PresetInventoryEntry>());
}