# Changelog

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
