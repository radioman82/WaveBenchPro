# Concurrency Audit

Date: 2026-12-22 · Scope: all 68 `lock` statements in the app codebase (`Audio/`, `Vst/`, `Ui/`, `Mcp/`, `Project/`, root) plus the repo-wide nested-lock ordering map.

Method: three independent read-only audits (audio core, VST/UI hosting, project/MCP/core) cross-checked against each other, followed by code-level verification of each HIGH finding before any fix was attempted. Locks are identified by file + method; line numbers refer to the state at audit time.

> **Status 2026-12-23: findings 1, 3, 4, 5, 9 FIXED (`b1d2734`, `a791606`, `6fc4ae3`, `73864f3`, `c4a31db`); finding 2 RECLASSIFIED (no deadlock shape); findings 6–8 OPEN (design decision required, options below). MEDIUM increment `4b57ffe`: volatile visibility for UI-written/RT-read fields (sequencer volume, isRecording, preview Volume/MonitorTrack/MonitorProject) and Cancel/Dispose moved outside the AudioDocument cache gates. Three provider-Dispose MEDIUM items were analyzed and deliberately DEFERRED (reasons in the table) — their lock-held state is load-bearing for StopAsync/publish protocols and cannot be moved without re-verifying those protocols with hardware tests.**

## Summary

| Risk | Count | Status |
|---|---|---|
| HIGH | 9 distinct findings | 5 fixed · 1 reclassified (no deadlock, residual stall risk documented) · 3 open (VST plugin access, findings 6–8) |
| MEDIUM | ~15 | open, small local changes; one row (RecordingEngine deferred continuation) fixed together with finding 3 |
| LOW | ~40 | well-behaved, no action needed |

Positive findings: **no monitor lock is held across an `await` anywhere**; **no reverse lock-ordering exists** for any nested pair; the real-time read paths of `BufferedBlockWaveProvider`, `PreparedPlaybackTransport`, `WavFileAudioSource` (since the finding-4 fix) and `CapturePacketQueue`/`HardwareReadAhead` are deliberately lock-free.

## HIGH findings (prioritized)

### 1. ProjectRecovery: TOCTOU between leased-check and recursive delete — data-loss potential ✅ FIXED (`b1d2734`)
- `Project/ProjectRecovery.cs` `ResolveAsync`/`Prune`: the leased-check happened under `lock (Leased)`, but the recursive `Directory.Delete` ran **after the lock was released**; `Lease` does not take the `Gate` semaphore, so a concurrent `Lease` could register a directory between check and delete → an actively open recovery generation could be deleted.
- **Fix:** a `PendingDelete` tombstone set guarded by the same `lock (Leased)`. `TryMarkPendingDelete` performs check-and-mark atomically; `ResolveAsync`/`Prune` delete only after marking and clear the mark in a `finally`; `Lease` refuses while a generation is marked. `LeaseHandle.Dispose` additionally uses `Interlocked.Exchange` + `TryGetValue` (double-dispose hardening).
- **Verified by:** `RecoveryLeaseIsRefusedWhileGenerationIsPendingDelete`, `RecoveryPendingDeleteMarkSkipsLeasedGenerations`, `RecoveryLeaseHandleConcurrentDisposeReleasesLeaseExactlyOnce`.

### 2. RecordingEngine: native driver calls under `captureGate` — ⚠ RECLASSIFIED (no deadlock shape)
- **Original claim:** `DeviceLost` arrives on a native callback thread that waits for `captureGate` while the UI holds it inside native `StopRecording` → deadlock cycle.
- **Code analysis (2026-12-22):** the claim does not hold. `DeviceLost` has exactly one caller, `MainWindow.xaml.cs` `HardwareChanged`, which is invoked via `hardwareMonitor.Changed += change => Dispatcher.BeginInvoke(...)` — i.e. **marshaled to the UI thread**. C# monitors are also re-entrant, so even a same-thread re-entry cannot deadlock. The remaining `StopHardwareCapture` callers are UI-thread paths plus the drain worker (`ObserveCaptureFailure`), and the native stop paths do not wait on threads that need `captureGate`.
- **Residual risk (real, lower severity):** native `StopRecording`/`Dispose` still run under `captureGate`, so the other thread (UI or worker) stalls for the duration of a driver stop — a UI-freeze risk with misbehaving drivers, not a deadlock. `capture` is additionally read lock-free in `HardwareStatus`/`CanCloseWithRetainedCapture` (UI-confined in practice).
- **Action:** deliberately NOT restructured — the native stop path cannot be verified without hardware-in-the-loop testing. If it is ever reworked, do it together with a recording-session redesign and hardware tests.

