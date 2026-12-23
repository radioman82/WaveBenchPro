# VST Plugin Access Design — v3 (strict Option B, owner-decided)

Date: 2026-12-23 · Status: **decided design v3 — implementation starting** · Supersedes v2 (B-lite) and v1. Split-brain analysis: [ConcurrencyAudit.md](ConcurrencyAudit.md) findings 6–8.

> **Decision:** the owner chose **strict Option B** — one dedicated plugin thread per shared instance owns **all** native audio-processing calls; every other context (UI, dialog, sequencer, offline render) issues commands through a bounded queue. This document records that decision, the verified instance-sharing map, and the known tensions with the NAudio.Vst3 3.4.0 documented thread model, which become explicit verification targets in Increment 1.

## 1. Verified instance-sharing map (read from source, 2026-12-23)

| Path | Instance | Shared? | Consequence under strict B |
|---|---|---|---|
| `Ui/VstPluginDialog.cs` interactive preview (RT audio callback) | dialog's `plugin` | **yes** — same instance as below | all access via the one per-instance plugin thread (Increment 2, done) |
| `Ui/VstPluginDialog.cs:950` offline render button → `Vst3OfflineRenderer.RenderInstrumentNotes(plugin, …)` | dialog's `plugin` | **yes** — same instance as preview | offline render issues through the **same** plugin thread (Increment 2+4, done) |
| dialog parameter/preset/state/program commands (UI thread) | dialog's `plugin` | **yes** | all via queue (Increment 2 + strict param routing 2026-12-23, rule D1) |
| `Ui/MainWindow.VstHosting.cs` pattern live preview (`StartLiveVstInstrumentPreview` → `Vst3PatternSequencerProvider(livePlugin, …)`, UI-thread DispatcherTimer pump) | dialog's `plugin` (passed via `LivePreviewRequested`) | **yes** — found in Increment 2, missing from earlier maps | provider takes the dialog's `SyncGate` (Increment 2, done) |
| `Ui/MainWindow.VstHosting.cs:653` quantize-track bounce | **private** instance (`using var plugin = module.CreatePlugin(...)` inside `RunStaAsync`) | **no** — created, used, disposed within one worker call | exclusive use; may render inline on its worker (documented exception P5) |
| Sequencer live tracks (MainWindow `liveTrackPlugin` via `ArmLiveTrackInstrument`; `BlockVstTrackRenderer` + MCP + Quantize-Bounce sind private Exklusiv-Instanzen P5) | one instance per armed track | **yes** — RT render (liveTrackPreview) + UI state capture/dispose | plugin thread per track instance (Increment 3, done 2026-12-23: `liveTrackAccess` + SyncGate an Preview gereicht, LoadState/SaveState/Dispose über Plugin-Thread) |
| MCP job runners (`Mcp/VstJobRunner.cs`, `Mcp/VstAudioProbe.cs`, `Mcp/McpServer.EditingAndAnalysisTools.cs`) | **private** instance per job (`using var plugin = module.CreatePlugin(...)` within one synchronous job — VstJobRunner on its own STA thread, EditingAndAnalysisTools inside `Task.Run`; `FastProbe(targetPlugin)` uses the same private instance in the same thread flow) | **no** — create/use/dispose in one job | exclusive (P5); no plugin thread needed. Only the `Vst3Module` is shared via `Vst3ModulePool` (its locking was already hardened in `c4a31db`) |
| Sample Factory (`Audio/SampleFactory.cs`, `Vst3SampleRenderTarget`) | **private** instance per render job (`using var target = targetFactory(...)` inside a sequential `for` loop, one awaited `Task.Run` per job) | **no** — verified sequential, exclusive | exclusive (P5); found during Increment 6 lock audit |

