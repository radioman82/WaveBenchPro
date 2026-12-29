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
        private MultitrackProject? _currentProject;
        private bool _hasPrivateProject;
        private readonly ProjectWorkspace _clipWorkspace = new();
        private readonly Dictionary<string, AudioDocument> _loadedDocuments = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Label, DateTime TimestampUtc, MultitrackProject Snapshot)> _checkpoints = new();

        public McpServer(Stream? protocolOutputStream = null, SampleLibrarySettings? librarySettings = null)
        {
            _librarySettings = librarySettings;
            _protocolOutputStream = protocolOutputStream;
        }

        internal McpServer(IProjectSession? projectSession, Stream? protocolOutputStream = null, SampleLibrarySettings? librarySettings = null)
            : this(protocolOutputStream, librarySettings)
        {
            _projectSession = projectSession;
        }

        public void Dispose()
        {
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();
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
                    instructions = "For music production, load get_music_skill(skill='list') plus the relevant genre and 'arrangement-mixing' guides first, and inspect instruments/effects with list_instruments / get_instrument_details / audition_instrument_presets and list_vst_effects / audition_effect before rendering."
                }
            };
        }

        private JsonRpcResponse HandleToolsList(JsonRpcRequest request)
        {
            return new JsonRpcResponse
            {
                Id = request.Id,
                Result = new
                {
                    tools = new object[]
                    {
                        LibraryToolSchema("get_library_status"),
                        LibraryToolSchema("search_library"),
                        LibraryToolSchema("load_library_sample"),
                        LibraryToolSchema("save_library_sample"),
                        LibraryToolSchema("get_library_kit"),
                        LibraryToolSchema("update_library_metadata"),
                        new {
                            name = "scan_samples",
                            description = "Scans a directory for audio files and returns metadata (duration, detected BPM, bar length, sample rate).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    directory = new { type = "string", description = "Directory path (local or UNC)" },
                                    filter = new { type = "string", description = "Dateifilter, z.B. *.wav (optional, default *.wav)" },
                                    recursive = new { type = "boolean", description = "Unterverzeichnisse einbeziehen", @default = true }
                                },
                                required = new[] { "directory" }
                            }
                        },
                        new {
                            name = "create_project",
                            description = "Creates a new WaveBench multitrack project with BPM and sample rate.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    name = new { type = "string", description = "Projektname" },
                                    bpm = new { type = "number", description = "Tempo in BPM (30-300)", @default = 120 },
                                    sample_rate = new { type = "integer", description = "Samplerate in Hz", @default = 44100 }
                                },
                                required = new[] { "name" }
                            }
                        },
                        new {
                            name = "add_track",
                            description = "Fuegt eine neue Audiospur zum aktuellen Projekt hinzu.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    name = new { type = "string", description = "Track name" },
                                    gain = new { type = "number", description = "Laustaerke-Faktor (1.0 = 0dB)", @default = 1.0 },
                                    pan = new { type = "number", description = "Panorama (-1.0 links bis 1.0 rechts)", @default = 0.0 }
                                },
                                required = new[] { "name" }
                            }
                        },
                        new {
                            name = "add_clip",
                            description = "Places an audio clip bar-aligned onto a track (start_bar is 1-based). Supports automatic BPM sync to avoid gaps.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_id = new { type = "string", description = "ID der Zielspur (Guid aus add_track)" },
                                    audio_path = new { type = "string", description = "Audio file path (local or UNC)" },
                                    start_bar = new { type = "number", description = "Startposition in Takten, 1-basiert (1.0 = Anfang, 5.0 = Takt 5)" },
                                    duration_scale = new { type = "number", description = "Zeitstreckungsfaktor (optional; wird bei auto_bpm_sync automatisch berechnet)" },
                                    auto_bpm_sync = new { type = "boolean", description = "Automatically time-stretch sample to match project BPM (default: true)", @default = true }
                                },
                                required = new[] { "track_id", "audio_path", "start_bar" }
                            }
                        },
                        new {
                            name = "set_track_effects",
                            description = "Configures a track's native effect chain (Gain, Equalizer, Compressor, HighPass, LowPass, Limiter).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_id = new { type = "string", description = "Track ID" },
                                    effects = new {
                                        type = "array",
                                        items = new {
                                            type = "object",
                                            properties = new {
                                                kind = new { type = "string", @enum = new[] { "Gain", "Equalizer", "Compressor", "HighPass", "LowPass", "Limiter" } },
                                                enabled = new { type = "boolean", @default = true },
                                                settings = new {
                                                    type = "object",
                                                    properties = new {
                                                        gain_db = new { type = "number", description = "Gain in dB" },
                                                        frequency = new { type = "number", description = "EQ-Frequenz in Hz" },
                                                        q = new { type = "number", description = "EQ-Guete Q" },
                                                        threshold_db = new { type = "number", description = "Kompressor/Limiter-Schwelle in dB" },
                                                        ratio = new { type = "number", description = "Kompressor-Verhaeltnis" },
                                                        attack_ms = new { type = "number", description = "Attack in ms" },
                                                        release_ms = new { type = "number", description = "Release in ms" },
                                                        makeup_db = new { type = "number", description = "Makeup-Gain in dB" }
                                                    }
                                                }
                                             },
                                             required = new[] { "kind" }
                                        }
                                    }
                                },
                                required = new[] { "track_id", "effects" }
                            }
                        },
                        new {
                            name = "save_project",
                            description = "Saves the active project as a .wbproj file (compatible with WaveBench Pro GUI).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    file_path = new { type = "string", description = "Zielpfad (.wbproj)" },
                                    portable = new { type = "boolean", description = "Audio-Assets in das Projektverzeichnis einbetten", @default = false }
                                },
                                required = new[] { "file_path" }
                            }
                        },
                        new {
                            name = "render_mixdown",
                            description = "Renders the active project offline to a WAV file (32-bit float stereo).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    output_path = new { type = "string", description = "Zielpfad (z.B. C:/mixdown.wav)" }
                                },
                                required = new[] { "output_path" }
                            }
                        },
                        new {
                            name = "play_project",
                            description = "Starts or stops playback of the active project in the WaveBench Pro GUI.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    action = new { type = "string", @enum = new[] { "play", "stop" }, @default = "play", description = "Action (play or stop)" }
                                }
                            }
                        },
                        new {
                            name = "get_project_summary",
                            description = "Liefert eine JSON-Zusammenfassung des aktuellen Projekts (BPM, Tracks, Clips, Effekte).",
                            inputSchema = new { type = "object", properties = new { } }
                        },
                        new {
                            name = "list_instruments",
                            description = "Lists all installed and scanned VST3 instruments from the WaveBench catalog including role hints (e.g. Synth, Keys, Drums/Percussion, Multi).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    filter = new { type = "string", description = "Optional filter for name or vendor" },
                                    role = new { type = "string", description = "Optional role filter (e.g. 'Drums', 'Synth', 'Keys', 'Multi')" }
                                }
                            }
                        },
                        new {
                            name = "get_instrument_details",
                            description = "Inspects a VST3 instrument in detail and returns available programs/presets (including drum kit hints) and controllable parameters.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    instrument_name = new { type = "string", description = "Name or partial name of the VST3 instrument" },
                                    parameter_filter = new { type = "string", description = "Optional filter for parameter names (e.g. 'Cutoff', 'Resonance', 'Drum')" },
                                    max_parameters = new { type = "integer", description = "Maximum number of parameters returned (default: 64)", @default = 64 }
                                },
                                required = Array.Empty<string>()
                            }
                        },
                        new {
                            name = "render_instrument_clip",
                            description = "Renders a musical phrase or custom MIDI notes offline through an installed VST3 instrument into a WAV file and optionally inserts it directly as a new multitrack track.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_id = new { type = "string", description = "Optional existing target track ID (e.g. after load_vst_preset); reuses its instrument and preset state" },
                                    instrument_name = new { type = "string", description = "Name or partial name of the VST3 instrument (optional if track_id already has an instrument)" },
                                    pattern = new {
                                        type = "string",
                                        @enum = new[] { "Bassline", "ChordCMajor", "ChordAMinor", "Arpeggio", "NoteC2", "NoteC3", "NoteC4" },
                                        description = "Predefined musical pattern (e.g. 'Bassline' for 4-bar bass at 120 BPM, 'ChordCMajor' for chord, etc.)"
                                    },
                                    notes = new {
                                        type = "array",
                                        description = "Optional custom MIDI notes for AI compositions",
                                        items = new {
                                            type = "object",
                                            properties = new {
                                                pitch = new { type = "integer", description = "MIDI note (0-127, e.g. 60 for C4, 36 for C2)" },
                                                velocity = new { type = "number", description = "Velocity 0.0 to 1.0 (default: 0.8)", @default = 0.8 },
                                                start_beat = new { type = "number", description = "Startposition in Beats (0.0 = Anfang)" },
                                                duration_beats = new { type = "number", description = "Dauer in Beats (z. B. 1.0 = Viertelnote)", @default = 1.0 }
                                            },
                                            required = new[] { "pitch", "start_beat" }
                                        }
                                    },
                                    bpm = new { type = "number", description = "Tempo in BPM for note timing (default: project BPM or 120)", @default = 120.0 },
                                    track_name = new { type = "string", description = "Name of the new multitrack track (optional)" },
                                    start_bar = new { type = "number", description = "Bar position in multitrack view, 1-based (default: 1.0)", @default = 1.0 },
                                    insert_into_project = new { type = "boolean", description = "Insert directly as a new track/clip into the project (default: true)", @default = true },
                                    output_wav_path = new { type = "string", description = "Optional custom output path for the WAV file" },
                                    program_index = new { type = "integer", description = "Optional 0-based VST3 program/preset index (if supported by the plugin)" },
                                    program_name = new { type = "string", description = "Optional program/preset name (substring search in ProgramLists)" },
                                    preset_path = new { type = "string", description = "Optional path to a .vstpreset file" },
                                    parameters = new {
                                        type = "array",
                                        description = "Optionale Parameter-Werte (0.0 bis 1.0) vor dem Rendern",
                                        items = new {
                                            type = "object",
                                            properties = new {
                                                id = new { type = "integer", description = "Parameter-ID" },
                                                name = new { type = "string", description = "Parameter-Titel (Teilstring)" },
                                                value = new { type = "number", description = "Normierter Wert (0.0 bis 1.0)" }
                                            },
                                            required = new[] { "value" }
                                        }
                                    }
                                },
                                required = Array.Empty<string>()
                            }
                        },
                        new {
                            name = "open_project",
                            description = "Loads a saved .wbproj multitrack project including source validation and VSTi/effect references.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    path = new { type = "string", description = "Path to the .wbproj file" }
                                },
                                required = new[] { "path" }
                            }
                        },
                        new {
                            name = "update_track",
                            description = "Updates track properties (name, gain/gain_db, pan, mute, solo) with an automatic undo checkpoint.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_index = new { type = "integer", description = "0-based track index" },
                                    name = new { type = "string", description = "Neuer Spurname" },
                                    gain = new { type = "number", description = "Linearer Gain (0.0 bis 4.0)" },
                                    gain_db = new { type = "number", description = "Gain in dB (alternativ zu gain)" },
                                    pan = new { type = "number", description = "Panorama (-1.0 links bis 1.0 rechts)" },
                                    muted = new { type = "boolean", description = "Mute track" },
                                    solo = new { type = "boolean", description = "Solo track" }
                                },
                                required = new[] { "track_index" }
                            }
                        },
                        new {
                            name = "edit_clip",
                            description = "Shared GUI/AI clip operation: move, trim, split, delete, duplicate, replace, parameters, crossfade, or stretch. trim edits source boundaries; stretch changes tempo.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_index = new { type = "integer", description = "0-based track index" },
                                    clip_index = new { type = "integer", description = "0-based clip index (default: 0)", @default = 0 },
                                    clip_id = new { type = "string", description = "Optional: Clip-GUID (hat Vorrang vor clip_index)" },
                                    action = new { type = "string", @enum = new[] { "move", "trim", "stretch", "split", "delete", "duplicate", "replace", "parameters", "crossfade" } },
                                    start_bar = new { type = "number", description = "New bar position (1-based) for move/duplicate" },
                                    duration_scale = new { type = "number", description = "Duration scale (>0) for stretch; not edge trim" },
                                    start_frame = new { type = "integer", description = "Sample-exact project position for move/duplicate" },
                                    split_frame = new { type = "integer", description = "Sample-exact project position for split" },
                                    gain_db = new { type = "number" },
                                    fade_in_ms = new { type = "number" },
                                    fade_out_ms = new { type = "number" },
                                    source_offset_frames = new { type = "integer", description = "Non-destructive source start offset for trim" },
                                    source_length_frames = new { type = "integer", description = "Source length for trim; hidden material is retained" },
                                    split_bar = new { type = "number", description = "Bar position (1-based) for split" },
                                    audio_path = new { type = "string", description = "Path to the new audio file for replace" }
                                },
                                required = new[] { "track_index", "action" }
                            }
                        },
                        new {
                            name = "checkpoint_project",
                            description = "Manages in-memory checkpoints for undo/rollback in the current project.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    action = new { type = "string", @enum = new[] { "save", "undo", "redo", "list" } },
                                    label = new { type = "string", description = "Optional label for save" }
                                },
                                required = new[] { "action" }
                            }
                        },
                        new {
                            name = "analyze_audio",
                            description = "Technische Audio-Analyse (Peak, RMS, Clipping, Stereobild, Spektrum, Signal-BPM & Tonart mit Konfidenz).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    target = new { type = "string", @enum = new[] { "mixdown", "track", "file" }, @default = "mixdown" },
                                    track_index = new { type = "integer", description = "Track index for target='track'" },
                                    path = new { type = "string", description = "File path for target='file'" }
                                }
                            }
                        },
                        new {
                            name = "import_midi",
                            description = "Reads a Standard MIDI File (.mid) and optionally renders it directly through a VST3 instrument onto a track.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    path = new { type = "string", description = "Path to the .mid file" },
                                    instrument_name = new { type = "string", description = "Optional VST3 instrument for direct rendering" },
                                    track_name = new { type = "string", description = "Optional track name" },
                                    start_bar = new { type = "number", description = "Start-Takt (1-basiert)", @default = 1.0 }
                                },
                                required = new[] { "path" }
                            }
                        },
                        new {
                            name = "export_midi",
                            description = "Exports notes or an instrument track's MIDI data as a Standard MIDI File (.mid).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    path = new { type = "string", description = "Zielpfad (.mid)" },
                                    track_index = new { type = "integer", description = "Optional track index with stored MIDI data" },
                                    bpm = new { type = "number", description = "Tempo in BPM", @default = 120.0 }
                                },
                                required = new[] { "path" }
                            }
                        },
                        new {
                            name = "smart_edit_audio",
                            description = "Smarte Editor-Operationen auf Audiodateien: detect_silence, detect_transients, auto_slice, crossfade_loop, normalize, analyze_loop, extract_loops, validate_loop.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    path = new { type = "string", description = "Eingabe-Audiodatei" },
                                    operation = new { type = "string", @enum = new[] { "detect_silence", "detect_transients", "auto_slice", "crossfade_loop", "normalize", "analyze_loop", "extract_loops", "validate_loop" } },
                                    output_path = new { type = "string", description = "Target file for crossfade_loop/normalize or target folder for auto_slice/extract_loops" },
                                    threshold_db = new { type = "number", @default = -45.0 },
                                    sensitivity = new { type = "number", @default = 0.35 },
                                    crossfade_ms = new { type = "number", @default = 25.0 },
                                    target_peak_db = new { type = "number", @default = -1.0 },
                                    bars = new { type = "integer", description = "Bar count for extract_loops/validate_loop (1, 2, 4, 8, 16)", @default = 4 },
                                    bpm = new { type = "number", description = "Manuelles Tempo in BPM (optional)" },
                                    downbeat_frame = new { type = "integer", description = "Manueller Downbeat-Frame (optional)" },
                                    target_bpm = new { type = "number", description = "Target BPM for optional pitch-preserving time stretch" },
                                    beats_per_bar = new { type = "integer", @default = 4 }
                                },
                                required = new[] { "path", "operation" }
                            }
                        },
                        new {
                            name = "sample_factory_batch",
                            description = "Sample Factory: plans (dry-run), generates (WAV + manifest), inventories presets, or filters sample libraries.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    action = new { type = "string", @enum = new[] { "plan", "execute", "filter", "inventory" } },
                                    output_directory = new { type = "string", description = "Target or library directory (optional for inventory)" },
                                    use_library = new { type = "boolean", description = "Explizite Uebernahme in konfigurierte Speicherziele; rendert zuerst lokal", @default = false },
                                    overwrite = new { type = "boolean", @default = false },
                                    force_reprobe = new { type = "boolean", @default = false },
                                    style = new { type = "string" },
                                    role = new { type = "string" },
                                    bucket = new { type = "string" },
                                    register = new { type = "string" },
                                    bars = new { type = "integer" },
                                    text = new { type = "string" },
                                    limit = new { type = "integer" },
                                    random_seed = new { type = "integer" },
                                    min_bpm = new { type = "number" },
                                    max_bpm = new { type = "number" },
                                    key = new { type = "string" },
                                    validated_only = new { type = "boolean", @default = false },
                                    jobs = new {
                                        type = "array",
                                        items = new {
                                            type = "object",
                                            properties = new {
                                                id = new { type = "string" },
                                                instrument_name = new { type = "string" },
                                                output_file_name = new { type = "string" },
                                                role = new { type = "string" },
                                                style = new { type = "string" },
                                                bpm = new { type = "number" },
                                                key = new { type = "string" },
                                                pattern = new { type = "string" },
                                                preset_index = new { type = "integer" },
                                                preset_path = new { type = "string" },
                                                program_name = new { type = "string" },
                                                bucket = new { type = "string" },
                                                register = new { type = "string" },
                                                bars = new { type = "integer" }
                                            },
                                            required = new[] { "instrument_name", "output_file_name" }
                                        }
                                    }
                                },
                                required = new[] { "action" }
                            }
                        },
                        new {
                            name = "search_samples",
                            description = "Searches a Sample Factory library (sample_manifest.json) by bucket, key, BPM, register, bars, and text.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    directory = new { type = "string", description = "Path to sample folder containing sample_manifest.json" },
                                    bucket = new { type = "string", description = "Eimer: Bass, Pad, Keys, Lead, Pluck, Drums" },
                                    role = new { type = "string" },
                                    style = new { type = "string" },
                                    key = new { type = "string" },
                                    register = new { type = "string" },
                                    bars = new { type = "integer" },
                                    min_bpm = new { type = "number" },
                                    max_bpm = new { type = "number" },
                                    text = new { type = "string" },
                                    validated_only = new { type = "boolean", @default = false },
                                    limit = new { type = "integer", @default = 25 },
                                    random_seed = new { type = "integer" }
                                },
                                required = new[] { "directory" }
                            }
                        },
                        new {
                            name = "get_music_skill",
                            description = "Selectively loads external genre knowledge-base skills (Markdown from skills/music/) or lists available skills.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    skill = new { type = "string", description = "Skill name (e.g. 'italo-disco') or 'list'", @default = "list" }
                                }
                            }
                        },
                        new {
                            name = "evaluate_mix_quality",
                            description = "Creates a technical quality evaluation report (P4) for mixdown, track, or file.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    target = new { type = "string", @enum = new[] { "mixdown", "track", "file" }, @default = "mixdown" },
                                    genre = new { type = "string", @default = "Italo-Disco" },
                                    iteration = new { type = "integer", @default = 1 },
                                    track_index = new { type = "integer" },
                                    path = new { type = "string" }
                                }
                            }
                        },
                        new {
                            name = "audition_instrument_presets",
                            description = "Auditions programs/presets (ProgramChange and discovered .vstpreset files) of a VST3 instrument offline with short test notes and classifies its sonic role (Bass, Lead/Brass, Pad, Pluck, Drums, Silent). Also detects whether the plugin honors ProgramChange.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    instrument_name = new { type = "string", description = "Name or partial name of the VST3 instrument" },
                                    start_index = new { type = "integer", @default = 0 },
                                    max_programs = new { type = "integer", @default = 16 },
                                    include_vstpresets = new { type = "boolean", @default = true }
                                },
                                required = Array.Empty<string>()
                            }
                        },
                        new {
                            name = "list_vst_effects",
                            description = "Lists all scanned VST3 effects including category/role hints (Reverb, Delay, EQ, Dynamics, Modulation, Distortion) and discovered .vstpreset files.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    filter = new { type = "string", description = "Optional filter for name or vendor" },
                                    category = new { type = "string", description = "Optional role/category filter (e.g. Reverb, Dynamics, EQ)" },
                                    scan = new { type = "boolean", description = "Optional: VST3-Ordner neu scannen", @default = false }
                                }
                            }
                        },
                        new {
                            name = "audition_effect",
                            description = "Runs a short dry probe signal through a VST3 effect (optionally with .vstpreset) and classifies its audible impact (reverb/delay tail, compression, EQ shift, stereo width, saturation).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    effect_name = new { type = "string", description = "Name or partial name of the VST3 effect" },
                                    preset_path = new { type = "string", description = "Optional path to a .vstpreset file" }
                                },
                                required = new[] { "effect_name" }
                            }
                        },
                        new {
                            name = "set_master_effects",
                            description = "Sets or updates the master bus effect chain (native and/or VST3 effects) including optional chain bypass.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    effects = new {
                                        type = "array",
                                        description = "List of effect slots (kind/settings or vst_effect, enabled)",
                                        items = new { type = "object" }
                                    },
                                    bypass_chain = new { type = "boolean", description = "Optional global chain bypass (preserves individual enabled flags)" }
                                }
                            }
                        },
                        new {
                            name = "get_track_midi_notes",
                            description = "Reads a track's MIDI notes bar-by-bar including syllable count, stress markers, and matching Schlager chord candidates (C, Dm, Em, F, G, Am).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track = new { type = "string", description = "Track name (e.g. 'Lead' or 'Refrain_Melodie') or track ID" },
                                    start_bar = new { type = "integer", description = "Optional: Start-Takt (1-basiert)" },
                                    end_bar = new { type = "integer", description = "Optional: End-Takt (inklusive)" },
                                    quantize_beats = new { type = "number", @default = 0.25, description = "Optional quantization grid in beats (0.25 = 16th) to tighten timing" }
                                },
                                required = new[] { "track" }
                            }
                        },
                        new {
                            name = "list_curated_presets",
                            description = "Listet kuratierte Schlager-Presets aus preset_catalog.json (optional gefiltert nach Kategorie: drums, bass, pad, keys, lead, pluck).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    category = new { type = "string", description = "Optionale Kategorie: drums, bass, pad, keys, lead, pluck" }
                                }
                            }
                        },
                        new {
                            name = "load_vst_preset",
                            description = "Laedt ein kuratiertes Preset aus preset_catalog.json samt zugehoerigem VST3-Instrument auf eine Projektspur (inkl. Warmup-Bloecken).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_id = new { type = "string", description = "Target track ID (GUID) or track name" },
                                    preset_id = new { type = "string", description = "Preset-ID aus list_curated_presets" }
                                },
                                required = new[] { "track_id", "preset_id" }
                            }
                        },
                        new {
                            name = "list_style_libraries",
                            description = "Lists all SampleFactory style blueprints (e.g. schlager_80er, italo_disco, eurodance, techno) including readiness status and ready/missing slots.",
                            inputSchema = new { type = "object", properties = new { } }
                        },
                        new {
                            name = "get_style_library",
                            description = "Reads the style manifest, linked preset_index.json files from SamplePool, mix_profile, drums (default kit), and drum_kits (all built multi-kits including shaping metadata).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    style_id = new { type = "string", description = "Stil-ID (z. B. 'schlager_80er')" }
                                },
                                required = new[] { "style_id" }
                            }
                        },
                        new {
                            name = "place_sample_clips",
                            description = "Creates an audio track named track_name (or reuses an existing one) and places sample clips beat-accurately with duration, gain (dB), and fade-out.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_name = new { type = "string", description = "Spurname (z. B. 'Pad', 'Strings', 'Brass', 'Bass')" },
                                    clips = new {
                                        type = "array",
                                        description = "Liste der Clips: [{ wav_path, start_beat, duration_beats?, gain_db?, fade_out_ms? }]",
                                        items = new {
                                            type = "object",
                                            properties = new {
                                                wav_path = new { type = "string", description = "Absolute path to the WAV file" },
                                                start_beat = new { type = "number", description = "Start position in beats (0-based)" },
                                                duration_beats = new { type = "number", description = "Optional clip length in beats" },
                                                gain_db = new { type = "number", description = "Optional gain in dB (-60 to 24)" },
                                                fade_out_ms = new { type = "number", description = "Optional fade-out in ms" }
                                            },
                                            required = new[] { "wav_path", "start_beat" }
                                        }
                                    }
                                },
                                required = new[] { "track_name", "clips" }
                            }
                        },
                        new {
                            name = "render_midi_track",
                            description = "Renders a musical role (bass, pad, strings, brass, piano_organ, epiano_bell, lead) on demand as a continuous MIDI track inside an isolated child process (reset=False, buffer=512) with style mix DSP (HPF, sidechain, delay, reverb).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    style_id = new { type = "string", description = "Stil-ID (z. B. 'eurodance', 'schlager_80er')" },
                                    role = new { type = "string", description = "Rolle aus get_style_library (z. B. 'bass', 'pad', 'piano_organ', 'lead')" },
                                    track_name = new { type = "string", description = "Ziel-Spurname (z. B. 'Bass')" },
                                    total_beats = new { type = "number", description = "Gesamtlaenge in Beats (z. B. 128.0 fuer 32 Takte)" },
                                    loop_exact = new { type = "boolean", description = "Exakt auf total_beats schneiden (Default true)" },
                                    tail_sec = new { type = "number", description = "Optional tail length in seconds when loop_exact=false" },
                                    gain_db = new { type = "number", description = "Optional gain in dB (overrides mix_profile)" },
                                    clear_existing = new { type = "boolean", description = "Replace existing clips on the track (default: true)" },
                                    notes = new {
                                        type = "array",
                                        description = "Liste der MIDI-Noten",
                                        items = new {
                                            type = "object",
                                            properties = new {
                                                pitch = new { type = "integer" },
                                                start_beat = new { type = "number" },
                                                duration_beats = new { type = "number" },
                                                velocity = new { type = "integer" }
                                            },
                                            required = new[] { "pitch", "start_beat", "duration_beats" }
                                        }
                                    },
                                    cc_events = new {
                                        type = "array",
                                        description = "Optionale MIDI-CC-Automation (z. B. CC 74 Filter Cutoff)",
                                        items = new {
                                            type = "object",
                                            properties = new {
                                                cc = new { type = "integer" },
                                                beat = new { type = "number" },
                                                value = new { type = "integer" }
                                            },
                                            required = new[] { "cc", "beat", "value" }
                                        }
                                    }
                                },
                                required = new[] { "style_id", "role", "track_name", "total_beats", "notes" }
                            }
                        }
                    }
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

        private object ToolScanSamples(JsonElement args)
        {
            var dir = args.GetProperty("directory").GetString() ?? throw new ArgumentException("directory fehlt");
            var filter = args.TryGetProperty("filter", out var f) ? f.GetString() ?? "*.wav" : "*.wav";
            var recursive = !args.TryGetProperty("recursive", out var r) || r.GetBoolean();

            if (!Directory.Exists(dir)) throw new DirectoryNotFoundException($"Verzeichnis nicht gefunden: {dir}");

            var files = Directory.EnumerateFiles(dir, filter, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly);
            var result = new List<object>();

            double refBpm = _currentProject?.Bpm ?? 120.0;

            foreach (var file in files)
            {
                try
                {
                    using var doc = AudioDocument.Load(file);
                    var fileName = Path.GetFileName(file);
                    var bpmMatch = System.Text.RegularExpressions.Regex.Match(fileName, @"(\d{2,3})\s*bpm", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    double? detectedBpm = bpmMatch.Success && double.TryParse(bpmMatch.Groups[1].Value, out var bVal) ? bVal : null;

                    double activeBpm = detectedBpm ?? refBpm;
                    double secPerBar = 240.0 / activeBpm;
                    double bars = Math.Round(doc.Duration.TotalSeconds / secPerBar, 2);

                    result.Add(new
                    {
                        name = fileName,
                        path = Path.GetFullPath(file),
                        duration_seconds = Math.Round(doc.Duration.TotalSeconds, 3),
                        detected_bpm = detectedBpm,
                        length_bars = bars,
                        sample_rate = doc.SampleRate,
                        channels = doc.Channels
                    });
                }
                catch (Exception ex) { AppDialog.TraceCatch(ex, "McpServer.ScanSamples.SkipInvalidFile"); }
            }

            return McpContent(JsonSerializer.Serialize(new { count = result.Count, current_project_bpm = _currentProject?.Bpm, files = result }, _jsonOptions));
        }

        private object ToolCreateProject(JsonElement args)
        {
            var name = args.GetProperty("name").GetString() ?? "Unbenannt";
            var bpm = args.TryGetProperty("bpm", out var b) ? b.GetDouble() : 120.0;
            var sampleRate = args.TryGetProperty("sample_rate", out var s) ? s.GetInt32() : 44100;

            _currentProject = MultitrackProject.Restore(sampleRate, bpm, name);
            _hasPrivateProject = true;
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();

            return McpContent($"Projekt '{name}' erstellt (BPM: {bpm}, SampleRate: {sampleRate}, ID: {_currentProject.Id})");
        }

        private async Task<object> SharedProjectMutationAsync(Func<object> mutation)
        {
            if (_projectSession is null || _hasPrivateProject)
                return mutation();
            return await _projectSession.InvokeOnSessionAsync(async () =>
            {
                if (!await _projectSession.PrepareSharedEditAsync())
                    throw new InvalidOperationException("Project is not ready for editing yet.");
                _currentProject = _projectSession.CurrentProject;
                var result = mutation();
                _projectSession.RefreshSharedEdit(Array.Empty<AudioDocument>());
                return result;
            });
        }

        private ProjectWorkspace MutationWorkspace()
        {
            EnsureProject();
            var workspace = _projectSession != null && !_hasPrivateProject
                ? _projectSession.SharedWorkspace : _clipWorkspace;
            if (!ReferenceEquals(workspace.Project, _currentProject)) workspace.SetProject(_currentProject!);
            return workspace;
        }

        private object ToolAddTrack(JsonElement args)
        {
            EnsureProject();

            var name = args.GetProperty("name").GetString() ?? "Spur";
            var gain = args.TryGetProperty("gain", out var g) ? g.GetDouble() : 1.0;
            var pan = args.TryGetProperty("pan", out var p) ? p.GetDouble() : 0.0;

            var workspace = MutationWorkspace();
            workspace.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload(name, gain, pan)));
            var track = workspace.Project.Tracks[^1];

            return McpContent(new { track_id = track.Id.ToString(), name = track.Name });
        }

        private async Task<object> ToolAddClip(JsonElement args)
        {
            EnsureProject();

            var trackIdStr = args.GetProperty("track_id").GetString() ?? throw new ArgumentException("track_id fehlt");
            var audioPath = args.GetProperty("audio_path").GetString() ?? throw new ArgumentException("audio_path fehlt");
            audioPath = await new SampleLibrary(_librarySettings ?? AppSettings.Load().SampleLibrary ?? new()).PreparePathAsync(audioPath);
            var startBar = args.GetProperty("start_bar").GetDouble();
            var durationScaleProvided = args.TryGetProperty("duration_scale", out var ds);
            var durationScale = durationScaleProvided ? ds.GetDouble() : 1.0;
            var autoBpmSync = !args.TryGetProperty("auto_bpm_sync", out var abs) || abs.GetBoolean();

            var trackGuid = Guid.Parse(trackIdStr);
            if (!_currentProject!.Tracks.Any(t => t.Id == trackGuid))
                throw new KeyNotFoundException($"Spur mit ID {trackIdStr} nicht gefunden.");

            if (!File.Exists(audioPath)) throw new FileNotFoundException($"Audiodatei nicht gefunden: {audioPath}", audioPath);

            if (!_loadedDocuments.TryGetValue(audioPath, out var doc))
            {
                doc = await Task.Run(() => AudioDocument.Load(audioPath));
                _loadedDocuments[audioPath] = doc;
            }

            return await SharedProjectMutationAsync(() =>
            {
                var workspace = MutationWorkspace();
                var track = workspace.Project.Tracks.FirstOrDefault(t => t.Id == trackGuid)
                    ?? throw new KeyNotFoundException($"Spur mit ID {trackIdStr} nicht gefunden.");
                var fileName = Path.GetFileName(audioPath);
                var bpmMatch = System.Text.RegularExpressions.Regex.Match(fileName, @"(\d{2,3})\s*bpm", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                double? sampleBpm = bpmMatch.Success && double.TryParse(bpmMatch.Groups[1].Value, out var sVal) ? sVal : null;

                // Auto-stretch: Wenn autoBpmSync aktiv ist und duration_scale nicht manuell übergeben wurde:
                if (autoBpmSync && !durationScaleProvided && sampleBpm.HasValue && _currentProject.Bpm > 0)
                {
                    durationScale = sampleBpm.Value / _currentProject.Bpm;
                }

                // start_bar is 1-based; convert directly to frames (4/4) to preserve sub-bar accuracy.
                double beat = (startBar - 1.0) * 4.0;
                long startFrame = (long)Math.Round(Math.Max(0.0, beat) * workspace.Project.FramesPerBeat);
                workspace.ExecuteProject(new("place_clip", track.Id,
                    Payload: new ProjectWorkspace.PlaceClipPayload(doc, startFrame, DurationScale: durationScale)));

                var clip = track.Clips.Last();

                if (ReferenceEquals(workspace, _projectSession?.SharedWorkspace))
                    _projectSession!.AddDocument(doc);

                double effectiveSeconds = doc.Duration.TotalSeconds * durationScale;
                double secondsPerBar = 240.0 / _currentProject.Bpm;
                double clipBars = effectiveSeconds / secondsPerBar;
                double endBar = Math.Round(startBar + clipBars, 2);
                double nextSeamlessBar = Math.Round(startBar + Math.Round(clipBars), 2);

                return McpContent(new
                {
                    clip_id = clip.Id.ToString(),
                    track_id = track.Id.ToString(),
                    file = fileName,
                    start_bar = startBar,
                    start_frame = clip.StartFrame,
                    duration_bars = Math.Round(clipBars, 2),
                    end_bar = endBar,
                    next_bar_for_loop = nextSeamlessBar,
                    duration_scale = Math.Round(durationScale, 4),
                    synced_from_bpm = sampleBpm,
                    target_bpm = _currentProject.Bpm,
                    note = $"Clip spans bar {startBar} to {endBar}. Place the next clip at bar {nextSeamlessBar} for seamless playback."
                });
            });
        }

        private object ToolSetTrackEffects(JsonElement args)
        {
            EnsureProject();

            var trackIdStr = args.GetProperty("track_id").GetString() ?? throw new ArgumentException("track_id fehlt");
            var effectsJson = args.GetProperty("effects");

            var trackGuid = Guid.Parse(trackIdStr);
            var track = _currentProject!.Tracks.FirstOrDefault(t => t.Id == trackGuid)
                ?? throw new KeyNotFoundException($"Spur {trackIdStr} nicht gefunden.");

            var slots = ParseEffectSlots(effectsJson);
            bool? bypass = args.TryGetProperty("bypass_chain", out var bc) && bc.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? bc.GetBoolean() : null;
            MutationWorkspace().ExecuteProject(new("set_track_effects", track.Id,
                Payload: new ProjectWorkspace.SetTrackEffectsPayload(slots, bypass)));

            return McpContent(new { track_id = track.Id.ToString(), effect_count = slots.Count, bypass_chain = track.EffectsBypassed });
        }

        private object ToolSetMasterEffects(JsonElement args)
        {
            EnsureProject();
            var slots = args.TryGetProperty("effects", out var effectsJson) && effectsJson.ValueKind == JsonValueKind.Array
                ? ParseEffectSlots(effectsJson) : _currentProject!.MasterEffects.ToList();
            var bypass = args.TryGetProperty("bypass_chain", out var bc) && bc.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? bc.GetBoolean() : _currentProject!.MasterEffectsBypassed;
            MutationWorkspace().ExecuteProject(new("set_master_effects",
                Payload: new ProjectWorkspace.SetMasterEffectsPayload(slots, bypass)));

            return McpContent(new
            {
                master_effect_count = _currentProject!.MasterEffects.Length,
                bypass_chain = _currentProject.MasterEffectsBypassed
            });
        }

        private static List<TrackEffectSlot> ParseEffectSlots(JsonElement effectsJson)
        {
            var slots = new List<TrackEffectSlot>();
            foreach (var eff in effectsJson.EnumerateArray())
            {
                var enabled = !eff.TryGetProperty("enabled", out var en) || en.GetBoolean();
                var vstName = eff.TryGetProperty("vst_effect", out var ve) ? ve.GetString() : null;
                if (!string.IsNullOrWhiteSpace(vstName))
                {
                    var fxCatalog = LoadOrScanEffects();
                    var vstDesc = fxCatalog.FirstOrDefault(i =>
                        i.Name.Contains(vstName, StringComparison.OrdinalIgnoreCase) ||
                        i.DisplayName.Contains(vstName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new FileNotFoundException($"Kein VST3-Effekt gefunden, der zu '{vstName}' passt.");
                    slots.Add(new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings(), enabled, vstDesc));
                    continue;
                }

                var kindStr = eff.TryGetProperty("kind", out var kEl) ? kEl.GetString() ?? "Gain" : "Gain";
                var kind = Enum.Parse<NativeEffectKind>(kindStr, ignoreCase: true);

                var settings = new EffectSettings();
                if (eff.TryGetProperty("settings", out var s))
                {
                    settings = new EffectSettings
                    {
                        GainDb = s.TryGetProperty("gain_db", out var g) ? g.GetDouble() : settings.GainDb,
                        Frequency = s.TryGetProperty("frequency", out var fq) ? fq.GetDouble() : settings.Frequency,
                        Q = s.TryGetProperty("q", out var q) ? q.GetDouble() : settings.Q,
                        ThresholdDb = s.TryGetProperty("threshold_db", out var t) ? t.GetDouble() : settings.ThresholdDb,
                        Ratio = s.TryGetProperty("ratio", out var ra) ? ra.GetDouble() : settings.Ratio,
                        AttackMs = s.TryGetProperty("attack_ms", out var a) ? a.GetDouble() : settings.AttackMs,
                        ReleaseMs = s.TryGetProperty("release_ms", out var rel) ? rel.GetDouble() : settings.ReleaseMs,
                        MakeupDb = s.TryGetProperty("makeup_db", out var m) ? m.GetDouble() : settings.MakeupDb
                    };
                }

                slots.Add(new TrackEffectSlot(Guid.NewGuid(), kind, settings, enabled));
            }
            return slots;
        }

        private async Task<object> ToolSaveProject(JsonElement args)
        {
            EnsureProject();

            var path = args.GetProperty("file_path").GetString() ?? throw new ArgumentException("file_path fehlt");
            var portable = args.TryGetProperty("portable", out var p) && p.GetBoolean();

            var mode = portable ? ProjectSaveMode.Portable : ProjectSaveMode.Reference;
            if (_projectSession != null && !_hasPrivateProject)
            {
                await _projectSession.InvokeOnSessionAsync(async () =>
                {
                    if (!await _projectSession.PrepareSharedEditAsync())
                        throw new InvalidOperationException("Project is not ready for saving yet.");
                    await _projectSession.SharedWorkspace.SaveAsync(path, mode, CancellationToken.None);
                    _currentProject = _projectSession.CurrentProject;
                    _projectSession.RefreshSharedEdit(Array.Empty<AudioDocument>());
                    return true;
                });
            }
            else
                await MutationWorkspace().SaveAsync(path, mode, CancellationToken.None);

            return McpContent(new { file_path = Path.GetFullPath(path), portable = portable });
        }

        private async Task<object> ToolRenderMixdown(JsonElement args)
        {
            EnsureProject();
            var mediaIssues = ProjectStorage.ValidateProjectMedia(_currentProject!);
            if (mediaIssues.Count > 0)
            {
                var details = string.Join("; ", mediaIssues.Take(5).Select(i => $"Spur '{i.TrackName}' Clip {i.ClipIndex} ({i.ClipName}): {i.Reason}"));
                throw new InvalidOperationException($"Export wegen Medienfehlern gestoppt: {details}");
            }

            var outputPath = args.GetProperty("output_path").GetString() ?? throw new ArgumentException("output_path fehlt");
            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var startTime = DateTime.UtcNow;

            var sampleRate = _currentProject!.SampleRate;
            var snapshot = _currentProject.Snapshot();
            var audioSeconds = snapshot.Tracks.Count == 0
                ? 0.0
                : snapshot.Tracks.Max(t => t.Clips.Count == 0 ? 0.0 : t.Clips.Max(c => (c.StartFrame + c.SourceFrameCount * c.DurationScale * sampleRate / c.Source.SampleRate) / (double)sampleRate));

            await Task.Run(() => BlockMixdownRenderer.WriteWave(snapshot, outputPath, CancellationToken.None));

            // Optional invisible style mastering pass (LUFS target + -1.0 dBFS ceiling limiter).
            double? targetLufs = args.TryGetProperty("target_lufs", out var tl) && tl.ValueKind == JsonValueKind.Number
                ? tl.GetDouble()
                : _activeStyleMixProfile?.TargetLufs;
            double ceilingDb = args.TryGetProperty("limiter_ceiling_db", out var lc) && lc.ValueKind == JsonValueKind.Number
                ? lc.GetDouble()
                : _activeStyleMixProfile?.LimiterCeilingDb ?? -1.0;

            double? lufsBefore = null, lufsAfter = null, peakAfterDb = null;
            if (targetLufs.HasValue)
            {
                await Task.Run(() =>
                {
                    using var mixDoc = AudioDocument.Load(outputPath);
                    var samples = (float[])mixDoc.Samples.Clone();
                    var (b, a, p) = StyleMixDsp.MasterToLufs(samples, mixDoc.SampleRate, targetLufs.Value, ceilingDb);
                    lufsBefore = b;
                    lufsAfter = a;
                    peakAfterDb = p;
                    var tmp = Path.Combine(Path.GetTempPath(), $"wb_master_{Guid.NewGuid():N}.tmp.wav");
                    try
                    {
                        using var outDoc = AudioDocument.FromSamples(samples, mixDoc.Channels, mixDoc.SampleRate, Path.GetFileName(outputPath));
                        outDoc.SaveAsWave(tmp);
                        File.Move(tmp, outputPath, overwrite: true);
                    }
                    finally
                    {
                        if (File.Exists(tmp)) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                });
            }

            var renderSeconds = (DateTime.UtcNow - startTime).TotalSeconds;
            var fileSize = new FileInfo(outputPath).Length;

            return McpContent(new
            {
                file_path = Path.GetFullPath(outputPath),
                duration_seconds = Math.Round(audioSeconds, 3),
                render_seconds = Math.Round(renderSeconds, 3),
                file_size_bytes = fileSize,
                sample_rate = sampleRate,
                format = "WAV 32-bit float stereo",
                lufs_before = lufsBefore,
                lufs_after = lufsAfter,
                peak_dbfs_after = peakAfterDb
            });
        }

        private object ToolPlayProject(JsonElement args)
        {
            EnsureProject();
            var action = args.TryGetProperty("action", out var a) ? a.GetString() ?? "play" : "play";
            if (_projectSession != null)
            {
                if (action.Equals("stop", StringComparison.OrdinalIgnoreCase))
                    _projectSession.Stop();
                else
                    _projectSession.Play();
                return McpContent($"Playback '{action}' ausgefuehrt.");
            }
            return McpContent("Playback nur im GUI-Vordergrund-Modus verfuegbar.");
        }

        private async Task<object> ToolGetProjectSummaryAsync()
        {
            if (_projectSession is null || _hasPrivateProject) return ToolGetProjectSummary();
            return await _projectSession.InvokeOnSessionAsync(() =>
            {
                _currentProject = _projectSession.CurrentProject;
                return ToolGetProjectSummary();
            });
        }

        private object ToolGetProjectSummary()
        {
            if (_currentProject == null)
                return McpContent(new { message = "Kein aktives Projekt." });

            var p = _currentProject;
            var summary = new
            {
                project_id = p.Id.ToString(),
                name = p.Name,
                bpm = p.Bpm,
                sample_rate = p.SampleRate,
                timeline_frames = p.TimelineFrames,
                duration_seconds = Math.Round(p.TimelineFrames / (double)p.SampleRate, 3),
                track_count = p.Tracks.Count,
                tracks = p.Tracks.Select(t => new
                {
                    id = t.Id.ToString(),
                    name = t.Name,
                    gain = t.Gain,
                    pan = t.Pan,
                    muted = t.Muted,
                    solo = t.Solo,
                    clip_count = t.Clips.Count,
                    effects = t.Effects.Select(e => new { kind = e.Kind.ToString(), enabled = e.Enabled }),
                    clips = t.Clips.Select(c => new
                    {
                        id = c.Id.ToString(),
                        file = Path.GetFileName(c.Source.DisplayName),
                        path = c.Source.SourcePath,
                        start_frame = c.StartFrame,
                        start_bar = Math.Round(c.StartFrame / p.FramesPerBeat / 4.0 + 1.0, 3),
                        duration_scale = c.DurationScale
                    })
                })
            };

            return McpContent(JsonSerializer.Serialize(summary, _jsonOptions));
        }

        private static (string[] RoleHints, bool SupportsDrumsOrPercussion) ClassifyInstrumentRoles(Vst3InstrumentDescriptor i)
        {
            var text = $"{i.Name} {i.SubCategories}".ToLowerInvariant();
            var roles = new List<string>();
            bool hasDrums = text.Contains("drum") || text.Contains("perc") || text.Contains("kit") ||
                            text.Contains("808") || text.Contains("909") || text.Contains("beat") ||
                            text.Contains("rhythm") || text.Contains("groove") || text.Contains("sampler");
            if (hasDrums) roles.Add("Drums/Percussion");
            if (text.Contains("sampler") || text.Contains("multi") || text.Contains("workstation") || text.Contains("rompler") || text.Contains("lab"))
            {
                roles.Add("Multi/Workstation");
                hasDrums = true;
            }
            if (text.Contains("piano") || text.Contains("organ") || text.Contains("wurli") || text.Contains("clav") || text.Contains("stage") || text.Contains("b-3") || text.Contains("vox") || text.Contains("farfisa"))
                roles.Add("Keys");
            if (text.Contains("bass") || text.Contains("mini") || text.Contains("303") || text.Contains("sub"))
                roles.Add("Bass/Lead");
            if (text.Contains("pad") || text.Contains("solina") || text.Contains("string") || text.Contains("mellotron") || text.Contains("jup") || text.Contains("prophet") || text.Contains("matrix") || text.Contains("cs-80"))
                roles.Add("Pad/PolySynth");
            if (text.Contains("synth") || roles.Count == 0)
                roles.Add("Synth");
            return (roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), hasDrums);
        }

        private static IReadOnlyList<Vst3InstrumentDescriptor> LoadOrScanInstruments(bool forceScan = false)
        {
            if (!forceScan)
            {
                var cached = Vst3InstrumentCatalog.LoadCache();
                if (cached.Count > 0) return cached;
            }
            var scanned = Vst3InstrumentCatalog.Scan();
            if (scanned.Count > 0) Vst3InstrumentCatalog.SaveCache(scanned);
            return scanned;
        }

        private static IReadOnlyList<Vst3EffectDescriptor> LoadOrScanEffects(bool forceScan = false)
        {
            if (!forceScan)
            {
                var cached = Vst3EffectCatalog.LoadCache();
                if (cached.Count > 0) return cached;
            }
            var scanned = Vst3EffectCatalog.Scan();
            if (scanned.Count > 0) Vst3EffectCatalog.SaveCache(scanned);
            return scanned;
        }

        private static string[] ClassifyEffectRoles(Vst3EffectDescriptor fx)
        {
            var roles = new List<string>();
            var text = $"{fx.Name} {fx.SubCategories}".ToLowerInvariant();
            if (text.Contains("reverb") || text.Contains("hall") || text.Contains("plate") || text.Contains("room")) roles.Add("Reverb");
            if (text.Contains("delay") || text.Contains("echo")) roles.Add("Delay");
            if (text.Contains("dynamics") || text.Contains("comp") || text.Contains("limit") || text.Contains("gate")) roles.Add("Dynamics");
            if (text.Contains("eq") || text.Contains("equal") || text.Contains("filter")) roles.Add("EQ/Filter");
            if (text.Contains("modulation") || text.Contains("chorus") || text.Contains("flang") || text.Contains("phas") || text.Contains("tremolo")) roles.Add("Modulation");
            if (text.Contains("distortion") || text.Contains("saturat") || text.Contains("overdrive") || text.Contains("drive")) roles.Add("Distortion/Saturation");
            if (text.Contains("spatial") || text.Contains("stereo") || text.Contains("widener")) roles.Add("Spatial/Stereo");
            if (roles.Count == 0) roles.Add("GeneralFX");
            return roles.ToArray();
        }

        private object ToolListInstruments(JsonElement args)
        {
            var filter = args.TryGetProperty("filter", out var f) ? f.GetString() : null;
            var roleFilter = args.TryGetProperty("role", out var rf) ? rf.GetString() : null;
            var cached = LoadOrScanInstruments();
            if (!string.IsNullOrWhiteSpace(filter))
            {
                cached = cached.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.Vendor.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var items = cached.Select(i =>
            {
                var (roles, hasDrums) = ClassifyInstrumentRoles(i);
                return new
                {
                    name = i.Name,
                    vendor = i.Vendor,
                    displayName = i.DisplayName,
                    path = i.Path,
                    classId = i.ClassInfo.ClassId,
                    subCategories = i.SubCategories,
                    role_hints = roles,
                    supports_drums_or_percussion = hasDrums
                };
            }).Where(item => string.IsNullOrWhiteSpace(roleFilter) ||
                             item.role_hints.Any(r => r.Contains(roleFilter, StringComparison.OrdinalIgnoreCase))).ToList();

            return McpContent(new
            {
                message = $"Katalog enthaelt {items.Count} VST3-Instrument(e).",
                count = items.Count,
                instruments = items
            });
        }

        private async Task<object> ToolGetInstrumentDetails(JsonElement args)
        {
            var instName = args.GetProperty("instrument_name").GetString() ?? throw new ArgumentException("instrument_name fehlt");
            var paramFilter = args.TryGetProperty("parameter_filter", out var pf) ? pf.GetString() : null;
            int maxParams = args.TryGetProperty("max_parameters", out var mp) ? Math.Clamp(mp.GetInt32(), 1, 256) : 64;

            var cached = LoadOrScanInstruments();
            var descriptor = cached.FirstOrDefault(i => i.Name.Contains(instName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(instName, StringComparison.OrdinalIgnoreCase))
                ?? throw new FileNotFoundException($"Kein VST3-Instrument gefunden, das zu '{instName}' passt.");

            var (roles, hasDrums) = ClassifyInstrumentRoles(descriptor);
            var jobResult = await VstJobRunner.RunAsync(new VstJobRequest
            {
                Kind = "inspect_instrument",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SubCategories = descriptor.SubCategories,
                RoleHints = roles,
                HasDrums = hasDrums,
                ParameterFilter = paramFilter,
                MaxParameters = maxParams
            }, timeoutMs: 15000);

            if (!jobResult.Success)
            {
                var discoveredPresets = VstAudioProbe.DiscoverPresets(descriptor.Name, descriptor.Vendor);
                return McpContent(new
                {
                    name = descriptor.Name,
                    vendor = descriptor.Vendor,
                    subCategories = descriptor.SubCategories,
                    role_hints = roles,
                    supports_drums_or_percussion = hasDrums,
                    loadable = false,
                    probe_warning = jobResult.Error ?? $"Inspection of '{descriptor.Name}' failed. Please choose a different instrument from list_instruments.",
                    vstpresets = discoveredPresets.Select(p => new { p.Name, p.Category, p.Path }).ToArray()
                });
            }

            var parsed = JsonSerializer.Deserialize<JsonElement>(jobResult.ResultJson ?? "{}");
            return McpContent(parsed);
        }

        private async Task<object> ToolRenderInstrumentClip(JsonElement args)
        {
            EnsureProject();

            var targetTrackIdStr = args.TryGetProperty("track_id", out var tidEl) ? tidEl.GetString() : null;
            MultitrackTrack? targetTrack = null;
            if (!string.IsNullOrWhiteSpace(targetTrackIdStr))
            {
                if (Guid.TryParse(targetTrackIdStr, out var tidGuid))
                    targetTrack = _currentProject!.Tracks.FirstOrDefault(t => t.Id == tidGuid);
                targetTrack ??= _currentProject!.Tracks.FirstOrDefault(t => string.Equals(t.Name, targetTrackIdStr, StringComparison.OrdinalIgnoreCase))
                    ?? throw new KeyNotFoundException($"Zielspur '{targetTrackIdStr}' nicht gefunden.");
            }

            var instName = args.TryGetProperty("instrument_name", out var inEl) ? inEl.GetString() : null;
            Vst3InstrumentDescriptor? descriptor = null;
            if (!string.IsNullOrWhiteSpace(instName))
            {
                var cached = LoadOrScanInstruments();
                descriptor = cached.FirstOrDefault(i => i.Name.Contains(instName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(instName, StringComparison.OrdinalIgnoreCase));
                if (descriptor == null)
                {
                    throw new FileNotFoundException($"Kein VST3-Instrument gefunden, das zu '{instName}' passt. Im Cache vorhanden: {(cached.Count == 0 ? "Keine Instrumente gescannt" : string.Join(", ", cached.Select(i => i.Name)))}");
                }
            }
            else if (targetTrack?.Instrument is not null)
            {
                descriptor = targetTrack.Instrument;
            }
            else
            {
                throw new ArgumentException("instrument_name fehlt (oder track_id ohne geladenes Instrument).");
            }

            var patternStr = args.TryGetProperty("pattern", out var p) ? p.GetString() : null;
            var hasCustomNotes = args.TryGetProperty("notes", out var notesElem) && notesElem.ValueKind == JsonValueKind.Array && notesElem.GetArrayLength() > 0;

            double bpm = args.TryGetProperty("bpm", out var b) ? b.GetDouble() : (_currentProject!.Bpm > 0 ? _currentProject.Bpm : 120.0);
            if (bpm < 30 || bpm > 300) bpm = 120.0;
            double secondsPerBeat = 60.0 / bpm;

            int sampleRate = _currentProject!.SampleRate > 0 ? _currentProject.SampleRate : 44100;

            var presetPath = args.TryGetProperty("preset_path", out var pp) ? pp.GetString() : null;
            int? programIndex = args.TryGetProperty("program_index", out var pi) && pi.ValueKind == JsonValueKind.Number ? pi.GetInt32() : null;
            var programName = args.TryGetProperty("program_name", out var pn) ? pn.GetString() : null;

            var paramSettings = new List<(uint? Id, string? Name, double Value)>();
            if (args.TryGetProperty("parameters", out var parms) && parms.ValueKind == JsonValueKind.Array)
            {
                foreach (var pe in parms.EnumerateArray())
                {
                    double val = Math.Clamp(pe.GetProperty("value").GetDouble(), 0.0, 1.0);
                    uint? id = pe.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number ? idEl.GetUInt32() : null;
                    string? pname = pe.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
                    paramSettings.Add((id, pname, val));
                }
            }

            List<MidiNoteEvent>? customNoteList = null;
            double maxEndSeconds = 0;
            if (hasCustomNotes)
            {
                customNoteList = new List<MidiNoteEvent>();
                foreach (var n in notesElem.EnumerateArray())
                {
                    int pitch = n.GetProperty("pitch").GetInt32();
                    float vel = n.TryGetProperty("velocity", out var v) ? (float)v.GetDouble() : 0.8f;
                    double startBeat = n.GetProperty("start_beat").GetDouble();
                    double durBeats = n.TryGetProperty("duration_beats", out var d) ? d.GetDouble() : 1.0;
                    double startSec = startBeat * secondsPerBeat;
                    double durSec = durBeats * secondsPerBeat;
                    customNoteList.Add(new MidiNoteEvent(pitch, vel, startSec, durSec));
                    if (startSec + durSec > maxEndSeconds) maxEndSeconds = startSec + durSec;
                }
            }

            string outPath = args.TryGetProperty("output_wav_path", out var op) && !string.IsNullOrWhiteSpace(op.GetString())
                ? op.GetString()!
                : Path.Combine(Path.GetTempPath(), $"wavebench_{descriptor.Name}_{Guid.NewGuid():N}.wav");

            var jobRequest = new VstJobRequest
            {
                Kind = "render_instrument_clip",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SampleRate = sampleRate,
                Bpm = bpm,
                Pattern = patternStr,
                Notes = customNoteList?.Select(n => new VstJobNote
                {
                    Pitch = n.Pitch,
                    Velocity = n.Velocity,
                    StartSec = n.StartSeconds,
                    DurSec = n.DurationSeconds
                }).ToList(),
                PresetPath = presetPath,
                PresetState = string.IsNullOrWhiteSpace(presetPath) ? targetTrack?.InstrumentState : null,
                ProgramIndex = programIndex,
                ProgramName = programName,
                Parameters = paramSettings.Select(ps => new VstJobParam
                {
                    Id = ps.Id,
                    Name = ps.Name,
                    Value = ps.Value
                }).ToList(),
                OutputWavPath = outPath
            };

            var jobResult = await VstJobRunner.RunAsync(jobRequest, timeoutMs: 120000);
            if (!jobResult.Success)
                throw new InvalidOperationException(jobResult.Error ?? $"VST3 rendering failed for '{descriptor.Name}'.");

            var patternName = jobResult.PatternName ?? "CustomMIDI";
            var programWarning = jobResult.ProgramWarning;
            var doc = AudioDocument.Load(outPath);
            _loadedDocuments[outPath] = doc;

            bool insert = !args.TryGetProperty("insert_into_project", out var ins) || ins.GetBoolean();
            string? clipId = null;
            string? trackId = null;

            if (insert)
            {
                double startBar = args.TryGetProperty("start_bar", out var sb) ? sb.GetDouble() : 1.0;
                double beat = (Math.Max(1.0, startBar) - 1.0) * 4.0;
                InstrumentPattern? parsedPattern = null;
                if (Enum.TryParse<InstrumentPattern>(patternName, out var parsedPat))
                    parsedPattern = parsedPat;
                else if (args.TryGetProperty("notes", out _))
                    parsedPattern = InstrumentPattern.CustomNotes;
                string? customNotes = args.TryGetProperty("notes", out var rawNotes) && rawNotes.ValueKind == JsonValueKind.Array
                    ? rawNotes.GetRawText()
                    : null;
                string? desiredName = targetTrack is null
                    ? (args.TryGetProperty("track_name", out var tn) && !string.IsNullOrWhiteSpace(tn.GetString())
                        ? tn.GetString()!
                        : $"{descriptor.Name} ({patternName})")
                    : null;

                await SharedProjectMutationAsync(() =>
                {
                    var workspace = MutationWorkspace();
                    var startFrame = (long)Math.Round(Math.Max(0.0, beat) * workspace.Project.FramesPerBeat);
                    workspace.ExecuteProject(new("place_clip", targetTrack?.Id,
                        Payload: new ProjectWorkspace.PlaceClipPayload(
                            doc,
                            startFrame,
                            Instrument: descriptor,
                            InstrumentBpm: bpm,
                            InstrumentPattern: parsedPattern,
                            InstrumentCustomNotes: customNotes,
                            TrackName: desiredName)));
                    var track = targetTrack is { } existing
                        ? workspace.Project.Tracks.First(t => t.Id == existing.Id)
                        : workspace.Project.Tracks[^1];
                    trackId = track.Id.ToString();
                    clipId = track.Clips.LastOrDefault()?.Id.ToString();
                    if (ReferenceEquals(workspace, _projectSession?.SharedWorkspace))
                        _projectSession!.AddDocument(doc);
                    return true;
                }).ConfigureAwait(false);
            }

            return McpContent(new
            {
                message = $"VST3-Instrument '{descriptor.DisplayName}' erfolgreich gerendert (Muster: {patternName}).",
                instrument = descriptor.DisplayName,
                pattern = patternName,
                audio_path = outPath,
                duration_seconds = Math.Round(doc.FrameCount / (double)sampleRate, 2),
                inserted_into_project = insert,
                track_id = trackId,
                clip_id = clipId,
                program_warning = programWarning
            });
        }

        private void PushCheckpoint(string label)
        {
            if (_currentProject == null) return;
            _checkpoints.Add((label, DateTime.UtcNow, _currentProject.Snapshot()));
            if (_checkpoints.Count > 20) _checkpoints.RemoveAt(0);
        }

        private async Task<object> ToolOpenProject(JsonElement args)
        {
            var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
            if (!File.Exists(path)) throw new FileNotFoundException($"Projektdatei nicht gefunden: {path}");

            var loaded = await ProjectStorage.LoadReferenceAsync(path, CancellationToken.None).ConfigureAwait(false);
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();
            foreach (var doc in loaded.Documents)
            {
                if (!string.IsNullOrWhiteSpace(doc.SourcePath)) _loadedDocuments[doc.SourcePath] = doc;
                else _loadedDocuments[Guid.NewGuid().ToString("N")] = doc;
            }
            _currentProject = loaded.Project;
            _hasPrivateProject = true;
            _checkpoints.Clear();

            return McpContent(new
            {
                status = "ok",
                name = _currentProject.Name,
                bpm = _currentProject.Bpm,
                sample_rate = _currentProject.SampleRate,
                tracks = _currentProject.Tracks.Count,
                warnings = loaded.Warnings
            });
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