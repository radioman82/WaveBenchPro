# User guide

## Project workflows (09A)

The **Datei** menu provides **Neues Mehrspurprojekt**, **Projekt öffnen**, **Projekt speichern**, **Projekt speichern unter**, **Projekt portabel speichern** and **Projekt wiederherstellen**. Save writes a `.wbproj` manifest and required assets. Portable saving copies every source into the adjacent `.assets` directory; move the manifest and that directory together.

When a project source is missing or changed, choose a replacement in the relink dialog. Its recorded length and SHA-256 must match before opening continues. Cancel leaves the current project intact. A relinked project remains modified until saved.

Recovery offers the newest valid unresolved generation for each project. Restore opens a modified project; Save commits it to the chosen project location. Discard resolves the offered recovery, while Later keeps it available. Recovery sources remain protected while the editor owns them.

Saving, opening and recovery report errors without replacing the current project on failure. Cancelling a save preserves the last committed manifest. Save before discarding changes; failed saves or additional edits keep the close/discard operation pending. Project operations require recording and pending audio finalization to finish first.

View selection, cursor, viewport, zoom and loop settings are stored with the project. Version 0.6.2 writes project format v5, including non-destructive clip source windows, names/colors and confirmed tempo settings. Existing v2/v3/v4 projects remain readable. Older applications cannot read v5; keep a copy before opening projects with an older release. Unused asset files may be retained to protect open documents and undo history.

The public WAV-profile package supports WAV import and export. Compressed audio formats and ASIO are disabled in this distribution profile. Descriptions of these features elsewhere apply to the ordinary development build.

The interface currently uses German labels, included below.

## Import and editing

The clip workflow and its development history are described in [Clip workflow](ClipWorkflow.md).

Use **Datei → Öffnen** or **Öffnen** in the organizer. WAVs use block access with background peaks; compressed imports decode into memory and can need substantial RAM.

Drag across the waveform to select audio. **Start**, **Ende** and **Dauer** show selection start, end and length. Cut/copy/paste/delete and undo/redo are under **Bearbeiten**. **Neu aus Auswahl** creates another document from the selected audio.

Bottom **+**, **−**, **R** groups zoom/reset each axis independently.

## Playback and metering

The top play/stop buttons control the active view. Selection playback repeats the marked region. Without a selection, the loop button enables repetition of the playback region.

The transport order is beginning, play, stop, end, record, loop. Stop retains
the audible position during ordinary manual playback stop. At the end of a multitrack
project and after stopping a VSTi recording, the cursor rewinds to 0 without restarting.
Only Loop repeats playback. Beginning/end explicitly reposition the cursor. An existing
EditView selection is preserved. Without a selection, Play resumes from the stopped cursor.

The stereo meter shows peak/RMS, holds peaks and flags clipping. The peak clipper does not provide lookahead limiting or guarantee a streaming-service loudness target.

## Spectrogram

Toggle **Ansicht → Spektrogramm**. This time/frequency view helps locate tonal noise and transients. It represents audio over time, not a live spectrum analyzer. Analysis can take time.

![Spectrogram](images/spectrogram.png)

## Multitrack

Known usability issue: enabled and disabled context-menu text is currently too
similar on the dark theme. The split command works when the cursor is inside the
selected clip, including rendered VSTi audio. See [current to-dos and tests](TODO-und-Testabnahme.md)
for the pending contrast fix and complete acceptance plan. Instrument audio
splitting retains instrument/MIDI data; it does not split MIDI notes.

1. Open sources in the organizer.
2. Switch to **Multitrack View**.
3. Drag a file into a lane. An empty lane creates a track.
4. Drag clips freely; hold Alt while dragging to snap to beats. Enter commits a
   BPM input immediately. A filename does not automatically change source duration
   or project BPM. Confirm source BPM through the clip context menu; enable
   **Mit Projekttempo dehnen** if that clip should follow future project BPM changes.
5. Use the track header: **Stumm** (mute), **Solo**, **FX**, **×** (remove track). Expand the arrow for volume/pan.

Several tracks may be soloed together. Solo clears Stumm on that track, and Stumm clears Solo. If an occupied track is soloed, other tracks are excluded.

Shift-drag on a track to mark a time range. Delete (or the upper delete button)
removes audio in that range on the active track, leaving the gap and later clips
in place. **Entfernen** in the left organizer removes a whole document and its
placements when in multitrack. Without an explicit editing range, Delete removes
the clicked clip. A playback loop alone does not select audio for deletion.
Project undo/redo is available in multitrack; audio undo/redo is used in EditView.

Double-click an audio clip to edit a private copy in EditView. **Übernehmen und
zurück** applies the edit to that placement only; **Verwerfen und zurück**
discards it. Other placements of the same source and later clip positions are
preserved. Finish this session before opening another file or recording. See
[Clip workflow](ClipWorkflow.md) for session, history and media-size limits.

