using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WellenEditor;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SampleCategory
{
    OneShot,
    RhythmicLoop,
    TonalLoop,
    Unclassified
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LoopValidationStatus
{
    Validated,
    Unverified,
    Rejected
}

public sealed record LoopCandidate(
    int Index,
    int BarCount,
    long StartFrame,
    long EndFrame,
    long ExactTargetFrames);

public sealed record LoopValidationReport(
    LoopValidationStatus Status,
    long ActualFrames,
    long ExpectedFrames,
    long MaxDriftOver32RepsFrames,
    double MaxBoundaryJump,
    int ClippingSamples,
    double TempoConfidence,
    double PhaseConfidence,
    IReadOnlyList<string> Issues);

public sealed record LoopAnalysisResult(
    SampleCategory Category,
    int SampleRate,
    int Channels,
    long TotalFrames,
    double DurationSeconds,
    double? Bpm,
    double TempoConfidence,
    IReadOnlyList<double> AlternativeBpms,
    int BeatsPerBar,
    long DownbeatFrame,
    double PhaseConfidence,
    IReadOnlyList<long> BeatFrames,
    string? EstimatedKey,
    double KeyConfidence,
    IReadOnlyList<LoopCandidate> Candidates,
    LoopValidationStatus ValidationStatus,
    string? Notes = null);

public sealed record LoopExtractionResult(
    float[] StereoSamples,
    int SampleRate,
    int Channels,
    int BarCount,
    double SourceBpm,
    double TargetBpm,
    long DownbeatFrame,
    long ExpectedFrames,
    LoopValidationReport Validation);

/// <summary>
/// Präzise Klassifikation (One-Shot vs. Rhythmic/Tonal Loop), BPM-/Downbeat-Erkennung,
/// Takt-Extraktion (1/2/4/8/16 Takte), klickfreies Loop-Crossfading und Post-Render-Validierung.
/// </summary>
public static class LoopAnalyzer
{
    public const string AlgorithmVersion = "2.0";
    private static readonly int[] SupportedBarCounts = { 1, 2, 4, 8, 16 };

    public static LoopAnalysisResult Analyze(
        float[] samples,
        int channels,
        int sampleRate,
        double? manualBpm = null,
        long? manualDownbeatFrame = null,
        int beatsPerBar = 4)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (channels <= 0 || sampleRate <= 0 || beatsPerBar <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        var totalFrames = samples.Length / channels;
        var duration = totalFrames / (double)sampleRate;
        if (totalFrames < sampleRate / 10)
        {
            return new LoopAnalysisResult(
                SampleCategory.Unclassified, sampleRate, channels, totalFrames, duration,
                null, 0, Array.Empty<double>(), beatsPerBar, 0, 0, Array.Empty<long>(),
                null, 0, Array.Empty<LoopCandidate>(), LoopValidationStatus.Rejected,
                "Datei zu kurz für eine Loop-Analyse.");
        }

        var baseAnalysis = AudioAnalysis.Analyze(samples, channels, sampleRate);
        if (baseAnalysis.PeakLinear < 0.003) // < -50 dBFS
        {
            return new LoopAnalysisResult(
                SampleCategory.Unclassified, sampleRate, channels, totalFrames, duration,
                null, 0, Array.Empty<double>(), beatsPerBar, 0, 0, Array.Empty<long>(),
                baseAnalysis.EstimatedKey, baseAnalysis.KeyConfidence, Array.Empty<LoopCandidate>(),
                LoopValidationStatus.Rejected, "Signal zu leise / Stille.");
        }

        // One-Shot-Erkennung: kurz (< 1.8 s) oder einzelner Transient ohne periodische Wiederholung
        var mono = AudioAnalysis.DownmixToMono(samples, channels, totalFrames);
        if (duration < 1.8 && manualBpm is null)
        {
            return new LoopAnalysisResult(
                SampleCategory.OneShot, sampleRate, channels, totalFrames, duration,
                null, 0, Array.Empty<double>(), beatsPerBar, FindFirstAudibleFrame(samples, channels, totalFrames),
                0, Array.Empty<long>(), baseAnalysis.EstimatedKey, baseAnalysis.KeyConfidence,
                Array.Empty<LoopCandidate>(), LoopValidationStatus.Unverified,
                "Kurzer Einzelklang (One-Shot).");
        }

        // Feine BPM- & Phasen-Analyse auf 200-Hz-Multi-Band-Onset-Kurve
        var (onset, onsetRate) = BuildMultiBandOnsetEnvelope(mono, sampleRate);
        var (bpm, tempoConf, altBpms) = manualBpm is > 20 and <= 300
            ? (manualBpm.Value, 1.0, (IReadOnlyList<double>)Array.Empty<double>())
            : EstimateFineBpm(onset, onsetRate, duration, beatsPerBar, baseAnalysis.EstimatedBpm);

        if (bpm is null || tempoConf < 0.12)
        {
            var tonalFallback = baseAnalysis.KeyConfidence >= 0.45 && duration >= 1.8;
            return new LoopAnalysisResult(
                tonalFallback ? SampleCategory.TonalLoop : SampleCategory.Unclassified,
                sampleRate, channels, totalFrames, Math.Round(duration, 4),
                bpm, Math.Round(tempoConf, 3), altBpms, beatsPerBar, 0, 0, Array.Empty<long>(),
                baseAnalysis.EstimatedKey, baseAnalysis.KeyConfidence, Array.Empty<LoopCandidate>(),
                LoopValidationStatus.Unverified,
                tonalFallback ? "Tonaler Loop ohne ausgeprägte Transienten." : "Kein stabiles periodisches Tempo erkannt.");
        }

        // Taktphase & Downbeat-Bestimmung
        var (downbeatFrame, phaseConf, beatFrames) = manualDownbeatFrame is >= 0
            ? (Math.Clamp(manualDownbeatFrame.Value, 0, totalFrames - 1), 1.0, BuildBeatGrid(Math.Clamp(manualDownbeatFrame.Value, 0, totalFrames - 1), totalFrames, bpm.Value, sampleRate))
            : FindDownbeatAndBeatGrid(samples, mono, onset, onsetRate, channels, sampleRate, totalFrames, bpm.Value, beatsPerBar);

        // Klassifikation RhythmicLoop vs. TonalLoop
        var category = ClassifyLoopCategory(baseAnalysis, onset);

        // Takt-Kandidaten (1, 2, 4, 8, 16 Takte)
        var candidates = BuildBarCandidates(downbeatFrame, totalFrames, sampleRate, bpm.Value, beatsPerBar);

        var status = (tempoConf >= 0.25 && phaseConf >= 0.20 && candidates.Count > 0)
            ? LoopValidationStatus.Validated
            : LoopValidationStatus.Unverified;

        return new LoopAnalysisResult(
            category, sampleRate, channels, totalFrames, Math.Round(duration, 4),
            Math.Round(bpm.Value, 2), Math.Round(tempoConf, 3), altBpms,
            beatsPerBar, downbeatFrame, Math.Round(phaseConf, 3), beatFrames,
            baseAnalysis.EstimatedKey, baseAnalysis.KeyConfidence, candidates, status);
    }

    public static LoopExtractionResult ExtractAndValidateLoop(
        float[] samples,
        int channels,
        int sampleRate,
        int bars,
        double? manualBpm = null,
        long? manualDownbeatFrame = null,
        double? targetBpm = null,
        int beatsPerBar = 4,
        double crossfadeMs = 4.0)
    {
        var analysis = Analyze(samples, channels, sampleRate, manualBpm, manualDownbeatFrame, beatsPerBar);
        if (analysis.Bpm is not { } srcBpm)
            throw new InvalidOperationException("Kein gültiges Tempo erkannt; Loop-Extraktion abgebrochen.");

        var candidate = analysis.Candidates.FirstOrDefault(c => c.BarCount == bars)
            ?? analysis.Candidates.LastOrDefault()
            ?? throw new InvalidOperationException("Zu wenig Audiomaterial für einen vollständigen Takt.");

        var srcFrames = checked((int)(candidate.EndFrame - candidate.StartFrame));
        var stereo = ExtractStereoRange(samples, channels, candidate.StartFrame, srcFrames);

        var effectiveTargetBpm = targetBpm is > 20 and <= 300 ? targetBpm.Value : srcBpm;
        var expectedTargetFrames = checked((long)Math.Round(sampleRate * 60.0 / effectiveTargetBpm * beatsPerBar * candidate.BarCount));

        if (Math.Abs(effectiveTargetBpm - srcBpm) > 0.01)
        {
            var scale = srcBpm / effectiveTargetBpm;
            stereo = AudioTimeStretch.Stretch(stereo, scale);
        }

        // Exakte Ziellänge auf 1 Sampleframe genau angleichen (ohne Drift über 32 Wiederholungen)
        if (stereo.Length / 2 != expectedTargetFrames)
        {
            var adjusted = new float[checked((int)(expectedTargetFrames * 2))];
            Array.Copy(stereo, adjusted, Math.Min(stereo.Length, adjusted.Length));
            stereo = adjusted;
        }

        // Klickfreies Übergangs-Crossfade (max. 4 ms), schont Anfangs-Transienten und erhält exakte Framezahl
        var cfFrames = (int)Math.Clamp(Math.Round(sampleRate * crossfadeMs / 1000.0), 0, Math.Min(256, (int)(expectedTargetFrames / 16)));
        if (cfFrames >= 4)
            ApplyBoundaryMicroCrossfade(stereo, 2, cfFrames);

        var validation = ValidateLoopBuffer(stereo, 2, sampleRate, effectiveTargetBpm, beatsPerBar, candidate.BarCount, analysis.TempoConfidence, analysis.PhaseConfidence);
        return new LoopExtractionResult(stereo, sampleRate, 2, candidate.BarCount, srcBpm, effectiveTargetBpm, candidate.StartFrame, expectedTargetFrames, validation);
    }

    /// <summary>
    /// Zerlegt einen vollständigen Song oder längeren Audiotrack ab dem erkannten Downbeat
    /// in alle aufeinanderfolgenden, beatgenauen Loop-Abschnitte (z. B. je 1, 2, 4, 8 oder 16 Takte)
    /// auf dem absoluten Takt-Raster, überspringt reine Stille-Blöcke und validiert jeden Abschnitt.
    /// </summary>
    public static IReadOnlyList<LoopExtractionResult> ExtractAndValidateAllLoops(
        float[] samples,
        int channels,
        int sampleRate,
        int bars,
        double? manualBpm = null,
        long? manualDownbeatFrame = null,
        double? targetBpm = null,
        int beatsPerBar = 4,
        double crossfadeMs = 4.0)
    {
        var analysis = Analyze(samples, channels, sampleRate, manualBpm, manualDownbeatFrame, beatsPerBar);
        if (analysis.Bpm is not { } srcBpm)
            throw new InvalidOperationException("Kein gültiges Tempo erkannt; Loop-Extraktion abgebrochen.");

        var totalFrames = samples.Length / channels;
        var effectiveTargetBpm = targetBpm is > 20 and <= 300 ? targetBpm.Value : srcBpm;
        var exactSrcBlockFrames = sampleRate * 60.0 / srcBpm * beatsPerBar * bars;
        var expectedTargetFrames = checked((long)Math.Round(sampleRate * 60.0 / effectiveTargetBpm * beatsPerBar * bars));
        var results = new List<LoopExtractionResult>();

        for (var idx = 0; ; idx++)
        {
            var startFrame = analysis.DownbeatFrame + (long)Math.Round(idx * exactSrcBlockFrames);
            var endFrame = analysis.DownbeatFrame + (long)Math.Round((idx + 1) * exactSrcBlockFrames);
            if (endFrame > totalFrames + sampleRate / 50)
                break;

            var clampedEnd = Math.Min(totalFrames, endFrame);
            var srcFrames = checked((int)(clampedEnd - startFrame));
            if (srcFrames <= 0)
                break;

            var stereo = ExtractStereoRange(samples, channels, startFrame, srcFrames);

            // Reine Stille-Abschnitte (z. B. Intro/Outro-Pause) überspringen
            var blockPeak = 0f;
            for (var i = 0; i < stereo.Length; i++)
            {
                var a = Math.Abs(stereo[i]);
                if (a > blockPeak) blockPeak = a;
            }
            if (blockPeak < 0.005f)
                continue;

            if (Math.Abs(effectiveTargetBpm - srcBpm) > 0.01)
            {
                var scale = srcBpm / effectiveTargetBpm;
                stereo = AudioTimeStretch.Stretch(stereo, scale);
            }

            var targetLen = checked((int)expectedTargetFrames * 2);
            if (stereo.Length != targetLen)
            {
                var adjusted = new float[targetLen];
                Array.Copy(stereo, adjusted, Math.Min(stereo.Length, targetLen));
                stereo = adjusted;
            }

            var cfFrames = (int)Math.Clamp(Math.Round(sampleRate * crossfadeMs / 1000.0), 0, Math.Min(256, (int)(expectedTargetFrames / 16)));
            if (cfFrames >= 4)
                ApplyBoundaryMicroCrossfade(stereo, 2, cfFrames);

            var validation = ValidateLoopBuffer(stereo, 2, sampleRate, effectiveTargetBpm, beatsPerBar, bars, analysis.TempoConfidence, analysis.PhaseConfidence);
            results.Add(new LoopExtractionResult(stereo, sampleRate, 2, bars, srcBpm, effectiveTargetBpm, startFrame, expectedTargetFrames, validation));
        }

        if (results.Count == 0)
            throw new InvalidOperationException("Zu wenig Audiomaterial für einen vollständigen Takt.");

        return results;
    }

    public static LoopValidationReport ValidateLoopBuffer(
        float[] samples,
        int channels,
        int sampleRate,
        double expectedBpm,
        int beatsPerBar,
        int barCount,
        double tempoConfidence,
        double phaseConfidence)
    {
        var actualFrames = samples.Length / channels;
        var exactFramesDouble = sampleRate * 60.0 / expectedBpm * beatsPerBar * barCount;
        var expectedFrames = (long)Math.Round(exactFramesDouble);

        long maxDrift32 = 0;
        for (var rep = 0; rep < 32; rep++)
        {
            var gridStart = (long)Math.Round(rep * exactFramesDouble);
            var idealGridEnd = (long)Math.Round((rep + 1) * exactFramesDouble);
            var placedEnd = gridStart + actualFrames;
            maxDrift32 = Math.Max(maxDrift32, Math.Abs(idealGridEnd - placedEnd));
        }

        double maxJump = 0;
        int clipping = 0;
        for (var c = 0; c < channels; c++)
        {
            var first = samples[c];
            var last = samples[(actualFrames - 1) * channels + c];
            maxJump = Math.Max(maxJump, Math.Abs(first - last));
        }
        int consecFullScale = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            var abs = Math.Abs(samples[i]);
            if (abs > 1.0001f)
            {
                clipping++;
            }
            else if (abs >= 0.9999f)
            {
                consecFullScale++;
                if (consecFullScale >= 3) clipping++;
            }
            else
            {
                consecFullScale = 0;
            }
        }

        var issues = new List<string>();
        if (Math.Abs(actualFrames - expectedFrames) > 1)
            issues.Add($"Framelänge weicht ab ({actualFrames} statt {expectedFrames}).");
        if (maxDrift32 > 1)
            issues.Add($"Kumulative Rasterdrift über 32 Takte: {maxDrift32} Frames.");
        if (maxJump > 0.08)
            issues.Add($"Übergangssprung am Loop-Ende: {maxJump:0.000}.");
        if (clipping > 0)
            issues.Add($"{clipping} geclippte Samples erkannt.");
        if (tempoConfidence < 0.25)
            issues.Add($"Niedrige Tempo-Konfidenz ({tempoConfidence:P0}).");
        if (phaseConfidence < 0.20)
            issues.Add($"Niedrige Taktphasen-Konfidenz ({phaseConfidence:P0}).");

        var status = issues.Count == 0
            ? LoopValidationStatus.Validated
            : (Math.Abs(actualFrames - expectedFrames) > 1 || clipping > 0 ? LoopValidationStatus.Rejected : LoopValidationStatus.Unverified);

        return new LoopValidationReport(
            status, actualFrames, expectedFrames, maxDrift32,
            Math.Round(maxJump, 4), clipping, tempoConfidence, phaseConfidence, issues);
    }

    private static (double[] Onset, double Rate) BuildMultiBandOnsetEnvelope(float[] mono, int sampleRate)
    {
        var hop = Math.Max(1, sampleRate / 200); // 5 ms (200 Hz)
        var len = mono.Length / hop;
        var lowEnv = new double[len];
        var fullEnv = new double[len];
        var alpha = 1.0 - Math.Exp(-2.0 * Math.PI * 180.0 / sampleRate);
        double lp = 0;

        for (var i = 0; i < len; i++)
        {
            double sFull = 0, sLow = 0;
            var start = i * hop;
            for (var j = 0; j < hop; j++)
            {
                var x = mono[start + j];
                lp += alpha * (x - lp);
                sFull += x * x;
                sLow += lp * lp;
            }
            fullEnv[i] = Math.Log(1.0 + 100.0 * Math.Sqrt(sFull / hop));
            lowEnv[i] = Math.Log(1.0 + 100.0 * Math.Sqrt(sLow / hop));
        }

        var onset = new double[len];
        for (var i = 1; i < len; i++)
        {
            var df = Math.Max(0, fullEnv[i] - fullEnv[i - 1]);
            var dl = Math.Max(0, lowEnv[i] - lowEnv[i - 1]);
            onset[i] = 0.65 * dl + 0.35 * df;
        }
        return (onset, sampleRate / (double)hop);
    }

    private static (double? Bpm, double Confidence, IReadOnlyList<double> Alternatives) EstimateFineBpm(
        double[] onset, double onsetRate, double durationSeconds, int beatsPerBar, double? hintBpm)
    {
        var minLag = Math.Max(1, (int)Math.Round(onsetRate * 60.0 / 180.0));
        var maxLag = Math.Min(onset.Length / 2, (int)Math.Round(onsetRate * 60.0 / 60.0));
        if (maxLag <= minLag) return (null, 0, Array.Empty<double>());

        var maxCorrLag = Math.Min(onset.Length - 1, maxLag * 4);
        var acf = new double[maxCorrLag + 1];
        for (var lag = minLag; lag <= maxCorrLag; lag++)
        {
            double sum = 0;
            for (var i = 0; i < onset.Length - lag; i++) sum += onset[i] * onset[i + lag];
            acf[lag] = sum / (onset.Length - lag);
        }

        var candidates = new List<(double Bpm, double Score)>();
        double sumScore = 0;
        for (var lag = minLag; lag <= maxLag; lag++)
        {
            var bpm = 60.0 * onsetRate / lag;
            var logDist = Math.Log2(bpm / 120.0) / 0.75;
            var prior = Math.Exp(-0.5 * logDist * logDist);
            var comb = acf[lag]
                + (lag * 2 <= maxCorrLag ? 0.6 * acf[lag * 2] : 0)
                + (lag * 4 <= maxCorrLag ? 0.4 * acf[lag * 4] : 0);
            sumScore += acf[lag];
            candidates.Add((bpm, comb * prior));
        }

        if (hintBpm is >= 60 and <= 180)
        {
            for (var i = 0; i < candidates.Count; i++)
            {
                if (Math.Abs(candidates[i].Bpm - hintBpm.Value) <= 1.0)
                    candidates[i] = (candidates[i].Bpm, candidates[i].Score * 1.08);
            }
        }

        var best = candidates.OrderByDescending(c => c.Score).First();
        if (best.Score <= 1e-9) return (null, 0, Array.Empty<double>());

        // Feinsuche +/- 2.0 BPM in 0.05 BPM Schritten über Beat-Grid-Energie
        double bestFineBpm = best.Bpm;
        double bestGridEnergy = -1;
        for (var b = Math.Max(60.0, best.Bpm - 2.0); b <= Math.Min(180.0, best.Bpm + 2.0); b += 0.05)
        {
            var step = onsetRate * 60.0 / b;
            double maxPhaseEnergy = 0;
            for (var phase = 0; phase < Math.Max(1, (int)Math.Round(step)); phase += 2)
            {
                double e = 0;
                for (double pos = phase; pos < onset.Length - 1; pos += step)
                {
                    var idx = (int)Math.Round(pos);
                    e += onset[idx] + (idx > 0 ? 0.5 * onset[idx - 1] : 0) + (idx + 1 < onset.Length ? 0.5 * onset[idx + 1] : 0);
                }
                if (e > maxPhaseEnergy) maxPhaseEnergy = e;
            }
            if (maxPhaseEnergy > bestGridEnergy)
            {
                bestGridEnergy = maxPhaseEnergy;
                bestFineBpm = b;
            }
        }

        // Wenn Dateidauer exakt ganzzahlige Taktanzahl (1, 2, 4, 8, 16) innerhalb 0.6% ergibt, exakt einrasten
        foreach (var bars in SupportedBarCounts)
        {
            var impliedBpm = bars * beatsPerBar * 60.0 / durationSeconds;
            if (impliedBpm is >= 60 and <= 180 && Math.Abs(impliedBpm - bestFineBpm) / bestFineBpm < 0.006)
            {
                bestFineBpm = impliedBpm;
                break;
            }
        }

        var avgAcf = sumScore / Math.Max(1, maxLag - minLag + 1);
        var bestLagIdx = Math.Clamp((int)Math.Round(60.0 * onsetRate / bestFineBpm), minLag, maxLag);
        var localPeakAcf = acf[bestLagIdx];
        if (bestLagIdx - 1 >= minLag) localPeakAcf = Math.Max(localPeakAcf, acf[bestLagIdx - 1]);
        if (bestLagIdx + 1 <= maxLag) localPeakAcf = Math.Max(localPeakAcf, acf[bestLagIdx + 1]);
        var acfConf = avgAcf > 1e-12 ? Math.Clamp((localPeakAcf / avgAcf - 1.0) / 3.0, 0.0, 1.0) : 0.0;
        var meanOnset = onset.Average();
        var beatCount = Math.Max(1.0, durationSeconds * bestFineBpm / 60.0);
        var gridConf = meanOnset > 1e-9 ? Math.Clamp((bestGridEnergy / beatCount / meanOnset - 1.0) / 3.0, 0.0, 1.0) : 0.0;
        var conf = Math.Max(acfConf, gridConf);

        var alts = new List<double>();
        if (bestFineBpm * 0.5 >= 60) alts.Add(Math.Round(bestFineBpm * 0.5, 2));
        if (bestFineBpm * 2.0 <= 180) alts.Add(Math.Round(bestFineBpm * 2.0, 2));

        return (bestFineBpm, conf, alts);
    }

    private static (long DownbeatFrame, double PhaseConfidence, IReadOnlyList<long> BeatFrames) FindDownbeatAndBeatGrid(
        float[] samples, float[] mono, double[] onset, double onsetRate, int channels, int sampleRate, long totalFrames, double bpm, int beatsPerBar)
    {
        var firstAudible = FindFirstAudibleFrame(samples, channels, totalFrames);
        var beatStepOnset = onsetRate * 60.0 / bpm;
        var barStepOnset = beatStepOnset * beatsPerBar;
        var searchLimit = (int)Math.Min(onset.Length / 2, Math.Ceiling(barStepOnset));

        double bestBarScore = -1;
        int bestPhaseIdx = (int)Math.Round(firstAudible / (double)sampleRate * onsetRate);

        var startIdx = Math.Max(0, (int)Math.Floor(firstAudible / (double)sampleRate * onsetRate) - 2);
        var endIdx = Math.Min(onset.Length - 1, startIdx + Math.Max(1, searchLimit));

        var scores = new List<(int Idx, double Score)>();
        for (var p = startIdx; p <= endIdx; p++)
        {
            double barDownbeatSum = 0;
            double offBeatSum = 0;
            for (double barPos = p; barPos < onset.Length - 1; barPos += barStepOnset)
            {
                var idx = (int)Math.Round(barPos);
                barDownbeatSum += onset[idx];
                if (idx > 0) barDownbeatSum += 0.35 * onset[idx - 1];
                if (idx + 1 < onset.Length) barDownbeatSum += 0.35 * onset[idx + 1];
                for (var b = 1; b < beatsPerBar; b++)
                {
                    var bi = (int)Math.Round(barPos + b * beatStepOnset);
                    if (bi < onset.Length) offBeatSum += onset[bi];
                }
            }
            var totalScore = barDownbeatSum + 0.35 * offBeatSum;
            scores.Add((p, totalScore));
            if (totalScore > bestBarScore)
                bestBarScore = totalScore;
        }

        // Ersten starken Takt-Einsatz bevorzugen: ein späterer Schlag (z. B. Snare auf 2) gewinnt nur,
        // wenn der erste Einsatz (z. B. leiser Pickup) deutlich schwächer ist (< 72 % des Maximums).
        var thresholdScore = bestBarScore * 0.72;
        var chosen = scores.FirstOrDefault(s => s.Score >= thresholdScore);
        if (chosen.Score > 0)
        {
            // Innerhalb +/- 2 Onset-Frames das lokale Maximum wählen
            var localPeak = scores.Where(s => Math.Abs(s.Idx - chosen.Idx) <= 2).OrderByDescending(s => s.Score).First();
            bestPhaseIdx = localPeak.Idx;
            bestBarScore = localPeak.Score;
        }

        var rawDownbeat = (long)Math.Round(bestPhaseIdx / onsetRate * sampleRate);
        // Innerhalb +/- 10 ms zum ersten echten Transienten/Nulldurchgang verfeinern
        if (Math.Abs(rawDownbeat - firstAudible) <= sampleRate * 0.010)
            rawDownbeat = firstAudible;
        var zeroRadius = Math.Max(8, sampleRate / 500); // max 2 ms
        var snappedDownbeat = SmartAudioEditor.FindZeroCrossing(samples, channels, rawDownbeat, zeroRadius);
        snappedDownbeat = Math.Clamp(snappedDownbeat, 0, totalFrames - 1);

        var beatFrames = BuildBeatGrid(snappedDownbeat, totalFrames, bpm, sampleRate);
        var meanOnset = onset.Average();
        var barsInFile = Math.Max(1.0, beatFrames.Count / (double)beatsPerBar);
        var phaseConf = meanOnset > 1e-9 && beatFrames.Count > 0
            ? Math.Clamp((bestBarScore / barsInFile / meanOnset) / 4.0, 0.0, 1.0)
            : 0.25;

        return (snappedDownbeat, phaseConf, beatFrames);
    }

    private static IReadOnlyList<long> BuildBeatGrid(long downbeatFrame, long totalFrames, double bpm, int sampleRate)
    {
        var beats = new List<long>();
        var framesPerBeat = sampleRate * 60.0 / bpm;
        for (var b = 0; ; b++)
        {
            var frame = downbeatFrame + (long)Math.Round(b * framesPerBeat);
            if (frame >= totalFrames) break;
            beats.Add(frame);
        }
        return beats;
    }

    private static IReadOnlyList<LoopCandidate> BuildBarCandidates(
        long downbeatFrame, long totalFrames, int sampleRate, double bpm, int beatsPerBar)
    {
        var list = new List<LoopCandidate>();
        var available = totalFrames - downbeatFrame;
        foreach (var bars in SupportedBarCounts)
        {
            var exactFrames = (long)Math.Round(sampleRate * 60.0 / bpm * beatsPerBar * bars);
            if (exactFrames > 0 && exactFrames <= available + sampleRate / 50) // erlaubt max 20ms Rundungstoleranz am Dateiende
            {
                var end = Math.Min(totalFrames, downbeatFrame + exactFrames);
                list.Add(new LoopCandidate(list.Count, bars, downbeatFrame, end, exactFrames));
            }
        }
        return list;
    }

    private static SampleCategory ClassifyLoopCategory(AudioAnalysisResult baseAnalysis, double[] onset)
    {
        var meanOnset = onset.Average();
        var maxOnset = onset.Max();
        var onsetCrest = meanOnset > 1e-9 ? maxOnset / meanOnset : 0;
        if (baseAnalysis.CrestFactorDb >= 10.0 || onsetCrest >= 6.0 || baseAnalysis.HighEnergyRatio > 0.08)
            return SampleCategory.RhythmicLoop;
        if (baseAnalysis.KeyConfidence >= 0.30)
            return SampleCategory.TonalLoop;
        return SampleCategory.RhythmicLoop;
    }

    private static long FindFirstAudibleFrame(float[] samples, int channels, long totalFrames)
    {
        for (long f = 0; f < totalFrames; f++)
        {
            var baseIdx = f * channels;
            for (var c = 0; c < channels; c++)
                if (Math.Abs(samples[baseIdx + c]) >= 0.015f)
                    return f;
        }
        return 0;
    }

    private static float[] ExtractStereoRange(float[] samples, int channels, long startFrame, int frameCount)
    {
        var stereo = new float[checked(frameCount * 2)];
        var available = samples.Length / channels;
        for (var f = 0; f < frameCount; f++)
        {
            var srcF = Math.Clamp(startFrame + f, 0, available - 1);
            var l = samples[srcF * channels];
            var r = channels > 1 ? samples[srcF * channels + 1] : l;
            stereo[f * 2] = l;
            stereo[f * 2 + 1] = r;
        }
        return stereo;
    }

    private static void ApplyBoundaryMicroCrossfade(float[] samples, int channels, int fadeFrames)
    {
        var totalFrames = samples.Length / channels;
        if (fadeFrames <= 0 || fadeFrames * 2 >= totalFrames) return;
        for (var f = 0; f < fadeFrames; f++)
        {
            var gainIn = (float)(0.5 * (1.0 - Math.Cos(Math.PI * f / fadeFrames)));
            var gainOut = (float)(0.5 * (1.0 + Math.Cos(Math.PI * f / fadeFrames)));
            var endIdx = (totalFrames - fadeFrames + f) * channels;
            for (var c = 0; c < channels; c++)
            {
                samples[f * channels + c] *= gainIn;
                samples[endIdx + c] *= gainOut;
            }
        }
    }
}

