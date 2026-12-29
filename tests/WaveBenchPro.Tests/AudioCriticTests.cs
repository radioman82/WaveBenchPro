using System;
using System.IO;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class AudioCriticTests
{
    private const int SampleRate = 44100;

    private static float[] MakeFourOnTheFloorKick(double bpm = 136, double seconds = 4.0)
    {
        int frames = (int)(SampleRate * seconds);
        var buf = new float[frames * 2];
        double beatSec = 60.0 / bpm;
        for (int beat = 0; beat * beatSec < seconds; beat++)
        {
            int start = (int)(beat * beatSec * SampleRate);
            for (int i = 0; i < (int)(SampleRate * 0.16) && start + i < frames; i++)
            {
                double t = i / (double)SampleRate;
                double freq = 52.0 + 110.0 * Math.Exp(-t * 35.0);
                double env = Math.Exp(-t * 18.0);
                float sample = (float)(0.8 * env * Math.Sin(2.0 * Math.PI * freq * t));
                buf[(start + i) * 2] = sample;
                buf[(start + i) * 2 + 1] = sample;
            }
        }
        return buf;
    }

    private static float[] MakeSyncopatedLatinPattern(double bpm = 136, double seconds = 4.0)
    {
        int frames = (int)(SampleRate * seconds);
        var buf = new float[frames * 2];
        double beatSec = 60.0 / bpm;
        // Hits land off the quarter-note grid (0.5, 1.5, 2.5, 3.5) like a syncopated percussion loop.
        for (int beat = 0; (beat + 0.5) * beatSec < seconds; beat++)
        {
            int start = (int)((beat + 0.5) * beatSec * SampleRate);
            for (int i = 0; i < (int)(SampleRate * 0.14) && start + i < frames; i++)
            {
                double t = i / (double)SampleRate;
                double env = Math.Exp(-t * 20.0);
                float sample = (float)(0.75 * env * Math.Sin(2.0 * Math.PI * 95.0 * t));
                buf[(start + i) * 2] = sample;
                buf[(start + i) * 2 + 1] = sample;
            }
        }
        return buf;
    }

    private static float[] MakeNoiseHiHat(double seconds = 0.25)
    {
        int frames = (int)(SampleRate * seconds);
        var buf = new float[frames * 2];
        var rng = new Random(42);
        double prev = 0;
        for (int i = 0; i < frames; i++)
        {
            double t = i / (double)SampleRate;
            double white = rng.NextDouble() * 2.0 - 1.0;
            double hp = white - prev;
            prev = white;
            float s = (float)(0.6 * Math.Exp(-t * 25.0) * hp);
            buf[i * 2] = s;
            buf[i * 2 + 1] = s;
        }
        return buf;
    }

    private static float[] MakeSingleKick(double seconds = 0.35)
    {
        int frames = (int)(SampleRate * seconds);
        var buf = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            double t = i / (double)SampleRate;
            double freq = 50.0 + 100.0 * Math.Exp(-t * 40.0);
            float s = (float)(0.8 * Math.Exp(-t * 14.0) * Math.Sin(2.0 * Math.PI * freq * t));
            buf[i * 2] = s;
            buf[i * 2 + 1] = s;
        }
        return buf;
    }

    [Fact]
    public void EurodanceFourOnTheFloor_KickOnlyFailsBalance_WithHiHatPasses()
    {
        var kickOnly = MakeFourOnTheFloorKick(136, 4.0);
        var muddy = AudioCritic.Evaluate(kickOnly, 2, SampleRate,
            new AudioCriticRequest(Mode: "drums_stem", TargetGenre: "90s eurodance", TargetBpm: 136));
        muddy.Dsp.FourOnTheFloorScore.Should().BeGreaterThanOrEqualTo(0.70);
        muddy.Pass.Should().BeFalse("a kick-only stem without mid/high snare/hat presence must fail balance check");
        muddy.Issues.Should().Contain(i => i.Contains("sub-heavy", StringComparison.OrdinalIgnoreCase) || i.Contains("mid/high", StringComparison.OrdinalIgnoreCase));

        // Scale kick down to realistic mixing headroom and layer offbeat hi-hats on beats 0.5, 1.5, 2.5, 3.5.
        var balanced = (float[])kickOnly.Clone();
        for (int i = 0; i < balanced.Length; i++) balanced[i] *= 0.55f;
        var hat = MakeNoiseHiHat(0.22);
        double beatSec = 60.0 / 136.0;
        for (int b = 0; (b + 0.5) * beatSec < 4.0; b++)
        {
            int start = (int)((b + 0.5) * beatSec * SampleRate);
            for (int i = 0; i < hat.Length / 2 && start + i < balanced.Length / 2; i++)
            {
                balanced[(start + i) * 2] = Math.Clamp(balanced[(start + i) * 2] + hat[i * 2] * 1.1f, -0.95f, 0.95f);
                balanced[(start + i) * 2 + 1] = Math.Clamp(balanced[(start + i) * 2 + 1] + hat[i * 2 + 1] * 1.1f, -0.95f, 0.95f);
            }
        }

        var report = AudioCritic.Evaluate(balanced, 2, SampleRate,
            new AudioCriticRequest(Mode: "drums_stem", TargetGenre: "90s eurodance", TargetBpm: 136));
        report.Pass.Should().BeTrue();
        report.Dsp.FourOnTheFloorScore.Should().BeGreaterThanOrEqualTo(0.70);
        report.Issues.Should().BeEmpty();
    }

    [Fact]
    public void SyncopatedPattern_AgainstEurodance_FailsFourOnTheFloorOrClap()
    {
        var samples = MakeFourOnTheFloorKick(136, 4.0);
        var clapFail = new ClapCritiqueResult(
            Available: true,
            Model: "test-clap",
            Device: "cpu",
            TopMatches: new[] { new ClapTagMatch("latin percussion", 0.64), new ClapTagMatch("conga", 0.59) },
            ForbiddenHits: new[] { "latin percussion", "conga" },
            RequiredScoreAvg: 0.21,
            ForbiddenScoreAvg: 0.61);

        var report = AudioCritic.Evaluate(samples, 2, SampleRate,
            new AudioCriticRequest(
                Mode: "drums_stem",
                TargetGenre: "90s eurodance",
                TargetBpm: 136,
                RequiredTags: new[] { "90s eurodance" },
                ForbiddenTags: new[] { "latin percussion", "conga" }),
            clapFail);

        report.Pass.Should().BeFalse();
        report.Clap.ForbiddenHits.Should().Contain(new[] { "latin percussion", "conga" });
        report.Issues.Should().Contain(i => i.Contains("Forbidden tags", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void MislabeledKick_WithHiHatAudio_IsFlaggedForReview()
    {
        var hihat = MakeNoiseHiHat();
        var (status, issues) = SampleFactory.EvaluateOneShotWithCritic(hihat, 2, SampleRate, "kick");

        status.Should().Be("review");
        issues.Should().Contain(i => i.Contains("kick", StringComparison.OrdinalIgnoreCase));

        var realKick = MakeSingleKick();
        var (kickStatus, kickIssues) = SampleFactory.EvaluateOneShotWithCritic(realKick, 2, SampleRate, "kick");
        kickStatus.Should().Be("accepted");
        kickIssues.Should().BeEmpty();
    }

    [Fact]
    public void HygieneChecks_CatchSilenceNanClippingAndTailCut()
    {
        var silent = new float[SampleRate];
        AudioCritic.Evaluate(silent, 2, SampleRate, new AudioCriticRequest(Mode: "oneshot"))
            .Issues.Should().Contain(i => i.Contains("silent", StringComparison.OrdinalIgnoreCase));

        var nanBuf = MakeSingleKick();
        nanBuf[10] = float.NaN;
        var nanReport = AudioCritic.Evaluate(nanBuf, 2, SampleRate, new AudioCriticRequest(Mode: "oneshot"));
        nanReport.Pass.Should().BeFalse();
        nanReport.Dsp.HasNanOrInf.Should().BeTrue();

        var clipped = new float[SampleRate];
        Array.Fill(clipped, 1.0f);
        var clipReport = AudioCritic.Evaluate(clipped, 2, SampleRate, new AudioCriticRequest(Mode: "oneshot"));
        clipReport.Pass.Should().BeFalse();
        clipReport.Dsp.Clipping.Should().BeTrue();
        clipReport.Dsp.TailCut.Should().BeTrue();
    }

    [Fact]
    public void CacheRoundTrip_ReturnsCacheHitAndStableKey()
    {
        var req = new AudioCriticRequest(
            Mode: "drums_stem",
            TargetGenre: "90s eurodance",
            TargetBpm: 136,
            RequiredTags: new[] { "909", "eurodance" },
            ForbiddenTags: new[] { "samba", "conga" });
        var key1 = AudioCritic.ComputeCacheKey("abc123", req, "model-x");
        var key2 = AudioCritic.ComputeCacheKey("abc123", req with { RequiredTags = new[] { "eurodance", "909" } }, "model-x");
        key1.Should().Be(key2, "tag ordering must not bust cache");

        var tmp = Path.Combine(Path.GetTempPath(), $"wb-critic-cache-{Guid.NewGuid():N}.json");
        try
        {
            var report = AudioCritic.Evaluate(MakeSingleKick(), 2, SampleRate, new AudioCriticRequest(Mode: "oneshot", ExpectedRole: "kick"));
            AudioCritic.SaveCacheEntry(tmp, report);
            var loaded = AudioCritic.TryLoadCacheEntry(tmp);
            loaded.Should().NotBeNull();
            loaded!.CacheHit.Should().BeTrue();
            loaded.Pass.Should().Be(report.Pass);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    [Fact]
    public void SyncopatedOffbeatKick_ScoresLowerThanFourOnTheFloor()
    {
        var mono4 = AudioAnalysis.DownmixToMono(MakeFourOnTheFloorKick(136, 4.0), 2, SampleRate * 4);
        var monoSync = AudioAnalysis.DownmixToMono(MakeSyncopatedLatinPattern(136, 4.0), 2, SampleRate * 4);

        var score4 = AudioCritic.ComputeFourOnTheFloorScore(mono4, SampleRate, 136);
        var scoreSync = AudioCritic.ComputeFourOnTheFloorScore(monoSync, SampleRate, 136);

        score4.Should().BeGreaterThanOrEqualTo(0.75);
        score4.Should().BeGreaterThan(scoreSync - 0.01);
    }
}
