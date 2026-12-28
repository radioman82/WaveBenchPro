using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WaveBenchPro;

public enum VstPresetRenderMode
{
    Auto,
    SingleNotes,
    UniqueChords,
    Scales,
    Skip
}

/// <summary>
/// Universal representation of a discoverable VSTi preset across vendors
/// (Arturia catalog CSV today; KORG, Steinberg, .vstpreset, ProgramLists later).
/// </summary>
public sealed record VstPresetCatalogItem(
    string ProviderId,
    string Instrument,
    string PresetName,
    string Type,
    string Subtype,
    string[] Styles,
    string[] Genres,
    string[] Characteristics,
    string Bank,
    VstPresetRenderMode RecommendedMode,
    bool ReadyToRender,
    string Comment,
    string Vst3Path,
    string LocalPresetPath,
    bool IsRawStatePreset = false,
    int? ProgramIndex = null)
{
    public string StylesDisplay => string.Join(", ", Styles);
    public string GenresDisplay => string.Join(", ", Genres);
    public string RecommendedModeLabel => RecommendedMode switch
    {
        VstPresetRenderMode.SingleNotes => "Einzelnoten",
        VstPresetRenderMode.UniqueChords => "Akkorde",
        VstPresetRenderMode.Scales => "Tonleitern",
        VstPresetRenderMode.Skip => "Skip",
        _ => "Auto"
    };
}

public sealed record VstPresetCatalogFilter(
    string? SearchText = null,
    IReadOnlyCollection<string>? Instruments = null,
    IReadOnlyCollection<string>? Types = null,
    IReadOnlyCollection<string>? Genres = null,
    IReadOnlyCollection<string>? Styles = null,
    bool IncludeSkipRecommended = false,
    bool ReadyOnly = true);

public sealed record VstCatalogRenderOptions(
    VstPresetRenderMode Mode = VstPresetRenderMode.Auto,
    int SampleRate = 44100,
    int BaseMidi = 48,
    double StartPadSeconds = 0.05,
    double HoldSeconds = 2.0,
    double TotalSeconds = 3.5,
    int Velocity = 110,
    double? NormalizeDb = -1.0,
    double FadeOutMs = 25.0,
    bool SkipExisting = true,
    int MaxPresets = 3);

public sealed record VstCatalogRenderItem(
    VstPresetCatalogItem Preset,
    string Subfolder,
    string SampleLabel,
    string RelativeWavPath,
    int[] MidiNotes);

/// <summary>
/// Provider abstraction so future vendors/scanners plug into Sample Factory uniformly.
/// </summary>
public interface IVstPresetCatalogProvider
{
    string Id { get; }
    string DisplayName { get; }
    IReadOnlyList<VstPresetCatalogItem> LoadPresets(string? sourcePath = null);
}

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

public sealed record StyleFilterPreset(string Name, string[] Genres, string[] Types, string Description);

public static class VstPresetCatalog
{
    private static readonly string[] NoteNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly string[] NoteFileNames = ["C", "Cs", "D", "Ds", "E", "F", "Fs", "G", "Gs", "A", "As", "B"];

    private static readonly (string Name, int[] Intervals)[] ChordTypes =
    [
        ("maj", [0, 4, 7]),
        ("min", [0, 3, 7]),
        ("dim", [0, 3, 6])
    ];

    private static readonly (string ScaleName, (string Label, int Offset, string Type, int[] Intervals)[] Degrees)[] ScaleDegrees =
    [
        ("major",
        [
            ("I", 0, "maj", [0, 4, 7]),
            ("ii", 2, "min", [0, 3, 7]),
            ("iii", 4, "min", [0, 3, 7]),
            ("IV", 5, "maj", [0, 4, 7]),
            ("V", 7, "maj", [0, 4, 7]),
            ("vi", 9, "min", [0, 3, 7]),
            ("vii", 11, "dim", [0, 3, 6])
        ]),
        ("minor",
        [
            ("i", 0, "min", [0, 3, 7]),
            ("ii", 2, "dim", [0, 3, 6]),
            ("III", 3, "maj", [0, 4, 7]),
            ("iv", 5, "min", [0, 3, 7]),
            ("v", 7, "min", [0, 3, 7]),
            ("VI", 8, "maj", [0, 4, 7]),
            ("VII", 10, "maj", [0, 4, 7])
        ])
    ];

