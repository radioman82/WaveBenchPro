# WaveBench Pro — User Guide

> **Note:** WaveBench Pro is a Windows x64 audio editor and multitrack workstation currently in beta. Test audio hardware, third-party VST3 plugins, and exported files on your system before relying on a project.

WaveBench Pro is organized into two main workspaces—**EditView** for single-file audio editing and **MultitrackView** for arranging, recording, and mixing—plus an optional **AI / MCP** interface. You can switch the UI language live between **German** and **English** under **View → Language / Sprache** (**Ansicht → Sprache / Language**) or in **Settings…** (**Einstellungen…**).

---

## 1. Workspace Overview & Transport Bar

![WaveBench Pro MultitrackView](images/mainmulti.png)

Across the top of the window sits the shared transport and tool bar:

- **View Switcher:** `EditView` and `MultitrackView` switch between single-file editing and the multitrack timeline.
- **Transport Controls:**
  - `|◀` Jump to start of file or project.
  - `▶|` Jump to end.
  - `■` Stop playback (or stop recording) and return to start.
  - `Ⅱ` Pause playback while keeping the current cursor position (`▶` resumes from that position; recording cannot be paused).
  - `▶` Start playback.
  - `●` Start or stop audio/MIDI recording (`Ctrl+R`).
  - `↻` Toggle loop playback.
  - `♩` Toggle the metronome click during multitrack playback and recording.
- **History & Time:** `↶ Undo` and `↷ Redo` step backward/forward in the active context (audio history in EditView, project history in MultitrackView). The time display (`00:00:00.000`) shows the current cursor or playback position.
- **Stereo Level Meter:** Displays left/right output levels in dBFS.
- **MIDI Input:** Selects the MIDI keyboard used to play and record the active VST3 instrument track.
- **Appearance & Browser:** `☀` (Light theme), `☾` (Dark theme), and `▣` (Show/hide the right-hand VST-Browser).

### Sidebars

- **Projects:** Lists open or recent `.wbproj` projects. `+` creates or opens a project; `−` closes/removes the selected project without deleting files from disk. `F2` or right-click renames a project. Collapse with `‹` and reopen via the vertical `▸ Projects` tab.
- **Files:**
  - In **EditView**, lists all open audio documents. Clicking a file activates it while preserving its position in the list and tabs. Selecting multiple files (`Ctrl`/`Shift`) and clicking `→` sends them as separate new audio tracks to MultitrackView.
  - In **MultitrackView**, shows project media at the top. Independent files that are only open in EditView appear below in the collapsed-by-default **Other open files (not in project)** section so you can drag them onto tracks or double-click them to edit in EditView.
  - `+` opens files (in EditView) or imports audio samples as new tracks (in MultitrackView). `−` closes the document (EditView) or removes the source from the project (MultitrackView) without deleting the original file on disk.
- **VST-Browser (right):** Searchable catalog of scanned VST3 instruments (`Instruments`) and VST3 effects (`Effects`). Drag items onto tracks, onto the EditView waveform, or onto `Master FX`.

---

## 2. EditView — Single-File Audio Editing

![WaveBench Pro EditView](images/editview.png)

![WaveBench Pro Effects Chain](images/effects.png)

Use **EditView** to inspect, cut, repair, and process individual audio files.

### Layout & Context Bar
- **Context Header:** Shows whether you are editing an independent file (`Standalone file · <filename>`) or an isolated clip from a project (`Edit clip · <project> · <track>`).
- **`Effects…` Button (top right):** Always accessible in EditView. Opens the two-column effect chain editor containing both built-in effects and scanned VST3 effects.
- **Document Tabs:** Switch between open files, open additional files with `+`, or close a tab with `✕` (`Ctrl+W`).
- **Waveform & Scrollbar:** Click to place the cursor, drag to select a range, right-click for quick edit actions, or use the horizontal zoom and scroll controls at the bottom right.

### Built-in & VST3 Effects in EditView
- **Quick single effects:** Use the **`Effects`** menu (`Amplitude`, `Filters`, `Dynamics`) to apply an operation directly to the active selection (or the entire file if nothing is selected).
- **Combined Effect Chain (`Effects…` or `Effects → Effect Chain (Built-in & VST3)…`):**
  1. Select built-in or VST3 effects on the left and click `→` (or drag them) into the chain on the right.
  2. Reorder with `↑` / `↓`, toggle individual slots, bypass the whole chain with `Bypass Chain`, or open a slot's parameter/plugin window with `Edit…`.
  3. Click `▶ Preview` for a temporary preview, `■ Stop` to stop, or `Apply` to render the entire chain as a single Undo step.

