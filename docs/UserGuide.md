# WaveBench Pro — User Guide

> **Note:** WaveBench Pro is a Windows x64 audio editor and multitrack workstation currently in beta. Test audio hardware, third-party VST3 plugins, and exported files on your system before relying on a project.

WaveBench Pro is organized into two main workspaces—**EditView** for single-file audio editing and **MultitrackView** for arranging, recording, and mixing—plus an optional **AI / MCP** interface. You can switch the UI language live between **German** and **English** under **View → Language / Sprache** (**Ansicht → Sprache / Language**) or in **Settings…** (**Einstellungen…**).

---

## 1. Workspace Overview & Transport Bar

![WaveBench Pro MultitrackView (Dark Theme)](images/mult11.png)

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
- **MIDI Input (`MIDI-Eingang`):** Selects the MIDI keyboard used to play and record the active VST3 instrument track.
- **Appearance & Browser:** `☀` (Light theme), `☾` (Dark theme), and `▣` (Show/hide the right-hand VST-Browser).

### Sidebars

- **Projects (`Projekte`):** Lists open or recent `.wbproj` projects. `+` creates or opens a project; `−` closes/removes the selected project without deleting files from disk. `F2` or right-click renames a project. Collapse with `‹` and reopen via the vertical `▸ Projekte` tab.
- **Files (`Dateien`):**
  - In **EditView**, lists all open audio documents. Clicking a file activates it while preserving its position in the list and tabs. Selecting multiple files (`Ctrl`/`Shift`) and clicking `→` sends them as separate new audio tracks to MultitrackView.
  - In **MultitrackView**, shows project media at the top. Independent files that are only open in EditView appear below in the collapsed-by-default **Weitere geöffnete Dateien (nicht im Projekt)** section so you can drag them onto tracks or double-click them to edit in EditView.
  - `+` opens files (in EditView) or imports audio samples as new tracks (in MultitrackView). `−` closes the document (EditView) or removes the source from the project (MultitrackView) without deleting the original file on disk.
- **VST-Browser (right):** Searchable catalog of scanned VST3 instruments (`Instrumente`) and VST3 effects (`Effekte`). Drag items onto tracks, onto the EditView waveform, or onto `Master FX`.

---

## 2. EditView — Single-File Audio Editing

![WaveBench Pro EditView (Dark Theme)](images/edit11.png)

![WaveBench Pro EditView with Selection Context Menu](images/editsel1.png)

Use **EditView** to inspect, cut, repair, and process individual audio files.

### Layout & Context Bar
- **Context Header:** Shows whether you are editing an independent file (`Eigenständige Datei · <filename>`) or an isolated clip from a project (`Clip bearbeiten · <project> · <track>`).
- **`Effekte…` Button (top right):** Always accessible in EditView. Opens the two-column effect chain editor containing both built-in effects and scanned VST3 effects.
- **Document Tabs:** Switch between open files, open additional files with `+`, or close a tab with `✕` (`Ctrl+W`).
- **Waveform & Scrollbar:** Click to place the cursor, drag to select a range, right-click for quick edit actions, or use the horizontal zoom and scroll controls at the bottom right.

### Built-in & VST3 Effects in EditView
- **Quick single effects:** Use the **`Effekte`** menu (`Amplitude`, `Filter`, `Dynamik`) to apply an operation directly to the active selection (or the entire file if nothing is selected).
- **Combined Effect Chain (`Effekte…` or `Effekte → Effektkette (Native & VST3)…`):**
  1. Select built-in or VST3 effects on the left and click `→` (or drag them) into the chain on the right.
  2. Reorder with `↑` / `↓`, toggle individual slots, bypass the whole chain with `Kette umgehen`, or open a slot's parameter/plugin window with `Bearbeiten…`.
  3. Click `▶ Anhören` for a temporary preview, `■ Stopp` to stop, or `Übernehmen` to render the entire chain as a single Undo step.

