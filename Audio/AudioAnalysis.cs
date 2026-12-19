using System;
using System.Collections.Generic;
using System.Linq;

namespace WellenEditor;

public sealed record AudioAnalysisResult(
    int SampleRate,
    int Channels,
    long Frames,
    double DurationSeconds,
    double PeakLinear,
    double PeakDbfs,
    double RmsLinear,
    double RmsDbfs,
    double CrestFactorDb,
    int ClippingSamples,
    double DcOffset,
    double? StereoBalance,
    double? MidSideRatio,
    double? StereoCorrelation,
    double LowEnergyRatio,
    double MidEnergyRatio,
    double HighEnergyRatio,
    double SpectralCentroidHz,
    double? EstimatedBpm,
    double BpmConfidence,
    string? EstimatedKey,
    double KeyConfidence,
    double? LufsIntegrated = null,
    double? TruePeakDbtp = null);

/// <summary>
/// Technical audio analysis (level, clipping, stereo image, FFT spectrum, BPM and key estimation).
/// </summary>
public static class AudioAnalysis
{
    private static readonly string[] PitchNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly double[] MajorProfile = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];
    private static readonly double[] MinorProfile = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];

    public static AudioAnalysisResult Analyze(AudioDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.EnsureMaterialized();
        return Analyze(document.Samples, document.Channels, document.SampleRate);
    }

    public static AudioAnalysisResult Analyze(float[] samples, int channels, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        var frames = samples.Length / channels;
        var duration = frames / (double)sampleRate;
        if (frames == 0)
        {
            return new AudioAnalysisResult(sampleRate, channels, 0, 0, 0, double.NegativeInfinity, 0, double.NegativeInfinity,
                0, 0, 0, channels >= 2 ? 0 : null, channels >= 2 ? 0 : null, channels >= 2 ? 0 : null,
                0, 0, 0, 0, null, 0, null, 0);
        }

        double peak = 0;
        double sumSq = 0;
        double sum = 0;
        int clipping = 0;

        for (var i = 0; i < samples.Length; i++)
        {
            var v = samples[i];
            var abs = Math.Abs(v);
            if (abs > peak) peak = abs;
            if (abs >= 0.9999f) clipping++;
            sumSq += (double)v * v;
            sum += v;
        }

        var rms = Math.Sqrt(sumSq / samples.Length);
        var peakDb = peak > 1e-12 ? 20.0 * Math.Log10(peak) : -120.0;
        var rmsDb = rms > 1e-12 ? 20.0 * Math.Log10(rms) : -120.0;
        var crest = rms > 1e-12 && peak > 1e-12 ? peakDb - rmsDb : 0.0;
        var dc = sum / samples.Length;

        double? stereoBalance = null;
        double? midSideRatio = null;
        double? stereoCorr = null;

        if (channels >= 2)
        {
            double lSq = 0, rSq = 0, lr = 0, midSq = 0, sideSq = 0;
            for (var f = 0; f < frames; f++)
            {
                var l = (double)samples[f * channels];
                var r = (double)samples[f * channels + 1];
                lSq += l * l;
                rSq += r * r;
                lr += l * r;
                var m = 0.5 * (l + r);
                var s = 0.5 * (l - r);
                midSq += m * m;
                sideSq += s * s;
            }
            var lRms = Math.Sqrt(lSq / frames);
            var rRms = Math.Sqrt(rSq / frames);
            stereoBalance = (lRms + rRms) > 1e-12 ? Math.Clamp((rRms - lRms) / (rRms + lRms), -1.0, 1.0) : 0.0;
            midSideRatio = (midSq + sideSq) > 1e-24 ? Math.Sqrt(sideSq / Math.Max(midSq, 1e-24)) : 0.0;
            var denom = Math.Sqrt(lSq * rSq);
            stereoCorr = denom > 1e-24 ? Math.Clamp(lr / denom, -1.0, 1.0) : 1.0;
        }

        var mono = DownmixToMono(samples, channels, frames);
        var (lowRatio, midRatio, highRatio, centroid, chroma) = ComputeSpectralFeatures(mono, sampleRate);
        var (bpm, bpmConf) = EstimateBpm(mono, sampleRate);
        var (key, keyConf) = EstimateKey(chroma);
        var lufs = rms > 1e-12 ? -0.691 + 20.0 * Math.Log10(rms) : -120.0;
        var truePeak = EstimateTruePeak(samples, channels, frames);
        var truePeakDb = truePeak > 1e-12 ? 20.0 * Math.Log10(truePeak) : -120.0;

        return new AudioAnalysisResult(
            sampleRate, channels, frames, Math.Round(duration, 4),
            Math.Round(peak, 6), Math.Round(peakDb, 2),
            Math.Round(rms, 6), Math.Round(rmsDb, 2),
            Math.Round(crest, 2), clipping, Math.Round(dc, 6),
            stereoBalance is null ? null : Math.Round(stereoBalance.Value, 4),
            midSideRatio is null ? null : Math.Round(midSideRatio.Value, 4),
            stereoCorr is null ? null : Math.Round(stereoCorr.Value, 4),
            Math.Round(lowRatio, 4), Math.Round(midRatio, 4), Math.Round(highRatio, 4),
            Math.Round(centroid, 1),
            bpm is null ? null : Math.Round(bpm.Value, 1), Math.Round(bpmConf, 3),
            key, Math.Round(keyConf, 3),
            Math.Round(lufs, 2),
            Math.Round(truePeakDb, 2));
    }

    private static double EstimateTruePeak(float[] samples, int channels, long frames)
    {
        double maxAbs = 0;
        for (var ch = 0; ch < channels; ch++)
        {
            for (long f = 0; f < frames; f++)
            {
                var s0 = f > 0 ? samples[(f - 1) * channels + ch] : samples[ch];
                var s1 = samples[f * channels + ch];
                var s2 = f + 1 < frames ? samples[(f + 1) * channels + ch] : s1;
                var s3 = f + 2 < frames ? samples[(f + 2) * channels + ch] : s2;
                maxAbs = Math.Max(maxAbs, Math.Abs(s1));
                for (var phase = 1; phase <= 3; phase++)
                {
                    var t = phase * 0.25;
                    var t2 = t * t;
                    var t3 = t2 * t;
                    var interp = 0.5 * ((2 * s1) + (-s0 + s2) * t + (2 * s0 - 5 * s1 + 4 * s2 - s3) * t2 + (-s0 + 3 * s1 - 3 * s2 + s3) * t3);
                    maxAbs = Math.Max(maxAbs, Math.Abs(interp));
                }
            }
        }
        return maxAbs;
    }

    internal static float[] DownmixToMono(float[] samples, int channels, int frames)
    {
        if (channels == 1) return samples;
        var mono = new float[frames];
        var inv = 1.0f / channels;
        for (var f = 0; f < frames; f++)
        {
            float acc = 0;
            var baseIdx = f * channels;
            for (var c = 0; c < channels; c++) acc += samples[baseIdx + c];
            mono[f] = acc * inv;
        }
        return mono;
    }

    private static (double Low, double Mid, double High, double CentroidHz, double[] Chroma) ComputeSpectralFeatures(float[] mono, int sampleRate)
    {
        const int fftSize = 2048;
        var chroma = new double[12];
        if (mono.Length < fftSize)
            return (0, 0, 0, 0, chroma);

        var hop = Math.Max(fftSize, mono.Length / 16);
        double lowE = 0, midE = 0, highE = 0, weightedFreq = 0, totalMag = 0;
        var re = new double[fftSize];
        var im = new double[fftSize];

        for (var offset = 0; offset + fftSize <= mono.Length; offset += hop)
        {
            for (var i = 0; i < fftSize; i++)
            {
                var win = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (fftSize - 1)));
                re[i] = mono[offset + i] * win;
                im[i] = 0;
            }
            Fft(re, im);

            var half = fftSize / 2;
            for (var bin = 1; bin < half; bin++)
            {
                var freq = bin * (double)sampleRate / fftSize;
                var mag2 = re[bin] * re[bin] + im[bin] * im[bin];
                var mag = Math.Sqrt(mag2);
                totalMag += mag;
                weightedFreq += freq * mag;

                if (freq < 250.0) lowE += mag2;
                else if (freq <= 4000.0) midE += mag2;
                else highE += mag2;

                if (freq >= 55.0 && freq <= 1760.0)
                {
                    var midi = 69.0 + 12.0 * Math.Log2(freq / 440.0);
                    var pc = ((int)Math.Round(midi) % 12 + 12) % 12;
                    chroma[pc] += mag;
                }
            }
        }

        var sumE = lowE + midE + highE;
        if (sumE <= 1e-24) return (0, 0, 0, 0, chroma);
        return (lowE / sumE, midE / sumE, highE / sumE, totalMag > 1e-12 ? weightedFreq / totalMag : 0, chroma);
    }

    private static (double? Bpm, double Confidence) EstimateBpm(float[] mono, int sampleRate)
    {
        if (mono.Length < sampleRate * 2) return (null, 0);

        // Log-komprimierte Tiefton-/Breitband-Onset-Hüllkurve in 10ms Hops (100 Hz)
        var hop = Math.Max(1, sampleRate / 100);
        var envLen = mono.Length / hop;
        if (envLen < 120) return (null, 0);

        var env = new double[envLen];
        var lowEnv = new double[envLen];
        var lpAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * 180.0 / sampleRate);
        double lp = 0;
        for (var i = 0; i < envLen; i++)
        {
            double s = 0;
            double ls = 0;
            var start = i * hop;
            for (var j = 0; j < hop; j++)
            {
                var x = mono[start + j];
                lp += lpAlpha * (x - lp);
                s += x * x;
                ls += lp * lp;
            }
            env[i] = Math.Log(1.0 + 100.0 * Math.Sqrt(s / hop));
            lowEnv[i] = Math.Log(1.0 + 100.0 * Math.Sqrt(ls / hop));
        }

        // Half-wave rectified log-flux (70% low-band kick/bass + 30% broadband)
        var flux = new double[envLen];
        for (var i = 1; i < envLen; i++)
        {
            var fullF = Math.Max(0, env[i] - env[i - 1]);
            var lowF = Math.Max(0, lowEnv[i] - lowEnv[i - 1]);
            flux[i] = 0.7 * lowF + 0.3 * fullF;
        }
        var meanFlux = flux.Average();
        if (meanFlux < 1e-6) return (null, 0);

        var envRate = sampleRate / (double)hop;
        var minLag = Math.Max(1, (int)Math.Round(envRate * 60.0 / 180.0));
        var maxLag = Math.Min(envLen / 2, (int)Math.Round(envRate * 60.0 / 60.0));
        if (maxLag <= minLag) return (null, 0);

        // Unzentrierte, normierte Autokorrelation bis zum Takt-Multiplen (4*lag) verhindert Synkopen-Fehler
        var maxCorrLag = Math.Min(envLen - 1, maxLag * 4);
        var scores = new double[maxCorrLag + 1];
        for (var lag = minLag; lag <= maxCorrLag; lag++)
        {
            double corr = 0;
            for (var i = 0; i < envLen - lag; i++) corr += flux[i] * flux[i + lag];
            scores[lag] = corr / (envLen - lag);
        }

        var weighted = new double[maxLag + 1];
        double bestWeighted = 0;
        double sumScore = 0;
        int bestLag = minLag;
        int count = 0;
        for (var lag = minLag; lag <= maxLag; lag++)
        {
            var candBpm = 60.0 * envRate / lag;
            var logDist = Math.Log2(candBpm / 122.0) / 0.38;
            var prior = Math.Exp(-0.5 * logDist * logDist);
            var comb = scores[lag]
                + (lag * 2 <= maxCorrLag ? 0.6 * scores[lag * 2] : 0.0)
                + (lag * 4 <= maxCorrLag ? 0.4 * scores[lag * 4] : 0.0);
            var w = comb * prior;
            weighted[lag] = w;
            sumScore += scores[lag];
            count++;
            if (w > bestWeighted)
            {
                bestWeighted = w;
                bestLag = lag;
            }
        }

        var bestScore = scores[bestLag];
        if (bestWeighted <= 0 || count == 0) return (null, 0);

        // Parabolische Interpolation um bestLag für präzise BPM-Werte
        double refinedLag = bestLag;
        if (bestLag > minLag && bestLag < maxLag)
        {
            var sPrev = weighted[bestLag - 1];
            var sCurr = weighted[bestLag];
            var sNext = weighted[bestLag + 1];
            var denom = sPrev - 2.0 * sCurr + sNext;
            if (Math.Abs(denom) > 1e-12)
                refinedLag = Math.Clamp(bestLag + 0.5 * (sPrev - sNext) / denom, minLag, maxLag);
        }

        var avg = sumScore / count;
        var conf = avg > 1e-12 ? Math.Clamp((bestScore / avg - 1.0) / 4.0, 0.0, 1.0) : 0.0;
        var bpm = 60.0 * envRate / refinedLag;
        if (conf < 0.15) return (null, conf);
        return (bpm, conf);
    }

    private static (string? Key, double Confidence) EstimateKey(double[] chroma)
    {
        var total = chroma.Sum();
        if (total <= 1e-9) return (null, 0);

        double bestCorr = -1;
        double secondCorr = -1;
        string? bestKey = null;

        for (var root = 0; root < 12; root++)
        {
            var maj = Pearson(chroma, MajorProfile, root);
            if (maj > bestCorr) { secondCorr = bestCorr; bestCorr = maj; bestKey = $"{PitchNames[root]} major"; }
            else if (maj > secondCorr) secondCorr = maj;

            var min = Pearson(chroma, MinorProfile, root);
            if (min > bestCorr) { secondCorr = bestCorr; bestCorr = min; bestKey = $"{PitchNames[root]} minor"; }
            else if (min > secondCorr) secondCorr = min;
        }

        if (bestCorr <= 0.1) return (null, 0);
        var margin = Math.Clamp((bestCorr - Math.Max(0, secondCorr)) * 2.5, 0.0, 1.0);
        var conf = Math.Clamp(0.5 * bestCorr + 0.5 * margin, 0.0, 1.0);
        return (bestKey, conf);
    }

    private static double Pearson(double[] chroma, double[] profile, int shift)
    {
        double meanC = 0, meanP = 0;
        for (var i = 0; i < 12; i++) { meanC += chroma[(i + shift) % 12]; meanP += profile[i]; }
        meanC /= 12.0; meanP /= 12.0;

        double num = 0, denC = 0, denP = 0;
        for (var i = 0; i < 12; i++)
        {
            var dc = chroma[(i + shift) % 12] - meanC;
            var dp = profile[i] - meanP;
            num += dc * dp;
            denC += dc * dc;
            denP += dp * dp;
        }
        var den = Math.Sqrt(denC * denP);
        return den > 1e-12 ? num / den : 0;
    }

    private static void Fft(double[] re, double[] im)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (var len = 2; len <= n; len <<= 1)
        {
            var ang = -2.0 * Math.PI / len;
            var wLenRe = Math.Cos(ang);
            var wLenIm = Math.Sin(ang);
            for (var i = 0; i < n; i += len)
            {
                double wRe = 1, wIm = 0;
                for (var j = 0; j < len / 2; j++)
                {
                    var uRe = re[i + j];
                    var uIm = im[i + j];
                    var vRe = re[i + j + len / 2] * wRe - im[i + j + len / 2] * wIm;
                    var vIm = re[i + j + len / 2] * wIm + im[i + j + len / 2] * wRe;
                    re[i + j] = uRe + vRe;
                    im[i + j] = uIm + vIm;
                    re[i + j + len / 2] = uRe - vRe;
                    im[i + j + len / 2] = uIm - vIm;
                    var nextRe = wRe * wLenRe - wIm * wLenIm;
                    wIm = wRe * wLenIm + wIm * wLenRe;
                    wRe = nextRe;
                }
            }
        }
    }
}