**Key consequence:** the split-brain is real and concentrated on the dialog's plugin instance, which is shared by **four** access paths (dialog commands, dialog interactive preview, MainWindow pattern preview, offline render). Until Increment 2 they were serialized by a patchwork of `lock (plugin)`, two different private `renderGate`s and 30 ms stop-heuristics — `lock (plugin)` did **not** exclude the RT preview `Read` (different lock), so preset changes and `SavePreset` could genuinely race an in-flight `Process` (T4). Increment 2+4 replaced this with one shared `SyncGate` per instance (`VstPluginAccess`) plus the plugin thread as command executor.

## 2. Thread model (strict B)

- **P1 — One dedicated plugin thread per shared instance** owns every native processing call: `Process`/`Read`, parameter set/get, note events, state save/load, program changes.
- **P2 — Command queue.** UI, dialog, sequencer, and offline render issue commands via a **bounded** queue; each command carries a `TaskCompletionSource`. Callers await with timeout. The queue is drained on the plugin thread between/around process blocks.
- **P3 — RT path never blocks on the queue.** The audio callback copies from a lock-free SPSC render-ahead ring that the plugin thread fills. Known latency risk: ~21 ms at 4×256 @ 48 kHz — **must be user-tested** (Increment 5, highest risk).
- **P4 — VST3 editor GUI stays on the UI thread** (platform constraint; documented exception, unchanged).
- **P5 — Exclusive private instances** (quantize bounce) may render inline on their owning worker; documented, no plugin thread needed.

## 3. Tensions with NAudio.Vst3 3.4.0 docs — VERIFIED in Increment 1 (2026-12-23)

Source-verified against `naudio/NAudio` `src/NAudio.Vst3` @ tag `v3.4.0` (sha `012a90b`; identical to main). Full report with line references: [Vst3ThreadVerification.md](Vst3ThreadVerification.md).

| # | NAudio doc says | Strict B does | Verification result |
|---|---|---|---|
| T1 | `SendNoteOn/Off` "safe to call from any thread… queued, consumed on the audio thread" | notes still routed via the plugin thread | **Confirmed safe.** `_liveEvents` is a `ConcurrentQueue`, `_activeNotes` a `ConcurrentDictionary` (Vst3Plugin.cs L105/L108); events are drained inside `Process` (L1378–1379). The only lock in the class is `_clockLock` (L136), a two-store clock snapshot never held across the native call (L1400). No deadlock shape, no double-queueing: NAudio's queue is consumed on whichever thread runs `Process` — under strict B that is the plugin thread. |
| T2 | `Vst3InstrumentSampleProvider.Read` "all Read calls happen on the audio render thread" | `Read`/`Process` run on the **plugin thread**, not the OS audio callback thread | **No managed blocker.** There is no thread-affinity enforcement anywhere (no thread-id capture); "audio render thread" is documentation-only. `Read` may run on any dedicated thread but must stay **single-consumer** (scratch buffers, `_pendingLiveEvents`, `_samplePosition`). Residual risk is plug-in-side only (RT priority assumptions) → Hardware probes with Halion/Dexed/Jun-6 remain planned. |
| T3 | `Process` "audio thread only; everything else on the host's setup thread" | both contexts merged onto one plugin thread | **Confirmed consistent.** `Process` (L1277–1428) takes only `_clockLock` for two stores; parameter writes are drained into `inputParameterChanges` at block start. `SetParameterNormalized` (L850–864) both enqueues and mirrors on the caller thread, with the explicit comment that the Parameters API is "single-threaded per the VST 3 controller contract: drive it from one thread" — strict B satisfies exactly that contract. |
| T4 | `SaveState`/`SavePreset` capture component+controller blobs (setup/controller context) | issued as queue commands on the plugin thread | **Confirmed unsafe today, fixed by construction under strict B.** `SaveState` (L950–970) has no lock and no processing bracket; `LoadState` (L1032–1085) uses a `SetProcessing(0/1)` bracket that is a native call *to the plug-in*, not mutual exclusion — it does not wait for an in-flight `process()` on another thread. Concurrent state call vs in-flight `Process` is a genuine native race. `Dispose` is likewise not synchronized against in-flight `Process` (class doc L34–37). Today's split-brain is therefore truly unsafe at the native level; strict B eliminates it by construction. |

