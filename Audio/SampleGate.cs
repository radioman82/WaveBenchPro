using System;
using System.Linq;

namespace WellenEditor;

public sealed record SampleGateResult(
    bool Accepted,
    string? Reason,
    double PeakDbfs,
    double RmsDbfs,
    double DcOffset,
    double DurationSeconds,
    int ActiveSamples,
    LoopValidationStatus? LoopStatus = null,
    double? PhaseConfidence = null);

/// <summary>
/// Quality gates for rendered Sample Factory candidates (silence, clipping, DC offset, duration, spike, and loop seam).
/// </summary>
public static class SampleGate
{
    public const double SilenceThresholdDbfs = -50.0;
    public const double ClippingThresholdLinear = 0.999;
    public const double MaxDcOffsetLinear = 0.05;
    public const double MinDurationRatio = 0.5;
    public const int MinActiveSamples = 16;

    public static SampleGateResult Evaluate(
        float[] stereoSamples,
        int sampleRate,
        string roleOrBucket,
        double expectedDurationSeconds,
        double bpm = 120.0)
    {
        ArgumentNullException.ThrowIfNull(stereoSamples);
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        int frames = stereoSamples.Length / 2;
        double duration = frames / (double)sampleRate;
        if (stereoSamples.Length < 2 || frames == 0)
        {
            return new SampleGateResult(false, "empty_audio: buffer contains no samples", -120.0, -120.0, 0.0, 0.0, 0);
        }

        double sumSq = 0.0;
        double sum = 0.0;
        float peak = 0f;
        int activeSamples = 0;

        for (int i = 0; i < stereoSamples.Length; i++)
        {
            float s = stereoSamples[i];
            float abs = MathF.Abs(s);
            if (abs > peak) peak = abs;
            if (abs > 1e-4f) activeSamples++;
            sum += s;
            sumSq += s * (double)s;
        }

        double rms = Math.Sqrt(sumSq / stereoSamples.Length);
        double dcOffset = sum / stereoSamples.Length;
        double peakDbfs = peak > 1e-9f ? 20.0 * Math.Log10(peak) : -120.0;
        double rmsDbfs = rms > 1e-9 ? 20.0 * Math.Log10(rms) : -120.0;

        if (rmsDbfs < SilenceThresholdDbfs || peak <= 1e-6f)
        {
            return new SampleGateResult(
                false,
                $"silent: RMS {rmsDbfs:0.0} dBFS is below {SilenceThresholdDbfs:0} dBFS",
                peakDbfs, rmsDbfs, dcOffset, duration, activeSamples);
        }

        if (peak >= ClippingThresholdLinear)
        {
            return new SampleGateResult(
                false,
                $"clipping: peak {peakDbfs:0.2} dBFS reaches full scale",
                peakDbfs, rmsDbfs, dcOffset, duration, activeSamples);
        }

        if (Math.Abs(dcOffset) > MaxDcOffsetLinear)
        {
            return new SampleGateResult(
                false,
                $"dc_offset: mean DC offset {dcOffset:0.000} exceeds {MaxDcOffsetLinear:0.000}",
                peakDbfs, rmsDbfs, dcOffset, duration, activeSamples);
        }

        double minDuration = Math.Max(0.25, expectedDurationSeconds * MinDurationRatio);
        if (duration < minDuration)
        {
            return new SampleGateResult(
                false,
                $"duration_too_short: {duration:0.2f}s < minimum {minDuration:0.2f}s",
                peakDbfs, rmsDbfs, dcOffset, duration, activeSamples);
        }

        if (activeSamples < MinActiveSamples)
        {
            return new SampleGateResult(
                false,
                $"impulse_spike: only {activeSamples} active samples (< {MinActiveSamples})",
                peakDbfs, rmsDbfs, dcOffset, duration, activeSamples);
        }

        // Documented H4.3 rule:
        // Loop-seam validation applies only to loop-oriented roles (Bass, Pad, Keys, Lead, Pluck, Chords).
        // Drums and OneShot roles are exempt.
        // For loop roles: LoopValidationStatus.Rejected is rejected; LoopValidationStatus.Unverified is accepted
        // and explicitly marked Unverified so ambient/slow-attack pads are not falsely discarded.
        bool isDrumOrOneShot = string.Equals(roleOrBucket, "Drums", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(roleOrBucket, "OneShot", StringComparison.OrdinalIgnoreCase);

        if (isDrumOrOneShot)
        {
            return new SampleGateResult(true, null, peakDbfs, rmsDbfs, dcOffset, duration, activeSamples);
        }

        var loopAnalysis = LoopAnalyzer.Analyze(stereoSamples, 2, sampleRate, manualBpm: bpm);
        if (loopAnalysis.ValidationStatus == LoopValidationStatus.Rejected)
        {
            return new SampleGateResult(
                false,
                $"loop_seam_rejected: loop validation failed (phase={loopAnalysis.PhaseConfidence:0.00})",
                peakDbfs, rmsDbfs, dcOffset, duration, activeSamples,
                loopAnalysis.ValidationStatus, loopAnalysis.PhaseConfidence);
        }

        return new SampleGateResult(
            true,
            null,
            peakDbfs,
            rmsDbfs,
            dcOffset,
            duration,
            activeSamples,
            loopAnalysis.ValidationStatus,
            loopAnalysis.PhaseConfidence);
    }
}
