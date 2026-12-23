# VST Plugin Access Design — v3 (strict Option B, owner-decided)

Date: 2026-12-23 · Status: **decided design v3 — implementation starting** · Supersedes v2 (B-lite) and v1. Split-brain analysis: [ConcurrencyAudit.md](ConcurrencyAudit.md) findings 6–8.

> **Decision:** the owner chose **strict Option B** — one dedicated plugin thread per shared instance owns **all** native audio-processing calls; every other context (UI, dialog, sequencer, offline render) issues commands through a bounded queue. This document records that decision, the verified instance-sharing map, and the known tensions with the NAudio.Vst3 3.4.0 documented thread model, which become explicit verification targets in Increment 1.

## 1. Verified instance-sharing map (read from source, 2026-12-23)

| Path | Instance | Shared? | Consequence under strict B |
|---|---|---|---|
| `Ui/VstPluginDialog.cs` interactive preview (RT audio callback) | dialog's `plugin` | **yes** — same instance as below | all access via the one per-instance plugin thread |
| `Ui/VstPluginDialog.cs:950` offline render button → `Vst3OfflineRenderer.RenderInstrumentNotes(plugin, …)` | dialog's `plugin` | **yes** — same instance as preview | offline render must issue through the **same** plugin thread, not an independent worker |
| dialog parameter/preset/state commands (UI thread) | dialog's `plugin` | **yes** | commands via queue |
| `Ui/MainWindow.VstHosting.cs:653` quantize-track bounce | **private** instance (`using var plugin = module.CreatePlugin(...)` inside `RunStaAsync`) | **no** — created, used, disposed within one worker call | exclusive use; may render inline on its worker (documented exception) |
| Sequencer live tracks (`Vst3PatternSequencerProvider`, `BlockVstTrackRenderer`) | one instance per track | **yes** — RT render + UI parameter/note changes | plugin thread per track instance |
| MCP job runners (`Mcp/VstJobRunner.cs`, `Mcp/VstAudioProbe.cs`) | **private** Instanz pro Job (`using var plugin = module.CreatePlugin(...)` innerhalb eines synchronen Jobs auf eigenem STA-Thread; `FastProbe(targetPlugin)` nutzt dieselbe private Instanz im selben Thread-Flow) | **no** — create/use/dispose in einem Job | exklusiv (P5); kein Plugin-Thread nötig. Geteilt wird nur das `Vst3Module` über `Vst3ModulePool` (dessen Sperrung wurde bereits in `c4a31db` gehärtet) |

**Key consequence:** the split-brain is real and concentrated in the dialog: RT preview `Read`, dialog commands, and the offline-render button all touch one `Vst3Plugin` instance today, serialized only by `lock (plugin)` / `renderGate` from different threads. Strict B replaces all of that with one plugin thread per instance.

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

| Today | After v3 |
|---|---|
| `renderGate` (preview RT vs UI) | removed — replaced by P1/P3 (plugin thread + render-ahead ring) |
| `lock (plugin)` around note sending (sequencer) | removed — notes via P2 queue (T1 verified) |
| `lock (plugin)` around preset/state/program APIs (dialog) | removed — P2 queue commands |
| `lock (plugin)` in `Vst3OfflineRenderer` (dialog path) | removed — offline render issues via the same plugin thread (P2) |
| `WithRenderGate` (`MainWindow.VstHosting` SaveState) | removed — P2 `CaptureState` command |
| `recordGate`, `ringLock` | stay (managed state / own ring, unrelated to plugin access) |

## 5. Migration increments (each ships as a test EXE to the desktop test folder)

| # | Increment | Addresses | Risk | Status |
|---|---|---|---|---|
| 1 | **Infrastructure, no behavior change:** `PluginThread` class (dedicated thread + bounded command queue + TCS) with unit tests; verify T1–T4; map MCP runner instance usage | design validation + foundation | low | **done** (2026-12-23): `Vst/PluginThread.cs` + 9 unit tests; T1–T4 source-verified (section 3); MCP runners mapped as exclusive private instances |
| 2 | Route dialog parameter/preset/state/program commands through the plugin thread (P2) | part of 6, 8 | medium | open |
| 3 | Route sequencer live-track parameter/note changes through the plugin thread; remove redundant note locks | 6 (sequencer part) | medium — timing, needs musical testing | open |
| 4 | Route dialog offline render through the **same** plugin thread; document quantize-bounce exclusive-inline exception (P5) | 8, instance sharing | medium | open |
| 5 | Preview RT path: render-ahead ring (P3); remove `renderGate`/`WithRenderGate` split-brain; RT `Read` never waits on UI | 6 + 7 core | **high** — dropouts/latency feel, extensive user testing | open |
| 6 | Final lock-ordering re-audit; delete dead locks | cleanup | low | open |

## 6. Test plan

- **Per increment:** build 0 warnings, full suite (`Category!=Hardware`, 661 + 22 MCP tests), `dotnet format --verify-no-changes`, publish test EXE to `C:/Users/fred/Desktop/WaveBench Pro v0.4 Test`.
- **Hardware (user):** live preview while changing presets / saving state / saving preset files; sequencer timing; offline render during playback; live MIDI monitoring; latency feel of the preview (Increment 5).
- **Native probes:** existing `Hardware`-category tests (Halion/Dexed/Jun-6) run manually per increment, especially T1–T4 in Increment 1.
- **Regression watch:** `InteractiveVstPreviewTests`, `BlockVstTrackTests`, `Vst3OfflineRendererTests`, `LiveInstrumentRecordingTests`, `Vst3*Tests` after every increment.

## 7. Risks and open questions

1. **T2 residual risk (reduced after verification):** no managed-level blocker exists for rendering on a dedicated plugin thread (no affinity enforcement in NAudio). The remaining risk is plug-in-side (real-time priority assumptions). Hardware probes with Halion/Dexed/Jun-6 in Increment 5 decide. Fallback if probes fail: keep `Read` on the audio callback thread and marshal only non-RT commands (documented partial retreat from strict B, owner decision required).
2. **P3 latency:** render-ahead ring adds buffering latency (~21 ms at 4×256 @ 48 kHz). User must confirm the preview still feels immediate (Increment 5).
3. **Plugin-specific behavior:** some plugins may not tolerate state capture between blocks either; hardware tests decide (Increment 2+).
4. ~~MCP/job runners instance usage~~ — **mapped in Increment 1:** all exclusive private instances (P5), no plugin thread needed.
5. Each increment is a separate commit — rollback is `git revert`.
