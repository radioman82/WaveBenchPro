using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using WellenEditor;
using Xunit;

namespace WellenEditor.Tests;

public sealed class LoopAnalyzerTests
{
    private static float[] GenerateSyntheticDrumLoop(
        int sampleRate,
        double bpm,
        int bars,
        double leadInMs = 0,
        double tailMs = 0,
        double pickupMsBeforeBeat1 = 0,
        double swingRatio = 0.0)
    {
        var beatSec = 60.0 / bpm;
        var barFrames = (int)Math.Round(sampleRate * beatSec * 4);
        var leadFrames = (int)Math.Round(sampleRate * leadInMs / 1000.0);
        var tailFrames = (int)Math.Round(sampleRate * tailMs / 1000.0);
        var totalFrames = leadFrames + barFrames * bars + tailFrames;
        var stereo = new float[totalFrames * 2];

        void AddHit(long startFrame, float freq, float amp, double decayMs)
        {
            var len = (int)Math.Round(sampleRate * decayMs / 1000.0);
            for (var i = 0; i < len && startFrame + i < totalFrames; i++)
            {
                if (startFrame + i < 0) continue;
                var t = i / (double)sampleRate;
                var env = MathF.Exp((float)(-t * 1000.0 / (decayMs * 0.25)));
                var val = amp * env * MathF.Sin(2f * MathF.PI * freq * (float)t);
                var idx = (int)(startFrame + i) * 2;
                stereo[idx] += val;
                stereo[idx + 1] += val * 0.98f;
            }
        }

        if (pickupMsBeforeBeat1 > 0 && leadFrames > 0)
        {
            var pickupFrame = leadFrames - (long)Math.Round(sampleRate * pickupMsBeforeBeat1 / 1000.0);
            AddHit(Math.Max(0, pickupFrame), 420f, 0.22f, 40);
        }

        for (var bar = 0; bar < bars; bar++)
        {
            for (var beat = 0; beat < 4; beat++)
            {
                var beatFrame = leadFrames + (long)Math.Round((bar * 4 + beat) * beatSec * sampleRate);
                // Beat 1 hat extra Punch für Downbeat-Erkennung
                var kickAmp = beat == 0 ? 0.85f : 0.62f;
                AddHit(beatFrame, beat == 0 ? 60f : 65f, kickAmp, 140);

                // Snare auf 2 und 4
                if (beat is 1 or 3)
                    AddHit(beatFrame, 210f, 0.35f, 95);

                // Offbeat-HiHat (mit optionalem Swing)
                var offbeatOffset = beatSec * (0.5 + swingRatio * 0.12) * sampleRate;
                AddHit(beatFrame + (long)Math.Round(offbeatOffset), 3200f, 0.18f, 35);
            }
        }

        // Leichte Hallfahne im Tail falls tailMs > 0
        if (tailFrames > 0)
        {
            var tailStart = leadFrames + barFrames * bars;
            for (var i = 0; i < tailFrames && tailStart + i < totalFrames; i++)
            {
                var env = 0.08f * MathF.Exp(-i / (float)(sampleRate * 0.15));
                var val = env * MathF.Sin(2f * MathF.PI * 180f * i / sampleRate);
                stereo[(tailStart + i) * 2] += val;
                stereo[(tailStart + i) * 2 + 1] += val;
            }
        }

        for (var i = 0; i < stereo.Length; i++)
            stereo[i] = Math.Clamp(stereo[i], -0.95f, 0.95f);

        return stereo;
    }

