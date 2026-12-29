using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WaveBenchPro;

/// <summary>
/// Zero-Config directory manager for SampleFactory:
/// seeds styles/*.json, workers/sf_catalog.py, workers/sf_worker.py, and runs fast delta scans.
/// </summary>
public static class SampleFactoryWorkspace
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string RootDir =>
        Environment.GetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "SampleFactory");

    public static string CatalogDbPath => Path.Combine(RootDir, "catalog.db");
    public static string CatalogSnapshotPath => Path.Combine(RootDir, "catalog_snapshot.json");
    public static string StylesDir => Path.Combine(RootDir, "styles");
    public static string ManifestsDir => Path.Combine(RootDir, "manifests");
    private static long _poolCacheTicks;
    private static string? _cachedPrimaryPoolDir;
    private static IReadOnlyList<string>? _cachedAllPoolDirs;
    private static bool _initializedOnce;
    private static readonly object _cacheLock = new();

    public static void InvalidatePoolCache()
    {
        lock (_cacheLock)
        {
            _poolCacheTicks = 0;
            _cachedPrimaryPoolDir = null;
            _cachedAllPoolDirs = null;
        }
    }

    private static (string Primary, IReadOnlyList<string> All) GetCachedPoolDirs()
    {
        if (Environment.GetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR") is { Length: > 0 })
        {
            var testPool = Path.Combine(RootDir, "SamplePool");
            return (testPool, [testPool]);
        }

        long now = Environment.TickCount64;
        lock (_cacheLock)
        {
            if (_cachedPrimaryPoolDir is not null && _cachedAllPoolDirs is not null && (now - _poolCacheTicks) < 2000)
                return (_cachedPrimaryPoolDir, _cachedAllPoolDirs);

            var settings = AppSettings.Load();
            var primaryRoot = settings.ResolvePrimarySampleLibraryRoot();
            var primary = !string.IsNullOrWhiteSpace(primaryRoot)
                ? Path.Combine(primaryRoot, "SamplePool")
                : Path.Combine(RootDir, "SamplePool");

            var roots = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddRoot(string dir)
            {
                if (!string.IsNullOrWhiteSpace(dir) && seen.Add(dir))
                    roots.Add(dir);
            }
            AddRoot(primary);
            foreach (var extra in settings.GetAllSampleSearchRoots())
            {
                AddRoot(Path.Combine(extra, "SamplePool"));
                AddRoot(extra);
            }

            _cachedPrimaryPoolDir = primary;
            _cachedAllPoolDirs = roots;
            _poolCacheTicks = now;
            return (primary, roots);
        }
    }

    public static string SamplePoolDir => GetCachedPoolDirs().Primary;

    public static IReadOnlyList<string> AllSamplePoolDirs => GetCachedPoolDirs().All;

    public static string DrumsPoolDir => Path.Combine(SamplePoolDir, "Drums");
    public static string WorkersDir => Path.Combine(RootDir, "workers");
    public static string CatalogScriptPath => Path.Combine(WorkersDir, "sf_catalog.py");
    public static string WorkerScriptPath => Path.Combine(WorkersDir, "sf_worker.py");
    public static string MidiTrackWorkerScriptPath => Path.Combine(WorkersDir, "sf_midi_track_worker.py");

    public static void EnsureInitialized()
    {
        if (_initializedOnce && Directory.Exists(StylesDir) && Directory.Exists(ManifestsDir))
            return;

        Directory.CreateDirectory(RootDir);
        Directory.CreateDirectory(StylesDir);
        Directory.CreateDirectory(ManifestsDir);
        try
        {
            Directory.CreateDirectory(SamplePoolDir);
            Directory.CreateDirectory(DrumsPoolDir);
        }
        catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWorkspace.EnsureInitialized.PoolDirs"); }
        Directory.CreateDirectory(WorkersDir);

        foreach (var (fileName, json) in DefaultStyleBlueprints)
        {
            var path = Path.Combine(StylesDir, fileName);
            if (!File.Exists(path))
                File.WriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        // Always keep embedded worker scripts up to date.
        WriteIfDifferent(CatalogScriptPath, CatalogScriptPy);
        WriteIfDifferent(WorkerScriptPath, WorkerScriptPy);
        WriteIfDifferent(MidiTrackWorkerScriptPath, MidiTrackWorkerScriptPy);
        _initializedOnce = true;
    }

    private static void WriteIfDifferent(string path, string content)
    {
        if (File.Exists(path))
        {
            try
            {
                if (File.ReadAllText(path, Encoding.UTF8) == content) return;
            }
            catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWorkspace.WriteIfDifferent.Read"); }
        }
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static IReadOnlyList<StyleBlueprint> LoadStyles()
    {
        EnsureInitialized();
        var list = new List<StyleBlueprint>();
        foreach (var file in Directory.EnumerateFiles(StylesDir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var bp = JsonSerializer.Deserialize<StyleBlueprint>(File.ReadAllText(file, Encoding.UTF8), JsonOptions);
                if (bp is not null && !string.IsNullOrWhiteSpace(bp.StyleId))
                    list.Add(bp);
            }
            catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWorkspace.LoadStyles"); }
        }
        return list;
    }

    public static void SaveStyle(StyleBlueprint blueprint)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        if (string.IsNullOrWhiteSpace(blueprint.StyleId))
            throw new ArgumentException("style_id darf nicht leer sein.");
        EnsureInitialized();
        var safeId = SafeSegment(blueprint.StyleId).ToLowerInvariant();
        blueprint.StyleId = safeId;
        var path = Path.Combine(StylesDir, $"{safeId}.json");
        AtomicWriteText(path, JsonSerializer.Serialize(blueprint, JsonOptions));
    }

    public static IReadOnlyList<CatalogPresetRecord> LoadCatalogSnapshot()
    {
        EnsureInitialized();
        if (File.Exists(CatalogSnapshotPath))
        {
            try
            {
                var list = JsonSerializer.Deserialize<List<CatalogPresetRecord>>(File.ReadAllText(CatalogSnapshotPath, Encoding.UTF8), JsonOptions);
                if (list is { Count: > 0 }) return list;
            }
            catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWorkspace.LoadCatalogSnapshot"); }
        }
        return Array.Empty<CatalogPresetRecord>();
    }

    public static string BuildPoolRelativeDir(string instrument, string presetName, StyleRenderProfile profile)
    {
        var inst = SafeSegment(instrument);
        var preset = SafeSegment(presetName);
        var noteLabel = MidiToNoteSlug(profile.BaseMidi);
        var profileFolder = profile.Mode == "single_notes"
            ? $"single_notes_{noteLabel}_o{Math.Max(1, profile.Octaves)}"
            : $"unique_chords_{noteLabel}";
        return Path.Combine(inst, preset, profileFolder);
    }

    public static string GetAbsolutePoolDir(string relativeDir)
    {
        foreach (var poolRoot in AllSamplePoolDirs)
        {
            var candidate = Path.Combine(poolRoot, relativeDir);
            if (Directory.Exists(candidate))
                return candidate;
        }
        return Path.Combine(SamplePoolDir, relativeDir);
    }

    public static string GetPresetIndexPath(string relativeDir) =>
        Path.Combine(GetAbsolutePoolDir(relativeDir), "preset_index.json");

    public static PresetIndexFile? LoadPresetIndex(string? relativeDir)
    {
        if (string.IsNullOrWhiteSpace(relativeDir)) return null;
        var path = GetPresetIndexPath(relativeDir);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<PresetIndexFile>(File.ReadAllText(path, Encoding.UTF8), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static void SavePresetIndex(string relativeDir, PresetIndexFile index)
    {
        var path = Path.Combine(SamplePoolDir, relativeDir, "preset_index.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicWriteText(path, JsonSerializer.Serialize(index, JsonOptions));
    }

    public static StyleManifest? LoadManifest(string styleId)
    {
        EnsureInitialized();
        var path = Path.Combine(ManifestsDir, $"{SafeSegment(styleId)}_manifest.json");
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<StyleManifest>(File.ReadAllText(path, Encoding.UTF8), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static void SaveManifest(StyleManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        EnsureInitialized();
        var path = Path.Combine(ManifestsDir, $"{SafeSegment(manifest.StyleId)}_manifest.json");
        AtomicWriteText(path, JsonSerializer.Serialize(manifest, JsonOptions));
    }

    public static bool IsPoolSlotReady(string? relativeDir, StyleRenderProfile profile)
    {
        if (string.IsNullOrWhiteSpace(relativeDir)) return false;
        var absDir = GetAbsolutePoolDir(relativeDir);
        var idxPath = Path.Combine(absDir, "preset_index.json");
        if (!File.Exists(idxPath)) return false;
        PresetIndexFile? idx;
        try
        {
            idx = JsonSerializer.Deserialize<PresetIndexFile>(File.ReadAllText(idxPath, Encoding.UTF8), JsonOptions);
        }
        catch
        {
            return false;
        }
        if (idx is null || idx.Entries.Count == 0) return false;

        // One directory listing instead of 36-60 individual File.Exists calls on Google Drive!
        HashSet<string> presentFiles;
        try
        {
            presentFiles = new HashSet<string>(
                Directory.EnumerateFiles(absDir, "*.wav", SearchOption.TopDirectoryOnly)
                    .Select(Path.GetFileName)
                    .Where(n => !string.IsNullOrEmpty(n))!,
                StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }

        foreach (var expectedKey in BuildExpectedKeys(profile))
        {
            if (!idx.Entries.TryGetValue(expectedKey, out var fileName) || string.IsNullOrWhiteSpace(fileName))
                return false;
            if (!presentFiles.Contains(fileName))
                return false;
        }
        return true;
    }

    public static List<(string Key, string FileName, int[] MidiNotes)> BuildExpectedRenderJobs(StyleRenderProfile profile)
    {
        string[] noteSlugs = ["C", "Cs", "D", "Ds", "E", "F", "Fs", "G", "Gs", "A", "As", "B"];
        string[] keyNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
        var result = new List<(string, string, int[])>();
        int baseMidi = Math.Clamp(profile.BaseMidi, 24, 84);

        if (string.Equals(profile.Mode, "single_notes", StringComparison.OrdinalIgnoreCase))
        {
            int octaves = Math.Clamp(profile.Octaves <= 0 ? 1 : profile.Octaves, 1, 4);
            for (int i = 0; i < octaves * 12; i++)
            {
                int midi = baseMidi + i;
                if (midi > 108) break;
                int octave = (midi / 12) - 1;
                int semi = midi % 12;
                var key = $"{keyNames[semi]}{octave}";
                var file = $"{noteSlugs[semi]}{octave}.wav";
                result.Add((key, file, [midi]));
            }
        }
        else
        {
            var chordTypes = profile.ChordTypes is { Count: > 0 } ? profile.ChordTypes : ["maj", "min", "dim"];
            for (int semi = 0; semi < 12; semi++)
            {
                int root = baseMidi + semi;
                foreach (var ct in chordTypes)
                {
                    var intervals = ChordIntervals(ct);
                    if (intervals is null) continue;
                    var key = $"{keyNames[semi]}_{ct}";
                    var file = $"{noteSlugs[semi]}_{ct}.wav";
                    result.Add((key, file, intervals.Select(iv => root + iv).ToArray()));
                }
            }
        }
        return result;
    }

    private static IEnumerable<string> BuildExpectedKeys(StyleRenderProfile profile) =>
        BuildExpectedRenderJobs(profile).Select(x => x.Key);

    private static int[]? ChordIntervals(string chordType) => chordType.Trim().ToLowerInvariant() switch
    {
        "maj" => [0, 4, 7],
        "min" => [0, 3, 7],
        "dim" => [0, 3, 6],
        "maj7" => [0, 4, 7, 11],
        "min7" => [0, 3, 7, 10],
        "dom7" => [0, 4, 7, 10],
        _ => null
    };

    public static string MidiToNoteSlug(int midi)
    {
        string[] names = ["C", "Cs", "D", "Ds", "E", "F", "Fs", "G", "Gs", "A", "As", "B"];
        int octave = (midi / 12) - 1;
        return $"{names[((midi % 12) + 12) % 12]}{octave}";
    }

    public static string SafeSegment(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "untitled";
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var cleaned = new string(chars).Trim(' ', '.');
        return string.IsNullOrWhiteSpace(cleaned) ? "untitled" : cleaned;
    }

    public static void AtomicWriteText(string path, string content)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Runs sf_catalog.py (delta scan: skips full re-index if neither VST3 folder nor db.db3 changed).
    /// </summary>
    public static async Task<CatalogScanResult> RunDeltaScanAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        EnsureInitialized();
        var sw = Stopwatch.StartNew();
        var python = FindPythonExecutable();
        if (python is null)
            return new CatalogScanResult(false, LoadCatalogSnapshot().Count, LoadCatalogSnapshot().Count(x => x.ReadyToRender),
                UiLocalization.IsEnglish
                    ? "Python not found — keeping existing catalog."
                    : "Python nicht gefunden — vorhandener Katalog wird weiterverwendet.", 0);

        var args = $"\"{CatalogScriptPath}\" --db \"{CatalogDbPath}\" --snapshot \"{CatalogSnapshotPath}\"" + (force ? " --force" : "");
        var psi = new ProcessStartInfo
        {
            FileName = python,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.Environment["PYTHONUTF8"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException(
            UiLocalization.IsEnglish ? "Failed to start sf_catalog.py." : "sf_catalog.py konnte nicht gestartet werden.");
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);
        await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        sw.Stop();

        if (proc.ExitCode != 0)
            return new CatalogScanResult(false, LoadCatalogSnapshot().Count, LoadCatalogSnapshot().Count(x => x.ReadyToRender),
                (UiLocalization.IsEnglish ? "Catalog scan error: " : "Katalog-Scan Fehler: ") + (string.IsNullOrWhiteSpace(stderr) ? stdout : stderr).Trim(),
                sw.Elapsed.TotalSeconds);

        bool changed = false;
        int total = 0, ready = 0;
        bool parsedEvent = false;
        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("SF_EVENT:", StringComparison.Ordinal))
            {
                try
                {
                    using var doc = JsonDocument.Parse(line["SF_EVENT:".Length..]);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("changed", out var c)) changed = c.GetBoolean();
                    if (root.TryGetProperty("total", out var t)) total = t.GetInt32();
                    if (root.TryGetProperty("ready", out var r)) ready = r.GetInt32();
                    parsedEvent = true;
                }
                catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWorkspace.RunDeltaScanAsync.ParseEvent"); }
            }
        }
        string msg = parsedEvent
            ? changed
                ? (UiLocalization.IsEnglish
                    ? $"Catalog updated: {total:N0} presets ({ready:N0} ready)."
                    : $"Katalog aktualisiert: {total:N0} Presets ({ready:N0} renderbar).")
                : (UiLocalization.IsEnglish
                    ? $"No changes ({total:N0} presets active)."
                    : $"Keine Änderungen ({total:N0} Presets aktiv).")
            : (UiLocalization.IsEnglish ? "Catalog unchanged (delta scan)." : "Katalog unverändert (Delta-Scan).");
        return new CatalogScanResult(changed, total, ready, msg, sw.Elapsed.TotalSeconds);
    }

    public static string? FindPythonExecutable()
    {
        foreach (var cand in new[] { "python", "py" })
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = cand,
                    Arguments = cand == "py" ? "-3 --version" : "--version",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                });
                if (p is null) continue;
                p.WaitForExit(3000);
                if (p.ExitCode == 0) return cand;
            }
            catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWorkspace.FindPythonExecutable"); }
        }
        return null;
    }

    private static readonly (string FileName, string Json)[] DefaultStyleBlueprints =
    [
        ("schlager_80er.json", """
            {
              "style_id": "schlager_80er",
              "display_name": "Schlager (80er)",
              "default_bpm": 124,
              "time_signature": "4/4",
              "arrangement_hint": "Eingängige Dur- oder parallele Moll-Harmonien, klare 4-on-the-floor-Struktur, warme Flächen im Hintergrund, prägnante Synth-Brass-Akzente im Refrain.",
              "slots": [
                {
                  "role": "pad",
                  "label": "Warme Fläche",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 2.5, "total_sec": 4.2, "chord_types": ["maj", "min", "dim"] },
                  "match_rules": {
                    "types": ["Pad"],
                    "preferred_synths": ["Jun-6 V", "Jup-8 V4", "OP-Xa V"],
                    "boost_keywords": ["80s", "warm", "classic", "pwm", "mellow", "soft", "lush", "pop"],
                    "block_keywords": ["glitch", "bizarre", "acid", "riser", "stutter", "chord mode", "noise"]
                  }
                },
                {
                  "role": "strings",
                  "label": "80er Streicher",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 2.5, "total_sec": 4.0, "chord_types": ["maj", "min", "dim"] },
                  "match_rules": {
                    "types": ["Strings", "Pad"],
                    "preferred_synths": ["Solina V2", "Jun-6 V", "CS-80 V4", "Jup-8 V4"],
                    "boost_keywords": ["strings", "ensemble", "classic", "mellow", "lush", "chorus", "80s"],
                    "block_keywords": ["guitar", "pizzicato", "glitch", "chord mode", "dark"]
                  }
                },
                {
                  "role": "brass",
                  "label": "Synth-Brass Stabs",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 1.0, "total_sec": 2.0, "chord_types": ["maj", "min", "dim"] },
                  "match_rules": {
                    "types": ["Brass & Winds", "Keys"],
                    "preferred_synths": ["Jup-8 V4", "OP-Xa V", "Prophet-5 V", "Jun-6 V"],
                    "boost_keywords": ["brass", "80s", "classic", "bright", "polyphonic", "pop", "punchy"],
                    "block_keywords": ["tuba", "flute", "oboe", "clarinet", "chord mode", "acid", "wah"]
                  }
                },
                {
                  "role": "epiano_bell",
                  "label": "E-Piano / Glocken",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 60, "hold_sec": 1.5, "total_sec": 3.0, "chord_types": ["maj", "min", "dim", "maj7", "min7"] },
                  "match_rules": {
                    "types": ["Electric Piano", "Keys"],
                    "preferred_synths": ["DX7 V", "Stage-73 V", "Jun-6 V", "Wurli V2"],
                    "boost_keywords": ["ep", "piano", "bell", "rhodes", "tines", "80s", "mellow", "bright", "pop"],
                    "block_keywords": ["glitch", "chord mode", "sfx", "lofi", "harpsichord"]
                  }
                },
                {
                  "role": "bass",
                  "label": "Schlager-Bass",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 36, "octaves": 2, "hold_sec": 0.8, "total_sec": 1.4 },
                  "match_rules": {
                    "types": ["Bass"],
                    "preferred_synths": ["DX7 V", "Jun-6 V", "Mini V4", "Prophet-5 V"],
                    "boost_keywords": ["80s", "pop", "classic", "punchy", "funky", "analog", "fm", "tight"],
                    "block_keywords": ["acid", "riser", "hoover", "hard techno", "bizarre", "distorted", "sfx"]
                  }
                },
                {
                  "role": "lead",
                  "label": "Hook-Melodie Lead",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 60, "octaves": 2, "hold_sec": 1.2, "total_sec": 2.2 },
                  "match_rules": {
                    "types": ["Synth Lead", "Lead", "Keys"],
                    "preferred_synths": ["Prophet-5 V", "OP-Xa V", "Jup-8 V4", "CS-80 V4", "DX7 V"],
                    "boost_keywords": ["melodic", "80s", "pop", "classic", "bright", "warm", "solo"],
                    "block_keywords": ["acid", "harsh", "bizarre", "glitch", "noise", "chord mode"]
                  }
                }
              ],
              "mix_profile": {
                "target_lufs": -13.0,
                "limiter_ceiling_db": -1.0,
                "role_defaults": {
                  "pad":         { "gain_db": -12.0, "hpf_hz": 180, "sidechain_duck_db": 2.0, "sidechain_release_ms": 220 },
                  "strings":     { "gain_db": -11.0, "hpf_hz": 200, "sidechain_duck_db": 1.5, "sidechain_release_ms": 200 },
                  "brass":       { "gain_db": -7.5,  "hpf_hz": 150, "reverb_mix": 0.18 },
                  "epiano_bell": { "gain_db": -9.0,  "hpf_hz": 180, "reverb_mix": 0.20 },
                  "bass":        { "gain_db": -5.5,  "hpf_hz": 35,  "sidechain_duck_db": 2.5, "sidechain_release_ms": 160 },
                  "lead":        { "gain_db": -3.5,  "hpf_hz": 180, "delay_sync": "1/8", "delay_mix": 0.14, "reverb_mix": 0.18 }
                }
              }
            }
            """),
        ("italo_disco.json", """
            {
              "style_id": "italo_disco",
              "display_name": "Italo-Disco",
              "default_bpm": 122,
              "time_signature": "4/4",
              "arrangement_hint": "Treibender Oktav-Synthbass, glitzernde Arpeggio-/Pluck-Keys, dramatische 80er-Strings und klare Synth-Brass-Hooks.",
              "slots": [
                {
                  "role": "pad",
                  "label": "Synthwave / Italo Pad",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 2.2, "total_sec": 3.8, "chord_types": ["maj", "min", "dim"] },
                  "match_rules": {
                    "types": ["Pad", "Strings"],
                    "preferred_synths": ["Jun-6 V", "Jup-8 V4", "OP-Xa V", "Prophet-5 V"],
                    "boost_keywords": ["synthwave", "80s", "disco", "classic", "pwm", "lush", "bright"],
                    "block_keywords": ["glitch", "bizarre", "chord mode", "ambient", "noise"]
                  }
                },
                {
                  "role": "brass",
                  "label": "Italo Brass / Stab",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 0.9, "total_sec": 1.8, "chord_types": ["maj", "min", "dim"] },
                  "match_rules": {
                    "types": ["Brass & Winds", "Keys"],
                    "preferred_synths": ["OP-Xa V", "Jup-8 V4", "Prophet-5 V", "Jun-6 V"],
                    "boost_keywords": ["brass", "80s", "disco", "synthwave", "bright", "punchy", "classic"],
                    "block_keywords": ["chord mode", "flute", "oboe", "tuba", "acid"]
                  }
                },
                {
                  "role": "pluck",
                  "label": "Glitzer-Pluck / Keys",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 60, "octaves": 2, "hold_sec": 0.5, "total_sec": 1.4 },
                  "match_rules": {
                    "types": ["Keys"],
                    "preferred_synths": ["DX7 V", "Jun-6 V", "Prophet-5 V", "SQ80 V"],
                    "boost_keywords": ["pluck", "bell", "80s", "disco", "synthwave", "bright", "clean"],
                    "block_keywords": ["chord mode", "sfx", "bizarre", "tom"]
                  }
                },
                {
                  "role": "bass",
                  "label": "Oktav-Bass",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 36, "octaves": 2, "hold_sec": 0.5, "total_sec": 1.0 },
                  "match_rules": {
                    "types": ["Bass"],
                    "preferred_synths": ["Mini V4", "Jun-6 V", "Prophet-5 V", "DX7 V"],
                    "boost_keywords": ["80s", "disco", "synthwave", "punchy", "classic", "analog", "funky"],
                    "block_keywords": ["riser", "hoover", "sfx", "bizarre", "ambient"]
                  }
                },
                {
                  "role": "lead",
                  "label": "Italo Hook-Lead",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 60, "octaves": 2, "hold_sec": 1.2, "total_sec": 2.2 },
                  "match_rules": {
                    "types": ["Synth Lead", "Lead"],
                    "preferred_synths": ["Jup-8 V4", "OP-Xa V", "Prophet-5 V", "Mini V4"],
                    "boost_keywords": ["80s", "synthwave", "melodic", "bright", "classic", "pop"],
                    "block_keywords": ["acid", "harsh", "bizarre", "glitch", "chord mode"]
                  }
                }
              ]
            }
            """),
        ("eurodance.json", """
            {
              "style_id": "eurodance",
              "display_name": "Eurodance (90er)",
              "default_bpm": 136,
              "time_signature": "4/4",
              "arrangement_hint": "Hohes Tempo, druckvolle Piano-/Organ-Stabs, knackiger Offbeat-Bass, 4-on-the-floor Kick (alle 4 Beats!) und breite Unison-/Rave-Leads.",
              "slots": [
                {
                  "role": "piano_organ",
                  "label": "90er Dance Piano / Organ",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 0.8, "total_sec": 1.8, "chord_types": ["maj", "min", "dim"] },
                  "match_rules": {
                    "types": ["Organ", "Electric Piano", "Keys"],
                    "preferred_synths": ["DX7 V", "B-3 V2", "Piano V2", "Jun-6 V", "Pigments"],
                    "boost_keywords": ["90s", "house", "dance", "piano", "bright", "punchy", "rave", "stab", "digital", "organ", "m1"],
                    "block_keywords": ["chord mode", "lofi", "ambient", "sfx", "bizarre", "vibrato", "church", "marshmallow", "tom"]
                  }
                },
                {
                  "role": "pad",
                  "label": "Breites Dance-Pad",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 2.0, "total_sec": 3.5, "chord_types": ["maj", "min", "dim"] },
                  "match_rules": {
                    "types": ["Pad", "Strings"],
                    "preferred_synths": ["Pigments", "Jup-8 V4", "Jun-6 V", "SQ80 V"],
                    "boost_keywords": ["90s", "trance", "bright", "wide", "unison", "huge", "euro", "super saw"],
                    "block_keywords": ["glitch", "bizarre", "chord mode", "noise"]
                  }
                },
                {
                  "role": "bass",
                  "label": "Offbeat Dance-Bass",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 36, "octaves": 2, "hold_sec": 0.4, "total_sec": 0.9 },
                  "match_rules": {
                    "types": ["Bass"],
                    "preferred_synths": ["DX7 V", "Pigments", "Mini V4", "Jun-6 V"],
                    "boost_keywords": ["90s", "euro", "rave", "house", "techno", "punchy", "fm", "tight", "sub", "lately", "donk", "pluck"],
                    "block_keywords": ["riser", "ambient", "sfx", "bizarre", "italo", "stoned", "chip", "soundblaster", "adlib"]
                  }
                },
                {
                  "role": "lead",
                  "label": "90er Hook-Lead",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 60, "octaves": 2, "hold_sec": 1.0, "total_sec": 2.0 },
                  "match_rules": {
                    "types": ["Synth Lead", "Lead"],
                    "preferred_synths": ["Pigments", "MiniFreak V", "OP-Xa V", "Jup-8 V4"],
                    "boost_keywords": ["90s", "euro", "trance", "rave", "unison", "wide", "hard", "saw", "bright", "sharp"],
                    "block_keywords": ["chord mode", "bizarre", "sfx", "mellow", "pluck", "feather", "soft", "chip", "ambient"]
                  }
                }
              ],
              "mix_profile": {
                "target_lufs": -12.5,
                "limiter_ceiling_db": -1.0,
                "role_defaults": {
                  "pad":         { "gain_db": -11.0, "hpf_hz": 180, "sidechain_duck_db": 4.5, "sidechain_release_ms": 180 },
                  "piano_organ": { "gain_db": -9.0,  "hpf_hz": 160, "sidechain_duck_db": 3.0, "sidechain_release_ms": 140 },
                  "bass":        { "gain_db": -5.5,  "hpf_hz": 35,  "sidechain_duck_db": 5.0, "sidechain_release_ms": 150 },
                  "lead":        { "gain_db": -4.0,  "hpf_hz": 200, "delay_sync": "1/8d", "delay_mix": 0.18, "reverb_mix": 0.15 }
                }
              }
            }
            """),
        ("techno.json", """
            {
              "style_id": "techno",
              "display_name": "Techno",
              "default_bpm": 134,
              "time_signature": "4/4",
              "arrangement_hint": "Hypnotisch, reduziert auf Moll-Stabs, tiefe Sub-/Acid-Bässe und atmosphärische dunkle Flächen.",
              "slots": [
                {
                  "role": "stab",
                  "label": "Techno Chord-Stab",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 0.4, "total_sec": 1.6, "chord_types": ["min", "min7"] },
                  "match_rules": {
                    "types": ["Keys", "Pad", "Organ"],
                    "preferred_synths": ["Pigments", "Jun-6 V", "MiniFreak V", "Prophet-VS V"],
                    "boost_keywords": ["techno", "detroit", "berlin", "dark", "pluck", "short", "rave", "minimal"],
                    "block_keywords": ["chord mode", "happy", "bell", "rhodes"]
                  }
                },
                {
                  "role": "acid_bass",
                  "label": "Acid / Techno Bass",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 36, "octaves": 2, "hold_sec": 0.5, "total_sec": 1.1 },
                  "match_rules": {
                    "types": ["Bass"],
                    "preferred_synths": ["Mini V4", "KORG MS-20 V", "Jun-6 V", "MiniBrute V", "Pigments"],
                    "boost_keywords": ["techno", "acid", "dark", "sub", "berlin", "detroit", "punchy", "deep"],
                    "block_keywords": ["riser", "sfx", "funky"]
                  }
                },
                {
                  "role": "dark_pad",
                  "label": "Dunkle Atmosphäre",
                  "count": 1,
                  "render_profile": { "mode": "unique_chords", "base_midi": 48, "hold_sec": 3.0, "total_sec": 5.0, "chord_types": ["min"] },
                  "match_rules": {
                    "types": ["Pad"],
                    "preferred_synths": ["Pigments", "Prophet-VS V", "CS-80 V4", "Jun-6 V"],
                    "boost_keywords": ["dark", "deep", "atmospheric", "techno", "ambient", "evolving"],
                    "block_keywords": ["chord mode", "bright", "pop", "80s"]
                  }
                },
                {
                  "role": "lead_arp",
                  "label": "Hypnotic Lead",
                  "count": 1,
                  "render_profile": { "mode": "single_notes", "base_midi": 60, "octaves": 2, "hold_sec": 0.6, "total_sec": 1.5 },
                  "match_rules": {
                    "types": ["Synth Lead", "Lead"],
                    "preferred_synths": ["Pigments", "MiniFreak V", "KORG MS-20 V", "Prophet-5 V"],
                    "boost_keywords": ["techno", "acid", "sharp", "berlin", "electro", "dark"],
                    "block_keywords": ["chord mode", "soft", "pop"]
                  }
                }
              ]
            }
            """)
    ];

    private const string CatalogScriptPy = """"
        import argparse
        import hashlib
        import json
        import os
        import re
        import sqlite3
        import time
        from collections import defaultdict

        VST3_ROOT = r"C:\Program Files\Common Files\VST3"
        ARTURIA_DB = r"C:\ProgramData\Arturia\Presets\db.db3"
        ARTURIA_PRESETS_ROOT = r"C:\ProgramData\Arturia\Presets"
        SKIP_TYPES = {"drums", "sound effects", "sequence", "template", "vocal", "percussion"}
        SINGLE_NOTE_TYPES = {"bass", "synth lead", "lead"}
        MONO_SYNTHS = {
            "acid v", "mini v3", "mini v4", "arp 2600 v3",
            "korg ms-20 v", "minibrute v", "buchla easel v", "synthi v",
        }

        def emit(payload: dict):
            print("SF_EVENT:" + json.dumps(payload, ensure_ascii=False), flush=True)

        def parse_char_field(raw: str) -> dict:
            parsed = {}
            for part in (raw or "").split(";"):
                part = part.strip()
                if "," in part:
                    k, v = part.split(",", 1)
                    parsed[k.strip()] = v.strip().replace("|", ", ")
            return parsed

        def scan_vst3_files(root_dir: str) -> dict:
            found = {}
            if not os.path.isdir(root_dir):
                return found
            for r, dirs, files in os.walk(root_dir):
                # Handle .vst3 bundles (directories on Windows) as leaf entries.
                for d in list(dirs):
                    if d.lower().endswith(".vst3"):
                        full = os.path.join(r, d)
                        stem = d[:-5]
                        try:
                            mt = os.path.getmtime(full)
                        except OSError:
                            mt = 0.0
                        found[stem.lower()] = (stem, full, mt)
                        dirs.remove(d)
                for f in files:
                    if f.lower().endswith(".vst3"):
                        full = os.path.join(r, f)
                        stem = f[:-5]
                        try:
                            mt = os.path.getmtime(full)
                        except OSError:
                            mt = 0.0
                        found[stem.lower()] = (stem, full, mt)
            return found

        def recommend_mode(instrument: str, ptype: str, comment: str) -> str:
            t_low = (ptype or "").strip().lower()
            if t_low in SKIP_TYPES:
                return "skip"
            if instrument.strip().lower() in MONO_SYNTHS:
                return "single_notes"
            if t_low in SINGLE_NOTE_TYPES:
                return "single_notes"
            if "chord mode" in (comment or "").lower():
                return "single_notes"
            return "unique_chords"

        def init_db(con: sqlite3.Connection):
            con.execute("""
                CREATE TABLE IF NOT EXISTS meta (
                    key TEXT PRIMARY KEY,
                    value TEXT
                )
            """)
            con.execute("""
                CREATE TABLE IF NOT EXISTS presets (
                    id TEXT PRIMARY KEY,
                    instrument TEXT,
                    preset_name TEXT,
                    type TEXT,
                    subtype TEXT,
                    styles TEXT,
                    genres TEXT,
                    characteristics TEXT,
                    bank TEXT,
                    comment TEXT,
                    recommended_mode TEXT,
                    ready_to_render INTEGER,
                    vst3_path TEXT,
                    local_preset_path TEXT,
                    vst3_mtime REAL,
                    source TEXT
                )
            """)
            con.commit()

        def compute_fingerprint(vst3_map: dict, db_mtime: float, std_roots: list[str]) -> str:
            h = hashlib.sha256()
            h.update(f"arturia_db:{db_mtime:.3f}\n".encode("utf-8"))
            for k in sorted(vst3_map.keys()):
                _, path, mt = vst3_map[k]
                h.update(f"{path}|{mt:.3f}\n".encode("utf-8"))
            for sr in std_roots:
                if os.path.isdir(sr):
                    try:
                        h.update(f"std:{sr}|{os.path.getmtime(sr):.3f}\n".encode("utf-8"))
                    except OSError:
                        pass
            return h.hexdigest()

        def build_local_arturia_index() -> dict:
            index = {}
            if not os.path.isdir(ARTURIA_PRESETS_ROOT):
                return index
            for inst in os.listdir(ARTURIA_PRESETS_ROOT):
                inst_dir = os.path.join(ARTURIA_PRESETS_ROOT, inst)
                if not os.path.isdir(inst_dir):
                    continue
                il = inst.lower()
                for root, _, files in os.walk(inst_dir):
                    for f in files:
                        if os.path.splitext(f)[1].lower() in (".png", ".jpg", ".db3", ".txt", ".json", ".xml"):
                            continue
                        index[(il, f.lower())] = os.path.join(root, f)
            return index

        def load_arturia_rows(vst3_map: dict) -> list[dict]:
            if not os.path.isfile(ARTURIA_DB):
                return []
            local_index = build_local_arturia_index()
            con = sqlite3.connect(f"file:{ARTURIA_DB}?mode=ro", uri=True)
            con.row_factory = sqlite3.Row
            cur = con.cursor()
            tables = [r[0] for r in cur.execute("SELECT name FROM sqlite_master WHERE type='table'").fetchall()]
            schema = {t: [c[1] for c in cur.execute(f'PRAGMA table_info("{t}")').fetchall()] for t in tables}
            attr_table = next((t for t, cols in schema.items() if {"preset_key", "name", "value"}.issubset(set(cols))), None)

            def score_table(t, cols):
                if t == attr_table:
                    return -1
                cl = {c.lower() for c in cols}
                sc = sum(2 for kw in ("file", "path", "instrument", "pack", "bank", "designer", "comment", "author", "type") if any(kw in c for c in cl))
                if any(c in cl for c in ("key_id", "id", "preset_key", "preset_id")):
                    sc += 3
                return sc

            main_table = max(tables, key=lambda t: score_table(t, schema[t]))
            main_cols = schema[main_table]
            id_col = next((c for c in main_cols if c.lower() in ("key_id", "preset_key", "id", "preset_id")), main_cols[0])
            main_rows = cur.execute(f'SELECT * FROM "{main_table}"').fetchall()
            attrs_by_key = defaultdict(dict)
            if attr_table:
                for ar in cur.execute(f'SELECT preset_key, name, value FROM "{attr_table}"'):
                    attrs_by_key[ar["preset_key"]][ar["name"]] = ar["value"]
            con.close()

            def pick(row, *candidates):
                for cand in candidates:
                    for c in main_cols:
                        if c.lower() == cand.lower():
                            return row[c] or ""
                for cand in candidates:
                    for c in main_cols:
                        if cand.lower() in c.lower():
                            return row[c] or ""
                return ""

            results = []
            for r in main_rows:
                a = attrs_by_key.get(r[id_col], {})
                cp = parse_char_field(a.get("Characteristics", ""))
                db_path = str(pick(r, "file", "path"))
                inst_from_path, rel_path, bank_folder = "", "", ""
                m = re.search(r"[/\\]Presets[/\\]([^/\\]+)[/\\](.+)$", db_path, re.IGNORECASE)
                if m:
                    inst_from_path = m.group(1).strip()
                    rel_path = m.group(2).strip()
                    parts = [p for p in re.split(r"[/\\]", rel_path) if p]
                    bank_folder = parts[-2] if len(parts) >= 2 else ""
                instrument = inst_from_path or str(pick(r, "instrument", "plugin", "synth", "product"))
                if not instrument:
                    continue
                vinfo = vst3_map.get(instrument.lower())
                if not vinfo:
                    continue
                disp_inst, vst3_path, vst3_mtime = vinfo
                preset_name = str(pick(r, "name", "preset_name") or a.get("OriginalPresetName", "")).strip()
                if not preset_name:
                    continue
                ptype = str(a.get("Type") or pick(r, "type", "category")).strip()
                subtype = str(a.get("Subtype") or pick(r, "subtype")).strip()
                bank = bank_folder or str(a.get("OriginalPackName") or pick(r, "bank", "pack"))
                comment = str(pick(r, "comment", "description")).replace("\r", " ").replace("\n", " ").strip()

                local_path = ""
                if inst_from_path and rel_path:
                    cand = os.path.join(ARTURIA_PRESETS_ROOT, inst_from_path, *re.split(r"[/\\]", rel_path))
                    if os.path.isfile(cand):
                        local_path = cand
                if not local_path and db_path and os.path.isfile(db_path):
                    local_path = db_path
                if not local_path:
                    hit = local_index.get((inst_from_path.lower() or instrument.lower(), preset_name.lower()))
                    if hit and os.path.isfile(hit):
                        local_path = hit

                ready = bool(os.path.exists(vst3_path) and local_path and os.path.isfile(local_path))
                rec_mode = recommend_mode(disp_inst, ptype, comment)
                pid = "art_" + hashlib.sha256(f"{disp_inst}|{preset_name}|{local_path}".encode("utf-8")).hexdigest()[:16]
                results.append({
                    "id": pid,
                    "instrument": disp_inst,
                    "preset_name": preset_name,
                    "type": ptype,
                    "subtype": subtype,
                    "styles": cp.get("Styles", ""),
                    "genres": cp.get("Genres", ""),
                    "characteristics": cp.get("Characteristics", ""),
                    "bank": bank,
                    "comment": comment,
                    "recommended_mode": rec_mode,
                    "ready_to_render": ready,
                    "vst3_path": vst3_path,
                    "local_preset_path": local_path,
                    "vst3_mtime": vst3_mtime,
                    "source": "arturia",
                })
            return results

        def load_standard_vstpresets(vst3_map: dict, roots: list[str]) -> list[dict]:
            results = []
            seen = set()
            for root in roots:
                if not os.path.isdir(root):
                    continue
                for r, _, files in os.walk(root):
                    for f in files:
                        if not f.lower().endswith(".vstpreset"):
                            continue
                        full = os.path.join(r, f)
                        if full.lower() in seen:
                            continue
                        seen.add(full.lower())
                        folder_parts = [p for p in re.split(r"[/\\]", os.path.relpath(r, root)) if p and p != "."]
                        inst_match = None
                        for part in reversed(folder_parts):
                            hit = vst3_map.get(part.lower()) or vst3_map.get(part.replace("_", " ").lower())
                            if hit:
                                inst_match = hit
                                break
                        if not inst_match:
                            continue
                        disp_inst, vst3_path, vst3_mtime = inst_match
                        pname = os.path.splitext(f)[0]
                        bank = folder_parts[-1] if folder_parts else ""
                        pid = "vstp_" + hashlib.sha256(full.lower().encode("utf-8")).hexdigest()[:16]
                        results.append({
                            "id": pid,
                            "instrument": disp_inst,
                            "preset_name": pname,
                            "type": "",
                            "subtype": "",
                            "styles": "",
                            "genres": "",
                            "characteristics": "",
                            "bank": bank,
                            "comment": "",
                            "recommended_mode": recommend_mode(disp_inst, "", ""),
                            "ready_to_render": os.path.exists(vst3_path) and os.path.isfile(full),
                            "vst3_path": vst3_path,
                            "local_preset_path": full,
                            "vst3_mtime": vst3_mtime,
                            "source": "vstpreset",
                        })
            return results

        def main():
            ap = argparse.ArgumentParser()
            ap.add_argument("--db", required=True)
            ap.add_argument("--snapshot", required=True)
            ap.add_argument("--force", action="store_true")
            args = ap.parse_args()

            t0 = time.time()
            os.makedirs(os.path.dirname(os.path.abspath(args.db)), exist_ok=True)
            con = sqlite3.connect(args.db)
            init_db(con)

            docs = os.path.join(os.path.expanduser("~"), "Documents", "VST3 Presets")
            std_roots = [docs, r"C:\ProgramData\VST3 Presets"]
            vst3_map = scan_vst3_files(VST3_ROOT)
            db_mtime = os.path.getmtime(ARTURIA_DB) if os.path.isfile(ARTURIA_DB) else 0.0
            fp = compute_fingerprint(vst3_map, db_mtime, std_roots)

            row = con.execute("SELECT value FROM meta WHERE key='fingerprint'").fetchone()
            existing_count = con.execute("SELECT COUNT(*) FROM presets").fetchone()[0]
            if not args.force and row and row[0] == fp and existing_count > 0 and os.path.isfile(args.snapshot):
                ready = con.execute("SELECT COUNT(*) FROM presets WHERE ready_to_render=1").fetchone()[0]
                con.close()
                emit({
                    "event": "delta_scan_done",
                    "changed": False,
                    "total": existing_count,
                    "ready": ready,
                    "elapsed_sec": round(time.time() - t0, 3),
                    "message": f"Keine Änderungen ({existing_count} Presets aktiv).",
                })
                return

            rows = load_arturia_rows(vst3_map)
            rows.extend(load_standard_vstpresets(vst3_map, std_roots))

            con.execute("DELETE FROM presets")
            con.executemany("""
                INSERT OR REPLACE INTO presets
                (id, instrument, preset_name, type, subtype, styles, genres, characteristics, bank, comment,
                 recommended_mode, ready_to_render, vst3_path, local_preset_path, vst3_mtime, source)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
            """, [
                (
                    x["id"], x["instrument"], x["preset_name"], x["type"], x["subtype"], x["styles"],
                    x["genres"], x["characteristics"], x["bank"], x["comment"], x["recommended_mode"],
                    1 if x["ready_to_render"] else 0, x["vst3_path"], x["local_preset_path"],
                    x["vst3_mtime"], x["source"],
                )
                for x in rows
            ])
            con.execute("INSERT OR REPLACE INTO meta (key, value) VALUES ('fingerprint', ?)", (fp,))
            con.commit()
            ready = sum(1 for x in rows if x["ready_to_render"])
            con.close()

            tmp = args.snapshot + ".tmp"
            with open(tmp, "w", encoding="utf-8") as f:
                json.dump(rows, f, ensure_ascii=False)
            os.replace(tmp, args.snapshot)

            emit({
                "event": "delta_scan_done",
                "changed": True,
                "total": len(rows),
                "ready": ready,
                "elapsed_sec": round(time.time() - t0, 3),
                "message": f"Katalog aktualisiert: {len(rows)} Presets ({ready} renderbar).",
            })

        if __name__ == "__main__":
            main()
        """";

    private const string WorkerScriptPy = """
        import json
        import os
        import re
        import struct
        import sys
        import numpy as np
        from mido import Message
        from pedalboard import load_plugin
        from pedalboard.io import AudioFile

        START_PAD = 0.05
        FADE_OUT_MS = 25.0
        VELOCITY = 110
        NOTE_NAMES = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"]
        NOTE_FILES = ["C", "Cs", "D", "Ds", "E", "F", "Fs", "G", "Gs", "A", "As", "B"]
        CHORD_INTERVALS = {
            "maj": [0, 4, 7], "min": [0, 3, 7], "dim": [0, 3, 6],
            "maj7": [0, 4, 7, 11], "min7": [0, 3, 7, 10], "dom7": [0, 4, 7, 10],
        }
        JUCE_B64 = ".ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+"

        def emit(payload: dict):
            print("SF_EVENT:" + json.dumps(payload, ensure_ascii=False), flush=True)

        def juce_b64_encode(data: bytes) -> str:
            out = [f"{len(data)}."]
            bit_buf = 0
            num_bits = 0
            for b in data:
                bit_buf |= b << num_bits
                num_bits += 8
                while num_bits >= 6:
                    out.append(JUCE_B64[bit_buf & 63])
                    bit_buf >>= 6
                    num_bits -= 6
            if num_bits > 0:
                out.append(JUCE_B64[bit_buf & 63])
            return "".join(out)

        def build_raw_state(preset_bytes: bytes, template_state: bytes) -> bytes:
            xml = template_state[8:].rstrip(b"\x00").decode("utf-8")
            encoded = juce_b64_encode(preset_bytes)
            xml = re.sub(r"<IComponent>.*?</IComponent>", lambda _: f"<IComponent>{encoded}</IComponent>", xml, flags=re.DOTALL)
            xml = re.sub(r"<IEditController>.*?</IEditController>", lambda _: f"<IEditController>{encoded}</IEditController>", xml, flags=re.DOTALL)
            xml_bytes = xml.encode("utf-8")
            return b"VC2!" + struct.pack("<I", len(xml_bytes)) + xml_bytes + b"\x00"

        def safe_name(s: str) -> str:
            return re.sub(r'[<>:"/\\|?*]+', "_", s).strip(" .") or "untitled"

        def postprocess(audio: np.ndarray, sr: int, normalize_db: float | None):
            trim = int(max(0.0, START_PAD - 0.002) * sr)
            if trim < audio.shape[1]:
                audio = audio[:, trim:]
            peak = float(np.max(np.abs(audio)))
            if peak < 1e-3:
                return None, peak
            if normalize_db is not None:
                audio = audio * ((10.0 ** (normalize_db / 20.0)) / peak)
            fade = int(sr * FADE_OUT_MS / 1000.0)
            if 0 < fade < audio.shape[1]:
                audio[:, -fade:] *= np.linspace(1.0, 0.0, fade, dtype=audio.dtype)
            return audio, peak

        def main():
            job_path = sys.argv[1]
            with open(job_path, "r", encoding="utf-8") as f:
                job = json.load(f)
            sr = int(job.get("sample_rate", 44100))
            bs = int(job.get("buffer_size", 512))
            norm_db = job.get("normalize_db", -1.0)
            skip_existing = bool(job.get("skip_existing", True))
            pool_dir = job["sample_pool_dir"]

            emit({"event": "loading_plugin", "instrument": job["instrument"], "vst3_path": job["vst3_path"]})
            plugin = load_plugin(job["vst3_path"])
            template_state = plugin.raw_state

            for task in job.get("tasks", []):
                mode = task.get("mode", "unique_chords")
                preset_name = task["preset_name"]
                preset_path = task["preset_path"]
                base_midi = int(task.get("base_midi", 48))
                octaves = int(task.get("octaves", 1))
                hold_sec = float(task.get("hold_sec", 2.0))
                total_sec = float(task.get("total_sec", 3.5))
                chord_types = task.get("chord_types") or ["maj", "min", "dim"]

                with open(preset_path, "rb") as pf:
                    plugin.raw_state = build_raw_state(pf.read(), template_state)

                if mode == "preview":
                    notes = task.get("notes") or [base_midi, base_midi + 4, base_midi + 7]
                    msgs = [Message("note_on", note=n, velocity=VELOCITY, time=START_PAD) for n in notes] + \
                           [Message("note_off", note=n, velocity=0, time=START_PAD + min(hold_sec, 1.2)) for n in notes]
                    audio_raw = plugin(msgs, duration=START_PAD + min(total_sec, 2.0), sample_rate=sr, buffer_size=bs, reset=True)
                    audio, peak = postprocess(audio_raw, sr, norm_db)
                    out_wav = task["output_wav"]
                    if audio is not None:
                        os.makedirs(os.path.dirname(out_wav), exist_ok=True)
                        with AudioFile(out_wav, "w", sr, audio.shape[0]) as af:
                            af.write(audio)
                    emit({"event": "task_done", "role": task.get("role", ""), "preset_name": preset_name, "peak": peak, "output_wav": out_wav})
                    continue

                note_label = f"{NOTE_FILES[base_midi % 12]}{(base_midi // 12) - 1}"
                prof_dir = f"single_notes_{note_label}_o{octaves}" if mode == "single_notes" else f"unique_chords_{note_label}"
                out_dir = os.path.join(pool_dir, safe_name(job["instrument"]), safe_name(preset_name), prof_dir)
                os.makedirs(out_dir, exist_ok=True)

                items = []
                if mode == "single_notes":
                    for i in range(octaves * 12):
                        m = base_midi + i
                        if m > 108:
                            break
                        o = (m // 12) - 1
                        s = m % 12
                        items.append((f"{NOTE_NAMES[s]}{o}", f"{NOTE_FILES[s]}{o}.wav", [m]))
                else:
                    for s in range(12):
                        for ct in chord_types:
                            ivs = CHORD_INTERVALS.get(ct)
                            if ivs:
                                items.append((f"{NOTE_NAMES[s]}_{ct}", f"{NOTE_FILES[s]}_{ct}.wav", [base_midi + s + iv for iv in ivs]))

                entries = {}
                for i, (key, fname, notes) in enumerate(items, start=1):
                    out_wav = os.path.join(out_dir, fname)
                    if skip_existing and os.path.isfile(out_wav):
                        entries[key] = fname
                        emit({"event": "progress", "role": task.get("role", ""), "preset_name": preset_name, "current": i, "total": len(items), "key": key})
                        continue
                    msgs = [Message("note_on", note=n, velocity=VELOCITY, time=START_PAD) for n in notes] + \
                           [Message("note_off", note=n, velocity=0, time=START_PAD + hold_sec) for n in notes]
                    audio_raw = plugin(msgs, duration=START_PAD + total_sec, sample_rate=sr, buffer_size=bs, reset=True)
                    audio, peak = postprocess(audio_raw, sr, norm_db)
                    if audio is not None:
                        with AudioFile(out_wav, "w", sr, audio.shape[0]) as af:
                            af.write(audio)
                        entries[key] = fname
                    emit({"event": "progress", "role": task.get("role", ""), "preset_name": preset_name, "current": i, "total": len(items), "key": key, "peak": peak})

                idx_path = os.path.join(out_dir, "preset_index.json")
                with open(idx_path, "w", encoding="utf-8") as idxf:
                    json.dump({"instrument": job["instrument"], "preset_name": preset_name, "mode": mode, "base_midi": base_midi, "octaves": octaves, "sample_rate": sr, "entries": entries}, idxf, indent=2, ensure_ascii=False)
                emit({"event": "task_done", "role": task.get("role", ""), "preset_name": preset_name, "index_path": idx_path, "count": len(entries)})

            emit({"event": "job_done", "instrument": job["instrument"]})

        if __name__ == "__main__":
            main()
        """;

    private const string MidiTrackWorkerScriptPy = """
        import json
        import os
        import re
        import struct
        import sys
        import numpy as np
        from mido import Message
        from pedalboard import load_plugin
        from pedalboard.io import AudioFile

        START_PAD = 0.05
        FADE_OUT_MS = 15.0
        JUCE_B64 = ".ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+"

        def emit(payload: dict):
            print("SF_EVENT:" + json.dumps(payload, ensure_ascii=False), flush=True)

        def juce_b64_encode(data: bytes) -> str:
            out = [f"{len(data)}."]
            bit_buf = 0
            num_bits = 0
            for b in data:
                bit_buf |= b << num_bits
                num_bits += 8
                while num_bits >= 6:
                    out.append(JUCE_B64[bit_buf & 63])
                    bit_buf >>= 6
                    num_bits -= 6
            if num_bits > 0:
                out.append(JUCE_B64[bit_buf & 63])
            return "".join(out)

        def build_raw_state(preset_bytes: bytes, template_state: bytes) -> bytes:
            xml = template_state[8:].rstrip(b"\x00").decode("utf-8")
            encoded = juce_b64_encode(preset_bytes)
            xml = re.sub(r"<IComponent>.*?</IComponent>", lambda _: f"<IComponent>{encoded}</IComponent>", xml, flags=re.DOTALL)
            xml = re.sub(r"<IEditController>.*?</IEditController>", lambda _: f"<IEditController>{encoded}</IEditController>", xml, flags=re.DOTALL)
            xml_bytes = xml.encode("utf-8")
            return b"VC2!" + struct.pack("<I", len(xml_bytes)) + xml_bytes + b"\x00"

        def main():
            job_path = sys.argv[1]
            with open(job_path, "r", encoding="utf-8") as f:
                job = json.load(f)
            sr = int(job.get("sample_rate", 44100))
            bs = int(job.get("buffer_size", 512))
            bpm = float(job.get("bpm", 120.0))
            total_beats = float(job.get("total_beats", 32.0))
            loop_exact = bool(job.get("loop_exact", True))
            tail_sec = 0.0 if loop_exact else float(job.get("tail_sec", 0.0))
            norm_db = job.get("normalize_db", -1.0)
            sec_per_beat = 60.0 / max(30.0, min(300.0, bpm))

            emit({"event": "loading_plugin", "instrument": job["instrument"], "vst3_path": job["vst3_path"]})
            plugin = load_plugin(job["vst3_path"])
            preset_path = job.get("preset_path") or ""
            if preset_path and os.path.isfile(preset_path):
                if preset_path.lower().endswith(".vstpreset"):
                    plugin.load_preset(preset_path)
                else:
                    with open(preset_path, "rb") as pf:
                        plugin.raw_state = build_raw_state(pf.read(), plugin.raw_state)

            events = []
            for n in job.get("notes", []):
                t_on = START_PAD + max(0.0, float(n["start_beat"])) * sec_per_beat
                t_off = t_on + max(0.02, float(n["duration_beats"])) * sec_per_beat
                vel = max(1, min(127, int(n.get("velocity", 100))))
                pitch = max(0, min(127, int(n["pitch"])))
                events.append((t_on, 1, Message("note_on", note=pitch, velocity=vel, time=t_on)))
                events.append((t_off, 0, Message("note_off", note=pitch, velocity=0, time=t_off)))
            for cc in job.get("cc_events", []) or []:
                tc = START_PAD + max(0.0, float(cc["beat"])) * sec_per_beat
                events.append((tc, 0, Message("control_change", control=int(cc["cc"]), value=max(0, min(127, int(cc["value"]))), time=tc)))
            events.sort(key=lambda x: (x[0], x[1]))
            messages = [e[2] for e in events]

            render_sec = total_beats * sec_per_beat + tail_sec
            emit({"event": "rendering", "instrument": job["instrument"], "render_sec": round(render_sec, 3)})
            audio = plugin(messages, duration=START_PAD + render_sec, sample_rate=sr, buffer_size=bs, reset=False)

            trim_start = int(round(START_PAD * sr))
            if trim_start < audio.shape[1]:
                audio = audio[:, trim_start:]
            if loop_exact:
                target_frames = int(round(total_beats * sec_per_beat * sr))
                if audio.shape[1] > target_frames:
                    audio = audio[:, :target_frames]
                elif audio.shape[1] < target_frames:
                    pad = np.zeros((audio.shape[0], target_frames - audio.shape[1]), dtype=audio.dtype)
                    audio = np.concatenate([audio, pad], axis=1)

            peak = float(np.max(np.abs(audio)))
            if peak > 1e-4 and norm_db is not None:
                audio = audio * ((10.0 ** (float(norm_db) / 20.0)) / peak)
            fade_frames = int(round(FADE_OUT_MS * sr / 1000.0))
            if 0 < fade_frames < audio.shape[1]:
                audio[:, -fade_frames:] *= np.linspace(1.0, 0.0, fade_frames, dtype=audio.dtype)

            out_wav = job["out_wav_path"]
            os.makedirs(os.path.dirname(os.path.abspath(out_wav)), exist_ok=True)
            with AudioFile(out_wav, "w", sr, audio.shape[0]) as af:
                af.write(audio)
            emit({"event": "track_done", "out_wav_path": out_wav, "duration_sec": round(audio.shape[1] / sr, 4), "peak": round(peak, 4)})

        if __name__ == "__main__":
            main()
        """;
}
