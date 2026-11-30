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

namespace WaveBench.Mcp
{
    public class McpServer : IDisposable
    {
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false
        };

        private readonly MainWindow? _mainWindow;
        private MultitrackProject? _currentProject;
        private readonly Dictionary<string, AudioDocument> _loadedDocuments = new(StringComparer.OrdinalIgnoreCase);

        public McpServer(MainWindow? mainWindow = null)
        {
            _mainWindow = mainWindow;
        }

        public void Dispose()
        {
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();
        }

        public async Task RunAsync()
        {
            var utf8NoBom = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            Console.OutputEncoding = utf8NoBom;
            Console.InputEncoding = utf8NoBom;
            using var writer = new StreamWriter(Console.OpenStandardOutput(), utf8NoBom) { AutoFlush = true };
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
            return new JsonRpcResponse
            {
                Id = request.Id,
                Result = new
                {
                    protocolVersion = "2024-11-05",
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = "WaveBench.Mcp", version = "0.4.0" }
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
                            description = "Liefert alle installierten und gescannten VST3-Instrumente aus dem WaveBench-Katalog.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    filter = new { type = "string", description = "Optionaler Filter fuer Name oder Hersteller" }
                                }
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
                                    output_wav_path = new { type = "string", description = "Optionaler individueller Speicherpfad fuer die WAV-Datei" }
                                },
                                required = new[] { "instrument_name" }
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
                    "scan_samples" => ToolScanSamples(call.Arguments),
                    "create_project" => ToolCreateProject(call.Arguments),
                    "add_track" => ToolAddTrack(call.Arguments),
                    "add_clip" => await ToolAddClip(call.Arguments),
                    "set_track_effects" => ToolSetTrackEffects(call.Arguments),
                    "save_project" => await ToolSaveProject(call.Arguments),
                    "render_mixdown" => await ToolRenderMixdown(call.Arguments),
                    "play_project" => ToolPlayProject(call.Arguments),
                    "get_project_summary" => ToolGetProjectSummary(),
                    "list_instruments" => ToolListInstruments(call.Arguments),
                    "render_instrument_clip" => await ToolRenderInstrumentClip(call.Arguments),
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
            _loadedDocuments.Clear();

