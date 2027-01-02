using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WaveBenchPro;
using NAudio.Vst3;
using WaveBenchPro.Mcp;

namespace WaveBench.Mcp
{
    public partial class McpServer : IDisposable
    {
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false
        };

        private readonly IProjectSession? _projectSession;
        private readonly SampleLibrarySettings? _librarySettings;
        private readonly Stream? _protocolOutputStream;
        private readonly McpToolset _toolset;
        private MultitrackProject? _currentProject;
        private bool _hasPrivateProject;
        private readonly ProjectWorkspace _clipWorkspace = new();
        private readonly Dictionary<string, AudioDocument> _loadedDocuments = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Label, DateTime TimestampUtc, MultitrackProject Snapshot)> _checkpoints = new();

        public McpServer(Stream? protocolOutputStream = null, SampleLibrarySettings? librarySettings = null, McpToolset toolset = McpToolset.Full)
        {
            _librarySettings = librarySettings;
            _protocolOutputStream = protocolOutputStream;
            _toolset = toolset;
        }

        internal McpServer(IProjectSession? projectSession, Stream? protocolOutputStream = null, SampleLibrarySettings? librarySettings = null, McpToolset toolset = McpToolset.Full)
            : this(protocolOutputStream, librarySettings, toolset)
        {
            _projectSession = projectSession;
        }

        public void Dispose()
        {
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();
            _audioCriticRunner.Dispose();
            _clipWorkspace.Dispose();
            GC.SuppressFinalize(this);
        }

        public async Task RunAsync()
        {
            var utf8NoBom = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            if (_protocolOutputStream == null) Console.OutputEncoding = utf8NoBom;
            Console.InputEncoding = utf8NoBom;
            using var writer = new StreamWriter(_protocolOutputStream ?? Console.OpenStandardOutput(), utf8NoBom, leaveOpen: _protocolOutputStream != null) { AutoFlush = true };
            using var reader = new StreamReader(Console.OpenStandardInput(), utf8NoBom);

            while (true)
            {
                var line = await reader.ReadLineAsync();
                if (line == null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                try
                {
                    var request = JsonSerializer.Deserialize<JsonRpcRequest>(line, _jsonOptions);
                    if (request == null) continue;

                    if (IsNotification(request.Id))
                    {
                        _ = HandleRequest(request);
                        continue;
                    }

                    var response = await HandleRequest(request);
                    var json = JsonSerializer.Serialize(response, _jsonOptions);
                    await writer.WriteLineAsync(json);
                    await writer.FlushAsync();
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Kritischer Fehler: {ex.Message}");
                }
            }
        }

        public async Task<JsonRpcResponse> HandleRequest(JsonRpcRequest request)
        {
            try
            {
                return request.Method switch
                {
                    "initialize" => HandleInitialize(request),
                    "notifications/initialized" => new JsonRpcResponse { Id = null },
                    "tools/list" => HandleToolsList(request),
                    "tools/call" => await HandleToolCall(request),
                    "ping" => new JsonRpcResponse { Id = request.Id, Result = new { } },
                    _ => CreateErrorResponse(request.Id, -32601, "Method not found")
                };
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Fehler bei {request.Method}: {ex}");
                return CreateErrorResponse(request.Id, -32603, $"Internal error: {ex.Message}");
            }
        }

        private JsonRpcResponse HandleInitialize(JsonRpcRequest request)
        {
            var requested = request.Params is JsonElement p &&
                p.ValueKind == JsonValueKind.Object &&
                p.TryGetProperty("protocolVersion", out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
            var negotiated = requested is "2024-11-05" or "2025-03-26" or "2025-06-18" ? requested : "2024-11-05";
            return new JsonRpcResponse
            {
                Id = request.Id,
                Result = new
                {
                    protocolVersion = negotiated,
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = "WaveBench.Mcp", version = BuildIdentity.Version },
                    instructions = _toolset == McpToolset.Producer
                        ? "Compact producer toolset: call list_style_libraries -> get_style_library(style_id), use place_sample_clips for drums/FX and render_midi_track for synth roles, render_mixdown to export, and critique_audio to verify."
                        : _toolset == McpToolset.Core
                            ? "Compact core toolset: create or open a project, manage tracks/clips/effects, use checkpoint_project for undo/rollback, and export via render_mixdown."
                            : "For music production, load get_music_skill(skill='list') plus the relevant genre and 'arrangement-mixing' guides first, and inspect instruments/effects with list_instruments / get_instrument_details / audition_instrument_presets and list_vst_effects / audition_effect before rendering."
                }
            };
        }

        private async Task<JsonRpcResponse> HandleToolCall(JsonRpcRequest request)
        {
            var call = JsonSerializer.Deserialize<ToolCallRequest>(request.Params?.ToString() ?? "{}", _jsonOptions);
            if (call == null) return CreateErrorResponse(request.Id, -32602, "Invalid ToolCall parameters");

            try
            {
                object result = call.Name switch
                {
                    "get_library_status" or "search_library" or "load_library_sample" or "save_library_sample" or "get_library_kit" or "update_library_metadata"
                        => await ToolLibraryAsync(call.Name, call.Arguments),
                    "scan_samples" => ToolScanSamples(call.Arguments),
                    "create_project" => ToolCreateProject(call.Arguments),
                    "add_track" => await SharedProjectMutationAsync(() => ToolAddTrack(call.Arguments)),
                    "add_clip" => await ToolAddClip(call.Arguments),
                    "set_track_effects" => await SharedProjectMutationAsync(() => ToolSetTrackEffects(call.Arguments)),
                    "save_project" => await ToolSaveProject(call.Arguments),
                    "render_mixdown" => await ToolRenderMixdown(call.Arguments),
                    "play_project" => ToolPlayProject(call.Arguments),
                    "get_project_summary" => await ToolGetProjectSummaryAsync(),
                    "list_instruments" => ToolListInstruments(call.Arguments),
                    "get_instrument_details" => await ToolGetInstrumentDetails(call.Arguments),
                    "render_instrument_clip" => await ToolRenderInstrumentClip(call.Arguments),
                    "open_project" => await ToolOpenProject(call.Arguments),
                    "update_track" => await SharedProjectMutationAsync(() => ToolUpdateTrack(call.Arguments)),
                    "edit_clip" => await ToolEditClipAsync(call.Arguments),
                    "checkpoint_project" => await ToolCheckpointProjectAsync(call.Arguments),
                    "analyze_audio" => ToolAnalyzeAudio(call.Arguments),
                    "critique_audio" => await ToolCritiqueAudioAsync(call.Arguments),
                    "get_audio_analyzer_status" => ToolGetAudioAnalyzerStatus(),
                    "import_midi" => await ToolImportMidi(call.Arguments),
                    "export_midi" => ToolExportMidi(call.Arguments),
                    "smart_edit_audio" => ToolSmartEditAudio(call.Arguments),
                    "sample_factory_batch" => await ToolSampleFactoryBatch(call.Arguments),
                    "search_samples" => ToolSearchSamples(call.Arguments),
                    "get_music_skill" => ToolGetMusicSkill(call.Arguments),
                    "evaluate_mix_quality" => ToolEvaluateMixQuality(call.Arguments),
                    "audition_instrument_presets" => await ToolAuditionInstrumentPresets(call.Arguments),
                    "list_vst_effects" => ToolListVstEffects(call.Arguments),
                    "audition_effect" => await ToolAuditionEffect(call.Arguments),
                    "set_master_effects" => await SharedProjectMutationAsync(() => ToolSetMasterEffects(call.Arguments)),
                    "get_track_midi_notes" => ToolGetTrackMidiNotes(call.Arguments),
                    "list_curated_presets" => ToolListCuratedPresets(call.Arguments),
                    "load_vst_preset" => await ToolLoadVstPresetAsync(call.Arguments),
                    "list_style_libraries" => ToolListStyleLibraries(),
                    "get_style_library" => ToolGetStyleLibrary(call.Arguments),
                    "place_sample_clips" => await ToolPlaceSampleClipsAsync(call.Arguments),
                    "render_midi_track" => await ToolRenderMidiTrackAsync(call.Arguments),
                    "apply_midi_to_template" => await ToolApplyMidiToTemplateAsync(call.Arguments),
                    "expand_abc_to_midi" => ToolExpandAbcToMidi(call.Arguments),
                    _ => throw new InvalidOperationException($"Unbekanntes Tool: {call.Name}")
                };

                return new JsonRpcResponse { Id = request.Id, Result = result };
            }
            catch (Exception ex)
            {
                return new JsonRpcResponse
                {
                    Id = request.Id,
                    Result = new
                    {
                        content = new[] { new { type = "text", text = $"FEHLER: {ex.Message}" } },
                        isError = true
                    }
                };
            }
        }

    }

    public class JsonRpcRequest
    {
        [JsonPropertyName("jsonrpc")]
        public string Jsonrpc { get; set; } = "2.0";
        [JsonPropertyName("method")]
        public string Method { get; set; } = "";
        [JsonPropertyName("params")]
        public object? Params { get; set; }
        [JsonPropertyName("id")]
        public object? Id { get; set; }
    }

    public class JsonRpcResponse
    {
        [JsonPropertyName("jsonrpc")]
        public string Jsonrpc { get; set; } = "2.0";
        [JsonPropertyName("result")]
        public object? Result { get; set; }
        [JsonPropertyName("id")]
        public object? Id { get; set; }
        [JsonPropertyName("error")]
        public JsonRpcError? Error { get; set; }
    }

    public class JsonRpcError
    {
        [JsonPropertyName("code")]
        public int Code { get; set; }
        [JsonPropertyName("message")]
        public string Message { get; set; } = "";
    }

    public class ToolCallRequest
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";
        [JsonPropertyName("arguments")]
        public JsonElement Arguments { get; set; }
    }
}