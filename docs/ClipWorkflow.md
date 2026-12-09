# Clip workflow — unreleased source changes, 2026-12-07

These changes are for the development branch and local test builds. They do
not replace the existing release ZIP or imply A01–A19 completion. UI labels
remain German. Older screenshots may show different control positions.

Current outstanding requirements and the complete practical acceptance plan:
[To-do and test acceptance](TODO-und-Testabnahme.md). The user confirmed rendered
VSTi splitting works. Menus now use bright bold enabled entries, gray italic disabled entries with a dash, and a distinct hover border. Actual multi-DPI acceptance remains pending.

## Standalone EditView: no automatic project transfer

Open audio in EditView, place the cursor inside it and choose **Am Cursor in
zwei Dateien teilen** (or **Am Cursor teilen** under Bearbeiten). Two new unsaved
documents are created with the source channel count/sample rate; the right part
opens in EditView. The source remains open and unchanged. No project placement
is added, replaced or moved, even if a multitrack project is open. To use these
documents as project clips, explicitly drag them from the organizer to multitrack.

In an isolated clip-edit session (see below), splitting into placements is done
after returning to multitrack. Standalone EditView splitting and ordinary audio
edits do not switch views.

In multitrack, splitting prepares the current dry clip sound, including clip gain, fades and
stretch, into new media versions. Their own gain/fade controls therefore start
at their neutral values. Track/master inserts remain on the track/master and
are not baked twice. Original files are not changed. Splitting still creates rendered dry media versions. Separate non-destructive edge trimming now stores source windows and can reveal the hidden source again.

## Multitrack → isolated EditView → multitrack

Double-click a particular audio clip to open a private editing copy in EditView.
The bar **Nur dieser Clip** identifies this session. Cut/delete samples, apply
audio effects and use document undo/redo while editing the copy.

- **Übernehmen und zurück** replaces only that placement with the edited audio,
  retaining its ID, start, gain/fades, color and tempo settings. Other placements
  of the same source remain unchanged. Later clips do not ripple.
- **Verwerfen und zurück** discards the private copy and leaves the placement
  unchanged. **Weiterbearbeiten** keeps the editing session open.
- Opening another document, switching to multitrack or starting a recording is
  blocked until this session is resolved. Saving or closing the project offers
  Apply/Discard/Continue; unresolved edits cannot silently be omitted.
- If the original placement changed meanwhile, Apply rejects the conflict and
  keeps the editing copy open. Rendered audio placements on instrument tracks can also open isolated copies; the track retains its instrument, preset and MIDI.

The plain EditView switch opens the current standalone document; it does not
silently pick the first source of the selected track. This protection applies
to the explicit clip-double-click session. Opening a project source as a standalone document first creates an independent copy. Source files are not overwritten by Apply.
Private float-WAV copies are written in blocks and have the WAV size limit;
non-destructive clip source windows are supported independently of these copies.

## Moving, clipboard and context menu

A single left click inside a multitrack clip sets the cursor without moving
the clip. Movement begins only after crossing the system drag threshold with
the button held. Right-click offers direct insertion actions and **Trennen am Cursor**; splitting uses
the visible cursor and freezes playback while choosing an edit command.
Clicking a track header or lane explicitly selects the editing track. The
active header/lane is highlighted and its name appears after **AKTIV:**. A
selected clip has a gold outline. The context command is now named
**Ausgewählten Clip am Cursor trennen**. The common cursor line still crosses
all lanes, but does not select or split all tracks. Header selection selects
the track; click a clip body to choose a particular clip on it.
Rendered VSTi placements are audio clips too: **Gerenderten Audioclip am Cursor
trennen** splits their stored audio without modifying the track instrument,
preset or MIDI notes. It does not split MIDI events; explicitly regenerating
instrument audio may replace those audio edits. Range deletion likewise edits
the existing rendered audio. Instruments without an audio placement cannot split.

The split command also appears when right-clicking the track header or empty
lane area, targeting the clip under the cursor on that track. At clip edges or
without an audio clip under the cursor it remains visible but disabled, with
an explanatory tooltip. Clicking another clip explicitly targets that clip.
The upper scissors button has been removed. **Ausschneiden** remains a separate
context/menu command and is not the same operation as splitting.

- Drag a clip with the hand cursor to move it freely on its track. Hold **Alt**
  to snap to whole beats. This differs from import/drop, which still places on
  the beat grid. Cross-track dragging is not added by this change.
- Right-click a clip to rename it, choose a palette color, copy/cut/delete,
  duplicate/repeat, split at the cursor or edit gain/fades and tempo.
- **Einfügen** on a target track pastes the copied clip at the right-click
  position. This clipboard is for whole clips within the application, not OS
  audio-range clipboard interchange. Closing its source clears it.
- The existing right-edge repetition handle remains available.

In multitrack, **Bearbeiten → Rückgängig/Wiederholen** operates on the project
history for recorded clip/track changes (including moves, split/delete and
Apply). In EditView it operates on the audio document. Applying the private
editing session is one project step. History is session-local and resets on
new/open/recovery; it is not saved in `.wbproj`. It retains media needed for
undo. Audio-document sample edits are not part of project-structure history.

## Removing a marked region

In multitrack, clicking a clip followed by **Entf** removes that selected clip.
A playback-loop region alone does not turn Entf into a range deletion.
Shift-drag on the desired track to explicitly mark an editing range. Press
**Entf**, click the upper delete button, or use **Markierten Bereich entfernen
(Lücke behalten)** in the context menu. All overlapping audio on the active
track is removed from that interval. Later clips and other tracks remain in
place: this is split-delete, not ripple-delete. Remaining audio is kept in new
media versions with its existing dry sound.

