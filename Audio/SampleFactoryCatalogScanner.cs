using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WaveBenchPro;

/// <summary>Extension point for vendor-specific preset database adapters outside Audio/.</summary>
internal interface ICatalogPresetProvider
{
    string ProviderId { get; }
    double GetFingerprintTimestamp();
    IReadOnlyList<CatalogPresetRecord> LoadPresets(
        IReadOnlyDictionary<string, SampleFactoryCatalogScanner.Vst3Entry> vst3Map,
        CancellationToken cancellationToken);
}

/// <summary>
/// Vendor-neutral C# VST3 preset catalog scanner.
/// Scans installed VST3 plugins, delegates vendor databases to registered ICatalogPresetProvider adapters,
/// and scans standard .vstpreset folders.
/// </summary>
internal static class SampleFactoryCatalogScanner
{
    public const string DefaultVst3Root = @"C:\Program Files\Common Files\VST3";

    private static readonly HashSet<string> SkipTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "drums", "sound effects", "sequence", "template", "vocal", "percussion"
    };

    private static readonly HashSet<string> SingleNoteTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "bass", "synth lead", "lead"
    };

    private static readonly HashSet<string> MonoSynths = new(StringComparer.OrdinalIgnoreCase)
    {
        "acid v", "mini v3", "mini v4", "arp 2600 v3",
        "korg ms-20 v", "minibrute v", "buchla easel v", "synthi v"
    };

    private static readonly JsonSerializerOptions WriteJsonOptions = new() { WriteIndented = false };

    internal sealed record Vst3Entry(string DisplayName, string FullPath, double MtimeSeconds);

    private sealed class CatalogMeta
    {
        [JsonPropertyName("fingerprint")]
        public string Fingerprint { get; set; } = string.Empty;
    }

    internal static Dictionary<string, string> ParseCharField(string? raw)
    {
        var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw)) return parsed;
        foreach (var part in raw.Split(';'))
        {
            var trimmed = part.Trim();
            var comma = trimmed.IndexOf(',');
            if (comma <= 0) continue;
            var k = trimmed[..comma].Trim();
            var v = trimmed[(comma + 1)..].Trim().Replace("|", ", ");
            parsed[k] = v;
        }
        return parsed;
    }

    internal static string RecommendMode(string instrument, string? presetType, string? comment)
    {
        var tLow = (presetType ?? string.Empty).Trim().ToLowerInvariant();
        if (SkipTypes.Contains(tLow)) return "skip";
        if (MonoSynths.Contains(instrument.Trim())) return "single_notes";
        if (SingleNoteTypes.Contains(tLow)) return "single_notes";
        if ((comment ?? string.Empty).Contains("chord mode", StringComparison.OrdinalIgnoreCase))
            return "single_notes";
        return "unique_chords";
    }

    internal static Dictionary<string, Vst3Entry> ScanVst3Files(string rootDir)
    {
        var found = new Dictionary<string, Vst3Entry>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(rootDir)) return found;

        var stack = new Stack<string>();
        stack.Push(rootDir);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            IEnumerable<string> subDirs;
            IEnumerable<string> files;
            try
            {
                subDirs = Directory.EnumerateDirectories(current);
                files = Directory.EnumerateFiles(current);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"[SampleFactoryCatalogScanner.ScanVst3Files] {ex.GetType().Name}: {ex.Message}");
                continue;
            }

            foreach (var dir in subDirs)
            {
                var name = Path.GetFileName(dir);
                if (name.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase))
                {
                    var stem = name[..^5];
                    found[stem] = new Vst3Entry(stem, dir, GetMtimeSeconds(dir));
                }
                else
                {
                    stack.Push(dir);
                }
            }

            foreach (var file in files)
            {
                var name = Path.GetFileName(file);
                if (!name.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase)) continue;
                var stem = name[..^5];
                found[stem] = new Vst3Entry(stem, file, GetMtimeSeconds(file));
            }
        }
        return found;
    }

    internal static string ComputeFingerprint(
        IReadOnlyDictionary<string, Vst3Entry> vst3Map,
        double providerTimestamp,
        IEnumerable<string> standardRoots)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"providers:{providerTimestamp:F3}\n");
        foreach (var key in vst3Map.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            var entry = vst3Map[key];
            sb.Append(CultureInfo.InvariantCulture, $"{entry.FullPath}|{entry.MtimeSeconds:F3}\n");
        }
        foreach (var root in standardRoots)
        {
            if (Directory.Exists(root))
                sb.Append(CultureInfo.InvariantCulture, $"std:{root}|{GetMtimeSeconds(root):F3}\n");
        }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexStringLower(hash);
    }

    internal static List<string> GetDefaultStandardPresetRoots() =>
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VST3 Presets"),
        @"C:\ProgramData\VST3 Presets"
    ];

    internal static Task<CatalogScanResult> RunDeltaScanAsync(
        string snapshotPath,
        bool force = false,
        string? vst3Root = null,
        IReadOnlyList<ICatalogPresetProvider>? providers = null,
        IReadOnlyList<string>? standardRoots = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => RunDeltaScan(
            snapshotPath,
            force,
            vst3Root ?? DefaultVst3Root,
            providers ?? VendorRegistry.CreateCatalogPresetProviders(),
            standardRoots ?? GetDefaultStandardPresetRoots(),
            cancellationToken), cancellationToken);
    }

    private static CatalogScanResult RunDeltaScan(
        string snapshotPath,
        bool force,
        string vst3Root,
        IReadOnlyList<ICatalogPresetProvider> providers,
        IReadOnlyList<string> standardRoots,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var dir = Path.GetDirectoryName(Path.GetFullPath(snapshotPath));
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        var metaPath = Path.Combine(dir ?? ".", "catalog_meta.json");

        var vst3Map = ScanVst3Files(vst3Root);
        var providerTimestamp = providers.Sum(p => p.GetFingerprintTimestamp());
        var fingerprint = ComputeFingerprint(vst3Map, providerTimestamp, standardRoots);

        if (!force && File.Exists(snapshotPath) && File.Exists(metaPath))
        {
            try
            {
                var meta = JsonSerializer.Deserialize<CatalogMeta>(File.ReadAllText(metaPath));
                if (string.Equals(meta?.Fingerprint, fingerprint, StringComparison.Ordinal))
                {
                    var existing = SampleFactoryWorkspace.LoadCatalogSnapshot();
                    var existingReady = existing.Count(x => x.ReadyToRender);
                    sw.Stop();
                    return new CatalogScanResult(
                        Changed: false,
                        TotalPresets: existing.Count,
                        ReadyPresets: existingReady,
                        Message: $"No changes ({existing.Count:N0} presets active).",
                        ElapsedSeconds: sw.Elapsed.TotalSeconds);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                Trace.TraceWarning($"[SampleFactoryCatalogScanner.ReadMeta] {ex.GetType().Name}: {ex.Message}");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var entries = new List<CatalogPresetRecord>();
        foreach (var provider in providers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                entries.AddRange(provider.LoadPresets(vst3Map, cancellationToken));
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"[SampleFactoryCatalogScanner.Provider.{provider.ProviderId}] {ex.GetType().Name}: {ex.Message}");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        entries.AddRange(LoadStandardVstPresets(vst3Map, standardRoots, cancellationToken));

        var tmpPath = snapshotPath + ".tmp";
        var json = JsonSerializer.Serialize(entries, WriteJsonOptions);
        File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tmpPath, snapshotPath, overwrite: true);

        var metaJson = JsonSerializer.Serialize(new CatalogMeta { Fingerprint = fingerprint });
        File.WriteAllText(metaPath, metaJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var ready = entries.Count(x => x.ReadyToRender);
        sw.Stop();
        return new CatalogScanResult(
            Changed: true,
            TotalPresets: entries.Count,
            ReadyPresets: ready,
            Message: $"Catalog updated: {entries.Count:N0} presets ({ready:N0} ready).",
            ElapsedSeconds: sw.Elapsed.TotalSeconds);
    }

    internal static List<CatalogPresetRecord> LoadStandardVstPresets(
        IReadOnlyDictionary<string, Vst3Entry> vst3Map,
        IEnumerable<string> roots,
        CancellationToken cancellationToken = default)
    {
        var results = new List<CatalogPresetRecord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(root, "*.vstpreset", SearchOption.AllDirectories); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"[SampleFactoryCatalogScanner.LoadStandardVstPresets] {ex.GetType().Name}: {ex.Message}");
                continue;
            }

            foreach (var full in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!seen.Add(full)) continue;
                var dir = Path.GetDirectoryName(full) ?? root;
                var rel = Path.GetRelativePath(root, dir);
                var parts = rel == "." ? Array.Empty<string>() : rel.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);

                Vst3Entry? instMatch = null;
                for (var i = parts.Length - 1; i >= 0; i--)
                {
                    var part = parts[i];
                    if (vst3Map.TryGetValue(part, out var hit) || vst3Map.TryGetValue(part.Replace('_', ' '), out hit))
                    {
                        instMatch = hit;
                        break;
                    }
                }
                if (instMatch is null) continue;

                var presetName = Path.GetFileNameWithoutExtension(full);
                var bank = parts.Length > 0 ? parts[^1] : string.Empty;
                var pid = "vstp_" + ShortSha256(full.ToLowerInvariant());
                var ready = (File.Exists(instMatch.FullPath) || Directory.Exists(instMatch.FullPath)) && File.Exists(full);
                results.Add(new CatalogPresetRecord
                {
                    Id = pid,
                    Instrument = instMatch.DisplayName,
                    PresetName = presetName,
                    Type = string.Empty,
                    Subtype = string.Empty,
                    Styles = string.Empty,
                    Genres = string.Empty,
                    Characteristics = string.Empty,
                    Bank = bank,
                    Comment = string.Empty,
                    RecommendedMode = RecommendMode(instMatch.DisplayName, string.Empty, string.Empty),
                    ReadyToRender = ready,
                    Vst3Path = instMatch.FullPath,
                    LocalPresetPath = full,
                    Vst3Mtime = instMatch.MtimeSeconds,
                    Source = "vstpreset"
                });
            }
        }
        return results;
    }

    internal static string ShortSha256(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hash)[..16];
    }

    internal static double GetMtimeSeconds(string path)
    {
        try
        {
            var utc = Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path);
            return (utc - DateTime.UnixEpoch).TotalSeconds;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0.0;
        }
    }
}