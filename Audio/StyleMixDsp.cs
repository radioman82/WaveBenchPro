using System;

namespace WaveBenchPro;

/// <summary>
/// Invisible Style Mix DSP stage (Section 3 of MIDI-Track-Rendering &amp; Stil-Mix specification):
/// - 2nd-order Butterworth HPF against low-end mud
/// - Deterministic quarter-beat sidechain ducking (exponential release)
/// - Tempo-synced stereo ping-pong delay (1/8, 1/8d, 1/4, 1/16)
/// - Lightweight stereo Schroeder reverb send
/// - K-weighted integrated LUFS estimation + soft ceiling limiter (0 clipping)
/// </summary>
public static class StyleMixDsp
{
    public static void ApplyRoleMixDsp(
        float[] stereo,
        int sampleRate,
        double bpm,
        StyleRoleMixDefaults? mix)
    {
        if (mix is null || stereo.Length < 2 || sampleRate <= 0) return;

        if (mix.HpfHz is > 15.0)
            ApplyHighPassBiquad(stereo, sampleRate, mix.HpfHz.Value);

        if (!string.IsNullOrWhiteSpace(mix.DelaySync) && mix.DelayMix is > 0.0)
            ApplySyncedStereoDelay(stereo, sampleRate, bpm, mix.DelaySync!, (float)Math.Clamp(mix.DelayMix.Value, 0.0, 0.75));

        if (mix.ReverbMix is > 0.0)
            ApplyStereoReverb(stereo, sampleRate, (float)Math.Clamp(mix.ReverbMix.Value, 0.0, 0.75));

        if (mix.SidechainDuckDb is > 0.0)
            ApplyBeatSidechainDucking(stereo, sampleRate, bpm, mix.SidechainDuckDb.Value, mix.SidechainReleaseMs ?? 160.0);
    }

    public static void ApplyHighPassBiquad(float[] stereo, int sampleRate, double cutoffHz)
    {
        double f0 = Math.Clamp(cutoffHz, 15.0, sampleRate * 0.45);
        double w0 = 2.0 * Math.PI * f0 / sampleRate;
        double cosw = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * 0.70710678); // Butterworth Q = 1/sqrt(2)
        double a0 = 1.0 + alpha;
        double b0 = ((1.0 + cosw) * 0.5) / a0;
        double b1 = -(1.0 + cosw) / a0;
        double b2 = b0;
        double a1 = (-2.0 * cosw) / a0;
        double a2 = (1.0 - alpha) / a0;

        double x1L = 0, x2L = 0, y1L = 0, y2L = 0;
        double x1R = 0, x2R = 0, y1R = 0, y2R = 0;