Drag on the timeline ruler to create a selection loop. Drag its edges to resize it or its body to move it. A simple click moves the cursor while preserving the selection. Outside clicks on a selection loop return to its beginning. Double-click the ruler to clear the selection.

**Mixdown als WAV** exports in blocks. Export length follows audible tracks; experimental playback keeps the full timeline so muted long tracks can be enabled live.

Use **Datei → Neues Mehrspurprojekt**, **Projekt öffnen**, **Projekt speichern** or
**Projekt speichern unter** for `.wbproj` files. Unchanged source files remain
references; changed/recorded audio is kept in the project asset folder. Every
two minutes, changed projects get up to three separate recovery generations in
the local WaveBench recovery folder; this never overwrites the consciously
saved project. A failed autosave is shown in the status bar. Details and limits:
[project format](ProjectFormat.md).

## Effects and VST3

In the current development build, WAV mixdown preserves mixed native/VST master
insert order. Active master VST playback is not supported in the existing
playback paths and reports an error; bypass or remove that master insert to play.
Actual plugin parity still needs listening acceptance.

Click **FX**, choose an effect and **Hinzufügen**. Native effects and installed VST3 inserts can be configured, enabled/disabled and removed. Track inserts leave original source files unchanged.

![Track effects](images/fx-rack.png)

**Effekte → VST3-Effekte neu scannen** finds plugins. Scanning/running plugins loads third-party code into the app process; incompatible plugins can hang/crash it. Plugins are supplied/licensed separately. Stateful/nondeterministic effects can differ between live audition and a fresh offline render.

In the experimental engine, close the FX dialog to prepare changes and restart. Plugins are not called from the device callback.

## Recording

Choose input/output separately in **Optionen → Audio-Hardware** and explicitly select the intended recording device. Shared capture is the default. ASIO is disabled in the beta.3 profile pending acceptance. Record starts/stops capture; select the intended document/cursor first. See [Audio hardware](AudioHardware.md) for modes, formats, buffers and recovery.

On device/disk errors, read the displayed recovery-file path and secure that WAV. Recovery is failure handling, not project autosave.

## Export

Use **Datei → Exportieren**. Choose the codec and available parameters. Quality percentages are codec settings and are not equivalent bitrates between formats. Keep originals when making lossy copies. Unsupported oversized RIFF outputs are rejected; RF64 is not implemented.

## Experimental engine

Enable **Optionen → Mehrspur: neue Wiedergabe (experimentell)**. All occupied tracks are prepared into private float WAVs; **Abbrechen** requests cancellation. Long projects can take minutes.

The buffer menu offers 4/8/16 blocks, about 85/171/341 ms at 48 kHz plus device buffering. More buffering increases control latency. The status shows underruns/errors.

The cursor follows delivered source positions, pausing during underrun silence. Output-latency compensation is approximate, not an acoustic measurement.

Seeking/looping reads the continuous prepared render and its DSP/resampler/WSOLA history. DSP does not run onward across the loop boundary. Hard boundaries can click; automatic crossfades are not added.

After cleanup timeout, let the old worker finish before restarting. Resources remain owned while used. Native hangs cannot be forcibly interrupted without isolation. Turn the experimental option off to use the previous engine.

## Problems

Report [Issues](https://github.com/radioman82/WaveBenchPro/issues) with version, Windows, device, steps, format/rate/channels and engine selection. Prefer synthetic audio. Check screenshots/logs for private recordings, account paths and plugin keys before sharing.

## P0-01: Datei oder Clip bearbeiten

- EditView ohne Projekt: Datei öffnen, Bereich bearbeiten, speichern/unter anderem Namen speichern. Es entsteht kein Mehrspurprojekt.
- Mehrspur: Clip anklicken, Cursor setzen und im Kontextmenü trennen; zum Verschieben mit gehaltener Maus ziehen (Alt: Beat-Snap). Quellfenster trimmen, Gain/Fades und lineare Überblendung sind direkte Clipbefehle.
- Nur einen Clip präzise bearbeiten: doppelklicken oder In EditView bearbeiten. Die Kontextzeile nennt Projekt/Spur/Clip; die Quelle bleibt geschützt. Übernehmen ersetzt genau diese Platzierung, Verwerfen behält das Projekt, Weiterbearbeiten bleibt in der Kopie.
- Übernehmen lässt sich in Mehrspur als ein Projektschritt rückgängig machen. Eine unveränderte oder vollständig zurückgenommene Kopie erzeugt keine neue Medienfassung.
- Instrumentenspuren: EditView bearbeitet das gerenderte Audio. MIDI, Preset und Instrument bleiben an der Spur. Erneutes Rendern fragt nach neuer Version oder ausdrücklichem Verwerfen der bisherigen Audiobearbeitung.

Details und verbleibende Abnahme: [P0-01-Bericht](P001-Ergebnis.md).
