using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

[Collection("SampleFactoryEnv")]
public sealed class DrumExtractionTests
{
    [Fact]
    public void ArturiaAdapterAppliesDocumentedSpecialCasesAndSeparatesStrategies()
    {
        var ci = new NAudio.Vst3.Vst3ClassInfo("75747241000000000000000000000001", "Test", "Audio Module Class", "Instrument", "Arturia", "1.0.0", "3.7");
        var vsts = new List<Vst3InstrumentDescriptor>
        {
            new("Acid V", "Arturia", @"C:\VST3\Acid V.vst3", ci, "Instrument|Synth"),
            new("Jup-8 V4", "Arturia", @"C:\VST3\Jup-8 V4.vst3", ci, "Instrument|Synth"),
            new("CZ V", "Arturia", @"C:\VST3\CZ V.vst3", ci, "Instrument|Synth"),
            new("CMI V", "Arturia", @"C:\VST3\CMI V.vst3", ci, "Instrument|Synth"),
            new("Vocoder V", "Arturia", @"C:\VST3\Vocoder V.vst3", ci, "Instrument|Synth"),
            new("Emulator II V", "Arturia", @"C:\VST3\Emulator II V.vst3", ci, "Instrument|Synth"),
            new("Jun-6 V", "Arturia", @"C:\VST3\Jun-6 V.vst3", ci, "Instrument|Synth"),
            new("Synclavier V", "Arturia", @"C:\VST3\Synclavier V.vst3", ci, "Instrument|Synth"),
        };

        var cat = new List<CatalogPresetRecord>
        {
            new() { Source = "arturia", Instrument = "Acid V", PresetName = "Uptempo Killer", Type = "Drums", Vst3Path = @"C:\VST3\Acid V.vst3", LocalPresetPath = "p1" },
            new() { Source = "arturia", Instrument = "Jup-8 V4", PresetName = "909ish Kick", Type = "Drums", Vst3Path = @"C:\VST3\Jup-8 V4.vst3", LocalPresetPath = "p2" },
            new() { Source = "arturia", Instrument = "Synclavier V", PresetName = "Kick Digi", Type = "Drums", Vst3Path = @"C:\VST3\Synclavier V.vst3", LocalPresetPath = "p3" },
            new() { Source = "arturia", Instrument = "CZ V", PresetName = "Hard Pump Kick", Type = "Drums", Vst3Path = @"C:\VST3\CZ V.vst3", LocalPresetPath = "p4" },
            new() { Source = "arturia", Instrument = "CZ V", PresetName = "Cheesy CZ101 Drumkit", Type = "Drums", Vst3Path = @"C:\VST3\CZ V.vst3", LocalPresetPath = "p5" },
            new() { Source = "arturia", Instrument = "CMI V", PresetName = "Basic Kit", Type = "Drums", Vst3Path = @"C:\VST3\CMI V.vst3", LocalPresetPath = "p6" },
            new() { Source = "arturia", Instrument = "Vocoder V", PresetName = "Create Your Own", Type = "Drums", Vst3Path = @"C:\VST3\Vocoder V.vst3", LocalPresetPath = "p7" },
            new() { Source = "arturia", Instrument = "Emulator II V", PresetName = "FM Drums & Matrix Bass", Type = "Drums", Vst3Path = @"C:\VST3\Emulator II V.vst3", LocalPresetPath = "p8" },
            new() { Source = "arturia", Instrument = "Jun-6 V", PresetName = "La Simone", Type = "Drums", Vst3Path = @"C:\VST3\Jun-6 V.vst3", LocalPresetPath = "p9" },
            new() { Source = "arturia", Instrument = "CMI V", PresetName = "SYNDRUM1", Type = "8", Vst3Path = @"C:\VST3\CMI V.vst3", LocalPresetPath = "p10" },
            new() { Source = "arturia", Instrument = "CMI V", PresetName = "Mystery Patch", Type = "8", Vst3Path = @"C:\VST3\CMI V.vst3", LocalPresetPath = "p11" },
            new() { Source = "arturia", Instrument = "CMI V", PresetName = "CYMBAL1", Type = "Drums", Bank = "CYMBALS1", Vst3Path = @"C:\VST3\CMI V.vst3", LocalPresetPath = @"C:\P\CYMBALS1\CYMBAL1" },
            new() { Source = "arturia", Instrument = "Acid V", PresetName = "Acid Loop 120", Type = "Drums", Vst3Path = @"C:\VST3\Acid V.vst3", LocalPresetPath = "p12" },
        };

        var plan = ArturiaDrumAdapter.BuildPlan(cat, vsts);
        var byName = plan.ToDictionary(j => $"{j.PluginName}/{j.PresetName}");

        Assert.Equal(24, byName["Acid V/Uptempo Killer"].TriggerNote);
        Assert.Equal(30, byName["Jup-8 V4/909ish Kick"].TriggerNote);
        Assert.Equal(36, byName["Synclavier V/Kick Digi"].TriggerNote);
        Assert.Equal(43, byName["CZ V/Hard Pump Kick"].TriggerNote);
        Assert.Equal("manual_review", byName["CZ V/Cheesy CZ101 Drumkit"].Strategy);
        Assert.Equal("key_scan_kit", byName["CMI V/Basic Kit"].Strategy);
        Assert.Equal(48, byName["CMI V/Basic Kit"].MidiStart);
        Assert.Equal(62, byName["CMI V/Basic Kit"].MidiEnd);
        Assert.Equal(24, byName["Vocoder V/Create Your Own"].MidiStart);
        Assert.Equal(30, byName["Vocoder V/Create Your Own"].MidiEnd);
        Assert.Equal(60, byName["Emulator II V/FM Drums & Matrix Bass"].ExcludeAboveMidi);
        Assert.Contains("snare_at_C2_rest_toms", byName["Jun-6 V/La Simone"].Tags);
        Assert.Equal("manual_review", byName["CMI V/SYNDRUM1"].Strategy);
        Assert.Equal("manual_review", byName["CMI V/Mystery Patch"].Strategy);
        Assert.Equal("batch1_cmi_v", byName["CMI V/CYMBAL1"].BatchGroup);
        Assert.Equal("loop_tempo_sync", byName["Acid V/Acid Loop 120"].Strategy);
    }