    public static readonly IReadOnlyList<StyleFilterPreset> StylePresets =
    [
        new("Alle", [], [], "Keine Genre-Einschränkung"),
        new("Schlager / 80s Pop", ["Pop", "80s", "Disco", "70s"], ["Bass", "Pad", "Keys", "Lead", "Synth Lead", "Strings", "Brass & Winds"], "Klassische 80er-, Pop-, Disco- & Schlager-Klänge"),
        new("Italo / Synthwave", ["Synthwave", "80s", "Electro"], ["Bass", "Pad", "Lead", "Synth Lead", "Keys"], "Retro-Synths, Bässe, Pads & Leads"),
        new("House / Techno", ["House", "Techno", "Hard Techno", "Electro"], ["Bass", "Pad", "Lead", "Synth Lead", "Keys"], "Club-taugliche Bässe & Synths"),
        new("Ambient / Pads", ["Ambient", "Soundtrack", "Cinematic", "Downtempo"], ["Pad", "Strings", "Keys"], "Flächen, Atmos & Soundtrack-Klänge"),
        new("Funk / Keys", ["Funk", "Soul", "Disco", "70s"], ["Keys", "Bass", "Brass & Winds", "Lead"], "Keys, Clavinets, Funk-Bässe & Brass")
    ];

    /// <summary>
    /// Selects up to <paramref name="maxPerType"/> presets from each Type (round-robin across instruments)
    /// so users get a balanced sound set (Bass + Keys + Pad + Brass + Strings + Lead) instead of only the
    /// alphabetically first Type ("Bass").
    /// </summary>
    public static IReadOnlyList<VstPresetCatalogItem> SelectBalancedByType(
        IReadOnlyList<VstPresetCatalogItem> candidates,
        int maxPerType)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0) return Array.Empty<VstPresetCatalogItem>();
        if (maxPerType <= 0) return candidates;

        var typeGroups = candidates
            .GroupBy(c => string.IsNullOrWhiteSpace(c.Type) ? "Other" : c.Type.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => TypePriority(g.Key))
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

        var selected = new List<VstPresetCatalogItem>();
        foreach (var group in typeGroups)
        {
            // Round-robin across instruments inside each type for diversity.
            var byInst = group
                .GroupBy(c => c.Instrument, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.GetEnumerator())
                .ToList();

            int taken = 0;
            bool addedAny = true;
            while (taken < maxPerType && addedAny)
            {
                addedAny = false;
                foreach (var it in byInst)
                {
                    if (taken >= maxPerType) break;
                    if (it.MoveNext())
                    {
                        selected.Add(it.Current);
                        taken++;
                        addedAny = true;
                    }
                }
            }
            foreach (var it in byInst) it.Dispose();
        }
        return selected;
    }

    private static int TypePriority(string type) => type.ToLowerInvariant() switch
    {
        "keys" => 0,
        "pad" => 1,
        "bass" => 2,
        "brass & winds" => 3,
        "strings" => 4,
        "lead" => 5,
        "synth lead" => 6,
        _ => 10
    };

    public static IReadOnlyList<IVstPresetCatalogProvider> CreateDefaultProviders() =>
    [
        new ArturiaCsvPresetCatalogProvider()
    ];

    public static IReadOnlyList<VstPresetCatalogItem> Filter(
        IReadOnlyList<VstPresetCatalogItem> items,
        VstPresetCatalogFilter filter)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(filter);

        var instruments = filter.Instruments is { Count: > 0 }
            ? new HashSet<string>(filter.Instruments, StringComparer.OrdinalIgnoreCase)
            : null;
        var types = filter.Types is { Count: > 0 }
            ? new HashSet<string>(filter.Types, StringComparer.OrdinalIgnoreCase)
            : null;
        var genres = filter.Genres is { Count: > 0 }
            ? new HashSet<string>(filter.Genres, StringComparer.OrdinalIgnoreCase)
            : null;
        var styles = filter.Styles is { Count: > 0 }
            ? new HashSet<string>(filter.Styles, StringComparer.OrdinalIgnoreCase)
            : null;
        var terms = string.IsNullOrWhiteSpace(filter.SearchText)
            ? Array.Empty<string>()
            : filter.SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var result = new List<VstPresetCatalogItem>();
        foreach (var item in items)
        {
            if (filter.ReadyOnly && !item.ReadyToRender) continue;
            if (!filter.IncludeSkipRecommended && item.RecommendedMode == VstPresetRenderMode.Skip) continue;
            if (instruments is not null && !instruments.Contains(item.Instrument)) continue;
            if (types is not null && !types.Contains(item.Type)) continue;
            if (genres is not null && !item.Genres.Any(g => genres.Contains(g))) continue;
            if (styles is not null && !item.Styles.Any(s => styles.Contains(s))) continue;

            if (terms.Length > 0)
            {
                bool allMatch = true;
                foreach (var term in terms)
                {
                    bool hit = item.PresetName.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || item.Instrument.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || item.Type.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || item.Subtype.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || item.Bank.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || item.Comment.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || item.Genres.Any(g => g.Contains(term, StringComparison.OrdinalIgnoreCase))
                        || item.Styles.Any(s => s.Contains(term, StringComparison.OrdinalIgnoreCase));
                    if (!hit) { allMatch = false; break; }
                }
                if (!allMatch) continue;
            }

            result.Add(item);
        }
        return result;
    }

    public static VstPresetRenderMode ResolveEffectiveMode(VstPresetCatalogItem preset, VstPresetRenderMode requestedMode)
    {
        if (requestedMode != VstPresetRenderMode.Auto) return requestedMode;
        return preset.RecommendedMode == VstPresetRenderMode.Skip
            ? VstPresetRenderMode.Skip
            : preset.RecommendedMode;
    }

    public static int EstimateSampleCountForMode(VstPresetRenderMode mode) => mode switch
    {
        VstPresetRenderMode.SingleNotes => 12,
        VstPresetRenderMode.UniqueChords => 36,
        VstPresetRenderMode.Scales => 168,
        VstPresetRenderMode.Skip => 0,
        _ => 36
    };

    public static IReadOnlyList<VstCatalogRenderItem> BuildRenderItems(
        IReadOnlyList<VstPresetCatalogItem> presets,
        VstCatalogRenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(presets);
        ArgumentNullException.ThrowIfNull(options);

        var selected = options.MaxPresets > 0 ? presets.Take(options.MaxPresets) : presets;
        var items = new List<VstCatalogRenderItem>();
        int baseMidi = Math.Clamp(options.BaseMidi, 24, 84);

        foreach (var preset in selected)
        {
            var effectiveMode = ResolveEffectiveMode(preset, options.Mode);
            if (effectiveMode == VstPresetRenderMode.Skip) continue;

            var instFolder = SafeFileName(preset.Instrument);
            var presetFolder = SafeFileName(preset.PresetName);

            foreach (var (subfolder, label, notes) in BuildModeJobs(effectiveMode, baseMidi))
            {
                var relPath = string.IsNullOrEmpty(subfolder)
                    ? Path.Combine(instFolder, presetFolder, $"{presetFolder}_{label}.wav")
                    : Path.Combine(instFolder, presetFolder, subfolder, $"{presetFolder}_{label}.wav");
                items.Add(new VstCatalogRenderItem(preset, subfolder, label, relPath, notes));
            }
        }
        return items;
    }

    private static IEnumerable<(string Subfolder, string Label, int[] MidiNotes)> BuildModeJobs(VstPresetRenderMode mode, int baseMidi)
    {
        if (mode == VstPresetRenderMode.SingleNotes)
        {
            for (int semi = 0; semi < 12; semi++)
            {
                yield return (string.Empty, NoteFileNames[semi], [baseMidi + semi]);
            }
        }
        else if (mode == VstPresetRenderMode.UniqueChords)
        {
            for (int semi = 0; semi < 12; semi++)
            {
                int root = baseMidi + semi;
                foreach (var (chordName, intervals) in ChordTypes)
                {
                    yield return (string.Empty, $"{NoteFileNames[semi]}_{chordName}", intervals.Select(iv => root + iv).ToArray());
                }
            }
        }
        else if (mode == VstPresetRenderMode.Scales)
        {
            for (int keyOff = 0; keyOff < 12; keyOff++)
            {
                foreach (var (scaleName, degrees) in ScaleDegrees)
                {
                    var subfolder = $"{NoteFileNames[keyOff]}_{scaleName}";
                    foreach (var (degLabel, degOff, chordType, intervals) in degrees)
                    {
                        int chordRoot = baseMidi + keyOff + degOff;
                        var chordNote = NoteFileNames[(keyOff + degOff) % 12];
                        yield return (subfolder, $"{degLabel}_{chordNote}_{chordType}", intervals.Select(iv => chordRoot + iv).ToArray());
                    }
                }
            }
        }
    }

    public static string SafeFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "untitled";
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var cleaned = new string(chars).Trim(' ', '.');
        return string.IsNullOrWhiteSpace(cleaned) ? "untitled" : cleaned;
    }

    /// <summary>
    /// Applies the exact cleanup pipeline from vsti_preset_scan.py:
    /// trims pre-roll (keeping a 2 ms attack margin), rejects silence, normalizes peak, and applies short fade-out.
    /// </summary>
    public static (float[]? Samples, float Peak) PostProcessRenderedAudio(
        float[] interleavedStereo,
        int sampleRate,
        double startPadSeconds,
        double? normalizeDb,
        double fadeOutMs,
        float silenceThreshold = 1e-3f)
    {
        ArgumentNullException.ThrowIfNull(interleavedStereo);
        if (interleavedStereo.Length < 2 || sampleRate <= 0)
            return (null, 0f);

        int totalFrames = interleavedStereo.Length / 2;
        int trimFrames = (int)Math.Round(Math.Max(0.0, startPadSeconds - 0.002) * sampleRate);
        int startSample = trimFrames < totalFrames ? trimFrames * 2 : 0;
        int len = interleavedStereo.Length - startSample;
        if (len < 2) return (null, 0f);

        var output = new float[len];
        Array.Copy(interleavedStereo, startSample, output, 0, len);

        float peak = 0f;
        for (int i = 0; i < output.Length; i++)
        {
            float abs = MathF.Abs(output[i]);
            if (abs > peak) peak = abs;
        }
        if (peak < silenceThreshold)
            return (null, peak);

        if (normalizeDb.HasValue && double.IsFinite(normalizeDb.Value))
        {
            float targetPeak = (float)Math.Pow(10.0, normalizeDb.Value / 20.0);
            float gain = targetPeak / peak;
            for (int i = 0; i < output.Length; i++)
                output[i] *= gain;
        }

        int outFrames = output.Length / 2;
        int fadeFrames = (int)Math.Round(sampleRate * Math.Max(0.0, fadeOutMs) / 1000.0);
        if (fadeFrames > 1 && fadeFrames < outFrames)
        {
            int fadeStartFrame = outFrames - fadeFrames;
            for (int f = 0; f < fadeFrames; f++)
            {
                float gain = 1.0f - (f / (float)(fadeFrames - 1));
                int idx = (fadeStartFrame + f) * 2;
                output[idx] *= gain;
                output[idx + 1] *= gain;
            }
        }

        return (output, peak);
    }
}
