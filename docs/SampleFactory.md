# SampleFactory

[Deutsch](SampleFactory-de.md) · [Back to WaveBench Pro](../README.md)

SampleFactory turns your installed VST3 instruments and presets into style-ready sample pools and on-demand continuous MIDI tracks for WaveBench Pro and MCP clients (such as Hermes).

> **Experimental Feature:** SampleFactory is experimental; preset discovery, role classification, and mix profiles are heuristic and output quality varies significantly by third-party VST3 plugin.
>
> **No External Runtime Required:** Preset catalog scanning runs natively in C# (`SampleFactoryCatalogScanner`, reading SQLite read-only via Windows built-in `winsqlite3.dll`). No Python installation is needed.

## Pipeline Overview

```mermaid
flowchart LR
    Scan["Scan (SampleFactoryCatalogScanner)"] --> Match["Match & Role Matrix (SampleFactoryMatcher / SampleRoleMatrix)"]
    Match --> Render["Isolated Render (--vst-batch / --vst-keymap / --vst-midi-track)"]
    Render --> Gate["Quality Gate & Index (preset_index.json / kits_index.json)"]
    Gate --> Mix["Heuristic Mix DSP & LUFS Master (StyleMixDsp)"]
```

## Storage & Architecture

WaveBench Pro separates **audio assets** from **local metadata**:

- **Primary SamplePool (configured via Settings → SamplePool):**
  - `<SamplePool>/<Synth>/<Preset>/<profile>/` — rendered chord and single-note WAV pools with `preset_index.json`
  - `<SamplePool>/Drums/<style_id>/<kit_id>/` — style-shaped drum kits with `preset_index.json` and `kits_index.json` (`default_kit_id`)
  - `<SamplePool>/KeyMap/<VST3>/<kit_name>/raw/` — raw chromatically extracted 73-key snapshots (`C1`–`C7`, MIDI `24`–`96`, including all `#`/`b` semitones) kept as source material for role editing and re-shaping
  - `<SamplePool>/_RenderedTracks/<Project>/<Track>.wav` — continuous MIDI tracks rendered on demand via `render_midi_track`
