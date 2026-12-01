using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using WellenEditor;
using Xunit;

namespace WellenEditor.Tests;

public sealed class Phase1To4Tests
{
    [Fact]
    public void AudioAnalysis_DetectsLevelsStereoSpectrumAndKey()
    {
        const int sampleRate = 44100;
        const int frames = sampleRate * 2;
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var s = 0.5f * MathF.Sin(2f * MathF.PI * 440f * i / sampleRate);
            samples[i * 2] = s;
            samples[i * 2 + 1] = s;
        }

        var result = AudioAnalysis.Analyze(samples, 2, sampleRate);
        result.PeakLinear.Should().BeApproximately(0.5, 0.01);
        result.ClippingSamples.Should().Be(0);
        result.StereoCorrelation.Should().BeApproximately(1.0, 0.01);
        result.SpectralCentroidHz.Should().BeInRange(350, 550);
        result.EstimatedKey.Should().NotBeNullOrWhiteSpace();
        result.KeyConfidence.Should().BeGreaterThan(0);
    }

    [Fact]
    public void AudioAnalysis_EstimatesBpmFromPeriodicImpulses()
    {
        const int sampleRate = 44100;
        const int frames = sampleRate * 6;
        var samples = new float[frames];
        var beatFrames = sampleRate / 2; // 120 BPM
        for (var f = 0; f < frames; f += beatFrames)
        {
            for (var k = 0; k < 400 && f + k < frames; k++)
                samples[f + k] = MathF.Exp(-k / 80f);
        }

        var result = AudioAnalysis.Analyze(samples, 1, sampleRate);
        result.EstimatedBpm.Should().NotBeNull();
        result.EstimatedBpm!.Value.Should().BeInRange(117.0, 123.0);
        result.BpmConfidence.Should().BeGreaterThan(0.2);
    }

    [Fact]
    public void MidiFileCodec_RoundTripsNotesAndTempo()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"wb_test_{Guid.NewGuid():N}.mid");
        try
        {
            var input = new List<MidiNoteEvent>
            {
                new(36, 0.9f, 0.0, 0.45),
                new(48, 0.75f, 0.5, 0.45),
                new(60, 0.8f, 1.0, 0.5)
            };

            MidiFileCodec.Write(tempPath, input, bpm: 124.0);
            var (notes, bpm) = MidiFileCodec.Read(tempPath);

            bpm.Should().BeApproximately(124.0, 0.5);
            notes.Should().HaveCount(3);
            notes[0].Pitch.Should().Be(36);
            notes[1].Pitch.Should().Be(48);
            notes[2].Pitch.Should().Be(60);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public async Task ProjectStorage_PersistsVstInstrumentMetadataAndWarnsWhenMissing()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wb_proj_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var wavPath = Path.Combine(dir, "synth.wav");
            var projPath = Path.Combine(dir, "test.wbproj");
            using (var doc = AudioDocument.FromSamples(new float[4410], 2, 44100, wavPath))
            {
                doc.SaveAsWave(wavPath);
                var project = new MultitrackProject();
                var track = project.AddEmptyTrack();
                track.SetClip(doc, 0);
                track.Instrument = new Vst3InstrumentDescriptor(
                    "MissingSynth", "TestVendor", @"C:\Fake\Missing.vst3",
                    new NAudio.Vst3.Vst3ClassInfo("00000000-0000-0000-0000-000000000099", "MissingSynth", "Audio Module Class", "Instrument|Synth", "TestVendor", "1.0", "3.7"),
                    "Instrument|Synth");
                track.InstrumentPattern = InstrumentPattern.Bassline120Bpm;
                track.InstrumentCustomNotes = "[{\"pitch\":36,\"startSeconds\":0}]";
                track.InstrumentBpm = 122.0;
                track.InstrumentState = [1, 2, 3, 4];

                await ProjectStorage.SaveAsync(projPath, project, ProjectSaveMode.Reference, CancellationToken.None);
            }

            var loaded = await ProjectStorage.LoadReferenceAsync(projPath, CancellationToken.None);
            try
            {
                loaded.Project.Tracks.Should().ContainSingle();
                var t = loaded.Project.Tracks[0];
                t.InstrumentPattern.Should().Be(InstrumentPattern.Bassline120Bpm);
                t.InstrumentCustomNotes.Should().Contain("\"pitch\":36");
                t.InstrumentBpm.Should().Be(122.0);
                t.InstrumentState.Should().Equal(1, 2, 3, 4);
                t.HasClip.Should().BeTrue();
                loaded.Warnings.Should().Contain(w => w.Contains("MissingSynth"));
            }
            finally
            {
                foreach (var d in loaded.Documents) d.Dispose();
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SmartAudioEditor_DetectsSilenceTransientsSlicesAndNormalizes()
    {
        const int sr = 44100;
        var samples = new float[sr * 2]; // 2 seconds mono
        // Burst 1 at 0.1s, silence, Burst 2 at 1.0s
        for (var i = 4410; i < 8820; i++) samples[i] = 0.4f * MathF.Sin(2f * MathF.PI * 220f * i / sr);
        for (var i = 44100; i < 48510; i++) samples[i] = 0.5f * MathF.Sin(2f * MathF.PI * 220f * i / sr);

        var silences = SmartAudioEditor.DetectSilenceRegions(samples, 1, sr, thresholdDb: -40, minDurationMs: 200);
        silences.Should().NotBeEmpty();

        var transients = SmartAudioEditor.DetectTransients(samples, 1, sr, sensitivity: 0.5, minIntervalMs: 100);
        transients.Should().HaveCountGreaterThanOrEqualTo(2);

        var slices = SmartAudioEditor.SliceAtTransients(samples, 1, sr, sensitivity: 0.5, minIntervalMs: 100);
        slices.Should().HaveCountGreaterThanOrEqualTo(2);

        SmartAudioEditor.NormalizeToPeakDb(samples, -1.0);
        var peak = 0f;
        foreach (var s in samples) peak = MathF.Max(peak, MathF.Abs(s));
        peak.Should().BeApproximately(MathF.Pow(10f, -1f / 20f), 0.01f);
    }

    [Fact]
    public void SampleFactory_PlansAndFiltersManifestLibrary()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wb_sf_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "existing.wav"), [0, 1]);
            var jobs = new List<SampleFactoryJob>
            {
                new("j1", "Synth", "existing.wav", "bass", "Italo-Disco", 122, "A minor"),
                new("j2", "Synth", "new_lead.wav", "lead", "Italo-Disco", 122, "A minor")
            };

            var plan = SampleFactory.BuildPlan(dir, jobs, overwrite: false);
            plan.SkippedExisting.Should().Be(1);
            plan.JobsToRender.Should().ContainSingle(j => j.OutputFileName == "new_lead.wav");

            var manifest = new List<SampleFactoryManifestEntry>
            {
                new("j1", "bass.wav", "bass.wav", "Synth", "cid", "bass", "Italo-Disco", 122, "A minor", null, 8, 44100, 2, 2.0, -2.0, 122.0, 0.8, "A minor", 0.7, "abc", DateTime.UtcNow),
                new("j2", "pad.wav", "pad.wav", "Synth", "cid", "pad", "Techno", 132, "C minor", null, 4, 44100, 2, 4.0, -4.0, 132.0, 0.7, "C minor", 0.6, "def", DateTime.UtcNow)
            };
            File.WriteAllText(Path.Combine(dir, "sample_manifest.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

            var filtered = SampleFactory.FilterLibrary(dir, style: "Italo", minBpm: 118, maxBpm: 126);
            filtered.Should().ContainSingle(e => e.FileName == "bass.wav");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CreativeQualityControl_FlagsClippingAndBuildsRubric()
    {
        var metrics = new AudioAnalysisResult(44100, 2, 44100, 1.0, 1.0, 0.0, 0.5, -6.0, 6.0, 12, 0.0,
            0.0, 0.2, -0.2, 0.3, 0.5, 0.2, 1200, 122.0, 0.8, "A minor", 0.75);
        var assessment = CreativeQualityControl.Evaluate(metrics, "Italo-Disco", iteration: 2);

        assessment.Genre.Should().Be("Italo-Disco");
        assessment.Iteration.Should().Be(2);
        assessment.TechnicalWarnings.Should().Contain(w => w.Contains("Clipping"));
        assessment.TechnicalWarnings.Should().Contain(w => w.Contains("Stereokorrelation"));
        assessment.ReviewRubric.Should().ContainKey("Stiltreue");
    }
}