### Editing a Clip from MultitrackView
1. Double-click an audio clip in MultitrackView (or select a project file in EditView).
2. A temporary working copy opens with the **Back to Multitrack** / **Discard Changes** bar at the top.
3. Make your edits and click **Back to Multitrack** (or switch back to MultitrackView) to apply the changes to that clip placement. Original source files remain protected.

---

## 3. MultitrackView — Arranging, Recording & Mixing

Use **MultitrackView** to arrange audio clips, play and record VST3 instruments, and mix tracks.

### Project Header & Track Controls
- **Project Header:** Displays the project name, **BPM** input (press `Enter` to apply), and the **`Master FX`** button (opens the master bus effect chain; also accepts dropped VST3 effects).
- **Global Track Toggles:** `Tracks` `M` and `S` mute or solo all tracks together as a single project Undo step.
- **Track Buttons (bottom left):** `+ Track` adds an empty audio track or opens the instrument picker; `− Track` removes the selected track.
- **Track Header Controls:** Each track provides Play (`▶`), Remove (`×`), Mute (`M`), Solo (`S`), Record-arm (`R`), Quantize (`Q` — left-click snaps to `1/16`, right-click chooses `1/4`, `1/8`, `1/16`, or `1/32` with Undo support), Instrument selector (on instrument tracks), `FX` button (track effect chain), and Volume/Pan sliders.

### Arranging Clips, Plugin Sequencers & Recording
- **Placing Audio:** Drag audio files from the `Files` pane onto an existing track or empty space below to create a new track.
- **Clip Operations:** Drag clips along the bar grid, `Ctrl`-select multiple clips to move/copy/paste together, split at cursor, or duplicate/repeat patterns from the clip context menu.
- **Plugin Sequencer (Host Transport):** For VST3 drum machines, grooveboxes, or arpeggiators with internal step sequencers, choose **Plugin Sequencer (Host Transport, no MIDI notes)** inside the instrument dialog to preview and capture seamless 2-pass loops. When a plugin exposes a `Tempo`/`BPM` parameter, WaveBench Pro automatically syncs the dialog BPM and applies it to empty multitrack projects.
- **Live MIDI & Audio Recording:** Arm a track (`R`) or select an instrument track and choose your keyboard in `MIDI Input`. Press `●` (`Ctrl+R`) to record; the waveform grows live on the timeline and MIDI/audio/plugin state are saved with the project.

---

## 4. SampleFactory (Experimental)

> **Experimental Feature:** SampleFactory is experimental. Preset matching, role classification, and mix profiles are heuristic; output quality varies significantly depending on third-party VST3 plugin behavior.

![WaveBench Pro SampleFactory](images/samplefactory-overview.png)

Open **Tools → Sample Factory…** to turn scanned VST3 presets into style-specific sample pools:

- **Style Libraries:** Select a blueprint (e.g., *Schlager (80s)*, *Italo-Disco*, *Eurodance (90s)*, *Techno*, or custom styles), preview suggested presets, load an external `.vstpreset` file via **Choose Alternative…**, choose the slot octave/register (`C1–C4`), and build only missing samples into your configured `SamplePool`.
- **Key-Map & Multi-Kit Drums:** Capture chromatic 73-key snapshots (`C1–C7`) from multi-sound VST3 plugins into unique `kit_YYYYMMDD_HHmmss` folders, review/adjust role assignments (`kick`, `snare`, `clap`, `hihat_closed`, `hihat_open`, `crash`, …), and build separate style-shaped kits stored alongside `kits_index.json`.
- **On-Demand MIDI Rendering & Mastering:** Via MCP, `render_midi_track` renders continuous single-pass synth tracks with style `mix_profile` DSP defaults, and `render_mixdown` supports K-weighted LUFS mastering with a soft ceiling limiter.
- **Details:** See [SampleFactory.md](SampleFactory.md).

---

## 5. AI / MCP Integration (Optional)

WaveBench Pro runs completely standalone without AI. If you want an AI assistant to inspect or build projects for you, use the built-in **MCP server** integrated directly into `WaveBenchPro.exe --mcp` (strictly local `stdio`, no network port).

1. Open **Tools → AI / MCP Server** and choose your client (**Hermes**, **Codex**, **Antigravity**, **Claude Desktop**, or **Claude Code**), or open **Advanced Settings & Commands…** to copy the command manually.
2. `WaveBenchPro.exe --mcp` starts **headless by default**; pass `--show-ui` to open a new visible studio window owned by that MCP session. It does **not** attach to an already open WaveBench Pro window.
3. Optional music style guides and workflow notes live in `skills/music/`. The built-in **Audio-Critic** tool (`critique_audio`) runs pure C# Stage-1 DSP checks by default and optionally supports a local Stage-2 CLAP worker (set up via `scripts/Setup-AudioCritic.ps1`).
4. Detailed setup instructions are in [AI_SETUP.md](AI_SETUP.md) and the full 42-tool reference is in [McpTools.md](McpTools.md).

