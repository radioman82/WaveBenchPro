using System;
using System.Collections.Generic;
using System.IO;

namespace WellenEditor;

public sealed record SilenceRegion(long StartFrame, long EndFrame, double StartSeconds, double EndSeconds);
public sealed record AudioSlice(int Index, long StartFrame, long EndFrame, double DurationSeconds, float[] Samples);

/// <summary>
/// Smart audio editing helpers: silence detection, transient detection, auto-slicing,
/// zero-crossing loop crossfades and batch normalization.
/// </summary>
public static class SmartAudioEditor
{
    public static IReadOnlyList<SilenceRegion> DetectSilenceRegions(
        float[] samples, int channels, int sampleRate, double thresholdDb = -45.0, double minDurationMs = 150.0)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        var frames = samples.Length / channels;
        var threshold = (float)Math.Pow(10.0, thresholdDb / 20.0);
        var minFrames = Math.Max(1, (long)(sampleRate * (minDurationMs / 1000.0)));
        var regions = new List<SilenceRegion>();

        long? silenceStart = null;
        for (long f = 0; f < frames; f++)
        {
            float peak = 0;
            var idx = f * channels;
            for (var c = 0; c < channels; c++) peak = Math.Max(peak, Math.Abs(samples[idx + c]));

            if (peak <= threshold)
            {
                silenceStart ??= f;
            }
            else if (silenceStart.HasValue)
            {
                if (f - silenceStart.Value >= minFrames)
                    regions.Add(new SilenceRegion(silenceStart.Value, f, silenceStart.Value / (double)sampleRate, f / (double)sampleRate));
                silenceStart = null;
            }
        }

        if (silenceStart.HasValue && frames - silenceStart.Value >= minFrames)
            regions.Add(new SilenceRegion(silenceStart.Value, frames, silenceStart.Value / (double)sampleRate, frames / (double)sampleRate));

