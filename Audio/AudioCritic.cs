using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WaveBenchPro;

public sealed record BandEnergyRatios(
    double Sub20To120Hz,
    double Mid250To2000Hz,
    double High6000To16000Hz);

public sealed record AudioCriticDspResult(
    double DurationSec,
    int SampleRate,
    double PeakDbfs,
    double RmsDbfs,
    double Lufs,
    bool Clipping,
    bool HasNanOrInf,
    bool IsSilent,
    bool TailCut,
    double? EstimatedBpm,
    double? FourOnTheFloorScore,
    double SpectralCentroidHz,
    BandEnergyRatios BandEnergyRatio,
    string? EstimatedKey = null,
    double? KeyConfidence = null,
    double? GridDriftMs = null,
    double? SectionLufsDeltaDb = null);

public sealed record LowEndMaskingResult(
    double Kick60To120RmsDb,
    double Bass60To120RmsDb,
    double OverlapRatio,
    double PhaseCorrelation,
    bool IsMasking,
    string Summary);

public sealed record ClapTagMatch(string Tag, double Score);

public sealed record ClapCritiqueResult(
    bool Available,
    string? Model,
    string? Device,
    IReadOnlyList<ClapTagMatch> TopMatches,
    IReadOnlyList<string> ForbiddenHits,
    double? RequiredScoreAvg,
    double? ForbiddenScoreAvg,
    string? Reason = null,
    string? SetupHint = null)
{
    public static ClapCritiqueResult Unavailable(string reason, string? setupHint = null) =>
        new(false, null, null, Array.Empty<ClapTagMatch>(), Array.Empty<string>(), null, null, reason, setupHint);
}

public sealed record AudioCriticRequest(
    string Mode = "master",
    string? ExpectedRole = null,
    string? TargetGenre = null,
    double? TargetBpm = null,
    IReadOnlyList<string>? RequiredTags = null,
    IReadOnlyList<string>? ForbiddenTags = null,
    bool EnableAudioLlm = false,
    string? TargetKey = null,
    double? MaxGridDriftMs = null,
    double? MinSectionLufsDeltaDb = null);

public sealed record AudioCriticReport(
    bool Pass,
    double Confidence,
    string Mode,
    string? ExpectedRole,
    string? TargetGenre,
    AudioCriticDspResult Dsp,
    ClapCritiqueResult Clap,
    IReadOnlyList<string> Issues,
    IReadOnlyList<string> SuggestedActions,
    bool CacheHit = false,
    bool AudioLlmEnabled = false,
    string? AudioLlmNote = null);

/// <summary>
/// Pure C# Stage-1 DSP audio critic (hygiene, spectral bands, 4-on-the-floor rhythm alignment,
/// role plausibility) plus merger for optional Stage-2 CLAP semantic scores.
/// </summary>
public static class AudioCritic
{
    public const double FourOnTheFloorPassThreshold = 0.70;
    public const double KickSubMinRatio = 0.30;
    public const double HatHighMinRatio = 0.20;
    public const double SnareMidHighMinRatio = 0.35;
    public const double StemMaxSubRatio = 0.80;
    public const double StemMinMidHighRatio = 0.12;
    public const double MasterMaxSubRatio = 0.82;
    public const double ClapForbiddenMargin = 0.05;

    public static string ComputeFileSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static string ComputeCacheKey(string audioFileSha256, AudioCriticRequest request, string clapModelId)
    {
        var reqTags = string.Join("|", (request.RequiredTags ?? Array.Empty<string>()).Select(t => t.Trim().ToLowerInvariant()).OrderBy(t => t, StringComparer.Ordinal));
        var forbTags = string.Join("|", (request.ForbiddenTags ?? Array.Empty<string>()).Select(t => t.Trim().ToLowerInvariant()).OrderBy(t => t, StringComparer.Ordinal));
        var payload = string.Join("\n",
            "dsp-v3",
            audioFileSha256,
            (request.Mode ?? "master").Trim().ToLowerInvariant(),
            (request.ExpectedRole ?? string.Empty).Trim().ToLowerInvariant(),
            (request.TargetGenre ?? string.Empty).Trim().ToLowerInvariant(),
            request.TargetBpm?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            (request.TargetKey ?? string.Empty).Trim().ToLowerInvariant(),
            request.MaxGridDriftMs?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            request.MinSectionLufsDeltaDb?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            reqTags,
            forbTags,
            clapModelId ?? string.Empty);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }

