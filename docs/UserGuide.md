# WaveBench Pro 0.6.2 — User guide

[Deutsch](UserGuide.de.md) · [AI setup](AI_SETUP.md)

Target: public Windows WAV/WASAPI package, tag `v0.6.2`, commit
`e5b5853ea4860665b05f715e0d401f572f93c2f7`. German interface labels appear
in parentheses. Release EXE hashes were checked against `BUILD.json` on 10 December
2026. A complete operator walkthrough and current screenshots remain pending in the
[acceptance matrix](Handbuch-Abnahmematrix-0.6.2.md). This guide does not certify
all plugin/hardware combinations.

## 01 — Installation and first start

Goal: start the portable application and select your devices.

1. Extract the entire `WaveBenchPro-0.6.2-win-x64.zip` to a writable folder.
2. Start `WaveBenchPro.exe`; keep the accompanying files together.
3. Open Options → Audio hardware (`Optionen → Audio-Hardware...`), select output
   and input separately, and confirm. Start with WASAPI Shared.
4. Open a WAV and play briefly; check meter and output volume.

The runtime is included. VST3 plugins and MIDI hardware are supplied separately.
Compressed formats and ASIO are disabled in the public package. The full development
profile has additional formats; those are outside this guide.

## 02 — Interface

The menu bar groups file, edit, view, effects, recording, analysis and options.
Toolbar icons have tooltips. Transport order: beginning, play, stop, end, record,
loop. The stereo meter shows peak/RMS and clipping, not a loudness guarantee.

The left organizer retains horizontal project/file/effect/instrument categories.
A file is a source; a multitrack clip is a placement. Use **Edit View** for one
audio document and **Multitrack View** for a project. The context display identifies
the document or project/track/clip. Start, End and Duration (`Start`, `Ende`, `Dauer`)
describe a selection; use the precise-selection dialog for numeric input.

## 03 — EditView

Goal: remove a section and keep the original.

1. In **Edit View**, use File → Open audio (`Datei → Audiodatei öffnen...`) or Ctrl+O.
2. Drag over the waveform, or use `Bearbeiten → Auswahl präzise setzen...` to enter
   exact boundaries. Check Start/End/Duration.
3. Use Cut/Copy/Paste/Delete (`Ausschneiden`, `Kopieren`, `Einfügen`, `Löschen`).
   Undo (`Rückgängig`) reverses changes; Redo (`Wiederholen`) reapplies them.
4. Use File → Save audio as (`Audio speichern unter...`) with a new filename.

Result: a separate edited WAV. Save audio (`Audio speichern`) can replace the source.
Other actions: Insert silence (`Stille einfügen...`), Replace selection with silence
(`Auswahl durch Stille ersetzen`), Split at cursor (`Am Cursor teilen`), Keep selection
(`Auf Auswahl kürzen`), Restore last selection (`Letzte Auswahl wiederherstellen`),
Select all (`Alles auswählen`), and New from selection (`Neu aus Auswahl`). The latter
creates another document; EditView splitting creates separate documents.

View (`Ansicht`) offers horizontal/vertical zoom, Zoom to selection (`Auf Auswahl
zoomen`), Previous zoom (`Vorheriger Zoom`) and Entire file (`Gesamte Datei`). Bottom
+/−/R groups zoom/reset the two axes. Under Markers (`Marker`) add, navigate or remove
markers. Spectrogram (`Spektrogramm`) displays time/frequency, not a live input spectrum.

## 04 — MultitrackView

Goal: directly import two WAVs into a named project.

1. Choose `Datei → Neues Mehrspurprojekt`, enter a name, confirm Create (`Erstellen`).
2. In **Multitrack View**, use Insert audio (`Audio einfügen…`), Ctrl+O, or right-click
   free space → `Audiodatei einfügen…`. Select several WAVs together.
3. Free space creates a track per file at the insertion position; importing onto an
   audio track places the files consecutively on that target.
4. Drag clips to position them; Alt enables beat snapping. Save the project.

Explorer files and organizer sources can be dropped on a lane or free space; the
insertion marker indicates the target. Instrument lanes are not ordinary audio-import
targets. Cancelled project creation leaves the session unchanged. Ctrl+O routes audio
by active view and opens `.wbproj` as a project; do not mix both in one selection.

Track headers offer mute (`Stumm`), solo (`Solo`), FX and ×; expand the arrow for gain/pan.
Multiple solo tracks are possible. Mute and solo exclude each other on one track.
Lane/header context: Insert audio, Add VST instrument (`VST-Instrument hinzufügen…`),
Prepare recording track (`Aufnahmespur vorbereiten`), Add empty track (`Leere Spur
hinzufügen`) and Paste (`Einfügen`).

Clip context: rename (`Umbenennen…`), color (`Clipfarbe`), copy/cut, remove while keeping
the original (`Clip entfernen (Originaldatei behalten)`), split at cursor, edge trim
(`Clipränder trimmen (nichtdestruktiv)…`), crossfade (`Mit folgendem Clip überblenden…`),
gain/fades and tempo. Trim keeps hidden source material. Splitting rendered instrument
audio does not split MIDI notes. Shift-drag marks an editing range on one track;
deleting it leaves a gap. A playback loop alone is not a deletion selection.
Multitrack Undo/Redo uses the project history.

