using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using WaveBench.Producer;
using WaveBenchPro;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class ProducerLoopAndEmbeddingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"wb_prod_{Guid.NewGuid():N}");

    public ProducerLoopAndEmbeddingTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private sealed class SequencePlanner(Queue<string> replies) : IPlannerClient
    {
        public List<string> Prompts { get; } = new();
        public Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken = default)
        {
            Prompts.Add(userPrompt);
            return Task.FromResult(replies.Dequeue());
        }
    }

    private sealed class FakeRenderer(Func<string, string, RenderedCandidate> render) : IProducerRenderer
    {
        public List<string> Labels { get; } = new();
        public Task<RenderedCandidate> RenderPlanAsync(string planJson, string label, CancellationToken cancellationToken = default)
        {
            Labels.Add(label);
            return Task.FromResult(render(planJson, label));
        }
    }

    private sealed class FakeAnalyzer(AudioAnalyzerResponse response) : IAudioAnalyzer
    {
        public string Id => response.AnalyzerId;
        public AudioAnalyzerManifest Manifest => new() { Id = Id, Runner = AudioAnalyzerRunnerKind.OpenAiHttp };
        public Task<AudioAnalyzerResponse> AnalyzeAsync(AudioAnalyzerRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(response);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private static float[] MakeCleanMix(int sr = 44100, int seconds = 4)
    {
        var data = new float[sr * seconds * 2];
        for (int f = 0; f < sr * seconds; f++)
        {
            int beat = f % (sr / 2);
            float kick = beat < 4000 ? 0.45f * MathF.Exp(-beat / 900f) * MathF.Sin(2f * MathF.PI * 70f * beat / sr) : 0f;
            float hat = (beat >= sr / 4 && beat < sr / 4 + 2500)
                ? 0.25f * (MathF.Sin(2f * MathF.PI * 9500f * beat / sr) + 0.7f * MathF.Sin(2f * MathF.PI * 1200f * beat / sr))
                : 0f;
            data[f * 2] = kick + hat;
            data[f * 2 + 1] = kick + hat;
        }
        return data;
    }

    private static float[] MakeClippedMix(int sr = 44100, int seconds = 4)
    {
        var data = MakeCleanMix(sr, seconds);
        for (int i = 0; i < 400; i++) data[i] = i % 2 == 0 ? 1.0f : -1.0f;
        return data;
    }

    private static float[] MakeMuddyMix(int sr = 44100, int seconds = 4)
    {
        var data = new float[sr * seconds * 2];
        for (int f = 0; f < sr * seconds; f++)
        {
            float sub = 0.6f * MathF.Sin(2f * MathF.PI * 55f * f / sr);
            data[f * 2] = sub;
            data[f * 2 + 1] = sub;
        }
        return data;
    }

    [Fact]
    public void SampleEmbeddingIndex_DeduplicatesFiltersAndPersistsAtomically()
    {
        var idx = new SampleEmbeddingIndex();
        idx.Upsert(new SampleEmbeddingEntry { Path = "kick1.wav", Sha256 = "h1", Role = "kick", Bpm = 136, Key = "Am", ModelId = "clap", Embedding = new[] { 2f, 0f, 0f } });
        idx.Upsert(new SampleEmbeddingEntry { Path = "kick_dup.wav", Sha256 = "h1", Role = "kick", Bpm = 136, Key = "Am", ModelId = "clap", Embedding = new[] { 1f, 0f, 0f } });
        idx.Upsert(new SampleEmbeddingEntry { Path = "pad1.wav", Sha256 = "h2", Role = "pad", Bpm = 128, Key = "C", ModelId = "clap", Embedding = new[] { 0f, 1f, 0f } });
        idx.Upsert(new SampleEmbeddingEntry { Path = "kick2.wav", Sha256 = "h3", Role = "kick", Bpm = 140, Key = "Am", ModelId = "clap", Embedding = new[] { 0.8f, 0.2f, 0f } });

        idx.Entries.Should().HaveCount(3);
        var path = Path.Combine(_dir, SampleEmbeddingIndex.DefaultFileName);
        idx.SaveAtomic(path);

        var loaded = SampleEmbeddingIndex.Load(path);
        var matches = loaded.Search(new[] { 1f, 0f, 0f }, limit: 5, role: "kick", minBpm: 130, maxBpm: 145);
        matches.Should().HaveCount(2);
        matches[0].Entry.Sha256.Should().Be("h1");
        matches[0].CosineSimilarity.Should().BeApproximately(1.0, 1e-4);
    }

    [Fact]
    public void ProducerConfig_RejectsPlaintextApiKeyAndUnoptedRemoteEndpoint()
    {
        var badPath = Path.Combine(_dir, "bad.json");
        File.WriteAllText(badPath, """{ "planner": { "base_url": "http://127.0.0.1:11434/v1", "model": "m", "api_key": "secret" } }""");
        FluentActions.Invoking(() => ProducerConfig.Load(badPath)).Should().Throw<InvalidDataException>();

        var remoteCfg = new ProducerConfig
        {
            Planner = new PlannerConfig { BaseUrl = "https://api.example.com/v1", Model = "m", AllowRemoteEndpoint = false }
        };
        FluentActions.Invoking(() => ProducerConfig.Validate(remoteCfg)).Should().Throw<InvalidOperationException>();

        const string envName = "WB_TEST_PRODUCER_KEY_TMP";
        Environment.SetEnvironmentVariable(envName, "tok-123");
        try
        {
            var okCfg = new ProducerConfig
            {
                Planner = new PlannerConfig { BaseUrl = "https://api.example.com/v1", Model = "m", AllowRemoteEndpoint = true, ApiKeyEnv = envName }
            };
            ProducerConfig.Validate(okCfg);
            ProducerConfig.ResolveApiKey(okCfg.Planner).Should().Be("tok-123");
        }
        finally
        {
            Environment.SetEnvironmentVariable(envName, null);
        }
    }

    [Fact]
    public async Task OpenAiPlannerClient_FallsBackToSecondaryModelOnRateLimit()
    {
        var seenModels = new List<string>();
        using var handler = new StubHttpHandler(req =>
        {
            var body = req.Content!.ReadAsStringAsync().Result;
            if (body.Contains("\"primary\"", StringComparison.Ordinal))
            {
                seenModels.Add("primary");
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("rate limited") };
            }
            seenModels.Add("backup");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"{\\\"ok\\\":true}\"}}]}", Encoding.UTF8, "application/json")
            };
        });

        using var client = new OpenAiPlannerClient(new PlannerConfig
        {
            BaseUrl = "http://127.0.0.1:20128/v1",
            Model = "primary",
            FallbackModels = new[] { "backup" }
        }, handler);

        var reply = await client.CompleteJsonAsync("sys", "user");
        reply.Should().Contain("\"ok\":true");
        seenModels.Should().Equal("primary", "backup");
    }

    [Fact]
    public async Task ProducerLoop_ConvergesAndNeverOverwritesBestSnapshotWithRegression()
    {
        // Round 1: clipped (fails), Round 2: clean (passes), Arrange: clean
        var planner = new SequencePlanner(new Queue<string>(new[]
        {
            "{\"version\":\"core-1\"}",
            "{\"version\":\"core-2\"}",
            "{\"version\":\"arranged\"}"
        }));
        var renderer = new FakeRenderer((plan, _) =>
        {
            var samples = plan.Contains("core-1", StringComparison.Ordinal) ? MakeClippedMix() : MakeCleanMix();
            return new RenderedCandidate("fake.wav", samples, 2, 44100);
        });
        var analyzer = new FakeAnalyzer(new AudioAnalyzerResponse(
            Available: true,
            AnalyzerId: "stub-ear",
            ModelId: "stub-model",
            CapabilitiesUsed: new[] { "audio_qa" },
            Observations: new[] { new AudioAnalyzerObservation("balance", "Looks balanced", Confidence: 0.8) },
            Limitations: new[] { "Stub 16 kHz mono analyzer" }));

        var loop = new ProducerLoop(planner, renderer, new LoopPolicyConfig { CoreBars = 8, MaxIterations = 4, TargetGenre = "house", TargetBpm = 120 }, analyzer);
        var result = await loop.RunAsync("Build a house drop");

        result.Converged.Should().BeTrue();
        result.StopReason.Should().Be("dsp_gates_passed");
        result.BestCore.Iteration.Should().Be(2);
        result.BestCore.PlanJson.Should().Contain("core-2");
        result.FinalArrangementReport!.Pass.Should().BeTrue();
        planner.Prompts[1].Should().Contain("Stub 16 kHz mono analyzer");

        // Regression guard: Round 1 (1 issue: clipping) beats Round 2 (muddy: multiple issues) -> Best remains #1 after stagnation
        var regPlanner = new SequencePlanner(new Queue<string>(new[]
        {
            "{\"version\":\"iter-1\"}",
            "{\"version\":\"iter-2\"}",
            "{\"version\":\"iter-3\"}",
            "{\"version\":\"arranged-from-best\"}"
        }));
        var regRenderer = new FakeRenderer((plan, _) =>
        {
            var samples = plan.Contains("iter-1", StringComparison.Ordinal) ? MakeClippedMix() : MakeMuddyMix();
            return new RenderedCandidate("fake.wav", samples, 2, 44100);
        });
        var regLoop = new ProducerLoop(regPlanner, regRenderer, new LoopPolicyConfig { CoreBars = 8, MaxIterations = 5, StagnationLimit = 2, TargetBpm = 120 });
        var regResult = await regLoop.RunAsync("Test rollback");

        regResult.Converged.Should().BeFalse();
        regResult.StopReason.Should().Be("stagnation_limit");
        regResult.BestCore.Iteration.Should().Be(1);
        regPlanner.Prompts[^1].Should().Contain("iter-1");
    }

    [Fact]
    public async Task McpProducerRenderer_RendersRealProjectMixdownAndKickBassStemsEndToEnd()
    {
        const int sr = 44100;
        var kickWav = Path.Combine(_dir, "kick_80hz.wav");
        var bassWav = Path.Combine(_dir, "bass_80hz.wav");
        var kickBuf = new float[sr / 2];
        var bassBuf = new float[sr * 4];
        for (int i = 0; i < kickBuf.Length; i++)
            kickBuf[i] = 0.55f * MathF.Exp(-i / 2500f) * MathF.Sin(2f * MathF.PI * 80f * i / sr);
        for (int i = 0; i < bassBuf.Length; i++)
            bassBuf[i] = 0.45f * MathF.Sin(2f * MathF.PI * 80f * i / sr);

        using (var kd = AudioDocument.FromSamples(kickBuf, 1, sr, "kick.wav")) kd.SaveAsWave(kickWav);
        using (var bd = AudioDocument.FromSamples(bassBuf, 1, sr, "bass.wav")) bd.SaveAsWave(bassWav);

        var outDir = Path.Combine(_dir, "rendered");
        var plan = $$"""
            {
              "name": "E2E_Loop",
              "bpm": 120.0,
              "sample_tracks": [
                {
                  "track_name": "Kick",
                  "role": "kick",
                  "clips": [
                    { "wav_path": "{{kickWav.Replace("\\", "\\\\")}}", "start_beat": 0.0 },
                    { "wav_path": "{{kickWav.Replace("\\", "\\\\")}}", "start_beat": 1.0 },
                    { "wav_path": "{{kickWav.Replace("\\", "\\\\")}}", "start_beat": 2.0 },
                    { "wav_path": "{{kickWav.Replace("\\", "\\\\")}}", "start_beat": 3.0 }
                  ]
                },
                {
                  "track_name": "Bass",
                  "role": "bass",
                  "clips": [
                    { "wav_path": "{{bassWav.Replace("\\", "\\\\")}}", "start_beat": 0.0 }
                  ]
                }
              ],
              "midi_tracks": []
            }
            """;

        using var mcp = new InProcessMcpToolClient();
        var renderer = new McpProducerRenderer(mcp, outDir);
        var rendered = await renderer.RenderPlanAsync(plan, "e2e_core");

        File.Exists(Path.Combine(outDir, "e2e_core.wbproj")).Should().BeTrue();
        File.Exists(rendered.WavPath).Should().BeTrue();
        rendered.Samples.Should().NotBeEmpty();
        rendered.KickStemSamples.Should().NotBeNullOrEmpty();
        rendered.BassStemSamples.Should().NotBeNullOrEmpty();

        var masking = AudioCritic.AnalyzeLowEndMasking(rendered.KickStemSamples!, rendered.KickChannels, rendered.BassStemSamples!, rendered.BassChannels, rendered.SampleRate);
        masking.IsMasking.Should().BeTrue();
    }
}