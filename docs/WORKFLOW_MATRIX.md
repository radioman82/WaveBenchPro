# Workflow Matrix — WaveBench Pro

> **Historical Snapshot (2026-12-19 — Pre-MVVM):** Entry points and dialog flows below predate the B-05 MVVM split (`Ui/ViewModels/`), `VstScanDialog` Add/Remove Selected, and `PluginTransport`. For current user workflows see [UserGuide.md](UserGuide.md); for architecture see [Architecture.md](Architecture.md).

| Workflow | Entry | Steps | Cancel / Error Path | Exit / View Sync |
|---|---|---|---|---|
| **Open & Edit Audio** | `File → Open` / `Ctrl+O` | Load file → `WaveformView` → Select → Effect / Cut / Paste → Undo/Redo → `Save` / `Export` | Cancel dialog leaves active doc untouched; invalid file shows `AppDialog.ShowWarning` | `RefreshAfterEdit` updates waveform, tabs, undo state |
| **Multitrack Arrangement** | `Project → New/Open` | Add tracks → Drag files/VSTi → Arrange clips → Time-range / Clip Edit → Undo/Redo → `Save Project` / `Export Mixdown` | `StopForProjectAsync` aborts safely if I/O busy; missing media opens `ProjectRelinkDialog` | `RefreshMultitrack` updates `SequencerView`, `FileList`, `ProjectWorkspace` |
| **Edit Clip in EditView** | Double-click clip / `Effects → Edit Selected Clip` | Create `ClipEditSession` → Edit waveform/effects → `Back to Multitrack` or `Discard Changes` | `Discard` restores original clip without mutating other clips sharing the source | `ResolveClipSessionAsync` commits single undoable project step |
| **VST3 Scan & Preview** | `Tools → VST Management` | Select folders → Scan (`VstScanDialog`) → Check plugins → Apply → Double-click / drag to track | Cancel cancels `CancellationTokenSource`; load failures caught and reported | `RefreshBrowserFilter` updates right-hand VST Browser |
| **Sample Library & Factory** | `Tools → Sample Library…` / `Sample Factory…` | Configure folder → Generate batch or export WAV → Save to `Samples/Imported` | Invalid paths validated before save; recovery copy preserved | Status bar shows saved path; `Open Folder` opens Explorer |
| **AI / MCP Setup** | `Tools → AI / MCP Server` | Choose client → Preview target path & command → Confirm → Atomic write with `.bak-<timestamp>` | Cancel leaves config untouched; JSON/write errors shown via `MessageBox`/`AppDialog` | Status bar confirms configured path |
