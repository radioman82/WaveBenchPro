using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using NAudio.Wave;
using WaveBench.Mcp;
using WaveBenchPro;
using WaveBenchPro.Mcp;
using Xunit;

namespace WaveBench.Mcp.Tests
{
    /// <summary>Tests treiben den Server über das echte stdio-Wire-Format (JSON-RPC Zeilen).</summary>
    public sealed class McpServerTests : IDisposable
    {
        private static readonly JsonSerializerOptions Json = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private readonly string _directory;

        public McpServerTests()
        {
            _directory = Path.Combine(Path.GetTempPath(), "wavebench-mcp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        public void Dispose()
        {
            try { Directory.Delete(_directory, true); } catch { }
        }

        private string Sample(string name, int frames = 11025, float amplitude = .25f)
        {
            var path = Path.Combine(_directory, name);
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1));
            var samples = Enumerable.Range(0, frames).Select(i => (float)(amplitude * Math.Sin(i * .05))).ToArray();
            writer.WriteSamples(samples, 0, samples.Length);
            return path;
        }

        private static async Task<JsonDocument> CallAsync(McpServer server, string json)
        {
            var request = JsonSerializer.Deserialize<JsonRpcRequest>(json, Json);
            Assert.NotNull(request);
            var response = await server.HandleRequest(request!);
            var wire = JsonSerializer.Serialize(response, Json);
            return JsonDocument.Parse(wire);
        }

        private static Task<JsonDocument> ToolAsync(McpServer server, string name, object arguments, string id = "1")
            => CallAsync(server, JsonSerializer.Serialize(new
            {
                jsonrpc = "2.0",
                id,
                method = "tools/call",
                @params = new { name, arguments }
            }, Json));

        private static string Text(JsonElement response)
        {
            var content = response.GetProperty("result").GetProperty("content")[0];
            return content.GetProperty("text").GetString()!;
        }

        private static JsonDocument Payload(JsonElement response) => JsonDocument.Parse(Text(response));

        private static bool IsError(JsonElement response)
            => response.GetProperty("result").TryGetProperty("isError", out var flag) && flag.GetBoolean();

        [Fact]
        public async Task ProjectMutationsShareUndoAndRedoHistory()
        {
            using var server = new McpServer();
            using var created = await ToolAsync(server, "create_project", new { name = "History" });
            using var added = await ToolAsync(server, "add_track", new { name = "Original" });
            using var addedPayload = Payload(added.RootElement);
            var trackId = addedPayload.RootElement.GetProperty("track_id").GetString();
            using var updated = await ToolAsync(server, "update_track", new { track_index = 0, name = "Edited" });
            using var effects = await ToolAsync(server, "set_track_effects", new
            {
                track_id = trackId, effects = new[] { new { kind = "Limiter" } }, bypass_chain = true
            });
            Assert.False(IsError(effects.RootElement));
            using var undoEffects = await ToolAsync(server, "checkpoint_project", new { action = "undo" });
            Assert.False(IsError(undoEffects.RootElement));
            using (var summary = await ToolAsync(server, "get_project_summary", new { }))
            using (var payload = Payload(summary.RootElement))
            {
                var track = payload.RootElement.GetProperty("tracks")[0];
                Assert.Equal("Edited", track.GetProperty("name").GetString());
                Assert.Empty(track.GetProperty("effects").EnumerateArray());
            }
            using var undoUpdate = await ToolAsync(server, "checkpoint_project", new { action = "undo" });
            using (var summary = await ToolAsync(server, "get_project_summary", new { }))
            using (var payload = Payload(summary.RootElement))
                Assert.Equal("Original", payload.RootElement.GetProperty("tracks")[0].GetProperty("name").GetString());
            using var redo = await ToolAsync(server, "checkpoint_project", new { action = "redo" });
            Assert.False(IsError(redo.RootElement));
            using (var summary = await ToolAsync(server, "get_project_summary", new { }))
            using (var payload = Payload(summary.RootElement))
                Assert.Equal("Edited", payload.RootElement.GetProperty("tracks")[0].GetProperty("name").GetString());
        }

