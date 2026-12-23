using System.IO;
using System.Text.Json;
using NAudio.Vst3;
using WaveBenchPro;
using WaveBenchPro.Mcp;
using Xunit;

namespace WaveBenchProTests;

public sealed class PresetInventoryTests
{
    [Fact]
    public void SaveAndLoad_RoundTrips_AndToleratesUnknownFields()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), "wb_inv_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var inv = new PresetInventory(
                PresetInventory.CurrentSchemaVersion,
                new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
                [
                    new PresetInventoryInstrument(
                        "CID-1", "TestSynth", "TestVendor", @"C:\vst\TestSynth.vst3",
                        new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), "Instrument|Synth",
                        "ok", ProgramChangeEffective: true, PresetFileOnly: false, ErrorMessage: null,
                        new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
                        [
                            new PresetInventoryEntry(
                                "prog_0", "program", 0, "Deep Sub", null, null, "ok",
                                "warm-bass", "Bass", "C2", "C2", "C3", 12.0, 0.7, 0.65, 0.05, 0.02, 0.8f, 0.3f,
                                "hash0", false, null, new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc))
                        ])
                ]);

            PresetInventoryStore.Save(inv, tempFile);
            var loaded = PresetInventoryStore.Load(tempFile);
            Assert.Equal(1, loaded.SchemaVersion);
            Assert.Single(loaded.Instruments);
            Assert.Equal("Bass", loaded.Instruments[0].Entries[0].Bucket);

            // Inject unknown property and verify tolerant deserialization
            var raw = File.ReadAllText(tempFile);
            raw = raw.Replace("\"schemaVersion\": 1,", "\"schemaVersion\": 1, \"futureField\": 42,");
            File.WriteAllText(tempFile, raw);
            var loadedWithExtra = PresetInventoryStore.Load(tempFile);
            Assert.Single(loadedWithExtra.Instruments);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task ScanWithRunner_IncrementalCache_CrashIsolation_AndUnsupportedStatus()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "wb_scan_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var invPath = Path.Combine(tempDir, "preset_inventory.json");
            var dllA = Path.Combine(tempDir, "SynthA.vst3");
            var dllB = Path.Combine(tempDir, "SynthB.vst3");
            var dllC = Path.Combine(tempDir, "SynthC.vst3");
            File.WriteAllText(dllA, "a");
            File.WriteAllText(dllB, "b");
            File.WriteAllText(dllC, "c");

            var descA = new Vst3InstrumentDescriptor("SynthA", "V1", dllA, new Vst3ClassInfo("A", "SynthA", "Audio Module Class", "Instrument", "V1", "1.0.0", "VST 3.7"), "Instrument");
            var descB = new Vst3InstrumentDescriptor("SynthB", "V2", dllB, new Vst3ClassInfo("B", "SynthB", "Audio Module Class", "Instrument", "V2", "1.0.0", "VST 3.7"), "Instrument");
            var descC = new Vst3InstrumentDescriptor("SynthC", "V3", dllC, new Vst3ClassInfo("C", "SynthC", "Audio Module Class", "Instrument", "V3", "1.0.0", "VST 3.7"), "Instrument");

            int callsA = 0;
            Task<VstJobResult> Runner(VstJobRequest req, int _)
            {
                if (req.PluginName == "SynthA")
                {
                    callsA++;
                    var inst = new PresetInventoryInstrument(
                        "A", "SynthA", "V1", dllA, File.GetLastWriteTimeUtc(dllA), "Instrument",
                        "ok", true, false, null, DateTime.UtcNow,
                        [
                            new PresetInventoryEntry("prog_0", "program", 0, "Pad 1", null, null, "ok",
                                "warm-pad", "Pad", "C3", "C3", "C5", 100, 0.8, 0.3, 0.1, 0.04, 0.5f, 0.2f, "hA", false)
                        ]);
                    return Task.FromResult(new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(inst) });
                }
                if (req.PluginName == "SynthB")
                {
                    // Simulate worker crash
                    return Task.FromResult(new VstJobResult { Success = false, Error = "Worker crashed (0xC0000005)" });
                }
                // SynthC unsupported
                var unsup = new PresetInventoryInstrument(
                    "C", "SynthC", "V3", dllC, File.GetLastWriteTimeUtc(dllC), "Instrument",
                    "unsupported", false, false, "No programs or presets", DateTime.UtcNow, Array.Empty<PresetInventoryEntry>());
                return Task.FromResult(new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(unsup) });
            }

            var first = await PresetInventoryScanner.ScanWithRunnerAsync([descA, descB, descC], Runner, invPath);
            Assert.Equal(1, callsA);
            Assert.Equal("ok", first.Instruments.Single(i => i.InstrumentName == "SynthA").Status);
            Assert.Equal("failed", first.Instruments.Single(i => i.InstrumentName == "SynthB").Status);
            Assert.Equal("unsupported", first.Instruments.Single(i => i.InstrumentName == "SynthC").Status);

            // Second incremental run: SynthA must be served from cache (callsA stays 1)
            var second = await PresetInventoryScanner.ScanWithRunnerAsync([descA, descB, descC], Runner, invPath, forceReprobe: false);
            Assert.Equal(1, callsA);
            Assert.Equal(3, second.Instruments.Count);

            // Re-probe all forces SynthA to be probed again
            await PresetInventoryScanner.ScanWithRunnerAsync([descA], Runner, invPath, forceReprobe: true);
            Assert.Equal(2, callsA);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void FilterInventory_ExcludesDuplicatesAndSilent_AndRespectsMaxPerBucket()
    {
        var inv = new PresetInventory(1, DateTime.UtcNow,
        [
            new PresetInventoryInstrument("A", "SynthA", "V", "p", DateTime.UtcNow, "1", "presetFileOnly", false, true, null, DateTime.UtcNow,
            [
                new PresetInventoryEntry("p0", "program", 0, "Bass 0", null, null, "ok", "warm-bass", "Bass", "C2", "C2", "C3", 10, 0.7, 0.7, 0.05, 0.02, 0.8f, 0.3f, "h1", false),
                new PresetInventoryEntry("p1", "program", 1, "Bass 1", null, null, "duplicate-of-first", "warm-bass", "Bass", "C2", "C2", "C3", 10, 0.7, 0.7, 0.05, 0.02, 0.8f, 0.3f, "h1", false),
                new PresetInventoryEntry("p2", "vstpreset", null, "Bass 2", "b2.vstpreset", "BassFolder", "ok", "warm-bass", "Bass", "C2", "C2", "C3", 10, 0.7, 0.7, 0.05, 0.02, 0.8f, 0.3f, "h2", false),
                new PresetInventoryEntry("p3", "vstpreset", null, "Silent", "s.vstpreset", "BassFolder", "silent", "silent", null, "C3", "C3", "C3", 0, 0, 0, 0, 0, 0, 0, "h0", true)
            ])
        ]);

        var filtered = PresetInventoryStore.FilterInventory(inv, new PresetInventoryFilter(Buckets: ["Bass"], MaxPerBucket: 1));
        Assert.Single(filtered);
        Assert.Equal("p0", filtered[0].Entry.Id);

        var allValid = PresetInventoryStore.FilterInventory(inv, new PresetInventoryFilter(Buckets: ["Bass"], MaxPerBucket: 10));
        Assert.Equal(2, allValid.Count);
        Assert.DoesNotContain(allValid, c => c.Entry.Status == "duplicate-of-first");
        Assert.DoesNotContain(allValid, c => c.Entry.IsSilent);
    }

    [Fact]
    public void EvaluateRegisters_BassStrongAtC2_PicksC2AsBestRegister()
    {
        int sr = 44100;
        var summary = VstAudioProbe.EvaluateRegisters(midi =>
        {
            var buf = new float[sr / 2 * 2];
            float amp = midi == 36 ? 0.6f : midi == 48 ? 0.2f : 0.0f;
            float freq = midi == 36 ? 65.4f : 130.8f;
            for (int i = 0; i < buf.Length / 2; i++)
            {
                float s = amp * MathF.Sin(2f * MathF.PI * freq * i / sr);
                buf[i * 2] = s;
                buf[i * 2 + 1] = s;
            }
            return buf;
        }, sr);

        Assert.Equal("C2", summary.BestRegister);
        Assert.Equal("C2", summary.RegisterLow);
        Assert.Equal("C3", summary.RegisterHigh);
        Assert.False(summary.BestProfile.IsSilent);
    }

    [Fact]
    public async Task ScanWithRunner_CheckpointsAfterEachInstrument_BeforeCancellation()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "wb_cp_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var invPath = Path.Combine(tempDir, "preset_inventory.json");
            var dll1 = Path.Combine(tempDir, "S1.vst3");
            var dll2 = Path.Combine(tempDir, "S2.vst3");
            File.WriteAllText(dll1, "1");
            File.WriteAllText(dll2, "2");

            var d1 = new Vst3InstrumentDescriptor("S1", "V", dll1, new Vst3ClassInfo("C1", "S1", "Audio Module Class", "Instrument", "V", "1.0.0", "VST 3.7"), "Instrument");
            var d2 = new Vst3InstrumentDescriptor("S2", "V", dll2, new Vst3ClassInfo("C2", "S2", "Audio Module Class", "Instrument", "V", "1.0.0", "VST 3.7"), "Instrument");

            using var cts = new CancellationTokenSource();
            Task<VstJobResult> Runner(VstJobRequest req, int _)
            {
                if (req.PluginName == "S1")
                {
                    cts.Cancel(); // Cancel immediately after S1 completes!
                    var inst = new PresetInventoryInstrument("C1", "S1", "V", dll1, File.GetLastWriteTimeUtc(dll1), "Instrument",
                        "ok", true, false, null, DateTime.UtcNow, Array.Empty<PresetInventoryEntry>());
                    return Task.FromResult(new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(inst) });
                }
                throw new InvalidOperationException("Should not be reached");
            }

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                PresetInventoryScanner.ScanWithRunnerAsync([d1, d2], Runner, invPath, cancellationToken: cts.Token));

            var saved = PresetInventoryStore.Load(invPath);
            Assert.Single(saved.Instruments);
            Assert.Equal("S1", saved.Instruments[0].InstrumentName);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void DiscoverPresets_MatchesUnderscoredFolderNameInsideVendorFolder()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "wb_vstp_" + Guid.NewGuid().ToString("N"));
        var pluginDir = Path.Combine(tempRoot, "Vendor", "MiniBrute_V");
        Directory.CreateDirectory(pluginDir);
        try
        {
            var presetFile = Path.Combine(pluginDir, "MiniBrute_V_Preset_Bass.vstpreset");
            File.WriteAllText(presetFile, "dummy");

            var found = VstAudioProbe.DiscoverPresets("MiniBrute V", "Arturia", extraRoots: [tempRoot]);
            Assert.Contains(found, p => string.Equals(p.Path, presetFile, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }
}