    public static AudioCriticDspResult AnalyzeDsp(float[] samples, int channels, int sampleRate, double? targetBpm = null)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        bool hasNanOrInf = false;
        double peak = 0;
        double sumSq = 0;
        var safeSamples = samples;
        for (int i = 0; i < samples.Length; i++)
        {
            float v = samples[i];
            if (!float.IsFinite(v))
            {
                hasNanOrInf = true;
                if (ReferenceEquals(safeSamples, samples)) safeSamples = (float[])samples.Clone();
                safeSamples[i] = 0f;
                continue;
            }
            double abs = Math.Abs(v);
            if (abs > peak) peak = abs;
            sumSq += abs * abs;
        }

        int frames = safeSamples.Length / channels;
        double duration = frames / (double)sampleRate;
        if (frames == 0)
        {
            return new AudioCriticDspResult(
                0, sampleRate, -120, -120, -120,
                Clipping: false, HasNanOrInf: hasNanOrInf, IsSilent: true, TailCut: false,
                EstimatedBpm: null, FourOnTheFloorScore: null, SpectralCentroidHz: 0,
                BandEnergyRatio: new BandEnergyRatios(0, 0, 0));
        }

        var analysis = AudioAnalysis.Analyze(safeSamples, channels, sampleRate);
        var mono = AudioAnalysis.DownmixToMono(safeSamples, channels, frames);
        var stereo = channels == 2 ? safeSamples : BuildStereoForLufs(mono);
        double lufs = StyleMixDsp.EstimateIntegratedLufs(stereo, sampleRate);
        if (!double.IsFinite(lufs)) lufs = -120;

        bool isSilent = analysis.RmsDbfs < SampleGate.SilenceThresholdDbfs || peak <= 1e-6;
        bool clipping = analysis.ClippingSamples > 0 || peak >= SampleGate.ClippingThresholdLinear;
        bool tailCut = DetectTailCut(mono, sampleRate, analysis.PeakDbfs);
        var bands = ComputeBandRatios(mono, sampleRate);
        double bpmForGrid = targetBpm is > 30 and < 300 ? targetBpm.Value : (analysis.EstimatedBpm ?? 120.0);
        double? fourOnFloor = duration >= 1.2 && !isSilent
            ? ComputeFourOnTheFloorScore(mono, sampleRate, bpmForGrid)
            : null;
        double? gridDriftMs = targetBpm is > 30 and < 300 && duration >= 1.0 && !isSilent
            ? ComputeGridDriftMs(mono, sampleRate, targetBpm.Value)
            : null;
        double? sectionLufsDelta = duration >= 2.0 && !isSilent
            ? ComputeSectionLufsDeltaDb(stereo, sampleRate)
            : null;