### Editing a Clip from MultitrackView
1. Double-click an audio clip in MultitrackView (or select a project file in EditView).
2. A temporary working copy opens with the **Zurück zu Mehrspur** / **Änderungen verwerfen** bar at the top.
3. Make your edits and click **Zurück zu Mehrspur** (or switch back to MultitrackView) to apply the changes to that clip placement. Original source files remain protected.

---

## 3. MultitrackView — Arranging, Recording & Mixing

![WaveBench Pro MultitrackView (Light Theme)](images/multihell1.png)

Use **MultitrackView** to arrange audio clips, play and record VST3 instruments, and mix tracks.

### Project Header & Track Controls
- **Project Header:** Displays the project name, **BPM** input (press `Enter` to apply), and the **`Master FX`** button (opens the master bus effect chain; also accepts dropped VST3 effects).
- **Global Track Toggles:** `Spuren` `M` and `S` mute or solo all tracks together as a single project Undo step.
- **Track Buttons (bottom left):** `+ Spur` adds an empty audio track or opens the instrument picker; `− Spur` removes the selected track.
- **Track Header Controls:** Each track provides Play (`▶`), Remove (`×`), Mute (`M`), Solo (`S`), Record-arm (`R`), Quantize (`Q` — left-click snaps to `1/16`, right-click chooses `1/4`, `1/8`, `1/16`, or `1/32` with Undo support), Instrument selector (on instrument tracks), `FX` button (track effect chain), and Volume/Pan sliders.

### Arranging Clips & Recording
- **Placing Audio:** Drag audio files from the `Files` pane onto an existing track or empty space below to create a new track.
- **Clip Operations:** Drag clips along the bar grid, `Ctrl`-select multiple clips to move/copy/paste together, split at cursor, or duplicate/repeat patterns from the clip context menu.
- **Live MIDI & Audio Recording:** Arm a track (`R`) or select an instrument track and choose your keyboard in `MIDI-Eingang`. Press `●` (`Ctrl+R`) to record; the waveform grows live on the timeline and MIDI/audio/plugin state are saved with the project.

---

## 4. AI / MCP Integration (Optional)

WaveBench Pro runs completely standalone without AI. If you want an AI assistant to inspect or build projects for you, use the built-in **MCP server** (`WaveBench.Mcp.exe`).

1. Open **Werkzeuge → KI / MCP-Server** and choose your client (**Hermes**, **Codex**, **Antigravity**, **Claude Desktop**, or **Claude Code**), or open **Erweiterte Einstellungen und Befehle…** to copy the command manually.
2. Depending on your workflow, the assistant can either connect to a visible WaveBench studio window or work headless on `.wbproj` files.
3. Optional music style guides and workflow notes are stored in `skills/music/`. Detailed setup instructions are in [AI_SETUP.md](AI_SETUP.md) and the full tool list is in [McpTools.md](McpTools.md).

---

## 5. Complete Menu Reference

### Datei (File)
- **Audiodokument → Neue Audiodatei** (`Ctrl+N`): Creates a new empty stereo audio document in EditView.
- **Audiodokument → Audiodatei öffnen…** (`Ctrl+O`): Opens audio files in EditView, or imports them into MultitrackView when MultitrackView is active.
- **Audiodokument → Zuletzt verwendet**: Lists recently opened audio files and projects for quick reopening.
- **Speichern und Exportieren → Audiodokument speichern** (`Ctrl+S`, EditView only): Saves changes to the active audio file.
- **Speichern und Exportieren → Audiodokument speichern unter…** (`Ctrl+Shift+S`, EditView only): Saves the active audio document under a new file name or path.
- **Speichern und Exportieren → Audiodokument exportieren…** (`Ctrl+E`, EditView only): Exports the active audio document to an output format.
- **Stapelkonvertierung…**: Converts multiple audio files in one batch.
- **Schließen** (`Ctrl+W`): Closes the active audio document.
- **Beenden**: Exits WaveBench Pro.

