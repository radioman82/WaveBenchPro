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

        // Always keep worker scripts synced from embedded workers/*.py resources.
        WriteIfDifferent(CatalogScriptPath, LoadEmbeddedWorker("sf_catalog.py"));
        WriteIfDifferent(WorkerScriptPath, LoadEmbeddedWorker("sf_worker.py"));
        WriteIfDifferent(MidiTrackWorkerScriptPath, LoadEmbeddedWorker("sf_midi_track_worker.py"));
        _initializedOnce = true;
    }

    internal static string LoadEmbeddedWorker(string fileName)
    {
        var resourceName = $"WaveBenchPro.workers.{fileName}";
        using var stream = typeof(SampleFactoryWorkspace).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded worker resource missing: {resourceName}");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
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
        var (python, pyVersion) = ProbePython();
        if (python is null)
            return new CatalogScanResult(false, LoadCatalogSnapshot().Count, LoadCatalogSnapshot().Count(x => x.ReadyToRender),
                UiLocalization.GetResource("SampleFactory_CatalogPythonMissing"), 0);
        if (pyVersion is not null && pyVersion < new Version(3, 10))
            return new CatalogScanResult(false, LoadCatalogSnapshot().Count, LoadCatalogSnapshot().Count(x => x.ReadyToRender),
                UiLocalization.Format("SampleFactory_CatalogPythonTooOld", $"{pyVersion.Major}.{pyVersion.Minor}"), 0);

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
            UiLocalization.GetResource("SampleFactory_CatalogStartFailed"));
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);
        await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        sw.Stop();

        if (proc.ExitCode != 0)
            return new CatalogScanResult(false, LoadCatalogSnapshot().Count, LoadCatalogSnapshot().Count(x => x.ReadyToRender),
                UiLocalization.Format("SampleFactory_CatalogScanError", (string.IsNullOrWhiteSpace(stderr) ? stdout : stderr).Trim()),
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
                ? UiLocalization.Format("SampleFactory_CatalogUpdated", total, ready)
                : UiLocalization.Format("SampleFactory_CatalogNoChanges", total)
            : UiLocalization.GetResource("SampleFactory_CatalogUnchanged");
        return new CatalogScanResult(changed, total, ready, msg, sw.Elapsed.TotalSeconds);
    }

    public static string? FindPythonExecutable() => ProbePython().Executable;

    public static (string? Executable, Version? Version) ProbePython()
    {
        (string? fallbackExe, Version? fallbackVer) = (null, null);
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
                var output = p.StandardOutput.ReadToEnd() + " " + p.StandardError.ReadToEnd();
                p.WaitForExit(3000);
                if (p.ExitCode != 0) continue;
                var ver = ParsePythonVersion(output);
                if (ver is null || ver >= new Version(3, 10))
                    return (cand, ver);
                fallbackExe ??= cand;
                fallbackVer ??= ver;
            }
            catch (Exception ex) { AppDialog.TraceCatch(ex, "SampleFactoryWorkspace.FindPythonExecutable"); }
        }
        return (fallbackExe, fallbackVer);
    }

    internal static Version? ParsePythonVersion(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(output, @"Python\s+(\d+)\.(\d+)(?:\.(\d+))?");
        if (!match.Success) return null;
        var major = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var minor = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        var patch = match.Groups[3].Success ? int.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        return new Version(major, minor, patch);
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
}