### 3. RecordingEngine: `writerGate` held across a multi-second blocking wait plus file IO ✅ FIXED (`a791606`)
- `CloseWriter` held `writerGate` across `Task.WhenAny(writerTask, Task.Delay(stopTimeout≈3s)).GetAwaiter().GetResult()`, then sink file-close and queue retirement — stalling `PendingFinalization`/`IsFinalizationPending` getters and `Start` for seconds on disk stalls.
- **Fix:** the drain wait and all disposes now run **outside** `writerGate`; a new `closeSerialize` lock serializes whole `CloseWriter` bodies and `Start` (via `StartCore`), preserving the Start-vs-CloseWriter mutual exclusion the original provided by holding `writerGate` across the wait (and additionally preventing CloseWriter from running mid-Start, which the original allowed). The deferred-cleanup continuation also retires its queue outside `writerGate`.
- **Verified by:** 5 full-suite runs + 24 targeted recording-test runs, all green (661/661). One flaky failure was observed once in an intermediate version of this change (Start interleaving during the drain wait — exactly the race the final `closeSerialize` design closes); it did not reproduce in 45+ runs of the final version.
- **Hardware note:** behavior under a real stalling disk/device should still be spot-checked with hardware before release.

### 4. WavFileAudioSource: one `readLock` serializes all disk IO, including the RT playback path ✅ FIXED (`6fc4ae3`)
- `ReadFrames` held `readLock` across seek+read+decode on a shared `FileStream` and shared decode buffer, so the RT playback thread queued behind background peak/spectrogram builds on one monitor → underrun / priority-inversion risk.
- **Fix:** reads are now position-independent `RandomAccess.Read` calls on a handle opened with `FileOptions.Asynchronous`; chunk buffers are rented from `ArrayPool<byte>` (no shared decode buffer, no RT-thread GC pressure); `BytesReadFromDisk` counts via `Interlocked`; `readLock` now guards only `disposed`/`activeReaders`, and `Dispose` waits for in-flight readers via `Monitor.Wait` — no IO under any lock.
- **Verified by:** the renamed `ConcurrentReadsFromDistinctRegionsAreCorrect` test (5 consecutive runs) plus the full suite; the disk-streaming test (`ReadFramesDoesNotLoadWholeFileIntoMemory`) still passes.
- **Hardware note:** playback under load with a real audio device should be spot-checked before release.

### 5. PreparedMultitrackPlayback: session gate held across per-track file opens ✅ FIXED (`73864f3`)
- `OpenRenderer` held the session `gate` across the `Renderer` constructor, which opens one `WavFileAudioSource` per track (file IO), stalling UI `Dispose` and worker `Release` on every playback reconfiguration.
- **Fix:** the reader slot is reserved under the gate (so a concurrent `Dispose` defers cleanup during construction), then the constructor runs outside the gate; a failed construction releases the reservation (cleanup errors are annotated on the original exception, matching the codebase pattern).
- **Verified by:** full suite (661/661) including `PreparedMultitrackPlaybackTests`.

### 6. VST hosting: split-brain locks on the same native plugin instance — OPEN (design required)
- `Vst/InteractiveVstPreview.cs` renders on the **RT audio thread** under `renderGate`, while UI threads access the same `Vst3Plugin` instance under `lock (plugin)` (`Ui/VstPluginDialog.cs` ~:1074/:1124/:1150, `Vst/Vst3PatternSequencerProvider.cs` ~:73/:140/:272, `Vst/Vst3OfflineRenderer.cs` ~:166). Two different locks, one native resource → concurrent native calls into a single plugin instance (crash risk; most VST3 SDKs are not thread-safe).
- **Why not blind-fixed:** `plugin.SavePreset` (NAudio) encapsulates native state capture AND file IO in one call, so it cannot be split into "snapshot under lock, write outside" without reimplementing native interop; and any per-call-site fix leaves the split-brain core untouched. The correct fix is one unified access model per plugin instance (see design options below) — a cross-cutting change over ~2,800 lines in `InteractiveVstPreview`, `VstPluginDialog`, `Vst3PatternSequencerProvider`, `Vst3OfflineRenderer` and `MainWindow.VstHosting`.

### 7. InteractiveVstPreview: RT audio thread blockable by UI-held `renderGate` — OPEN (part of the finding-6 design)
- `Panic` (~:155), `Dispose` (~:274) and `WithRenderGate` (~:184; callers run native `plugin.SaveState()` on the UI thread) hold `renderGate` across native calls while the RT `Read` (~:205) needs the same gate → audio dropouts / priority inversion. `Read` also reads `Volume`/`MonitorTrack`/`MonitorProject`, which the UI writes with no synchronization.
- **Candidate fix within the finding-6 design:** RT side uses `TryEnter` and outputs silence on contention; native panic/dispose run after the audio player is stopped; the three control fields become `volatile` or snapshot-based.