- **Metadata (`%LOCALAPPDATA%\WaveBenchPro\SampleFactory\`):**
  - `catalog_snapshot.json` & `catalog_meta.json` — delta-scanned preset index (`SampleFactoryCatalogScanner`, pure C#, supporting standard `.vstpreset` files and optional vendor SQLite preset databases, e.g. Arturia, read-only via Windows built-in `winsqlite3.dll`)
  - `styles/*.json` — style blueprints (`schlager_80er`, `italo_disco`, `eurodance`, `techno`, plus custom styles) including optional `mix_profile` DSP defaults
  - `manifests/*_manifest.json` — locked preset selections, suggestions, and default drum kit references
  - `states/*.state` — captured VST3 plugin states for Key-Map kits

No `SamplePool` folder is created in `%LOCALAPPDATA%`. Additional sample directories can be configured under **Settings**.

## Tab 1: Style Libraries

![SampleFactory Style Libraries](images/samplefactory-overview.png)

1. **Silent Delta Scan:** On startup (and via **Scan Catalog**), `SampleFactoryCatalogScanner` checks VST3 directories, standard `.vstpreset` folders, and optional vendor preset adapters (e.g. read-only SQLite catalogs via `winsqlite3.dll`) natively in C#. Unchanged catalogs skip re-indexing via SHA-256 fingerprint.
2. **Non-Destructive Matching:** Each style blueprint defines roles (e.g. `piano_organ`, `pad`, `bass`, `lead`), render profiles (`unique_chords` / `single_notes`), and match rules. Existing rendered or user-locked slots are preserved; higher-scoring matches appear as `Ready (★ Tip)`.
3. **Preview, Alternatives & Octave:** Right-click or use **Preview** (isolated 1-chord/note render), **Choose Alternative…** (top-10 matches plus **Load .vstpreset file…** for external presets), and the per-slot octave/register dropdown (**`C1–C4`**) for drums and synth presets.
4. **Build Missing Samples:** Renders only missing slots using process-isolated child workers (`--vst-batch`, single plugin instance reuse, `buffer_size=512`, `WB_PROGRESS|` streaming, temp files in `%TEMP%`).

Built-in style names, hints, and role labels automatically follow the active UI language (`en` / `de`).

## Tab 2: Key-Map Kits (Experimental)

![SampleFactory Key-Map Kits](images/samplefactory-results-1.png)

Designed for drum and multi-sound VST3 instruments (e.g., drum machines, samplers, or workstations):

1. Select a VST3 plugin (`★` marks detected key-map/drum plugins).
2. Click **Choose Kit in Editor** to open the plugin in an isolated child process (`--vst-capture`) and save its `.state`.
3. Click **Extract Keys** (`--vst-keymap`, `buffer_size=512`, `reset=False`) to slice all semitones (`24`–`96` by default) into `<SamplePool>/KeyMap/<VST3>/kit_YYYYMMDD_HHmmss/raw/`. The kit name resets automatically after extraction so each subsequent capture creates a new subfolder instead of overwriting.
4. Review and adjust roles (`kick`, `snare`, `clap`, `hihat_closed`, `hihat_open`, `crash`, `tom_mid`, `perc`) with per-row preview. Assignments persist in `role_map.json`.
5. Select target styles and click **Build Drum Kits for Styles**:
   - Saves each kit into its own **multi-kit subfolder** under `<SamplePool>/Drums/<style_id>/<instrument>_<kit_name>/` (never overwriting prior kits) and registers `default_kit_id` in `kits_index.json`.
   - Applies style-specific DSP shaping (`eurodance`: kick `+1 st` / max `240 ms` / sat `1.5`, snare `+1.5 st` / max `220 ms` / sat `1.4`, closed hi-hat max `95 ms`; `schlager_80er`: gated reverb `280 ms` on snare/clap; `italo_disco`: gated reverb `210 ms`; `techno`: kick `-2.5 st` / sat `2.1` / LP `4.2 kHz`, tight hi-hats), `-1.0 dBFS` peak normalization, `15 ms` fade-out, and automatic `reverse_crash.wav` for supported styles.
   - Displays a concise summary in the status line; **Open Drums Folder** opens `<SamplePool>/Drums/` directly.

Advanced options (**MIDI Range**, **Slot sec**, **Slice Recorded WAV**, optional **Kit Name**, **Load Extracted Kit**) stay tucked inside the collapsed **Advanced** section.

## On-Demand MIDI-Track Rendering & Style Mix DSP

For expressive musical roles (`bass`, `pad`, `strings`, `brass`, `piano_organ`, `epiano_bell`, `lead`), MCP clients should prefer `render_midi_track` over piecing together One-Shots:

- **Process Isolation:** Runs one short-lived `--vst-midi-track` child process per track/VST3 (`NAudio.Vst3`, preventing multi-plugin `0xC0000005` crashes).
- **Single-Pass Continuous Render:** `buffer_size=512`, `reset=False`, `START_PAD=0.05 s`, full note velocity and sample-accurate `cc_events` (priority: `note_off`, `cc`, `note_on`).
- **Exact Loop Length:** With `loop_exact=true`, trims to exact `total_beats * (60 / bpm)` samples with a `15 ms` fade-out and `-1.0 dBFS` normalization (e.g. `136 BPM`, `128 beats` = exact `2,490,353` frames / `56.4706 s`).
- **Invisible Style Mix DSP (`StyleMixDsp`):** Style blueprints can define `mix_profile` (`target_lufs`, `limiter_ceiling_db`, and per-role `gain_db`, `hpf_hz`, `sidechain_duck_db`, `sidechain_release_ms`, `delay_sync`, `delay_mix`, `reverb_mix`). `render_mixdown` applies K-weighted LUFS mastering (`-12.5` Eurodance, `-13.0` Schlager) with a soft ceiling limiter at `-1.0 dBFS`.

## Known Limits & Experimental Status

- **BetaProfile Flag:** Portable releases are built with `-p:BetaProfile=true` (`BETA_PROFILE` define); SampleFactory remains marked **Experimental** in both the UI header (`SampleFactory (Experimental)`) and documentation.
- **Preset Resolution:** Named preset discovery relies on VST3 `ProgramLists`, standard `.vstpreset` files, or optional vendor SQLite catalogs (e.g., Arturia `db.db3`). For plugins that do not update `CurrentProgram` (e.g. certain DX7/Dexed setups), `VstProgramQuery.ResolveActiveProgramName` inspects embedded XML/JSON metadata in the saved state chunk and tracks the last requested program index; opaque binary formats still fall back to the active list entry or manual preset naming.
- **Heuristic Classification & Mixing:** Auto-assigned drum roles and `mix_profile` DSP defaults (`StyleMixDsp`) are heuristics, not guaranteed club-ready mixes — results vary substantially by plugin, register, and source material.
- **Third-Party Stability:** Live editors and preview hosts run in-process; unstable VST3 plugins can hang or crash their process (offline batch, Key-Map, and MIDI-track renders run in isolated child processes to contain crashes).
- **Audio Layer Decoupling:** `Audio/SampleFactory*.cs`, `Audio/SampleRoleMatrix.cs`, and `Audio/StyleMixDsp.cs` carry no WPF/UI-layer dependencies (`SampleFactoryDecouplingTests`).

## Live Preview Compatibility

`Vst3MultiOutLive` tolerates `kNotImplemented` (`0x80004001`) and `kResultFalse` (`1`) from `setBusArrangements` and `setProcessing` (matching the offline renderer), allowing plugins such as Korg `WAVESTATION` to run cleanly in live preview.

## MCP Workflow

1. `list_style_libraries` — discover configured styles and readiness status.
2. `get_style_library(style_id)` — returns roles (`vst3_path`, `preset_path`, `supports_midi_track_render`, samples), `mix_profile`, `drums` (active default kit), `default_drum_kit`, and **`drum_kits`** (all multi-kit subfolders with `samples` and `shaping`).
3. `place_sample_clips` — place drum/FX One-Shots with exact sub-beat positioning (no integer beat rounding).
4. `render_midi_track` — render complete musical tracks on demand (`clear_existing=true` supported for iterative fixes).
5. `render_mixdown` — exports final WAV and automatically applies the active style's LUFS mastering target.

![Example Result — Eurodance Drums in MultitrackView](images/samplefactory-results-2.png)

## Vendor-Neutral Drum Extraction Pipeline (`--drum-extract`)

To extract large third-party drum collections without coupling the renderer to any specific manufacturer, the pipeline splits **catalog adaptation** from **audio extraction**:

- **Pluggable Vendor Adapters (`Vendors/`):** Convert manufacturer-specific catalog entries into neutral JSONL job plans (schema v1) with stable `plugin_id`, `strategy` (`single_one_shot`, `key_scan_kit`, `loop_tempo_sync`, `manual_review`, `skip`), optional root keys, key-range limits, and `config_hash`. An optional example adapter lives under `Vendors/Arturia/`.
- **Vendor-Blind Orchestrator (`DrumExtractionOrchestrator`):**
  - Preflight check marks missing VST3s/presets (`available: false`) without aborting the batch or deleting existing WAVs.
  - Per-plugin isolated child-process batching (`--vst-batch` for `single_one_shot`, `--vst-keymap` for `key_scan_kit`).
  - Watchdog timeouts and crashes are logged in `quarantine.json` so subsequent runs skip broken plugins automatically.
  - Atomic `.tmp` writes with silence/peak/NaN/Inf validation, trimming, `6 s` max duration cap, `-1.0 dBFS` normalization, `15 ms` fade-out, and SHA-256 `config_hash` idempotency.
  - Outputs to `<SamplePool>/DrumLibrary/<category>/` (plus `drum_extraction_manifest.json` and run logs under `logs/`).
- **CLI usage:** `WaveBenchPro.exe --drum-extract plan|batch1|batch2|batch3|all`.

## Legacy Batch API (`sample_factory_batch` / `search_samples`)

For backwards compatibility with older MCP workflows, `sample_factory_batch` (`plan`, `execute`, `filter`, `inventory`) and `search_samples` remain available. They write `sample_manifest.json`, `sample_index.json`, and `rejected.json` (using `SampleGate` silence/clipping/DC/duplicate checks across the 6 canonical buckets `Bass`, `Pad`, `Keys`, `Lead`, `Pluck`, `Drums`). For new projects, prefer **Style Libraries**, **Key-Map Kits**, and **`render_midi_track`**.
