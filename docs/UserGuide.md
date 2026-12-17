# WaveBench Pro 0.7.0 — User guide

## Beta 0.7.1 – Bedienungskorrekturen

Stop springt immer an den Anfang. Pause hält die Cursorposition; Play setzt fort.
Die Dateiliste zeigt im Mehrspurmodus standardmäßig nur verwendete Medien. Diese
Bereinigung lässt sich in Einstellungen abschalten. Originaldateien bleiben erhalten.
Dateiaktionen und die Rückkehr aus EditView übernehmen die Clipbearbeitung direkt.
„Leere Audiospur“ und „Audiosamples hinzufügen“ sind getrennt beschriftet. Der Import
unterstützt jetzt auch MP3, FLAC und OGG; ASIO bleibt deaktiviert.
The **+ under Files** adds each selected sample to its own new track, even when
another track was selected beforehand. Use that track's import action to insert
audio into a specific existing track.
Strg+A wählt im Mehrspurfenster alle Clips und in der Dateiliste alle Einträge;
mehrere Dateien lassen sich gemeinsam auf eine Spur/freie Fläche ziehen.
„Alle M“ und „Alle S“ schalten sämtliche Spuren gemeinsam; Undo nimmt den Schritt zurück.
Noch eine Beta, keine Freigabe für professionelle Produktion.

## EditView files and effects – current test build

- Select a file in the left **Files** list and press **F2**, or right-click and choose
  **Rename**. Saved files are renamed in their current folder while keeping their format and
  audio data. Unsaved documents receive a new working name.
- Select multiple entries with Ctrl/Shift-click and choose the **→** button below the Files list.
  Each selected file becomes its own new audio track. One project Undo removes the imported
  tracks together; source files remain on disk.
- A VST3 effect applied in EditView is rendered into the active file. The strip below the
  filename identifies the effect. **Remove effect** undoes that effect step; undo newer edits
  first if needed. Redo restores it. Other open files are not changed.
- The **↶ / ↷** buttons sit beside the transport controls at the top. They operate on the active
  EditView file or multitrack project. The Play button is marked in red.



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
  Save, Save As and Export are in **Datei**. Audio hardware and Live MIDI are in **Werkzeuge**.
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
if several inputs are available. **Werkzeuge → MIDI-Eingänge aktualisieren** updates the list.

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
3. Open Tools → Audio hardware (`Werkzeuge → Audio-Hardware…`), select output
   and input separately, and confirm. Start with WASAPI Shared.
4. Open a WAV and play briefly; check meter and output volume.

The runtime is included. VST3 plugins and MIDI hardware are supplied separately.
Compressed formats and ASIO are disabled in the public package. The full development
profile has additional formats; those are outside this guide.

## 02 — Interface

The menu bar is grouped by task. A disabled command is unavailable for the current
view or selection. Hovering a command shows a short explanation in the status bar.

### Menu reference

- **Datei (File)** – create, open and revisit individual audio documents. Save, Save As
  and Export apply to the active EditView document. Batch conversion processes several
  files; Close closes the active document and Exit closes the application. Manage
  multitrack projects under **Projekt (Project)**.
- **Bearbeiten (Edit)** – Undo/Redo for the active view; Cut, Copy, Paste and Delete
  for the current selection. EditView works on an audio selection/cursor; MultitrackView
  works on selected clips or tracks. Insert Silence, Replace Selection with Silence,
  New from Selection, Split at Cursor and Keep Selection modify audio or placement.
  Precise Selection and Restore Last Selection help with exact ranges. Select All acts
  on the focused area.
- **Projekt (Project)** – create, open, recover and save multitrack projects. Save Project
  Portable bundles the required project media for transfer. Project Metadata displays
  project data; Master Effect Chain processes the mix bus. Listen to Mixdown renders a
  temporary full mix; Export Mixdown as WAV writes it to disk. These commands are
  available in MultitrackView.
- **Ansicht (View)** – show/hide the project and file panes independently. Zoom, Markers
  and Display groups horizontal/vertical zoom, zoom to selection, previous zoom and full
  view; marker navigation; spectrogram and stereo meter. Light/Dark Surface changes the
  colour scheme. The EditView/MultitrackView buttons remain above the transport.
