# VST Plugin Access Design — v2 (NAudio-grounded)

Date: 2026-12-23 · Status: **design proposal v2 — no code changed yet** · Supersedes v1 (strict Option B) and the split-brain analysis in [ConcurrencyAudit.md](ConcurrencyAudit.md) findings 6–8.

> **Why v2:** while verifying v1's core assumption we read the NAudio.Vst3 3.4.0 API documentation (the version this repo references). It defines an authoritative thread model that makes strict "everything on one plugin thread" (v1/Option B) partly wrong — setup/controller APIs belong on the UI thread per the VST3 model. v2 aligns the design with NAudio's model instead of fighting it.

## 1. Authoritative thread model (NAudio.Vst3 3.4.0 XML docs, verbatim meaning)

| API | Documented thread rule | Consequence for WaveBenchPro |
|---|---|---|
| `Vst3Plugin.SendNoteOn/SendNoteOff` | "**Safe to call from any thread** (e.g. a MIDI input callback) — the event is queued and consumed on the audio thread" | Note sending needs **no host lock**. The sequencer's `lock (plugin)` around note sending is redundant. |
| `Vst3InstrumentSampleProvider.Read` (render) | "**All Read calls happen on the audio render thread**" | Exactly **one** thread may render per plugin instance at a time. Today the RT preview `Read` and the sequencer's UI-timer pump can both render — the existing locks serialize them, which is what `renderGate`/`lock (plugin)` actually protect. |
| `IAudioProcessor.Process` | "The realtime process call. **Audio thread only**; everything else runs on the host's setup thread" | VST3's standard two-context model: audio context vs setup/UI context. |
| Parameter changes | UI-thread changes are picked up on the next `process()` via `IParameterChanges` (plug-in calls it from the UI thread) | Plugin-internal synchronization exists for parameters; host must not add its own concurrent process calls. |
| `SaveState`/`LoadState`/`SavePreset` | Capture component (DSP) + controller blobs via `IComponent::getState` / `IEditController::getState` | Setup/controller APIs — UI thread is the correct context per VTS3; the open risk is calling them **while the audio thread is inside `process()`**. |
| `ProgramLists`/`CurrentProgram` | Factory presets via `IUnitInfo`; current program read from the parameter's normalized value | Setup/UI-context reads; same concurrency question as state capture. |

## 2. Revised design ("B-lite": render affinity + render-thread mailbox)

**R1 — Render affinity.** Per plugin instance, exactly one thread calls `Read`/`process` at any moment. The interactive preview keeps its RT audio thread. The sequencer pump moves off the UI `DispatcherTimer` onto a dedicated render thread (or into the RT path) — never both. This replaces what `renderGate`/`lock (plugin)` serialize today, with an explicit affinity rule instead of mutual exclusion.

**R2 — Notes are lock-free.** Sequencer and live-MIDI note sending drop their `lock (plugin)`; NAudio marshals notes via its own lock-free queue. (Verify against NAudio sources in increment 1.)

**R3 — Render-thread mailbox for state APIs.** `SaveState`/`LoadState`/`SavePreset`/`SetProgram` are issued as commands to a small mailbox that the **render thread drains between blocks**. State capture therefore never runs concurrently with `process()` — on the same thread, between blocks. The UI thread waits on the command's `Task` (with timeout). Preset **file writing** happens on the caller's thread after the state blob returns (NAudio's `SavePreset(Stream)` allows capturing to a stream; the file write itself is plain IO and can stay off the render thread).

**R4 — Offline render on a worker thread.** `Vst3OfflineRenderer` moves to a background/STA worker. Open question to resolve in increment 1: does it share the plugin instance with the live preview? If yes, it must issue through the same render-affinity rule (R1) or use its own plugin instance; if it already uses a separate instance, only the UI-thread blocking (finding 8) needs fixing.

**R5 — Editor GUI stays on the UI thread** (VST3 standard; unchanged).

**R6 — Long operations off the UI thread.** Offline render (R4) and preset file IO (R3) no longer block the UI thread.

## 3. What happens to today's locks

| Today | After v2 |
|---|---|
| `renderGate` (preview RT vs UI) | replaced by R1 render affinity + R3 mailbox |
| `lock (plugin)` around note sending (sequencer) | removed (R2) |
| `lock (plugin)` around preset/state/program APIs (dialog) | replaced by R3 mailbox commands |
| `lock (plugin)` in `Vst3OfflineRenderer` | replaced by R4 (+ instance-sharing resolution) |
| `WithRenderGate` (`MainWindow.VstHosting` SaveState) | replaced by R3 `CaptureState` command |
| `recordGate`, `ringLock` | stay (managed state / own ring) |

## 4. Migration increments (each ships as a test EXE to the desktop test folder)

| # | Increment | Addresses | Risk |
|---|---|---|---|
| 1 | Verify NAudio sources: note marshaling, Read affinity, state-API behavior during process; resolve offline-renderer instance sharing | design validation | low (read-only) |
| 2 | Render-thread mailbox infrastructure (command queue drained between blocks) + route dialog state/preset/program commands through it | 8 (UI file IO off UI thread), part of 6 | medium |
| 3 | Sequencer: remove redundant note locks (R2); move pump off UI timer onto render thread (R1) | 6 (sequencer part) | medium — timing changes, needs musical testing |
| 4 | Offline renderer to worker thread (R4) | 8 (multi-second render off UI) | medium |
| 5 | Preview: enforce single render affinity explicitly; remove `renderGate`/`WithRenderGate` split-brain; RT `Read` never waits on UI | 6 + 7 core | **high** — needs extensive user testing (dropouts, latency feel) |
| 6 | Final lock-ordering re-audit; delete dead locks | cleanup | low |

## 5. Latency & UX notes

- R3 mailbox waits are bounded (between-block drain); state capture pauses rendering only for the capture duration.
- R1 sequencer move **improves** timing precision (sample-accurate render thread instead of 10 ms UI timer).
- No render-ahead ring is introduced in v2 (unlike v1) — the RT preview keeps its current direct-render path, so **no added buffering latency**. This is the main advantage over strict Option B.

## 6. Test plan

- **Per increment:** full suite (661+ tests, `Category!=Hardware`) + format gate + publish test EXE to the desktop test folder.
- **Hardware (user):** live preview while changing presets / saving state / saving preset files; sequencer timing; offline render during playback; live MIDI monitoring.
- **Native probes:** existing `Hardware`-category tests (Halion/VST3) run manually per increment.
- **Regression watch:** `InteractiveVstPreviewTests`, `BlockVstTrackTests`, `Vst3OfflineRendererTests`, `LiveInstrumentRecordingTests`, `Vst3*Tests` after every increment.

## 7. Risks and open questions

1. **NAudio source verification (increment 1)** — the XML docs are authoritative but the implementation must confirm: note queue is truly lock-free, `Read` affinity enforcement, and what `getState` does if called during `process()` (R3 avoids the question by construction).
2. **Offline-renderer instance sharing** — determines whether R4 needs serialization with the preview or is independent.
3. **Plugin-specific behavior** — some plugins may not tolerate state capture between blocks either; hardware tests with Halion/Dexed/Jun-6 decide.
4. **MCP/job runners** become mailbox command issuers — routing change only.
