using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WaveBenchPro;


/// <summary>
/// Loads Arturia presets exported by gesamtkatalogscan_vsti.py (semicolon-separated UTF-8 CSV).
/// </summary>
public sealed class ArturiaCsvPresetCatalogProvider : IVstPresetCatalogProvider
{
    public const string ProviderKey = "arturia-csv";
    public string Id => ProviderKey;
    public string DisplayName => "Arturia (CSV-Katalog)";

    public static string? FindDefaultCsvPath(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            return Path.GetFullPath(configuredPath);

        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "samples", "Kataloge", "Arturia_Gesamtkatalog.csv"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WaveBench Pro", "Kataloge", "Arturia_Gesamtkatalog.csv"),
            Path.Combine(AppContext.BaseDirectory, "Kataloge", "Arturia_Gesamtkatalog.csv")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public IReadOnlyList<VstPresetCatalogItem> LoadPresets(string? sourcePath = null)
    {
        var path = FindDefaultCsvPath(sourcePath);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return Array.Empty<VstPresetCatalogItem>();

        return ParseCsvFile(path);
    }

    public static IReadOnlyList<VstPresetCatalogItem> ParseCsvFile(string csvPath)
    {
        using var reader = new StreamReader(csvPath, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return ParseCsv(reader);
    }

    public static IReadOnlyList<VstPresetCatalogItem> ParseCsv(TextReader reader)
    {
        var headerLine = ReadCsvRecord(reader);
        if (headerLine is null) return Array.Empty<VstPresetCatalogItem>();

        var delimiter = DetectDelimiter(headerLine);
        var headers = SplitCsvLine(headerLine, delimiter);
        var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < headers.Count; i++)
        {
            var h = headers[i].Trim().TrimStart('\uFEFF');
            if (!string.IsNullOrEmpty(h) && !col.ContainsKey(h))
                col[h] = i;
        }

        string Get(List<string> fields, params string[] names)
        {
            foreach (var name in names)
            {
                if (col.TryGetValue(name, out var idx) && idx < fields.Count)
                    return fields[idx].Trim();
            }
            return string.Empty;
        }

        var items = new List<VstPresetCatalogItem>();
        string? record;
        while ((record = ReadCsvRecord(reader)) is not null)
        {
            if (string.IsNullOrWhiteSpace(record)) continue;
            var fields = SplitCsvLine(record, delimiter);
            var instrument = Get(fields, "Instrument");
            var presetName = Get(fields, "Preset_Name", "Name");
            if (string.IsNullOrWhiteSpace(instrument) || string.IsNullOrWhiteSpace(presetName))
                continue;

            var vst3Path = Get(fields, "VST3_Path");
            var localPresetPath = Get(fields, "Local_Preset_Path");
            var readyRaw = Get(fields, "Ready_To_Render");
            var ready = bool.TryParse(readyRaw, out var parsedReady)
                ? parsedReady && !string.IsNullOrWhiteSpace(vst3Path) && !string.IsNullOrWhiteSpace(localPresetPath)
                : !string.IsNullOrWhiteSpace(vst3Path) && !string.IsNullOrWhiteSpace(localPresetPath);

            var recMode = ParseRecommendedMode(Get(fields, "Recommended_Mode"));
            var isRaw = !string.IsNullOrWhiteSpace(localPresetPath) &&
                        !localPresetPath.EndsWith(".vstpreset", StringComparison.OrdinalIgnoreCase);

            items.Add(new VstPresetCatalogItem(
                ProviderId: ProviderKey,
                Instrument: instrument,
                PresetName: presetName,
                Type: Get(fields, "Type"),
                Subtype: Get(fields, "Subtype"),
                Styles: SplitTagList(Get(fields, "Styles")),
                Genres: SplitTagList(Get(fields, "Genres")),
                Characteristics: SplitTagList(Get(fields, "Characteristics")),
                Bank: Get(fields, "Bank"),
                RecommendedMode: recMode,
                ReadyToRender: ready,
                Comment: Get(fields, "Comment"),
                Vst3Path: vst3Path,
                LocalPresetPath: localPresetPath,
                IsRawStatePreset: isRaw));
        }

        return items;
    }

    private static VstPresetRenderMode ParseRecommendedMode(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "single_notes" or "singlenotes" or "single" => VstPresetRenderMode.SingleNotes,
        "unique_chords" or "uniquechords" or "chords" => VstPresetRenderMode.UniqueChords,
        "scales" or "scale" => VstPresetRenderMode.Scales,
        "skip" => VstPresetRenderMode.Skip,
        _ => VstPresetRenderMode.UniqueChords
    };

    private static string[] SplitTagList(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();
        return raw.Split([',', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static char DetectDelimiter(string headerLine)
    {
        int semis = headerLine.Count(c => c == ';');
        int commas = headerLine.Count(c => c == ',');
        return semis >= commas ? ';' : ',';
    }

    private static string? ReadCsvRecord(TextReader reader)
    {
        var first = reader.ReadLine();
        if (first is null) return null;
        if (!HasUnclosedQuote(first)) return first;

        var sb = new StringBuilder(first);
        while (HasUnclosedQuote(sb.ToString()))
        {
            var next = reader.ReadLine();
            if (next is null) break;
            sb.Append(' ').Append(next);
        }
        return sb.ToString();
    }

    private static bool HasUnclosedQuote(string line)
    {
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    i++;
                    continue;
                }
                inQuotes = !inQuotes;
            }
        }
        return inQuotes;
    }

    private static List<string> SplitCsvLine(string line, char delimiter)
    {
        var result = new List<string>(16);
        var current = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == delimiter && !inQuotes)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }
        result.Add(current.ToString());
        return result;
    }
}