            return McpContent($"Projekt '{name}' erstellt (BPM: {bpm}, SampleRate: {sampleRate}, ID: {_currentProject.Id})");
        }

        private object ToolAddTrack(JsonElement args)
        {
            EnsureProject();

            var name = args.GetProperty("name").GetString() ?? "Spur";
            var gain = args.TryGetProperty("gain", out var g) ? g.GetDouble() : 1.0;
            var pan = args.TryGetProperty("pan", out var p) ? p.GetDouble() : 0.0;

            var track = _currentProject!.AddEmptyTrack();
            track.Name = name;
            track.Gain = gain;
            track.Pan = pan;

            return McpContent(new { track_id = track.Id.ToString(), name = track.Name });
        }

        private async Task<object> ToolAddClip(JsonElement args)
        {
            EnsureProject();

            var trackIdStr = args.GetProperty("track_id").GetString() ?? throw new ArgumentException("track_id fehlt");
            var audioPath = args.GetProperty("audio_path").GetString() ?? throw new ArgumentException("audio_path fehlt");
            var startBar = args.GetProperty("start_bar").GetDouble();
            var durationScaleProvided = args.TryGetProperty("duration_scale", out var ds);
            var durationScale = durationScaleProvided ? ds.GetDouble() : 1.0;
            var autoBpmSync = !args.TryGetProperty("auto_bpm_sync", out var abs) || abs.GetBoolean();

            var trackGuid = Guid.Parse(trackIdStr);
            var track = _currentProject!.Tracks.FirstOrDefault(t => t.Id == trackGuid)
                ?? throw new KeyNotFoundException($"Spur mit ID {trackIdStr} nicht gefunden.");

            if (!File.Exists(audioPath)) throw new FileNotFoundException($"Audiodatei nicht gefunden: {audioPath}", audioPath);

            if (!_loadedDocuments.TryGetValue(audioPath, out var doc))
            {
                doc = await Task.Run(() => AudioDocument.Load(audioPath));
                _loadedDocuments[audioPath] = doc;
            }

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

            _mainWindow?.McpAddDocument(doc);
            _mainWindow?.McpRefreshUi();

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
        }

        private object ToolSetTrackEffects(JsonElement args)
        {
            EnsureProject();

            var trackIdStr = args.GetProperty("track_id").GetString() ?? throw new ArgumentException("track_id fehlt");
            var effectsJson = args.GetProperty("effects");

            var trackGuid = Guid.Parse(trackIdStr);
            var track = _currentProject!.Tracks.FirstOrDefault(t => t.Id == trackGuid)
                ?? throw new KeyNotFoundException($"Spur {trackIdStr} nicht gefunden.");

            var slots = new List<TrackEffectSlot>();
            foreach (var eff in effectsJson.EnumerateArray())
            {
                var kindStr = eff.GetProperty("kind").GetString() ?? "Gain";
                var enabled = !eff.TryGetProperty("enabled", out var en) || en.GetBoolean();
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

            track.SetEffects(slots);

            return McpContent(new { track_id = track.Id.ToString(), effect_count = slots.Count });
        }

        private async Task<object> ToolSaveProject(JsonElement args)
        {
            EnsureProject();

            var path = args.GetProperty("file_path").GetString() ?? throw new ArgumentException("file_path fehlt");
            var portable = args.TryGetProperty("portable", out var p) && p.GetBoolean();

            await ProjectStorage.SaveAsync(path, _currentProject!,
                portable ? ProjectSaveMode.Portable : ProjectSaveMode.Reference, CancellationToken.None);

            return McpContent(new { file_path = Path.GetFullPath(path), portable = portable });
        }

        private async Task<object> ToolRenderMixdown(JsonElement args)
        {
            EnsureProject();

            var outputPath = args.GetProperty("output_path").GetString() ?? throw new ArgumentException("output_path fehlt");
            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var startTime = DateTime.UtcNow;

            var frames = await Task.Run(() => _currentProject!.RenderMixdown());
            var renderSeconds = (DateTime.UtcNow - startTime).TotalSeconds;

            var sampleRate = _currentProject!.SampleRate;
            await Task.Run(() =>
            {
                using var writer = new NAudio.Wave.WaveFileWriter(outputPath, NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2));
                writer.WriteSamples(frames, 0, frames.Length);
            });

            var fileSize = new FileInfo(outputPath).Length;
            var audioSeconds = frames.Length / 2.0 / sampleRate;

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

        private object ToolListInstruments(JsonElement args)
        {
            var filter = args.TryGetProperty("filter", out var f) ? f.GetString() : null;
            var cached = Vst3InstrumentCatalog.LoadCache();
            if (!string.IsNullOrWhiteSpace(filter))
            {
                cached = cached.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.Vendor.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var items = cached.Select(i => new
            {
                name = i.Name,
                vendor = i.Vendor,
                displayName = i.DisplayName,
                path = i.Path,
                classId = i.ClassInfo.ClassId,
                subCategories = i.SubCategories
            }).ToList();

            return McpContent(new
            {
                message = $"Katalog enthaelt {items.Count} VST3-Instrument(e).",
                count = items.Count,
                instruments = items
            });
        }

        private async Task<object> ToolRenderInstrumentClip(JsonElement args)
        {
            EnsureProject();

            var instName = args.GetProperty("instrument_name").GetString() ?? throw new ArgumentException("instrument_name fehlt");
            var cached = Vst3InstrumentCatalog.LoadCache();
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
            float[] renderedSamples;
            string patternName;

            using (var module = Vst3Module.Load(descriptor.Path))
            {
                var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                using var plugin = module.CreatePlugin(classInfo, sampleRate, 512);

                if (hasCustomNotes)
                {
                    var noteList = new List<MidiNoteEvent>();
                    double maxEndSeconds = 0;
                    foreach (var n in notesElem.EnumerateArray())
                    {
                        int pitch = n.GetProperty("pitch").GetInt32();
                        float vel = n.TryGetProperty("velocity", out var v) ? (float)v.GetDouble() : 0.8f;
                        double startBeat = n.GetProperty("start_beat").GetDouble();
                        double durBeats = n.TryGetProperty("duration_beats", out var d) ? d.GetDouble() : 1.0;
                        double startSec = startBeat * secondsPerBeat;
                        double durSec = durBeats * secondsPerBeat;
                        noteList.Add(new MidiNoteEvent(pitch, vel, startSec, durSec));
                        if (startSec + durSec > maxEndSeconds) maxEndSeconds = startSec + durSec;
                    }
                    patternName = "CustomMIDI";
                    renderedSamples = await Task.Run(() => Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, noteList, (float)(maxEndSeconds + 1.0)));
                }
                else
                {
                    var pattern = patternStr?.ToLowerInvariant() switch
                    {
                        "chordcmajor" or "chord" => InstrumentPattern.ChordCMajor,
                        "chordaminor" => InstrumentPattern.ChordAMinor,
                        "arpeggio" => InstrumentPattern.Arpeggio120Bpm,
                        "notec2" or "bass" => InstrumentPattern.NoteC2Bass,
                        "notec4" => InstrumentPattern.NoteC4High,
                        "notec3" => InstrumentPattern.NoteC3Mid,
                        _ => InstrumentPattern.Bassline120Bpm
                    };
                    patternName = pattern.ToString();
                    renderedSamples = await Task.Run(() => Vst3OfflineRenderer.RenderInstrumentPattern(plugin, sampleRate, pattern));
                }
            }

            string outPath = args.TryGetProperty("output_wav_path", out var op) && !string.IsNullOrWhiteSpace(op.GetString())
                ? op.GetString()!
                : Path.Combine(Path.GetTempPath(), $"wavebench_{descriptor.Name}_{patternName}_{Guid.NewGuid():N}.wav");

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            var doc = AudioDocument.FromSamples(renderedSamples, 2, sampleRate, Path.GetFileName(outPath));
            doc.SaveAsWave(outPath);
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
                duration_seconds = Math.Round((renderedSamples.Length / 2.0) / sampleRate, 2),
                inserted_into_project = insert,
                track_id = trackId,
                clip_id = clipId
            });
        }

        private void EnsureProject()
        {
            if (_currentProject == null && _mainWindow != null)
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
