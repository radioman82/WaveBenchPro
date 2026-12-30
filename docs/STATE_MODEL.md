# State Model — WaveBench Pro

> **Historical Snapshot (2026-12-19 — Pre-MVVM):** This document describes the pre-B-05 command/context architecture (`MainWindow.CaptureEditingContext()`). For the current WPF-free ViewModel layer (`Ui/ViewModels/`), `IProjectSession`, and unified `ProjectWorkspace.ExecuteProject` transaction contract, see [Architecture.md](Architecture.md).

## Central Snapshot (`EditingContextSnapshot`)

`MainWindow.CaptureEditingContext()` and `RegisterEditingCommandBindings()` in `MainWindow.Commands.cs` capture a consistent read-only snapshot of the active workspace state and bind standard WPF `ApplicationCommands` (`Undo`, `Redo`, `Cut`, `Copy`, `Paste`, `Delete`, `SelectAll`, `Save`, `SaveAs`) to `CanExecuteEditingCommand` / `ExecuteEditingCommand`:

- **`ActiveView`** (`EditingViewKind`): `EditView` or `MultitrackView`.
- **EditView Target**: `Document` (`AudioDocument?`), `AudioSelection` (`Selection?`), `CanUndoAudio`, `CanRedoAudio`, `HasAudioClipboard` (`AudioClipboard.Current != null`).
- **MultitrackView Target**: `Project` (`MultitrackProject`), `SelectedTrack` (`MultitrackTrack?`), `SelectedClip` (`MultitrackClip?`), `TimeRange` (`(long Start, long Count)?`), `CanUndoProject`, `CanRedoProject`, `HasClipClipboard` (`Sequencer.CanPasteClip`).
- **Concurrency Guard**: `IsRecordingOrPreparing` (`recorder.IsRecording || recordingStopPending || preparingMultitrack || projectIoRunning`).

## State Transitions & Invariants

1. **History Isolation**: `AudioDocument` manages sample-level undo/redo (`CanUndo`/`CanRedo`); `ProjectWorkspace` manages project-level undo/redo (`CanUndo`/`CanRedo`). `UpdateUndoRedoState()` binds toolbar/button states to the active view's history without overwriting MultitrackView status hints.
2. **Clip Edit Session**: While `clipEditSession != null`, project I/O and recording are guarded until the user applies (`Back to Multitrack`) or discards (`Discard Changes`) the session.
3. **Dirty State**: `document.IsModified` tracks unsaved single-file changes; `multitrackDirty` tracks unsaved project changes.
4. **Localization**: `UiLocalization.CurrentLanguage` (`"de"` / `"en"`) switches menus, tooltips, status bar messages, and dialogs live and persists to `AppSettings.UiLanguage`.