### Bearbeiten (Edit)
- **Rückgängig**: Undoes the last audio edit (EditView) or project action (MultitrackView).
- **Wiederholen**: Redoes the last undone action.
- **Ausschneiden** (`Ctrl+X`): Cuts the selected audio range or selected clips to the clipboard.
- **Kopieren** (`Ctrl+C`): Copies the selected audio range or selected clips to the clipboard.
- **Einfügen** (`Ctrl+V`): Pastes clipboard audio at the cursor (EditView) or clips at the playhead/selected track (MultitrackView).
- **Löschen** (`Del`): Deletes the selected audio range (EditView) or selected clips/track (MultitrackView).
- **Stille einfügen…**: Inserts a specified duration of silence at the cursor in EditView.
- **Auswahl durch Stille ersetzen**: Replaces the current EditView selection with silence.
- **Neu aus Auswahl** (`Ctrl+Shift+N`): Creates a new audio document from the current EditView selection.
- **Am Cursor teilen**: Splits the audio or selected clip at the current cursor position.
- **Auf Auswahl kürzen**: Trims the active EditView document so only the selected range remains.
- **Auswahl präzise setzen…**: Opens a dialog to enter exact start and end positions for the EditView selection.
- **Letzte Auswahl wiederherstellen**: Restores the previous EditView audio selection.
- **Alles auswählen** (`Ctrl+A`): Selects all audio in EditView, all clips in MultitrackView, or all items in a focused file list.

### Projekt (Project)
- **Projekt neu/öffnen → Neues Mehrspurprojekt…**: Creates a new empty multitrack project.
- **Projekt neu/öffnen → Projekt öffnen…**: Opens an existing `.wbproj` project file.
- **Projekt neu/öffnen → Projekt wiederherstellen…**: Restores an available crash/auto-recovery snapshot.
- **Projekt speichern → Projekt speichern** (`Ctrl+S`, MultitrackView only): Saves the `.wbproj` project keeping file references to existing audio on disk.
- **Projekt speichern → Projekt speichern unter…** (`Ctrl+Shift+S`, MultitrackView only): Saves the project under a new name/location.
- **Projekt speichern → Projekt portabel speichern…**: Saves the project and copies all required audio media into the project's media folder for backup or transfer to another PC.
- **Projekt-Metadaten…** (MultitrackView only): Views and edits project metadata (title, artist, notes, etc.).
- **Mixdown anhören** (MultitrackView only): Temporarily renders and plays the full multitrack mix.
- **Mixdown exportieren…** (MultitrackView only): Renders and exports the multitrack mix as WAV, MP3, FLAC, OGG, or Opus.

### Ansicht (View)
- **Projektspalte**: Shows or hides the left-hand Projects sidebar.
- **Dateispalte**: Shows or hides the left-hand Files sidebar.
- **Zoom, Marker und Anzeige → Horizontal vergrößern**: Zooms in horizontally on the waveform or timeline.
- **Zoom, Marker und Anzeige → Horizontal verkleinern**: Zooms out horizontally.
- **Zoom, Marker und Anzeige → Vertikal vergrößern**: Increases vertical waveform/track height.
- **Zoom, Marker und Anzeige → Vertikal verkleinern**: Decreases vertical waveform/track height.
- **Zoom, Marker und Anzeige → Auf Auswahl zoomen**: Zooms horizontally to fit the current audio selection.
- **Zoom, Marker und Anzeige → Vorherigen Zoom wiederherstellen**: Restores the previous zoom range.
- **Zoom, Marker und Anzeige → Gesamte Datei oder Timeline anzeigen**: Fits the entire audio file or project timeline into view.
- **Zoom, Marker und Anzeige → Marker → Marker setzen…**: Adds a marker at the current cursor position.
- **Zoom, Marker und Anzeige → Marker → Nächster Marker** (`F2`): Moves the cursor to the next marker.
- **Zoom, Marker und Anzeige → Marker → Vorheriger Marker** (`Shift+F2`): Moves the cursor to the previous marker.
- **Zoom, Marker und Anzeige → Marker → Marker am Cursor entfernen**: Removes the marker at the cursor position.
- **Zoom, Marker und Anzeige → Marker → Alle Marker löschen**: Removes all markers from the active document.
- **Zoom, Marker und Anzeige → Spektrogramm** (EditView only): Toggles the frequency spectrogram view.
- **Zoom, Marker und Anzeige → Stereo-Pegelanzeige** (`Ctrl+M`): Shows or hides the stereo level meter in the top bar.
- **Helle Oberfläche** (*Light Theme*): Switches to the light UI theme.
- **Dunkle Oberfläche** (*Dark Theme*): Switches to the dark UI theme.
- **Sprache / Language → Deutsch / English**: Switches the application's menus, tooltips, dialogs, and track labels live between German and English and persists the choice.

