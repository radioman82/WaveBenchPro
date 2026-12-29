using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WaveBenchPro;
using NAudio.Vst3;
using WaveBenchPro.Mcp;

namespace WaveBench.Mcp
{
    public partial class McpServer
    {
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
                            description = "Renders the active project offline to a WAV file (32-bit float stereo). Pass only_track_name to export an isolated stem (e.g. 'drums.wav') without modifying the project.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    output_path = new { type = "string", description = "Output path (e.g. C:/mixdown.wav)" },
                                    only_track_name = new { type = "string", description = "Optional track name substring filter to export an isolated stem without mutating the project" },
                                    target_lufs = new { type = "number", description = "Optional mastering target LUFS" },
                                    limiter_ceiling_db = new { type = "number", description = "Optional limiter ceiling in dBFS (default -1.0)" }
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
                            description = "Technical audio analysis (peak, RMS, clipping, stereo image, spectrum, signal BPM and key with confidence).",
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
                            name = "critique_audio",
                            description = "Audio-Critic pipeline combining Stage-1 deterministic DSP checks (hygiene, spectral bands, four_on_the_floor_score, role plausibility) with optional Stage-2 local CLAP zero-shot tagging and SHA-256 caching.",
                            inputSchema = new {
                                type = "object",
                                properties = new {
                                    audio_path = new { type = "string", description = "Path to WAV/MP3/FLAC/OGG/Opus file to critique" },
                                    mode = new { type = "string", @enum = new[] { "oneshot", "drums_stem", "music_stem", "master" }, @default = "master" },
                                    expected_role = new { type = "string", description = "Expected role for oneshot/drum checks (e.g. kick, snare, clap, hat_closed, hat_open, eurodance_drums)" },
                                    target_genre = new { type = "string", description = "Optional target genre (e.g. '90s eurodance')" },
                                    target_bpm = new { type = "number", description = "Optional target tempo in BPM" },
                                    required_tags = new { type = "array", items = new { type = "string" }, description = "Expected semantic tags for CLAP scoring" },
                                    forbidden_tags = new { type = "array", items = new { type = "string" }, description = "Excluded semantic tags that trigger failure when dominant" },
                                    enable_audio_llm = new { type = "boolean", @default = false, description = "Optional Stage-3 cloud Audio-LLM check (disabled by default)" }
                                },
                                required = new[] { "audio_path" }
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
                                    start_bar = new { type = "number", description = "Start bar (1-based)", @default = 1.0 }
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
                                    path = new { type = "string", description = "Output path (.mid)" },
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
    }
}