**Overall synchronization inventory of `Vst3Plugin`:** (1) `_clockLock` micro-section, (2) lock-free `ConcurrentQueue`/`ConcurrentDictionary` marshaling. **No** lock/latch/guard serializes `Process` against state/parameter/lifecycle/dispose calls — the caller is fully responsible. This validates the strict-B decision.

## 4. What happens to today's locks

| Today (before Increment 2) | After Increment 2+4 (current) | Target after Increment 5/6 |
|---|---|---|
| `renderGate` (dialog preview RT vs UI) — private per preview | **shared `SyncGate`** per instance (`VstPluginAccess`); preview takes it via constructor override | removed — replaced by P1/P3 (plugin thread + render-ahead ring) |
| `lock (plugin)` around preset/state/program APIs (dialog) | replaced by plugin-thread commands under `SyncGate` | stays removed |
| `lock (plugin)` in `Vst3PatternSequencerProvider` (MainWindow pattern preview pump) | replaced by `SyncGate` via constructor override (`pluginLockOverride`) | removed with Increment 5/6 |
| `lock (plugin)` in `Vst3OfflineRenderer` (dialog path) | offline render now issued via plugin thread under `SyncGate` | **removed in Increment 6** — verified redundant for all callers (dialog holds SyncGate; SampleFactory/MCP/quantize bounce use private exclusive instances); threading contract documented on the method |
| `WithRenderGate` (dialog `CaptureInstrumentState`) | state capture via plugin-thread command under `SyncGate` | stays removed |
| `recordGate`, `ringLock` | stay (managed state / own ring, unrelated to plugin access) | stay |

**Transitional rule P6 (Increment 2+4):** until Increment 5 moves the RT `Read` onto the plugin thread, **all** paths that touch a shared instance — plugin-thread commands, interactive-preview `Read`, pattern-preview pump — take the same per-instance `SyncGate`. This is one mutual-exclusion domain per instance instead of the previous patchwork.

**Rule D1 (resolved 2026-12-23, owner decision: strict):** parameter **set/get** in the dialog also runs on the plugin thread. Implementation: `PostParamChange` posts set + display read-back as ONE command (FIFO-ordered with the state capture); the UI updates controls only after completion via Dispatcher, with per-card sequence guards against out-of-order completions. Initial values are read as plugin-thread snapshots (`ParamSnapshot`/`ProgramSnapshot`) during `BuildUi`; the knob's display formatter uses a read-back-fed cache instead of a live native get. The UI thread no longer calls any native parameter/state API directly (except the P4 GUI/view calls). The formerly dead `updaters` list was removed in Increment 6.

## 5. Migration increments (each ships as a test EXE to the desktop test folder)

