# Sample Library

See the [User Guide](UserGuide.md) and [German User Guide](UserGuide-de.md) for general workflow documentation, and [McpTools.md](McpTools.md) for the complete MCP tool reference.

## Configuration and Operation

Open **Tools → Sample Library…** to configure the shared sample library settings used by both the GUI and MCP server:

1. Select an existing **local root** directory and optionally a **filesystem sync root** (e.g., Drive, NAS, OneDrive, or Dropbox folder).
2. Enable the library and choose the save destination: **Local**, **Sync folder**, or **Both**.
3. Optionally set a custom cache path and a per-file transfer size limit (in MiB).
4. Click **Check Paths** to verify filesystem reachability (this checks local filesystem access only; cloud provider sync status remains unknown).
5. Click **Save** to persist the settings into the shared user configuration. No cloud account or credentials are stored in WaveBench Pro.

For isolated testing, set `WAVEBENCH_SETTINGS_PATH` to a separate JSON file before starting the process so production settings stay untouched.

Configured roots appear as quick-access locations in open/save/export dialogs. Audio opened or imported from these roots is materialized locally first; Multitrack drag-and-drop, `Ctrl+O`, and Explorer drops all use the same import path. Projects are never moved into the library automatically.

Both **Sample Factory…** and WAV **Export…** provide an explicit library copy option (off by default). Normal exports remain standalone files, and no recording, plugin, or preset is uploaded automatically.

Locally materialized media under `Available/` is durable and can be referenced directly by projects. **Clear Transfer Cache** removes only inactive transfer leftovers owned by WaveBench Pro—it never deletes library assets, recordings, undo media, or durable project sources. Use **Save Portable Project…** when transferring a project with all its audio assets.

## Directory Layout and Integrity

Existing folders are left untouched. Generated and indexed assets use the following relative paths:

| Relative path | Contents |
|---|---|
| `Samples/Imported/<sha256>.wav` | Content-addressed validated WAV files |
| `Knowledge/InstrumentCatalog/<sha256>.json` | Technical metadata record (schema v1) per content hash |
| `Knowledge/Metadata/<uuid>.json` | Versioned category and tag updates |
| `Knowledge/Experience/<uuid>.json` | Explicit operator ratings and feedback records |
| `DrumKits/*.json` | Drum kits referencing stable sample IDs and missing roles |
| `Knowledge/MusicStyles/*` | Style rule JSON files (no automatic model training) |
| `Recovery/*.wav` | Full local recovery copies for retry/error handling |
| `Available/<sha256>.wav` | Durably materialized local project media |
| `Generated/<uuid>` | Local Sample Factory staging output prior to library copy |

Existing subdirectories such as `Samples/Bass`, `Drums`, `Synths`, `Vocals`, `Effects`, `Instruments`, `Loops`, and `Exports` remain supported in place; rebuilding the index never moves WAV files.

Content identity is based on SHA-256. Identical targets are reused without duplication, whereas differing content at the same destination returns `CONFLICT`. New files are written to a temporary file in the destination folder, validated, and moved into place without overwriting existing content. Base catalog records are immutable; tag updates and operator feedback are appended as new files to avoid silent lost updates.

### Catalog Schema v1

Fields: `id`, `relativePath`, `sha256`, `format`, `bitsPerSample`, `sampleRate`, `channels`, `durationSeconds`, `category`, `styles[]`, `bpm`, `key`, `origin`, `license`, `source`, `analysis`, `schemaVersion`. Unknown values are stored as `null` or `"unknown"`. Technical measurements never overwrite operator ratings.

```json
{
  "id": "<sha256>",
  "relativePath": "Samples/Drums/kick.wav",
  "sha256": "<sha256>",
  "format": "WAV",
  "bitsPerSample": 24,
  "sampleRate": 48000,
  "channels": 2,
  "durationSeconds": 0.6,
  "category": "kick",
  "styles": ["italo-disco"],
  "bpm": null,
  "key": null,
  "origin": "unknown",
  "license": "unknown",
  "schemaVersion": 1
}
```

A drum kit record contains `id`, `style`, `roles` (role to sample ID or `null`), `missing_roles`, and optional `alternatives`, `gain`, `pan`, `velocity_recommendation`, and `choke_groups`. Operator ratings store `sample_id`, `style`, `rating` (`-5` to `+5`), `comment`, `role`, and a UTC timestamp. Search results include feedback records and prioritize positively rated samples.

## MCP Schemas and Examples

The live `tools/list` output of `WaveBenchPro.exe --mcp` is authoritative (**42 tools total**: 32 core editing/project/VSTi/Audio-Critic tools, 6 library tools, and 4 SampleFactory style-library/MIDI-track tools).

All library operations are restricted to configured roots. Path traversal, absolute source paths, alternate data streams (ADS), and symlinks/junctions are rejected.