### 8. Long native render / file IO under `lock (plugin)` on the UI thread — OPEN (part of the finding-6 design)
- `Vst/Vst3OfflineRenderer.cs` `RenderInstrumentNotes` (~:166): lock held across the entire multi-second native render, invoked from UI/STA/MCP threads. `Ui/VstPluginDialog.cs` `savePresetBtn.Click` (~:1150): `plugin.SavePreset(...)` under the lock on the UI thread; the same plugin state is also read **without** the lock at ~:1041/:1060/:535.
- **Candidate fix within the finding-6 design:** offline renders move to a background/STA thread; all plugin state reads go through the unified gate.

### 9. Vst3MultiOutRenderer: process-wide `ModuleLock` across native module loads ✅ FIXED (`c4a31db`)
- A **static** gate was held across `LoadLibrary` + `GetProcAddress` + `InitDll()` — `LoadLibrary` runs `DllMain` under the Windows loader lock while holding `ModuleLock` (lock-ordering hazard) and serialized all module loads process-wide.
- **Fix:** `ConcurrentDictionary<string, Lazy<IntPtr>>` — each module loads under its own key lock (`LazyThreadSafetyMode.ExecutionAndPublication`); failed loads are evicted so a later open retries (preserving the original retry semantics).
- **Verified by:** full suite (661/661) + format gate.

## Design options for findings 6–8 (decision needed)

All three findings share one root cause: **plugin-instance access is governed by different locks depending on the call path**. Options:

| Option | Model | Pros | Cons |
|---|---|---|---|
| A | **One gate per plugin instance**, all paths (RT read, UI dialog, sequencer, offline render) route through it; RT side uses `TryEnter` + silence on contention | Single serialization point; minimal conceptual change | UI threads can still stall the RT thread when they hold the gate across long native calls (finding 8 remains unless those calls move off the UI thread) |
| B | **Thread confinement**: all native plugin calls marshaled to one dedicated plugin thread (command queue); RT read requests frames from that thread via the existing block queue | No concurrent native calls by construction; RT thread never blocks on UI | Largest rewrite; latency/buffering redesign of the preview path |
| C | **Stop-the-world transitions**: UI-thread plugin access (preset change, save/load state) is only allowed while the interactive preview is stopped; preview stop/join precedes every UI access | Small diff; uses existing stop machinery | Restricts UX (preset changes interrupt preview); still needs discipline to enforce |

**Recommendation:** evaluate A + moving long native calls (offline render, preset save) off the UI thread first; fall back to C as an interim mitigation. Whatever is chosen, verify with the existing `Hardware`-category native probe tests (Halion etc.) plus a manual stress test: change presets / save state while a live preview plays, and watch for dropouts and crashes.

## MEDIUM findings (compact)

| Location | Issue | Recommended fix | Status |
|---|---|---|---|
| `Audio/AudioDocument.cs` ~:302/:342/:448/:455/:1252/:1263 | `CancellationTokenSource.Cancel()`/`Dispose()` executed **inside** `peakCacheGate`/`spectrogramGate` | Swap CTS under the gate, call `Cancel()`/`Dispose()` after releasing | **fixed** (`4b57ffe`) |
| `Audio/BufferedBlockWaveProvider.cs` `Dispose` ~:202 | Holds `lifetimeGate` while invoking `CancelAsync()` and async cleanup methods | Set flags under lock, start cleanup after releasing | **deferred**: completion-task assignment under the lock is load-bearing for `StopAsync` (moving it out lets `ShutdownCompletion` read stale `CompletedTask` and report premature success); async prefixes yield immediately, so hold time is minimal |
| `Audio/MultitrackWaveProvider.cs` `UpdateTrackEffects` ~:48 | Gate held across `PreparationCancellation.Cancel()` and `Task.Run` | Snapshot under gate, cancel/publish outside | **deferred**: `PreparationVersion`/`State` publish protocol with generation checks must be re-verified as a whole; do together with hardware playback tests |
| `Audio/PreparedPlaybackTransport.cs` `Dispose` ~:163 | Holds `publicationGate` while disposing queues and `stopping.CancelAsync()` | Detach under lock, dispose outside | **deferred**: queue detach/dispose interacts with the in-flight `ConfigureAsync` publish protocol (generation counters); re-verify as a whole with hardware tests |
| `Audio/RecordingEngine.cs` deferred continuation | Re-acquired `writerGate` around `queue?.Dispose()` | Retire queue outside the gate | **fixed with finding 3** (`a791606`) |
| `Audio/StreamingWaveProvider.cs` `Read` ~:279 | RT audio thread takes `bucketLock` for the per-sample metering loop | Lock-free SPSC ring with volatile indices | open (RT ring redesign, do with hardware tests) |
| `Vst/InteractiveVstPreview.cs` `StartAudioRecording` ~:171 | Nested `renderGate → recordGate` while UI waits on the audio-held gate | Set `audioTake` under gate, start MIDI recording after releasing | open (part of 6–8 design) |
| `Vst/Vst3PatternSequencerProvider.cs` ~:140 | `volume` written by UI without any lock | Make `volume` volatile | **fixed** (`4b57ffe`) |
| `Audio/RecordingEngine.cs` | `isRecording` (plain bool) cross-thread | `volatile`/`Volatile.Write` | **fixed** (`4b57ffe`) |
| `Audio/AudioDocument.cs` + `MainWindow.xaml.cs` | `PeakCache`/`Spectrogram` read lock-free from UI; track `Gain`/`Pan`/`Mute`/`Solo` read on audio threads while UI writes | `Volatile.Write` publication or immutable snapshots | open (PeakCache/Spectrogram publication); track controls open |