## 05 — VST instruments and MIDI

Goal: record an instrument alongside WAV accompaniment. Prerequisites: compatible
installed VST3, a playable sound, output device and MIDI input.

1. Scan instrument folders through `Effekte → VST3-Instrumente neu scannen`.
2. In the accompaniment project choose `VSTi hinzufügen…` or the lane context's
   Add VST instrument. Select the instrument and confirm Add (`Hinzufügen`).
3. Open it from the track instrument button or double-click the instrument track
   header. Load a playable sound using the plugin interface.
4. Select MIDI input at the top of MultitrackView and try notes. In the instrument dialog, Refresh MIDI (`↻ MIDI`)
   updates devices; All notes off (`Alle Noten aus`) stops stuck notes. Apply/close.
5. Select the instrument track header, position the cursor, press ● and play along with
   the WAV. Press ■ and wait for finalization.
6. Save, close and reopen; check audio, instrument assignment, MIDI and supported sound state.

Live recording captures instrument audio and MIDI events; the waveform grows while
recording. The clip keeps its starting position; after stopping a VSTi recording the
cursor returns to zero. A pattern rendered by the dialog is a separate offline operation.
Plugin state support varies. Generic ProgramChange indices do not prove a sound changed.
HALion in the public release has limitations addressed only in later development code.
A physical-keyboard and listening test is still needed; no universal crackle-free or
keyboard-to-speaker latency guarantee is made.

## 06 — Audio recording

1. Select the actual input in `Optionen → Audio-Hardware...` and check its level.
2. In EditView choose the target document/cursor; in Multitrack use Prepare recording
   track (`Aufnahmespur vorbereiten`) on the intended audio lane.
3. Press ● or `Aufnahme → Aufnahme starten/stoppen`; avoid clipping.
4. Stop, wait for completion and save the audio/project.

Multitrack capture is placed on its prepared target at the starting cursor. Monitoring
and overdub depend on hardware settings: test a short take first. Do not assume pause,
automatic latency correction or punch recording. On input/disk failure, secure the
recovery WAV at the displayed path. See [Audio hardware](AudioHardware.md).

## 07 — Effects

EditView Effects (`Effekte`) process the selection, or the document when no selection
applies. Amplitude (`Amplitude`) offers amplify/normalize, fade in/out, polarity,
reverse and DC removal. Filter (`Filter`) offers high-pass, low-pass and EQ. Dynamics
(`Dynamik`) offers compressor and peak clipper. Noise reduction (`Rauschminderung`)
is disabled in this release.

1. Select the intended document/range or track.
2. For a track click **FX**, select the effect, Add (`Hinzufügen`), configure and confirm.
3. Compare playback and a short export; test individual and chain bypass.

Track effects preserve source files. Rescan effects using `VST3-Effekte neu scannen`.
Plugin GUI/parameters depend on the plugin. Master effects (`Master-Effekte (Mehrspur)...`)
apply to the summed mixdown. Active master VST inserts block playback: bypass/remove
them to play and check the exported result. A peak clipper is not a lookahead loudness
limiter. Save before trying third-party plugins; they can hang/crash.

## 08 — Tempo, samples and loops

1. Enter project BPM and press Enter to set the grid.
2. Use the clip tempo action (`Tempo anpassen (Tonhöhe erhalten)…`) and confirm actual
   source BPM. A filename is a hint, not a verified tempo.
3. Enable Follow project tempo (`Mit Projekttempo dehnen`) for future BPM changes.
   Original tempo (`Originaltempo wiederherstellen`) reverses the adjustment.
4. Listen to timing/boundaries and save. Extreme stretching can create artifacts.

Drag on the ruler to create a playback selection; drag edges/body to resize/move;
double-click the ruler to clear it. Loop repeats only when enabled. Without loop,
multitrack playback stops at the end and rewinds; ordinary manual Stop retains position.

Use `Analyse → Samples automatisch erkennen (1/2/4 Takte)...` for loop analysis.
Check BPM/bar count, inspect proposed boundaries and export. Verify duration and seams:
analysis assists sample-accurate editing. `Datei → Sample Factory...` generates batches:
choose destination, instrument and BPM, then Generate (`Generieren`). Retain WAV manifests.
It does not automatically access proprietary sound databases. `Audioanalyse...` measures audio.

## 09 — Clip editing between views

1. Double-click an audio clip or choose its EditView context action.
2. Verify project/track/clip context and edit the private working copy.
3. Apply and return (`Übernehmen und zurück`) changes that placement; Discard and
   return (`Verwerfen und zurück`) keeps the project audio unchanged.
4. Check restored track/cursor/view. Project Undo reverses an application.

Source files and other placements stay protected. Finish the clip session before opening
another file or recording. Instrument clips expose rendered audio here, with MIDI and
instrument settings still attached to the track. Re-rendering requires a version/discard
decision rather than silently losing an audio edit. Resolve conflicts/save errors first.