| # | Increment | Addresses | Risk | Status |
|---|---|---|---|---|
| 1 | **Infrastructure, no behavior change:** `PluginThread` class (dedicated thread + bounded command queue + TCS) with unit tests; verify T1–T4; map MCP runner instance usage | design validation + foundation | low | **done** (2026-12-23): `Vst/PluginThread.cs` + 9 unit tests; T1–T4 source-verified (section 3); MCP runners mapped as exclusive private instances |
| 2 | Route dialog preset/state/program commands through the plugin thread; unify all four access paths on one shared `SyncGate` (`VstPluginAccess`); pass gate to interactive preview + MainWindow pattern preview | part of 6, 8; fixes the verified `lock(plugin)`-vs-`renderGate` race | medium | **done** (2026-12-23): `Vst/VstPluginAccess.cs`, gate overrides in `InteractiveVstPreview`/`Vst3PatternSequencerProvider`, dialog routing (preset change, SavePreset, state capture, `OnClosed` dispose), MainWindow gate passing; 4 new unit tests; Deviation D1 documented (section 4) |
| 3 | Route sequencer live-track state/dispose through the plugin thread; pass SyncGate to liveTrackPreview | 6 (sequencer part) | medium — timing, needs musical testing | **done** (2026-12-23): `liveTrackAccess` in `ArmLiveTrackInstrument`/`DisposeLiveTrackInstrument`; LoadState, both SaveState captures (editor-open, recording-finish) and plugin Dispose routed via plugin thread; preview receives SyncGate. Note sending needed no routing (NAudio `LiveMidiInstrument` marshals lock-free by design, T1). MultiOut-session path (`liveTrackMultiOut`) unchanged — separate non-`Vst3Plugin` domain |
| 4 | ~~Route dialog offline render through the same plugin thread~~ | 8, instance sharing | medium | **done together with Increment 2** (2026-12-23): `RenderInstrumentSelectionAsync` via `pluginAccess.Post`; quantize-bounce exclusive-inline exception (P5) documented |
| 5 | Preview RT path: render-ahead ring (P3); remove `renderGate`/`WithRenderGate` split-brain; RT `Read` never waits on UI | 6 + 7 core | **high** — dropouts/latency feel, extensive user testing | open |
| 6 | Final lock-ordering re-audit; delete dead locks | cleanup | low | **done** (2026-12-23): removed redundant `lock (plugin)` from `Vst3OfflineRenderer.RenderInstrumentNotes` (all callers verified: dialog holds SyncGate, SampleFactory sequential private targets per job, MCP `Task.Run` private instances, quantize bounce private); removed unreachable `lock (plugin)` fallback branches in `VstPluginDialog` (preset change, SavePreset ×2, PostParamChange — plugin⟺pluginAccess invariant holds by construction); removed verifiably dead `updaters`/`updating` machinery (never invoked anywhere). Lock-ordering re-audit: no nested lock chains remain in VST paths (SyncGate→leaf only; pattern provider takes pluginLock/ringLock sequentially, never nested). Remaining locks are transitional P6 (SyncGate, renderGate, pluginLock) until Increment 5 |

## 6. Test plan

- **Per increment:** build 0 warnings, full suite (`Category!=Hardware`, 661 + 22 MCP tests), `dotnet format --verify-no-changes`, publish test EXE to `C:/Users/fred/Desktop/WaveBench Pro v0.4 Test`.
- **Hardware (user):** live preview while changing presets / saving state / saving preset files; sequencer timing; offline render during playback; live MIDI monitoring; latency feel of the preview (Increment 5).
- **Native probes:** existing `Hardware`-category tests (Halion/Dexed/Jun-6) run manually per increment, especially T1–T4 in Increment 1.
- **Regression watch:** `InteractiveVstPreviewTests`, `BlockVstTrackTests`, `Vst3OfflineRendererTests`, `LiveInstrumentRecordingTests`, `Vst3*Tests` after every increment.

## 7. Risks and open questions

1. **T2 residual risk (reduced after verification):** no managed-level blocker exists for rendering on a dedicated plugin thread (no affinity enforcement in NAudio). The remaining risk is plug-in-side (real-time priority assumptions). Hardware probes with Halion/Dexed/Jun-6 in Increment 5 decide. Fallback if probes fail: keep `Read` on the audio callback thread and marshal only non-RT commands (documented partial retreat from strict B, owner decision required).
2. **P3 latency:** render-ahead ring adds buffering latency (~21 ms at 4×256 @ 48 kHz). User must confirm the preview still feels immediate (Increment 5).
3. **Plugin-specific behavior:** some plugins may not tolerate state capture between blocks either; hardware tests decide (user test after Increment 2: preset changes / SavePreset / state capture while interactive preview and pattern preview run).
4. ~~MCP/job runners instance usage~~ — **mapped in Increment 1:** all exclusive private instances (P5), no plugin thread needed.
5. ~~Deviation D1 (parameter set/get on UI thread)~~ — **resolved by owner decision 2026-12-23: strict routing implemented** (rule D1, section 4).
6. Each increment is a separate commit — rollback is `git revert`.
