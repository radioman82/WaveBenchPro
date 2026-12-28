using System;
using System.IO;
using System.Linq;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

[Collection("SampleFactoryEnv")]
public sealed class StyleMixAndMidiTrackTests
{
    [Fact]
    public void HighPassFilterAttenuatesLowSubAndPreservesMid()
    {
        int sr = 44100;
        var low = MakeSine(sr, 40.0, 1.0);
        var mid = MakeSine(sr, 1000.0, 1.0);

        float lowBefore = Rms(low);
        float midBefore = Rms(mid);
        StyleMixDsp.ApplyHighPassBiquad(low, sr, 180.0);
        StyleMixDsp.ApplyHighPassBiquad(mid, sr, 180.0);

        Assert.True(Rms(low) < lowBefore * 0.15f);
        Assert.True(Rms(mid) > midBefore * 0.90f);
    }

    [Fact]
    public void BeatSidechainDuckingDucksOnBeatAndRecovers()
    {
        int sr = 44100;
        var buf = Enumerable.Repeat(0.5f, sr * 2).ToArray(); // 1 second constant stereo
        StyleMixDsp.ApplyBeatSidechainDucking(buf, sr, bpm: 120.0, duckDb: 6.0, releaseMs: 150.0);

        // Right after attack (around 6 ms) gain should be ducked ~ -6 dB (~0.25)
        float duckedSample = MathF.Abs(buf[(int)(0.006 * sr) * 2]);
        // Just before next beat (0.48 s at 120 BPM) gain should be back near 0.5
        float recoveredSample = MathF.Abs(buf[(int)(0.48 * sr) * 2]);
        Assert.InRange(duckedSample, 0.22f, 0.30f);
        Assert.True(recoveredSample > 0.48f);
    }

    [Fact]
    public void SyncedStereoDelayAddsEchoTail()
    {
        int sr = 44100;
        var buf = new float[sr * 2 * 2]; // 2 seconds stereo
        // Short impulse near start
        for (int f = 0; f < 200; f++)
        {
            buf[f * 2] = 0.8f;
            buf[f * 2 + 1] = 0.8f;
        }
        StyleMixDsp.ApplySyncedStereoDelay(buf, sr, bpm: 120.0, syncDivision: "1/8d", mix: 0.25f);
        // 1/8d @ 120 BPM = 0.375 s -> check energy around 0.375 s
        int echoFrame = (int)(0.375 * sr) + 20;
        Assert.True(MathF.Abs(buf[echoFrame * 2]) > 0.1f);
    }

    [Fact]
    public void MasterToLufsReachesClubLoudnessWithoutClipping()
    {
        int sr = 44100;
        // Quiet signal around -18 to -20 LUFS
        var buf = MakeSine(sr, 220.0, 2.0, amp: 0.12f);
        var (before, after, peakDb) = StyleMixDsp.MasterToLufs(buf, sr, targetLufs: -12.5, ceilingDb: -1.0);

        Assert.True(before < -16.0);
        Assert.InRange(after, -14.0, -11.5);
        Assert.True(peakDb <= -0.99);
        Assert.All(buf, s => Assert.True(MathF.Abs(s) <= 0.90f));
    }

    [Fact]
    public void DefaultBlueprintsIncludeMixProfiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wb_mp_test_{Guid.NewGuid():N}");
        var prevEnv = Environment.GetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR");
        Environment.SetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR", tempDir);
        try
        {
            var styles = SampleFactoryWorkspace.LoadStyles();
            var euro = styles.First(s => s.StyleId == "eurodance");
            Assert.NotNull(euro.MixProfile);
            Assert.Equal(-12.5, euro.MixProfile!.TargetLufs);
            Assert.True(euro.MixProfile.RoleDefaults.ContainsKey("bass"));
            Assert.True(euro.MixProfile.RoleDefaults.ContainsKey("lead"));

            var schlager = styles.First(s => s.StyleId == "schlager_80er");
            Assert.NotNull(schlager.MixProfile);
            Assert.Equal(-13.0, schlager.MixProfile!.TargetLufs);
            Assert.True(schlager.MixProfile.RoleDefaults.ContainsKey("brass"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR", prevEnv);
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    private static float[] MakeSine(int sr, double freqHz, double sec, float amp = 0.7f)
    {
        int frames = (int)(sr * sec);
        var buf = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            float v = (float)(Math.Sin(2.0 * Math.PI * freqHz * f / sr) * amp);
            buf[f * 2] = v;
            buf[f * 2 + 1] = v;
        }
        return buf;
    }

    private static float Rms(float[] buf)
    {
        double sum = 0;
        for (int i = 0; i < buf.Length; i++) sum += buf[i] * (double)buf[i];
        return (float)Math.Sqrt(sum / Math.Max(1, buf.Length));
    }
}
