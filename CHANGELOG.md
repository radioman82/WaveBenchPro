# Changelog

## 0.7.18 — 2026-12-30 — Plugin Sequencer Auto-BPM Sync, Audio-Critic, Compact MCP Toolsets, Lock/Crash Guards & Documentation Overhaul

- **Compact MCP Toolsets, `.wbproj` Safety & Live VST3 Crash Quarantine:**
  - Added `--toolset full | producer | core` (`full`: 42 tools / ~28.2 KB, `producer`: 14 tools / ~9.6 KB, `core`: 12 tools / ~7.1 KB) with a selector in `McpServerWindow` (via `.resx`) and tailored `initialize` instructions to cut context overhead for local LLMs by ~66–75%.
  - Added `ProjectFileGuard` advisory `.wbproj.lock` and external-modification detection: GUI prompts to reload on window focus or confirm before overwriting externally modified files; MCP `save_project` surfaces `gui_lock_warning` when another live WaveBench process holds the project open.
  - Added `VstCrashGuard` crash breadcrumb & persistent quarantine list (`%LOCALAPPDATA%\WaveBenchPro\quarantined_plugins.json`) around live in-process VST3 plugin loads, offering to quarantine a plugin on the next launch after a crash.
- **VST3 Multi-Out & Plugin Sequencer Support:**
  - Added universal `PluginTransport` pattern (`Plugin Sequencer (Host Transport, no MIDI notes)`) with 2-pass seamless loop capture, raised-cosine seam crossfade, advancing host musical context, and automatic `Tempo`/`BPM` parameter sync into the dialog and empty multitrack projects.
  - Fixed `IComponentHandler` and `IParameterChanges` COM GUIDs, forwarded GUI `PerformEdit` changes during `Process()`, implemented `IMessage`/`IAttributeList` with initial state sync in `MultiOutSession`, and preferred `NAudio.Vst3` for stereo-capable multi-out plugins (`Knight9000`, `WAVESTATION`).
  - Added generic patch name lookup fallback for plugins that do not update `CurrentProgram` (Issue #12).
- **Audio-Critic (`critique_audio`):**
  - Added pure C# Stage-1 DSP checks (hygiene, spectral bands, `four_on_the_floor_score`, role plausibility) with optional isolated Stage-2 local CLAP worker (`tools/audio-critic/clap_worker.py`, `scripts/Setup-AudioCritic.ps1`) and NVIDIA GPU auto-detection.
- **Architecture & MCP Hardening:**
  - Completed B-05 MVVM refactor with WPF-free ViewModels (`Ui/ViewModels/`), `IDialogService`, `IStatusReporter`, and `IProjectSession`.
  - Unified MCP project, track, clip, effect, and instrument-preset mutations onto `ProjectWorkspace.ExecuteProject` with rollback and guard tests.
  - Replaced Python preset catalog scanning with pure C# `WinSqliteReader` (`winsqlite3.dll`); isolated vendor-specific adapters under `Vendors/`.
  - Split `McpServer`, `SampleFactory`, and `VstJobRunner` (Issue #11) into cohesive partial files.
- **SampleFactory & VST Management:**
  - Added `Load .vstpreset file…` option in SampleFactory's alternative picker (Issue #9) and `C1–C4` octave/register dropdown per slot (Issue #10).
  - Simplified `VstScanDialog` with `Add Selected` / `Remove Selected` for both instruments and effects and removed duplicate scan buttons from Settings.
- **Tests, CI, Docs & Packaging:**
  - Added `DocConsistencyTests` (verifies tool counts across docs, zero hardcoded counts in `McpServerWindow`, `Directory.Build.props` ↔ `app.manifest` parity, and English-only `skills/music/*.md` + `Vst3ThreadVerification.md`).
  - Added crash log rotation & MCP config backup roundtrip tests (Issue #2), corrupt-parser tests, Hardware test tags, SHA-pinned GitHub Actions, Cobertura coverage summary with floors, and HTML `href`/`src` link checking.
  - Restructured `README.md` / `README.de.md` (with verified `~176 MiB / ~184 MB` unpacked and `~79 MiB / ~82 MB` ZIP sizes), translated `docs/SampleLibrary.md`, `docs/Vst3ThreadVerification.md`, all 10 `skills/music/*.md`, and all MCP tool/parameter descriptions to English, marked the three 2026-12-19 matrices as historical pre-MVVM snapshots, updated `docs/Release-Checklist.md`, added `docs/README.md`, moved dev launcher to `scripts/Start-WaveBenchPro.cmd`, added `.zip.sha256` release checksum output, and removed all link-gate exceptions from `scripts/Publish-Portable.ps1`.

## 0.7.17 — 2026-12-29 — SampleFactory Multi-Kit & MIDI Track Rendering, Release Packaging Gate, Structured Diagnostics, Unified Localization & B2 Refactor

- **SampleFactory & MIDI-Track Rendering (`docs/SampleFactory.md`):**
  - On-demand single-pass continuous MIDI-track rendering (`--vst-midi-track`, MCP `render_midi_track`), invisible style mix DSP profiles, and K-weighted LUFS mastering (`render_mixdown`).
  - Multi-Kit Drum Pool (`SamplePool/Drums/<style_id>/<kit_id>/` + `kits_index.json`), GM-aware 2-pass auto role assignment, unique `kit_YYYYMMDD_HHmmss` Key-Map folders, and decluttered Key-Map tab UI.
  - Korg `WAVESTATION.vst3` live processing fix (`0x80004001` / `kNotImplemented` tolerance in `Vst3MultiOutLive`), UTF-8 Python subprocess output fix, and vendor-neutral Arturia drum extraction pipeline (`--drum-extract`) with silence-after-LoadState retry.
- **Release Packaging & Doc Link Gate (`scripts/Publish-Portable.ps1`):**
  - Excludes internal docs (`TODO.md`, `Release-Checklist.md`, `onboarding_verbesserungsbericht*.md`) and legacy German doc names from end-user archives while shipping `CONTRIBUTING.md`, `SECURITY.md`, `UserGuide-de.md`, `first_steps-de.md`, and `AI_SETUP-de.md`.
  - Validates relative Markdown and HTML links inside the staged publish folder and verifies zero `WellenEditor` references in packaged `docs/Architecture.md`.
- **Structured Error Handling (`docs/ErrorHandling.md`, `ErrorHandlingTests`):**
  - Replaced all untyped empty `catch` blocks across `Vst/`, `Ui/`, `Mcp/`, and `Audio/` with specific exception filters or `AppDialog.TraceCatch(ex, context)`, guarded by `NoEmptyUntypedCatchBlocksInCoreDirectories`.
- **Unified Localization (`docs/Localization.md`, `LocalizationTests`):**
  - Renamed all 1,031 hash-style `.resx` keys to semantic names (`1,339` DE/EN keys in parity, `0` hash keys).
  - Removed inline `T(...)` / `ApplyControl(...)` / heuristic status translation helpers and migrated hardcoded German UI, dialog, and non-umlaut button/label literals to `.resx`.
- **Architecture Modularization (Issue #2 / B2):**
  - Split `MainWindow.xaml.cs` (`3,231 → 456` lines, `9` methods), `MainWindow.VstHosting.cs`, `SequencerView.cs` (`1,703` lines), and `VstPluginDialog.cs` (`1,510` lines) into cohesive partial files (all `≤ 561` lines).
  - Extracted testable async services under `Ui/Services/` (`ProjectsService`, `ProjectIoService`, `MixdownService`) with `19` unit tests using fakes (`ServicesTests`).
- **Verification:** `724 / 724` editor tests (`Category!=Hardware`) and MCP test suite passing.

## 0.7.16 — 2026-12-22 — Empty Multitrack Onboarding, Persistent Sidebar Width & Fully Localized Project Save Dialogs

- **Empty Multitrack State (`MultitrackEmptyOverlay`):** Shows `Open Project…` and `New Project…` directly instead of `+ Add Track` and `Add File…`, matching the guided project onboarding flow.
- **Persistent Sidebar Width (`LeftPanesWidth`):** The left sidebar width dragged via `GridSplitter` (Projects/Files) is persisted in `settings.json` across file selection, view switches, and pane toggles (`0` = automatic default).
- **Fully Localized Project Save Dialogs (`ProjectSaveAsDialog`):** "Save Project As…" and "Save Portable Project As…" use a custom WPF dialog with folder navigation, `.wbproj` listing, file name/type, and a localized overwrite prompt (`Yes/No`) independent of the Windows OS language. Project opening and collision messages in `ProjectStorage`/`ProjectWorkspace` are localized as well.
- **Tests:** Added `ProjectSaveAsDialogTests` and expanded `MainWindowMenuTests` and `ReducedLayoutTests`.

## 0.7.15 — 2026-12-21 — Sample Factory (Experimental): 80s Octave Sequencer, Drum Loops & Seamless Loops

> **Note:** **Sample Factory** remains **experimental**. Preset handling, internal program lists, `.vstpreset` export, and default octave ranges vary significantly across VST3 plugins (e.g., Arturia Jun-6 V vs. DX7/Dexed).

- **Sample Factory — Musical Loop Patterns & Key Transposition (Experimental):**
  - **Bass (`BassSequencer1451`):** Added 2-bar pattern **`Sequencer Octave Bass (80s/C-F-G-C, 2 bars)`** with 8th-note octave jumps (`C2–C3`, `F2–F3`, `G2–G3`, `C2–C3`), automatically transposed to the selected **Key** (`C`, `Am`, `F`, `G`, `Dm`, `Em`) and **BPM**.
  - **Drums (`DrumKick4x4`, `DrumSnare8ths`, `DrumHiHat16ths`):** Three 1-bar building blocks for synth drum presets — **`Bass Drum 4/4 (1-2-3-4, 1 bar)`** on MIDI `36`, **`Snare on 2 & 4 (1 bar)`** on MIDI `48`, and **`Hi-Hat 8ths (1 bar)`** on MIDI `48`.
  - **Seamless 2-Pass Loops (`RenderSeamlessLoopNotes`):** Loop patterns are rendered in two passes and trimmed to the exact bar length from the second pass (`TailSeconds = 0.0`) so reverb/release tails and DSP state wrap seamlessly.
  - **Pattern-Tagged Filenames:** Explicitly selected patterns append their tag (`_DrumKick4x4`, `_DrumSnare8ths`, `_DrumHiHat16ths`, `_BassSequencer1451`) to the WAV filename so consecutive runs on the same presets are not skipped.
- **VST3 Dialog (`VstPluginDialog`):** `Save .vstpreset…` uses the active VST3 program name (`CurrentProgram`) as the suggested filename (`<Plugin>_<ProgramName>.vstpreset`) when reported via `ProgramLists`.
- **Documentation:** Updated `docs/TODO.md` for upcoming structure improvements.

## 0.7.14 — 2026-12-21 — 1-Click Sample Factory, VST Preset Saving & UI Contrast

- **1-Click Sample Factory (`SampleFactoryWindow`):** Simplified workflow (select instruments on the left, sound types & playing styles per category on the right, choose target folder, generate in one click) including fallback to the active plugin sound when no ProgramList/`.vstpreset` list is present.
- **VST3 Dialog (`VstPluginDialog`):** Added `Save .vstpreset…` button to the VSTi toolbar for saving `.vstpreset` files under `Documents\VST3 Presets`; fixed button foreground contrast (`Brushes.White`) across light and dark themes.
- **Sample Factory & Probe Improvements:** Updated `SampleRoleMatrix`, `SampleFactory`, `VstAudioProbe`, `VstJobRunner`, and expanded `PresetInventoryTests` / `SampleSearchTests`.

## 0.7.13 — 2026-12-20 — Preset Inventory Progress, Project Close & EN Localization

- **Preset Inventory (`PresetInventoryWindow`):** Instrument selection checkboxes (`All` / `None`), configurable `Max. Presets/Instrument` limit (default `24`, `0` = all), live progress bar and status from workers (`WB_PROGRESS|…`), immediate `Cancel` button, and 3× faster probing (`C3` first, `C2` fallback).
- **Project List Cleanup on Close:** Closing or removing a project (`CloseSidebarProjectAsync` / `ProjectsListRemove_Click`) removes the path from `sessionProjectPaths`.
- **English Localization in MultitrackView:** Localized `TRACKS`, `ACTIVE:`, `Bar` / `bars`, loop context menu, and `(Quantized).wav`.
- **Stability & Checkpointing:** Worker batch isolation (`--vst-batch`) in `SampleFactory`, exact `ClassId` resolution instead of `Name.Contains`, per-instrument/job checkpointing, and fixed `UiLocalization` test race condition in CI.

## 0.7.12 — 2026-12-20 — Onboarding, Sample Factory 2.0 & Export Format Compliance

- **Sample Factory 2.0 (Stages 1–6):**
  - *Stage 1:* Targeted program/preset selection (`PresetIndex`, `PresetPath`, `VstProgramQuery`), collision-free filenames, and extended manifest fields (`programName`, `programIndex`, `presetPath`, `presetHash`).
  - *Stage 2:* Persistent preset inventory (`preset_inventory.json`, `PresetInventoryWindow`), register probe (`C2`/`C3`/`C5`), incremental cache, duplicate/unsupported detection, and worker isolation (`--vst-job`).
  - *Stage 3:* Canonical 6 buckets (`SampleBuckets`), data-driven `SampleRoleMatrix`, deterministic job planner (`BuildJobs` / `BuildPlan` with storage/file limits), preview, and cancellation.
  - *Stage 4:* Quality gates (`SampleGate`), audio-hash deduplication, `rejected.json`, loop-seam verification for loop roles, and per-instrument `--vst-batch` worker.
  - *Stage 5:* `sample_index.json`, advanced search (`FilterEntries` / `SearchLibrary`), batch library import (`SaveBatchAsync`), and MCP tool `search_samples` / `inventory` action.
  - *Stage 6:* AI arrangement skill `skills/music/sample-assembly.md` and reproducible recipe (`docs/SampleSongRecipe.md` + `docs/examples/hook_2bars_cmaj.mid`).
- **Export Format Compliance (LGPL / BSD-3):** Bundled 7 upstream source archives in `licenses/sources/`, 3-year written source offer (`licenses/SOURCE_OFFER.md`), updated `THIRD-PARTY-NOTICES.md` & `docs/LicenseStatus.md`, automated `LicenseComplianceTests`, `Publish-Portable.ps1` gate, and About dialog license notices.
- **Skippable Welcome Dialog (`WelcomeWindow`), Demo Project (`DemoProjectBuilder`) & Empty States:** Contextual hints and quick-start actions in empty EditView and MultitrackView, toolbar dividers, and stronger active track button highlights.