## LOW / well-behaved areas

- `Audio/BufferedBlockWaveProvider.cs` (error paths, `ShutdownCompletion`), `Audio/PreparedPlaybackTransport.cs` (configure/publish), `Vst/LiveInstrumentTake.cs` (`peakGate`, disk IO correctly outside), `Vst/Vst3PatternSequencerProvider.cs` (`ringLock`), `Audio/StreamingWaveProvider.cs` (`TrySeek`/`TryGetLevelsAtFrame`), `Project/ProjectRecovery.cs` (`Lease`/`LeaseHandle.Dispose`), `Audio/MultitrackWaveProvider.cs` (publish paths), `Audio/PreparedMultitrackPlayback.cs` (`Release`/`Dispose`).
- Deliberately lock-free by design: `Audio/CapturePacketQueue.cs`, `Audio/HardwareReadAhead.cs`, `Audio/AudioCaptureBackends.cs`, `Project/MultitrackProject.cs` (`Volatile`/`Interlocked`), `Vst/Vst3ModulePool.cs` (`ConcurrentDictionary`; minor: `GetOrAdd` factory can run twice → duplicate native load, benign), `Audio/WavFileAudioSource.cs` reads (since `6fc4ae3`).
- `Project/ProjectStorage.cs` uses a `SemaphoreSlim SaveGate` (held across awaits by design, not a monitor).

## Nested-lock ordering map (pairs ever held simultaneously)

| # | Outer → Inner | Where |
|---|---|---|
| 1 | `renderGate` → `recordGate` | `Vst/InteractiveVstPreview.cs` `StartAudioRecording` |
| 2 | `publicationGate` → `lifetimeGate` | `Audio/PreparedPlaybackTransport.cs` `Dispose` → `Audio/BufferedBlockWaveProvider.cs` `Dispose` |
| 3 | `transportGate` (SemaphoreSlim) → `publicationGate` / session `gate` / `lifetimeGate` | `PreparedPlaybackTransport.ConfigureAsync` |
| 4 | `Gate` (SemaphoreSlim) → `lock (Leased)` | `Project/ProjectRecovery.cs` `ResolveAsync`/`Prune` |
| 5 | `closeSerialize` → `writerGate` / `captureGate` | `Audio/RecordingEngine.cs` `Start`/`CloseWriter` (new, since `a791606`) |

**Verdict:** no reverse-order acquisition exists for any pair (every holder of an inner lock was checked). `AudioDocument`'s two gates are never nested; `Vst3PatternSequencerProvider`'s `ringLock`/`plugin` are always sequential. No monitor is held across an `await` anywhere.

## Implementation status and next steps

1. ~~Finding 1 (ProjectRecovery TOCTOU)~~ — done (`b1d2734`).
2. ~~Finding 3 (CloseWriter wait under writerGate)~~ — done (`a791606`); finding 2 reclassified (see above).
3. ~~Finding 4 (WavFileAudioSource readLock)~~ — done (`6fc4ae3`).
4. ~~Finding 5 (OpenRenderer gate across file opens)~~ — done (`73864f3`).
5. ~~Finding 9 (ModuleLock)~~ — done (`c4a31db`).
6. **Findings 6–8 (VST plugin access)** — open; decide between design options A/B/C above, then implement incrementally with the `Hardware` native probe tests and a manual stress test (preset changes / state save during live preview).
7. **Small safe MEDIUM items** — partially done in `4b57ffe` (volatile fields, AudioDocument cache-gate cancels); the three provider-Dispose items are deferred with documented reasons (see table); `PeakCache`/`Spectrogram` publication and track-control snapshots remain open.
8. **Hardware spot-checks before the next release:** recording under a stalling disk/device (finding 3), playback under load (finding 4), live VST preview stress (findings 6–8). A test EXE of the current `main` is published to the user's desktop test folder after each increment.