In EditView, Entf deletes selected samples and closes the gap as before. The
left organizer's **Entfernen** action instead removes the whole selected
document; in multitrack it also removes that document's placements. Saved source
files are retained. The project organizer can close/hide a project; reopening
the saved file makes it visible again.

Removing the last organizer source of an audio track now also removes that
emptied lane. Unrelated explicitly empty tracks and instrument/MIDI tracks
are retained.

## Tempo

Enter in the BPM field commits immediately and refreshes the grid. A filename
alone never stretches an imported source or changes the project tempo.
Changing project BPM leaves ordinary clips at their existing position and
duration.

Use **Tempo anpassen (Tonhöhe erhalten)** to explicitly enter a source tempo;
the target is the current project BPM. A 130-BPM source in a 120-BPM project
gets duration factor 130/120. The existing WSOLA path retains pitch; it can
produce artifacts and still needs listening acceptance on real vocals.
**Mit Projekttempo dehnen** opts that clip into future project tempo changes.
Positions do not move automatically. **Originaltempo wiederherstellen** resets
the factor and disables tempo following. Automatic detection, confidence UI,
preview, warp markers and quality modes are not completed by these changes.

## Transport and mixer

The transport order is **beginning – play – stop – end – record – loop**.
Stop retains the audible cursor position. With no EditView selection, Play
continues from that cursor; existing selection playback keeps its previous
selection semantics. Beginning/end stop playback and jump to the chosen edge.

WAV master export now processes the complete native/VST insert sequence in
order. Playback with active master VST inserts is currently rejected explicitly
instead of silently bypassing them. Bypassed inserts remain stored. A full
live master-VST path and real-plugin parity remain open.

## Format and limits

See [Project format](ProjectFormat.md): format 5 persists clip name, `#RRGGBB`
color, confirmed source/target BPM and tempo-follow state. Formats 2/3/4 are read
and upgraded on save. Older applications reject format 5, so keep a separate
copy when testing with earlier builds.

Split/range preparation currently accepts at most 128 MiB of raw source audio
and 128 MiB of rendered stereo clip audio; larger clips are rejected before
mutation. This is a bounded in-memory path, not long-recording acceptance.

## Verification

| Area | Automated evidence |
|---|---|
| Split sound, including stretch/fades and a track insert | `ClipEditingTests.SplitPreservesDryAudioAndDoesNotApplyTrackEffectsTwice`: render comparison within 1e-6 per float sample |
| Range removal, start/middle/end/full clip | `ClipEditingTests.RemovingRangeKeepsOutsideAudioPositionsAndOtherSources`: removed interval is silent, remaining audio/other source positions retained |
| Whole-clip duplication | `ClipEditingTests.DuplicatedClipRetainsParametersAndGetsIndependentIdentity` |
| Tempo import/follow | `MusicalGridTests`, including `OnlyExplicitlyEnabledClipsFollowProjectTempoWithoutMoving` |
| Name/color/tempo persistence | `ProjectStorageTests.ReferenceRoundTripPreservesSharedSourceAndRenderedAudio` |
| Native/VST master order and explicit playback rejection | `BlockVstTrackTests.MasterExportRespectsNativeAndVstOrder`, `ActiveMasterVstIsNotSilentlySkippedInPlaybackOrMixdown` |
| Stopped cursor and retained selection | `WaveformViewportTests.StoppedCursorKeepsPlaybackPositionWithoutDestroyingSelection` |
| Organizer persistence without file deletion | `ProjectStorageTests.RemovingProjectFromOrganizerPersistsAndReopeningRestoresVisibilityWithoutDeletingFile` |

437 core Release tests passed, including channel-preserving standalone splitting
without project mutation, a direct track-context split-command
test and `ClipSessionWorkflowTests` for isolated
Apply/Discard, shared sources, source-file integrity, cancellation cleanup,
conflict rejection, project round-trip, selected-clip deletion with a playback
loop, and split/range/move undo/redo. The instrument split test additionally ran
against the user's `Acceptance_01_Pure_VSTi.wbproj`: all three instrument tracks
split through the production menu command, retained audio within 1e-6 and
preserved instrument/MIDI/preset state across undo/redo and save/reopen. The
input project was not overwritten. Visual workflow,
real-plugin listening, recovery crash tests and audio-device acceptance were
not performed in these tests. The user confirmed cursor/audio/meter alignment
in their local setup; that is not a guarantee for every interface or workload.

## P0-01 additions (2026-12-07)

Right-click a clip for **In EditView bearbeiten**, **Clipränder trimmen (nichtdestruktiv)** and **Mit folgendem Clip überblenden**. Trim takes source start/end sample indexes; it does not change tempo or delete hidden source audio. Crossfade explicitly moves the next clip to overlap and sets editable linear fades. Alt remains the optional movement snap modifier.

Standalone documents and open clip copies receive portable recovery generations. A conflicting open copy is recovered separately alongside the current project rather than overwriting a changed placement. Explicit save/close resolves standalone recovery. Return restores project selection, cursor, viewport and zoom.

Re-rendering an instrument track asks for a new muted-old-track version or explicit replacement of the previous audio edits. Missing plugin identity, preset and MIDI survive repeated saves.

GUI clip operations and MCP edit_clip use ClipOperations and project history. MCP defaults to headless; --show-ui is explicit. Legacy project/track MCP operations are not yet all migrated to this clip-operation contract. See [P0-01 report](P001-Ergebnis.md) for verified scope and remaining acceptance.