public sealed record LoopCacheEntry(
    string FilePath,
    string Sha256,
    string AlgorithmVersion,
    LoopAnalysisResult Analysis,
    double? ManualBpmOverride = null,
    long? ManualDownbeatOverride = null);

/// <summary>Persistenter Cache für Loop-Analysen und Validierungsstatus (A6).</summary>
public static class LoopAnalysisCache
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string DefaultCachePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "loop_cache.json");

    public static async Task<LoopAnalysisResult> GetOrAnalyzeAsync(
        string filePath,
        double? manualBpm = null,
        long? manualDownbeatFrame = null,
        string? cachePath = null,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(filePath);
        var sha = await ComputeSha256Async(fullPath, cancellationToken).ConfigureAwait(false);
        var storePath = cachePath ?? DefaultCachePath;
        var cache = LoadAll(storePath);

        if (manualBpm is null && manualDownbeatFrame is null &&
            cache.TryGetValue(fullPath, out var existing) &&
            string.Equals(existing.Sha256, sha, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.AlgorithmVersion, LoopAnalyzer.AlgorithmVersion, StringComparison.Ordinal))
        {
            return existing.Analysis;
        }

        using var doc = AudioDocument.Load(fullPath);
        doc.EnsureMaterialized();
        var result = LoopAnalyzer.Analyze(doc.Samples, doc.Channels, doc.SampleRate, manualBpm, manualDownbeatFrame);
        cache[fullPath] = new LoopCacheEntry(fullPath, sha, LoopAnalyzer.AlgorithmVersion, result, manualBpm, manualDownbeatFrame);
        SaveAll(storePath, cache);
        return result;
    }

    public static Dictionary<string, LoopCacheEntry> LoadAll(string? cachePath = null)
    {
        var target = cachePath ?? DefaultCachePath;
        try
        {
            if (!File.Exists(target)) return new Dictionary<string, LoopCacheEntry>(StringComparer.OrdinalIgnoreCase);
            var list = JsonSerializer.Deserialize<List<LoopCacheEntry>>(File.ReadAllText(target), JsonOptions);
            return list?.ToDictionary(e => e.FilePath, StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, LoopCacheEntry>(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, LoopCacheEntry>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void SaveAll(string cachePath, Dictionary<string, LoopCacheEntry> entries)
    {
        var dir = Path.GetDirectoryName(cachePath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(cachePath, JsonSerializer.Serialize(entries.Values.ToList(), JsonOptions));
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }
}