    [Theory]
    [InlineData(44100, 120.0, 4, 0.0, 0.0)]
    [InlineData(48000, 126.0, 4, 35.0, 220.0)]
    [InlineData(44100, 95.0, 4, 20.0, 150.0)]
    [InlineData(48000, 138.0, 4, 0.0, 100.0)]
    public void AnalyzeAndExtract_SyntheticLoops_MeetsAccuracyAndDriftTargets(
        int sampleRate, double trueBpm, int sourceBars, double leadInMs, double tailMs)
    {
        var samples = GenerateSyntheticDrumLoop(sampleRate, trueBpm, sourceBars, leadInMs, tailMs);
        var analysis = LoopAnalyzer.Analyze(samples, 2, sampleRate);

        analysis.Category.Should().Be(SampleCategory.RhythmicLoop);
        analysis.Bpm.Should().NotBeNull();
        Math.Abs(analysis.Bpm!.Value - trueBpm).Should().BeLessThanOrEqualTo(0.4);

        var expectedDownbeatMs = leadInMs;
        var actualDownbeatMs = analysis.DownbeatFrame * 1000.0 / sampleRate;
        Math.Abs(actualDownbeatMs - expectedDownbeatMs).Should().BeLessThanOrEqualTo(5.0);

        var extract = LoopAnalyzer.ExtractAndValidateLoop(samples, 2, sampleRate, bars: 2);
        extract.Validation.Status.Should().Be(LoopValidationStatus.Validated);
        Math.Abs(extract.Validation.ActualFrames - extract.Validation.ExpectedFrames).Should().BeLessThanOrEqualTo(1);
        extract.Validation.MaxDriftOver32RepsFrames.Should().BeLessThanOrEqualTo(1);
        extract.Validation.ClippingSamples.Should().Be(0);
    }

    [Fact]
    public void Analyze_PickupBeforeBeat1_And_Swing_StillFindsDownbeatAndTempo()
    {
        const int sr = 44100;
        var samples = GenerateSyntheticDrumLoop(sr, 124.0, bars: 4, leadInMs: 140.0, tailMs: 120.0, pickupMsBeforeBeat1: 90.0, swingRatio: 0.6);
        var analysis = LoopAnalyzer.Analyze(samples, 2, sr);

        analysis.Category.Should().Be(SampleCategory.RhythmicLoop);
        analysis.Bpm.Should().NotBeNull();
        Math.Abs(analysis.Bpm!.Value - 124.0).Should().BeLessThanOrEqualTo(0.5);
        var downbeatMs = analysis.DownbeatFrame * 1000.0 / sr;
        Math.Abs(downbeatMs - 140.0).Should().BeLessThanOrEqualTo(10.0);
    }

