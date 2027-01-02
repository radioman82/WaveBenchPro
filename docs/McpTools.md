# WaveBench MCP Server – Tool Reference (45 Tools)

WaveBench Pro includes **45** MCP tools (35 core editing/project/VSTi/Audio-Critic tools, 6 filesystem-library tools, and 4 SampleFactory style-library / MIDI-track rendering tools). See [Sample library](SampleLibrary.md) for schemas, errors and safety.

## Configured sample library

- `get_library_status` — Reports settings and filesystem reachability; cloud sync remains unknown.
- `search_library` — Filters persisted samples by category/style/BPM/text, optionally rebuilds metadata from WAVs and ranks operator feedback.
- `load_library_sample` — Hydrates and hash-validates a stable ID into durable local media; optionally reuses `add_clip` for a selected project track.
- `save_library_sample` — Copies a WAV from a configured root into selected library destinations, preserving a local recovery copy and reporting each target separately.
- `get_library_kit` — Reads kit and style JSON with stable sample IDs; incomplete roles stay explicit.
- `update_library_metadata` — Stores operator ratings and versioned tags separately from technical measurements.

`sample_factory_batch` additionally accepts `use_library: true`. `output_directory`
remains required for compatibility, but generation then stages locally and returns
`library_results` for the configured storage targets. Without the flag existing behavior
is retained. Library actions never configure Hermes/9Router or access Google OAuth.

The current release exposes **45** JSON-RPC 2.0 tools over `stdio`
(`WaveBenchPro.exe --mcp`).

### Compact Toolset Profiles (`--toolset`)

For smaller local models (e.g., Qwen/Ollama via Hermes), pass `--toolset` to shrink the advertised `tools/list` schema payload (~70% fewer tokens):

- `--toolset full` *(default)* — all 45 tools (JSON schema payload over `stdio`).
- `--toolset producer` — 15 essential song-building tools (`create_project`, `open_project`, `save_project`, `get_project_summary`, `list_style_libraries`, `get_style_library`, `place_sample_clips`, `render_midi_track`, `render_mixdown`, `critique_audio`, `get_audio_analyzer_status`, `search_library`, `load_library_sample`, `update_track`, `set_track_effects`).
- `--toolset core` — 12 basic project/track/clip/effect tools (7.1 KB JSON, ~1,800 tokens: `create_project`, `open_project`, `save_project`, `get_project_summary`, `checkpoint_project`, `add_track`, `update_track`, `add_clip`, `edit_clip`, `set_track_effects`, `set_master_effects`, `render_mixdown`).

When saving a project over MCP while another live WaveBench Pro GUI process holds its advisory `.wbproj.lock`, `save_project` includes a `gui_lock_warning` field and the GUI prompts to reload on window focus.

## Project & Track Management
- `create_project` — Creates a new multitrack project (`name`, `bpm`, `sample_rate`).
- `open_project` — Opens an existing `.wbproj` project file.
- `save_project` — Saves the active project as `.wbproj` (reference or portable mode).
- `apply_midi_to_template` — Loads a regular `.wbproj` project as a template (never overwriting it), imports a multi-track SMF MIDI file into existing tracks matched by name (preserving all VSTi plugins, presets, effects, volume, pan, and routing; adopting MIDI `SetTempo` as project BPM), saves as a new project at `output_project_path`, and keeps it open.
- `expand_abc_to_midi` — Deterministically expands a standardized ABC score (`.abc` with `%SECTION` markers, chord symbols, and inline `[K:...]` modulations) into a 5-track SMF Type 1 MIDI file (`Drums`, `Bass`, `Chords`, `Pad`, `Lead`) ready for `apply_midi_to_template`.
- `get_project_summary` — Returns JSON summary of BPM, sample rate, tracks, clips, and effects.
- `checkpoint_project` — Creates, lists, or restores transactional in-memory project checkpoints (`save`, `list`, `undo`, `redo`).
- `add_track` — Adds a new audio track (`name`, `gain`, `pan`).
- `update_track` — Updates track properties (`gain`, `pan`, `muted`, `solo`, `name`) on a track.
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
- `get_track_midi_notes` — Reads MIDI notes of a track bar-by-bar with quantization, syllable count, stress markers, pause detection, and Schlager chord candidates (`C`, `Dm`, `Em`, `F`, `G`, `Am`).
- `list_curated_presets` — Lists curated Schlager presets from `preset_catalog.json` (optionally filtered by `category`, including `note_map` for drums).
- `load_vst_preset` — Loads a curated preset from `preset_catalog.json` and its VST3 instrument onto a project track with warmup blocks.
- `sample_factory_batch` — Runs batch sample generation (`plan`, `execute`, `filter`, `inventory` over `preset_inventory.json`), writes `sample_manifest.json`, `sample_index.json`, and `rejected.json` with SHA-256 deduplication and quality gates.
- `search_samples` — Searches a Sample Factory library (`sample_manifest.json`) by `bucket` (`Bass`, `Pad`, `Keys`, `Lead`, `Pluck`, `Drums`), `key`, `register`, `bars`, `min_bpm`/`max_bpm`, `text`, `limit`, and deterministic `random_seed`.