        return new AudioCriticDspResult(
            DurationSec: Math.Round(duration, 3),
            SampleRate: sampleRate,
            PeakDbfs: double.IsFinite(analysis.PeakDbfs) ? Math.Round(analysis.PeakDbfs, 2) : -120,
            RmsDbfs: double.IsFinite(analysis.RmsDbfs) ? Math.Round(analysis.RmsDbfs, 2) : -120,
            Lufs: Math.Round(lufs, 2),
            Clipping: clipping,
            HasNanOrInf: hasNanOrInf,
            IsSilent: isSilent,
            TailCut: tailCut,
            EstimatedBpm: analysis.EstimatedBpm,
            FourOnTheFloorScore: fourOnFloor.HasValue ? Math.Round(fourOnFloor.Value, 3) : null,
            SpectralCentroidHz: Math.Round(analysis.SpectralCentroidHz, 1),
            BandEnergyRatio: bands,
            EstimatedKey: analysis.EstimatedKey,
            KeyConfidence: analysis.KeyConfidence > 0 ? Math.Round(analysis.KeyConfidence, 3) : null,
            GridDriftMs: gridDriftMs.HasValue ? Math.Round(gridDriftMs.Value, 2) : null,
            SectionLufsDeltaDb: sectionLufsDelta.HasValue ? Math.Round(sectionLufsDelta.Value, 2) : null);
    }

    public static AudioCriticReport Evaluate(
        float[] samples,
        int channels,
        int sampleRate,
        AudioCriticRequest request,
        ClapCritiqueResult? clap = null)
    {
        var dsp = AnalyzeDsp(samples, channels, sampleRate, request.TargetBpm);
        return BuildReport(dsp, request, clap ?? ClapCritiqueResult.Unavailable("CLAP stage not executed."));
    }

    public static AudioCriticReport BuildReport(
        AudioCriticDspResult dsp,
        AudioCriticRequest request,
        ClapCritiqueResult clap)
    {
        var mode = (request.Mode ?? "master").Trim().ToLowerInvariant();
        var role = request.ExpectedRole?.Trim().ToLowerInvariant();
        var genre = request.TargetGenre?.Trim().ToLowerInvariant() ?? string.Empty;
        var reqTags = request.RequiredTags ?? Array.Empty<string>();

        var issues = new List<string>();
        var actions = new List<string>();

        // Universal hygiene checks
        if (dsp.HasNanOrInf)
        {
            issues.Add("Audio contains NaN or Infinity samples.");
            actions.Add("Check plugin/DSP chain for unstable filters or invalid state and re-render.");
        }
        if (dsp.IsSilent || dsp.DurationSec <= 0.01)
        {
            issues.Add($"Audio is silent or empty (RMS {dsp.RmsDbfs:0.0} dBFS).");
            actions.Add("Verify instrument preset, MIDI notes, gain, and mute state before re-rendering.");
        }
        if (dsp.Clipping)
        {
            issues.Add($"Audio clips at full scale (peak {dsp.PeakDbfs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} dBFS).");
            actions.Add("Reduce clip/track gain or lower limiter ceiling below -1.0 dBFS.");
        }

        if (mode == "oneshot")
        {
            if (dsp.TailCut)
            {
                issues.Add("One-shot tail appears abruptly cut off at the end.");
                actions.Add("Increase render tail length or apply a short fade-out (15–30 ms).");
            }
            EvaluateOneShotRole(dsp, role, issues, actions);
        }
        else if (mode == "drums_stem")
        {
            bool expectsFourOnFloor =
                genre.Contains("eurodance", StringComparison.Ordinal) ||
                genre.Contains("house", StringComparison.Ordinal) ||
                genre.Contains("techno", StringComparison.Ordinal) ||
                genre.Contains("trance", StringComparison.Ordinal) ||
                (role?.Contains("eurodance", StringComparison.Ordinal) == true) ||
                reqTags.Any(t => t.Contains("four on the floor", StringComparison.OrdinalIgnoreCase) ||
                                 t.Contains("4 on the floor", StringComparison.OrdinalIgnoreCase));

            if (expectsFourOnFloor && dsp.FourOnTheFloorScore is { } score && score < FourOnTheFloorPassThreshold)
            {
                issues.Add($"four_on_the_floor_score too low ({score:0.00} < {FourOnTheFloorPassThreshold:0.00}).");
                actions.Add("Swap drum kit/samples for a canonical 909/electronic kick and place kicks on beats 1, 2, 3, and 4.");
            }
            if (!dsp.IsSilent)
            {
                var b = dsp.BandEnergyRatio;
                if (b.Sub20To120Hz > StemMaxSubRatio)
                {
                    issues.Add($"Drum stem is overly sub-heavy/muddy (sub_20_120hz {b.Sub20To120Hz:0.00} > {StemMaxSubRatio:0.00}).");
                    actions.Add("Lower kick level or replace drum kit with punchier studio samples containing clear clap/snare and hi-hat presence.");
                }
                if (b.Mid250To2000Hz + b.High6000To16000Hz < StemMinMidHighRatio)
                {
                    issues.Add($"Drum stem lacks mid/high presence ({b.Mid250To2000Hz + b.High6000To16000Hz:0.00} < {StemMinMidHighRatio:0.00}).");
                    actions.Add("Raise snare/clap and offbeat hi-hats or swap dull samples for brighter electronic drums.");
                }
            }
        }
        else if (mode is "master" or "music_stem")
        {
            if (request.TargetBpm is > 30 and < 300 && dsp.EstimatedBpm is { } est && !dsp.IsSilent)
            {
                double diff = Math.Min(
                    Math.Abs(est - request.TargetBpm.Value),
                    Math.Min(Math.Abs(est * 2.0 - request.TargetBpm.Value), Math.Abs(est * 0.5 - request.TargetBpm.Value)));
                if (diff > 6.0)
                {
                    issues.Add($"Estimated tempo ({est:0.1} BPM) deviates from target ({request.TargetBpm.Value:0.1} BPM).");
                    actions.Add("Check clip duration scaling / project BPM and re-align tempo grid.");
                }
            }
            if (!dsp.IsSilent && mode == "master")
            {
                var b = dsp.BandEnergyRatio;
                if (b.Sub20To120Hz > MasterMaxSubRatio)
                {
                    issues.Add($"Master mix is overly sub-heavy/muddy (sub_20_120hz {b.Sub20To120Hz:0.00} > {MasterMaxSubRatio:0.00}).");
                    actions.Add("Reduce kick/bass sub-energy or add high-pass filtering and brighter upper-mid/high layers.");
                }
                if (b.Mid250To2000Hz + b.High6000To16000Hz < StemMinMidHighRatio)
                {
                    issues.Add($"Master mix lacks mid/high clarity ({b.Mid250To2000Hz + b.High6000To16000Hz:0.00} < {StemMinMidHighRatio:0.00}).");
                    actions.Add("Increase presence of snare/clap, hi-hats, stabs, and lead relative to kick/bass.");
                }
            }
        }

        // Extended Stage-1 checks: key/chroma fit, grid drift, and section loudness delta.
        if (!dsp.IsSilent && !string.IsNullOrWhiteSpace(request.TargetKey) &&
            !string.IsNullOrWhiteSpace(dsp.EstimatedKey) &&
            (dsp.KeyConfidence ?? 0.0) >= 0.45 &&
            !KeysMatch(request.TargetKey, dsp.EstimatedKey))
        {
            issues.Add($"Estimated key '{dsp.EstimatedKey}' (conf {dsp.KeyConfidence:0.00}) does not match target key '{request.TargetKey}'.");
            actions.Add($"Transpose melodic/bass MIDI notes or replace tonal samples to match '{request.TargetKey}'.");
        }
        if (!dsp.IsSilent && request.MaxGridDriftMs is > 0 &&
            dsp.GridDriftMs is { } drift && drift > request.MaxGridDriftMs.Value)
        {
            issues.Add($"Transient timing drift ({drift:0.1} ms) exceeds limit ({request.MaxGridDriftMs.Value:0.1} ms).");
            actions.Add("Quantize clips/MIDI onto the target BPM grid or verify sample start offsets.");
        }
        if (!dsp.IsSilent && request.MinSectionLufsDeltaDb is { } minDelta &&
            dsp.SectionLufsDeltaDb is { } secDelta && secDelta < minDelta)
        {
            issues.Add($"Section loudness lift ({secDelta:0.0} dB) is below target delta ({minDelta:0.0} dB).");
            actions.Add("Reduce pre-section energy (thin layers/lower gain) or boost chorus/drop arrangement density.");
        }

        // Stage-2 CLAP semantic merge
        if (clap.Available)
        {
            if (clap.ForbiddenHits.Count > 0)
            {
                issues.Add($"Forbidden tags dominate: {string.Join(", ", clap.ForbiddenHits)}.");
                actions.Add("Replace offending sample/preset or remove out-of-style percussion/instruments.");
            }
            if (clap.RequiredScoreAvg.HasValue && clap.ForbiddenScoreAvg.HasValue &&
                clap.ForbiddenScoreAvg.Value > clap.RequiredScoreAvg.Value + ClapForbiddenMargin &&
                clap.ForbiddenHits.Count == 0)
            {
                issues.Add($"Forbidden tag similarity ({clap.ForbiddenScoreAvg.Value:0.00}) exceeds required tags ({clap.RequiredScoreAvg.Value:0.00}).");
                actions.Add("Swap preset/kit toward target style characteristics.");
            }
        }

        bool pass = issues.Count == 0;
        double confidence = ComputeConfidence(dsp, clap, pass);
        string? llmNote = request.EnableAudioLlm
            ? "Stage-3 Audio-LLM analysis uses configured local IAudioAnalyzer manifests (openai-http / cli-process); no model is bundled or called automatically."
            : null;

        return new AudioCriticReport(
            Pass: pass,
            Confidence: Math.Round(confidence, 2),
            Mode: mode,
            ExpectedRole: request.ExpectedRole,
            TargetGenre: request.TargetGenre,
            Dsp: dsp,
            Clap: clap,
            Issues: issues,
            SuggestedActions: actions.Distinct(StringComparer.Ordinal).ToList(),
            AudioLlmEnabled: request.EnableAudioLlm,
            AudioLlmNote: llmNote);
    }

    private static void EvaluateOneShotRole(AudioCriticDspResult dsp, string? role, List<string> issues, List<string> actions)
    {
        if (string.IsNullOrWhiteSpace(role) || dsp.IsSilent) return;
        var b = dsp.BandEnergyRatio;
        if (role is "kick" or "bd" or "bassdrum")
        {
            if (b.Sub20To120Hz < KickSubMinRatio)
            {
                issues.Add($"Role 'kick' lacks low-end energy (sub_20_120hz {b.Sub20To120Hz:0.00} < {KickSubMinRatio:0.00}).");
                actions.Add("Reassign role or replace sample with a punchy low-end kick (e.g., 909 kick).");
            }
        }
        else if (role is "hat_closed" or "hat_open" or "hihat_closed" or "hihat_open" or "hh" or "crash" or "ride")
        {
            if (b.High6000To16000Hz < HatHighMinRatio)
            {
                issues.Add($"Role '{role}' lacks high-frequency energy (high_6000_16000hz {b.High6000To16000Hz:0.00} < {HatHighMinRatio:0.00}).");
                actions.Add("Replace sample with a bright hi-hat/cymbal or adjust role assignment.");
            }
        }
        else if (role is "snare" or "clap" or "sd")
        {
            if (b.Mid250To2000Hz + b.High6000To16000Hz < SnareMidHighMinRatio)
            {
                issues.Add($"Role '{role}' lacks mid/high snap energy ({b.Mid250To2000Hz + b.High6000To16000Hz:0.00} < {SnareMidHighMinRatio:0.00}).");
                actions.Add("Replace sample with a snappier snare/clap or review role mapping.");
            }
        }
    }

    private static double ComputeConfidence(AudioCriticDspResult dsp, ClapCritiqueResult clap, bool pass)
    {
        if (dsp.HasNanOrInf || dsp.IsSilent) return 0.98;
        double conf = clap.Available ? 0.78 : 0.65;
        if (clap.Available && clap.RequiredScoreAvg.HasValue && clap.ForbiddenScoreAvg.HasValue)
        {
            double gap = Math.Abs(clap.RequiredScoreAvg.Value - clap.ForbiddenScoreAvg.Value);
            conf = Math.Clamp(0.65 + gap * 0.9, 0.55, 0.98);
        }
        else if (dsp.FourOnTheFloorScore is { } fotf)
        {
            double dist = Math.Abs(fotf - FourOnTheFloorPassThreshold);
            conf = Math.Clamp(0.60 + dist * 0.75, 0.55, 0.95);
        }
        if (!pass && conf < 0.70) conf = 0.72;
        return conf;
    }

    private static bool DetectTailCut(float[] mono, int sampleRate, double peakDbfs)
    {
        int tailFrames = Math.Max(1, Math.Min(mono.Length / 4, (int)(sampleRate * 0.010)));
        if (mono.Length < tailFrames * 4) return false;
        double sumSq = 0;
        for (int i = mono.Length - tailFrames; i < mono.Length; i++)
            sumSq += (double)mono[i] * mono[i];
        double tailRms = Math.Sqrt(sumSq / tailFrames);
        double tailDb = tailRms > 1e-12 ? 20.0 * Math.Log10(tailRms) : -120.0;
        return tailDb > -18.0 && tailDb > peakDbfs - 14.0;
    }

    private static BandEnergyRatios ComputeBandRatios(float[] mono, int sampleRate)
    {
        int fftSize = 2048;
        if (mono.Length < fftSize)
        {
            // Zero-pad short one-shots cleanly into a single 2048-point FFT frame.
            var padded = new float[fftSize];
            Array.Copy(mono, padded, mono.Length);
            mono = padded;
        }

        // Sample up to 256 evenly spaced FFT windows (avoiding periodic bias against offbeat hits on long tracks).
        int hop = Math.Max(fftSize / 2, (mono.Length - fftSize) / 256);
        if (hop <= 0) hop = fftSize;
        double subE = 0, midE = 0, highE = 0, totalE = 0;
        var re = new double[fftSize];
        var im = new double[fftSize];

        for (int offset = 0; offset + fftSize <= mono.Length; offset += hop)
        {
            for (int i = 0; i < fftSize; i++)
            {
                double win = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (fftSize - 1)));
                re[i] = mono[offset + i] * win;
                im[i] = 0;
            }
            AudioAnalysis.Fft(re, im);

            int half = fftSize / 2;
            for (int bin = 1; bin < half; bin++)
            {
                double freq = bin * (double)sampleRate / fftSize;
                double e = re[bin] * re[bin] + im[bin] * im[bin];
                totalE += e;
                if (freq >= 20.0 && freq <= 120.0) subE += e;
                if (freq >= 250.0 && freq <= 2000.0) midE += e;
                if (freq >= 6000.0 && freq <= 16000.0) highE += e;
            }
        }

        if (totalE <= 1e-24) return new BandEnergyRatios(0, 0, 0);
        return new BandEnergyRatios(
            Math.Round(subE / totalE, 4),
            Math.Round(midE / totalE, 4),
            Math.Round(highE / totalE, 4));
    }

    public static double ComputeFourOnTheFloorScore(float[] mono, int sampleRate, double bpm)
    {
        if (mono.Length == 0 || sampleRate <= 0 || bpm <= 0) return 0;

        // Isolate kick band (~40–130 Hz) using cascaded one-pole HPF + LPF.
        double hpAlpha = Math.Exp(-2.0 * Math.PI * 40.0 / sampleRate);
        double lpAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * 130.0 / sampleRate);
        double hpPrevIn = 0, hpPrevOut = 0, lp1 = 0, lp2 = 0;

        int hop = Math.Max(1, sampleRate / 100); // 10 ms envelope frames
        int envLen = mono.Length / hop;
        if (envLen < 50) return 0;

        var env = new double[envLen];
        for (int i = 0; i < envLen; i++)
        {
            double sumSq = 0;
            int start = i * hop;
            for (int j = 0; j < hop; j++)
            {
                double x = mono[start + j];
                double hp = hpAlpha * (hpPrevOut + x - hpPrevIn);
                hpPrevIn = x;
                hpPrevOut = hp;
                lp1 += lpAlpha * (hp - lp1);
                lp2 += lpAlpha * (lp1 - lp2);
                sumSq += lp2 * lp2;
            }
            env[i] = Math.Sqrt(sumSq / hop);
        }

        // Half-wave rectified onset flux highlights distinct kick attacks over sustained bass pads.
        var onset = new double[envLen];
        for (int i = 1; i < envLen; i++)
            onset[i] = Math.Max(0, env[i] - env[i - 1] * 0.85);

        double beatFrames = 60.0 / bpm * 100.0;
        if (beatFrames < 10) return 0;

        double bestScore = 0;
        int phaseSteps = Math.Min(32, Math.Max(8, (int)Math.Round(beatFrames)));
        int window = Math.Max(3, (int)Math.Round(beatFrames * 0.12));

        for (int p = 0; p < phaseSteps; p++)
        {
            double phase = p * (beatFrames / phaseSteps);
            double onBeatSum = 0;
            int onBeatCount = 0;
            double offBeatSum = 0;
            int offBeatCount = 0;
            int beatsHit = 0;
            double maxBeatPeak = 0;

            var beatPeaks = new List<double>();
            for (int b = 0; ; b++)
            {
                int center = (int)Math.Round(phase + b * beatFrames);
                if (center >= envLen) break;
                double peakOn = 0;
                for (int k = Math.Max(0, center - window); k <= Math.Min(envLen - 1, center + window); k++)
                    if (onset[k] > peakOn) peakOn = onset[k];
                beatPeaks.Add(peakOn);
                onBeatSum += peakOn;
                onBeatCount++;
                if (peakOn > maxBeatPeak) maxBeatPeak = peakOn;

                int offCenter = (int)Math.Round(phase + (b + 0.5) * beatFrames);
                if (offCenter < envLen)
                {
                    double peakOff = 0;
                    for (int k = Math.Max(0, offCenter - window); k <= Math.Min(envLen - 1, offCenter + window); k++)
                        if (onset[k] > peakOff) peakOff = onset[k];
                    offBeatSum += peakOff;
                    offBeatCount++;
                }
            }

            if (onBeatCount < 2 || maxBeatPeak <= 1e-6) continue;
            double hitThresh = maxBeatPeak * 0.35;
            beatsHit = beatPeaks.Count(x => x >= hitThresh);
            double hitRate = beatsHit / (double)onBeatCount;
            double onAvg = onBeatSum / onBeatCount;
            double offAvg = offBeatCount > 0 ? offBeatSum / offBeatCount : 0;
            double contrast = onAvg / (onAvg + offAvg + 1e-9);

            // Combine hit consistency on every quarter note with dominance over off-beats.
            double score = Math.Clamp(hitRate * 0.55 + Math.Clamp((contrast - 0.35) / 0.55, 0.0, 1.0) * 0.45, 0.0, 1.0);
            if (score > bestScore) bestScore = score;
        }

        return bestScore;
    }

    public static LowEndMaskingResult AnalyzeLowEndMasking(
        float[] kickSamples,
        int kickChannels,
        float[] bassSamples,
        int bassChannels,
        int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(kickSamples);
        ArgumentNullException.ThrowIfNull(bassSamples);
        if (kickChannels <= 0) throw new ArgumentOutOfRangeException(nameof(kickChannels));
        if (bassChannels <= 0) throw new ArgumentOutOfRangeException(nameof(bassChannels));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        int kickFrames = kickSamples.Length / kickChannels;
        int bassFrames = bassSamples.Length / bassChannels;
        int frames = Math.Min(kickFrames, bassFrames);
        if (frames == 0)
            return new LowEndMaskingResult(-120, -120, 0, 0, false, "One or both stems are empty.");

        var kickBand = Bandpass60To120(AudioAnalysis.DownmixToMono(kickSamples, kickChannels, frames), sampleRate);
        var bassBand = Bandpass60To120(AudioAnalysis.DownmixToMono(bassSamples, bassChannels, frames), sampleRate);

        double kSumSq = 0, bSumSq = 0, dot = 0, envOverlap = 0;
        for (int i = 0; i < frames; i++)
        {
            double k = kickBand[i];
            double b = bassBand[i];
            kSumSq += k * k;
            bSumSq += b * b;
            dot += k * b;
            envOverlap += Math.Abs(k) * Math.Abs(b);
        }

        double kRms = Math.Sqrt(kSumSq / frames);
        double bRms = Math.Sqrt(bSumSq / frames);
        double kDb = kRms > 1e-12 ? Math.Round(20.0 * Math.Log10(kRms), 2) : -120.0;
        double bDb = bRms > 1e-12 ? Math.Round(20.0 * Math.Log10(bRms), 2) : -120.0;
        double denom = Math.Sqrt(kSumSq * bSumSq);
        double overlap = denom > 1e-18 ? Math.Clamp(envOverlap / denom, 0.0, 1.0) : 0.0;
        double corr = denom > 1e-18 ? Math.Clamp(dot / denom, -1.0, 1.0) : 0.0;
        bool isMasking = kDb > -30.0 && bDb > -30.0 && overlap >= 0.45;
        string summary = isMasking
            ? $"Kick and bass overlap strongly in 60–120 Hz (overlap {overlap:0.00}, phase corr {corr:0.00}). Consider sidechain ducking or HPF on bass."
            : $"Kick/bass low-end separation OK (overlap {overlap:0.00}, phase corr {corr:0.00}).";
        return new LowEndMaskingResult(kDb, bDb, Math.Round(overlap, 3), Math.Round(corr, 3), isMasking, summary);
    }

    private static double[] Bandpass60To120(float[] mono, int sampleRate)
    {
        double hpAlpha = Math.Exp(-2.0 * Math.PI * 60.0 / sampleRate);
        double lpAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * 120.0 / sampleRate);
        double hpPrevIn = 0, hpPrevOut = 0, lp1 = 0, lp2 = 0;
        var outBuf = new double[mono.Length];
        for (int i = 0; i < mono.Length; i++)
        {
            double x = mono[i];
            double hp = hpAlpha * (hpPrevOut + x - hpPrevIn);
            hpPrevIn = x;
            hpPrevOut = hp;
            lp1 += lpAlpha * (hp - lp1);
            lp2 += lpAlpha * (lp1 - lp2);
            outBuf[i] = lp2;
        }
        return outBuf;
    }

    private static double? ComputeGridDriftMs(float[] mono, int sampleRate, double targetBpm)
    {
        var transients = SmartAudioEditor.DetectTransients(mono, channels: 1, sampleRate, sensitivity: 0.35, minIntervalMs: 90.0);
        if (transients.Count < 2) return null;

        double stepFrames = sampleRate * (60.0 / targetBpm) / 4.0; // 16th-note grid
        if (stepFrames < 10) return null;

        // Anchor grid to first transient to measure relative timing drift rather than leading silence.
        long anchor = transients[0];
        double totalAbsMs = 0;
        int counted = 0;
        for (int i = 1; i < transients.Count; i++)
        {
            double rel = (transients[i] - anchor) / stepFrames;
            double nearest = Math.Round(rel);
            double errFrames = Math.Abs(rel - nearest) * stepFrames;
            totalAbsMs += errFrames * 1000.0 / sampleRate;
            counted++;
        }
        return counted == 0 ? null : totalAbsMs / counted;
    }

    private static double? ComputeSectionLufsDeltaDb(float[] stereo, int sampleRate)
    {
        int totalFrames = stereo.Length / 2;
        int midFrame = totalFrames / 2;
        if (midFrame < sampleRate) return null;

        int splitSample = midFrame * 2;
        var firstHalf = new float[splitSample];
        var secondHalf = new float[stereo.Length - splitSample];
        Array.Copy(stereo, 0, firstHalf, 0, splitSample);
        Array.Copy(stereo, splitSample, secondHalf, 0, secondHalf.Length);

        double l1 = StyleMixDsp.EstimateIntegratedLufs(firstHalf, sampleRate);
        double l2 = StyleMixDsp.EstimateIntegratedLufs(secondHalf, sampleRate);
        if (!double.IsFinite(l1) || !double.IsFinite(l2)) return null;
        return l2 - l1;
    }

    private static bool KeysMatch(string targetKey, string estimatedKey)
    {
        var t = NormalizeKey(targetKey);
        var e = NormalizeKey(estimatedKey);
        return string.Equals(t, e, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeKey(string raw)
    {
        var s = raw.Trim();
        if (s.Length == 0) return string.Empty;
        bool isMinor = s.Contains("min", StringComparison.OrdinalIgnoreCase) ||
                       (s.Length >= 2 && s.EndsWith('m') && !s.EndsWith("maj", StringComparison.OrdinalIgnoreCase));
        var parts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var root = parts[0];
        if (root.EndsWith('m') && root.Length >= 2) root = root[..^1];
        root = root.Replace("major", "", StringComparison.OrdinalIgnoreCase)
                   .Replace("minor", "", StringComparison.OrdinalIgnoreCase)
                   .Trim();
        return root.ToUpperInvariant() + (isMinor ? "m" : "");
    }

    private static float[] BuildStereoForLufs(float[] mono)
    {
        var stereo = new float[mono.Length * 2];
        for (int i = 0; i < mono.Length; i++)
        {
            stereo[i * 2] = mono[i];
            stereo[i * 2 + 1] = mono[i];
        }
        return stereo;
    }

    public static void SaveCacheEntry(string cachePath, AudioCriticReport report)
    {
        var dir = Path.GetDirectoryName(cachePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(report with { CacheHit = false }, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = true
        });
        File.WriteAllText(cachePath, json, Encoding.UTF8);
    }

    public static AudioCriticReport? TryLoadCacheEntry(string cachePath)
    {
        if (!File.Exists(cachePath)) return null;
        try
        {
            var json = File.ReadAllText(cachePath, Encoding.UTF8);
            var report = JsonSerializer.Deserialize<AudioCriticReport>(json, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
            });
            return report is null ? null : report with { CacheHit = true };
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }
}