    [Fact]
    public void Analyze_OneShot_And_TonalLoop_AreClassifiedSeparately()
    {
        const int sr = 44100;
        // Kurzer One-Shot (< 0.4 s)
        var oneShot = new float[(int)(sr * 0.3) * 2];
        for (var i = 0; i < oneShot.Length / 2; i++)
        {
            var env = MathF.Exp(-i / (float)(sr * 0.04));
            var v = 0.7f * env * MathF.Sin(2f * MathF.PI * 110f * i / sr);
            oneShot[i * 2] = v;
            oneShot[i * 2 + 1] = v;
        }
        var oneShotRes = LoopAnalyzer.Analyze(oneShot, 2, sr);
        oneShotRes.Category.Should().Be(SampleCategory.OneShot);

        // Tonale Fläche / Synth-Loop (gleichmäßiger A4-Akkord über 4 Takte @ 120 BPM = 8 s)
        var tonal = new float[sr * 8 * 2];
        for (var i = 0; i < sr * 8; i++)
        {
            var v = 0.3f * MathF.Sin(2f * MathF.PI * 440f * i / sr)
                  + 0.2f * MathF.Sin(2f * MathF.PI * 554.37f * i / sr)
                  + 0.2f * MathF.Sin(2f * MathF.PI * 659.25f * i / sr);
            tonal[i * 2] = v;
            tonal[i * 2 + 1] = v;
        }
        var tonalRes = LoopAnalyzer.Analyze(tonal, 2, sr);
        tonalRes.Category.Should().Be(SampleCategory.TonalLoop);
        tonalRes.EstimatedKey.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void ExtractAndValidateLoop_WithTargetBpmStretch_PreservesExactTargetFrames()
    {
        const int sr = 44100;
        var samples = GenerateSyntheticDrumLoop(sr, 120.0, bars: 4);
        var extract = LoopAnalyzer.ExtractAndValidateLoop(samples, 2, sr, bars: 2, manualBpm: 120.0, targetBpm: 128.0);

        extract.TargetBpm.Should().Be(128.0);
        extract.Validation.Status.Should().Be(LoopValidationStatus.Validated);
        Math.Abs(extract.Validation.ActualFrames - extract.Validation.ExpectedFrames).Should().BeLessThanOrEqualTo(1);
        extract.Validation.MaxDriftOver32RepsFrames.Should().BeLessThanOrEqualTo(1);
    }

    [Fact]
    public void ValidateLoopBuffer_RejectsIrregularOrWrongLengthBuffer()
    {
        const int sr = 44100;
        var wrongLength = new float[sr * 2]; // 1 Sekunde statt 2 Sekunden bei 120 BPM 1 Takt
        var report = LoopAnalyzer.ValidateLoopBuffer(wrongLength, 2, sr, expectedBpm: 120.0, beatsPerBar: 4, barCount: 1, tempoConfidence: 0.9, phaseConfidence: 0.9);
        report.Status.Should().Be(LoopValidationStatus.Rejected);
        report.Issues.Should().NotBeEmpty();
    }

    [Fact]
    public async Task LoopAnalysisCache_PersistsAndInvalidatesOnFileChange()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wb_loopcache_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var wavPath = Path.Combine(dir, "loop.wav");
            var cachePath = Path.Combine(dir, "loop_cache.json");
            var s1 = GenerateSyntheticDrumLoop(44100, 120.0, 2);
            using (var doc = AudioDocument.FromSamples(s1, 2, 44100))
                doc.SaveAsWave(wavPath);

            var r1 = await LoopAnalysisCache.GetOrAnalyzeAsync(wavPath, cachePath: cachePath);
            r1.Bpm.Should().NotBeNull();
            File.Exists(cachePath).Should().BeTrue();

            var r2 = await LoopAnalysisCache.GetOrAnalyzeAsync(wavPath, cachePath: cachePath);
            r2.Bpm.Should().Be(r1.Bpm);

            // Datei ändern -> SHA-256 ändert sich -> Cache invalidiert
            var s2 = GenerateSyntheticDrumLoop(44100, 132.0, 2);
            using (var doc2 = AudioDocument.FromSamples(s2, 2, 44100))
                doc2.SaveAsWave(wavPath);

            var r3 = await LoopAnalysisCache.GetOrAnalyzeAsync(wavPath, cachePath: cachePath);
            Math.Abs(r3.Bpm!.Value - 132.0).Should().BeLessThanOrEqualTo(0.5);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SampleFactory_FilterLibrary_RespectsValidatedOnlyFlag()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wb_sf_filter_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var entries = new List<SampleFactoryManifestEntry>
            {
                new("1", "a.wav", "a.wav", "Synth", "id1", "Bass", "House", 126, "Am", null, 4, 44100, 2, 1.9, -1, 126, 0.9, "Am", 0.9, "h1", DateTime.UtcNow, SampleCategory.RhythmicLoop, LoopValidationStatus.Validated, 0, 0.9),
                new("2", "b.wav", "b.wav", "Synth", "id1", "Bass", "House", 126, "Am", null, 4, 44100, 2, 1.9, -1, 126, 0.4, "Am", 0.9, "h2", DateTime.UtcNow, SampleCategory.RhythmicLoop, LoopValidationStatus.Unverified, 0, 0.4)
            };
            var json = System.Text.Json.JsonSerializer.Serialize(entries, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
            File.WriteAllText(Path.Combine(dir, "sample_manifest.json"), json);

            SampleFactory.FilterLibrary(dir, validatedOnly: false).Should().HaveCount(2);
            var validOnly = SampleFactory.FilterLibrary(dir, validatedOnly: true);
            validOnly.Should().ContainSingle();
            validOnly[0].Id.Should().Be("1");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ExtractAndValidateAllLoops_SplitsLongSongIntoAllValidBars()
    {
        const int sr = 44100;
        // 8 Takte bei 120 BPM mit Vorlauf -> muss bei bars=2 genau 4 vollständige 2-Takt-Loops liefern
        var song = GenerateSyntheticDrumLoop(sr, 120.0, bars: 8, leadInMs: 40.0, tailMs: 120.0);
        var loops = LoopAnalyzer.ExtractAndValidateAllLoops(song, 2, sr, bars: 2);

        loops.Should().HaveCount(4);
        foreach (var lp in loops)
        {
            lp.Validation.Status.Should().Be(LoopValidationStatus.Validated);
            lp.Validation.MaxDriftOver32RepsFrames.Should().BeLessThanOrEqualTo(1);
        }
        loops[1].DownbeatFrame.Should().BeGreaterThan(loops[0].DownbeatFrame);
        loops[3].DownbeatFrame.Should().BeGreaterThan(loops[2].DownbeatFrame);
    }
}
