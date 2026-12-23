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
| MCP job runners (`Mcp/VstJobRunner.cs`, `Mcp/VstAudioProbe.cs`) | depends on job | to be mapped in Increment 1 | route through the instance's plugin thread |

**Key consequence:** the split-brain is real and concentrated in the dialog: RT preview `Read`, dialog commands, and the offline-render button all touch one `Vst3Plugin` instance today, serialized only by `lock (plugin)` / `renderGate` from different threads. Strict B replaces all of that with one plugin thread per instance.

## 2. Thread model (strict B)

- **P1 — One dedicated plugin thread per shared instance** owns every native processing call: `Process`/`Read`, parameter set/get, note events, state save/load, program changes.
- **P2 — Command queue.** UI, dialog, sequencer, and offline render issue commands via a **bounded** queue; each command carries a `TaskCompletionSource`. Callers await with timeout. The queue is drained on the plugin thread between/around process blocks.
- **P3 — RT path never blocks on the queue.** The audio callback copies from a lock-free SPSC render-ahead ring that the plugin thread fills. Known latency risk: ~21 ms at 4×256 @ 48 kHz — **must be user-tested** (Increment 5, highest risk).
- **P4 — VST3 editor GUI stays on the UI thread** (platform constraint; documented exception, unchanged).
- **P5 — Exclusive private instances** (quantize bounce) may render inline on their owning worker; documented, no plugin thread needed.

## 3. Tensions with NAudio.Vst3 3.4.0 docs — Increment-1 verification targets

The NAudio.Vst3 3.4.0 XML docs (`~/.nuget/packages/naudio.vst3/3.4.0/lib/net9.0/NAudio.Vst3.xml`) define a thread model that strict B deliberately overrides. These are **verification risks**, not blockers — the owner decided strict B anyway. Increment 1 verifies each empirically (read-only source inspection + Hardware-category native probes with Halion/Dexed/Jun-6):

| # | NAudio doc says | Strict B does | Verify in Increment 1 |
|---|---|---|---|
| T1 | `SendNoteOn/Off` "safe to call from any thread… queued, consumed on the audio thread" (NAudio-internal lock-free queue) | notes still routed via the plugin thread | no double-queueing, no added latency, ordering preserved |
| T2 | `Vst3InstrumentSampleProvider.Read` "all Read calls happen on the audio render thread" | `Read`/`Process` run on the **plugin thread**, not the OS audio callback thread | plugins tolerate render on a dedicated (non-callback) thread — Halion/Dexed/Jun-6 probes |
| T3 | `Process` "audio thread only; everything else on the host's setup thread" (VST3 two-context model) | both contexts merged onto one plugin thread | state save/load + parameter changes work while processing is paused between blocks |
| T4 | `SaveState`/`SavePreset` capture component+controller blobs (setup/controller context) | issued as queue commands on the plugin thread | blob capture correct, no crash during/after process |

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

| # | Increment | Addresses | Risk |
|---|---|---|---|
| 1 | **Infrastructure, no behavior change:** `PluginThread` class (dedicated thread + bounded command queue + TCS) with unit tests; verify T1–T4 (NAudio source inspection + Hardware probes); map MCP runner instance usage | design validation + foundation | low |
| 2 | Route dialog parameter/preset/state/program commands through the plugin thread (P2) | part of 6, 8 | medium |
| 3 | Route sequencer live-track parameter/note changes through the plugin thread; remove redundant note locks | 6 (sequencer part) | medium — timing, needs musical testing |
| 4 | Route dialog offline render through the **same** plugin thread; document quantize-bounce exclusive-inline exception (P5) | 8, instance sharing | medium |
| 5 | Preview RT path: render-ahead ring (P3); remove `renderGate`/`WithRenderGate` split-brain; RT `Read` never waits on UI | 6 + 7 core | **high** — dropouts/latency feel, extensive user testing |
| 6 | Final lock-ordering re-audit; delete dead locks | cleanup | low |

## 6. Test plan

- **Per increment:** build 0 warnings, full suite (`Category!=Hardware`, 661 + 22 MCP tests), `dotnet format --verify-no-changes`, publish test EXE to `C:/Users/fred/Desktop/WaveBench Pro v0.4 Test`.
- **Hardware (user):** live preview while changing presets / saving state / saving preset files; sequencer timing; offline render during playback; live MIDI monitoring; latency feel of the preview (Increment 5).
- **Native probes:** existing `Hardware`-category tests (Halion/Dexed/Jun-6) run manually per increment, especially T1–T4 in Increment 1.
- **Regression watch:** `InteractiveVstPreviewTests`, `BlockVstTrackTests`, `Vst3OfflineRendererTests`, `LiveInstrumentRecordingTests`, `Vst3*Tests` after every increment.

## 7. Risks and open questions

1. **T2 is the biggest technical risk:** rendering on a dedicated plugin thread instead of the OS audio callback thread may not be tolerated by all plugins. If probes fail, fallback for the RT path only: keep `Read` on the audio callback thread and marshal only non-RT commands (a documented partial retreat from strict B, owner decision required).
2. **P3 latency:** render-ahead ring adds buffering latency (~21 ms at 4×256 @ 48 kHz). User must confirm the preview still feels immediate.
3. **Plugin-specific behavior:** some plugins may not tolerate state capture between blocks either; hardware tests decide (T3/T4).
4. **MCP/job runners** instance usage still to be mapped (Increment 1).
5. Each increment is a separate commit — rollback is `git revert`.
