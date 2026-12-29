using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace WaveBenchPro;

/// <summary>
/// Pure C# VST3 preset catalog scanner (replaces legacy sf_catalog.py — zero Python dependency).
/// Reads installed VST3 plugins, Arturia db.db3 (read-only via winsqlite3.dll), and standard .vstpreset folders.
/// </summary>
internal static class SampleFactoryCatalogScanner
{
    public const string DefaultVst3Root = @"C:\Program Files\Common Files\VST3";
    public const string DefaultArturiaDbPath = @"C:\ProgramData\Arturia\Presets\db.db3";
    public const string DefaultArturiaPresetsRoot = @"C:\ProgramData\Arturia\Presets";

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

    private static readonly HashSet<string> IgnoredPresetExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".db3", ".txt", ".json", ".xml"
    };

    private static readonly Regex ArturiaPresetPathRegex = new(
        @"[/\\]Presets[/\\]([^/\\]+)[/\\](.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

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
        double arturiaDbMtime,
        IEnumerable<string> standardRoots)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"arturia_db:{arturiaDbMtime:F3}\n");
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
        string? arturiaDbPath = null,
        string? arturiaPresetsRoot = null,
        IReadOnlyList<string>? standardRoots = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => RunDeltaScan(
            snapshotPath,
            force,
            vst3Root ?? DefaultVst3Root,
            arturiaDbPath ?? DefaultArturiaDbPath,
            arturiaPresetsRoot ?? DefaultArturiaPresetsRoot,
            standardRoots ?? GetDefaultStandardPresetRoots(),
            cancellationToken), cancellationToken);
    }

    private static CatalogScanResult RunDeltaScan(
        string snapshotPath,
        bool force,
        string vst3Root,
        string arturiaDbPath,
        string arturiaPresetsRoot,
        IReadOnlyList<string> standardRoots,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var dir = Path.GetDirectoryName(Path.GetFullPath(snapshotPath));
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        var metaPath = Path.Combine(dir ?? ".", "catalog_meta.json");

        var vst3Map = ScanVst3Files(vst3Root);
        var dbMtime = File.Exists(arturiaDbPath) ? GetMtimeSeconds(arturiaDbPath) : 0.0;
        var fingerprint = ComputeFingerprint(vst3Map, dbMtime, standardRoots);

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
        try
        {
            entries.AddRange(LoadArturiaRows(vst3Map, arturiaDbPath, arturiaPresetsRoot, cancellationToken));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[SampleFactoryCatalogScanner.LoadArturiaRows] {ex.GetType().Name}: {ex.Message}");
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

    private static Dictionary<(string InstLower, string FileLower), string> BuildLocalArturiaIndex(string presetsRoot)
    {
        var index = new Dictionary<(string, string), string>();
        if (!Directory.Exists(presetsRoot)) return index;

        foreach (var instDir in Directory.EnumerateDirectories(presetsRoot))
        {
            var instLower = Path.GetFileName(instDir).ToLowerInvariant();
            try
            {
                foreach (var file in Directory.EnumerateFiles(instDir, "*", SearchOption.AllDirectories))
                {
                    if (IgnoredPresetExtensions.Contains(Path.GetExtension(file))) continue;
                    index[(instLower, Path.GetFileName(file).ToLowerInvariant())] = file;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"[SampleFactoryCatalogScanner.BuildLocalArturiaIndex] {ex.GetType().Name}: {ex.Message}");
            }
        }
        return index;
    }

    private static List<CatalogPresetRecord> LoadArturiaRows(
        IReadOnlyDictionary<string, Vst3Entry> vst3Map,
        string arturiaDbPath,
        string arturiaPresetsRoot,
        CancellationToken cancellationToken)
    {
        var results = new List<CatalogPresetRecord>();
        if (!File.Exists(arturiaDbPath)) return results;

        var localIndex = BuildLocalArturiaIndex(arturiaPresetsRoot);
        using var reader = WinSqliteReader.OpenReadOnly(arturiaDbPath);

        var tablesRows = reader.Query("SELECT name FROM sqlite_master WHERE type='table'", out _);
        var tables = tablesRows.Select(r => r[0]).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        if (tables.Count == 0) return results;

        var schema = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in tables)
        {
            var info = reader.Query($"PRAGMA table_info(\"{table.Replace("\"", "\"\"")}\")", out _);
            schema[table] = info.Select(r => r.Length > 1 ? r[1] : string.Empty).ToList();
        }

        string? attrTable = schema.FirstOrDefault(kv =>
            kv.Value.Contains("preset_key", StringComparer.OrdinalIgnoreCase) &&
            kv.Value.Contains("name", StringComparer.OrdinalIgnoreCase) &&
            kv.Value.Contains("value", StringComparer.OrdinalIgnoreCase)).Key;

        int ScoreTable(string t, List<string> cols)
        {
            if (string.Equals(t, attrTable, StringComparison.OrdinalIgnoreCase)) return -1;
            var cl = cols.Select(c => c.ToLowerInvariant()).ToList();
            var keywords = new[] { "file", "path", "instrument", "pack", "bank", "designer", "comment", "author", "type" };
            var score = keywords.Sum(kw => cl.Any(c => c.Contains(kw, StringComparison.Ordinal)) ? 2 : 0);
            if (cl.Any(c => c is "key_id" or "id" or "preset_key" or "preset_id")) score += 3;
            return score;
        }

        var mainTable = tables.OrderByDescending(t => ScoreTable(t, schema[t])).First();
        var mainCols = schema[mainTable];
        var idCol = mainCols.FirstOrDefault(c => c.ToLowerInvariant() is "key_id" or "preset_key" or "id" or "preset_id") ?? mainCols[0];
        var idIdx = mainCols.FindIndex(c => string.Equals(c, idCol, StringComparison.OrdinalIgnoreCase));

        var mainRows = reader.Query($"SELECT * FROM \"{mainTable.Replace("\"", "\"\"")}\"", out var colNames);
        var attrsByKey = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(attrTable))
        {
            var attrRows = reader.Query($"SELECT preset_key, name, value FROM \"{attrTable.Replace("\"", "\"\"")}\"", out _);
            foreach (var ar in attrRows)
            {
                if (ar.Length < 3) continue;
                if (!attrsByKey.TryGetValue(ar[0], out var dict))
                    attrsByKey[ar[0]] = dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                dict[ar[1]] = ar[2];
            }
        }

        string Pick(string[] row, params string[] candidates)
        {
            foreach (var cand in candidates)
            {
                for (var i = 0; i < colNames.Length; i++)
                    if (string.Equals(colNames[i], cand, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(row[i]))
                        return row[i];
            }
            foreach (var cand in candidates)
            {
                for (var i = 0; i < colNames.Length; i++)
                    if (colNames[i].Contains(cand, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(row[i]))
                        return row[i];
            }
            return string.Empty;
        }

        foreach (var row in mainRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rowKey = idIdx >= 0 && idIdx < row.Length ? row[idIdx] : string.Empty;
            attrsByKey.TryGetValue(rowKey, out var attrs);
            attrs ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var cp = ParseCharField(attrs.GetValueOrDefault("Characteristics"));
            var dbPath = Pick(row, "file", "path");
            string instFromPath = "", relPath = "", bankFolder = "";
            var match = ArturiaPresetPathRegex.Match(dbPath);
            if (match.Success)
            {
                instFromPath = match.Groups[1].Value.Trim();
                relPath = match.Groups[2].Value.Trim();
                var parts = relPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2) bankFolder = parts[^2];
            }

            var instrument = !string.IsNullOrWhiteSpace(instFromPath)
                ? instFromPath
                : Pick(row, "instrument", "plugin", "synth", "product");
            if (string.IsNullOrWhiteSpace(instrument) || !vst3Map.TryGetValue(instrument, out var vinfo))
                continue;

            var presetName = Pick(row, "name", "preset_name");
            if (string.IsNullOrWhiteSpace(presetName))
                presetName = attrs.GetValueOrDefault("OriginalPresetName", string.Empty);
            presetName = presetName.Trim();
            if (string.IsNullOrWhiteSpace(presetName)) continue;

            var ptype = (attrs.GetValueOrDefault("Type") is { Length: > 0 } tAttr ? tAttr : Pick(row, "type", "category")).Trim();
            var subtype = (attrs.GetValueOrDefault("Subtype") is { Length: > 0 } stAttr ? stAttr : Pick(row, "subtype")).Trim();
            var bank = !string.IsNullOrWhiteSpace(bankFolder)
                ? bankFolder
                : (attrs.GetValueOrDefault("OriginalPackName") is { Length: > 0 } pAttr ? pAttr : Pick(row, "bank", "pack"));
            var comment = Pick(row, "comment", "description").Replace('\r', ' ').Replace('\n', ' ').Trim();

            var localPath = string.Empty;
            if (!string.IsNullOrWhiteSpace(instFromPath) && !string.IsNullOrWhiteSpace(relPath))
            {
                var relParts = relPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
                var cand = Path.Combine([arturiaPresetsRoot, instFromPath, .. relParts]);
                if (File.Exists(cand)) localPath = cand;
            }
            if (string.IsNullOrEmpty(localPath) && !string.IsNullOrWhiteSpace(dbPath) && File.Exists(dbPath))
                localPath = dbPath;
            if (string.IsNullOrEmpty(localPath))
            {
                var lookupInst = (!string.IsNullOrWhiteSpace(instFromPath) ? instFromPath : instrument).ToLowerInvariant();
                if (localIndex.TryGetValue((lookupInst, presetName.ToLowerInvariant()), out var hit) && File.Exists(hit))
                    localPath = hit;
            }

            var ready = (File.Exists(vinfo.FullPath) || Directory.Exists(vinfo.FullPath))
                        && !string.IsNullOrEmpty(localPath) && File.Exists(localPath);
            var pid = "art_" + ShortSha256($"{vinfo.DisplayName}|{presetName}|{localPath}");
            results.Add(new CatalogPresetRecord
            {
                Id = pid,
                Instrument = vinfo.DisplayName,
                PresetName = presetName,
                Type = ptype,
                Subtype = subtype,
                Styles = cp.GetValueOrDefault("Styles", string.Empty),
                Genres = cp.GetValueOrDefault("Genres", string.Empty),
                Characteristics = cp.GetValueOrDefault("Characteristics", string.Empty),
                Bank = bank,
                Comment = comment,
                RecommendedMode = RecommendMode(vinfo.DisplayName, ptype, comment),
                ReadyToRender = ready,
                Vst3Path = vinfo.FullPath,
                LocalPresetPath = localPath,
                Vst3Mtime = vinfo.MtimeSeconds,
                Source = "arturia"
            });
        }
        return results;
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

    private static string ShortSha256(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hash)[..16];
    }

    private static double GetMtimeSeconds(string path)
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