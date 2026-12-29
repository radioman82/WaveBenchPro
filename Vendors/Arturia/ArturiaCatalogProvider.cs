using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace WaveBenchPro;

/// <summary>Arturia preset database catalog provider (read-only via winsqlite3.dll).</summary>
internal sealed class ArturiaCatalogProvider : ICatalogPresetProvider
{
    public const string DefaultDbPath = @"C:\ProgramData\Arturia\Presets\db.db3";
    public const string DefaultPresetsRoot = @"C:\ProgramData\Arturia\Presets";

    private static readonly HashSet<string> IgnoredPresetExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".db3", ".txt", ".json", ".xml"
    };

    private static readonly Regex PresetPathRegex = new(
        @"[/\\]Presets[/\\]([^/\\]+)[/\\](.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly string dbPath;
    private readonly string presetsRoot;

    internal ArturiaCatalogProvider(string? dbPath = null, string? presetsRoot = null)
    {
        this.dbPath = dbPath ?? DefaultDbPath;
        this.presetsRoot = presetsRoot ?? DefaultPresetsRoot;
    }

    public string ProviderId => "arturia";

    public double GetFingerprintTimestamp() =>
        File.Exists(dbPath) ? SampleFactoryCatalogScanner.GetMtimeSeconds(dbPath) : 0.0;

    public IReadOnlyList<CatalogPresetRecord> LoadPresets(
        IReadOnlyDictionary<string, SampleFactoryCatalogScanner.Vst3Entry> vst3Map,
        CancellationToken cancellationToken)
    {
        var results = new List<CatalogPresetRecord>();
        if (!File.Exists(dbPath)) return results;

        var localIndex = BuildLocalIndex(presetsRoot);
        using var reader = WinSqliteReader.OpenReadOnly(dbPath);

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

            var cp = SampleFactoryCatalogScanner.ParseCharField(attrs.GetValueOrDefault("Characteristics"));
            var dbPathValue = Pick(row, "file", "path");
            string instFromPath = "", relPath = "", bankFolder = "";
            var match = PresetPathRegex.Match(dbPathValue);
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
                var cand = Path.Combine([presetsRoot, instFromPath, .. relParts]);
                if (File.Exists(cand)) localPath = cand;
            }
            if (string.IsNullOrEmpty(localPath) && !string.IsNullOrWhiteSpace(dbPathValue) && File.Exists(dbPathValue))
                localPath = dbPathValue;
            if (string.IsNullOrEmpty(localPath))
            {
                var lookupInst = (!string.IsNullOrWhiteSpace(instFromPath) ? instFromPath : instrument).ToLowerInvariant();
                if (localIndex.TryGetValue((lookupInst, presetName.ToLowerInvariant()), out var hit) && File.Exists(hit))
                    localPath = hit;
            }

            var ready = (File.Exists(vinfo.FullPath) || Directory.Exists(vinfo.FullPath))
                        && !string.IsNullOrEmpty(localPath) && File.Exists(localPath);
            var pid = "art_" + SampleFactoryCatalogScanner.ShortSha256($"{vinfo.DisplayName}|{presetName}|{localPath}");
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
                RecommendedMode = SampleFactoryCatalogScanner.RecommendMode(vinfo.DisplayName, ptype, comment),
                ReadyToRender = ready,
                Vst3Path = vinfo.FullPath,
                LocalPresetPath = localPath,
                Vst3Mtime = vinfo.MtimeSeconds,
                Source = ProviderId
            });
        }
        return results;
    }

    private static Dictionary<(string InstLower, string FileLower), string> BuildLocalIndex(string root)
    {
        var index = new Dictionary<(string, string), string>();
        if (!Directory.Exists(root)) return index;

        foreach (var instDir in Directory.EnumerateDirectories(root))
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
                Trace.TraceWarning($"[ArturiaCatalogProvider.BuildLocalIndex] {ex.GetType().Name}: {ex.Message}");
            }
        }
        return index;
    }
}