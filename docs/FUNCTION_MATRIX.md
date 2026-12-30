# Function Matrix — WaveBench Pro

> **Historical Snapshot (2026-12-19 — Pre-MVVM):** Execution paths below reflect the pre-B-05 `MainWindow.Commands.cs` layout prior to extracting `Ui/ViewModels/` and `Ui/Services/IProjectSession.cs`. For the current architecture, see [Architecture.md](Architecture.md).

| Command ID | Action | Context | Target | Input Paths | CanExecute Condition | Execution Path | History / Undo | Persistence |
|---|---|---|---|---|---|---|---|---|
| `Undo` | Undo last edit | EditView / MultitrackView | Active `AudioDocument` / `ProjectWorkspace` | Menu, Toolbar, `Ctrl+Z` | `CanUndoAudio` / `CanUndoProject` | `ExecuteEditingCommand(Undo)` → `Undo_Click` | Pops audio/project stack | Dirty flag |
| `Redo` | Redo undone edit | EditView / MultitrackView | Active `AudioDocument` / `ProjectWorkspace` | Menu, Toolbar, `Ctrl+Y`, `Ctrl+Shift+Z` | `CanRedoAudio` / `CanRedoProject` | `ExecuteEditingCommand(Redo)` → `Redo_Click` | Re-applies stack | Dirty flag |
| `Cut` | Cut selection / clip | EditView / MultitrackView | `AudioSelection` / `SelectedClip` | Menu, ContextMenu, `Ctrl+X` | Selection or active clip present | `ExecuteEditingCommand(Cut)` | Audio undo / Project snapshot | Dirty flag |
| `Copy` | Copy selection / clip | EditView / MultitrackView | `AudioSelection` / `SelectedClip` | Menu, ContextMenu, `Ctrl+C` | Selection or active clip present | `ExecuteEditingCommand(Copy)` | None | Clipboard only |
| `Paste` | Paste audio / clip | EditView / MultitrackView | Cursor / `SelectedTrack` + `CurrentInsertFrame` | Menu, ContextMenu, `Ctrl+V` | `HasAudioClipboard` / `CanPasteClip && SelectedTrack != null` | `ExecuteEditingCommand(Paste)` | Audio undo / Project snapshot | Dirty flag |
| `Delete` | Delete selection / clip / time range | EditView / MultitrackView | `AudioSelection` / `TimeRange` / `SelectedClip` | Menu, ContextMenu, `Del` | Selection or clip/range present | `ExecuteEditingCommand(Delete)` | Audio undo / Project snapshot | Dirty flag |
| `SelectAll` | Select entire waveform / all clips | EditView / MultitrackView | `Document` / `Project.Tracks` | Menu, `Ctrl+A` | `Document.FrameCount > 0` / Project has clips | `ExecuteEditingCommand(SelectAll)` → `SelectAllForContext` | None | None |
| `Save` | Save file or project | EditView / MultitrackView | Active `AudioDocument` / `.wbproj` | Menu, `Ctrl+S` | Not busy (`!IsRecordingOrPreparing`) | `ExecuteEditingCommand(Save)` | None | Disk write |
| `SaveAs` | Save file or project as | EditView / MultitrackView | Active `AudioDocument` / `.wbproj` | Menu, `Ctrl+Shift+S` | Not busy (`!IsRecordingOrPreparing`) | `ExecuteEditingCommand(SaveAs)` | None | Disk write |
| `Export` | Export audio / mixdown | EditView / MultitrackView | `AudioDocument` / `MultitrackProject` | Menu, `Ctrl+E` | Not busy (`!IsRecordingOrPreparing`) | `ExecuteEditingCommand(Export)` | None | Disk write |
| `NewDocument` | Create empty audio doc | Global | `openDocuments` | Menu, `Ctrl+N` | `Modifiers == Control` | `NewDocument_Click` | None | In-memory |
| `NewFromSelection` | New doc from selection | EditView | `AudioSelection` | Menu, ContextMenu, `Ctrl+Shift+N` | `Modifiers == (Control \| Shift)` & selection | `NewFromSelection_Click` | None | In-memory |