        return regions;
    }

    public static IReadOnlyList<long> DetectTransients(
        float[] samples, int channels, int sampleRate, double sensitivity = 0.35, double minIntervalMs = 80.0)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        var frames = samples.Length / channels;
        var hop = Math.Max(1, sampleRate / 200); // 5ms
        var envLen = frames / hop;
        if (envLen < 3) return Array.Empty<long>();

        var env = new double[envLen];
        double maxEnv = 0;
        for (var i = 0; i < envLen; i++)
        {
            double sum = 0;
            var start = i * hop;
            for (var j = 0; j < hop; j++)
            {
                var baseIdx = (start + j) * channels;
                for (var c = 0; c < channels; c++) sum += Math.Abs(samples[baseIdx + c]);
            }
            env[i] = sum / (hop * channels);
            if (env[i] > maxEnv) maxEnv = env[i];
        }

        if (maxEnv <= 1e-6) return Array.Empty<long>();
        var minDelta = maxEnv * Math.Clamp(1.0 - sensitivity, 0.05, 0.95) * 0.45;
        var minGapFrames = Math.Max(1, (long)(sampleRate * (minIntervalMs / 1000.0)));

        var transients = new List<long>();
        long lastFrame = -minGapFrames;
        for (var i = 1; i < envLen; i++)
        {
            var delta = env[i] - env[i - 1];
            if (delta >= minDelta)
            {
                var frame = FindZeroCrossing(samples, channels, (long)i * hop, Math.Min(hop, 256));
                if (frame - lastFrame >= minGapFrames)
                {
                    transients.Add(frame);
                    lastFrame = frame;
                }
            }
        }
        return transients;
    }

    public static IReadOnlyList<AudioSlice> SliceAtTransients(
        float[] samples, int channels, int sampleRate, double sensitivity = 0.35, double minIntervalMs = 80.0)
    {
        var frames = samples.Length / channels;
        if (frames == 0) return Array.Empty<AudioSlice>();

        var points = new List<long> { 0 };
        foreach (var t in DetectTransients(samples, channels, sampleRate, sensitivity, minIntervalMs))
        {
            if (t > points[^1] && t < frames) points.Add(t);
        }
        if (points[^1] != frames) points.Add(frames);

        var slices = new List<AudioSlice>();
        for (var i = 0; i < points.Count - 1; i++)
        {
            var start = points[i];
            var end = points[i + 1];
            var len = (int)((end - start) * channels);
            var sliceSamples = new float[len];
            Array.Copy(samples, start * channels, sliceSamples, 0, len);
            slices.Add(new AudioSlice(i, start, end, (end - start) / (double)sampleRate, sliceSamples));
        }
        return slices;
    }

    /// <summary>Erkennt taktsynchrone Sample-Abschnitte (z. B. 1, 2 oder 4 Takte) anhand von BPM und erstem Beat-Transienten.</summary>
    public static IReadOnlyList<AudioSlice> DetectBarAlignedSlices(
        float[] samples,
        int channels,
        int sampleRate,
        int barsPerSlice = 4,
        double? bpmOverride = null,
        int beatsPerBar = 4,
        bool snapToZeroCrossing = true,
        bool skipSilentSlices = true)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (channels <= 0 || sampleRate <= 0 || barsPerSlice <= 0 || beatsPerBar <= 0)
            return Array.Empty<AudioSlice>();

        var totalFrames = samples.Length / channels;
        if (totalFrames < sampleRate / 4) return Array.Empty<AudioSlice>();

        var bpm = bpmOverride is > 20 and <= 300
            ? bpmOverride.Value
            : (AudioAnalysis.Analyze(samples, channels, sampleRate).EstimatedBpm ?? 120.0);

        var framesPerBeat = 60.0 / bpm * sampleRate;
        var sliceFrames = barsPerSlice * beatsPerBar * framesPerBeat;
        if (sliceFrames < 16) return Array.Empty<AudioSlice>();

        // Ersten hörbaren Einsatz / Downbeat finden, damit Vorlaufstille nicht das Raster verschiebt.
        long firstAudible = 0;
        for (long f = 0; f < totalFrames; f++)
        {
            var baseIdx = f * channels;
            float peak = 0;
            for (var c = 0; c < channels; c++) peak = Math.Max(peak, Math.Abs(samples[baseIdx + c]));
            if (peak >= 0.018f) { firstAudible = f; break; }
        }
        var anchor = firstAudible;
        var transients = DetectTransients(samples, channels, sampleRate, sensitivity: 0.35, minIntervalMs: 120.0);
        var firstTransient = transients.FirstOrDefault(t => t >= Math.Max(0, firstAudible - sampleRate / 20));
        if (firstTransient > 0 && Math.Abs(firstTransient - firstAudible) <= framesPerBeat * 0.25)
            anchor = firstTransient;

        var zeroRadius = Math.Max(16, sampleRate / 200); // max ±5 ms
        var slices = new List<AudioSlice>();
        for (var k = 0; ; k++)
        {
            var rawStart = anchor + (long)Math.Round(k * sliceFrames);
            var rawEnd = anchor + (long)Math.Round((k + 1) * sliceFrames);
            if (rawStart >= totalFrames) break;
            if (rawEnd > totalFrames)
            {
                if ((totalFrames - rawStart) < sliceFrames * 0.75) break;
                rawEnd = totalFrames;
            }

            var start = snapToZeroCrossing ? FindZeroCrossing(samples, channels, rawStart, zeroRadius) : rawStart;
            var end = snapToZeroCrossing ? FindZeroCrossing(samples, channels, rawEnd, zeroRadius) : rawEnd;
            start = Math.Clamp(start, 0, totalFrames - 1);
            end = Math.Clamp(end, start + 1, totalFrames);

            var frameCount = end - start;
            if (skipSilentSlices)
            {
                double sumSq = 0;
                for (var f = start; f < end; f++)
                {
                    var s = samples[f * channels];
                    sumSq += s * s;
                }
                var rms = Math.Sqrt(sumSq / frameCount);
                if (rms < 0.0018) continue; // < -55 dBFS
            }

            var sliceLen = checked((int)(frameCount * channels));
            var sliceSamples = new float[sliceLen];
            Array.Copy(samples, start * channels, sliceSamples, 0, sliceLen);
            slices.Add(new AudioSlice(slices.Count, start, end, frameCount / (double)sampleRate, sliceSamples));
        }
        return slices;
    }

    public static long FindZeroCrossing(float[] samples, int channels, long targetFrame, int searchRadiusFrames = 512)
    {
        var frames = samples.Length / channels;
        if (frames <= 1) return 0;
        var clamped = Math.Clamp(targetFrame, 0, frames - 1);
        var start = Math.Max(1, clamped - searchRadiusFrames);
        var end = Math.Min(frames - 1, clamped + searchRadiusFrames);

        long bestFrame = clamped;
        long bestDist = long.MaxValue;
        for (var f = start; f <= end; f++)
        {
            var prev = samples[(f - 1) * channels];
            var curr = samples[f * channels];
            if ((prev <= 0 && curr >= 0) || (prev >= 0 && curr <= 0))
            {
                var dist = Math.Abs(f - clamped);
                if (dist < bestDist) { bestDist = dist; bestFrame = f; }
            }
        }
        return bestFrame;
    }

    public static float[] CreateCrossfadeLoop(float[] samples, int channels, int crossfadeFrames)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var frames = samples.Length / channels;
        if (frames < 4 || crossfadeFrames <= 0) return (float[])samples.Clone();

        var cf = Math.Min(crossfadeFrames, frames / 3);
        var outFrames = frames - cf;
        var result = new float[outFrames * channels];
        Array.Copy(samples, 0, result, 0, outFrames * channels);

        for (var i = 0; i < cf; i++)
        {
            var fadeIn = (float)i / cf;
            var fadeOut = 1.0f - fadeIn;
            var tailStart = (outFrames + i) * channels;
            var headStart = i * channels;
            for (var c = 0; c < channels; c++)
            {
                result[headStart + c] = result[headStart + c] * fadeIn + samples[tailStart + c] * fadeOut;
            }
        }
        return result;
    }

    public static void NormalizeToPeakDb(float[] samples, double targetPeakDb = -1.0)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Length == 0) return;
        float peak = 0;
        for (var i = 0; i < samples.Length; i++) peak = Math.Max(peak, Math.Abs(samples[i]));
        if (peak <= 1e-9f) return;

        var target = (float)Math.Pow(10.0, targetPeakDb / 20.0);
        var gain = target / peak;
        for (var i = 0; i < samples.Length; i++) samples[i] *= gain;
    }

    public static IReadOnlyList<string> BatchNormalize(IEnumerable<string> inputPaths, string outputDirectory, double targetPeakDb = -1.0)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        Directory.CreateDirectory(outputDirectory);

        var written = new List<string>();
        foreach (var path in inputPaths)
        {
            if (!File.Exists(path)) continue;
            using var doc = AudioDocument.Load(path);
            doc.EnsureMaterialized();
            var samples = (float[])doc.Samples.Clone();
            NormalizeToPeakDb(samples, targetPeakDb);
            using var normalized = AudioDocument.FromSamples(samples, doc.Channels, doc.SampleRate, Path.GetFileName(path));
            var outPath = Path.Combine(outputDirectory, Path.GetFileNameWithoutExtension(path) + ".wav");
            normalized.SaveAsWave(outPath);
            written.Add(outPath);
        }
        return written;
    }
}
