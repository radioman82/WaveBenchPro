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
