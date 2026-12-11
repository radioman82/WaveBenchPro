# WaveBench Pro 0.7.0 — User guide

## Version 0.7.0: instruments, note stop and navigation

Folded project/file panes keep a labelled side tab to reopen them. A permanent
vertical track scrollbar has larger plus/minus controls for track height; the
horizontal zoom remains below the timeline. Stop releases held notes and sustain
and drops old queued MIDI events. Stage-73 V uses a specifically tested realtime
host route for the reproduced live-render crash.

Choose light or dark mode with the toolbar symbols. Ctrl-select multiple clips
to move/copy/paste them together or repeat a bar pattern. Project clip edits return
directly from EditView into the same multitrack placement, with one visible editing
document. The effect editor has the catalogue on the left and the chain on the right.

[Release notes and verification limits](Release-0.7.0.md). The following dated
development sections retain the historical local test context.

## Reduced interface in 0.7.0

This section describes the interface included in 0.7.0. Dated test reports retain
their original development context.

- **Projects** and **Files** are parallel lists on the left. Their **+** buttons open the
  corresponding actions. **−** closes/removes a list entry or a project association while
  retaining original files. Removing used media or populated tracks asks for confirmation;
  project changes support Undo.
- **EditView**, **MultitrackView**, transport, time and stereo meters share the top row.
  Save, Save As and Export are in **File**. Audio hardware and Live MIDI are in **Options**.
  View buttons stay in the same position in both modes.
- The right **VST Browser** searches names/vendors across collapsible Instruments and
  Effects groups. **×** or the top **▣** button completely hides/restores it. Width and
  visibility persist. Toggling preserves playback/recording, cursor, selection and existing
  zoom without loading plugins.
- Drop an instrument onto empty multitrack space or an empty track to add it. Replacing
  an assigned instrument requires confirmation and retains MIDI, audio clips and effects.
  Undo restores the previous plugin state. Populated audio-only tracks reject instruments.
  Click the instrument name to open its editor; use the adjacent arrow to choose another.
  Multiple selection remains available when adding instrument tracks through the picker.
- Drop an effect onto a track or **Master FX** to append it to the relevant chain. Empty
  multitrack space rejects effects. In EditView, effects use the existing selection/file
  processing workflow. Catalog lists do not uninstall plugins.
- Bottom **+ / − Tracks** buttons manage tracks. Track headers expose **M**, **S**, **R**,
  instrument and effects. Expand the header for volume and pan. Horizontal zoom stays at the bottom; the vertical scrollbar and track-height
  zoom controls are on the right of the tracks.

See the [local test report](Reduzierte-Oberflaeche-Testbuild-2026-12-11.md) for automated
and WPF rendering checks. Interactive device/plugin and Windows DPI-switch acceptance
is still pending; see the current [release notes](Release-0.7.0.md).

[Deutsch](UserGuide.de.md) · [AI setup](AI_SETUP.md)

Target: public Windows WAV/WASAPI package, tag `v0.7.0`. `BUILD.json` identifies the
source commit, source tree and executable hashes. The current screenshots show the
actual interface. Complete physical audio/DPI acceptance remains pending; this
guide does not certify every plugin/hardware combination.

### Instrument fixes in the updated local build

The **MIDI input** selector is visible at the top. Closing the plugin editor transfers
its keyboard input to the selected multitrack instrument, which remains playable.
Track **R** starts recording; top **Stop** or **●** finishes the take and keeps both
audio and editable MIDI. R can select a single available input; choose a source first
if several inputs are available. **Options → Refresh MIDI inputs** updates the list.

The plugin editor places MIDI controls at the top and **Close** in a fixed bottom-right
footer. Closing retains sound/preset state on the track. Optional pattern/tempo/render
controls are grouped in an expander; **Render pattern as clip** renders the selected
pattern. Browser instruments can be dropped on empty space or suitable track headers.
See the [local test report](VSTi-Bedienkorrekturen-Testbuild-2026-12-11.md).

### Audio track sample selection

The **Audio** track button and adjacent arrow open audio sample selection for that
track. Set the preferred folder under **Edit → Settings → Sample source folder**.
Existing configured audio folders are available as shortcuts. Multiple samples can
be imported at the cursor with Undo support. Instrument editors and instrument
selection remain specific to instrument tracks.

### Rename a project directly in the list

Select the project, press **F2** or choose **Rename…** from its context menu. The full
name is selected. **Enter** or leaving the editor commits; **Escape** cancels. The
project file stays in the same folder and retains its source/asset links. Pending
edits remain unsaved and their Undo history is retained. Existing targets are never overwritten.

### Current track, file and Master FX controls

- Select a **track header → Delete** to remove the track through the same confirmed,
  undoable command as the minus button. Clip/range deletion and text editing remain separate.
- In Multitrack, **Files +** imports samples and selects the new entry. **−** confirms
  removal of its project placements and closes the entry while preserving original files.
  Undo restores the media entry and placements.
- The meter is up to 50% wider when space permits. Blue/purple instrument/FX buttons
  use white text. The unused Window menu is removed.
- **Edit → Settings** also exposes both VST3 scan commands.
- **Master FX → Edit effect → Live ▶** previews the open effect on a track-mix loop
  from the cursor/selection, capped at 30 seconds. The complete master chain is not
  applied again. Closing stops preview. Existing audio clips are required; physical
  listening/hardware acceptance remains pending.

### Eight current interaction improvements

- EditView hides the project column. Collapse either left column with **‹**, and
  restore it under **View → Project column / File column**.
- Edit a recorded instrument clip through **EditView** or its clip. Only one file is
  visible. Returning to **MultitrackView** adopts edits into the same placement without
  exporting another WAV track. Original media, instrument state and MIDI remain protected.
  Explicit discard remains available; changes still need project saving.
- Effect windows show a searchable catalog on the left and the chain on the right.
  Add explicit selections via **→**, double-click or drag. Order, edit and remove chain
  entries. **Listen** previews the draft, **Stop** restores the committed chain,
  **Apply** commits it. Closing asks about uncommitted changes. No effect is preselected.
- Per-track **×** is restored. Labeled track add/remove actions are separate from
  compact horizontal/vertical zoom groups **↔ / ↕**, using **⊖ / ⊕ / ↺**.
- **Ctrl-click** selects multiple clips. **Ctrl+C/X/V** preserves relative times/tracks.
  Drag a selected group horizontally; cut/paste to move between tracks. The context
  command **Repeat selection as a four-bar pattern** repeats a 4/4 pattern four times,
  useful for kicks on beats 1 and 4.
- Top **☀ / ☾** symbols select the persisted light/dark palette.

See the [local test report](Acht-Bedienungswuensche-Testbuild-2026-12-11.md) for verified
paths and pending physical gesture/hardware/DPI acceptance.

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
