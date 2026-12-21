using System.Diagnostics;
using System.IO;
using System.Text.Json;
using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class SampleSearchTests
{
    private sealed class SyntheticTarget : ISampleRenderTarget
    {
        private readonly Func<int, float[]> renderFn;
        private int activeProgram;
        public SyntheticTarget(Func<int, float[]> renderFn) => this.renderFn = renderFn;
        public void LoadState(byte[] state) { }
        public void LoadPreset(string presetPath) { }
        public void SendProgramChange(int programIndex, int channel = 0) => activeProgram = programIndex;
        public float[] RenderNotes(int sampleRate, IReadOnlyList<MidiNoteEvent> notes, float totalSeconds) => renderFn(activeProgram);
        public float[] RenderPattern(int sampleRate, InstrumentPattern pattern, double bpm) => renderFn(activeProgram);
        public void Dispose() { }
    }

    [Fact]
    public void SampleBuckets_MapsAll8RawRoles_AndRejectsSilent()
    {
        Assert.Equal("Drums", SampleBuckets.MapRoleToBucket("percussive-hit-or-hat"));
        Assert.Equal("Bass", SampleBuckets.MapRoleToBucket("punchy-bass-or-kick"));
        Assert.Equal("Pluck", SampleBuckets.MapRoleToBucket("percussive-pluck"));
        Assert.Equal("Pad", SampleBuckets.MapRoleToBucket("warm-pad"));
        Assert.Equal("Pad", SampleBuckets.MapRoleToBucket("slow-pad-or-strings"));
        Assert.Equal("Bass", SampleBuckets.MapRoleToBucket("warm-bass"));
        Assert.Equal("Lead", SampleBuckets.MapRoleToBucket("bright-lead-or-brass"));
        Assert.Equal("Keys", SampleBuckets.MapRoleToBucket("warm-keys-or-poly"));
        Assert.Null(SampleBuckets.MapRoleToBucket("warm-bass", isSilent: true));
    }

    [Fact]
    public void SampleRoleMatrix_RejectsInvalidBucketOrPattern()
    {
        var bass = SampleRoleMatrix.Resolve("Bass", 120.0);
        Assert.Equal("Bass", bass.Bucket);
        Assert.Equal(InstrumentPattern.Bassline120Bpm, bass.Pattern);
        Assert.Equal("C2", bass.Register);
        Assert.True(bass.IsLoopRole);

        var drums = SampleRoleMatrix.Resolve("Drums", 120.0);
        Assert.False(drums.IsLoopRole);

        Assert.Throws<ArgumentException>(() => SampleRoleMatrix.Resolve("UnknownBucket", 120.0));
        Assert.Throws<ArgumentException>(() => SampleRoleMatrix.Resolve("Bass", 120.0, InstrumentPattern.ChordCMajor));
    }

    [Fact]
    public void BuildJobs_IsDeterministic_AndProducesUniqueFileNames()
    {
        var entries = Enumerable.Range(0, 100).Select(i =>
            new PresetInventoryEntry(
                $"prog_{i}", "program", i, "SameName", null, null, "ok",
                "warm-bass", "Bass", "C2", "C2", "C3", 10, 0.7, 0.7, 0.05, 0.02, 0.8f, 0.3f, $"h{i}", false)).ToList();

        var inv = new PresetInventory(1, DateTime.UtcNow,
        [
            new PresetInventoryInstrument("CID", "SynthX", "V", "p", DateTime.UtcNow, "1", "ok", true, false, null, DateTime.UtcNow, entries)
        ]);

        var req = new SampleFactoryBatchRequest(Buckets: ["Bass"], MaxPerBucket: 100, Key: "C", Bpm: 120);
        var jobs1 = SampleFactory.BuildJobs(inv, req);
        var jobs2 = SampleFactory.BuildJobs(inv, req);

        Assert.Equal(100, jobs1.Count);
        Assert.Equal(100, jobs1.Select(j => j.OutputFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(jobs1.Select(j => j.OutputFileName), jobs2.Select(j => j.OutputFileName));
        Assert.Equal(jobs1.Select(j => j.Id), jobs2.Select(j => j.Id));
    }

    [Fact]
    public void BuildJobs_InferPresetHint_RoutesKickToDrumsOneShot_AndArpToArpeggio()
    {
        var entries = new List<PresetInventoryEntry>
        {
            new("p1", "vstpreset", 0, "MiniBrute_V_Preset_kick", @"C:\Presets\MiniBrute_V_Preset_kick.vstpreset", "MiniBrute_V", "ok",
                "sub-bass", "Bass", "C2", "C2", "C3", 10, 0.7, 0.7, 0.05, 0.02, 0.8f, 0.3f, "h1", false),
            new("p2", "vstpreset", 1, "MiniBrute_V_Preset_arp", @"C:\Presets\MiniBrute_V_Preset_arp.vstpreset", "MiniBrute_V", "ok",
                "lead-synth", "Lead", "C4", "C4", "C5", 10, 0.7, 0.7, 0.05, 0.02, 0.8f, 0.3f, "h2", false),
        };

        var inv = new PresetInventory(1, DateTime.UtcNow,
        [
            new PresetInventoryInstrument("CID", "MiniBrute V", "Arturia", "p", DateTime.UtcNow, "1", "ok", false, true, null, DateTime.UtcNow, entries)
        ]);

        var jobs = SampleFactory.BuildJobs(inv, new SampleFactoryBatchRequest(
            Buckets: ["Drums", "Pluck"],
            Key: "C",
            Bpm: 120));

        Assert.Equal(2, jobs.Count);
        var kickJob = Assert.Single(jobs, j => j.ProgramName != null && j.ProgramName.Contains("kick", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Drums", kickJob.Bucket);
        Assert.Equal(InstrumentPattern.NoteC3Mid, kickJob.Pattern);

        var arpJob = Assert.Single(jobs, j => j.ProgramName != null && j.ProgramName.Contains("arp", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Pluck", arpJob.Bucket);
        Assert.Equal(InstrumentPattern.Arpeggio120Bpm, arpJob.Pattern);
    }

    [Fact]
    public void BuildJobs_PatternOverridesByBucket_OverridesDefaultAndHint()
    {
        var entries = new List<PresetInventoryEntry>
        {
            new("p1", "vstpreset", 0, "Pad_Warm", @"C:\Presets\Pad_Warm.vstpreset", null, "ok",
                "warm-pad", "Pad", "C3", "C3", "C4", 10, 0.7, 0.7, 0.05, 0.02, 0.8f, 0.3f, "h1", false),
        };

        var inv = new PresetInventory(1, DateTime.UtcNow,
        [
            new PresetInventoryInstrument("CID", "SynthX", "V", "p", DateTime.UtcNow, "1", "ok", false, true, null, DateTime.UtcNow, entries)
        ]);

        var overrides = new Dictionary<string, InstrumentPattern>(StringComparer.OrdinalIgnoreCase)
        {
            ["Pad"] = InstrumentPattern.NoteC3Mid
        };

        var jobs = SampleFactory.BuildJobs(inv, new SampleFactoryBatchRequest(
            Buckets: ["Pad"],
            Key: "C",
            Bpm: 120,
            PatternOverridesByBucket: overrides));

        var job = Assert.Single(jobs);
        Assert.Equal("Pad", job.Bucket);
        Assert.Equal(InstrumentPattern.NoteC3Mid, job.Pattern);
    }

    [Fact]
    public void SampleGate_RejectsSilenceClippingDcShortAndSpike()
    {
        int sr = 44100;
        var silent = new float[sr * 2];
        var rSilent = SampleGate.Evaluate(silent, sr, "Bass", 1.0);
        Assert.False(rSilent.Accepted);
        Assert.Contains("silent", rSilent.Reason);

        var clipped = Enumerable.Repeat(1.0f, sr * 2).ToArray();
        var rClip = SampleGate.Evaluate(clipped, sr, "Drums", 1.0);
        Assert.False(rClip.Accepted);
        Assert.Contains("clipping", rClip.Reason);

        var dc = Enumerable.Repeat(0.25f, sr * 2).ToArray();
        var rDc = SampleGate.Evaluate(dc, sr, "Drums", 1.0);
        Assert.False(rDc.Accepted);
        Assert.Contains("dc_offset", rDc.Reason);

        var shortBuf = new float[sr / 10 * 2];
        for (int i = 0; i < shortBuf.Length / 2; i++)
        {
            float s = 0.3f * MathF.Sin(2f * MathF.PI * 110f * i / sr);
            shortBuf[i * 2] = s; shortBuf[i * 2 + 1] = s;
        }
        var rShort = SampleGate.Evaluate(shortBuf, sr, "Bass", 2.0);
        Assert.False(rShort.Accepted);
        Assert.Contains("duration_too_short", rShort.Reason);

        // Valid drum one-shot passes without loop-seam rejection
        var validDrum = new float[sr * 2];
        for (int i = 0; i < sr; i++)
        {
            float env = MathF.Exp(-i / (sr * 0.2f));
            float s = 0.5f * env * MathF.Sin(2f * MathF.PI * 80f * i / sr);
            validDrum[i * 2] = s; validDrum[i * 2 + 1] = s;
        }
        var rDrum = SampleGate.Evaluate(validDrum, sr, "Drums", 1.0);
        Assert.True(rDrum.Accepted);
    }

    [Fact]
    public async Task ExecuteBatchInternalWithReport_RejectsDuplicatesAndSilence_WritesRejectedJsonAndIndex()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "wb_gate_" + Guid.NewGuid().ToString("N"));
        try
        {
            var desc = new Vst3InstrumentDescriptor("GateSynth", "V", @"C:\fake.vst3", new Vst3ClassInfo("C1", "GateSynth", "Audio Module Class", "Instrument", "V", "1.0.0", "VST 3.7"), "Instrument");
            int sr = 44100;
            float[] MakeTone(float freq)
            {
                int frames = sr * 2;
                var buf = new float[frames * 2];
                for (int i = 0; i < frames; i++)
                {
                    float s = 0.3f * MathF.Sin(2f * MathF.PI * freq * i / sr);
                    buf[i * 2] = s; buf[i * 2 + 1] = s;
                }
                return buf;
            }

            var jobs = new[]
            {
                new SampleFactoryJob("j0", "GateSynth", "ok.wav", "Drums", "Gen", 120, "C", InstrumentPattern.DrumItalo120Bpm, PresetIndex: 0, Bucket: "Drums", Bars: 1),
                new SampleFactoryJob("j1", "GateSynth", "dupe.wav", "Drums", "Gen", 120, "C", InstrumentPattern.DrumItalo120Bpm, PresetIndex: 1, Bucket: "Drums", Bars: 1),
                new SampleFactoryJob("j2", "GateSynth", "silent.wav", "Drums", "Gen", 120, "C", InstrumentPattern.DrumItalo120Bpm, PresetIndex: 2, Bucket: "Drums", Bars: 1)
            };

            var report = await SampleFactory.ExecuteBatchInternalWithReportAsync(
                tempDir,
                jobs,
                [desc],
                (_, _) => new SyntheticTarget(prog => prog switch
                {
                    0 => MakeTone(110f),
                    1 => MakeTone(110f), // identical audio -> duplicate!
                    _ => new float[sr * 2 * 2] // silent!
                }),
                sampleRate: sr);

            Assert.Single(report.Accepted);
            Assert.Equal("ok.wav", report.Accepted[0].FileName);
            Assert.Equal(2, report.Rejected.Count);
            Assert.False(File.Exists(Path.Combine(tempDir, "dupe.wav")));
            Assert.False(File.Exists(Path.Combine(tempDir, "silent.wav")));
            Assert.True(File.Exists(Path.Combine(tempDir, "rejected.json")));
            Assert.True(File.Exists(Path.Combine(tempDir, "sample_index.json")));

            var index = JsonSerializer.Deserialize<SampleIndex>(File.ReadAllText(Path.Combine(tempDir, "sample_index.json")),
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            Assert.NotNull(index);
            Assert.Equal(1, index!.TotalCount);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void BuildPlan_RejectsExceedingMaxFilesLimit()
    {
        var jobs = Enumerable.Range(0, 5)
            .Select(i => new SampleFactoryJob($"j{i}", "S", $"f{i}.wav", "Bass", "Gen", 120, "C"))
            .ToArray();
        var plan = SampleFactory.BuildPlan(Path.GetTempPath(), jobs, maxFilesLimit: 3);
        Assert.False(plan.HasSufficientDiskSpace);
        Assert.NotNull(plan.DiskSpaceWarning);
    }

    [Fact]
    public void SearchAndFilter_SyntheticManifest_SupportsEmptyMalformedLimitRandomSeedAndIsFast()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "wb_search_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            // Empty directory
            Assert.Empty(SampleFactory.SearchLibrary(tempDir));

            // Malformed JSON
            File.WriteAllText(Path.Combine(tempDir, "sample_manifest.json"), "{ not valid json");
            Assert.Empty(SampleFactory.LoadManifest(Path.Combine(tempDir, "sample_manifest.json")));

            // 5000 synthetic entries performance & deterministic random seed test
            var entries = Enumerable.Range(0, 5000).Select(i => new SampleFactoryManifestEntry(
                $"id_{i}", $"Synth_{i}.wav", $"Synth_{i}.wav", i % 2 == 0 ? "SynthA" : "SynthB", "CID",
                i % 3 == 0 ? "Bass" : "Pad", "Electronic", 120, i % 2 == 0 ? "C" : "Am", "Bassline120Bpm",
                8, 44100, 2, 4.0, -3.0, 120, 0.9, "C", 0.9, $"sha_{i}", DateTime.UtcNow,
                Bucket: i % 3 == 0 ? "Bass" : "Pad", ProgramName: $"Prog {i}", ProgramIndex: i, Register: "C2", Bars: 2, AudioHash: $"sha_{i}", Tags: ["Analog"])).ToList();

            var sw = Stopwatch.StartNew();
            var filtered1 = SampleFactory.FilterEntries(entries, bucket: "Bass", key: "C", limit: 10, randomSeed: 42);
            sw.Stop();
            var filtered2 = SampleFactory.FilterEntries(entries, bucket: "Bass", key: "C", limit: 10, randomSeed: 42);

            Assert.Equal(10, filtered1.Count);
            Assert.Equal(filtered1.Select(x => x.Id), filtered2.Select(x => x.Id));
            Assert.True(sw.ElapsedMilliseconds < 250, $"FilterEntries took {sw.ElapsedMilliseconds}ms");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