        [Fact]
        public async Task AddedClipAndLaterTrackEditUndoSeparately()
        {
            using var server = new McpServer();
            using var created = await ToolAsync(server, "create_project", new { name = "History" });
            using var added = await ToolAsync(server, "add_track", new { name = "Original" });
            using var addedPayload = Payload(added.RootElement);
            var id = addedPayload.RootElement.GetProperty("track_id").GetString();
            using var clip = await ToolAsync(server, "add_clip", new { track_id = id, audio_path = Sample("clip.wav"), start_bar = 1 });
            Assert.False(IsError(clip.RootElement));
            using var edit = await ToolAsync(server, "update_track", new { track_index = 0, name = "Edited" });
            using var undoEdit = await ToolAsync(server, "checkpoint_project", new { action = "undo" });
            using (var summary = await ToolAsync(server, "get_project_summary", new { }))
            using (var payload = Payload(summary.RootElement))
            {
                var track = payload.RootElement.GetProperty("tracks")[0];
                Assert.Equal("Original", track.GetProperty("name").GetString());
                Assert.Equal(1, track.GetProperty("clip_count").GetInt32());
            }
            using var undoClip = await ToolAsync(server, "checkpoint_project", new { action = "undo" });
            using (var summary = await ToolAsync(server, "get_project_summary", new { }))
            using (var payload = Payload(summary.RootElement))
                Assert.Equal(0, payload.RootElement.GetProperty("tracks")[0].GetProperty("clip_count").GetInt32());
        }

        [Fact]
        public async Task InitializeHandshakeExposesProtocolAndToolsCapability()
        {
            using var server = new McpServer();
            using var doc = await CallAsync(server, "{\"jsonrpc\":\"2.0\",\"id\":\"init-1\",\"method\":\"initialize\",\"params\":{}}");
            var root = doc.RootElement;
            Assert.Equal("2.0", root.GetProperty("jsonrpc").GetString());
            Assert.Equal("init-1", root.GetProperty("id").GetString());
            Assert.Equal("2024-11-05", root.GetProperty("result").GetProperty("protocolVersion").GetString());
            Assert.True(root.GetProperty("result").GetProperty("capabilities").TryGetProperty("tools", out _));
            Assert.Equal("WaveBench.Mcp", root.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString());
            Assert.Equal(typeof(McpServer).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().Single().InformationalVersion.Split('+')[0],
                root.GetProperty("result").GetProperty("serverInfo").GetProperty("version").GetString());
        }