---

## 6. Complete Menu Reference

### File
- **Audio Document → New Audio Document** (`Ctrl+N`): Creates a new empty stereo audio document in EditView.
- **Audio Document → Open Audio File…** (`Ctrl+O`): Opens audio files in EditView, or imports them into MultitrackView when MultitrackView is active.
- **Audio Document → Recent Files**: Lists recently opened audio files and projects for quick reopening.
- **Save and Export → Save Audio Document** (`Ctrl+S`, EditView only): Saves changes to the active audio file.
- **Save and Export → Save Audio Document As…** (`Ctrl+Shift+S`, EditView only): Saves the active audio document under a new file name or path.
- **Save and Export → Export Audio Document…** (`Ctrl+E`, EditView only): Exports the active audio document to an output format.
- **Batch Conversion…**: Converts multiple audio files in one batch.
- **Close** (`Ctrl+W`): Closes the active audio document.
- **Exit**: Exits WaveBench Pro.

### Edit
- **Undo**: Undoes the last audio edit (EditView) or project action (MultitrackView).
- **Redo**: Redoes the last undone action.
- **Cut** (`Ctrl+X`): Cuts the selected audio range or selected clips to the clipboard.
- **Copy** (`Ctrl+C`): Copies the selected audio range or selected clips to the clipboard.
- **Paste** (`Ctrl+V`): Pastes clipboard audio at the cursor (EditView) or clips at the playhead/selected track (MultitrackView).
- **Delete** (`Del`): Deletes the selected audio range (EditView) or selected clips/track (MultitrackView).
- **Insert Silence…**: Inserts a specified duration of silence at the cursor in EditView.
- **Silence Selection**: Replaces the current EditView selection with silence.
- **New from Selection** (`Ctrl+Shift+N`): Creates a new audio document from the current EditView selection.
- **Split at Cursor**: Splits the audio or selected clip at the current cursor position.
- **Trim to Selection**: Trims the active EditView document so only the selected range remains.
- **Set Precise Selection…**: Opens a dialog to enter exact start and end positions for the EditView selection.
- **Restore Last Selection**: Restores the previous EditView audio selection.
- **Select All** (`Ctrl+A`): Selects all audio in EditView, all clips in MultitrackView, or all items in a focused file list.

### Project
- **New / Open Project → New Multitrack Project…**: Creates a new empty multitrack project.
- **New / Open Project → Open Project…**: Opens an existing `.wbproj` project file.
- **New / Open Project → Recover Project…**: Restores an available crash/auto-recovery snapshot.
- **Save Project → Save Project** (`Ctrl+S`, MultitrackView only): Saves the `.wbproj` project keeping file references to existing audio on disk.
- **Save Project → Save Project As…** (`Ctrl+Shift+S`, MultitrackView only): Saves the project under a new name/location.
- **Save Project → Save Portable Project…**: Saves the project and copies all required audio media into the project's media folder for backup or transfer to another PC.
- **Project Metadata…** (MultitrackView only): Views and edits project metadata (title, artist, notes, etc.).
- **Audition Mixdown** (MultitrackView only): Temporarily renders and plays the full multitrack mix.
- **Export Mixdown…** (MultitrackView only): Renders and exports the multitrack mix as WAV, MP3, FLAC, OGG, or Opus.

### View
- **Projects Pane**: Shows or hides the left-hand Projects sidebar.
- **Files Pane**: Shows or hides the left-hand Files sidebar.
- **Zoom, Markers & Display → Zoom In Horizontally**: Zooms in horizontally on the waveform or timeline.
- **Zoom, Markers & Display → Zoom Out Horizontally**: Zooms out horizontally.
- **Zoom, Markers & Display → Zoom In Vertically**: Increases vertical waveform/track height.
- **Zoom, Markers & Display → Zoom Out Vertically**: Decreases vertical waveform/track height.
- **Zoom, Markers & Display → Zoom to Selection**: Zooms horizontally to fit the current audio selection.
- **Zoom, Markers & Display → Restore Previous Zoom**: Restores the previous zoom range.
- **Zoom, Markers & Display → Show Full File or Timeline**: Fits the entire audio file or project timeline into view.
- **Zoom, Markers & Display → Markers → Add Marker…**: Adds a marker at the current cursor position.
- **Zoom, Markers & Display → Markers → Next Marker** (`F2`): Moves the cursor to the next marker.
- **Zoom, Markers & Display → Markers → Previous Marker** (`Shift+F2`): Moves the cursor to the previous marker.
- **Zoom, Markers & Display → Markers → Remove Marker at Cursor**: Removes the marker at the cursor position.
- **Zoom, Markers & Display → Markers → Clear All Markers**: Removes all markers from the active document.
- **Zoom, Markers & Display → Spectrogram** (EditView only): Toggles the frequency spectrogram view.
- **Zoom, Markers & Display → Stereo Level Meter** (`Ctrl+M`): Shows or hides the stereo level meter in the top bar.
- **Light Theme**: Switches to the light UI theme.
- **Dark Theme**: Switches to the dark UI theme.
- **Language / Sprache → Deutsch / English**: Switches the application's menus, tooltips, dialogs, and track labels live between German and English and persists the choice.

