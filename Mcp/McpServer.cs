using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WellenEditor;
using NAudio.Vst3;
using WellenEditor.Mcp;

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

        private readonly MainWindow? _mainWindow;
        private readonly SampleLibrarySettings? _librarySettings;
        private readonly Stream? _protocolOutputStream;
        private MultitrackProject? _currentProject;
        private bool _hasPrivateProject;
        private readonly ProjectWorkspace _clipWorkspace = new();
        private readonly Dictionary<string, AudioDocument> _loadedDocuments = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Label, DateTime TimestampUtc, MultitrackProject Snapshot)> _checkpoints = new();

        public McpServer(MainWindow? mainWindow = null, Stream? protocolOutputStream = null, SampleLibrarySettings? librarySettings = null)
        {
            _librarySettings = librarySettings;
            _mainWindow = mainWindow;
            _protocolOutputStream = protocolOutputStream;
        }

        public void Dispose()
        {
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();
            _clipWorkspace.Dispose();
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
                    _ => CreateErrorResponse(request.Id, -32601, "Methode nicht gefunden")
                };
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Fehler bei {request.Method}: {ex}");
                return CreateErrorResponse(request.Id, -32603, $"Interner Fehler: {ex.Message}");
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
                            description = "Scannt ein Verzeichnis nach Audiodateien und liefert Metadaten (Dauer, erkannte BPM, Taktlaenge, Samplerate) zurueck.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    directory = new { type = "string", description = "Pfad zum Verzeichnis (lokal oder UNC)" },
                                    filter = new { type = "string", description = "Dateifilter, z.B. *.wav (optional, default *.wav)" },
                                    recursive = new { type = "boolean", description = "Unterverzeichnisse einbeziehen", @default = true }
                                },
                                required = new[] { "directory" }
                            }
                        },
                        new {
                            name = "create_project",
                            description = "Erstellt ein neues WaveBench-Mehrspurprojekt mit BPM und Samplerate.",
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
                                    name = new { type = "string", description = "Name der Spur" },
                                    gain = new { type = "number", description = "Laustaerke-Faktor (1.0 = 0dB)", @default = 1.0 },
                                    pan = new { type = "number", description = "Panorama (-1.0 links bis 1.0 rechts)", @default = 0.0 }
                                },
                                required = new[] { "name" }
                            }
                        },
                        new {
                            name = "add_clip",
                            description = "Platziert einen Audioclip taktgenau in einer Spur (start_bar ist 1-basiert). Unterstuetzt automatische BPM-Synchronisation zur Vermeidung von Luecken.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_id = new { type = "string", description = "ID der Zielspur (Guid aus add_track)" },
                                    audio_path = new { type = "string", description = "Pfad zur Audiodatei (lokal oder UNC)" },
                                    start_bar = new { type = "number", description = "Startposition in Takten, 1-basiert (1.0 = Anfang, 5.0 = Takt 5)" },
                                    duration_scale = new { type = "number", description = "Zeitstreckungsfaktor (optional; wird bei auto_bpm_sync automatisch berechnet)" },
                                    auto_bpm_sync = new { type = "boolean", description = "Automatische Tempo-Anpassung des Samples an das Projekt-BPM (Standard: true)", @default = true }
                                },
                                required = new[] { "track_id", "audio_path", "start_bar" }
                            }
                        },
                        new {
                            name = "set_track_effects",
                            description = "Konfiguriert die native Effektkette einer Spur (Gain, Equalizer, Compressor, HighPass, LowPass, Limiter).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_id = new { type = "string", description = "ID der Spur" },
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
                            description = "Speichert das aktuelle Projekt als .wbproj Datei (kompatibel mit WaveBench Pro GUI).",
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
                            description = "Rendert das aktuelle Projekt offline als WAV-Datei (32-Bit Float Stereo).",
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
                            description = "Startet oder stoppt die Wiedergabe des aktuellen Projekts in der WaveBench Pro GUI.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    action = new { type = "string", @enum = new[] { "play", "stop" }, @default = "play", description = "Aktion (play oder stop)" }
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
                            description = "Liefert alle installierten und gescannten VST3-Instrumente aus dem WaveBench-Katalog inklusive Rollenhinweisen (z. B. Synth, Keys, Drums/Percussion, Multi).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    filter = new { type = "string", description = "Optionaler Filter fuer Name oder Hersteller" },
                                    role = new { type = "string", description = "Optionaler Rollenfilter (z. B. 'Drums', 'Synth', 'Keys', 'Multi')" }
                                }
                            }
                        },
                        new {
                            name = "get_instrument_details",
                            description = "Untersucht ein VST3-Instrument im Detail und liefert verfuegbare Programme/Presets (inkl. Drum-Kit-Hinweisen) sowie steuerbare Parameter.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    instrument_name = new { type = "string", description = "Name oder Teilname des VST3-Instruments" },
                                    parameter_filter = new { type = "string", description = "Optionaler Filter fuer Parameternamen (z. B. 'Cutoff', 'Resonance', 'Drum')" },
                                    max_parameters = new { type = "integer", description = "Maximale Anzahl zurueckgegebener Parameter (Standard: 64)", @default = 64 }
                                },
                                required = new[] { "instrument_name" }
                            }
                        },
                        new {
                            name = "render_instrument_clip",
                            description = "Rendert eine musikalische Phrase oder benutzerdefinierte MIDI-Noten mit einem installierten VST3-Instrument offline in eine WAV-Datei und fuegt sie optional direkt als neue Spur in das Multitrack-Projekt ein.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    instrument_name = new { type = "string", description = "Name oder Teilname des VST3-Instruments (z. B. 'Mini V3', 'Prophet', 'Serum')" },
                                    pattern = new {
                                        type = "string",
                                        @enum = new[] { "Bassline", "ChordCMajor", "ChordAMinor", "Arpeggio", "NoteC2", "NoteC3", "NoteC4" },
                                        description = "Vordefiniertes musikalisches Muster (z. B. 'Bassline' fuer 4-Takt-Basslauf bei 120 BPM, 'ChordCMajor' fuer Akkord, etc.)"
                                    },
                                    notes = new {
                                        type = "array",
                                        description = "Optionale benutzerdefinierte MIDI-Noten fuer eigene KI-Kompositionen",
                                        items = new {
                                            type = "object",
                                            properties = new {
                                                pitch = new { type = "integer", description = "MIDI-Note (0-127, z. B. 60 fuer C4, 36 fuer C2)" },
                                                velocity = new { type = "number", description = "Anschlagsstaerke 0.0 bis 1.0 (Standard: 0.8)", @default = 0.8 },
                                                start_beat = new { type = "number", description = "Startposition in Beats (0.0 = Anfang)" },
                                                duration_beats = new { type = "number", description = "Dauer in Beats (z. B. 1.0 = Viertelnote)", @default = 1.0 }
                                            },
                                            required = new[] { "pitch", "start_beat" }
                                        }
                                    },
                                    bpm = new { type = "number", description = "Tempo in BPM fuer Noten-Timing (Standard: Projekt-BPM oder 120)", @default = 120.0 },
                                    track_name = new { type = "string", description = "Name der neuen Multitrack-Spur (optional)" },
                                    start_bar = new { type = "number", description = "Taktposition in der Multitrack-Ansicht, 1-basiert (Standard: 1.0)", @default = 1.0 },
                                    insert_into_project = new { type = "boolean", description = "Direkt als neue Spur/Clip in das Projekt einfuegen (Standard: true)", @default = true },
                                    output_wav_path = new { type = "string", description = "Optionaler individueller Speicherpfad fuer die WAV-Datei" },
                                    program_index = new { type = "integer", description = "Optionaler 0-basierter VST3-Programm-/Preset-Index (falls vom Plugin unterstuetzt)" },
                                    program_name = new { type = "string", description = "Optionaler Programm-/Preset-Name (Teilstring-Suche in ProgramLists)" },
                                    preset_path = new { type = "string", description = "Optionaler Pfad zu einer .vstpreset-Datei" },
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
                                required = new[] { "instrument_name" }
                            }
                        },
                        new {
                            name = "open_project",
                            description = "Laedt ein gespeichertes .wbproj-Multitrack-Projekt inkl. Quellenpruefung und VSTi/Effekt-Referenzen.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    path = new { type = "string", description = "Pfad zur .wbproj-Datei" }
                                },
                                required = new[] { "path" }
                            }
                        },
                        new {
                            name = "update_track",
                            description = "Aendert Spur-Eigenschaften (Name, Gain/GainDb, Pan, Mute, Solo) gezielt mit automatischem Undo-Checkpoint.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_index = new { type = "integer", description = "0-basierter Spur-Index" },
                                    name = new { type = "string", description = "Neuer Spurname" },
                                    gain = new { type = "number", description = "Linearer Gain (0.0 bis 4.0)" },
                                    gain_db = new { type = "number", description = "Gain in dB (alternativ zu gain)" },
                                    pan = new { type = "number", description = "Panorama (-1.0 links bis 1.0 rechts)" },
                                    muted = new { type = "boolean", description = "Spur stummschalten" },
                                    solo = new { type = "boolean", description = "Spur solo schalten" }
                                },
                                required = new[] { "track_index" }
                            }
                        },
                        new {
                            name = "edit_clip",
                            description = "Gemeinsame GUI-/KI-Clipoperation: move, trim, split, delete, duplicate, replace, parameters, crossfade oder stretch. trim bearbeitet Quellgrenzen; stretch aendert das Tempo.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    track_index = new { type = "integer", description = "0-basierter Spur-Index" },
                                    clip_index = new { type = "integer", description = "0-basierter Clip-Index (Standard: 0)", @default = 0 },
                                    clip_id = new { type = "string", description = "Optional: Clip-GUID (hat Vorrang vor clip_index)" },
                                    action = new { type = "string", @enum = new[] { "move", "trim", "stretch", "split", "delete", "duplicate", "replace", "parameters", "crossfade" } },
                                    start_bar = new { type = "number", description = "Neue Taktposition (1-basiert) fuer move/duplicate" },
                                    duration_scale = new { type = "number", description = "Dauer-Skalierung (>0) fuer stretch; kein Rand-Trim" },
                                    start_frame = new { type = "integer", description = "Samplegenaue Projektposition fuer move/duplicate" },
                                    split_frame = new { type = "integer", description = "Samplegenaue Projektposition fuer split" },
                                    gain_db = new { type = "number" },
                                    fade_in_ms = new { type = "number" },
                                    fade_out_ms = new { type = "number" },
                                    source_offset_frames = new { type = "integer", description = "Nichtdestruktiver Quellanfang fuer trim" },
                                    source_length_frames = new { type = "integer", description = "Quelllaenge fuer trim; verdecktes Material bleibt erhalten" },
                                    split_bar = new { type = "number", description = "Taktposition (1-basiert) fuer split" },
                                    audio_path = new { type = "string", description = "Pfad zur neuen Audiodatei fuer replace" }
                                },
                                required = new[] { "track_index", "action" }
                            }
                        },
                        new {
                            name = "checkpoint_project",
                            description = "Verwaltet In-Memory-Checkpoints fuer Undo/Rollback im aktuellen Projekt.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    action = new { type = "string", @enum = new[] { "save", "undo", "redo", "list" } },
                                    label = new { type = "string", description = "Optionales Label fuer save" }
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
                                    track_index = new { type = "integer", description = "Spur-Index fuer target='track'" },
                                    path = new { type = "string", description = "Dateipfad fuer target='file'" }
                                }
                            }
                        },
                        new {
                            name = "import_midi",
                            description = "Liest eine Standard-MIDI-Datei (.mid) und rendert sie optional direkt ueber ein VST3-Instrument in eine Spur.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    path = new { type = "string", description = "Pfad zur .mid-Datei" },
                                    instrument_name = new { type = "string", description = "Optionales VST3-Instrument fuer direktes Rendering" },
                                    track_name = new { type = "string", description = "Optionaler Spurname" },
                                    start_bar = new { type = "number", description = "Start-Takt (1-basiert)", @default = 1.0 }
                                },
                                required = new[] { "path" }
                            }
                        },
                        new {
                            name = "export_midi",
                            description = "Exportiert Noten oder die MIDI-Daten einer Instrumentenspur als Standard-MIDI-Datei (.mid).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    path = new { type = "string", description = "Zielpfad (.mid)" },
                                    track_index = new { type = "integer", description = "Optionaler Spur-Index mit gespeicherten MIDI-Daten" },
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
                                    output_path = new { type = "string", description = "Zieldatei fuer crossfade_loop/normalize oder Zielordner fuer auto_slice/extract_loops" },
                                    threshold_db = new { type = "number", @default = -45.0 },
                                    sensitivity = new { type = "number", @default = 0.35 },
                                    crossfade_ms = new { type = "number", @default = 25.0 },
                                    target_peak_db = new { type = "number", @default = -1.0 },
                                    bars = new { type = "integer", description = "Taktanzahl fuer extract_loops/validate_loop (1, 2, 4, 8, 16)", @default = 4 },
                                    bpm = new { type = "number", description = "Manuelles Tempo in BPM (optional)" },
                                    downbeat_frame = new { type = "integer", description = "Manueller Downbeat-Frame (optional)" },
                                    target_bpm = new { type = "number", description = "Ziel-BPM fuer optionales Pitch-Preserving Time-Stretch (optional)" },
                                    beats_per_bar = new { type = "integer", @default = 4 }
                                },
                                required = new[] { "path", "operation" }
                            }
                        },
                        new {
                            name = "sample_factory_batch",
                            description = "Sample Factory: Plant (Dry-Run), generiert (WAV + Manifest) oder filtert Sample-Bibliotheken.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    action = new { type = "string", @enum = new[] { "plan", "execute", "filter" } },
                                    output_directory = new { type = "string", description = "Ziel- oder Bibliotheksordner" },
                                    use_library = new { type = "boolean", description = "Explizite Uebernahme in konfigurierte Speicherziele; rendert zuerst lokal", @default = false },
                                    overwrite = new { type = "boolean", @default = false },
                                    style = new { type = "string" },
                                    role = new { type = "string" },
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
                                                pattern = new { type = "string" }
                                            },
                                            required = new[] { "instrument_name", "output_file_name" }
                                        }
                                    }
                                },
                                required = new[] { "action", "output_directory" }
                            }
                        },
                        new {
                            name = "get_music_skill",
                            description = "Laedt externe Genre-Wissensbasis-Skills (Markdown aus skills/music/) selektiv oder listet verfuegbare Skills auf.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    skill = new { type = "string", description = "Skill-Name (z. B. 'italo-disco') oder 'list'", @default = "list" }
                                }
                            }
                        },
                        new {
                            name = "evaluate_mix_quality",
                            description = "Erstellt eine technische Qualitaetsbewertung inkl. Bewertungsbogen (P4) fuer Mixdown, Spur oder Datei.",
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
                            description = "Testet Programme/Presets (ProgramChange und gefundene .vstpreset-Dateien) eines VST3-Instruments mit kurzen Testnoten offline und klassifiziert den Klangcharakter (Bass, Lead/Brass, Pad, Pluck, Drums, Silent). Erkennt auch, ob ProgramChange vom Plugin ueberhaupt beachtet wird.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    instrument_name = new { type = "string", description = "Name oder Teilname des VST3-Instruments" },
                                    start_index = new { type = "integer", @default = 0 },
                                    max_programs = new { type = "integer", @default = 16 },
                                    include_vstpresets = new { type = "boolean", @default = true }
                                },
                                required = new[] { "instrument_name" }
                            }
                        },
                        new {
                            name = "list_vst_effects",
                            description = "Listet alle gescannten VST3-Effekte inklusive Kategorien/Rollenhinweisen (Reverb, Delay, EQ, Dynamics, Modulation, Distortion) und gefundener .vstpreset-Dateien auf.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    filter = new { type = "string", description = "Optionaler Filter fuer Name oder Hersteller" },
                                    category = new { type = "string", description = "Optionaler Rollen-/Kategorie-Filter (z. B. Reverb, Dynamics, EQ)" },
                                    scan = new { type = "boolean", description = "Optional: VST3-Ordner neu scannen", @default = false }
                                }
                            }
                        },
                        new {
                            name = "audition_effect",
                            description = "Schickt ein kurzes Norm-Testsignal durch einen VST3-Effekt (optional mit .vstpreset) und klassifiziert dessen reale Klangwirkung (Reverb/Delay-Tail, Kompression, EQ-Verschiebung, Stereo-Breite, Saturation).",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    effect_name = new { type = "string", description = "Name oder Teilname des VST3-Effekts" },
                                    preset_path = new { type = "string", description = "Optionaler Pfad zu einer .vstpreset-Datei" }
                                },
                                required = new[] { "effect_name" }
                            }
                        },
                        new {
                            name = "set_master_effects",
                            description = "Setzt oder aktualisiert die Master-Effektkette (native Effekte und/oder VST3-Effekte) fuer die Summe des Projekts inkl. optionalem Ketten-Bypass.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    effects = new { type = "array", description = "Liste der Effekt-Slots (kind/settings oder vst_effect, enabled)" },
                                    bypass_chain = new { type = "boolean", description = "Optionaler gemeinsamer Ketten-Bypass (individuelle enabled-Zustaende bleiben erhalten)" }
                                }
                            }
                        }
                    }
                }
            };
        }

        private async Task<JsonRpcResponse> HandleToolCall(JsonRpcRequest request)
        {
            var call = JsonSerializer.Deserialize<ToolCallRequest>(request.Params?.ToString() ?? "{}", _jsonOptions);
            if (call == null) return CreateErrorResponse(request.Id, -32602, "Ungueltige ToolCall-Parameter");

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
                    "get_music_skill" => ToolGetMusicSkill(call.Arguments),
                    "evaluate_mix_quality" => ToolEvaluateMixQuality(call.Arguments),
                    "audition_instrument_presets" => await ToolAuditionInstrumentPresets(call.Arguments),
                    "list_vst_effects" => ToolListVstEffects(call.Arguments),
                    "audition_effect" => await ToolAuditionEffect(call.Arguments),
                    "set_master_effects" => await SharedProjectMutationAsync(() => ToolSetMasterEffects(call.Arguments)),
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
                catch { /* Ungueltige Audiodatei ueberspringen */ }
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
            if (_mainWindow is null || _hasPrivateProject)
                return mutation();
            return await _mainWindow.Dispatcher.InvokeAsync(async () =>
            {
                if (!await _mainWindow.PrepareSharedEditAsync())
                    throw new InvalidOperationException("Projekt ist für Bearbeitung noch nicht bereit.");
                _currentProject = _mainWindow.CurrentMultitrackProject;
                var result = mutation();
                _mainWindow.RefreshSharedEdit(Array.Empty<AudioDocument>());
                return result;
            }).Task.Unwrap();
        }

        private ProjectWorkspace MutationWorkspace()
        {
            EnsureProject();
            var workspace = _mainWindow != null && !_hasPrivateProject
                ? _mainWindow.SharedProjectWorkspace : _clipWorkspace;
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

            // start_bar ist 1-basiert; WaveBench erwartet Beats (0-basiert). Annahme 4/4.
            double beat = (startBar - 1.0) * 4.0;
            _currentProject!.PutClipOnBeat(track, doc, beat);

            var clip = track.Clips.Last();
            clip.DurationScale = durationScale;
            workspace.MarkDirty();

            if (ReferenceEquals(workspace, _mainWindow?.SharedProjectWorkspace))
                _mainWindow!.McpAddDocument(doc);

            double effectiveSeconds = doc.Duration.TotalSeconds * durationScale;
            double secondsPerBar = 240.0 / _currentProject.Bpm;
            double clipBars = effectiveSeconds / secondsPerBar;
            double endBar = Math.Round(startBar + clipBars, 2);
            double nextSeamlessBar = Math.Round(startBar + Math.Round(clipBars), 2);

            return McpContent(new {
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
                note = $"Clip belegt Takt {startBar} bis {endBar}. Für nahtlose Wiederholung ohne Pause den nächsten Clip bei Takt {nextSeamlessBar} ansetzen."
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
            if (_mainWindow != null && !_hasPrivateProject)
            {
                await _mainWindow.Dispatcher.InvokeAsync(async () =>
                {
                    if (!await _mainWindow.PrepareSharedEditAsync())
                        throw new InvalidOperationException("Projekt ist für Speichern noch nicht bereit.");
                    await _mainWindow.SharedProjectWorkspace.SaveAsync(path, mode, CancellationToken.None);
                    _currentProject = _mainWindow.CurrentMultitrackProject;
                    _mainWindow.RefreshSharedEdit(Array.Empty<AudioDocument>());
                }).Task.Unwrap();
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
            var renderSeconds = (DateTime.UtcNow - startTime).TotalSeconds;
            var fileSize = new FileInfo(outputPath).Length;

            return McpContent(new {
                file_path = Path.GetFullPath(outputPath),
                duration_seconds = Math.Round(audioSeconds, 3),
                render_seconds = Math.Round(renderSeconds, 3),
                file_size_bytes = fileSize,
                sample_rate = sampleRate,
                format = "WAV 32-bit float stereo"
            });
        }

        private object ToolPlayProject(JsonElement args)
        {
            EnsureProject();
            var action = args.TryGetProperty("action", out var a) ? a.GetString() ?? "play" : "play";
            if (_mainWindow != null)
            {
                if (action.Equals("stop", StringComparison.OrdinalIgnoreCase))
                    _mainWindow.McpStop();
                else
                    _mainWindow.McpPlay();
                return McpContent($"Playback '{action}' ausgefuehrt.");
            }
            return McpContent("Playback nur im GUI-Vordergrund-Modus verfuegbar.");
        }

        private async Task<object> ToolGetProjectSummaryAsync()
        {
            if (_mainWindow is null || _hasPrivateProject) return ToolGetProjectSummary();
            return await _mainWindow.Dispatcher.InvokeAsync(() =>
            {
                _currentProject = _mainWindow.CurrentMultitrackProject;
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
            if (text.Contains("sampler") || text.Contains("multi") || text.Contains("lab") || text.Contains("pigments") || text.Contains("kontakt") || text.Contains("halion"))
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
                    probe_warning = jobResult.Error ?? $"Inspektion von '{descriptor.Name}' fehlgeschlagen. Bitte ein anderes Instrument aus list_instruments wählen.",
                    vstpresets = discoveredPresets.Select(p => new { p.Name, p.Category, p.Path }).ToArray()
                });
            }

            var parsed = JsonSerializer.Deserialize<JsonElement>(jobResult.ResultJson ?? "{}");
            return McpContent(parsed);
        }

        private async Task<object> ToolRenderInstrumentClip(JsonElement args)
        {
            EnsureProject();

            var instName = args.GetProperty("instrument_name").GetString() ?? throw new ArgumentException("instrument_name fehlt");
            var cached = LoadOrScanInstruments();
            var descriptor = cached.FirstOrDefault(i => i.Name.Contains(instName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(instName, StringComparison.OrdinalIgnoreCase));
            if (descriptor == null)
            {
                throw new FileNotFoundException($"Kein VST3-Instrument gefunden, das zu '{instName}' passt. Im Cache vorhanden: {(cached.Count == 0 ? "Keine Instrumente gescannt" : string.Join(", ", cached.Select(i => i.Name)))}");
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
                throw new InvalidOperationException(jobResult.Error ?? $"VST3-Rendering für '{descriptor.Name}' fehlgeschlagen.");

            var patternName = jobResult.PatternName ?? "CustomMIDI";
            var programWarning = jobResult.ProgramWarning;
            var doc = AudioDocument.Load(outPath);
            _loadedDocuments[outPath] = doc;

            bool insert = !args.TryGetProperty("insert_into_project", out var ins) || ins.GetBoolean();
            string? clipId = null;
            string? trackId = null;

            if (insert)
            {
                var trackName = args.TryGetProperty("track_name", out var tn) && !string.IsNullOrWhiteSpace(tn.GetString())
                    ? tn.GetString()!
                    : $"{descriptor.Name} ({patternName})";
                var track = _currentProject.AddEmptyTrack();
                track.Name = trackName;
                track.Instrument = descriptor;
                track.InstrumentBpm = bpm;
                if (Enum.TryParse<InstrumentPattern>(patternName, out var parsedPat))
                    track.InstrumentPattern = parsedPat;
                else if (args.TryGetProperty("notes", out _))
                    track.InstrumentPattern = InstrumentPattern.CustomNotes;
                if (args.TryGetProperty("notes", out var rawNotes) && rawNotes.ValueKind == JsonValueKind.Array)
                    track.InstrumentCustomNotes = rawNotes.GetRawText();
                trackId = track.Id.ToString();

                double startBar = args.TryGetProperty("start_bar", out var sb) ? sb.GetDouble() : 1.0;
                double beat = (Math.Max(1.0, startBar) - 1.0) * 4.0;
                _currentProject.PutClipOnBeat(track, doc, beat);
                clipId = track.Clips.LastOrDefault()?.Id.ToString();

                _mainWindow?.McpAddDocument(doc);
                _mainWindow?.McpRefreshUi();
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

        private object ToolUpdateTrack(JsonElement args)
        {
            EnsureProject();
            var idx = args.GetProperty("track_index").GetInt32();
            if (idx < 0 || idx >= _currentProject!.Tracks.Count)
                throw new ArgumentOutOfRangeException(nameof(idx), "track_index ausserhalb des Bereichs");

            var track = _currentProject.Tracks[idx];
            var name = args.TryGetProperty("name", out var n) ? n.GetString() : null;
            double? gain = args.TryGetProperty("gain_db", out var gdb) ? Math.Clamp(Math.Pow(10.0, gdb.GetDouble() / 20.0), 0.0, 4.0)
                : args.TryGetProperty("gain", out var g) ? Math.Clamp(g.GetDouble(), 0.0, 4.0) : null;
            double? pan = args.TryGetProperty("pan", out var p) ? Math.Clamp(p.GetDouble(), -1.0, 1.0) : null;
            bool? muted = args.TryGetProperty("muted", out var m) ? m.GetBoolean() : null;
            bool? solo = args.TryGetProperty("solo", out var s) ? s.GetBoolean() : null;
            MutationWorkspace().ExecuteProject(new("set_track_props", track.Id,
                Payload: new ProjectWorkspace.SetTrackPropsPayload(name, gain, pan, muted, solo)));

            return McpContent(new
            {
                status = "ok",
                track_index = idx,
                name = track.Name,
                gain = Math.Round(track.Gain, 4),
                pan = Math.Round(track.Pan, 4),
                muted = track.Muted,
                solo = track.Solo
            });
        }

        private async Task<object> ToolEditClipAsync(JsonElement args)
        {
            if (_mainWindow is null || _hasPrivateProject)
                return ToolEditClip(args);
            return await _mainWindow.Dispatcher.InvokeAsync(async () =>
            {
                if (!await _mainWindow.PrepareSharedEditAsync()) throw new InvalidOperationException("Projekt ist für Bearbeitung noch nicht bereit.");
                _currentProject = _mainWindow.CurrentMultitrackProject;
                return ToolEditClip(args);
            }).Task.Unwrap();
        }

        private object ToolEditClip(JsonElement args)
        {
            EnsureProject();
            var trackIdx = args.GetProperty("track_index").GetInt32();
            if (trackIdx < 0 || trackIdx >= _currentProject!.Tracks.Count)
                throw new ArgumentOutOfRangeException(nameof(trackIdx), "track_index ausserhalb des Bereichs");
            var track = _currentProject.Tracks[trackIdx];
            if (track.Clips.Count == 0) throw new InvalidOperationException("Spur enthaelt keine Clips.");

            var clipIdx = args.TryGetProperty("clip_index", out var ci) ? ci.GetInt32() : 0;
            if (args.TryGetProperty("clip_id", out var cid))
            {
                if (!Guid.TryParse(cid.GetString(), out var guid)) throw new ArgumentException("clip_id ist keine gültige Clip-ID.");
                clipIdx = track.Clips.FindIndex(c => c.Id == guid);
                if (clipIdx < 0) throw new KeyNotFoundException($"Clip {guid} nicht gefunden.");
            }
            if (clipIdx < 0 || clipIdx >= track.Clips.Count)
                throw new ArgumentOutOfRangeException(nameof(clipIdx), "clip_index ausserhalb des Bereichs");

            var action = args.GetProperty("action").GetString()?.ToLowerInvariant()
                ?? throw new ArgumentException("action fehlt");
            var clip = track.Clips[clipIdx];
            var framesPerBar = _currentProject.FramesPerBeat * 4.0;
            long Position(string frameKey, string barKey, double? defaultBar = null)
            {
                if (args.TryGetProperty(frameKey, out var frame)) return frame.GetInt64();
                var bar = args.TryGetProperty(barKey, out var value) ? value.GetDouble() : defaultBar ?? throw new ArgumentException(barKey + " fehlt");
                if (!double.IsFinite(bar) || bar < 1) throw new ArgumentOutOfRangeException(barKey);
                return checked((long)Math.Round((bar - 1) * framesPerBar));
            }
            double? Number(string key) => args.TryGetProperty(key, out var value) ? value.GetDouble() : null;
            AudioDocument? replacement = null;
            if (action == "replace")
            {
                var path = args.GetProperty("audio_path").GetString() ?? throw new ArgumentException("audio_path fehlt");
                if (!_loadedDocuments.TryGetValue(path, out replacement)) _loadedDocuments[path] = replacement = AudioDocument.Load(path);
            }
            long? targetFrame = action switch
            {
                "move" => Position("start_frame", "start_bar"),
                "split" => Position("split_frame", "split_bar"),
                "duplicate" when args.TryGetProperty("start_frame", out _) || args.TryGetProperty("start_bar", out _) => Position("start_frame", "start_bar"),
                _ => null
            };
            var workspace = MutationWorkspace();
            if (!ReferenceEquals(workspace.Project, _currentProject)) workspace.SetProject(_currentProject);
            var before = _currentProject.Snapshot();
            var result = workspace.Execute(new(action, track.Id, clip.Id, targetFrame, Number("duration_scale"), replacement,
                Number("gain_db"), Number("fade_in_ms"), Number("fade_out_ms"),
                args.TryGetProperty("source_offset_frames", out var sourceOffset) ? sourceOffset.GetInt64() : null,
                args.TryGetProperty("source_length_frames", out var sourceLength) ? sourceLength.GetInt64() : null));
            _checkpoints.Add(($"edit_clip[{trackIdx}:{clipIdx}:{action}]", DateTime.UtcNow, before));
            if (!ReferenceEquals(workspace, _mainWindow?.SharedProjectWorkspace))
                foreach (var document in result.Documents) _loadedDocuments[Guid.NewGuid().ToString("N")] = document;
            else
            {
                var adopted = result.Documents.Concat(replacement is null ? Array.Empty<AudioDocument>() : new[] { replacement }).ToArray();
                foreach (var key in _loadedDocuments.Where(pair => adopted.Contains(pair.Value)).Select(pair => pair.Key).ToArray()) _loadedDocuments.Remove(key);
                _mainWindow.RefreshSharedEdit(adopted);
            }
            return McpContent(new { status = "ok", action, track_index = trackIdx, clip_count = track.Clips.Count,
                operation = new { result.OperationId, result.ProjectId, result.TrackId, result.ClipId, result.SourceVersion,
                    result.ResultVersion, result.Scope, result.Status, frame = targetFrame, duration_scale = Number("duration_scale") } });
        }

        private async Task<object> ToolCheckpointProjectAsync(JsonElement args)
        {
            if (_mainWindow is null || _hasPrivateProject)
                return ToolCheckpointProject(args);
            return await _mainWindow.Dispatcher.InvokeAsync(async () =>
            {
                if (!await _mainWindow.PrepareSharedEditAsync()) throw new InvalidOperationException("Projekt ist für Undo noch nicht bereit.");
                _currentProject = _mainWindow.CurrentMultitrackProject;
                var result = ToolCheckpointProject(args);
                _mainWindow.RefreshSharedEdit(Array.Empty<AudioDocument>());
                return result;
            }).Task.Unwrap();
        }

        private object ToolCheckpointProject(JsonElement args)
        {
            EnsureProject();
            var workspace = MutationWorkspace();
            var action = args.GetProperty("action").GetString()?.ToLowerInvariant() ?? "list";
            switch (action)
            {
                case "save":
                {
                    var label = args.TryGetProperty("label", out var l) ? l.GetString() ?? "manual" : "manual";
                    PushCheckpoint(label);
                    return McpContent(new { status = "ok", saved = label, count = _checkpoints.Count });
                }
                case "undo":
                {
                    if (ReferenceEquals(workspace.Project, _currentProject) && workspace.CanUndo)
                    {
                        workspace.Undo(); _currentProject = workspace.Project;
                        if (_checkpoints.Count > 0 && _checkpoints[^1].Label.StartsWith("edit_clip[", StringComparison.Ordinal))
                            _checkpoints.RemoveAt(_checkpoints.Count - 1);
                        return McpContent(new { status = "ok", restored = "project_undo", remaining_checkpoints = _checkpoints.Count });
                    }
                    if (_checkpoints.Count == 0) throw new InvalidOperationException("Kein Checkpoint vorhanden.");
                    var last = _checkpoints[^1];
                    _checkpoints.RemoveAt(_checkpoints.Count - 1);
                    if (last.Label.StartsWith("edit_clip[", StringComparison.Ordinal) && ReferenceEquals(workspace.Project, _currentProject) && workspace.CanUndo)
                    { workspace.Undo(); _currentProject = workspace.Project; }
                    else { _currentProject = last.Snapshot; workspace.SetProject(_currentProject); }
                    return McpContent(new { status = "ok", restored = last.Label, remaining_checkpoints = _checkpoints.Count });
                }
                case "redo":
                {
                    if (!ReferenceEquals(workspace.Project, _currentProject) || !workspace.CanRedo)
                        throw new InvalidOperationException("Kein Clip-Projektschritt zum Wiederholen.");
                    workspace.Redo(); _currentProject = workspace.Project;
                    return McpContent(new { status = "ok", restored = "redo" });
                }
                case "list":
                    return McpContent(new
                    {
                        count = _checkpoints.Count,
                        checkpoints = _checkpoints.Select((c, i) => new { index = i, label = c.Label, timestamp_utc = c.TimestampUtc })
                    });
                default:
                    throw new ArgumentException($"Unbekannte Checkpoint-Aktion: {action}");
            }
        }

        private AudioAnalysisResult AnalyzeTarget(JsonElement args)
        {
            var target = args.TryGetProperty("target", out var t) ? t.GetString()?.ToLowerInvariant() ?? "mixdown" : "mixdown";
            if (target == "file")
            {
                var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
                using var doc = AudioDocument.Load(path);
                return AudioAnalysis.Analyze(doc);
            }

            EnsureProject();
            if (target == "track")
            {
                var idx = args.GetProperty("track_index").GetInt32();
                if (idx < 0 || idx >= _currentProject!.Tracks.Count)
                    throw new ArgumentOutOfRangeException(nameof(idx), "track_index ausserhalb des Bereichs");
                var isolated = _currentProject.IsolateTrack(_currentProject.Tracks[idx]);
                return AnalyzeProjectStreaming(isolated);
            }

            return AnalyzeProjectStreaming(_currentProject!);
        }

        private static AudioAnalysisResult AnalyzeProjectStreaming(MultitrackProject project)
        {
            var tempWav = Path.Combine(Path.GetTempPath(), $"wavebench_analyze_{Guid.NewGuid():N}.wav");
            try
            {
                BlockMixdownRenderer.WriteWave(project.Snapshot(), tempWav, CancellationToken.None);
                using var doc = AudioDocument.Load(tempWav);
                return AudioAnalysis.Analyze(doc);
            }
            finally
            {
                try { if (File.Exists(tempWav)) File.Delete(tempWav); } catch { }
            }
        }

        private object ToolAnalyzeAudio(JsonElement args) => McpContent(AnalyzeTarget(args));

        private async Task<object> ToolImportMidi(JsonElement args)
        {
            var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
            if (!File.Exists(path)) throw new FileNotFoundException($"MIDI-Datei nicht gefunden: {path}");

            var (notes, bpm) = MidiFileCodec.Read(path);
            if (!args.TryGetProperty("instrument_name", out var instProp) || string.IsNullOrWhiteSpace(instProp.GetString()))
            {
                return McpContent(new { status = "ok", bpm = Math.Round(bpm, 2), note_count = notes.Count, notes = notes.Take(64) });
            }

            var instrumentName = instProp.GetString()!;
            var catalog = Vst3InstrumentCatalog.LoadCache();
            if (catalog.Count == 0) catalog = Vst3InstrumentCatalog.Scan();
            var descriptor = catalog.FirstOrDefault(i => i.Name.Contains(instrumentName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"VST3-Instrument nicht gefunden: {instrumentName}");

            EnsureProject();
            var startBar = args.TryGetProperty("start_bar", out var sb) ? sb.GetDouble() : 1.0;
            var trackName = args.TryGetProperty("track_name", out var tn) ? tn.GetString() : Path.GetFileNameWithoutExtension(path);
            var outPath = Path.Combine(Path.GetTempPath(), $"WaveBench_Midi_{Guid.NewGuid():N}.wav");

            var renderedSamples = await Task.Run(() =>
            {
                var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
                var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                using var plugin = module.CreatePlugin(classInfo, _currentProject!.SampleRate, 512);
                var totalSec = (float)(notes.Count > 0 ? notes.Max(n => n.StartSeconds + n.DurationSeconds) + 1.0 : 2.0);
                return Vst3OfflineRenderer.RenderInstrumentNotes(plugin, _currentProject.SampleRate, notes, totalSec);
            }).ConfigureAwait(false);
            using var doc = AudioDocument.FromSamples(renderedSamples, 2, _currentProject!.SampleRate, Path.GetFileName(outPath));
            doc.SaveAsWave(outPath);
            var loaded = AudioDocument.Load(outPath);
            _loadedDocuments[outPath] = loaded;

            var track = _currentProject!.AddEmptyTrack();
            track.Name = trackName ?? descriptor.DisplayName;
            track.Instrument = descriptor;
            track.InstrumentBpm = bpm;
            track.InstrumentCustomNotes = JsonSerializer.Serialize(notes, _jsonOptions);
            track.SetClip(loaded, Math.Max(0, (long)Math.Round(Math.Max(0, startBar - 1.0) * _currentProject.FramesPerBeat * 4.0)));

            return McpContent(new { status = "ok", track_id = track.Id, audio_path = outPath, bpm = Math.Round(bpm, 2), note_count = notes.Count });
        }

        private object ToolExportMidi(JsonElement args)
        {
            var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
            var bpm = args.TryGetProperty("bpm", out var b) ? b.GetDouble() : (_currentProject?.Bpm ?? 120.0);
            IReadOnlyList<MidiNoteEvent> notes = Array.Empty<MidiNoteEvent>();

            if (args.TryGetProperty("track_index", out var ti))
            {
                EnsureProject();
                var idx = ti.GetInt32();
                var track = _currentProject!.Tracks[idx];
                if (!string.IsNullOrWhiteSpace(track.InstrumentCustomNotes))
                    notes = JsonSerializer.Deserialize<List<MidiNoteEvent>>(track.InstrumentCustomNotes, _jsonOptions) ?? new();
            }
            if (notes.Count == 0)
            {
                var beat = 60.0 / bpm;
                notes = [new MidiNoteEvent(36, 0.9f, 0, beat), new MidiNoteEvent(48, 0.85f, beat, beat)];
            }

            MidiFileCodec.Write(path, notes, bpm);
            return McpContent(new { status = "ok", path = Path.GetFullPath(path), bpm, note_count = notes.Count });
        }

        private object ToolSmartEditAudio(JsonElement args)
        {
            var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
            var op = args.GetProperty("operation").GetString()?.ToLowerInvariant() ?? throw new ArgumentException("operation fehlt");
            using var doc = AudioDocument.Load(path);
            doc.EnsureMaterialized();
            var samples = (float[])doc.Samples.Clone();

            switch (op)
            {
                case "detect_silence":
                {
                    var threshold = args.TryGetProperty("threshold_db", out var th) ? th.GetDouble() : -45.0;
                    var regions = SmartAudioEditor.DetectSilenceRegions(samples, doc.Channels, doc.SampleRate, threshold);
                    return McpContent(new { status = "ok", count = regions.Count, regions });
                }
                case "detect_transients":
                {
                    var sens = args.TryGetProperty("sensitivity", out var s) ? s.GetDouble() : 0.35;
                    var transients = SmartAudioEditor.DetectTransients(samples, doc.Channels, doc.SampleRate, sens);
                    return McpContent(new { status = "ok", count = transients.Count, frames = transients });
                }
                case "auto_slice":
                {
                    var sens = args.TryGetProperty("sensitivity", out var s) ? s.GetDouble() : 0.35;
                    var outDir = args.TryGetProperty("output_path", out var opath) ? opath.GetString() : Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "_slices");
                    Directory.CreateDirectory(outDir!);
                    var slices = SmartAudioEditor.SliceAtTransients(samples, doc.Channels, doc.SampleRate, sens);
                    var written = new List<string>();
                    foreach (var slice in slices)
                    {
                        using var sdoc = AudioDocument.FromSamples(slice.Samples, doc.Channels, doc.SampleRate, $"slice_{slice.Index:D3}.wav");
                        var target = Path.Combine(outDir!, $"slice_{slice.Index:D3}.wav");
                        sdoc.SaveAsWave(target);
                        written.Add(target);
                    }
                    return McpContent(new { status = "ok", slice_count = slices.Count, files = written });
                }
                case "crossfade_loop":
                {
                    var cfMs = args.TryGetProperty("crossfade_ms", out var cf) ? cf.GetDouble() : 25.0;
                    var outPath = args.TryGetProperty("output_path", out var opath) ? opath.GetString()! : Path.ChangeExtension(path, null) + "_loop.wav";
                    var looped = SmartAudioEditor.CreateCrossfadeLoop(samples, doc.Channels, (int)(doc.SampleRate * cfMs / 1000.0));
                    using var ldoc = AudioDocument.FromSamples(looped, doc.Channels, doc.SampleRate, Path.GetFileName(outPath));
                    ldoc.SaveAsWave(outPath);
                    return McpContent(new { status = "ok", output_path = outPath });
                }
                case "normalize":
                {
                    var targetDb = args.TryGetProperty("target_peak_db", out var tp) ? tp.GetDouble() : -1.0;
                    var outPath = args.TryGetProperty("output_path", out var opath) ? opath.GetString()! : Path.ChangeExtension(path, null) + "_norm.wav";
                    SmartAudioEditor.NormalizeToPeakDb(samples, targetDb);
                    using var ndoc = AudioDocument.FromSamples(samples, doc.Channels, doc.SampleRate, Path.GetFileName(outPath));
                    ndoc.SaveAsWave(outPath);
                    return McpContent(new { status = "ok", output_path = outPath, target_peak_db = targetDb });
                }
                case "analyze_loop":
                {
                    double? manualBpm = args.TryGetProperty("bpm", out var bp) ? bp.GetDouble() : null;
                    long? manualDownbeat = args.TryGetProperty("downbeat_frame", out var db) ? db.GetInt64() : null;
                    var beatsPerBar = args.TryGetProperty("beats_per_bar", out var bpb) ? bpb.GetInt32() : 4;
                    var result = LoopAnalyzer.Analyze(samples, doc.Channels, doc.SampleRate, manualBpm, manualDownbeat, beatsPerBar);
                    return McpContent(new
                    {
                        status = "ok",
                        category = result.Category.ToString(),
                        bpm = result.Bpm,
                        tempo_confidence = result.TempoConfidence,
                        alternative_bpms = result.AlternativeBpms,
                        beats_per_bar = result.BeatsPerBar,
                        downbeat_frame = result.DownbeatFrame,
                        downbeat_ms = result.DownbeatFrame * 1000.0 / doc.SampleRate,
                        phase_confidence = result.PhaseConfidence,
                        estimated_key = result.EstimatedKey,
                        key_confidence = result.KeyConfidence,
                        validation_status = result.ValidationStatus.ToString(),
                        candidates = result.Candidates,
                        notes = result.Notes
                    });
                }
                case "extract_loops":
                {
                    var bars = args.TryGetProperty("bars", out var br) ? br.GetInt32() : 4;
                    double? manualBpm = args.TryGetProperty("bpm", out var bp) ? bp.GetDouble() : null;
                    long? manualDownbeat = args.TryGetProperty("downbeat_frame", out var db) ? db.GetInt64() : null;
                    double? targetBpm = args.TryGetProperty("target_bpm", out var tb) ? tb.GetDouble() : null;
                    var beatsPerBar = args.TryGetProperty("beats_per_bar", out var bpb) ? bpb.GetInt32() : 4;
                    var fadeMs = args.TryGetProperty("crossfade_ms", out var cf) ? cf.GetDouble() : 4.0;
                    var outDir = args.TryGetProperty("output_path", out var opath) ? opath.GetString() : null;

                    var loops = LoopAnalyzer.ExtractAndValidateAllLoops(
                        samples, doc.Channels, doc.SampleRate, bars, manualBpm, manualDownbeat, targetBpm, beatsPerBar, fadeMs);
                    var first = loops[0];

                    var savedPaths = new List<string>();
                    if (!string.IsNullOrWhiteSpace(outDir))
                    {
                        if (outDir.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                        {
                            using var outDoc = AudioDocument.FromSamples(first.StereoSamples, first.Channels, first.SampleRate, Path.GetFileName(outDir));
                            outDoc.SaveAsWave(outDir, 24);
                            savedPaths.Add(outDir);
                        }
                        else
                        {
                            Directory.CreateDirectory(outDir);
                            var baseName = Path.GetFileNameWithoutExtension(path);
                            for (var i = 0; i < loops.Count; i++)
                            {
                                var lp = loops[i];
                                var p = Path.Combine(outDir, $"{baseName}_{lp.TargetBpm:0.##}bpm_{bars}bars_L{i + 1:00}.wav");
                                using var outDoc = AudioDocument.FromSamples(lp.StereoSamples, lp.Channels, lp.SampleRate, Path.GetFileName(p));
                                outDoc.SaveAsWave(p, 24);
                                savedPaths.Add(p);
                            }
                        }
                    }

                    return McpContent(new
                    {
                        status = "ok",
                        loop_count = loops.Count,
                        validated_count = loops.Count(l => l.Validation.Status == LoopValidationStatus.Validated),
                        output_path = savedPaths.FirstOrDefault(),
                        output_paths = savedPaths,
                        bars = first.BarCount,
                        source_bpm = first.SourceBpm,
                        target_bpm = first.TargetBpm,
                        downbeat_frame = first.DownbeatFrame,
                        expected_frames = first.ExpectedFrames,
                        validation = new
                        {
                            status = first.Validation.Status.ToString(),
                            actual_frames = first.Validation.ActualFrames,
                            expected_frames = first.Validation.ExpectedFrames,
                            drift_32_reps_frames = first.Validation.MaxDriftOver32RepsFrames,
                            max_boundary_jump = first.Validation.MaxBoundaryJump,
                            clipping_samples = first.Validation.ClippingSamples,
                            tempo_confidence = first.Validation.TempoConfidence,
                            phase_confidence = first.Validation.PhaseConfidence,
                            issues = first.Validation.Issues
                        },
                        loops = loops.Select((l, idx) => new
                        {
                            index = idx + 1,
                            downbeat_frame = l.DownbeatFrame,
                            validation_status = l.Validation.Status.ToString(),
                            drift_32_reps_frames = l.Validation.MaxDriftOver32RepsFrames,
                            output_path = idx < savedPaths.Count ? savedPaths[idx] : null
                        })
                    });
                }
                case "validate_loop":
                {
                    var bars = args.TryGetProperty("bars", out var br) ? br.GetInt32() : 4;
                    var beatsPerBar = args.TryGetProperty("beats_per_bar", out var bpb) ? bpb.GetInt32() : 4;
                    var analysis = LoopAnalyzer.Analyze(samples, doc.Channels, doc.SampleRate,
                        args.TryGetProperty("bpm", out var bp) ? bp.GetDouble() : null,
                        null, beatsPerBar);
                    var bpm = analysis.Bpm ?? throw new ArgumentException("BPM konnte nicht bestimmt werden; bitte bpm angeben.");
                    var report = LoopAnalyzer.ValidateLoopBuffer(samples, doc.Channels, doc.SampleRate, bpm, beatsPerBar, bars,
                        analysis.TempoConfidence, analysis.PhaseConfidence);
                    return McpContent(new
                    {
                        status = "ok",
                        bpm,
                        bars,
                        validation = new
                        {
                            status = report.Status.ToString(),
                            actual_frames = report.ActualFrames,
                            expected_frames = report.ExpectedFrames,
                            drift_32_reps_frames = report.MaxDriftOver32RepsFrames,
                            max_boundary_jump = report.MaxBoundaryJump,
                            clipping_samples = report.ClippingSamples,
                            tempo_confidence = report.TempoConfidence,
                            phase_confidence = report.PhaseConfidence,
                            issues = report.Issues
                        }
                    });
                }
                default:
                    throw new ArgumentException($"Unbekannte Operation: {op}");
            }
        }

        private async Task<object> ToolSampleFactoryBatch(JsonElement args)
        {
            var action = args.GetProperty("action").GetString()?.ToLowerInvariant() ?? throw new ArgumentException("action fehlt");
            var dir = args.GetProperty("output_directory").GetString() ?? throw new ArgumentException("output_directory fehlt");
            var overwrite = args.TryGetProperty("overwrite", out var ov) && ov.GetBoolean();
            var useLibrary = args.TryGetProperty("use_library", out var ul) && ul.GetBoolean();
            var library = new SampleLibrary(_librarySettings ?? AppSettings.Load().SampleLibrary ?? new());
            if (useLibrary && action != "filter")
            {
                if (!Directory.Exists(library.LocalRoot)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE");
                dir = SampleLibrary.SafePath(library.LocalRoot, "Generated/" + Guid.NewGuid().ToString("N"));
            }

            if (action == "filter")
            {
                var style = args.TryGetProperty("style", out var st) ? st.GetString() : null;
                var role = args.TryGetProperty("role", out var rl) ? rl.GetString() : null;
                double? minBpm = args.TryGetProperty("min_bpm", out var mb) ? mb.GetDouble() : null;
                double? maxBpm = args.TryGetProperty("max_bpm", out var xb) ? xb.GetDouble() : null;
                var key = args.TryGetProperty("key", out var ky) ? ky.GetString() : null;
                var validatedOnly = args.TryGetProperty("validated_only", out var vo) && vo.GetBoolean();
                var matches = SampleFactory.FilterLibrary(dir, style, role, minBpm, maxBpm, key, validatedOnly);
                return McpContent(new { status = "ok", count = matches.Count, entries = matches });
            }

            var jobs = new List<SampleFactoryJob>();
            if (args.TryGetProperty("jobs", out var jobsArr) && jobsArr.ValueKind == JsonValueKind.Array)
            {
                var idx = 0;
                foreach (var j in jobsArr.EnumerateArray())
                {
                    idx++;
                    var id = j.TryGetProperty("id", out var idP) ? idP.GetString() ?? $"job_{idx}" : $"job_{idx}";
                    var inst = j.GetProperty("instrument_name").GetString()!;
                    var fileName = j.GetProperty("output_file_name").GetString()!;
                    var role = j.TryGetProperty("role", out var rP) ? rP.GetString() ?? "synth" : "synth";
                    var style = j.TryGetProperty("style", out var sP) ? sP.GetString() ?? "generic" : "generic";
                    var bpm = j.TryGetProperty("bpm", out var bP) ? bP.GetDouble() : 120.0;
                    var key = j.TryGetProperty("key", out var kP) ? kP.GetString() : null;
                    InstrumentPattern? pat = j.TryGetProperty("pattern", out var pP) && Enum.TryParse<InstrumentPattern>(pP.GetString(), out var parsed) ? parsed : null;
                    jobs.Add(new SampleFactoryJob(id, inst, fileName, role, style, bpm, key, pat));
                }
            }

            if (action == "plan")
            {
                var plan = SampleFactory.BuildPlan(dir, jobs, overwrite);
                return McpContent(new { status = "ok", plan });
            }
            if (action == "execute")
            {
                var rendered = await SampleFactory.ExecuteBatchAsync(dir, jobs, overwrite).ConfigureAwait(false);
                var stored = new List<LibrarySaveResult>();
                if (useLibrary)
                    foreach (var entry in rendered)
                        stored.Add(await library.SaveAsync(Path.Combine(dir, entry.RelativePath), entry.Role, [entry.Style],
                            entry.Bpm, entry.Key, entry.InstrumentName, source: JsonSerializer.SerializeToElement(entry)));
                return McpContent(new { status = "ok", rendered_count = rendered.Count, entries = rendered, library_results = stored });
            }
            throw new ArgumentException($"Unbekannte Aktion: {action}");
        }

        private object ToolGetMusicSkill(JsonElement args)
        {
            var skill = args.TryGetProperty("skill", out var s) ? s.GetString() ?? "list" : "list";
            var baseDir = Path.Combine(AppContext.BaseDirectory, "skills", "music");
            if (!Directory.Exists(baseDir))
                baseDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "skills", "music"));

            if (!Directory.Exists(baseDir))
                throw new DirectoryNotFoundException("Verzeichnis skills/music nicht gefunden.");

            if (skill.Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                var files = Directory.GetFiles(baseDir, "*.md")
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(n => !string.Equals(n, "README", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                return McpContent(new { status = "ok", skills = files });
            }

            var safeName = Path.GetFileNameWithoutExtension(skill);
            var skillPath = Path.Combine(baseDir, safeName + ".md");
            if (!File.Exists(skillPath)) throw new FileNotFoundException($"Skill nicht gefunden: {safeName}");
            return McpContent(new { status = "ok", skill = safeName, markdown = File.ReadAllText(skillPath) });
        }

        private object ToolEvaluateMixQuality(JsonElement args)
        {
            var metrics = AnalyzeTarget(args);
            var genre = args.TryGetProperty("genre", out var g) ? g.GetString() ?? "Italo-Disco" : "Italo-Disco";
            var iteration = args.TryGetProperty("iteration", out var it) ? it.GetInt32() : 1;
            var assessment = CreativeQualityControl.Evaluate(metrics, genre, iteration);
            return McpContent(assessment);
        }

        private void EnsureProject()
        {
            if (!_hasPrivateProject && _mainWindow != null)
            {
                _currentProject = _mainWindow.CurrentMultitrackProject;
            }
            if (_currentProject == null)
                throw new InvalidOperationException("Kein aktives Projekt. Bitte zuerst 'create_project' aufrufen.");
        }

        private static object McpContent(object payload)
        {
            var text = payload is string s ? s : JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = true
            });
            return new
            {
                content = new[] { new { type = "text", text = text } }
            };
        }

        private static bool IsNotification(object? id)
        {
            if (id is null) return true;
            if (id is JsonElement elem)
            {
                return elem.ValueKind == JsonValueKind.Null || elem.ValueKind == JsonValueKind.Undefined;
            }
            if (id is string s) return string.IsNullOrEmpty(s);
            return false;
        }

        private JsonRpcResponse CreateErrorResponse(object? id, int code, string message)
        {
            return new JsonRpcResponse
            {
                Id = id,
                Error = new JsonRpcError { Code = code, Message = message }
            };
        }

        private async Task<object> ToolAuditionInstrumentPresets(JsonElement args)
        {
            var instName = args.GetProperty("instrument_name").GetString() ?? throw new ArgumentException("instrument_name fehlt");
            var cached = LoadOrScanInstruments();
            var descriptor = cached.FirstOrDefault(i => i.Name.Contains(instName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(instName, StringComparison.OrdinalIgnoreCase))
                ?? throw new FileNotFoundException($"Kein VST3-Instrument gefunden, das zu '{instName}' passt.");

            var startIndex = args.TryGetProperty("start_index", out var si) && si.ValueKind == JsonValueKind.Number ? si.GetInt32() : 0;
            var maxPrograms = args.TryGetProperty("max_programs", out var mp) && mp.ValueKind == JsonValueKind.Number ? mp.GetInt32() : 16;
            var includePresets = !args.TryGetProperty("include_vstpresets", out var ip) || ip.GetBoolean();
            var sampleRate = _currentProject?.SampleRate > 0 ? _currentProject.SampleRate : 48000;

            var jobResult = await VstJobRunner.RunAsync(new VstJobRequest
            {
                Kind = "audition_instrument",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SampleRate = sampleRate,
                StartIndex = startIndex,
                MaxPrograms = maxPrograms,
                IncludePresets = includePresets
            });

            if (!jobResult.Success)
            {
                return McpContent(new
                {
                    instrument = descriptor.Name,
                    loadable = false,
                    probe_warning = jobResult.Error ?? $"Auditioning für '{descriptor.Name}' fehlgeschlagen. Bitte ein anderes Instrument wählen.",
                    probed_programs = Array.Empty<object>(),
                    probed_vstpresets = Array.Empty<object>()
                });
            }

            var parsed = JsonSerializer.Deserialize<JsonElement>(jobResult.ResultJson ?? "{}");
            return McpContent(parsed);
        }

        private object ToolListVstEffects(JsonElement args)
        {
            var filter = args.TryGetProperty("filter", out var f) ? f.GetString() : null;
            var category = args.TryGetProperty("category", out var c) ? c.GetString() : null;
            var scan = args.TryGetProperty("scan", out var sc) && sc.ValueKind == JsonValueKind.True;

            var cached = LoadOrScanEffects(scan);
            if (!string.IsNullOrWhiteSpace(filter))
            {
                cached = cached.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.Vendor.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var items = cached.Select(fx =>
            {
                var roles = ClassifyEffectRoles(fx);
                var presets = VstAudioProbe.DiscoverPresets(fx.Name, fx.Vendor, maxResults: 10);
                return new
                {
                    name = fx.Name,
                    vendor = fx.Vendor,
                    displayName = fx.DisplayName,
                    subCategories = fx.SubCategories,
                    role_hints = roles,
                    vstpreset_count = presets.Count,
                    vstpresets_sample = presets.Select(p => new { p.Name, p.Category, p.Path }).ToArray()
                };
            }).Where(item => string.IsNullOrWhiteSpace(category) ||
                             item.role_hints.Any(r => r.Contains(category, StringComparison.OrdinalIgnoreCase))).ToList();

            return McpContent(new
            {
                message = $"Katalog enthaelt {items.Count} VST3-Effekt(e).",
                count = items.Count,
                effects = items
            });
        }

        private async Task<object> ToolAuditionEffect(JsonElement args)
        {
            var effectName = args.GetProperty("effect_name").GetString() ?? throw new ArgumentException("effect_name fehlt");
            var presetPath = args.TryGetProperty("preset_path", out var pp) ? pp.GetString() : null;
            var cached = LoadOrScanEffects();
            var descriptor = cached.FirstOrDefault(i => i.Name.Contains(effectName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(effectName, StringComparison.OrdinalIgnoreCase))
                ?? throw new FileNotFoundException($"Kein VST3-Effekt gefunden, der zu '{effectName}' passt.");

            var sampleRate = _currentProject?.SampleRate > 0 ? _currentProject.SampleRate : 48000;
            var jobResult = await VstJobRunner.RunAsync(new VstJobRequest
            {
                Kind = "audition_effect",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SampleRate = sampleRate,
                PresetPath = presetPath
            });

            if (!jobResult.Success)
            {
                return McpContent(new
                {
                    effect = descriptor.Name,
                    loadable = false,
                    probe_warning = jobResult.Error ?? $"Effekt-Auditioning für '{descriptor.Name}' fehlgeschlagen. Bitte einen anderen Effekt wählen."
                });
            }

            var parsed = JsonSerializer.Deserialize<JsonElement>(jobResult.ResultJson ?? "{}");
            return McpContent(parsed);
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