### Effekte (Effects)

In **EditView**, the following entries are shown:
- **Effektkette (Native & VST3)…**: Opens the combined effect chain editor for built-in and VST3 effects.
- **Amplitude → Verstärken…**: Changes gain/volume of the selection.
- **Amplitude → Normalisieren…**: Scales the selection to a target peak level.
- **Amplitude → Einblenden**: Applies a fade-in to the selection.
- **Amplitude → Ausblenden**: Applies a fade-out to the selection.
- **Amplitude → Polarität umkehren**: Inverts the phase/polarity of the selection.
- **Amplitude → Audio rückwärts**: Reverses the selection.
- **Amplitude → DC-Offset entfernen**: Removes DC offset from the selection.
- **Filter → Hochpass…**: Attenuates frequencies below a cutoff frequency.
- **Filter → Tiefpass…**: Attenuates frequencies above a cutoff frequency.
- **Filter → Equalizer…**: Adjusts frequency bands on the selection.
- **Dynamik → Kompressor…**: Reduces dynamic range between loud and quiet parts.
- **Dynamik → Peak-Clipper…**: Limits short transient peaks.

In **MultitrackView**, the menu switches to multitrack actions:
- **Spur-Effektkette…**: Opens the effect chain for the currently selected track.
- **Projekt-Master-Effekte…**: Opens the master bus effect chain.
- **Ausgewählten Clip in EditView bearbeiten…**: Opens the selected clip in EditView for waveform-level editing.

### Werkzeuge (Tools)
- **Audioanalyse…** (EditView only): Analyzes peak, RMS, and signal properties of the active audio.
- **Samples automatisch erkennen…** (EditView only): Detects sample boundaries based on the selected bar/tempo grid.
- **Samplebibliothek…**: Manages configured sample folders and library indexing.
- **Sample Factory…**: Opens the built-in sample generation tools.
- **VST-Verwaltung → VST3-Effektbrowser anzeigen**: Toggles the right-hand VST-Browser panel and focuses its search box when opened.
- **VST-Verwaltung → VST3-Effekte neu scannen**: Rescans installed VST3 effect plugins.
- **VST-Verwaltung → VST3-Instrumente neu scannen**: Rescans installed VST3 instrument plugins.
- **Audio-Hardware…** (*Audio Hardware…*): Configures **WASAPI** (Shared/Exclusive) and **ASIO** output/input devices, sample rate, channel/frame buffers, ASIO control panel, and input monitoring.
- **MIDI-Eingänge aktualisieren**: Refreshes the list of connected MIDI input devices.
- **Einstellungen…** (*Settings…*): Configures default folders (projects, sample sources, wave files), VST3 plugin scan buttons, hiding unused project files, experimental multitrack block playback with buffer size (`4`, `8`, or `16` blocks), and the UI language (`Deutsch` / `English`).
- **KI / MCP-Server → Für Hermes / Codex / Antigravity / Claude Desktop / Claude Code einrichten**: Configures MCP integration for the chosen AI client.
- **KI / MCP-Server → Erweiterte Einstellungen und Befehle…**: Opens the advanced MCP configuration dialog.

### Hilfe (Help)
- **Bedienübersicht**: Displays a concise summary of views, saving, transport, and shortcuts.
- **Info zu WaveBench Pro** (*About WaveBench Pro*): Opens the About & Diagnostics dialog showing version, commit/build, .NET runtime, active audio backends, `crash.log` path, and GitHub Issues link.

---

## 6. Keyboard Shortcuts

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
