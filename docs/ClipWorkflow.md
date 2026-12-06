# Clip workflow — unreleased source changes, 2026-12-06

These changes are for the development branch and local test builds. They do
not replace the existing release ZIP or imply A01–A19 completion. UI labels
remain German. Older screenshots may show different control positions.

## EditView → multitrack

Open audio in EditView, place the cursor inside it and choose **Am Cursor teilen
→ als Clips bearbeiten** from the waveform context menu (or **Am Cursor teilen**
under Bearbeiten). The two new audio parts appear next to each other on a track;
the view switches directly to multitrack. If this audio belongs to the selected
audio track, the matching placement is replaced. Instrument/MIDI tracks require
explicit audio rendering and are not overwritten by this path.

The split prepares the current dry clip sound, including clip gain, fades and
stretch, into new media versions. Their own gain/fade controls therefore start
at their neutral values. Track/master inserts remain on the track/master and
are not baked twice. Original files are not changed. This is not a full
reversible source-offset/trim model or a general Apply/Discard EditView session.
Closing edited shared documents still requires care; full copy-on-write editing
sessions belong to the remaining A01–A04 work.

## Moving, clipboard and context menu

A single left click inside a multitrack clip sets the cursor without moving
the clip. Movement begins only after crossing the system drag threshold with
the button held. Right-click then offers **Trennen am Cursor** first; it uses
the visible cursor and freezes playback while choosing an edit command.
Clicking a track header or lane explicitly selects the editing track. The
active header/lane is highlighted and its name appears after **AKTIV:**. A
selected clip has a gold outline. The context command is now named
**Ausgewählten Clip am Cursor trennen**. The common cursor line still crosses
all lanes, but does not select or split all tracks. Header selection selects
the track; click a clip body to choose a particular clip on it.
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

Project-wide clip undo/redo is not implemented. Audio-document undo remains
separate. Use a project copy when evaluating these clip operations.

## Removing a marked region

In multitrack, Shift-drag on the desired track to mark a time range. Press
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

See [Project format](ProjectFormat.md): format 4 persists clip name, `#RRGGBB`
color, confirmed source/target BPM and tempo-follow state. Formats 2/3 are read
and upgraded on save. Older applications reject format 4, so keep a separate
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

422 core Release tests passed during local development. Visual workflow,
real-plugin listening, recovery crash tests and audio-device acceptance were
not performed in these tests. The user confirmed cursor/audio/meter alignment
in their local setup; that is not a guarantee for every interface or workload.
