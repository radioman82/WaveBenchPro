# Concurrency Audit

Date: 2026-12-22 · Scope: all 68 `lock` statements in the app codebase (`Audio/`, `Vst/`, `Ui/`, `Mcp/`, `Project/`, root) plus the repo-wide nested-lock ordering map.

Method: three independent read-only audits (audio core, VST/UI hosting, project/MCP/core) cross-checked against each other. Locks are identified by file + method; line numbers refer to the state at audit time.

> **Status: audit + first fix applied.** Finding 1 (ProjectRecovery TOCTOU) was fixed on 2026-12-22 with deterministic tests. The remaining HIGH findings below touch real-time audio and native driver/plugin paths that CI cannot verify (the `Hardware` test category is excluded from CI). They should be implemented one at a time with hardware-in-the-loop testing, not as a batch refactor.

## Summary

| Risk | Count | Meaning |
|---|---|---|
| HIGH | ~11 distinct findings (1 fixed, see below) | Native calls, file IO, or multi-second blocking waits while holding a lock; TOCTOU with data-loss potential; RT audio thread blockable by UI-held locks; split-brain locking on one native resource |
| MEDIUM | ~15 | Foreign code (cancellation callbacks, dispose) runs inside the critical section; unsynchronized cross-thread state reads |
| LOW | ~40 | Short, managed-only critical sections |

Positive findings: **no monitor lock is held across an `await` anywhere**; **no reverse lock-ordering exists** for any nested pair; the real-time read paths of `BufferedBlockWaveProvider`, `PreparedPlaybackTransport`, and `CapturePacketQueue`/`HardwareReadAhead` are deliberately lock-free (SPSC via `Volatile`/`Interlocked`).

## HIGH findings (prioritized)

### 1. ProjectRecovery: TOCTOU between leased-check and recursive delete — data-loss potential ✅ FIXED
- `Project/ProjectRecovery.cs` `ResolveAsync` (~:74) and `Prune` (~:85): the "is this directory leased?" check happens under `lock (Leased)`, but the recursive `Directory.Delete` runs **after the lock is released**. `Lease` (~:61) does not take the `Gate` semaphore, so a concurrent `Lease` can register the directory between check and delete → an actively open recovery generation can be deleted.
- **Fix (applied 2026-12-22):** a `PendingDelete` tombstone set guarded by the same `lock (Leased)`. `TryMarkPendingDelete` performs the leased-check and the mark atomically; `ResolveAsync`/`Prune` delete only after marking and clear the mark in a `finally`; `Lease` refuses (throws `InvalidOperationException`) while a generation is marked. Additionally `LeaseHandle.Dispose` now uses `Interlocked.Exchange` plus `TryGetValue`, closing the concurrent double-dispose `KeyNotFoundException`.
- **Verified by:** `RecoveryLeaseIsRefusedWhileGenerationIsPendingDelete`, `RecoveryPendingDeleteMarkSkipsLeasedGenerations`, `RecoveryLeaseHandleConcurrentDisposeReleasesLeaseExactlyOnce` (661/661 tests green).

### 2. RecordingEngine: native driver calls under `captureGate` — deadlock shape
- `Audio/RecordingEngine.cs` `StopHardwareCapture` (~:416): `lock (captureGate) capture?.StopRecording();` — native driver code under the lock. `DeviceLost` arrives on a native callback thread that then waits for `captureGate` while the UI may hold it inside native `StopRecording`/`Dispose` (`ReleaseCapture` ~:421) → classic deadlock cycle (UI waits for the callback thread, callback thread waits for the lock).
- `capture` is additionally read/written **without** the lock in several places (~:103, :114, :150, :172).
- **Recommended fix:** never call into the driver while holding `captureGate`; snapshot the reference under the lock and marshal stop/dispose to a dedicated worker; confine all `capture` access to the lock or a single thread.

### 3. RecordingEngine: `writerGate` held across a multi-second blocking wait plus file IO
- `CloseWriter` (~:458): holds `writerGate` across `Task.WhenAny(writerTask, Task.Delay(stopTimeout≈3s)).GetAwaiter().GetResult()`, then `recorded?.Dispose()` (file close) and `captureQueue?.Dispose()` (spins on the native thread). Meanwhile `captureQueue`/`recorded`/`recordingPath`/`captureWriterTask` are accessed lock-free by the writer worker and the native `OnPacket` thread. All other `writerGate` consumers (`Start`, getters, :111/:112) block behind this hold.
- **Recommended fix:** do not block on tasks while holding `writerGate`; hand field ownership to the worker via the queue itself (the deferred-cleanup pattern already used for the timeout path).

