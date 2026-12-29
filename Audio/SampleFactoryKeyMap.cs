using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WaveBenchPro;

public sealed class KeyMapCaptureJob
{
    [JsonPropertyName("experimental")] public bool Experimental { get; set; } = true;
    [JsonPropertyName("vst3_path")] public string Vst3Path { get; set; } = "";
    [JsonPropertyName("class_id")] public string ClassId { get; set; } = "";
    [JsonPropertyName("instrument")] public string Instrument { get; set; } = "";
    [JsonPropertyName("kit_name")] public string KitName { get; set; } = "standard_kit";
    [JsonPropertyName("state_out_path")] public string StateOutPath { get; set; } = "";
}

public sealed class KeyMapExtractJob
{
    [JsonPropertyName("experimental")] public bool Experimental { get; set; } = true;
    [JsonPropertyName("source_type")] public string SourceType { get; set; } = "state_file";
    [JsonPropertyName("vst3_path")] public string Vst3Path { get; set; } = "";
    [JsonPropertyName("class_id")] public string ClassId { get; set; } = "";
    [JsonPropertyName("instrument")] public string Instrument { get; set; } = "";
    [JsonPropertyName("kit_name")] public string KitName { get; set; } = "standard_kit";
    [JsonPropertyName("state_path")] public string? StatePath { get; set; }
    [JsonPropertyName("source_wav_path")] public string? SourceWavPath { get; set; }
    [JsonPropertyName("out_dir")] public string OutDir { get; set; } = "";
    [JsonPropertyName("midi_start")] public int MidiStart { get; set; } = 24;
    [JsonPropertyName("midi_end")] public int MidiEnd { get; set; } = 96;
    [JsonPropertyName("velocities")] public List<int> Velocities { get; set; } = [120];
    [JsonPropertyName("sample_rate")] public int SampleRate { get; set; } = 44100;
    [JsonPropertyName("buffer_size")] public int BufferSize { get; set; } = 512;
    [JsonPropertyName("slot_sec")] public double SlotSec { get; set; } = 3.0;
    [JsonPropertyName("start_pad_sec")] public double StartPadSec { get; set; } = 0.05;
    [JsonPropertyName("hold_sec")] public double HoldSec { get; set; } = 0.25;
    [JsonPropertyName("normalize_db")] public double? NormalizeDb { get; set; } = -1.0;
    [JsonPropertyName("overwrite")] public bool Overwrite { get; set; } = true;
}

public sealed class KeyMapSampleAnalysis
{
    [JsonPropertyName("guess")] public string Guess { get; set; } = "perc";
    [JsonPropertyName("centroid_hz")] public double CentroidHz { get; set; }
    [JsonPropertyName("low_ratio")] public double LowRatio { get; set; }
    [JsonPropertyName("high_ratio")] public double HighRatio { get; set; }
}

public sealed class KeyMapSampleEntry
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("midi_note")] public int MidiNote { get; set; }
    [JsonPropertyName("velocity")] public int Velocity { get; set; } = 120;
    [JsonPropertyName("file")] public string File { get; set; } = "";
    [JsonPropertyName("duration_ms")] public int DurationMs { get; set; }
    [JsonPropertyName("peak_raw")] public double PeakRaw { get; set; }
    [JsonPropertyName("analysis")] public KeyMapSampleAnalysis Analysis { get; set; } = new();
}

public sealed class KeyMapRawIndex
{
    [JsonPropertyName("experimental")] public bool Experimental { get; set; } = true;
    [JsonPropertyName("instrument")] public string Instrument { get; set; } = "";
    [JsonPropertyName("preset_name")] public string PresetName { get; set; } = "";
    [JsonPropertyName("mode")] public string Mode { get; set; } = "keymap_raw";
    [JsonPropertyName("source_type")] public string SourceType { get; set; } = "state_file";
    [JsonPropertyName("midi_range")] public int[] MidiRange { get; set; } = [24, 96];
    [JsonPropertyName("slot_sec")] public double SlotSec { get; set; } = 3.0;
    [JsonPropertyName("sample_rate")] public int SampleRate { get; set; } = 44100;
    [JsonPropertyName("samples")] public Dictionary<string, KeyMapSampleEntry> Samples { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class DrumKitSampleEntry
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("file")] public string File { get; set; } = "";
    [JsonPropertyName("source_file")] public string SourceFile { get; set; } = "";
    [JsonPropertyName("duration_ms")] public int DurationMs { get; set; }
    [JsonPropertyName("shaping")] public string Shaping { get; set; } = "";
}

