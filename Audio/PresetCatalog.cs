using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WaveBenchPro;

public sealed record CuratedPresetEntry(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("plugin_name")] string PluginName,
    [property: JsonPropertyName("vstpreset_path")] string VstPresetPath,
    [property: JsonPropertyName("character")] string? Character = null,
    [property: JsonPropertyName("note_map")] Dictionary<string, int>? NoteMap = null);

public sealed record CuratedPresetCatalog(
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("presets")] IReadOnlyList<CuratedPresetEntry> Presets);

/// <summary>
/// Single source of truth for curated Schlager VST3 presets under
/// Documents\VST3 Presets\Schlager\&lt;Category&gt;\ and preset_catalog.json.
/// </summary>
public static class PresetCatalogStore
{
    public static readonly string[] CanonicalCategories = ["drums", "bass", "pad", "keys", "lead", "pluck"];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public static string DefaultPresetsBaseDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "VST3 Presets");

    public static string DefaultSchlagerDirectory => Path.Combine(DefaultPresetsBaseDirectory, "Schlager");

    public static string DefaultCatalogPath => Path.Combine(DefaultSchlagerDirectory, "preset_catalog.json");

    public static CuratedPresetCatalog Load(string? catalogPath = null)
    {
        var target = string.IsNullOrWhiteSpace(catalogPath) ? DefaultCatalogPath : catalogPath;
        if (!File.Exists(target))
            return new CuratedPresetCatalog("1.0", Array.Empty<CuratedPresetEntry>());

        var json = File.ReadAllText(target);
        var loaded = JsonSerializer.Deserialize<CuratedPresetCatalog>(json, JsonOptions);
        return loaded is not null
            ? new CuratedPresetCatalog(string.IsNullOrWhiteSpace(loaded.Version) ? "1.0" : loaded.Version, loaded.Presets ?? Array.Empty<CuratedPresetEntry>())
            : new CuratedPresetCatalog("1.0", Array.Empty<CuratedPresetEntry>());
    }

    public static void Save(CuratedPresetCatalog catalog, string? catalogPath = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var target = Path.GetFullPath(string.IsNullOrWhiteSpace(catalogPath) ? DefaultCatalogPath : catalogPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(catalog, JsonOptions));
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Scans Documents\VST3 Presets\Schlager\&lt;Category&gt;\ for .vstpreset files and merges
    /// newly discovered presets into preset_catalog.json without overwriting existing metadata
    /// such as character or note_map.
    /// </summary>
    public static CuratedPresetCatalog SyncFromFolders(string? schlagerDirectory = null, string? catalogPath = null)
    {
        var schlagerDir = Path.GetFullPath(string.IsNullOrWhiteSpace(schlagerDirectory) ? DefaultSchlagerDirectory : schlagerDirectory);
        var presetsBaseDir = Path.GetDirectoryName(schlagerDir) ?? schlagerDir;
        var targetCatalogPath = string.IsNullOrWhiteSpace(catalogPath)
            ? Path.Combine(schlagerDir, "preset_catalog.json")
            : Path.GetFullPath(catalogPath);

        Directory.CreateDirectory(schlagerDir);
        foreach (var cat in CanonicalCategories)
        {
            var folderName = char.ToUpperInvariant(cat[0]) + cat[1..];
            Directory.CreateDirectory(Path.Combine(schlagerDir, folderName));
        }

        var existing = Load(targetCatalogPath);
        var merged = new List<CuratedPresetEntry>(existing.Presets);
        var existingByPath = new HashSet<string>(
            existing.Presets.Select(p => NormalizeRelativePath(p.VstPresetPath)),
            StringComparer.OrdinalIgnoreCase);
        var usedIds = new HashSet<string>(
            existing.Presets.Select(p => p.Id),
            StringComparer.OrdinalIgnoreCase);

        foreach (var cat in CanonicalCategories)
        {
            var folderName = char.ToUpperInvariant(cat[0]) + cat[1..];
            var catDir = Path.Combine(schlagerDir, folderName);
            if (!Directory.Exists(catDir)) continue;

            foreach (var file in Directory.EnumerateFiles(catDir, "*.vstpreset", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var relPath = NormalizeRelativePath(Path.GetRelativePath(presetsBaseDir, file));
                if (existingByPath.Contains(relPath))
                    continue;

                var rawName = Path.GetFileNameWithoutExtension(file);
                var baseId = $"{cat}_{SanitizeSlug(rawName)}";
                var id = baseId;
                int suffix = 2;
                while (!usedIds.Add(id))
                    id = $"{baseId}_{suffix++}";

                var displayName = rawName.Replace('_', ' ').Replace('-', ' ').Trim();
                if (string.IsNullOrWhiteSpace(displayName)) displayName = rawName;

                merged.Add(new CuratedPresetEntry(
                    Id: id,
                    Name: displayName,
                    Category: cat,
                    PluginName: string.Empty,
                    VstPresetPath: relPath,
                    Character: null,
                    NoteMap: null));
                existingByPath.Add(relPath);
            }
        }

        var updated = new CuratedPresetCatalog(existing.Version, merged);
        Save(updated, targetCatalogPath);
        return updated;
    }

    public static IReadOnlyList<CuratedPresetEntry> FilterByCategory(CuratedPresetCatalog catalog, string? category)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (string.IsNullOrWhiteSpace(category))
            return catalog.Presets;

        var norm = category.Trim().ToLowerInvariant();
        return catalog.Presets
            .Where(p => string.Equals(p.Category?.Trim(), norm, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public static CuratedPresetEntry? FindById(CuratedPresetCatalog catalog, string presetId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (string.IsNullOrWhiteSpace(presetId)) return null;
        return catalog.Presets.FirstOrDefault(p => string.Equals(p.Id, presetId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static string ResolvePresetFilePath(CuratedPresetEntry entry, string? presetsBaseDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Path.IsPathRooted(entry.VstPresetPath))
            return Path.GetFullPath(entry.VstPresetPath);

        var baseDir = string.IsNullOrWhiteSpace(presetsBaseDirectory)
            ? DefaultPresetsBaseDirectory
            : presetsBaseDirectory;
        var relative = entry.VstPresetPath.Replace('/', Path.DirectorySeparatorChar);
        return Path.GetFullPath(Path.Combine(baseDir, relative));
    }

    private static string NormalizeRelativePath(string path) =>
        path.Replace('\\', '/').TrimStart('/');

    private static string SanitizeSlug(string value)
    {
        var chars = value.ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '_')
            .ToArray();
        var joined = new string(chars);
        while (joined.Contains("__", StringComparison.Ordinal))
            joined = joined.Replace("__", "_", StringComparison.Ordinal);
        return joined.Trim('_') is { Length: > 0 } s ? s : "preset";
    }
}
