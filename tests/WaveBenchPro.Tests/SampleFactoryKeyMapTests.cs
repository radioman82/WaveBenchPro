using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

[Collection("SampleFactoryEnv")]
public sealed class SampleFactoryKeyMapTests
{
    [Fact]
    public void IsLikelyKeyMapInstrumentDetectsWavestationAndDrums()
    {
        var ci = new NAudio.Vst3.Vst3ClassInfo("00000000-0000-0000-0000-000000000001", "Test", "Audio Module Class", "Instrument", "Test", "1.0", "3.7");
        var ws = new Vst3InstrumentDescriptor("WAVESTATION", "KORG", @"C:\VST3\KORG\WAVESTATION.vst3", ci, "Instrument|Synth");
        var ga = new Vst3InstrumentDescriptor("Groove Agent SE", "Steinberg", @"C:\VST3\GA.vst3", ci, "Instrument|Drum");
        var jun = new Vst3InstrumentDescriptor("Jun-6 V", "Arturia", @"C:\VST3\Jun-6 V.vst3", ci, "Instrument|Synth");

        Assert.True(SampleFactoryKeyMap.IsLikelyKeyMapInstrument(ws));
        Assert.True(SampleFactoryKeyMap.IsLikelyKeyMapInstrument(ga));
        Assert.False(SampleFactoryKeyMap.IsLikelyKeyMapInstrument(jun));
    }

