using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using WaveBenchPro;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class AudioAnalyzerAndDspTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"wb_analyzer_{Guid.NewGuid():N}");

    public AudioAnalyzerAndDspTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    [Fact]
    public void LowEndMasking_DetectsCollisionAndCleanSeparation()
    {
        const int sr = 44100;
        const int frames = sr * 2;
        var kick = new float[frames];
        var bassOverlap = new float[frames];
        var bassClean = new float[frames];

        for (int i = 0; i < frames; i++)
        {
            float tone = 0.5f * MathF.Sin(2f * MathF.PI * 80f * i / sr);
            bool kickWindow = (i % (sr / 2)) < sr / 8;
            if (kickWindow) kick[i] = tone;
            bassOverlap[i] = tone;
            if (!kickWindow) bassClean[i] = tone;
        }

        var collision = AudioCritic.AnalyzeLowEndMasking(kick, 1, bassOverlap, 1, sr);
        collision.IsMasking.Should().BeTrue();
        collision.OverlapRatio.Should().BeGreaterThan(0.45);

        var clean = AudioCritic.AnalyzeLowEndMasking(kick, 1, bassClean, 1, sr);
        clean.IsMasking.Should().BeFalse();
    }

    [Fact]
    public void FiveClipSyntheticBenchmark_CatchesInjectedErrors()
    {
        const int sr = 44100;
        const double bpm = 120.0;
        const int totalFrames = sr * 4;

        // 1. Clean reference: steady 120 BPM kicks + gentle mid/high presence
        var clean = new float[totalFrames * 2];
        for (int f = 0; f < totalFrames; f++)
        {
            int beatPos = f % (sr / 2);
            float kick = beatPos < 4000 ? 0.5f * MathF.Exp(-beatPos / 900f) * MathF.Sin(2f * MathF.PI * 70f * beatPos / sr) : 0f;
            float hat = (beatPos >= sr / 4 && beatPos < sr / 4 + 2500)
                ? 0.28f * (MathF.Sin(2f * MathF.PI * 9500f * beatPos / sr) + 0.7f * MathF.Sin(2f * MathF.PI * 1200f * beatPos / sr))
                : 0f;
            clean[f * 2] = kick + hat;
            clean[f * 2 + 1] = kick + hat;
        }
        var cleanReport = AudioCritic.Evaluate(clean, 2, sr, new AudioCriticRequest(Mode: "drums_stem", TargetGenre: "house", TargetBpm: bpm));
        cleanReport.Pass.Should().BeTrue(string.Join("; ", cleanReport.Issues));

        // 2. Clipping error
        var clipped = (float[])clean.Clone();
        for (int i = 0; i < 400; i++) clipped[i] = i % 2 == 0 ? 1.0f : -1.0f;
        var clipReport = AudioCritic.Evaluate(clipped, 2, sr, new AudioCriticRequest(Mode: "master", TargetBpm: bpm));
        clipReport.Pass.Should().BeFalse();
        clipReport.Dsp.Clipping.Should().BeTrue();

        // 3. Muddy sub-only (no mid/high clarity)
        var muddy = new float[totalFrames * 2];
        for (int f = 0; f < totalFrames; f++)
        {
            float sub = 0.5f * MathF.Sin(2f * MathF.PI * 60f * f / sr);
            muddy[f * 2] = sub;
            muddy[f * 2 + 1] = sub;
        }
        var muddyReport = AudioCritic.Evaluate(muddy, 2, sr, new AudioCriticRequest(Mode: "master", TargetBpm: bpm));
        muddyReport.Pass.Should().BeFalse();

        // 4. Flat loudness when section lift is required
        var flatReport = AudioCritic.Evaluate(clean, 2, sr, new AudioCriticRequest(Mode: "master", TargetBpm: bpm, MinSectionLufsDeltaDb: 3.0));
        flatReport.Pass.Should().BeFalse();
        flatReport.Dsp.SectionLufsDeltaDb.Should().NotBeNull();

        // 5. Timing drift on jittered hits
        var drifted = new float[totalFrames];
        int[] offsetsMs = { 0, 560, 1020, 1610, 2040, 2580, 3030, 3590 };
        foreach (var ms in offsetsMs)
        {
            int start = (int)(sr * ms / 1000.0);
            for (int k = 0; k < 1500 && start + k < drifted.Length; k++)
                drifted[start + k] = 0.6f * MathF.Exp(-k / 400f) * MathF.Sin(2f * MathF.PI * 150f * k / sr);
        }
        var driftReport = AudioCritic.Evaluate(drifted, 1, sr, new AudioCriticRequest(Mode: "music_stem", TargetBpm: bpm, MaxGridDriftMs: 25.0));
        driftReport.Dsp.GridDriftMs.Should().NotBeNull();
        driftReport.Dsp.GridDriftMs!.Value.Should().BeGreaterThan(25.0);
        driftReport.Pass.Should().BeFalse();
    }

    [Fact]
    public void ManifestLoader_EnforcesSecurityAndLicenseWarnings()
    {
        var remoteCodeManifest = new AudioAnalyzerManifest
        {
            Id = "unsafe-model",
            HfRepoId = "example/unsafe",
            Revision = "main",
            License = "apache-2.0",
            Runner = AudioAnalyzerRunnerKind.PythonJsonl,
            TrustRemoteCode = true
        };
        AudioAnalyzerManifestLoader.Validate(remoteCodeManifest).IsReady.Should().BeFalse();

        var remoteEndpointManifest = new AudioAnalyzerManifest
        {
            Id = "remote-llm",
            License = "apache-2.0",
            Runner = AudioAnalyzerRunnerKind.OpenAiHttp,
            EndpointUrl = "https://api.example.com/v1"
        };
        AudioAnalyzerManifestLoader.Validate(remoteEndpointManifest).IsReady.Should().BeFalse();

        var flamingoLike = new AudioAnalyzerManifest
        {
            Id = "music-flamingo",
            HfRepoId = "nvidia/music-flamingo-hf",
            Revision = "deadbeef",
            License = "NVIDIA OneWay Noncommercial",
            Runner = AudioAnalyzerRunnerKind.OpenAiHttp,
            EndpointUrl = "http://127.0.0.1:8080/v1"
        };
        var status = AudioAnalyzerManifestLoader.Validate(flamingoLike);
        status.IsReady.Should().BeTrue();
        flamingoLike.IsNonCommercial.Should().BeTrue();
        status.Warnings.Should().Contain(w => w.Contains("non-commercial", StringComparison.OrdinalIgnoreCase));

        // Roundtrip from directory
        File.WriteAllText(Path.Combine(_dir, "gemma4.json"), """
            {
              "id": "gemma4-e4b",
              "display_name": "Gemma 4 E4B",
              "hf_repo_id": "ggml-org/gemma-4-E4B-it-GGUF",
              "revision": "main",
              "license": "apache-2.0",
              "runner": "OpenAiHttp",
              "endpoint_url": "http://127.0.0.1:8080/v1",
              "capabilities": ["audio_qa", "json_critique"],
              "max_duration_s": 30,
              "sample_rate_hz": 16000
            }
            """);
        var loaded = AudioAnalyzerManifestLoader.LoadAll(_dir);
        loaded.Should().ContainSingle();
        loaded[0].IsReady.Should().BeTrue();
        loaded[0].Warnings.Should().Contain(w => w.Contains("not pinned", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task OpenAiHttpAudioAnalyzer_ParsesStructuredJsonAndKeepsLimitations()
    {
        var wavPath = Path.Combine(_dir, "loop.wav");
        File.WriteAllBytes(wavPath, new byte[] { 82, 73, 70, 70, 0, 0, 0, 0 });

        var manifest = new AudioAnalyzerManifest
        {
            Id = "gemma4-test",
            ModelName = "gemma-4-e4b",
            License = "apache-2.0",
            Runner = AudioAnalyzerRunnerKind.OpenAiHttp,
            EndpointUrl = "http://127.0.0.1:18080/v1",
            Capabilities = new[] { "audio_qa" },
            MaxDurationSec = 30,
            SampleRateHz = 16000
        };

        var fakeResponse = """
            {
              "choices": [{
                "message": {
                  "content": "{\"observations\":[{\"topic\":\"balance\",\"text\":\"Lead feels quiet vs drums\",\"confidence\":0.78,\"start_sec\":2.0,\"end_sec\":6.0,\"suggested_action\":\"Raise lead by 2 dB\"}],\"limitations\":[\"Short 8-bar window\"]}"
                }
              }]
            }
            """;
        using var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(fakeResponse, Encoding.UTF8, "application/json")
        });

        using var analyzer = new OpenAiHttpAudioAnalyzer(manifest, handler);
        var res = await analyzer.AnalyzeAsync(new AudioAnalyzerRequest(wavPath, Mode: "master", TargetBpm: 136));
        res.Available.Should().BeTrue();
        res.Observations.Should().ContainSingle();
        res.Observations[0].Topic.Should().Be("balance");
        res.Observations[0].SuggestedAction.Should().Be("Raise lead by 2 dB");
        res.Limitations.Should().Contain(l => l.Contains("16000 Hz", StringComparison.Ordinal));
        res.Limitations.Should().Contain("Short 8-bar window");
    }

    [Fact]
    public async Task ClapAdapter_AndOutputParserFallback_BehaveGracefully()
    {
        var runner = new AudioCriticRunner(pythonPath: Path.Combine(_dir, "missing_py.exe"));
        var adapter = new ClapAudioAnalyzerAdapter(runner);
        var res = await adapter.AnalyzeAsync(new AudioAnalyzerRequest(Path.Combine(_dir, "x.wav"), RequiredTags: new[] { "kick" }));
        res.Available.Should().BeFalse();
        res.Limitations.Should().NotBeEmpty();

        var fallback = AudioAnalyzerOutputParser.Parse("cli-test", "m1", new[] { "audio_qa" }, "Plain unstructured feedback.", new[] { "base limit" });
        fallback.Available.Should().BeTrue();
        fallback.Observations.Should().ContainSingle(o => o.Topic == "raw_feedback");
        fallback.Limitations.Should().Contain(l => l.Contains("unstructured", StringComparison.OrdinalIgnoreCase));

        var stringConf = AudioAnalyzerOutputParser.Parse(
            "qwen-test",
            "qwen2.5-omni-7b",
            new[] { "audio_qa" },
            "```json\n{\"observations\":[{\"topic\":\"sound\",\"text\":\"Steady beat\",\"confidence\":\"high\"},{\"topic\":\"mix\",\"text\":\"Slightly bright\",\"confidence\":\"medium\"},{\"topic\":\"key\",\"text\":\"Unsure\",\"confidence\":\"low\"}],\"limitations\":[\"Short clip\"]}\n```",
            new[] { "base limit" });
        stringConf.Observations.Should().HaveCount(3);
        stringConf.Observations[0].Confidence.Should().BeApproximately(0.85, 1e-6);
        stringConf.Observations[1].Confidence.Should().BeApproximately(0.55, 1e-6);
        stringConf.Observations[2].Confidence.Should().BeApproximately(0.25, 1e-6);
    }
}