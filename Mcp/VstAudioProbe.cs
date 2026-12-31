using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WaveBenchPro.Mcp;

public sealed record DiscoveredVstPreset(string Name, string Category, string Path, string? VendorFolder = null);

public sealed record InstrumentSoundProfile(
    bool IsSilent,
    string SuggestedRole,
    float Peak,
    float Rms,
    double AttackMs,
    double SustainRatio,
    double LowEnergyRatio,
    double HighEnergyRatio,
    double ZeroCrossingRate,
    string AudioHash);

public sealed record EffectSoundProfile(
    string DetectedCategory,
    bool IsSilent,
    bool IsBypassed,
    double GainChangeDb,
    double TailRmsRatio,
    double CrestFactorChangeDb,
    double LowBoostDb,
    double HighBoostDb,
    double StereoDifferenceRatio);

public static class VstAudioProbe
{
    public static IReadOnlyList<DiscoveredVstPreset> DiscoverPresets(
        string pluginName,
        string vendor,
        IEnumerable<string>? extraRoots = null,
        int maxResults = 200)
    {
        var roots = new List<string>();
        void AddIfNotBlank(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p)) roots.Add(p);
        }

        AddIfNotBlank(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VST3 Presets"));
        AddIfNotBlank(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VST3 Presets"));
        AddIfNotBlank(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "VST3 Presets"));
        AddIfNotBlank(Path.Combine(AppContext.BaseDirectory, "presets"));
        if (extraRoots is not null)
        {
            foreach (var r in extraRoots) AddIfNotBlank(r);
        }

        var results = new List<DiscoveredVstPreset>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            var candidateDirs = FindPluginPresetDirectories(root, pluginName, vendor);
            foreach (var dir in candidateDirs)
            {
                IEnumerable<string> files;
                try
                {
                    files = Directory.EnumerateFiles(dir, "*.vstpreset", SearchOption.AllDirectories);
                }
                catch
                {
                    continue;
                }

                foreach (var file in files)
                {
                    if (!seenPaths.Add(file)) continue;
                    var rel = Path.GetRelativePath(dir, Path.GetDirectoryName(file) ?? dir);
                    var category = rel == "." ? "Uncategorized" : rel.Replace('\\', '/');
                    var vendorFolder = Path.GetFileName(dir);
                    results.Add(new DiscoveredVstPreset(Path.GetFileNameWithoutExtension(file), category, file, vendorFolder));
                    if (results.Count >= maxResults) return results;
                }
            }
        }

        return results;
    }

    private static IEnumerable<string> FindPluginPresetDirectories(string root, string pluginName, string vendor)
    {
        var dirs = new List<string>();
        try
        {
            foreach (var first in Directory.EnumerateDirectories(root))
            {
                var firstName = Path.GetFileName(first);
                if (MatchesName(firstName, pluginName))
                {
                    dirs.Add(first);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(vendor) || MatchesName(firstName, vendor) || firstName.Equals("Vendor", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var sub in Directory.EnumerateDirectories(first))
                    {
                        if (MatchesName(Path.GetFileName(sub), pluginName))
                            dirs.Add(sub);
                    }
                }
            }
        }
        catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "VstAudioProbe.Probe"); }

        return dirs;
    }

    private static bool MatchesName(string folderName, string target)
    {
        if (string.IsNullOrWhiteSpace(folderName) || string.IsNullOrWhiteSpace(target)) return false;
        static string Normalize(string s) => s.Replace('_', ' ').Replace('-', ' ').Trim();
        var a = Normalize(folderName);
        var b = Normalize(target);
        return a.Contains(b, StringComparison.OrdinalIgnoreCase) ||
               b.Contains(a, StringComparison.OrdinalIgnoreCase);
    }

    public static InstrumentSoundProfile ClassifyInstrumentAudio(float[] stereoSamples, int sampleRate)
    {
        var frames = stereoSamples.Length / 2;
        if (frames <= 0 || sampleRate <= 0)
        {
            return new InstrumentSoundProfile(true, "silent", 0, 0, 0, 0, 0, 0, 0, "0");
        }

        var mono = new float[frames];
        float peak = 0;
        double sumSq = 0;
        for (var i = 0; i < frames; i++)
        {
            var m = 0.5f * (stereoSamples[i * 2] + stereoSamples[i * 2 + 1]);
            mono[i] = m;
            var abs = MathF.Abs(m);
            if (abs > peak) peak = abs;
            sumSq += m * (double)m;
        }

        var rms = (float)Math.Sqrt(sumSq / frames);
        if (peak < 1e-4f || rms < 1e-5f)
        {
            return new InstrumentSoundProfile(true, "silent", peak, rms, 0, 0, 0, 0, 0, "silent");
        }

        var threshold = peak * 0.7f;
        var attackFrame = frames - 1;
        for (var i = 0; i < frames; i++)
        {
            if (MathF.Abs(mono[i]) >= threshold)
            {
                attackFrame = i;
                break;
            }
        }
        var attackMs = attackFrame * 1000.0 / sampleRate;

        var segLen = Math.Max(1, (int)(frames * 0.4));
        double headSq = 0, tailSq = 0;
        for (var i = 0; i < segLen; i++) headSq += mono[i] * (double)mono[i];
        for (var i = frames - segLen; i < frames; i++) tailSq += mono[i] * (double)mono[i];
        var headRms = Math.Sqrt(headSq / segLen);
        var tailRms = Math.Sqrt(tailSq / segLen);
        var sustainRatio = headRms > 1e-7 ? tailRms / headRms : 0;

        // 1-pole lowpass (~250 Hz) and highpass (~2500 Hz) energy ratios
        var lpAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * 250.0 / sampleRate);
        var hpAlpha = Math.Exp(-2.0 * Math.PI * 2500.0 / sampleRate);
        double lp = 0, hp = 0, prevIn = 0;
        double lpSq = 0, hpSq = 0;
        var zcr = 0;
        for (var i = 0; i < frames; i++)
        {
            var x = mono[i];
            lp += lpAlpha * (x - lp);
            hp = hpAlpha * (hp + x - prevIn);
            prevIn = x;
            lpSq += lp * lp;
            hpSq += hp * hp;
            if (i > 0 && ((mono[i] >= 0) != (mono[i - 1] >= 0))) zcr++;
        }

        var totalSq = Math.Max(1e-12, sumSq);
        var lowRatio = Math.Clamp(lpSq / totalSq, 0, 1);
        var highRatio = Math.Clamp(hpSq / totalSq, 0, 1);
        var zcrNorm = zcr / (double)frames;

        var role = ClassifyRole(attackMs, sustainRatio, lowRatio, highRatio, zcrNorm);
        var hash = ComputeAudioHash(mono);

        return new InstrumentSoundProfile(
            false,
            role,
            peak,
            rms,
            Math.Round(attackMs, 1),
            Math.Round(sustainRatio, 3),
            Math.Round(lowRatio, 3),
            Math.Round(highRatio, 3),
            Math.Round(zcrNorm, 4),
            hash);
    }

    private static string ClassifyRole(double attackMs, double sustainRatio, double lowRatio, double highRatio, double zcrNorm)
    {
        if (sustainRatio < 0.15 && attackMs < 25)
        {
            if (zcrNorm > 0.18 || highRatio > 0.25) return "percussive-hit-or-hat";
            if (lowRatio > 0.45) return "punchy-bass-or-kick";
            return "percussive-pluck";
        }
        if (attackMs > 85)
        {
            return lowRatio > 0.45 ? "warm-pad" : "slow-pad-or-strings";
        }
        if (lowRatio > 0.50) return "warm-bass";
        if (highRatio > 0.18 || zcrNorm > 0.09) return "bright-lead-or-brass";
        return "warm-keys-or-poly";
    }

    public sealed record RegisterProbeSummary(
        string BestRegister,
        string RegisterLow,
        string RegisterHigh,
        InstrumentSoundProfile BestProfile);

    /// <summary>
    /// Probes C2 (36), C3 (48), and C5 (72) and picks the register with strongest non-silent signal
    /// so bass presets are not misclassified when tested only in a high register.
    /// </summary>
    public static RegisterProbeSummary EvaluateRegisters(
        Func<int, float[]> renderSingleNote,
        int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(renderSingleNote);
        var candidates = new (string Name, int Midi)[] { ("C2", 36), ("C3", 48), ("C5", 72) };
        var results = new List<(string Name, InstrumentSoundProfile Profile)>(3);
        foreach (var (name, midi) in candidates)
        {
            var audio = renderSingleNote(midi);
            results.Add((name, ClassifyInstrumentAudio(audio, sampleRate)));
        }

        var active = results.Where(r => !r.Profile.IsSilent).ToList();
        if (active.Count == 0)
            return new RegisterProbeSummary("C3", "C3", "C3", results[1].Profile);

        var best = active.OrderByDescending(r => r.Profile.Rms).First();
        return new RegisterProbeSummary(
            best.Name,
            active.First().Name,
            active.Last().Name,
            best.Profile);
    }

    public static float[] CreateEffectProbeInput(int sampleRate, double seconds = 1.5)
    {
        var frames = Math.Max(1, (int)(sampleRate * seconds));
        var stereo = new float[frames * 2];
        var burstEnd = Math.Min(frames, (int)(sampleRate * 0.04));
        for (var i = 0; i < burstEnd; i++)
        {
            var env = 1f - i / (float)burstEnd;
            var s = 0.5f * env * (MathF.Sin(2f * MathF.PI * 220f * i / sampleRate)
                                + 0.5f * MathF.Sin(2f * MathF.PI * 880f * i / sampleRate)
                                + 0.25f * MathF.Sin(2f * MathF.PI * 3500f * i / sampleRate));
            stereo[i * 2] = s;
            stereo[i * 2 + 1] = s;
        }

        var toneStart = (int)(sampleRate * 0.20);
        var toneEnd = Math.Min(frames, (int)(sampleRate * 0.75));
        for (var i = toneStart; i < toneEnd; i++)
        {
            var t = (i - toneStart) / (double)sampleRate;
            var s = (float)(0.35 * Math.Sin(2 * Math.PI * 220 * t)
                          + 0.20 * Math.Sin(2 * Math.PI * 440 * t)
                          + 0.12 * Math.Sin(2 * Math.PI * 1760 * t)
                          + 0.08 * Math.Sin(2 * Math.PI * 4000 * t));
            stereo[i * 2] = s;
            stereo[i * 2 + 1] = s;
        }
        return stereo;
    }

    public static EffectSoundProfile ClassifyEffectAudio(float[] dryStereo, float[] wetStereo, int sampleRate)
    {
        var frames = Math.Min(dryStereo.Length, wetStereo.Length) / 2;
        if (frames <= 0 || sampleRate <= 0)
            return new EffectSoundProfile("silent", true, false, -100, 0, 0, 0, 0, 0);

        double drySq = 0, wetSq = 0, diffSq = 0, sideSq = 0, midSq = 0;
        float dryPeak = 0, wetPeak = 0;
        var tailStart = Math.Min(frames, (int)(sampleRate * 0.85));
        double tailSq = 0;

        var lpAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * 250.0 / sampleRate);
        var hpAlpha = Math.Exp(-2.0 * Math.PI * 2500.0 / sampleRate);
        double dryLp = 0, wetLp = 0, dryHp = 0, wetHp = 0, dryPrev = 0, wetPrev = 0;
        double dryLpSq = 0, wetLpSq = 0, dryHpSq = 0, wetHpSq = 0;

        for (var i = 0; i < frames; i++)
        {
            var dl = dryStereo[i * 2]; var dr = dryStereo[i * 2 + 1];
            var wl = wetStereo[i * 2]; var wr = wetStereo[i * 2 + 1];
            var dm = 0.5 * (dl + dr);
            var wm = 0.5 * (wl + wr);
            var ws = 0.5 * (wl - wr);

            drySq += dm * dm;
            wetSq += wm * wm;
            diffSq += (wm - dm) * (wm - dm);
            midSq += wm * wm;
            sideSq += ws * ws;
            dryPeak = Math.Max(dryPeak, Math.Max(MathF.Abs(dl), MathF.Abs(dr)));
            wetPeak = Math.Max(wetPeak, Math.Max(MathF.Abs(wl), MathF.Abs(wr)));
            if (i >= tailStart) tailSq += wm * wm;

            dryLp += lpAlpha * (dm - dryLp);
            wetLp += lpAlpha * (wm - wetLp);
            dryHp = hpAlpha * (dryHp + dm - dryPrev); dryPrev = dm;
            wetHp = hpAlpha * (wetHp + wm - wetPrev); wetPrev = wm;
            dryLpSq += dryLp * dryLp; wetLpSq += wetLp * wetLp;
            dryHpSq += dryHp * dryHp; wetHpSq += wetHp * wetHp;
        }

        var dryRms = Math.Sqrt(drySq / frames);
        var wetRms = Math.Sqrt(wetSq / frames);
        if (wetPeak < 1e-4f || wetRms < 1e-5)
            return new EffectSoundProfile("silent", true, false, -100, 0, 0, 0, 0, 0);

        var gainChangeDb = 20.0 * Math.Log10(Math.Max(1e-7, wetRms) / Math.Max(1e-7, dryRms));
        var tailRms = tailStart < frames ? Math.Sqrt(tailSq / (frames - tailStart)) : 0;
        var tailRmsRatio = tailRms / Math.Max(1e-7, dryRms);
        var dryCrestDb = 20.0 * Math.Log10(Math.Max(1e-7, dryPeak) / Math.Max(1e-7, dryRms));
        var wetCrestDb = 20.0 * Math.Log10(Math.Max(1e-7, wetPeak) / Math.Max(1e-7, wetRms));
        var crestChangeDb = wetCrestDb - dryCrestDb;
        var lowBoostDb = 10.0 * Math.Log10(Math.Max(1e-12, wetLpSq) / Math.Max(1e-12, dryLpSq));
        var highBoostDb = 10.0 * Math.Log10(Math.Max(1e-12, wetHpSq) / Math.Max(1e-12, dryHpSq));
        var stereoDiffRatio = Math.Sqrt(sideSq / Math.Max(1e-12, midSq));
        var diffRatio = Math.Sqrt(diffSq / Math.Max(1e-12, drySq));

        var isBypassed = diffRatio < 0.01 && tailRmsRatio < 0.01;
        string category;
        if (isBypassed) category = "bypass-or-subtle";
        else if (tailRmsRatio > 0.035) category = "reverb-or-delay";
        else if (stereoDiffRatio > 0.12) category = "modulation-or-widener";
        else if (crestChangeDb < -2.0) category = "dynamics-compressor-or-limiter";
        else if (Math.Abs(lowBoostDb - highBoostDb) > 3.0 || Math.Abs(lowBoostDb) > 3.0 || Math.Abs(highBoostDb) > 3.0) category = "eq-or-filter";
        else if (Math.Abs(gainChangeDb) > 1.5) category = "gain-or-saturation";
        else category = "color-or-saturation";

        return new EffectSoundProfile(
            category,
            false,
            isBypassed,
            Math.Round(gainChangeDb, 2),
            Math.Round(tailRmsRatio, 4),
            Math.Round(crestChangeDb, 2),
            Math.Round(lowBoostDb, 2),
            Math.Round(highBoostDb, 2),
            Math.Round(stereoDiffRatio, 4));
    }

    private static string ComputeAudioHash(float[] mono)
    {
        unchecked
        {
            ulong hash = 14695981039346656037UL;
            var step = Math.Max(1, mono.Length / 256);
            for (var i = 0; i < mono.Length; i += step)
            {
                var q = (int)Math.Round(mono[i] * 1000f);
                hash ^= (uint)q;
                hash *= 1099511628211UL;
            }
            return hash.ToString("x16");
        }
    }
}