| Tool | Parameters |
|---|---|
| `get_library_status` | none; returns `enabled`, root reachability/errors, destination, cache status, and `synchronization: "unknown"` |
| `search_library` | optional `category`, `style`, `text`, `min_bpm`, `max_bpm`; `rebuild` (bool) and `root` (`local` / `sync`) to explicitly index WAVs |
| `load_library_sample` | required `id`; optional `insert_into_project` (`false`), `track_index` (0-based, required when inserting), `start_bar` (1-based) |
| `save_library_sample` | required `root`, `relative_path`; optional `category`, `style`, `origin`, `license` |
| `get_library_kit` | optional `id`; omit to list all kits and styles |
| `update_library_metadata` | required `id`; optional `category`, `tags[]`; ratings (`-5`..`5`) require `operator_confirmed: true` with optional `style`, `comment`, `role` |

```json
{"name":"search_library","arguments":{"category":"kick","style":"italo-disco"}}
{"name":"search_library","arguments":{"rebuild":true,"root":"local"}}
{"name":"load_library_sample","arguments":{"id":"<id>","insert_into_project":true,"track_index":0,"start_bar":1}}
{"name":"save_library_sample","arguments":{"root":"local","relative_path":"Generated/new.wav","category":"kick","license":"unknown"}}
{"name":"update_library_metadata","arguments":{"id":"<id>","style":"house","rating":4,"comment":"Operator approved","operator_confirmed":true}}
{"name":"get_library_kit","arguments":{"id":"pilot-italo-disco"}}
```

Only genuine operator feedback may be saved with `operator_confirmed: true`. Tags and category updates can be stored independently. Updates are persisted locally first and atomically copied to the sync root when configured; partial target outcomes are reported individually.

## Sample Factory 2.0 (Inventory, Buckets, Quality Gates & Search)

- **Preset Inventory (`%LOCALAPPDATA%\WaveBenchPro\preset_inventory.json`):** Running a scan via **Tools → Sample Factory…** (or MCP `sample_factory_batch` with `action: "inventory"`) probes VST3 programs and `.vstpreset` files in isolated `--vst-job` workers (including `C2`/`C3`/`C5` register checks). Plugins without exposed programs/presets are marked `unsupported`; crashed workers mark only that instrument `failed`.
- **Six Canonical Buckets (`SampleBuckets`):** `Bass`, `Pad`, `Keys`, `Lead`, `Pluck`, `Drums` — assigned from measured audio classification (`VstAudioProbe`) rather than plugin names.
- **Extended Manifest Fields (`sample_manifest.json`):** Optional, backwards-compatible fields: `bucket`, `programName`, `programIndex`, `presetPath`, `presetHash`, `register`, `bars`, `audioHash`, `tags[]`.
- **Quality Gates & `rejected.json`:** `SampleGate` rejects silence (`< -50 dBFS`), clipping, DC offset, overly short files, single-impulse spikes, audio SHA-256 duplicates, and invalid loop seams (loop roles only; `Drums`/`OneShot` exempt), logging measurements to `rejected.json`.
- **Compact Index & Search:** Writing `sample_manifest.json` automatically generates `sample_index.json` (counts by bucket, instrument, key, and BPM range). The `search_samples` MCP tool filters entries by `bucket`, `key`, `register`, `bars`, `min_bpm`/`max_bpm`, `text`, `limit`, and `random_seed`.

`sample_factory_batch` accepts `use_library: true` to stage locally first and return per-file `library_results`.

## Error Codes and Validation Limits

Errors use the standard MCP format (`isError: true` with a prefixed code): `LIBRARY_DISABLED`, `ROOT_NOT_CONFIGURED`, `ROOT_UNAVAILABLE`, `INVALID_ROOT`, `INVALID_PATH`, `UNSAFE_LINK`, `INVALID_AUDIO`, `INCOMPLETE_FILE`, `HASH_MISMATCH`, `CONFLICT`, `CACHE_LIMIT`, `SAMPLE_UNAVAILABLE`, `SAMPLE_NOT_FOUND`, and `OPERATOR_FEEDBACK_REQUIRED`.

Save operations report `saved_local`, `provided_for_sync_unconfirmed`, `same_target`, `failed`, or `cancelled` independently per destination. `RecoveryPath` preserves the full local copy for retries on partial failure, and failures before staging completes leave the source file unchanged.

Automated tests cover local roots, simulated unreachable sync roots, hash conflicts, duplicates, cancellation, cache locking, portable projects, and feedback reload across restarts. Full cloud-provider desktop validation (mirrored/online-only placeholders, slow sync during playback/recording, real disk exhaustion, and Windows shell dialogs) still requires manual testing on the target environment. Filesystem enumeration conservatively skips reparse directories; select files inside such directories directly when needed. The transfer limit applies per file rather than as a global disk quota.