        [Fact]
        public async Task ToolsListContainsAllToolsWithSchemas()
        {
            using var server = new McpServer();
            using var doc = await CallAsync(server, "{\"jsonrpc\":\"2.0\",\"id\":\"list-1\",\"method\":\"tools/list\"}");
            var tools = doc.RootElement.GetProperty("result").GetProperty("tools");
            var names = tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToArray();
            Assert.Equal(new[]
            {
                "get_library_status", "search_library", "load_library_sample", "save_library_sample", "get_library_kit", "update_library_metadata",
                "scan_samples", "create_project", "add_track", "add_clip",
                "set_track_effects", "save_project", "render_mixdown", "play_project", "get_project_summary",
                "list_instruments", "get_instrument_details", "render_instrument_clip",
                "open_project", "update_track", "edit_clip", "checkpoint_project",
                "analyze_audio", "critique_audio", "get_audio_analyzer_status", "import_midi", "export_midi",
                "smart_edit_audio", "sample_factory_batch", "search_samples", "get_music_skill", "evaluate_mix_quality",
                "audition_instrument_presets", "list_vst_effects", "audition_effect", "set_master_effects",
                "get_track_midi_notes", "list_curated_presets", "load_vst_preset",
                "list_style_libraries", "get_style_library", "place_sample_clips", "render_midi_track",
                "apply_midi_to_template", "expand_abc_to_midi"
            }, names);
            foreach (var tool in tools.EnumerateArray())
            {
                Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("description").GetString()));
                Assert.Equal("object", tool.GetProperty("inputSchema").GetProperty("type").GetString());
            }
        }

        [Fact]
        public async Task UnknownMethodProducesJsonRpcMethodNotFound()
        {
            using var server = new McpServer();
            using var doc = await CallAsync(server, "{\"jsonrpc\":\"2.0\",\"id\":\"err-1\",\"method\":\"does/not/exist\"}");
            Assert.Equal(-32601, doc.RootElement.GetProperty("error").GetProperty("code").GetInt32());
        }

        [Fact]
        public async Task AddTrackWithoutProjectIsReportedAsToolError()
        {
            using var server = new McpServer();
            using var doc = await ToolAsync(server, "add_track", new { name = "Drums" });
            Assert.True(IsError(doc.RootElement));
            Assert.Contains("create_project", Text(doc.RootElement));
        }

        [Fact]
        public async Task CritiqueAudio_HandlesMissingFileAndEvaluatesValidWav()
        {
            using var server = new McpServer();
            using var missing = await ToolAsync(server, "critique_audio", new { audio_path = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.wav") });
            Assert.False(IsError(missing.RootElement));
            using var missingPayload = JsonDocument.Parse(Text(missing.RootElement));
            Assert.False(missingPayload.RootElement.GetProperty("pass").GetBoolean());

            var tempWav = Path.Combine(Path.GetTempPath(), $"wb-critic-test-{Guid.NewGuid():N}.wav");
            try
            {
                const int sr = 44100;
                var samples = new float[sr];
                for (int i = 0; i < sr / 2; i++)
                {
                    double t = i / (double)sr;
                    float s = (float)(0.8 * Math.Exp(-t * 14.0) * Math.Sin(2.0 * Math.PI * 60.0 * t));
                    samples[i * 2] = s;
                    samples[i * 2 + 1] = s;
                }
                using (var audio = WaveBenchPro.AudioDocument.FromSamples(samples, 2, sr, "kick.wav"))
                    audio.SaveAsWave(tempWav);

                using var first = await ToolAsync(server, "critique_audio", new { audio_path = tempWav, mode = "oneshot", expected_role = "kick" });
                Assert.False(IsError(first.RootElement));
                using var p1 = JsonDocument.Parse(Text(first.RootElement));
                Assert.True(p1.RootElement.GetProperty("pass").GetBoolean());

                using var second = await ToolAsync(server, "critique_audio", new { audio_path = tempWav, mode = "oneshot", expected_role = "kick" });
                using var p2 = JsonDocument.Parse(Text(second.RootElement));
                Assert.True(p2.RootElement.GetProperty("cache_hit").GetBoolean());
            }
            finally
            {
                if (File.Exists(tempWav)) File.Delete(tempWav);
            }
        }

        [Fact]
        public async Task ScanSamplesReturnsMetadataForAudioFiles()
        {
            Sample("kick.wav");
            Sample("sub" + Path.DirectorySeparatorChar + "bass.wav");
            using var server = new McpServer();

            using var recursive = await ToolAsync(server, "scan_samples", new { directory = _directory });
            using var payload = Payload(recursive.RootElement);
            Assert.Equal(2, payload.RootElement.GetProperty("count").GetInt32());
            var file = payload.RootElement.GetProperty("files")[0];
            Assert.Equal(44100, file.GetProperty("sample_rate").GetInt32());
            Assert.Equal(1, file.GetProperty("channels").GetInt32());
            Assert.Equal(.25, file.GetProperty("duration_seconds").GetDouble(), 3);

            using var flat = await ToolAsync(server, "scan_samples", new { directory = _directory, recursive = false });
            using var flatPayload = Payload(flat.RootElement);
            Assert.Equal(1, flatPayload.RootElement.GetProperty("count").GetInt32());
        }

        [Fact]
        public async Task ScanSamplesRejectsMissingDirectory()
        {
            using var server = new McpServer();
            using var doc = await ToolAsync(server, "scan_samples", new { directory = Path.Combine(_directory, "fehlt") });
            Assert.True(IsError(doc.RootElement));
        }

        [Fact]
        public async Task HitProductionFlowSavesProjectAndRendersValidWave()
        {
            var drums = Sample("drums.wav");
            var bass = Sample("bass.wav");
            using var server = new McpServer();

            using (var created = await ToolAsync(server, "create_project", new { name = "McpHit", bpm = 120.0, sample_rate = 44100 }))
            {
                Assert.False(IsError(created.RootElement));
                Assert.Contains("McpHit", Text(created.RootElement));
            }

            using var drumsTrackDoc = await ToolAsync(server, "add_track", new { name = "Drums", gain = .8, pan = -.25 });
            using var drumsTrack = Payload(drumsTrackDoc.RootElement);
            var drumsId = drumsTrack.RootElement.GetProperty("track_id").GetString()!;
            Assert.True(Guid.TryParse(drumsId, out _));

            using var bassTrackDoc = await ToolAsync(server, "add_track", new { name = "Bass" });
            using var bassTrack = Payload(bassTrackDoc.RootElement);
            var bassId = bassTrack.RootElement.GetProperty("track_id").GetString()!;

            using var clipDoc = await ToolAsync(server, "add_clip", new { track_id = drumsId, audio_path = drums, start_bar = 1.0 });
            using var clip = Payload(clipDoc.RootElement);
            Assert.True(Guid.TryParse(clip.RootElement.GetProperty("clip_id").GetString(), out _));
            Assert.Equal(0, clip.RootElement.GetProperty("start_frame").GetInt64());

            // Takt 5 bei 120 BPM in 4/4 => Beat 16 => 16 * 22050 Frames
            using var lateClipDoc = await ToolAsync(server, "add_clip", new { track_id = bassId, audio_path = bass, start_bar = 5.0, duration_scale = 1.5 });
            using var lateClip = Payload(lateClipDoc.RootElement);
            Assert.Equal(352800, lateClip.RootElement.GetProperty("start_frame").GetInt64());
            Assert.Equal(1.5, lateClip.RootElement.GetProperty("duration_scale").GetDouble(), 3);

            using var fxDoc = await ToolAsync(server, "set_track_effects", new
            {
                track_id = drumsId,
                effects = new object[]
                {
                    new { kind = "Equalizer", settings = new { frequency = 3200.0, q = 1.2, gain_db = 3.0 } },
                    new { kind = "Compressor", settings = new { threshold_db = -12.0, ratio = 3.0, attack_ms = 5.0, release_ms = 80.0, makeup_db = 2.0 } },
                    new { kind = "Limiter", enabled = false }
                }
            });
            using var fx = Payload(fxDoc.RootElement);
            Assert.Equal(3, fx.RootElement.GetProperty("effect_count").GetInt32());

            var projectPath = Path.Combine(_directory, "hit.wbproj");
            using (var saved = await ToolAsync(server, "save_project", new { file_path = projectPath }))
                Assert.False(IsError(saved.RootElement));
            Assert.True(File.Exists(projectPath));

            var mixdownPath = Path.Combine(_directory, "hit.wav");
            using (var rendered = await ToolAsync(server, "render_mixdown", new { output_path = mixdownPath }))
            {
                Assert.False(IsError(rendered.RootElement));
                using var info = Payload(rendered.RootElement);
                Assert.Equal(44100, info.RootElement.GetProperty("sample_rate").GetInt32());
                Assert.True(info.RootElement.GetProperty("file_size_bytes").GetInt64() > 44);
            }

            Assert.True(File.Exists(mixdownPath));
            using (var reader = new WaveFileReader(mixdownPath))
            {
                Assert.Equal(2, reader.WaveFormat.Channels);
                Assert.Equal(44100, reader.WaveFormat.SampleRate);
                Assert.True(reader.TotalTime.TotalSeconds >= 8.2);
                var allBytes = File.ReadAllBytes(mixdownPath);
                Assert.Contains(allBytes.Skip(44), b => b != 0);
            }

            using var summaryDoc = await ToolAsync(server, "get_project_summary", new { });
            using var summary = Payload(summaryDoc.RootElement);
            Assert.Equal(120.0, summary.RootElement.GetProperty("bpm").GetDouble());
            Assert.Equal(2, summary.RootElement.GetProperty("track_count").GetInt32());
            var summaryDrums = summary.RootElement.GetProperty("tracks")[0];
            Assert.Equal("Drums", summaryDrums.GetProperty("name").GetString());
            Assert.Equal(1, summaryDrums.GetProperty("clips").GetArrayLength());
            Assert.Equal(3, summaryDrums.GetProperty("effects").GetArrayLength());
            Assert.Equal(5.0, summary.RootElement.GetProperty("tracks")[1].GetProperty("clips")[0].GetProperty("start_bar").GetDouble(), 3);
        }

        [Fact]
        public async Task AddClipRejectsUnknownTrackAndMissingFile()
        {
            var sample = Sample("loop.wav");
            using var server = new McpServer();
            await ToolAsync(server, "create_project", new { name = "Fehlerfaelle" });
            using var trackDoc = await ToolAsync(server, "add_track", new { name = "Lead" });
            using var track = Payload(trackDoc.RootElement);
            var trackId = track.RootElement.GetProperty("track_id").GetString()!;

            using var unknownTrack = await ToolAsync(server, "add_clip", new { track_id = Guid.NewGuid().ToString(), audio_path = sample, start_bar = 1.0 });
            Assert.True(IsError(unknownTrack.RootElement));

            using var missingFile = await ToolAsync(server, "add_clip", new { track_id = trackId, audio_path = Path.Combine(_directory, "gibts-nicht.wav"), start_bar = 1.0 });
            Assert.True(IsError(missingFile.RootElement));
        }

        [Fact]
        public async Task SummaryWithoutProjectIsFriendly()
        {
            using var server = new McpServer();
            using var doc = await ToolAsync(server, "get_project_summary", new { });
            using var payload = Payload(doc.RootElement);
            Assert.Contains("Kein aktives Projekt", payload.RootElement.GetProperty("message").GetString());
        }

        [Fact]
        public async Task ExtendedP1ToP4Tools_WorkEndToEnd()
        {
            using var server = new McpServer();
            using var listDoc = await CallAsync(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}");
            var tools = listDoc.RootElement.GetProperty("result").GetProperty("tools");
            Assert.Equal(45, tools.GetArrayLength());

            var sample = Sample("loop.wav");
            await ToolAsync(server, "create_project", new { name = "P1To4", bpm = 122.0 });
            await ToolAsync(server, "add_track", new { name = "Bass" });

            using var upd = await ToolAsync(server, "update_track", new { track_index = 0, name = "ItaloBass", pan = -0.2, gain_db = -3.0 });
            Assert.False(IsError(upd.RootElement));

            using var undo = await ToolAsync(server, "checkpoint_project", new { action = "undo" });
            Assert.False(IsError(undo.RootElement));

            using var analyze = await ToolAsync(server, "analyze_audio", new { target = "file", path = sample });
            Assert.False(IsError(analyze.RootElement));

            using var eval = await ToolAsync(server, "evaluate_mix_quality", new { target = "file", path = sample, genre = "Italo-Disco", iteration = 1 });
            Assert.False(IsError(eval.RootElement));

            var midiPath = Path.Combine(_directory, "test.mid");
            using var expMidi = await ToolAsync(server, "export_midi", new { path = midiPath, bpm = 122.0 });
            Assert.False(IsError(expMidi.RootElement));
            Assert.True(File.Exists(midiPath));

            using var impMidi = await ToolAsync(server, "import_midi", new { path = midiPath });
            Assert.False(IsError(impMidi.RootElement));

            using var skill = await ToolAsync(server, "get_music_skill", new { skill = "italo-disco" });
            Assert.False(IsError(skill.RootElement));
        }

        [Fact]
        public async Task ToolsListMatchesDocumentation()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var docPath = Path.Combine(repoRoot, "docs", "McpTools.md");
            Assert.True(File.Exists(docPath), $"Missing {docPath}");
            var doc = File.ReadAllText(docPath);

            using var server = new McpServer();
            using var listDoc = await CallAsync(server, "{\"jsonrpc\":\"2.0\",\"id\":\"doc-1\",\"method\":\"tools/list\"}");
            var tools = listDoc.RootElement.GetProperty("result").GetProperty("tools");
            foreach (var tool in tools.EnumerateArray())
            {
                var name = tool.GetProperty("name").GetString()!;
                Assert.Contains($"`{name}`", doc, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task InitializeIncludesInstructionsForSkillsAndProbing()
        {
            using var server = new McpServer();
            using var initDoc = await CallAsync(server, "{\"jsonrpc\":\"2.0\",\"id\":\"init-1\",\"method\":\"initialize\"}");
            var instructions = initDoc.RootElement.GetProperty("result").GetProperty("instructions").GetString()!;
            Assert.Contains("get_music_skill", instructions);
            Assert.Contains("audition_instrument_presets", instructions);
            Assert.Contains("audition_effect", instructions);
        }

        [Fact]
        public async Task ToolsetProfilesShrinkAdvertisedSchemaSurface()
        {
            Assert.Equal(McpToolset.Full, McpServer.ParseToolsetFromArgs(new[] { "--mcp" }));
            Assert.Equal(McpToolset.Producer, McpServer.ParseToolsetFromArgs(new[] { "--mcp", "--toolset", "producer" }));
            Assert.Equal(McpToolset.Core, McpServer.ParseToolsetFromArgs(new[] { "--toolset=core" }));
            Assert.Throws<ArgumentException>(() => McpServer.ParseToolset("invalid"));

            using var producer = new McpServer(toolset: McpToolset.Producer);
            using var producerDoc = await CallAsync(producer, "{\"jsonrpc\":\"2.0\",\"id\":\"ts-p\",\"method\":\"tools/list\"}");
            var producerTools = producerDoc.RootElement.GetProperty("result").GetProperty("tools");
            Assert.Equal(15, producerTools.GetArrayLength());
            Assert.True(producerDoc.RootElement.GetRawText().Length < 12000, "Producer toolset schema should stay compact for local LLMs");

            using var core = new McpServer(toolset: McpToolset.Core);
            using var coreDoc = await CallAsync(core, "{\"jsonrpc\":\"2.0\",\"id\":\"ts-c\",\"method\":\"tools/list\"}");
            var coreTools = coreDoc.RootElement.GetProperty("result").GetProperty("tools");
            Assert.Equal(12, coreTools.GetArrayLength());
            Assert.True(coreDoc.RootElement.GetRawText().Length < 12000, "Core toolset schema should stay compact for local LLMs");
        }

        [Fact]
        public void VstAudioProbeClassifiesInstrumentsEffectsAndPresets()
        {
            const int sr = 48000;
            var silent = new float[sr];
            Assert.True(VstAudioProbe.ClassifyInstrumentAudio(silent, sr).IsSilent);

            var bass = new float[sr];
            for (var i = 0; i < sr / 2; i++)
            {
                var s = 0.6f * MathF.Sin(2f * MathF.PI * 80f * i / sr);
                bass[i * 2] = s; bass[i * 2 + 1] = s;
            }
            var bassProfile = VstAudioProbe.ClassifyInstrumentAudio(bass, sr);
            Assert.False(bassProfile.IsSilent);
            Assert.Contains("bass", bassProfile.SuggestedRole, StringComparison.OrdinalIgnoreCase);

            var dry = VstAudioProbe.CreateEffectProbeInput(sr);
            var wetReverb = (float[])dry.Clone();
            for (var i = (int)(sr * 0.85); i < wetReverb.Length / 2; i++)
            {
                var tailSample = 0.08f * MathF.Sin(2f * MathF.PI * 300f * i / sr);
                wetReverb[i * 2] = tailSample;
                wetReverb[i * 2 + 1] = tailSample;
            }
            var fxProfile = VstAudioProbe.ClassifyEffectAudio(dry, wetReverb, sr);
            Assert.Equal("reverb-or-delay", fxProfile.DetectedCategory);

            var presetRoot = Path.Combine(_directory, "VST3 Presets", "Arturia", "Analog Lab 4", "Brass");
            Directory.CreateDirectory(presetRoot);
            File.WriteAllText(Path.Combine(presetRoot, "ItaloBrass.vstpreset"), "dummy");
            var discovered = VstAudioProbe.DiscoverPresets("Analog Lab 4", "Arturia", new[] { Path.Combine(_directory, "VST3 Presets") });
            Assert.Single(discovered);
            Assert.Equal("ItaloBrass", discovered[0].Name);
            Assert.Equal("Brass", discovered[0].Category);
        }

        [Fact]
        public void McpClientInstallerWritesClientConfigsWithoutClobbering()
        {
            var profile = Path.Combine(_directory, "profile");
            var appData = Path.Combine(_directory, "appdata");
            var agyConfig = Path.Combine(profile, ".gemini", "antigravity", "mcp_config.json");
            Directory.CreateDirectory(Path.GetDirectoryName(agyConfig)!);
            File.WriteAllText(agyConfig, "{\"mcpServers\":{\"other\":{\"command\":\"foo\"}}}");

            var agyRes = McpClientInstaller.Install(McpClientTarget.Antigravity, profile, appData);
            var agyText = File.ReadAllText(agyRes.ConfigPath);
            Assert.Contains("\"other\"", agyText);
            Assert.Contains("\"wavebench\"", agyText);

            var codexRes = McpClientInstaller.Install(McpClientTarget.Codex, profile, appData);
            var codexText = File.ReadAllText(codexRes.ConfigPath);
            Assert.Contains("[mcp_servers.wavebench]", codexText);
        }

        [Fact]
        public async Task ListInstrumentsAndTrackAudioAnalysisDoNotOverflowOrHitMemoryLimit()
        {
            using var server = new McpServer();
            using var listInst = await ToolAsync(server, "list_instruments", new { });
            Assert.False(IsError(listInst.RootElement));

            var sample = Sample("loop.wav");
            await ToolAsync(server, "create_project", new { name = "AnalyzeTrackTest", bpm = 120.0 });
            using var trackDoc = await ToolAsync(server, "add_track", new { name = "Analogbass" });
            using var trackPayload = Payload(trackDoc.RootElement);
            var trackId = trackPayload.RootElement.GetProperty("track_id").GetString()!;
            await ToolAsync(server, "add_clip", new { track_id = trackId, audio_path = sample, start_bar = 1.0 });

            using var analyzeTrack = await ToolAsync(server, "analyze_audio", new { target = "track", track_index = 0 });
            Assert.False(IsError(analyzeTrack.RootElement));
        }

        [Fact]
        public async Task MasterEffectsAndBypassChainAndMediaIntegrity_WorkInMcp()
        {
            using var server = new McpServer();
            var sample = Sample("loop.wav");
            var missingSample = Path.Combine(_directory, "missing_sample.wav");
            File.Copy(sample, missingSample);

            await ToolAsync(server, "create_project", new { name = "MasterFxTest", bpm = 120.0 });
            using var trackDoc = await ToolAsync(server, "add_track", new { name = "Lead" });
            using var trackPayload = Payload(trackDoc.RootElement);
            var trackId = trackPayload.RootElement.GetProperty("track_id").GetString()!;
            await ToolAsync(server, "add_clip", new { track_id = trackId, audio_path = missingSample, start_bar = 1.0 });

            using var trackFx = await ToolAsync(server, "set_track_effects", new
            {
                track_id = trackId,
                bypass_chain = true,
                effects = new[] { new { kind = "gain", enabled = true, gain_db = -6.0 } }
            });
            Assert.False(IsError(trackFx.RootElement));
            using var trackFxPayload = Payload(trackFx.RootElement);
            Assert.True(trackFxPayload.RootElement.GetProperty("bypass_chain").GetBoolean());

            using var masterFx = await ToolAsync(server, "set_master_effects", new
            {
                bypass_chain = false,
                effects = new[] { new { kind = "limiter", enabled = true, threshold_db = -1.0 } }
            });
            Assert.False(IsError(masterFx.RootElement));
            using var masterFxPayload = Payload(masterFx.RootElement);
            Assert.False(masterFxPayload.RootElement.GetProperty("bypass_chain").GetBoolean());
            Assert.Equal(1, masterFxPayload.RootElement.GetProperty("master_effect_count").GetInt32());

            var outWav = Path.Combine(_directory, "master_out.wav");
            using var okMix = await ToolAsync(server, "render_mixdown", new { output_path = outWav });
            Assert.False(IsError(okMix.RootElement));
            Assert.True(File.Exists(outWav));

            File.Delete(missingSample);
            using var badMix = await ToolAsync(server, "render_mixdown", new { output_path = outWav });
            Assert.True(IsError(badMix.RootElement));
        }

        [Fact]
        public async Task SmartEditAudio_LoopAnalyzeExtractValidate_Work()
        {
            using var server = new McpServer();
            var sample = Path.Combine(_directory, "loop_3s_120.wav");
            var sr = 44100;
            var frames = sr * 3;
            var buf = new float[frames * 2];
            for (var beat = 0; beat < 6; beat++)
            {
                var start = (int)(beat * 0.5 * sr);
                for (var i = 0; i < 2000 && start + i < frames; i++)
                {
                    var v = 0.7f * MathF.Exp(-i / 400f) * MathF.Sin(2f * MathF.PI * 70f * i / sr);
                    buf[(start + i) * 2] = v;
                    buf[(start + i) * 2 + 1] = v;
                }
            }
            using (var doc = WaveBenchPro.AudioDocument.FromSamples(buf, 2, sr))
                doc.SaveAsWave(sample);

            using var analyzeDoc = await ToolAsync(server, "smart_edit_audio", new
            {
                path = sample,
                operation = "analyze_loop",
                bpm = 120.0
            });
            Assert.False(IsError(analyzeDoc.RootElement));
            using var analyzePayload = Payload(analyzeDoc.RootElement);
            Assert.Equal(120.0, analyzePayload.RootElement.GetProperty("bpm").GetDouble());

            var outLoop = Path.Combine(_directory, "extracted_1bar.wav");
            using var extractDoc = await ToolAsync(server, "smart_edit_audio", new
            {
                path = sample,
                operation = "extract_loops",
                bars = 1,
                bpm = 120.0,
                output_path = outLoop
            });
            Assert.False(IsError(extractDoc.RootElement));
            Assert.True(File.Exists(outLoop));
            using var extractPayload = Payload(extractDoc.RootElement);
            var validation = extractPayload.RootElement.GetProperty("validation");
            Assert.True(validation.GetProperty("drift_32_reps_frames").GetInt64() <= 1);

            using var valDoc = await ToolAsync(server, "smart_edit_audio", new
            {
                path = outLoop,
                operation = "validate_loop",
                bars = 1,
                bpm = 120.0
            });
            Assert.False(IsError(valDoc.RootElement));
        }

        [Fact]
        public async Task GetTrackMidiNotes_HandlesEmptyAndMissingTracks()
        {
            using var server = new McpServer();
            using var createDoc = await ToolAsync(server, "create_project", new { name = "SchlagerTest", bpm = 124.0, sample_rate = 44100 });
            Assert.False(IsError(createDoc.RootElement));

            using var trackDoc = await ToolAsync(server, "add_track", new { name = "Refrain_Melodie" });
            Assert.False(IsError(trackDoc.RootElement));

            using var emptyDoc = await ToolAsync(server, "get_track_midi_notes", new { track = "Refrain_Melodie" });
            Assert.False(IsError(emptyDoc.RootElement));
            using var emptyPayload = Payload(emptyDoc.RootElement);
            Assert.Equal("Refrain_Melodie", emptyPayload.RootElement.GetProperty("track_name").GetString());
            Assert.Equal(0, emptyPayload.RootElement.GetProperty("total_bars").GetInt32());
            Assert.Empty(emptyPayload.RootElement.GetProperty("bars").EnumerateArray());

            using var missingDoc = await ToolAsync(server, "get_track_midi_notes", new { track = "Unbekannt" });
            Assert.True(IsError(missingDoc.RootElement));
        }
    }
}