## 10 — Projects, assets and recovery

Use File's `Projekt speichern`, `Projekt speichern unter...`, `Projekt öffnen...` and
`Projekt portabel speichern...`. `.wbproj` holds tracks/clips and media references.
Normal saving may reference unchanged WAVs; modified/recorded media become assets.
Portable saving copies all media into the adjacent `.assets` folder: move both together,
then test the copy from another directory.

Missing/changed media trigger relinking and length/hash validation. Cancel preserves
the current project; save successful replacements. `Projekt wiederherstellen...` opens
unresolved recovery generations as modified projects: save explicitly. Recovery does
not replace a consciously saved project. Crash recovery of an open clip copy still
needs practical acceptance. Format v5 is written, v2/v3/v4 are readable; retain backups
before using an older application.

Remove clip removes one placement. Removing a source in the organizer may remove its
project placements after confirmation. Neither deletes the physical original.
Save/discard/cancel prompts protect edits; resolve failed saves before closing.

## 11 — Export

1. In EditView choose `Datei → Exportieren...`.
2. Choose Entire file (`Gesamte Datei`) or Only selection (`Nur Auswahl`), target and
   **16 Bit PCM**, **24 Bit PCM** or **32 Bit Float** WAV quality.
3. Confirm Export (`Exportieren`); reopen and check duration/levels/boundaries.

The export is a copy at the document's rate/channels. This dialog does not offer
arbitrary resampling/channel conversion. **Mixdown als WAV** exports the project
directly; choose a target and wait or Cancel (`Abbrechen`). The ordinary Mixdown
action instead creates an audio document for later export. Public export is WAV only;
RF64 and unlimited RIFF sizes are unsupported. Keep originals before overwriting.

## 12 — Optional AI connection

WaveBench works without AI. Use `Optionen → KI / MCP-Server` for client setup or follow
[AI setup](AI_SETUP.md). `WaveBench.Mcp.exe` and `WaveBenchPro.exe --mcp --headless`
provide background stdio operation; a visible editor can expose its project.

Package-tested sequence: create project → add tracks → insert WAV → save portable →
reopen → read summary. Instrument discovery/rendering and technical analysis do not
guarantee musical quality. Load genre skills, inspect capabilities and use a separate
test project. Do not overwrite valuable projects or publish private samples automatically.
The [sample-library extension](SampleLibrary.md) is later development functionality,
outside public 0.6.2; its separate instructions apply to the test build.

## 13 — Keyboard and context menus

Bindings below apply outside text fields. Practical key acceptance/conflicts are
tracked separately in the matrix.

| Keys | Scope / action |
|---|---|
| Ctrl+N | New audio document |
| Ctrl+O | Active-view audio open/import; project open by type |
| Ctrl+W | Close current document |
| Ctrl+S / Ctrl+Shift+S | Save / Save as: project in Multitrack, audio in EditView |
| Ctrl+E | Export current audio document |
| Ctrl+R | Start/stop recording |
| Ctrl+M | Toggle stereo meter |
| Space / Tab | Active-view transport |
| F2 / Shift+F2 | Next / previous audio-document marker |
| Delete | Edit selection or selected multitrack clip/range |
| Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z | Context Undo / Redo |
| Ctrl+A | Select all in EditView |
| Left / Right | EditView cursor ±1 sample; Ctrl: 100; Shift: extend selection |
| Home / End | EditView beginning/end |
| Alt+drag | Multitrack beat snapping |

Use menu Cut/Copy/Paste; do not assume every binding in both views. Ctrl+Shift+N
is assigned to New from selection but also matches the release's Ctrl+N handler;
use `Datei → Neu aus Auswahl` pending conflict acceptance.
Waveform context actions include open/new, new from selection, split/keep selection,
restore selection/zoom, marker, copy/cut/delete and replace by silence. Lane/clip actions
are in chapter 04. Instrument track actions open the instrument rather than an audio copy.
Disabled actions require valid targets/ranges.

## 14 — Troubleshooting

| Symptom | Action |
|---|---|
| No audio | Check output, system volume, mute/solo, clip content and master VST bypass. |
| MIDI, no sound | Check input, playable sound and channel; All notes off, retry. HALion may need later fixes. |
| Missing plugin | Rescan VST3 folder; check architecture, installation/license; preserve project/audio. |
| Crackles/delay | Test a short simple project, check rate/buffer; try more buffering and record device/driver/plugin details. |
| Missing media | Relink matching files or restore the complete portable assets folder. |
| Capture/disk failure | Secure displayed recovery WAV, free space and verify recovered audio. |
| Slow prepared playback | Experimental mode prepares private renders; wait/cancel. Buffers: 4/8/16 blocks. Disable the experiment to use the other playback path. |

Report version/EXE hash, Windows, hardware/driver, rate/buffer, view, steps and actual/
expected result. Use synthetic examples and remove private paths/recordings/plugin keys.
[Issues](https://github.com/radioman82/WaveBenchPro/issues).