## Analysis, Mixing, Playback & Knowledge
- `scan_samples` — Scans a directory for audio files and metadata (duration, BPM hint, sample rate).
- `analyze_audio` — Technical audio analysis (peak dBFS, RMS dBFS, clipping count, spectral bands/centroid, stereo correlation, tempo estimate with confidence).
- `critique_audio` — Audio-Critic pipeline combining Stage-1 pure C# DSP checks (hygiene, spectral bands, `four_on_the_floor_score`, key/chroma, grid drift, section LUFS delta, optional `compare_stem_path` masking) with optional Stage-2 local CLAP zero-shot tagging (`required_tags` vs. `forbidden_tags`, run `scripts/Setup-AudioCritic.ps1` once) and SHA-256 caching.
- `get_audio_analyzer_status` — Reports available Stage-1 DSP checks, local CLAP worker status, and validated user-provided `audio_models/*.json` manifests (including licenses, warnings, and limitations).
- `render_mixdown` — Renders the active multitrack project offline to 32-bit float stereo WAV.
- `play_project` — Starts or stops playback in GUI foreground mode.
- `get_music_skill` — Loads external genre or production Markdown skills from `skills/music/` (e.g. `italo-disco`, `schlager-discofox`, `synthwave`, `pop`, `house`, `techno`, `hip-hop`, `sound-design-drums`, `arrangement-mixing`, `sample-assembly`).
- `evaluate_mix_quality` — Evaluates a rendered mixdown against technical thresholds and generates a structured quality-control report.
- `audition_instrument_presets` — Offline sound probe across VST3 instrument `ProgramChange` indices and `.vstpreset` files with objective audio role classification (bass, lead/brass, pad, pluck, drums, silent) and ProgramChange effectiveness detection.
- `list_vst_effects` — Lists scanned VST3 effects with `SubCategories` role hints and discovered `.vstpreset` files.
- `audition_effect` — Sends a short dry probe signal offline through a VST3 effect (and optional `.vstpreset`) and classifies its audible impact (reverb/delay tail, dynamics, EQ/filter, modulation/widener, saturation).
- `set_master_effects` — Configures the project master bus effect chain (native and/or VST3 effects) and optional global chain bypass.

## P0-01 clip operation contract

`edit_clip` uses the same ClipOperations service as the sequencer: move, split, trim, stretch, delete, duplicate, replace, parameters and crossfade. Choose track_index and clip_index or clip_id. `start_frame` and `split_frame` use project sample frames; `source_offset_frames` and `source_length_frames` use source sample frames. Trim is now a source window, not a duration factor. Use action=stretch plus duration_scale for tempo stretching. Gain/fades use gain_db, fade_in_ms and fade_out_ms. Crossfade uses fade_out_ms and explicitly positions the next clip.

Results contain operation/target IDs, source/result media versions, scope and status. Clip undo/redo uses ProjectWorkspace. With an attached GUI it runs on its dispatcher and shared project history, preserving the visible view. The complete legacy project/track tool set is not yet migrated to this contract.

`WaveBenchPro.exe --mcp` is headless by default. `--show-ui` explicitly requests an attached window; `--headless` takes precedence. Closing stdin ends the protocol process. No automatic training or paid-provider configuration is needed.

## Style Libraries, Multi-Kit Drums & MIDI-Track Rendering

See [SampleFactory.md](SampleFactory.md) for architecture, storage paths, and DSP details.

| Tool | Description |
| --- | --- |
| `list_style_libraries` | Lists configured style blueprints (`eurodance`, `schlager_80er`, `italo_disco`, `techno`, custom styles), readiness status, and `sample_pool_dir`. |
| `get_style_library` | Returns a style's manifest, `mix_profile`, roles (including `vst3_path`, `preset_path`, `supports_midi_track_render`, and rendered One-Shot maps), `drums` (active default kit), `default_drum_kit`, and `drum_kits` (all built multi-kit drum folders with `samples` and `shaping`). |
| `place_sample_clips` | Places drum/FX One-Shot WAV clips at exact sub-beat positions (`start_beat`, optional `duration_beats`, `gain_db`, `fade_out_ms`). |
| `render_midi_track` | Renders a musical role (`bass`, `pad`, `strings`, `brass`, `piano_organ`, `epiano_bell`, `lead`) on demand as a single-pass continuous MIDI track (`reset=False`, `buffer_size=512`, optional `cc_events`, exact `loop_exact` length) inside an isolated `--vst-midi-track` child process with `mix_profile` DSP. Supports `clear_existing` (default `true`). |

When `render_midi_track` has been used for a style (or `target_lufs` / `limiter_ceiling_db` is passed explicitly), `render_mixdown` applies K-weighted LUFS mastering with a soft ceiling limiter and returns `lufs_before`, `lufs_after`, and `peak_dbfs_after`.

All array parameters in `inputSchema` declare explicit `items` definitions for strict OpenAPI / Vertex AI compatibility.