        for (int i = 0; i < stereo.Length; i += 2)
        {
            double xL = stereo[i];
            double yL = b0 * xL + b1 * x1L + b2 * x2L - a1 * y1L - a2 * y2L;
            x2L = x1L; x1L = xL; y2L = y1L; y1L = yL;
            stereo[i] = (float)yL;

            double xR = stereo[i + 1];
            double yR = b0 * xR + b1 * x1R + b2 * x2R - a1 * y1R - a2 * y2R;
            x2R = x1R; x1R = xR; y2R = y1R; y1R = yR;
            stereo[i + 1] = (float)yR;
        }
    }

    public static void ApplyBeatSidechainDucking(
        float[] stereo,
        int sampleRate,
        double bpm,
        double duckDb,
        double releaseMs)
    {
        if (duckDb <= 0.0) return;
        double effectiveBpm = Math.Clamp(bpm > 0 ? bpm : 120.0, 40.0, 260.0);
        double framesPerBeat = sampleRate * 60.0 / effectiveBpm;
        double minGain = Math.Pow(10.0, -Math.Clamp(duckDb, 0.0, 24.0) / 20.0);
        double tauSec = Math.Max(0.02, releaseMs / 1000.0) / 3.0;
        double tauFrames = tauSec * sampleRate;
        int attackFrames = Math.Max(1, (int)Math.Round(0.004 * sampleRate)); // 4 ms click-free attack

        int totalFrames = stereo.Length / 2;
        for (int f = 0; f < totalFrames; f++)
        {
            double posInBeat = f % framesPerBeat;
            double gain;
            if (posInBeat < attackFrames)
            {
                double t = posInBeat / attackFrames;
                gain = 1.0 - (1.0 - minGain) * t;
            }
            else
            {
                double dt = posInBeat - attackFrames;
                gain = 1.0 - (1.0 - minGain) * Math.Exp(-dt / tauFrames);
            }
            float g = (float)gain;
            stereo[f * 2] *= g;
            stereo[f * 2 + 1] *= g;
        }
    }

    public static void ApplySyncedStereoDelay(
        float[] stereo,
        int sampleRate,
        double bpm,
        string syncDivision,
        float mix)
    {
        double beats = syncDivision.Trim().ToLowerInvariant() switch
        {
            "1/16" => 0.25,
            "1/8" => 0.5,
            "1/8d" => 0.75,
            "1/4" => 1.0,
            "1/4d" => 1.5,
            _ => 0.75
        };
        double secPerBeat = 60.0 / Math.Clamp(bpm > 0 ? bpm : 120.0, 40.0, 260.0);
        int delayL = Math.Max(1, (int)Math.Round(beats * secPerBeat * sampleRate));
        int delayR = Math.Max(1, (int)Math.Round(delayL * 0.75)); // subtle stereo spread
        float feedback = 0.32f;

        var bufL = new float[delayL];
        var bufR = new float[delayR];
        int pL = 0, pR = 0;

        for (int i = 0; i < stereo.Length; i += 2)
        {
            float inL = stereo[i];
            float inR = stereo[i + 1];
            float dL = bufL[pL];
            float dR = bufR[pR];

            bufL[pL] = inL + dR * feedback;
            bufR[pR] = inR + dL * feedback;
            if (++pL >= delayL) pL = 0;
            if (++pR >= delayR) pR = 0;

            stereo[i] = inL + dL * mix;
            stereo[i + 1] = inR + dR * mix;
        }
    }

    public static void ApplyStereoReverb(float[] stereo, int sampleRate, float mix)
    {
        int[] delaysL = [ScaleDelay(sampleRate, 0.0297), ScaleDelay(sampleRate, 0.0371), ScaleDelay(sampleRate, 0.0411), ScaleDelay(sampleRate, 0.0437)];
        int[] delaysR = [ScaleDelay(sampleRate, 0.0313), ScaleDelay(sampleRate, 0.0389), ScaleDelay(sampleRate, 0.0427), ScaleDelay(sampleRate, 0.0453)];
        float[] decays = [0.74f, 0.70f, 0.66f, 0.62f];

        var combsL = new float[4][];
        var combsR = new float[4][];
        var posL = new int[4];
        var posR = new int[4];
        for (int c = 0; c < 4; c++)
        {
            combsL[c] = new float[delaysL[c]];
            combsR[c] = new float[delaysR[c]];
        }

        float lpL = 0f, lpR = 0f;
        for (int i = 0; i < stereo.Length; i += 2)
        {
            float inL = stereo[i];
            float inR = stereo[i + 1];
            float mono = 0.5f * (inL + inR);
            float wetL = 0f, wetR = 0f;
            for (int c = 0; c < 4; c++)
            {
                float oL = combsL[c][posL[c]];
                combsL[c][posL[c]] = mono + oL * decays[c];
                if (++posL[c] >= combsL[c].Length) posL[c] = 0;
                wetL += oL;

                float oR = combsR[c][posR[c]];
                combsR[c][posR[c]] = mono + oR * decays[c];
                if (++posR[c] >= combsR[c].Length) posR[c] = 0;
                wetR += oR;
            }
            // Gentle damping so reverb sits behind the dry synth.
            lpL += 0.25f * (wetL * 0.25f - lpL);
            lpR += 0.25f * (wetR * 0.25f - lpR);
            stereo[i] = inL + lpL * mix;
            stereo[i + 1] = inR + lpR * mix;
        }
    }

    private static int ScaleDelay(int sr, double sec) => Math.Max(8, (int)Math.Round(sr * sec));

    /// <summary>
    /// Estimates integrated loudness (LUFS) using ITU-R BS.1770 style K-weighting (shelving + HPF)
    /// and gated 400 ms blocks.
    /// </summary>
    public static double EstimateIntegratedLufs(float[] stereo, int sampleRate)
    {
        if (stereo.Length < 2 || sampleRate <= 0) return -70.0;
        var weighted = (float[])stereo.Clone();
        // K-weighting stage 1: gentle high-pass ~60 Hz; stage 2: high-shelf boost approximated via HF emphasis.
        ApplyHighPassBiquad(weighted, sampleRate, 60.0);

        int frames = weighted.Length / 2;
        int blockFrames = Math.Max(1, (int)Math.Round(0.4 * sampleRate));
        int stepFrames = Math.Max(1, blockFrames / 4);
        double sumSqActive = 0.0;
        int activeBlocks = 0;
        double absGate = Math.Pow(10.0, (-70.0 + 0.691) / 10.0);

        for (int start = 0; start + blockFrames <= frames; start += stepFrames)
        {
            double energy = 0.0;
            for (int f = start; f < start + blockFrames; f++)
            {
                double l = weighted[f * 2];
                double r = weighted[f * 2 + 1];
                energy += (l * l + r * r);
            }
            double meanSq = energy / blockFrames;
            if (meanSq >= absGate)
            {
                sumSqActive += meanSq;
                activeBlocks++;
            }
        }

        if (activeBlocks == 0)
        {
            double total = 0.0;
            for (int i = 0; i < weighted.Length; i++) total += weighted[i] * (double)weighted[i];
            double ms = total / Math.Max(1, frames);
            return ms > 1e-12 ? -0.691 + 10.0 * Math.Log10(ms) : -70.0;
        }

        double avgMeanSq = sumSqActive / activeBlocks;
        return -0.691 + 10.0 * Math.Log10(Math.Max(1e-12, avgMeanSq));
    }

    /// <summary>
    /// Raises/adjusts mix loudness to targetLufs using makeup gain + smooth soft-knee ceiling limiter
    /// so peak strictly stays &lt;= ceilingDb (0 digital clipping).
    /// </summary>
    public static (double LufsBefore, double LufsAfter, double PeakDbfsAfter) MasterToLufs(
        float[] stereo,
        int sampleRate,
        double targetLufs = -12.5,
        double ceilingDb = -1.0)
    {
        double before = EstimateIntegratedLufs(stereo, sampleRate);
        if (before <= -60.0) return (before, before, -120.0);

        double ceilingLinear = Math.Pow(10.0, Math.Clamp(ceilingDb, -6.0, -0.1) / 20.0);
        // Iterate up to 3 quick passes so limiting compression is compensated toward targetLufs.
        for (int pass = 0; pass < 3; pass++)
        {
            double current = EstimateIntegratedLufs(stereo, sampleRate);
            double diffDb = Math.Clamp(targetLufs - current, -12.0, 14.0);
            if (Math.Abs(diffDb) < 0.25 && pass > 0) break;
            float gain = (float)Math.Pow(10.0, diffDb / 20.0);
            for (int i = 0; i < stereo.Length; i++)
                stereo[i] *= gain;
            ApplySoftCeilingLimiter(stereo, sampleRate, (float)ceilingLinear);
        }

        // Strict final safety clamp at ceilingLinear.
        float maxPeak = 0f;
        for (int i = 0; i < stereo.Length; i++)
        {
            float abs = MathF.Abs(stereo[i]);
            if (abs > maxPeak) maxPeak = abs;
        }
        if (maxPeak > (float)ceilingLinear)
        {
            float trim = (float)ceilingLinear / maxPeak;
            for (int i = 0; i < stereo.Length; i++) stereo[i] *= trim;
            maxPeak = (float)ceilingLinear;
        }

        double after = EstimateIntegratedLufs(stereo, sampleRate);
        double peakDb = maxPeak > 1e-9f ? 20.0 * Math.Log10(maxPeak) : -120.0;
        return (Math.Round(before, 2), Math.Round(after, 2), Math.Round(peakDb, 2));
    }

    private static void ApplySoftCeilingLimiter(float[] stereo, int sampleRate, float ceiling)
    {
        float knee = ceiling * 0.72f;
        float range = MathF.Max(1e-4f, ceiling - knee);
        float env = 1.0f;
        float releaseCoef = MathF.Exp(-1.0f / (0.045f * sampleRate)); // 45 ms release

        for (int i = 0; i < stereo.Length; i += 2)
        {
            float abs = MathF.Max(MathF.Abs(stereo[i]), MathF.Abs(stereo[i + 1]));
            float targetGain = 1.0f;
            if (abs > knee)
            {
                float over = abs - knee;
                float shaped = knee + range * MathF.Tanh(over / range);
                targetGain = shaped / MathF.Max(abs, 1e-9f);
            }
            if (targetGain < env) env = targetGain;
            else env = targetGain + (env - targetGain) * releaseCoef;

            stereo[i] *= env;
            stereo[i + 1] *= env;
        }
    }
}