### 4. WavFileAudioSource: one `readLock` serializes all disk IO, including the RT playback path
- `Audio/WavFileAudioSource.cs` `ReadFrames` (~:162): the lock is held across seek+read+decode by design (shared stream position). The real-time path is disk-backed (`StreamingWaveProvider` over `CreateSegmentedSource`), so the audio thread queues behind background peak/spectrogram build threads on the same monitor → underrun / priority-inversion risk.
- **Recommended fix:** per-consumer `FileStream` (each reader owns a handle) or positioned/overlapped reads without a shared seekable stream.

### 5. PreparedMultitrackPlayback: session gate held across per-track file opens
- `Audio/PreparedMultitrackPlayback.cs` `OpenRenderer` (~:72): `new Renderer(...)` opens a `WavFileAudioSource` `FileStream` per track **inside** the session `gate`, blocking UI `Dispose` and worker `Release` for N file opens on every playback reconfiguration.
- **Recommended fix:** construct/open sources outside the gate; take the gate only to check `closing` and increment `readers` (re-check after).

### 6. VST hosting: split-brain locks on the same native plugin instance
- `Vst/InteractiveVstPreview.cs` renders on the **RT audio thread** under `renderGate`, while UI threads access the same `Vst3Plugin` instance under `lock (plugin)` (`Ui/VstPluginDialog.cs` ~:1074/:1124/:1150, `Vst/Vst3PatternSequencerProvider.cs` ~:73/:140/:272, `Vst/Vst3OfflineRenderer.cs` ~:166). Two different locks, one native resource → concurrent native calls into a single plugin instance (crash risk; most VST3 SDKs are not thread-safe).
- **Recommended fix:** one gate per plugin instance; route **all** plugin access (including dialog preset changes and state save/load) through it, or stop the interactive preview before any UI-thread plugin access.

### 7. InteractiveVstPreview: RT audio thread blockable by UI-held `renderGate`
- `Panic` (~:155), `Dispose` (~:274), and `WithRenderGate` (~:184, callers run native `plugin.SaveState()` on the UI thread from `MainWindow.VstHosting.cs` and `VstPluginDialog.cs`) hold `renderGate` across native calls while the RT `Read` (~:205) needs the same gate → audio dropouts / priority inversion. `Read` also reads `Volume`/`MonitorTrack`/`MonitorProject`, which the UI writes with no synchronization.
- **Recommended fix:** RT side uses `TryEnter` and outputs silence on contention; run native panic/dispose outside the gate after the audio player is stopped; make the three control fields `volatile` or snapshot-based.

### 8. Long native render / file IO under `lock (plugin)` on the UI thread
- `Vst/Vst3OfflineRenderer.cs` `RenderInstrumentNotes` (~:166): lock held across the entire multi-second native render, invoked from UI/STA/MCP threads. `Ui/VstPluginDialog.cs` `savePresetBtn.Click` (~:1150): `plugin.SavePreset(...)` file IO under the lock on the UI thread; the same plugin state is also read **without** the lock at ~:1041/:1060/:535.
- **Recommended fix:** render on a background/STA thread; snapshot plugin state under the lock and write preset files outside it; make all state reads consistently locked or single-threaded.

### 9. Vst3MultiOutRenderer: process-wide `ModuleLock` across native module loads
- `Vst/Vst3MultiOutRenderer.cs` `MultiOutSession.Open` (~:585): a **static** gate held across `LoadLibrary` + `GetProcAddress` + `InitDll()`. `LoadLibrary` runs `DllMain` under the Windows loader lock while holding `ModuleLock` (lock-ordering hazard) and serializes all module loads process-wide.
- **Recommended fix:** `ConcurrentDictionary<string, Lazy<IntPtr>>` so native loads happen under a per-key `Lazy` lock instead of a global one.

## MEDIUM findings (compact)