### Effects

In **EditView**, the following entries are shown:
- **Effect Chain (Built-in & VST3)…**: Opens the combined effect chain editor for built-in and VST3 effects.
- **Amplitude → Gain…**: Changes gain/volume of the selection.
- **Amplitude → Normalize…**: Scales the selection to a target peak level.
- **Amplitude → Fade In**: Applies a fade-in to the selection.
- **Amplitude → Fade Out**: Applies a fade-out to the selection.
- **Amplitude → Invert Polarity**: Inverts the phase/polarity of the selection.
- **Amplitude → Reverse Audio**: Reverses the selection.
- **Amplitude → Remove DC Offset**: Removes DC offset from the selection.
- **Filters → High-Pass…**: Attenuates frequencies below a cutoff frequency.
- **Filters → Low-Pass…**: Attenuates frequencies above a cutoff frequency.
- **Filters → Equalizer…**: Adjusts frequency bands on the selection.
- **Dynamics → Compressor…**: Reduces dynamic range between loud and quiet parts.
- **Dynamics → Peak Clipper…**: Limits short transient peaks.

In **MultitrackView**, the menu switches to multitrack actions:
- **Track Effect Chain…**: Opens the effect chain for the currently selected track.
- **Project Master Effects…**: Opens the master bus effect chain.
- **Edit Selected Clip in EditView…**: Opens the selected clip in EditView for waveform-level editing.

### Tools
- **Audio Analysis…** (EditView only): Analyzes peak, RMS, and signal properties of the active audio.
- **Auto-Detect Samples…** (EditView only): Detects sample boundaries based on the selected bar/tempo grid.
- **Sample Library…**: Manages configured sample folders and library indexing.
- **Sample Factory…**: Opens the 1-click batch sample generator and built-in sample generation tools (with automatic preset scanning).
- **VST Management → Show VST3 Effect Browser**: Toggles the right-hand VST-Browser panel and focuses its search box when opened.
- **VST Management → Rescan VST3 Effects**: Rescans installed VST3 effect plugins.
- **VST Management → Rescan VST3 Instruments**: Rescans installed VST3 instrument plugins.
- **Audio Hardware…**: Configures **WASAPI** (Shared/Exclusive) and **ASIO** output/input devices, sample rate, channel/frame buffers, ASIO control panel, and input monitoring.
- **Refresh MIDI Inputs**: Refreshes the list of connected MIDI input devices.
- **Settings…**: Configures default folders (projects, sample sources, wave files), VST3 plugin scan buttons, hiding unused project files, experimental multitrack block playback with buffer size (`4`, `8`, or `16` blocks), and the UI language (`Deutsch` / `English`).
- **AI / MCP Server → Configure for Hermes / Codex / Antigravity / Claude Desktop / Claude Code**: Configures MCP integration for the chosen AI client.
- **AI / MCP Server → Advanced Settings & Commands…**: Opens the advanced MCP configuration dialog.

### Help
- **Getting Started…**: Opens the first-start Getting Started dialog.
- **Quick Guide**: Displays a concise summary of views, saving, transport, and shortcuts.
- **About WaveBench Pro**: Opens the About & Diagnostics dialog showing version, commit/build, .NET runtime, active audio backends, `crash.log` path, and GitHub Issues link.

---

## 7. Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| `Space` | Play / Pause |
| `Ctrl+N` | New audio document |
| `Ctrl+O` | Open audio file (EditView) or import into project (MultitrackView) |
| `Ctrl+S` | Save active document (EditView) or save project (MultitrackView) |
| `Ctrl+Shift+S` | Save active document/project as |
| `Ctrl+E` | Export active document (EditView) or export mixdown (WAV/MP3/FLAC/OGG/Opus) (MultitrackView) |
| `Ctrl+W` | Close active audio document |
| `Ctrl+R` | Start / Stop recording |
| `Ctrl+Z` / `Ctrl+Y` | Undo / Redo |
| `Ctrl+X` / `Ctrl+C` / `Ctrl+V` | Cut / Copy / Paste |
| `Del` | Delete selection / selected clips or track |
| `Ctrl+Shift+N` | New document from selection |
| `Ctrl+A` | Select all (focused list, waveform, or multitrack clips) |
| `F2` / `Shift+F2` | Next / Previous marker (waveform) · Rename item (when Projects or Files list is focused) |