- Clicking a project file in EditView preserves its position in the file list and document tabs.
- In MultitrackView, the Files pane shows project media at the top and places independent EditView files in the collapsed-by-default **Weitere geöffnete Dateien (nicht im Projekt)** section below, ready to drag into tracks when needed.
- **Effekte (Effects)** – context-sensitive to the active view:
  - In EditView: **Effektkette (Native & VST3)…** (also directly accessible via the **Effekte…** button at the top right of EditView) as well as selection-based processing with Amplitude (Gain, Normalize, fades, polarity, reverse, DC offset), Filters (high/low pass, equalizer) and Dynamics (compressor, peak clipper). Noise Reduction is currently unavailable.
  - In MultitrackView: **Spur-Effektkette…** for the selected track, **Projekt-Master-Effekte…** for the mix bus, and **Ausgewählten Clip in EditView bearbeiten…** (track and master effects remain available on each track and under **Projekt → Master-Effektkette**).
- **Werkzeuge (Tools)** – Audio Analysis, automatic sample detection, Sample Library and
  Sample Factory. Under VST Management, toggle the right-hand browser with **VST3-Effektbrowser anzeigen** (focuses the search field when opened) or rescan effects/instruments.
  Audio Hardware selects inputs/outputs and settings; Refresh MIDI Inputs detects
  keyboards again; Settings contains folders, scan paths, file-list filtering and the optional experimental multitrack block playback with buffer size. KI / MCP Server configures compatible clients.
- **Hilfe (Help)** – Bedienübersicht gives a short guide to views, saving, transport and
  shortcuts; Info zu WaveBench Pro shows version information.

Key shortcuts: **Ctrl+O** routes audio or a project according to the active view;
**Ctrl+S** and **Ctrl+Shift+S** save the active document/project; **Ctrl+E** exports
audio or the project mix; **F2/Shift+F2** go to the next/previous marker; **Ctrl+R**
starts/stops recording; Space starts or pauses playback. See [Keyboard and context menus](#13--keyboard-and-context-menus) for selection and clip shortcuts.

![WaveBench Pro studio with menu bar, project/file panes and multitrack view](images/studio-light-0.7.0.png)

More views: [EditView](images/editview-light-0.7.0.png) ·
[dark multitrack studio](images/studio-dark-0.7.0.png) ·
[effect chain](images/effects-dark-0.7.0.png) ·
[instrument track and VSTi](images/vsti.png).
See all seven menus in the [menu screenshot gallery](Menu-Screenshots.md).

The stereo meter shows peak/RMS and clipping, not a loudness guarantee.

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

1. Select the actual input in `Werkzeuge → Audio-Hardware…` and check its level.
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

WaveBench works without AI. Use `Werkzeuge → KI / MCP-Server` for client setup or follow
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


### Applying an EditView effect chain

Drag an effect from the VST browser into the EditView or open **Add effects…**. The effect is queued first. Add more effects in the rack, then reorder, disable, edit or remove individual draft slots. **Listen** plays a temporary rendered preview.

**Apply** renders the active chain to the selection, or to the whole file when nothing is selected. The complete chain is one audio Undo step. Use **Undo** to remove the rendered sound. The status line shows queued and rendered chain names; these are session notes and are not stored in WAV metadata.


### beta.12: VST live preview and retained effect slots

In a VST editor opened from the EditView rack, **Live** now loops the current EditView range through that same plugin instance, so parameter changes can be auditioned immediately. Toggle **Live** again or close the plugin editor to stop.

Applied effect slots remain visible when you reopen the rack. WaveBench will not apply those already-rendered slots a second time; newly appended slots are rendered as one additional Undo step. To change or remove an already-rendered effect, Undo its render first, edit the retained chain, then Apply again. Undo/Redo now sit farther right in the top row beside the meter, with hooked arrows distinct from the loop symbol.
\n\n### beta.13: Toolbar and file actions\n\nUndo and Redo remain beside the transport controls, just to the right of Loop. Their text labels distinguish them from the loop symbol. The EditView control now reads **Edit effect chain**. The file-pane footer order is **+**, **−**, then a colored transfer arrow.\n\n**+ Track** creates an empty audio or instrument track. Add audio samples through **+ File**; in MultitrackView, each selected sample is imported to its own audio track.\n