    [Fact]
    public void SliceAndAnalyzeHandlesRecordedWavSkipsSilentAndCreatesRawIndex()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wb_km_test_{Guid.NewGuid():N}");
        try
        {
            int sr = 44100;
            double slotSec = 1.0;
            int slotFrames = (int)(slotSec * sr);
            // 3 slots: slot 0 = 60 Hz kick sine, slot 1 = silence, slot 2 = bright hi-hat noise
            var buf = new float[slotFrames * 3 * 2];
            var rng = new Random(42);
            for (int f = 0; f < slotFrames / 3; f++)
            {
                float kick = MathF.Sin(2f * MathF.PI * 65f * f / sr) * MathF.Exp(-f / 4000f) * 0.8f;
                buf[f * 2] = kick;
                buf[f * 2 + 1] = kick;
            }
            for (int f = 0; f < (int)(0.12 * sr); f++)
            {
                float env = MathF.Exp(-f / 1200f) * 0.6f;
                float noise = ((float)rng.NextDouble() * 2f - 1f) * env;
                // high-pass difference so it's bright
                float prev = f > 0 ? buf[(slotFrames * 2 + f - 1) * 2] : 0f;
                float hat = (noise - prev * 0.5f) * 0.5f;
                buf[(slotFrames * 2 + f) * 2] = hat;
                buf[(slotFrames * 2 + f) * 2 + 1] = hat;
            }

            var job = new KeyMapExtractJob
            {
                Experimental = true,
                SourceType = "recorded_wav",
                Instrument = "TestKit",
                KitName = "kit1",
                OutDir = Path.Combine(tempRoot, "raw"),
                MidiStart = 36,
                MidiEnd = 38,
                SampleRate = sr,
                SlotSec = slotSec,
                StartPadSec = 0.0,
                NormalizeDb = -1.0
            };

            var idx = SampleFactoryKeyMap.SliceAndAnalyze(buf, job);
            Assert.True(idx.Experimental);
            Assert.Equal("keymap_raw", idx.Mode);
            Assert.Equal(2, idx.Samples.Count); // middle silent slot skipped!
            Assert.True(idx.Samples.ContainsKey("036_C2"));
            Assert.False(idx.Samples.ContainsKey("037_C#2"));
            Assert.True(idx.Samples.ContainsKey("038_D2"));
            Assert.Equal("kick", idx.Samples["036_C2"].Analysis.Guess);
            Assert.True(File.Exists(Path.Combine(job.OutDir, "preset_index.json")));
            Assert.True(File.Exists(Path.Combine(job.OutDir, "036_C2.wav")));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void ShapeDrumKitBuildsStyleFolderAndReverseCrash()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wb_ds_test_{Guid.NewGuid():N}");
        var prevEnv = Environment.GetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR");
        Environment.SetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR", tempDir);
        try
        {
            var rawDir = SampleFactoryKeyMap.BuildRawOutDir("WAVESTATION", "std");
            Directory.CreateDirectory(rawDir);
            int sr = 44100;
            var hit = new float[sr / 2 * 2];
            for (int f = 0; f < sr / 2; f++)
            {
                float v = MathF.Sin(2f * MathF.PI * 100f * f / sr) * MathF.Exp(-f / 5000f) * 0.7f;
                hit[f * 2] = v;
                hit[f * 2 + 1] = v;
            }
            using (var doc = AudioDocument.FromSamples(hit, 2, sr, "036_C2.wav"))
                doc.SaveAsWave(Path.Combine(rawDir, "036_C2.wav"));
            using (var doc = AudioDocument.FromSamples(hit, 2, sr, "049_Cs3.wav"))
                doc.SaveAsWave(Path.Combine(rawDir, "049_Cs3.wav"));

            var roles = new Dictionary<string, string>
            {
                ["kick"] = "036_C2.wav",
                ["crash"] = "049_Cs3.wav"
            };

            var shaped = SampleFactoryKeyMap.ShapeDrumKitForStyle("schlager_80er", "WAVESTATION", rawDir, roles);
            Assert.True(shaped.Experimental);
            Assert.Equal("drum_kit", shaped.Mode);
            Assert.True(shaped.Samples.ContainsKey("kick"));
            Assert.True(shaped.Samples.ContainsKey("crash"));
            Assert.True(shaped.Samples.ContainsKey("reverse_crash"));
            var outDir = SampleFactoryKeyMap.BuildStyleDrumDir("schlager_80er");
            Assert.True(File.Exists(Path.Combine(outDir, "reverse_crash.wav")));
            Assert.True(File.Exists(Path.Combine(outDir, "preset_index.json")));

            // Rebuilding with only a subset (kick) must KEEP existing crash & reverse_crash entries!
            var merged = SampleFactoryKeyMap.ShapeDrumKitForStyle("schlager_80er", "WAVESTATION", rawDir,
                new Dictionary<string, string> { ["kick"] = "036_C2.wav" });
            Assert.True(merged.Samples.ContainsKey("kick"));
            Assert.True(merged.Samples.ContainsKey("crash"));
            Assert.True(merged.Samples.ContainsKey("reverse_crash"));

            // Multi-Kit Pool: building two distinct kits for eurodance must store BOTH without overwriting.
            var k1 = SampleFactoryKeyMap.ShapeDrumKitForStyle("eurodance", "WAVESTATION", rawDir,
                new Dictionary<string, string> { ["kick"] = "036_C2.wav" }, kitName: "Kit1");
            var k2 = SampleFactoryKeyMap.ShapeDrumKitForStyle("eurodance", "WAVESTATION", rawDir,
                new Dictionary<string, string> { ["kick"] = "036_C2.wav", ["crash"] = "049_Cs3.wav" }, kitName: "Psychohall");
            Assert.NotEqual(k1.KitId, k2.KitId);
            Assert.Contains("+1 st", k1.Samples["kick"].Shaping);
            var kits = SampleFactoryKeyMap.ListStyleDrumKits("eurodance");
            Assert.Equal(2, kits.Count);
            Assert.Equal(k1.KitId, kits.First(k => k.IsDefault).KitId);
            Assert.Single(kits.First(k => k.KitId == k1.KitId).Samples);
            Assert.True(kits.First(k => k.KitId == k2.KitId).Samples.ContainsKey("reverse_crash"));

            SampleFactoryKeyMap.SetDefaultStyleDrumKit("eurodance", k2.KitId);
            kits = SampleFactoryKeyMap.ListStyleDrumKits("eurodance");
            Assert.Equal(k2.KitId, kits.First(k => k.IsDefault).KitId);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR", prevEnv);
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void BuildAutoRoleAssignmentsPrefersGmPositionsAndBlocksLatinStealing()
    {
        var entries = new[]
        {
            new KeyMapSampleEntry { MidiNote = 24, File = "024_C1.wav", Analysis = new KeyMapSampleAnalysis { Guess = "kick", LowRatio = 0.7, CentroidHz = 120 } },
            new KeyMapSampleEntry { MidiNote = 36, File = "036_C2.wav", Analysis = new KeyMapSampleAnalysis { Guess = "kick", LowRatio = 0.8, CentroidHz = 110 } },
            new KeyMapSampleEntry { MidiNote = 37, File = "037_Cs2.wav", Analysis = new KeyMapSampleAnalysis { Guess = "snare_clap", CentroidHz = 1800 } },
            new KeyMapSampleEntry { MidiNote = 38, File = "038_D2.wav", Analysis = new KeyMapSampleAnalysis { Guess = "snare_clap", CentroidHz = 1600 } },
            new KeyMapSampleEntry { MidiNote = 39, File = "039_Ds2.wav", Analysis = new KeyMapSampleAnalysis { Guess = "snare_clap", CentroidHz = 2200 } },
            new KeyMapSampleEntry { MidiNote = 42, File = "042_Fs2.wav", Analysis = new KeyMapSampleAnalysis { Guess = "hihat_closed", HighRatio = 0.65, CentroidHz = 7000 } },
            new KeyMapSampleEntry { MidiNote = 46, File = "046_As2.wav", Analysis = new KeyMapSampleAnalysis { Guess = "hihat_open", HighRatio = 0.6, CentroidHz = 6500 } },
            new KeyMapSampleEntry { MidiNote = 49, File = "049_Cs3.wav", Analysis = new KeyMapSampleAnalysis { Guess = "crash", HighRatio = 0.55, CentroidHz = 5500 } },
            new KeyMapSampleEntry { MidiNote = 58, File = "058_As3.wav", Analysis = new KeyMapSampleAnalysis { Guess = "hihat_closed", HighRatio = 0.7, CentroidHz = 6000 } },
            new KeyMapSampleEntry { MidiNote = 60, File = "060_C4.wav", Analysis = new KeyMapSampleAnalysis { Guess = "crash", HighRatio = 0.5, CentroidHz = 4200 } }
        };

        var map = SampleFactoryKeyMap.BuildAutoRoleAssignments(entries);
        Assert.Equal("kick", map["036_C2.wav"]);
        Assert.Equal("snare", map["038_D2.wav"]);
        Assert.Equal("clap", map["039_Ds2.wav"]);
        Assert.Equal("hihat_closed", map["042_Fs2.wav"]);
        Assert.Equal("hihat_open", map["046_As2.wav"]);
        Assert.Equal("crash", map["049_Cs3.wav"]);
        Assert.False(map.ContainsKey("024_C1.wav"));
        Assert.False(map.ContainsKey("037_Cs2.wav"));
        Assert.False(map.ContainsKey("058_As3.wav"));
        Assert.False(map.ContainsKey("060_C4.wav"));
    }
}
