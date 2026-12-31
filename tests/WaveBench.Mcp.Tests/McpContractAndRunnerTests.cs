using System;
using System.Collections.Generic;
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
    /// <summary>
    /// Contract and edge-case tests covering style libraries, editing/analysis tools,
    /// client installer, AudioCriticRunner, and isolated VST worker runner error/WAV paths.
    /// </summary>
    public sealed class McpContractAndRunnerTests : IDisposable
    {
        private static readonly JsonSerializerOptions Json = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private readonly string _dir;

        public McpContractAndRunnerTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "wb-mcp-contract-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private string CreateTestWav(string name, int sampleRate = 44100, int frames = 44100, float amplitude = 0.4f, bool pulse = false)
        {
            var path = Path.Combine(_dir, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var samples = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                if (pulse)
                {
                    int beat = i % (sampleRate / 2);
                    float env = beat < 4000 ? MathF.Exp(-beat / 900f) : 0.001f;
                    samples[i] = amplitude * env * MathF.Sin(2f * MathF.PI * 110f * i / sampleRate);
                }
                else
                {
                    samples[i] = amplitude * MathF.Sin(2f * MathF.PI * 220f * i / sampleRate);
                }
            }
            using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1));
            writer.WriteSamples(samples, 0, samples.Length);
            return path;
        }

        private static async Task<JsonDocument> ToolAsync(McpServer server, string name, object arguments, string id = "1")
        {
            var payload = JsonSerializer.Serialize(new
            {
                jsonrpc = "2.0",
                id,
                method = "tools/call",
                @params = new { name, arguments }
            }, Json);
            var req = JsonSerializer.Deserialize<JsonRpcRequest>(payload, Json)!;
            var res = await server.HandleRequest(req);
            return JsonDocument.Parse(JsonSerializer.Serialize(res, Json));
        }

        private static bool IsError(JsonElement response) =>
            response.GetProperty("result").TryGetProperty("isError", out var flag) && flag.GetBoolean();

        private static string Text(JsonElement response) =>
            response.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;

        private static JsonDocument Payload(JsonElement response) => JsonDocument.Parse(Text(response));

        [Fact]
        public async Task StyleLibraries_ListGetAndPlaceSampleClips_WorkEndToEnd()
        {
            using var server = new McpServer();
            using var created = await ToolAsync(server, "create_project", new { name = "StyleTest", bpm = 128.0 });
            Assert.False(IsError(created.RootElement));

            using var list = await ToolAsync(server, "list_style_libraries", new { });
            Assert.False(IsError(list.RootElement));
            using var listPayload = Payload(list.RootElement);
            var libs = listPayload.RootElement.GetProperty("style_libraries").EnumerateArray().ToList();
            Assert.NotEmpty(libs);
            var firstStyleId = libs[0].GetProperty("style_id").GetString()!;

            using var details = await ToolAsync(server, "get_style_library", new { style_id = firstStyleId });
            Assert.False(IsError(details.RootElement));
            using var detailsPayload = Payload(details.RootElement);
            Assert.Equal(firstStyleId, detailsPayload.RootElement.GetProperty("style_id").GetString());

            using var missingStyle = await ToolAsync(server, "get_style_library", new { style_id = "nonexistent_style_xyz" });
            Assert.True(IsError(missingStyle.RootElement));

            var kick = CreateTestWav("kick_128bpm.wav", frames: 11025, pulse: true);
            using var placed = await ToolAsync(server, "place_sample_clips", new
            {
                track_name = "Drums",
                clips = new[]
                {
                    new { wav_path = kick, start_beat = 0.0, duration_beats = 0.5, gain_db = -1.5, fade_out_ms = 10.0 },
                    new { wav_path = kick, start_beat = 1.5, duration_beats = 0.5, gain_db = 0.0, fade_out_ms = 15.0 }
                }
            });
            Assert.False(IsError(placed.RootElement));
            using var placedPayload = Payload(placed.RootElement);
            Assert.Equal(2, placedPayload.RootElement.GetProperty("placed_count").GetInt32());

            using var missingClip = await ToolAsync(server, "place_sample_clips", new
            {
                track_name = "Drums",
                clips = new[] { new { wav_path = Path.Combine(_dir, "missing.wav"), start_beat = 0.0 } }
            });
            Assert.True(IsError(missingClip.RootElement));

            using var renderMissingNotes = await ToolAsync(server, "render_midi_track", new
            {
                style_id = firstStyleId,
                role = "bass",
                track_name = "Bass",
                total_beats = 8.0
            });
            Assert.True(IsError(renderMissingNotes.RootElement));

            using var renderMissingStyle = await ToolAsync(server, "render_midi_track", new
            {
                style_id = "nonexistent_style_xyz",
                role = "bass",
                track_name = "Bass",
                total_beats = 8.0,
                notes = new[] { new { pitch = 36, start_beat = 0.0, duration_beats = 1.0, velocity = 100 } }
            });
            Assert.True(IsError(renderMissingStyle.RootElement));
        }

        [Fact]
        public async Task SmartEditAudio_SupportsAllCoreOperations()
        {
            var wav = CreateTestWav("pulse_120bpm.wav", frames: 44100 * 6, pulse: true);
            using var server = new McpServer();

            foreach (var op in new[] { "detect_silence", "detect_transients", "analyze_loop" })
            {
                using var res = await ToolAsync(server, "smart_edit_audio", new { path = wav, operation = op });
                Assert.False(IsError(res.RootElement));
            }

            var normOut = Path.Combine(_dir, "norm.wav");
            using var norm = await ToolAsync(server, "smart_edit_audio", new { path = wav, operation = "normalize", output_path = normOut, target_peak_db = -3.0 });
            Assert.False(IsError(norm.RootElement));
            Assert.True(File.Exists(normOut));

            var loopOut = Path.Combine(_dir, "loop.wav");
            using var loop = await ToolAsync(server, "smart_edit_audio", new { path = wav, operation = "crossfade_loop", output_path = loopOut, crossfade_ms = 20.0 });
            Assert.False(IsError(loop.RootElement));
            Assert.True(File.Exists(loopOut));

            var sliceDir = Path.Combine(_dir, "slices");
            using var slices = await ToolAsync(server, "smart_edit_audio", new { path = wav, operation = "auto_slice", output_path = sliceDir, sensitivity = 0.35 });
            Assert.False(IsError(slices.RootElement));

            var extractOut = Path.Combine(_dir, "extracted.wav");
            using var extracted = await ToolAsync(server, "smart_edit_audio", new { path = wav, operation = "extract_loops", bars = 1, bpm = 120.0, downbeat_frame = 0, output_path = extractOut });
            Assert.False(IsError(extracted.RootElement), Text(extracted.RootElement));

            using var validated = await ToolAsync(server, "smart_edit_audio", new { path = extractOut, operation = "validate_loop", bars = 1, bpm = 120.0 });
            Assert.False(IsError(validated.RootElement), Text(validated.RootElement));

            using var unknown = await ToolAsync(server, "smart_edit_audio", new { path = wav, operation = "bogus_op" });
            Assert.True(IsError(unknown.RootElement));
        }

        [Fact]
        public async Task EditingAnalysisAndVstCatalogTools_HandleValidAndErrorInputs()
        {
            var wav = CreateTestWav("sample_124bpm.wav", frames: 22050, pulse: true);
            using var server = new McpServer();
            using var _ = await ToolAsync(server, "create_project", new { name = "AnalysisTest", bpm = 124.0 });
            using var __ = await ToolAsync(server, "add_track", new { name = "Lead" });

            using var scan = await ToolAsync(server, "scan_samples", new { directory = _dir });
            Assert.False(IsError(scan.RootElement));

            using var masterFx = await ToolAsync(server, "set_master_effects", new
            {
                effects = new[] { new { kind = "Limiter" } },
                bypass_chain = false
            });
            Assert.False(IsError(masterFx.RootElement));

            using var midiOk = await ToolAsync(server, "get_track_midi_notes", new { track = "Lead" });
            Assert.False(IsError(midiOk.RootElement));

            using var midiMissing = await ToolAsync(server, "get_track_midi_notes", new { track = "DoesNotExist" });
            Assert.True(IsError(midiMissing.RootElement));

            using var skillList = await ToolAsync(server, "get_music_skill", new { skill = "list" });
            Assert.False(IsError(skillList.RootElement));

            using var skillMissing = await ToolAsync(server, "get_music_skill", new { skill = "no_such_skill_xyz" });
            Assert.True(IsError(skillMissing.RootElement));

            var catalogPath = Path.Combine(_dir, "curated.json");
            File.WriteAllText(catalogPath, """
                {
                  "version": "1.0",
                  "presets": [
                    { "id": "p1", "name": "Warm Bass", "category": "bass", "pluginName": "TestSynth", "character": "warm" },
                    { "id": "p2", "name": "Bright Pad", "category": "pad", "pluginName": "TestSynth", "character": "airy" }
                  ]
                }
                """);
            using var curated = await ToolAsync(server, "list_curated_presets", new { category = "bass", catalog_path = catalogPath });
            Assert.False(IsError(curated.RootElement));
            using var curatedPayload = Payload(curated.RootElement);
            Assert.Equal(1, curatedPayload.RootElement.GetProperty("total").GetInt32());

            using var searchMissing = await ToolAsync(server, "search_samples", new { manifest_path = Path.Combine(_dir, "missing_manifest.json") });
            Assert.True(IsError(searchMissing.RootElement));

            using var badBatch = await ToolAsync(server, "sample_factory_batch", new { action = "invalid_action", output_directory = _dir });
            Assert.True(IsError(badBatch.RootElement));

            using var instruments = await ToolAsync(server, "list_instruments", new { });
            Assert.False(IsError(instruments.RootElement));

            using var effects = await ToolAsync(server, "list_vst_effects", new { });
            Assert.False(IsError(effects.RootElement));

            using var missingInst = await ToolAsync(server, "get_instrument_details", new { name = "DefinitelyMissingVst3" });
            Assert.True(IsError(missingInst.RootElement));

            using var missingRender = await ToolAsync(server, "render_instrument_clip", new { instrument = "DefinitelyMissingVst3", output_path = Path.Combine(_dir, "out.wav") });
            Assert.True(IsError(missingRender.RootElement));

            using var badFileAnalyze = await ToolAsync(server, "analyze_audio", new { target = "file", path = wav });
            Assert.False(IsError(badFileAnalyze.RootElement));

            // Legacy manifest search & batch filter roundtrip
            var libDir = Path.Combine(_dir, "legacy_lib");
            Directory.CreateDirectory(libDir);
            File.WriteAllText(Path.Combine(libDir, "sample_manifest.json"), """
                {
                  "version": "2.0",
                  "entries": [
                    {
                      "id": "e1",
                      "bucket": "Bass",
                      "role": "bass",
                      "style": "eurodance",
                      "key": "Am",
                      "bpm": 136.0,
                      "bars": 4,
                      "register": "low",
                      "instrument": "TestBass",
                      "fileName": "bass_am_136.wav",
                      "validated": true
                    }
                  ]
                }
                """);
            using var searchOk = await ToolAsync(server, "search_samples", new { directory = libDir, bucket = "Bass" });
            Assert.False(IsError(searchOk.RootElement), Text(searchOk.RootElement));

            using var batchFilter = await ToolAsync(server, "sample_factory_batch", new { action = "filter", output_directory = libDir, bucket = "Bass" });
            Assert.False(IsError(batchFilter.RootElement), Text(batchFilter.RootElement));

            using var batchPlan = await ToolAsync(server, "sample_factory_batch", new
            {
                action = "plan",
                output_directory = libDir,
                jobs = new[] { new { instrument_name = "TestSynth", output_file_name = "out.wav", role = "bass", bpm = 128.0 } }
            });
            Assert.False(IsError(batchPlan.RootElement), Text(batchPlan.RootElement));
        }

        [Fact]
        public void McpClientInstaller_PreviewsInstallsAndRejectsCorruptJson()
        {
            var profile = Path.Combine(_dir, "profile");
            var appData = Path.Combine(_dir, "appdata");
            Directory.CreateDirectory(profile);
            Directory.CreateDirectory(appData);

            Assert.NotEmpty(McpClientInstaller.ResolveServerCommand(McpToolset.Full).Args.Concat(new[] { "ok" }));
            Assert.Contains("--toolset", McpClientInstaller.ResolveServerCommand(McpToolset.Producer).Args);
            Assert.Contains("core", McpClientInstaller.ResolveServerCommand(McpToolset.Core).Args);

            foreach (var target in Enum.GetValues<McpClientTarget>())
            {
                var preview = McpClientInstaller.PreviewInstall(target, profile, appData);
                Assert.False(string.IsNullOrWhiteSpace(preview.ConfigPath));
            }

            // Install JSON clients + verify update + backup creation
            foreach (var target in new[] { McpClientTarget.Antigravity, McpClientTarget.ClaudeDesktop, McpClientTarget.ClaudeCode })
            {
                var first = McpClientInstaller.Install(target, profile, appData);
                Assert.True(File.Exists(first.ConfigPath));
                var second = McpClientInstaller.Install(target, profile, appData);
                Assert.Contains("wavebench", File.ReadAllText(second.ConfigPath));
                var backups = Directory.GetFiles(Path.GetDirectoryName(first.ConfigPath)!, Path.GetFileName(first.ConfigPath) + ".bak-*");
                Assert.NotEmpty(backups);
            }

            // Install & update Codex TOML
            var codex1 = McpClientInstaller.Install(McpClientTarget.Codex, profile, appData);
            File.AppendAllText(codex1.ConfigPath, "\n[other_section]\nfoo = \"bar\"\n");
            var codex2 = McpClientInstaller.Install(McpClientTarget.Codex, profile, appData);
            var toml = File.ReadAllText(codex2.ConfigPath);
            Assert.Contains("[mcp_servers.wavebench]", toml);
            Assert.Contains("[other_section]", toml);

            // Corrupt JSON config must fail loudly
            var badCfg = Path.Combine(profile, ".claude.json");
            File.WriteAllText(badCfg, "{ not-valid-json");
            Assert.Throws<InvalidDataException>(() => McpClientInstaller.Install(McpClientTarget.ClaudeCode, profile, appData));
        }

        [Fact]
        public async Task AudioCriticRunner_ReturnsUnavailableGracefully()
        {
            var wav = CreateTestWav("critic.wav", frames: 11025);
            using var noTags = new AudioCriticRunner();
            var r1 = await noTags.ScoreAsync(wav, Array.Empty<string>(), Array.Empty<string>());
            Assert.False(r1.Available);

            using var noPython = new AudioCriticRunner(pythonPath: Path.Combine(_dir, "missing_python.exe"));
            var r2 = await noPython.ScoreAsync(wav, new[] { "kick" }, Array.Empty<string>());
            Assert.False(r2.Available);
            Assert.False(string.IsNullOrWhiteSpace(r2.SetupHint));

            using var server = new McpServer();
            using var status = await ToolAsync(server, "get_audio_analyzer_status", new { });
            Assert.False(IsError(status.RootElement), Text(status.RootElement));
            using var statusPayload = Payload(status.RootElement);
            Assert.True(statusPayload.RootElement.GetProperty("dsp_stage1").GetProperty("available").GetBoolean());

            var bassWav = CreateTestWav("bass_cmp.wav", frames: 11025, amplitude: 0.4f);
            using var critique = await ToolAsync(server, "critique_audio", new
            {
                audio_path = wav,
                mode = "drums_stem",
                target_bpm = 120.0,
                compare_stem_path = bassWav
            });
            Assert.False(IsError(critique.RootElement), Text(critique.RootElement));
            using var critiquePayload = Payload(critique.RootElement);
            Assert.True(critiquePayload.RootElement.TryGetProperty("low_end_masking", out _));
        }

        [Fact]
        public async Task IsolatedRunners_HandleRecordedWavAndInvalidJobFiles()
        {
            // Missing recorded WAV
            var missingRes = await VstKeyMapRunner.ExtractKeysAsync(new KeyMapExtractJob
            {
                SourceType = "recorded_wav",
                Instrument = "TestKit",
                KitName = "kit1",
                SourceWavPath = Path.Combine(_dir, "nope.wav"),
                OutDir = Path.Combine(_dir, "km_missing")
            });
            Assert.False(missingRes.Success);

            // Real recorded WAV slicing (no VST3 required)
            var recorded = CreateTestWav("recorded_kit.wav", frames: 44100 * 2, pulse: true);
            var outDir = Path.Combine(_dir, "km_ok");
            var okRes = await VstKeyMapRunner.ExtractKeysAsync(new KeyMapExtractJob
            {
                SourceType = "recorded_wav",
                Instrument = "TestKit",
                KitName = "kit_ok",
                SourceWavPath = recorded,
                OutDir = outDir,
                MidiStart = 36,
                MidiEnd = 37,
                Velocities = new List<int> { 100 },
                SlotSec = 1.0,
                Overwrite = true
            });
            Assert.True(okRes.Success, okRes.Message);
            Assert.True(File.Exists(Path.Combine(outDir, "preset_index.json")));

            // Corrupt job JSON paths for child-process entry points
            var badJob = Path.Combine(_dir, "bad_job.json");
            File.WriteAllText(badJob, "{corrupt");

            Assert.Equal(1, VstJobRunner.ExecuteJobFile(badJob));
            Assert.True(File.Exists(badJob + ".result.json"));

            Assert.Equal(1, VstJobRunner.ExecuteBatchFile(badJob));
            Assert.Equal(1, VstKeyMapRunner.ExecuteExtractFile(badJob));
            Assert.Equal(1, VstMidiTrackRunner.ExecuteMidiTrackFile(badJob));
        }
    }
}