public sealed class DrumKitIndex
{
    [JsonPropertyName("experimental")] public bool Experimental { get; set; } = true;
    [JsonPropertyName("kit_id")] public string KitId { get; set; } = "";
    [JsonPropertyName("kit_name")] public string KitName { get; set; } = "";
    [JsonPropertyName("instrument")] public string Instrument { get; set; } = "";
    [JsonPropertyName("preset_name")] public string PresetName { get; set; } = "";
    [JsonPropertyName("mode")] public string Mode { get; set; } = "drum_kit";
    [JsonPropertyName("style_id")] public string StyleId { get; set; } = "";
    [JsonPropertyName("samples")] public Dictionary<string, DrumKitSampleEntry> Samples { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class StyleDrumsRegistry
{
    [JsonPropertyName("default_kit_id")] public string DefaultKitId { get; set; } = "";
}

public sealed record StyleDrumKitInfo(
    string KitId,
    string KitName,
    string Instrument,
    string FolderPath,
    string IndexPath,
    bool IsDefault,
    bool Experimental,
    Dictionary<string, string> Samples,
    Dictionary<string, string> Shaping);

public sealed class ManifestDrumRef
{
    [JsonPropertyName("source")] public string Source { get; set; } = "drum_kit";
    [JsonPropertyName("experimental")] public bool Experimental { get; set; } = true;
    [JsonPropertyName("index_path")] public string IndexPath { get; set; } = "";
}

/// <summary>
/// Experimental Key-Map / Multi-Sound Extractor engine:
/// - heuristic detection of drum-kit / key-map VST3s
/// - single-pass slot slicing, attack/tail trimming, -1 dBFS normalization, 15 ms fade-out
/// - spectral heuristic classifier (kick, crash, hihat_open, hihat_closed, tom, snare_clap, perc)
/// - style-specific drum shaping (schlager_80er, italo_disco, eurodance, techno)
/// </summary>
public static class SampleFactoryKeyMap
{
    public static readonly string[] CanonicalDrumRoles =
    [
        "",
        "kick",
        "snare",
        "clap",
        "hihat_closed",
        "hihat_open",
        "crash",
        "tom_low",
        "tom_mid",
        "tom_high",
        "perc"
    ];

    private static readonly string[] NoteNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly string[] KeyMapKeywords =
    [
        "drum", "perc", "kit", "groove", "workstation", "multi", "battery",
        "ezdrummer", "addictive", "superior", "kontakt", "maschine", "sampler", "tr-", "808", "909", "linn"
    ];

    public static string StatesDir => Path.Combine(SampleFactoryWorkspace.RootDir, "states");
    public static string LogsDir => Path.Combine(SampleFactoryWorkspace.RootDir, "logs");
    public static string KeyMapPoolDir => Path.Combine(SampleFactoryWorkspace.SamplePoolDir, "KeyMap");

    public static string BuildStatePath(string instrument, string kitName) =>
        Path.Combine(StatesDir, $"{SampleFactoryWorkspace.SafeSegment(instrument)}_{SampleFactoryWorkspace.SafeSegment(kitName)}.state".ToLowerInvariant().Replace(' ', '_'));

    public static string BuildRawOutDir(string instrument, string kitName) =>
        Path.Combine(KeyMapPoolDir, SampleFactoryWorkspace.SafeSegment(instrument), SampleFactoryWorkspace.SafeSegment(kitName), "raw");

    public static string BuildStyleDrumDir(string styleId) =>
        Path.Combine(SampleFactoryWorkspace.DrumsPoolDir, SampleFactoryWorkspace.SafeSegment(styleId));

    public static bool IsLikelyKeyMapInstrument(Vst3InstrumentDescriptor desc)
    {
        var combined = $"{desc.Name} {desc.Vendor} {desc.SubCategories} {desc.Path}";
        return KeyMapKeywords.Any(kw => combined.Contains(kw, StringComparison.OrdinalIgnoreCase))
               || VendorRegistry.AdditionalKeyMapKeywords.Any(kw => combined.Contains(kw, StringComparison.OrdinalIgnoreCase));
    }

    public static string FormatMidiKey(int midi)
    {
        int note = ((midi % 12) + 12) % 12;
        int octave = (midi / 12) - 1;
        return $"{midi:D3}_{NoteNames[note]}{octave}";
    }

    public static string FormatMidiFileName(int midi, int velocity, int totalVelocities)
    {
        var baseKey = FormatMidiKey(midi).Replace('#', 's');
        return totalVelocities > 1 ? $"{baseKey}_v{velocity}.wav" : $"{baseKey}.wav";
    }

    /// <summary>
    /// Slices a continuous interleaved stereo buffer into fixed slot_sec chunks, trims attack/tail,
    /// normalizes, fades out, runs spectral heuristic analysis, and writes raw/preset_index.json.
    /// </summary>
    public static KeyMapRawIndex SliceAndAnalyze(
        float[] interleavedStereo,
        KeyMapExtractJob job,
        Action<string>? emitLog = null)
    {
        ArgumentNullException.ThrowIfNull(interleavedStereo);
        ArgumentNullException.ThrowIfNull(job);

        int sr = job.SampleRate > 0 ? job.SampleRate : 44100;
        double slotSec = Math.Clamp(job.SlotSec, 0.3, 15.0);
        int slotFrames = (int)Math.Round(slotSec * sr);
        int totalFrames = interleavedStereo.Length / 2;
        int midiStart = Math.Clamp(job.MidiStart, 0, 127);
        int midiEnd = Math.Clamp(job.MidiEnd, midiStart, 127);
        var velocities = job.Velocities is { Count: > 0 } ? job.Velocities : [120];
        double searchStartSec = Math.Max(0.0, job.StartPadSec - 0.005);
        int searchStartFrame = (int)Math.Round(searchStartSec * sr);

        Directory.CreateDirectory(job.OutDir);

        var index = new KeyMapRawIndex
        {
            Experimental = true,
            Instrument = job.Instrument,
            PresetName = job.KitName,
            Mode = "keymap_raw",
            SourceType = job.SourceType,
            MidiRange = [midiStart, midiEnd],
            SlotSec = slotSec,
            SampleRate = sr
        };

        var pairs = new List<(int Velocity, int Midi)>();
        foreach (var v in velocities)
            for (int m = midiStart; m <= midiEnd; m++)
                pairs.Add((Math.Clamp(v, 1, 127), m));

        for (int i = 0; i < pairs.Count; i++)
        {
            int s0 = i * slotFrames;
            if (s0 >= totalFrames) break;
            int s1 = Math.Min(totalFrames, (i + 1) * slotFrames);
            int availFrames = s1 - s0;
            if (availFrames <= 16) continue;

            var (vel, midi) = pairs[i];
            int offsetFrames = Math.Min(searchStartFrame, availFrames - 1);
            int sliceStart = (s0 + offsetFrames) * 2;
            int sliceLen = (availFrames - offsetFrames) * 2;

            float peak = 0f;
            for (int k = 0; k < sliceLen; k++)
            {
                float a = MathF.Abs(interleavedStereo[sliceStart + k]);
                if (a > peak) peak = a;
            }

            var key = FormatMidiKey(midi);
            if (velocities.Count > 1) key = $"{key}_v{vel}";

            if (peak < 1e-3f)
            {
                emitLog?.Invoke($"SF_EVENT:{JsonSerializer.Serialize(new { @event = "slot_skipped", key, reason = "skipped_silent" })}");
                continue;
            }

            // Start trim: first sample > max(peak * 0.005, 1e-4) minus 1 ms attack guard.
            float startThresh = MathF.Max(peak * 0.005f, 1e-4f);
            float endThresh = MathF.Max(peak * 0.002f, 5e-4f);
            int sliceFrames = sliceLen / 2;
            int firstActive = 0;
            for (int f = 0; f < sliceFrames; f++)
            {
                int idx = sliceStart + f * 2;
                if (MathF.Abs(interleavedStereo[idx]) > startThresh || MathF.Abs(interleavedStereo[idx + 1]) > startThresh)
                {
                    firstActive = f;
                    break;
                }
            }

            // End trim: last sample > max(peak * 0.002, 5e-4) plus 40 ms tail.
            int lastActive = sliceFrames - 1;
            for (int f = sliceFrames - 1; f >= firstActive; f--)
            {
                int idx = sliceStart + f * 2;
                if (MathF.Abs(interleavedStereo[idx]) > endThresh || MathF.Abs(interleavedStereo[idx + 1]) > endThresh)
                {
                    lastActive = f;
                    break;
                }
            }

            int attackGuard = (int)Math.Round(0.001 * sr);
            int tailGuard = (int)Math.Round(0.040 * sr);
            int trimStart = Math.Max(0, firstActive - attackGuard);
            int trimEnd = Math.Min(sliceFrames, lastActive + tailGuard + 1);
            int outFrames = Math.Max(16, trimEnd - trimStart);

            var trimmed = new float[outFrames * 2];
            Array.Copy(interleavedStereo, sliceStart + trimStart * 2, trimmed, 0, trimmed.Length);

            // Normalize peak to normalize_db (default -1.0 dBFS).
            if (job.NormalizeDb.HasValue && double.IsFinite(job.NormalizeDb.Value))
            {
                float targetPeak = (float)Math.Pow(10.0, job.NormalizeDb.Value / 20.0);
                float gain = targetPeak / peak;
                for (int k = 0; k < trimmed.Length; k++)
                    trimmed[k] *= gain;
            }

            // 15 ms linear fade-out (max 1/4 of sample length).
            int fadeFrames = Math.Min((int)Math.Round(0.015 * sr), outFrames / 4);
            ApplyFadeOut(trimmed, fadeFrames);

            var fileName = FormatMidiFileName(midi, vel, velocities.Count);
            var outWav = Path.Combine(job.OutDir, fileName);
            if (job.Overwrite || !File.Exists(outWav))
            {
                var tmp = Path.Combine(Path.GetTempPath(), $"wb_km_{Guid.NewGuid():N}.tmp.wav");
                try
                {
                    using var doc = AudioDocument.FromSamples(trimmed, 2, sr, fileName);
                    doc.SaveAsWave(tmp);
                    File.Move(tmp, outWav, overwrite: true);
                }
                finally
                {
                    if (File.Exists(tmp)) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }

            var analysis = AnalyzeOneShot(trimmed, sr);
            int durMs = (int)Math.Round(outFrames * 1000.0 / sr);
            index.Samples[key] = new KeyMapSampleEntry
            {
                Key = key,
                MidiNote = midi,
                Velocity = vel,
                File = fileName,
                DurationMs = durMs,
                PeakRaw = Math.Round(peak, 4),
                Analysis = analysis
            };

            emitLog?.Invoke($"SF_EVENT:{JsonSerializer.Serialize(new { @event = "slot_saved", key, file = fileName, dur_ms = durMs, guess = analysis.Guess, peak_raw = Math.Round(peak, 3) })}");
        }

        var indexPath = Path.Combine(job.OutDir, "preset_index.json");
        SampleFactoryWorkspace.AtomicWriteText(indexPath, JsonSerializer.Serialize(index, SampleFactoryWorkspace.JsonOptions));
        emitLog?.Invoke($"SF_EVENT:{JsonSerializer.Serialize(new { @event = "keymap_done", saved = index.Samples.Count, index_path = indexPath })}");
        return index;
    }

    public static KeyMapSampleAnalysis AnalyzeOneShot(float[] interleavedStereo, int sampleRate)
    {
        int frames = interleavedStereo.Length / 2;
        double durMs = frames * 1000.0 / sampleRate;

        // Build mono power-of-2 FFT window (up to 4096 samples from start of hit).
        int n = 1;
        while (n < Math.Min(frames, 4096)) n <<= 1;
        n = Math.Max(256, Math.Min(n, 4096));
        var buf = new Complex[n];
        int copyCount = Math.Min(frames, n);
        for (int i = 0; i < copyCount; i++)
        {
            double mono = 0.5 * (interleavedStereo[i * 2] + interleavedStereo[i * 2 + 1]);
            double win = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / Math.Max(1, copyCount - 1)));
            buf[i] = new Complex(mono * win, 0);
        }
        FftInPlace(buf);

        double totalMag = 0, weightedFreq = 0, lowEnergy = 0, highEnergy = 0, totalEnergy = 0;
        int half = n / 2;
        for (int k = 1; k < half; k++)
        {
            double freq = k * (double)sampleRate / n;
            double mag = buf[k].Magnitude;
            double energy = mag * mag;
            totalMag += mag;
            weightedFreq += freq * mag;
            totalEnergy += energy;
            if (freq < 180.0) lowEnergy += energy;
            if (freq > 4500.0) highEnergy += energy;
        }

        double centroidHz = totalMag > 1e-12 ? weightedFreq / totalMag : 0.0;
        double lowRatio = totalEnergy > 1e-12 ? lowEnergy / totalEnergy : 0.0;
        double highRatio = totalEnergy > 1e-12 ? highEnergy / totalEnergy : 0.0;

        string guess;
        if (lowRatio > 0.45 && centroidHz < 450.0) guess = "kick";
        else if (durMs > 700.0 && highRatio > 0.25) guess = "crash";
        else if (durMs >= 220.0 && highRatio > 0.30) guess = "hihat_open";
        else if (durMs < 220.0 && highRatio > 0.28) guess = "hihat_closed";
        else if (centroidHz < 900.0 && lowRatio > 0.18) guess = "tom";
        else if (centroidHz >= 180.0 && centroidHz <= 4500.0) guess = "snare_clap";
        else guess = "perc";

        return new KeyMapSampleAnalysis
        {
            Guess = guess,
            CentroidHz = Math.Round(centroidHz, 1),
            LowRatio = Math.Round(lowRatio, 3),
            HighRatio = Math.Round(highRatio, 3)
        };
    }

    public static string MapGuessToDefaultRole(string? guess) => guess?.ToLowerInvariant() switch
    {
        "kick" => "kick",
        "crash" => "crash",
        "hihat_open" => "hihat_open",
        "hihat_closed" => "hihat_closed",
        "tom" => "tom_mid",
        "snare_clap" => "snare",
        _ => "perc"
    };

    /// <summary>
    /// Standard General MIDI (GM) drum note mapping used by many drum/workstation VST3s.
    /// Returns null for unmapped notes.
    /// </summary>
    public static string? GetGmDrumRoleHint(int midiNote) => midiNote switch
    {
        35 or 36 => "kick",
        37 => "sidestick", // Never auto-steal snare
        38 or 40 => "snare",
        39 => "clap",
        41 or 43 => "tom_low",
        42 or 44 => "hihat_closed",
        45 or 47 => "tom_mid",
        46 => "hihat_open",
        48 or 50 => "tom_high",
        49 or 57 => "crash",
        51 or 59 => "ride",
        58 or (>= 60 and <= 79) => "latin_perc", // Vibraslap, bongos, congas, cowbell, claves, etc.
        _ => null
    };

    private static bool IsSpectrallyPlausibleForGm(string gmRole, KeyMapSampleAnalysis a) => gmRole switch
    {
        "kick" => a.LowRatio >= 0.18 || a.CentroidHz < 950.0,
        "hihat_closed" or "hihat_open" => a.HighRatio >= 0.10 || a.CentroidHz >= 1600.0,
        "crash" or "ride" => a.HighRatio >= 0.10 || a.CentroidHz >= 1400.0,
        "snare" or "clap" => a.CentroidHz >= 180.0 && a.CentroidHz <= 8500.0,
        "tom_low" or "tom_mid" or "tom_high" => a.CentroidHz < 1800.0,
        _ => false
    };

    /// <summary>
    /// GM-aware 2-pass auto-assignment for extracted key-map samples:
    /// Pass 1 prefers standard GM drum note positions (36=kick, 38=snare, 39=clap, 42=hihat_closed, 46=hihat_open, 49=crash, ...)
    /// when spectrally plausible, preventing rimshots (37), vibraslap (58), or bongos (60+) from stealing core roles.
    /// Pass 2 fills any remaining unclaimed roles using spectral guesses, preferring the core drum zone (MIDI 35..59) and skipping Latin perc notes.
    /// </summary>
    public static Dictionary<string, string> BuildAutoRoleAssignments(IEnumerable<KeyMapSampleEntry> entries)
    {
        var list = entries.OrderBy(e => e.MidiNote).ThenBy(e => e.Velocity).ToList();
        var assignedByFile = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var claimedRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Preferred GM note priority per role.
        (int Midi, string Role)[] gmOrder =
        [
            (36, "kick"), (35, "kick"),
            (38, "snare"), (40, "snare"),
            (39, "clap"),
            (42, "hihat_closed"), (44, "hihat_closed"),
            (46, "hihat_open"),
            (49, "crash"), (57, "crash"),
            (51, "ride"), (59, "ride"),
            (45, "tom_mid"), (47, "tom_mid"),
            (41, "tom_low"), (43, "tom_low"),
            (48, "tom_high"), (50, "tom_high")
        ];

        var byMidi = list.GroupBy(e => e.MidiNote).ToDictionary(g => g.Key, g => g.First());
        foreach (var (midi, role) in gmOrder)
        {
            if (claimedRoles.Contains(role)) continue;
            if (!byMidi.TryGetValue(midi, out var entry)) continue;
            if (assignedByFile.ContainsKey(entry.File)) continue;
            if (!IsSpectrallyPlausibleForGm(role, entry.Analysis)) continue;

            assignedByFile[entry.File] = role;
            claimedRoles.Add(role);
        }

        // Pass 2: Spectral fallback for roles not yet claimed (core drum zone 35..59 first, avoid sidestick/latin_perc stealing core roles).
        var orderedFallback = list
            .OrderBy(e => e.MidiNote is >= 35 and <= 59 ? 0 : 1)
            .ThenBy(e => e.MidiNote)
            .ToList();

        foreach (var entry in orderedFallback)
        {
            if (assignedByFile.ContainsKey(entry.File)) continue;
            var gmHint = GetGmDrumRoleHint(entry.MidiNote);
            if (gmHint is "sidestick" or "latin_perc") continue;

            var role = MapGuessToDefaultRole(entry.Analysis.Guess);
            if (string.IsNullOrWhiteSpace(role) || role == "perc") continue;
            if (claimedRoles.Add(role))
                assignedByFile[entry.File] = role;
        }

        return assignedByFile;
    }

    /// <summary>
    /// Phase 3 (legacy single-kit path): Shapes Drum Kit directly under SamplePool/Drums/&lt;style_id&gt;/.
    /// </summary>
    public static DrumKitIndex ShapeDrumKitForStyle(
        string styleId,
        string instrumentName,
        string rawDir,
        IReadOnlyDictionary<string, string> roleToSourceFile)
    {
        var outDir = BuildStyleDrumDir(styleId);
        return ShapeDrumKitIntoDirectory(outDir, kitId: "default", kitName: $"{styleId}_drumkit", styleId, instrumentName, rawDir, roleToSourceFile);
    }

    /// <summary>
    /// Multi-Kit Drum Pool: Saves each kit into its own folder under
    /// SamplePool/Drums/&lt;style_id&gt;/&lt;instrument&gt;_&lt;kit_name&gt;/ so multiple multi-sound/drum kits coexist without overwriting.
    /// Automatically sets the first created kit as default in kits_index.json.
    /// </summary>
    public static DrumKitIndex ShapeDrumKitForStyle(
        string styleId,
        string instrumentName,
        string rawDir,
        IReadOnlyDictionary<string, string> roleToSourceFile,
        string kitName,
        bool setAsDefault = false)
    {
        var safeKit = SampleFactoryWorkspace.SafeSegment(string.IsNullOrWhiteSpace(kitName) ? "kit" : kitName);
        var safeInst = SampleFactoryWorkspace.SafeSegment(string.IsNullOrWhiteSpace(instrumentName) ? "KeyMap" : instrumentName);
        var kitId = $"{safeInst}_{safeKit}".ToLowerInvariant();
        var outDir = Path.Combine(BuildStyleDrumDir(styleId), kitId);
        var index = ShapeDrumKitIntoDirectory(outDir, kitId, safeKit, styleId, instrumentName, rawDir, roleToSourceFile);

        var regPath = Path.Combine(BuildStyleDrumDir(styleId), "kits_index.json");
        var reg = LoadDrumsRegistry(regPath);
        if (setAsDefault || string.IsNullOrWhiteSpace(reg.DefaultKitId))
        {
            reg.DefaultKitId = kitId;
            SampleFactoryWorkspace.AtomicWriteText(regPath, JsonSerializer.Serialize(reg, SampleFactoryWorkspace.JsonOptions));
        }
        return index;
    }

    public static StyleDrumsRegistry LoadDrumsRegistry(string regPath)
    {
        if (File.Exists(regPath))
        {
            try
            {
                return JsonSerializer.Deserialize<StyleDrumsRegistry>(File.ReadAllText(regPath, Encoding.UTF8), SampleFactoryWorkspace.JsonOptions) ?? new StyleDrumsRegistry();
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning($"[SampleFactoryKeyMap.LoadDrumsRegistry] {ex.GetType().Name}: {ex.Message}"); }
        }
        return new StyleDrumsRegistry();
    }

    public static void SetDefaultStyleDrumKit(string styleId, string kitId)
    {
        var dir = BuildStyleDrumDir(styleId);
        Directory.CreateDirectory(dir);
        var regPath = Path.Combine(dir, "kits_index.json");
        SampleFactoryWorkspace.AtomicWriteText(regPath, JsonSerializer.Serialize(new StyleDrumsRegistry { DefaultKitId = kitId }, SampleFactoryWorkspace.JsonOptions));
    }

    /// <summary>
    /// Lists all drum kits available for a style (named multi-kit subfolders + legacy root kit if present).
    /// </summary>
    public static List<StyleDrumKitInfo> ListStyleDrumKits(string styleId)
    {
        var result = new List<StyleDrumKitInfo>();
        var styleDir = BuildStyleDrumDir(styleId);
        if (!Directory.Exists(styleDir)) return result;

        var reg = LoadDrumsRegistry(Path.Combine(styleDir, "kits_index.json"));

        // 1. Named multi-kit subfolders
        foreach (var subDir in Directory.EnumerateDirectories(styleDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var idxPath = Path.Combine(subDir, "preset_index.json");
            if (!File.Exists(idxPath)) continue;
            var info = ReadKitInfo(idxPath, subDir, Path.GetFileName(subDir), reg.DefaultKitId);
            if (info is not null && info.Samples.Count > 0)
                result.Add(info);
        }

        // 2. Legacy flat root kit (backward compatible with existing SamplePool/Drums/<style_id>/preset_index.json)
        var rootIdx = Path.Combine(styleDir, "preset_index.json");
        if (File.Exists(rootIdx))
        {
            var info = ReadKitInfo(rootIdx, styleDir, "default", reg.DefaultKitId);
            if (info is not null && info.Samples.Count > 0)
                result.Add(info);
        }
        else if (result.Count == 0)
        {
            var loose = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var wav in Directory.EnumerateFiles(styleDir, "*.wav", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                loose[Path.GetFileNameWithoutExtension(wav)] = wav;
            if (loose.Count > 0)
                result.Add(new StyleDrumKitInfo("default", "default", "legacy", styleDir, "", true, true, loose, new Dictionary<string, string>()));
        }

        // Ensure exactly one default if any kit exists.
        if (result.Count > 0 && !result.Any(k => k.IsDefault))
            result[0] = result[0] with { IsDefault = true };

        return result.OrderByDescending(k => k.IsDefault).ThenBy(k => k.KitId, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static StyleDrumKitInfo? ReadKitInfo(string idxPath, string folderPath, string fallbackKitId, string defaultKitId)
    {
        try
        {
            var dk = JsonSerializer.Deserialize<DrumKitIndex>(File.ReadAllText(idxPath, Encoding.UTF8), SampleFactoryWorkspace.JsonOptions);
            if (dk is null) return null;
            var samples = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var shaping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, entry) in dk.Samples)
            {
                var full = Path.Combine(folderPath, entry.File);
                if (File.Exists(full))
                {
                    samples[key] = full;
                    if (!string.IsNullOrWhiteSpace(entry.Shaping))
                        shaping[key] = entry.Shaping;
                }
            }
            var kitId = !string.IsNullOrWhiteSpace(dk.KitId) ? dk.KitId : fallbackKitId;
            var kitName = !string.IsNullOrWhiteSpace(dk.KitName) ? dk.KitName : kitId;
            bool isDefault = !string.IsNullOrWhiteSpace(defaultKitId) && string.Equals(kitId, defaultKitId, StringComparison.OrdinalIgnoreCase);
            return new StyleDrumKitInfo(kitId, kitName, dk.Instrument, folderPath, idxPath, isDefault, dk.Experimental, samples, shaping);
        }
        catch
        {
            return null;
        }
    }

    private static DrumKitIndex ShapeDrumKitIntoDirectory(
        string outDir,
        string kitId,
        string kitName,
        string styleId,
        string instrumentName,
        string rawDir,
        IReadOnlyDictionary<string, string> roleToSourceFile)
    {
        Directory.CreateDirectory(outDir);
        var idxPath = Path.Combine(outDir, "preset_index.json");

        // Merge with existing preset_index.json in THIS kit folder so partial rebuilds keep prior roles.
        DrumKitIndex? existing = null;
        if (File.Exists(idxPath))
        {
            try { existing = JsonSerializer.Deserialize<DrumKitIndex>(File.ReadAllText(idxPath, Encoding.UTF8), SampleFactoryWorkspace.JsonOptions); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning($"[SampleFactoryKeyMap.LoadExistingDrumKitIndex] {ex.GetType().Name}: {ex.Message}"); }
        }

        var result = new DrumKitIndex
        {
            Experimental = true,
            KitId = kitId,
            KitName = kitName,
            Instrument = instrumentName,
            PresetName = $"{styleId}_{kitName}",
            Mode = "drum_kit",
            StyleId = styleId,
            Samples = existing?.Samples is { Count: > 0 }
                ? new Dictionary<string, DrumKitSampleEntry>(existing.Samples, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, DrumKitSampleEntry>(StringComparer.OrdinalIgnoreCase)
        };

        // Drop any stale index entries whose WAV file no longer exists on disk.
        foreach (var staleKey in result.Samples.Where(kv => !File.Exists(Path.Combine(outDir, kv.Value.File))).Select(kv => kv.Key).ToList())
            result.Samples.Remove(staleKey);

        foreach (var (role, sourceFile) in roleToSourceFile)
        {
            if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(sourceFile)) continue;
            var srcPath = Path.Combine(rawDir, sourceFile);
            if (!File.Exists(srcPath)) continue;

            using var doc = AudioDocument.Load(srcPath);
            var shaped = ApplyStyleShaping(doc.Samples, doc.SampleRate, styleId, role);
            NormalizePeak(shaped, -1.0);
            ApplyFadeOut(shaped, Math.Min((int)Math.Round(0.015 * doc.SampleRate), shaped.Length / 8));

            var outFileName = $"{SampleFactoryWorkspace.SafeSegment(role)}.wav";
            var outPath = Path.Combine(outDir, outFileName);
            using (var outDoc = AudioDocument.FromSamples(shaped, 2, doc.SampleRate, outFileName))
                outDoc.SaveAsWave(outPath);

            result.Samples[role] = new DrumKitSampleEntry
            {
                Key = role,
                File = outFileName,
                SourceFile = sourceFile,
                DurationMs = (int)Math.Round((shaped.Length / 2) * 1000.0 / doc.SampleRate),
                Shaping = DescribeStyleShaping(styleId, role)
            };

            // Generate reverse_crash.wav for schlager_80er, italo_disco, eurodance.
            if (string.Equals(role, "crash", StringComparison.OrdinalIgnoreCase) &&
                styleId is "schlager_80er" or "italo_disco" or "eurodance")
            {
                var rev = ReverseStereo(shaped);
                NormalizePeak(rev, -1.0);
                ApplyFadeOut(rev, Math.Min((int)Math.Round(0.025 * doc.SampleRate), rev.Length / 8));
                var revName = "reverse_crash.wav";
                using (var revDoc = AudioDocument.FromSamples(rev, 2, doc.SampleRate, revName))
                    revDoc.SaveAsWave(Path.Combine(outDir, revName));
                result.Samples["reverse_crash"] = new DrumKitSampleEntry
                {
                    Key = "reverse_crash",
                    File = revName,
                    SourceFile = sourceFile,
                    DurationMs = (int)Math.Round((rev.Length / 2) * 1000.0 / doc.SampleRate),
                    Shaping = "reversed crash, normalize -1 dBFS"
                };
            }
        }

        SampleFactoryWorkspace.AtomicWriteText(idxPath, JsonSerializer.Serialize(result, SampleFactoryWorkspace.JsonOptions));
        return result;
    }

    public static string DescribeStyleShaping(string styleId, string role)
    {
        var r = role.ToLowerInvariant();
        var detail = styleId.ToLowerInvariant() switch
        {
            "schlager_80er" => r switch
            {
                "snare" or "clap" => "gated reverb 280 ms (40%)",
                "hihat_closed" => "LP 11 kHz",
                "kick" => "LP 5.5 kHz",
                _ => ""
            },
            "italo_disco" => r switch
            {
                "snare" or "clap" => "gated reverb 210 ms (30%)",
                "kick" => "sat 1.35, LP 7 kHz",
                _ => ""
            },
            "eurodance" => r switch
            {
                "kick" => "+1 st, max 240 ms, sat 1.5",
                "snare" or "clap" => "+1.5 st, max 220 ms, sat 1.4",
                "hihat_closed" => "max 95 ms",
                _ => ""
            },
            "techno" => r switch
            {
                "kick" => "-2.5 st, sat 2.1, LP 4.2 kHz",
                "snare" or "clap" => "max 190 ms, LP 6 kHz",
                "hihat_closed" => "max 80 ms",
                "hihat_open" => "max 260 ms",
                _ => ""
            },
            _ => ""
        };
        return string.IsNullOrEmpty(detail)
            ? "normalize -1 dBFS, 15 ms fade"
            : $"{detail}, -1 dBFS";
    }

    private static float[] ApplyStyleShaping(float[] input, int sr, string styleId, string role)
    {
        var s = (float[])input.Clone();
        var r = role.ToLowerInvariant();
        switch (styleId.ToLowerInvariant())
        {
            case "schlager_80er":
                if (r is "snare" or "clap") s = ApplyGatedReverb(s, sr, tailMs: 280, wet: 0.40f);
                else if (r == "hihat_closed") ApplyOnePoleLowPass(s, sr, 11000f);
                else if (r == "kick") ApplyOnePoleLowPass(s, sr, 5500f);
                break;

            case "italo_disco":
                if (r is "snare" or "clap") s = ApplyGatedReverb(s, sr, tailMs: 210, wet: 0.30f);
                else if (r == "kick") { ApplySoftSaturation(s, 1.35f); ApplyOnePoleLowPass(s, sr, 7000f); }
                break;

            case "eurodance":
                if (r == "kick") { s = PitchShiftSemitones(s, 1.0); s = TrimMaxMs(s, sr, 240); ApplySoftSaturation(s, 1.5f); }
                else if (r is "snare" or "clap") { s = PitchShiftSemitones(s, 1.5); s = TrimMaxMs(s, sr, 220); ApplySoftSaturation(s, 1.4f); }
                else if (r == "hihat_closed") s = TrimMaxMs(s, sr, 95);
                break;

            case "techno":
                if (r == "kick") { s = PitchShiftSemitones(s, -2.5); ApplySoftSaturation(s, 2.1f); ApplyOnePoleLowPass(s, sr, 4200f); }
                else if (r is "snare" or "clap") { s = TrimMaxMs(s, sr, 190); ApplyOnePoleLowPass(s, sr, 6000f); }
                else if (r == "hihat_closed") s = TrimMaxMs(s, sr, 80);
                else if (r == "hihat_open") s = TrimMaxMs(s, sr, 260);
                break;
        }
        return s;
    }

    private static float[] ApplyGatedReverb(float[] input, int sr, int tailMs, float wet)
    {
        int inFrames = input.Length / 2;
        int tailFrames = Math.Max(1, (int)Math.Round(tailMs * sr / 1000.0));
        int outFrames = Math.Max(inFrames, tailFrames);
        var output = new float[outFrames * 2];
        Array.Copy(input, output, input.Length);

        // Lightweight filtered multi-tap comb reverb simulating classic 80s gated snare reverb.
        int[] delays = [Math.Max(1, (int)(sr * 0.017)), Math.Max(1, (int)(sr * 0.029)), Math.Max(1, (int)(sr * 0.041)), Math.Max(1, (int)(sr * 0.053))];
        float[] decays = [0.68f, 0.62f, 0.56f, 0.50f];
        var wetBuf = new float[outFrames * 2];
        for (int t = 0; t < delays.Length; t++)
        {
            int d = delays[t];
            float g = decays[t];
            for (int f = d; f < outFrames; f++)
            {
                int i = f * 2;
                int p = (f - d) * 2;
                wetBuf[i] += (output[p] + wetBuf[p] * g) * 0.28f;
                wetBuf[i + 1] += (output[p + 1] + wetBuf[p + 1] * g) * 0.28f;
            }
        }
        ApplyOnePoleLowPass(wetBuf, sr, 5200f);

        // Hard gate with short 18 ms release at tailMs.
        int gateRelease = (int)Math.Round(0.018 * sr);
        for (int f = 0; f < outFrames; f++)
        {
            float env = f < tailFrames ? 1.0f : (f < tailFrames + gateRelease ? 1.0f - (f - tailFrames) / (float)gateRelease : 0.0f);
            int i = f * 2;
            output[i] = output[i] * (1.0f - wet * 0.25f) + wetBuf[i] * wet * env;
            output[i + 1] = output[i + 1] * (1.0f - wet * 0.25f) + wetBuf[i + 1] * wet * env;
        }
        return output;
    }

    private static void ApplyOnePoleLowPass(float[] s, int sr, float cutoffHz)
    {
        float rc = 1.0f / (2.0f * MathF.PI * Math.Max(20f, cutoffHz));
        float dt = 1.0f / sr;
        float alpha = dt / (rc + dt);
        float yl = 0, yr = 0;
        for (int i = 0; i < s.Length; i += 2)
        {
            yl += alpha * (s[i] - yl);
            yr += alpha * (s[i + 1] - yr);
            s[i] = yl;
            s[i + 1] = yr;
        }
    }

    private static void ApplySoftSaturation(float[] s, float drive)
    {
        float norm = MathF.Tanh(drive);
        for (int i = 0; i < s.Length; i++)
            s[i] = MathF.Tanh(s[i] * drive) / norm;
    }

    private static float[] PitchShiftSemitones(float[] s, double semitones)
    {
        double ratio = Math.Pow(2.0, semitones / 12.0);
        int inFrames = s.Length / 2;
        int outFrames = Math.Max(16, (int)Math.Round(inFrames / ratio));
        var output = new float[outFrames * 2];
        for (int f = 0; f < outFrames; f++)
        {
            double pos = f * ratio;
            int idx = (int)pos;
            float frac = (float)(pos - idx);
            if (idx + 1 >= inFrames) break;
            output[f * 2] = s[idx * 2] * (1 - frac) + s[(idx + 1) * 2] * frac;
            output[f * 2 + 1] = s[idx * 2 + 1] * (1 - frac) + s[(idx + 1) * 2 + 1] * frac;
        }
        return output;
    }

    private static float[] TrimMaxMs(float[] s, int sr, int maxMs)
    {
        int maxFrames = Math.Max(16, (int)Math.Round(maxMs * sr / 1000.0));
        if (s.Length / 2 <= maxFrames) return s;
        var outBuf = new float[maxFrames * 2];
        Array.Copy(s, outBuf, outBuf.Length);
        return outBuf;
    }

    private static float[] ReverseStereo(float[] s)
    {
        int frames = s.Length / 2;
        var rev = new float[s.Length];
        for (int f = 0; f < frames; f++)
        {
            int src = (frames - 1 - f) * 2;
            rev[f * 2] = s[src];
            rev[f * 2 + 1] = s[src + 1];
        }
        return rev;
    }

    public static void NormalizePeak(float[] s, double targetDb)
    {
        float peak = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float a = MathF.Abs(s[i]);
            if (a > peak) peak = a;
        }
        if (peak < 1e-6f) return;
        float gain = (float)Math.Pow(10.0, targetDb / 20.0) / peak;
        for (int i = 0; i < s.Length; i++) s[i] *= gain;
    }

    private static void ApplyFadeOut(float[] s, int fadeFrames)
    {
        int outFrames = s.Length / 2;
        if (fadeFrames <= 1 || fadeFrames >= outFrames) return;
        int start = outFrames - fadeFrames;
        for (int f = 0; f < fadeFrames; f++)
        {
            float g = 1.0f - (f / (float)(fadeFrames - 1));
            s[(start + f) * 2] *= g;
            s[(start + f) * 2 + 1] *= g;
        }
    }

    private static void FftInPlace(Complex[] buffer)
    {
        int n = buffer.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2.0 * Math.PI / len;
            var wlen = new Complex(Math.Cos(ang), Math.Sin(ang));
            for (int i = 0; i < n; i += len)
            {
                var w = Complex.One;
                for (int j = 0; j < len / 2; j++)
                {
                    var u = buffer[i + j];
                    var v = buffer[i + j + len / 2] * w;
                    buffer[i + j] = u + v;
                    buffer[i + j + len / 2] = u - v;
                    w *= wlen;
                }
            }
        }
    }
}