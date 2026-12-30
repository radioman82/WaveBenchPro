# NAudio.Vst3 3.4.0 — Source Verification of Threading Assumptions (T1–T4)

Date: 2026-12-23 · Status: **verified** · Related to [VstPluginThreadDesign.md](VstPluginThreadDesign.md) v3, Section 3.

Source: `naudio/NAudio`, path `src/NAudio.Vst3`, ref `refs/tags/v3.4.0` (SHA `012a90b`). All 19 files under `src/NAudio.Vst3` are identical between `v3.4.0` and `main`. Line numbers refer to those files. Read-only inspection; no changes made to NAudio code.

## T1 — Note Marshaling

- `SendNoteOn`/`SendNoteOff`/`AllNotesOff` (`Vst3Plugin.cs` L1491–1522) never invoke native code directly: `_activeNotes` (`ConcurrentDictionary`, L108) + `_liveEvents` (`ConcurrentQueue<(long TargetSample, Event Ev)>`, L105) — lock-free.
- Consumed inside `Process` (L1350, L1378–1379): `DrainLiveEventsIntoPending()` (L1824) → `DispatchPendingLiveEvents(blockEnd, numSamples)` (L1842).
- The class's only lock is `_clockLock` (L136) — a tiny critical section with two stores/loads (L1318–1322 writer, L1807 reader), **never held across the native call** (`_processor.Process(ref data)`, L1400). No `Monitor.Wait`, latch, or blocking call anywhere.
- **Implication for strict Option B:** Routing notes through the plugin thread is safe; the NAudio queue is drained on the thread executing `Process` (= plugin thread) — consistent, no double-queueing, and no deadlock even re-entrantly.

## T2 — Read/Render Affinity

- `Vst3InstrumentSampleProvider.Read` (L88) → `_plugin.Process(...)` L126; `Vst3EffectSampleProvider.Read` (L131) → `ReadCore`/`ReadFromSource` → `Process` L200, tail phase L242.
- **No thread-affinity enforcement**: no `ManagedThreadId` capture and no thread check in `Vst3Plugin.cs` or the providers. "Audio render thread" is documentation only (Instrument L22–23, Effect L41: "strictly single-consumer").
- `Read` may execute on any dedicated thread, provided it is **single-consumer**: concurrent `Read` calls would race on scratch buffers (`_inputBlock`/`_outputBlock`/`_scratchInput`) and audio-thread state (`_pendingLiveEvents`, `_inputBuffers`, `_samplePosition`).
- **Implication:** No managed blocker prevents using a dedicated render thread. Residual risk is plugin-side (real-time priority assumptions) → hardware probes (Halion/Dexed/Jun-6) remain tracked as `Hardware` tests.

## T3 — Process Threading

- `Process` (L1277–1428): argument validation → de-interleave into `_inputBuffers` → clear `_outputBuffers` → snapshot clock under `lock (_clockLock)` (L1318–1322, two stores) → drain parameter writes at block start into `inputParameterChanges` (L1330–1342) → for instruments, drain events into `IEventList` (L1353–1379) → build `ProcessData` (incl. `ProcessMode = Offline`, L1386) → native call L1400 (throws when `hr != kResultOk`, L1405–1408) → re-interleave → `_samplePosition += numSamples` (L1427).
- Host-side helpers (`Vst3HostParameterChanges`/`Vst3HostEventList`) are lock-free plain `List`/`Dictionary` instances with the documented assumption that nothing on the host side touches them during the audio call.
- `SetParameterNormalized` (L850–864): enqueues (`_immediateParamChanges`, L863) **and** immediately mirrors on the caller thread via `controller.SetParamNormalized` (L864) — comment L859–862 states the parameters API is *"single-threaded per the VST 3 controller contract: drive it from one thread"*.
- **Implication:** Strict Option B (all parameter calls on the plugin thread) satisfies this contract exactly.

## T4 — State APIs

- `SaveState` (L950–970): calls **both** `IComponent::getState` (L955) and `IEditController::getState` (L956) and wraps them with `"V3ST"` magic + version. **No lock, no processing guard.**
- `LoadState` (L981) → `ApplyComponentAndControllerState` (L1032–1085): SDK "not processing" bracket — comment L1037–1048: *"The SDK forbids calling setState while a process() is in flight, so we toggle processing off and back on."* However, `SetProcessing(0)` is a native call **into the plugin**, not mutual exclusion — it does not wait for an in-flight `process()` on another thread. `_processing` is a plain, unsynchronized `bool`. Followed by: `component.SetState` (L1058), `controller.SetComponentState` (L1061), `controller.SetState` (L1065), discard queued writes (L1069), `SetProcessing(1)` (L1075–1082).
- `SavePreset` (L1094–1111): same `getState` captures (L1108–1109) + `Vst3Preset.Write(...)` (L1110). `LoadPreset` (L1120–1150) → same apply path.
- Concurrent state call during an in-flight `Process`: at the managed layer **truly unsafe**, no guard. The caller must serialize.

## Synchronization Inventory in `Vst3Plugin`

1. `_clockLock` (L136) — clock snapshot only between `Process` and `Send*`/`ComputeTargetSample`.
2. Lock-free `ConcurrentQueue`/`ConcurrentDictionary` for cross-thread event/parameter marshaling (L105, L108, L117–118, L156).

**No** lock, latch, or guard serializes `Process` against `SaveState`/`LoadState`/`SavePreset`/`LoadPreset`, the parameters API, `Initialise`, or `Dispose`. Class docs L34–37 state: *"`Dispose` is **not** synchronised against an in-flight `Process` — disposing while the audio thread is inside `Process` releases the native objects underneath it."* — **The caller is fully responsible for serialization.**

## Implications for WaveBench Pro

- Split-brain locking (`lock (plugin)`/`renderGate` from different threads) is genuinely unsafe at the native layer (T4) — strict Option B eliminates this by construction.
- T1/T3 confirm that funneling notes and parameters onto a single thread is NAudio-consistent.
- T2: no managed blocker for a dedicated render thread; residual risk is plugin-side → hardware probes.
- Open follow-up: hardware probes T1–T4 (category `Hardware`, Halion/Dexed/Jun-6).