    [Fact]
    public async Task OrchestratorSoftDeletesMissingPluginsWithoutAborting()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wb_de_test_{Guid.NewGuid():N}");
        var prevEnv = Environment.GetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR");
        Environment.SetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR", tempDir);
        try
        {
            var jobs = new List<NeutralDrumPresetJob>
            {
                new()
                {
                    PluginId = "arturia::missing::1.0",
                    PluginName = "Jup-8 V3",
                    PresetName = "Missing Kick",
                    Vst3Path = @"C:\DoesNotExist\Jup-8 V3.vst3",
                    PresetRefType = "file",
                    PresetRef = @"C:\DoesNotExist\preset",
                    Strategy = "single_one_shot",
                    SuggestedCategory = "kick",
                    ConfigHash = "abc123"
                },
                new()
                {
                    PluginId = "arturia::loop::1.0",
                    PluginName = "CMI V",
                    PresetName = "Loop Beat",
                    Strategy = "loop_tempo_sync",
                    ConfigHash = "def456"
                }
            };

            var summary = await DrumExtractionOrchestrator.ExecuteAsync(jobs);
            Assert.Equal(1, summary.Missing);
            Assert.Equal(1, summary.SkippedStrategy);
            Assert.Equal(0, summary.Failed);
            Assert.True(File.Exists(summary.ManifestPath));
            Assert.True(File.Exists(summary.LogPath));

            var manifest = DrumExtractionOrchestrator.LoadManifest();
            var entry = manifest.Entries.Values.First();
            Assert.Equal("missing", entry.Status);
            Assert.False(entry.Available);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR", prevEnv);
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
