using System.IO;
using System.Text.Json;
using NAudio.Vst3;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class SampleFactoryPhase1Tests
{
    private sealed class FakeSampleRenderTarget : ISampleRenderTarget
    {
        private int activeProgram;
        public List<int> ProgramChanges { get; } = new();

        public void LoadState(byte[] state) { }
        public void LoadPreset(string presetPath) { activeProgram = 99; }
        public void SendProgramChange(int programIndex, int channel = 0)
        {
            activeProgram = programIndex;
            ProgramChanges.Add(programIndex);
        }

        public float[] RenderNotes(int sampleRate, IReadOnlyList<MidiNoteEvent> notes, float totalSeconds) =>
            RenderTone(sampleRate, 220f * (activeProgram + 1));

        public float[] RenderPattern(int sampleRate, InstrumentPattern pattern, double bpm) =>
            RenderTone(sampleRate, 220f * (activeProgram + 1));

        private static float[] RenderTone(int sampleRate, float freq)
        {
            int frames = sampleRate * 4;
            var stereo = new float[frames * 2];
            for (int i = 0; i < frames; i++)
            {
                float s = 0.25f * MathF.Sin(2f * MathF.PI * freq * i / sampleRate);
                stereo[i * 2] = s;
                stereo[i * 2 + 1] = s;
            }
            return stereo;
        }

        public void Dispose() { }
    }

    [Fact]
    public async Task ExecuteBatchInternal_DifferentPresetIndices_ProduceDifferentWavsAndManifestEntries()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "wb_sf_p1_" + Guid.NewGuid().ToString("N"));
        try
        {
            var descriptor = new Vst3InstrumentDescriptor(
                "FakeSynth", "TestVendor", "C:\\fake\\FakeSynth.vst3",
                new Vst3ClassInfo("1234", "FakeSynth", "Audio Module Class", "Instrument|Synth", "TestVendor", "1.0.0", "VST 3.7"),
                "Instrument|Synth");

            var jobs = new[]
            {
                new SampleFactoryJob("p0", "FakeSynth",
                    SampleFactory.BuildSampleFileName("FakeSynth", "Warm Bass", 0, "Bass", "C", 120),
                    "Bass", "Electronic", 120, "C", InstrumentPattern.Bassline120Bpm,
                    PresetIndex: 0, ProgramName: "Warm Bass"),
                new SampleFactoryJob("p1", "FakeSynth",
                    SampleFactory.BuildSampleFileName("FakeSynth", "Bright Lead", 1, "Lead", "C", 120),
                    "Lead", "Electronic", 120, "C", InstrumentPattern.Bassline120Bpm,
                    PresetIndex: 1, ProgramName: "Bright Lead")
            };

            var targets = new List<FakeSampleRenderTarget>();
            var entries = await SampleFactory.ExecuteBatchInternalAsync(
                tempDir,
                jobs,
                [descriptor],
                (_, _) => { var t = new FakeSampleRenderTarget(); targets.Add(t); return t; });

            Assert.Equal(2, entries.Count);
            Assert.NotEqual(entries[0].Sha256, entries[1].Sha256);
            Assert.NotEqual(entries[0].FileName, entries[1].FileName);
            Assert.Equal(0, entries[0].ProgramIndex);
            Assert.Equal("Warm Bass", entries[0].ProgramName);
            Assert.Equal(1, entries[1].ProgramIndex);
            Assert.Equal("Bright Lead", entries[1].ProgramName);
            Assert.Equal([0], targets[0].ProgramChanges);
            Assert.Equal([1], targets[1].ProgramChanges);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void VstProgramQuery_EnumerateProgramLists_CombinesMultipleLists()
    {
        var lists = new List<(string ListName, IReadOnlyList<string> Programs)>
        {
            ("Bank A", new[] { "Init", "Bass 1" }),
            ("Bank B", new[] { "Pad 1", "Lead 1" })
        };

        var result = VstProgramQuery.EnumerateProgramLists(lists);
        Assert.Equal(4, result.Count);
        Assert.Equal((0, 0, 0, "Init"), (result[0].GlobalIndex, result[0].ListIndex, result[0].ProgramIndexInList, result[0].Name));
        Assert.Equal((2, 1, 0, "Pad 1"), (result[2].GlobalIndex, result[2].ListIndex, result[2].ProgramIndexInList, result[2].Name));
        Assert.Equal((3, 1, 1, "Lead 1"), (result[3].GlobalIndex, result[3].ListIndex, result[3].ProgramIndexInList, result[3].Name));
    }

    [Fact]
    public void LoadManifest_OldSchemaWithoutNewFields_LoadsCleanly()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "wb_sf_old_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var oldJson = """
            [
              {
                "id": "bass",
                "fileName": "OldSynth_Bassline.wav",
                "relativePath": "OldSynth_Bassline.wav",
                "instrumentName": "OldSynth",
                "instrumentClassId": "CID-1",
                "role": "Bass",
                "style": "Electronic",
                "bpm": 120,
                "key": "Am",
                "noteCount": 8,
                "sampleRate": 44100,
                "channels": 2,
                "durationSeconds": 4.0,
                "peakDbfs": -3.2,
                "bpmConfidence": 0.9,
                "keyConfidence": 0.8,
                "sha256": "abc123",
                "createdUtc": "2026-12-01T00:00:00Z"
              }
            ]
            """;
            var path = Path.Combine(tempDir, "sample_manifest.json");
            File.WriteAllText(path, oldJson);
            var loaded = SampleFactory.LoadManifest(path);

            Assert.Single(loaded);
            Assert.Equal("OldSynth_Bassline.wav", loaded[0].FileName);
            Assert.Null(loaded[0].Bucket);
            Assert.Null(loaded[0].ProgramName);
            Assert.Null(loaded[0].ProgramIndex);
            Assert.Null(loaded[0].Tags);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ResolveInstrumentDescriptor_MatchesClassIdOrExactName_NotSubstring()
    {
        var d1 = new Vst3InstrumentDescriptor("Synth", "V", "a.vst3",
            new Vst3ClassInfo("CID-SHORT", "Synth", "Audio Module Class", "Instrument", "V", "1.0.0", "VST 3.7"), "Instrument");
        var d2 = new Vst3InstrumentDescriptor("Synth Pro", "V", "b.vst3",
            new Vst3ClassInfo("CID-PRO", "Synth Pro", "Audio Module Class", "Instrument", "V", "1.0.0", "VST 3.7"), "Instrument");
        var catalog = new[] { d2, d1 };

        var byClassId = new SampleFactoryJob("j1", "Synth", "a.wav", "Bass", "Gen", 120, "C", InstrumentClassId: "CID-SHORT");
        Assert.Equal("CID-SHORT", SampleFactory.ResolveInstrumentDescriptor(catalog, byClassId)?.ClassInfo.ClassId);

        var byExactName = new SampleFactoryJob("j2", "Synth", "b.wav", "Bass", "Gen", 120, "C");
        Assert.Equal("CID-SHORT", SampleFactory.ResolveInstrumentDescriptor(catalog, byExactName)?.ClassInfo.ClassId);

        var missing = new SampleFactoryJob("j3", "Syn", "c.wav", "Bass", "Gen", 120, "C");
        Assert.Null(SampleFactory.ResolveInstrumentDescriptor(catalog, missing));
    }

    [Fact]
    public void FindUnregisteredWavs_DetectsOrphanedFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "wb_orphan_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            File.WriteAllText(Path.Combine(tempDir, "registered.wav"), "x");
            File.WriteAllText(Path.Combine(tempDir, "orphan.wav"), "y");
            var manifest = new[]
            {
                new SampleFactoryManifestEntry("1", "registered.wav", "registered.wav", "S", "C", "Bass", "Gen", 120, "C",
                    null, 0, 44100, 2, 1.0, -3.0, 120, 0.9, "C", 0.9, "h", DateTime.UtcNow)
            };
            File.WriteAllText(Path.Combine(tempDir, "sample_manifest.json"),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

            var orphans = SampleFactory.FindUnregisteredWavs(tempDir);
            Assert.Equal(["orphan.wav"], orphans);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