| Location | Issue | Recommended fix |
|---|---|---|
| `Audio/AudioDocument.cs` ~:302/:342/:448/:455/:1252/:1263 | `CancellationTokenSource.Cancel()`/`Dispose()` executed **inside** `peakCacheGate`/`spectrogramGate` (cancellation callbacks run under the monitor) | Swap CTS under the gate, call `Cancel()`/`Dispose()` after releasing |
| `Audio/BufferedBlockWaveProvider.cs` `Dispose` ~:202 | Holds `lifetimeGate` while invoking `CancelAsync()` and async cleanup methods | Set flags under lock, start cleanup after releasing |
| `Audio/MultitrackWaveProvider.cs` `UpdateTrackEffects` ~:48 | Gate held across `PreparationCancellation.Cancel()` and `Task.Run` | Snapshot under gate, cancel/publish outside |
| `Audio/PreparedPlaybackTransport.cs` `Dispose` ~:163 | Holds `publicationGate` while disposing queues (acquires `lifetimeGate`) and `stopping.CancelAsync()` | Detach under lock, dispose outside |
| `Audio/RecordingEngine.cs` ~:473 | Deferred-cleanup continuation re-acquires `writerGate` around `queue?.Dispose()` | Fold into the worker's own exit path |
| `Audio/StreamingWaveProvider.cs` `Read` ~:279 | RT audio thread takes `bucketLock` for the per-sample metering loop | Lock-free SPSC ring with volatile indices (pattern exists in `CapturePacketQueue`) |
| `Vst/InteractiveVstPreview.cs` `StartAudioRecording` ~:171 | Nested `renderGate → recordGate` while UI waits on the audio-held gate | Set `audioTake` under gate, start MIDI recording after releasing |
| `Vst/Vst3PatternSequencerProvider.cs` ~:140 | `volume` written by UI without any lock, read under `lock (plugin)`; provider renders on the RT thread if constructed without a dispatcher | Make `volume` volatile; always construct with a dispatcher |
| `Audio/RecordingEngine.cs` | `isRecording` (plain bool) and `capture` written/read across UI and native callback threads without synchronization | `volatile`/`Volatile.Write` or confine to one thread |
| `Audio/AudioDocument.cs` + `MainWindow.xaml.cs` | `PeakCache`/`Spectrogram` written under gates but read lock-free from the UI (atomic refs, no memory barrier); track `Gain`/`Pan`/`Mute`/`Solo` read on audio threads while UI writes them | Publication via `Volatile.Write` or immutable snapshots; control values via volatile/snapshot |

## LOW / well-behaved areas

- `Audio/BufferedBlockWaveProvider.cs` (error paths, `ShutdownCompletion`), `Audio/PreparedPlaybackTransport.cs` (configure/publish), `Vst/LiveInstrumentTake.cs` (`peakGate`, disk IO correctly outside), `Vst/Vst3PatternSequencerProvider.cs` (`ringLock`), `Audio/StreamingWaveProvider.cs` (`TrySeek`/`TryGetLevelsAtFrame`), `Project/ProjectRecovery.cs` (`Lease`/`LeaseHandle.Dispose`), `Audio/WavFileAudioSource.cs` (`Dispose`), `Audio/MultitrackWaveProvider.cs` (publish paths), `Audio/PreparedMultitrackPlayback.cs` (`Release`/`Dispose`).
- Deliberately lock-free by design: `Audio/CapturePacketQueue.cs`, `Audio/HardwareReadAhead.cs`, `Audio/AudioCaptureBackends.cs`, `Project/MultitrackProject.cs` (`Volatile`/`Interlocked`), `Vst/Vst3ModulePool.cs` (`ConcurrentDictionary`; minor: `GetOrAdd` factory can run twice → duplicate native load, benign).
- `Project/ProjectStorage.cs` uses a `SemaphoreSlim SaveGate` (held across awaits by design, not a monitor).

## Nested-lock ordering map (pairs ever held simultaneously)

| # | Outer → Inner | Where |
|---|---|---|
| 1 | `renderGate` → `recordGate` | `Vst/InteractiveVstPreview.cs` `StartAudioRecording` |
| 2 | `publicationGate` → `lifetimeGate` | `Audio/PreparedPlaybackTransport.cs` `Dispose` → `Audio/BufferedBlockWaveProvider.cs` `Dispose` |
| 3 | `transportGate` (SemaphoreSlim) → `publicationGate` / session `gate` / `lifetimeGate` | `PreparedPlaybackTransport.ConfigureAsync` |
| 4 | `Gate` (SemaphoreSlim) → `lock (Leased)` | `Project/ProjectRecovery.cs` `ResolveAsync`/`Prune` |

**Verdict:** no reverse-order acquisition exists for any pair (every holder of an inner lock was checked). `AudioDocument`'s two gates are never nested; `Vst3PatternSequencerProvider`'s `ringLock`/`plugin` are always sequential. No monitor is held across an `await` anywhere.

## Recommended implementation order

1. ~~**ProjectRecovery TOCTOU** (finding 1)~~ — **done 2026-12-22** (tombstone fix, see above).
2. **RecordingEngine capture/writer gates** (findings 2–3) — requires hardware-in-the-loop recording tests.
3. **WavFileAudioSource per-consumer handles** (finding 4) — verify with playback under load.
4. **VST single-gate-per-plugin** (findings 6–8) — largest design change; do last and incrementally.
5. MEDIUM items can be picked up opportunistically; each is a small, local change.
