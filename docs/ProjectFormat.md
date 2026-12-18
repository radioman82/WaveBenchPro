# WaveBench Project Format (`.wbproj`)

WaveBench Pro stores multitrack projects as UTF-8 JSON. The current format version is **5**. Versions 2, 3, and 4 continue to load and are migrated on the next save. Unknown fields and newer format versions are intentionally rejected so data cannot be silently lost on subsequent saves.

## Guaranteed Fields

- Version 4 added optional clip names (`name`, max 256 characters), colors (`colorHex`, `#RRGGBB`), confirmed source/target tempo (`sourceBpm`, `targetBpm`, 30–300 BPM), and `followProjectTempo` (`false` by default). Tempo following requires both confirmed tempo values; filenames alone do not enable it.
- `name`, `sampleRate`, `bpm`, `beatsPerBar`, and `beatUnit` describe the project. Clip positions are integer `startFrame` values, never BPM-rounded seconds.
- Version 3 added `projectId`, `portable`, `masterEffects`, `masterEffectsBypassed`, `markers`, and `view`: selection, cursor, and viewport in 64-bit frames, horizontal/vertical zoom, loop state, and named project markers. Source and project IDs are preserved across saves. Duplicate JSON fields are rejected.
- `sources` stores stable IDs, path, byte size, and SHA-256. Relative paths stay inside the project folder; external references are stored as absolute paths. URLs, `..` traversal, and modified sources are rejected.
- `tracks` preserves order, ID, name, gain, pan, mute/solo, `effectsBypassed`, and clips (source ID, start frame, stretch factor). Mixer and clip edits are restored non-destructively.
- Each effect chain stores native settings and, for VST3, only class ID, vendor/name, and up to 1 MiB of Base64 state. VST plugins are resolved exclusively against the locally scanned catalog; a project cannot specify arbitrary plugin paths, trigger downloads, or execute code. Missing plugins remain disabled placeholders with their serialized state preserved.

Limits: 4 MiB manifest, 10,000 sources, 1,000 tracks, 100,000 clips, 128 effects per track, sample rate 8–384 kHz, and BPM 30–300. IDs, references, numbers, and Base64 data are validated on load.

## Saving and Sources

**Save Project** writes references to unmodified original files. Edited, recorded, or unnamed sources are stored as 32-bit WAV in `<ProjectName>.assets`. **Save Project As** uses the same safe rule; **Save Portable Project** copies all sources into that asset folder. Assets are written atomically first, then a temporary manifest file replaces the `.wbproj`. On error or cancellation, the previous manifest remains valid.

On open, the entire manifest is validated and all sources are verified by byte size and SHA-256 before replacing the currently open project. If a source is missing or changed, a relink dialog lets you explicitly remap byte-identical originals via size/SHA-256. Invalid files or cancellation leave the active project untouched. A successful relink marks the project dirty until saved. Network/device paths, alternate data streams, and reparse points are not opened automatically as sources. Undo/Redo is preserved for the active session and is not persisted across restarts.

Portable saving uses block-captured audio snapshots and content-addressed WAV assets. Unmodified content is reused, and large WAV files are not loaded completely into RAM for export. On error or cancellation, newly created unpublished assets are cleaned up. Existing assets are not aggressively deleted while open documents or undo history may still reference them. Project path, save mode, and dirty state are updated only after the manifest commit succeeds.

## Recovery

Autosave writes separate portable generations under `%LOCALAPPDATA%/WaveBenchPro/Recovery`. When starting without an explicit file, or via **Project → Recover Project**, you can choose Restore, Discard, or Later. Restoring never overwrites an original file and leaves the recovered project unsaved. Three unopened generations per project are retained; actively restored generations remain protected until the editor closes. Recovery data is cleared only on explicit manual save or discard. Corrupted newer generations do not prevent finding an older valid generation.

## Openable Example

[`docs/examples/example.wbproj`](examples/example.wbproj) and its companion `silence.wav` form a synthetic project accepted by the loader. Both files must stay together.

## Source Windows (Format 5)

Clip `sourceOffsetFrames` and `sourceLengthFrames` describe a non-destructive sample window in the referenced source. Missing length means the remaining source. The loader, prepared playback, block export, waveform preview, and history all use the same validated window. Formats 2–4 load and upgrade on save; earlier versions reject format 5. Splitting creates a new rendered dry media version, separate from edge trim. Missing instruments keep their serialized identity as well as state and MIDI.
