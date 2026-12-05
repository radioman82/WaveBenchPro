# WaveBench MCP Server – Tool Reference (27 Tools)

WaveBench Pro exposes **27** JSON-RPC 2.0 tools over `stdio` (`WaveBenchPro.exe --mcp` or `WaveBench.Mcp.exe`).

## Project & Track Management
- `create_project` — Creates a new multitrack project (`name`, `bpm`, `sample_rate`).
- `open_project` — Opens an existing `.wbproj` project file.
- `save_project` — Saves the active project as `.wbproj` (reference or portable mode).
- `get_project_summary` — Returns JSON summary of BPM, sample rate, tracks, clips, and effects.
- `checkpoint_project` — Creates, lists, or restores transactional in-memory project checkpoints (`create`, `list`, `restore`, `undo`).
- `add_track` — Adds a new audio track (`name`, `gain`, `pan`).
- `update_track` — Updates track properties (`gain`, `pan`, `muted`, `solo`, `name`) or removes a track.
- `set_track_effects` — Configures native and/or VST3 track effect chain (`Gain`, `Equalizer`, `Compressor`, `HighPass`, `LowPass`, `Limiter`, VST3 plugins) and optional `bypass_chain`.

## Clip & Audio Editing
- `add_clip` — Places an audio clip bar-aligned onto a track with optional `auto_bpm_sync`.
- `edit_clip` — Moves, trims, splits, duplicates, replaces, or removes a clip by `clip_id`.
- `smart_edit_audio` — Headless smart editor operations (`detect_silence`, `detect_transients`, `auto_slice`, `crossfade_loop`, `normalize`, `analyze_loop`, `extract_loops`, `validate_loop`).

## VST3 Instruments, MIDI & Sample Factory
- `list_instruments` — Lists scanned VST3 instruments from the WaveBench catalog with role hints (`Synth`, `Keys`, `Drums/Percussion`, `Multi/Workstation`) and optional `role` filter.
- `get_instrument_details` — Inspects a VST3 instrument's exposed `ProgramLists` (presets/patches, highlighting drum/kit programs), controllable parameters, and channel/role metadata.
- `render_instrument_clip` — Renders predefined patterns or custom MIDI notes through a VST3 instrument into WAV (with optional `program_index`, `program_name`, `preset_path`, `parameters`) and optionally inserts it as a track.
- `import_midi` — Imports a Standard MIDI File (`.mid`) into structured note events.
- `export_midi` — Exports note events to a Standard MIDI File (`.mid`).
- `sample_factory_batch` — Runs batch sample generation (`dry_run`, manifests with SHA256, loop validation metadata, tail handling, and `validated_only` library filtering/indexing).

## Analysis, Mixing, Playback & Knowledge
- `scan_samples` — Scans a directory for audio files and metadata (duration, BPM hint, sample rate).
- `analyze_audio` — Technical audio analysis (peak dBFS, RMS dBFS, clipping count, spectral bands/centroid, stereo correlation, tempo estimate with confidence).
- `render_mixdown` — Renders the active multitrack project offline to 32-bit float stereo WAV.
- `play_project` — Starts or stops playback in GUI foreground mode.
- `get_music_skill` — Loads external genre or production Markdown skills from `skills/music/` (e.g. `italo-disco`, `schlager-discofox`, `synthwave`, `pop`, `house`, `techno`, `hip-hop`, `sound-design-drums`, `arrangement-mixing`).
- `evaluate_mix_quality` — Evaluates a rendered mixdown against technical thresholds and generates a structured quality-control report.
- `audition_instrument_presets` — Offline sound probe across VST3 instrument `ProgramChange` indices and `.vstpreset` files with objective audio role classification (bass, lead/brass, pad, pluck, drums, silent) and ProgramChange effectiveness detection.
- `list_vst_effects` — Lists scanned VST3 effects with `SubCategories` role hints and discovered `.vstpreset` files.
- `audition_effect` — Sends a short dry probe signal offline through a VST3 effect (and optional `.vstpreset`) and classifies its audible impact (reverb/delay tail, dynamics, EQ/filter, modulation/widener, saturation).
- `set_master_effects` — Configures the project master bus effect chain (native and/or VST3 effects) and optional global chain bypass.
