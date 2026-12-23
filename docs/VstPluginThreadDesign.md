# VST Plugin Thread Confinement — Design (Option B)

Date: 2026-12-23 · Status: **design proposal — no code changed yet** · Supersedes the split-brain locking analyzed in [ConcurrencyAudit.md](ConcurrencyAudit.md) findings 6–8.

## 1. Problem

Plugin-instance access is currently governed by different locks depending on the call path:

| Path | Thread | Lock today |
|---|---|---|
| Interactive preview render (`InteractiveVstPreview.Read`) | RT audio thread | `renderGate` |
| Preset change / state save / preset file (`VstPluginDialog`) | UI thread | `lock (plugin)` |
| Pattern sequencer pump (`Vst3PatternSequencerProvider`) | UI dispatcher timer (RT thread if constructed without dispatcher) | `lock (plugin)` |
| Offline render (`Vst3OfflineRenderer.RenderInstrumentNotes`) | UI / STA / MCP threads | `lock (plugin)` |
| State save during preview (`MainWindow.VstHosting` via `WithRenderGate`) | UI thread | `renderGate` |

Two different locks on one native resource → concurrent native calls into a single plugin instance (crash risk), and the RT thread can be blocked by UI-held gates across long native calls (dropouts).

## 2. Goals and non-goals

**Goals**
- G1: No two threads ever call into the same plugin instance's audio-processing API concurrently.
- G2: The RT audio thread never blocks on a UI-held lock and never waits on disk or native calls.
- G3: Long native operations (offline render, preset save, state capture) never run on the UI thread.
- G4: Incremental migration — every step ships as a testable EXE.

**Non-goals**
- Changing the VST3 editor GUI model (see §4).
- Rewriting NAudio.Vst3 internals.
- Changing project file formats or the MCP protocol.

## 3. Thread model

**One dedicated plugin thread per plugin instance** (long-running thread, like the existing recording drain worker). All audio-processing native calls for that instance execute on it:

- `process()` / instrument render (`IMidiInstrument.Read`)
- MIDI note on/off, program changes, panic/all-notes-off
- state capture/restore that affects rendering (`GetState`/`SetState`, program lists)
- offline rendering of note patterns

**Command queue (UI → plugin thread):** a bounded `Channel<PluginCommand>` (or `BlockingCollection`) per instance. Commands carry a `TaskCompletionSource` for the result:

| Command | Issued by | Result |
|---|---|---|
| `SendMidiNote(on/off, note, velocity)` | UI (live play), sequencer | completed when processed |
| `SetProgram(index)` / `Panic()` | UI dialog | completed when processed |
| `CaptureState()` / `RestoreState(chunk)` | UI dialog, `MainWindow.VstHosting` | returns state chunk |
| `SavePreset(path)` | UI dialog | native capture on plugin thread, **file write back on the caller's thread** (G3) |
| `RenderOffline(notes, …)` | UI / MCP / SampleFactory | renders on plugin thread, returns samples |

**Frame flow (RT path):** the plugin thread renders ahead into a **lock-free SPSC ring of float blocks** (pattern already proven in `BufferedBlockWaveProvider` / `CapturePacketQueue` / `HardwareReadAhead`). The RT `Read` only copies blocks out of the ring — never touches the plugin. Underrun → output silence and count it (metric exists: `UnderrunCount`).

## 4. VST3 editor nuance (important)

VST3 separates audio processing (`IComponent.process`) from the editor GUI (`IEditController` + platform editor window). The **editor window and its message pump stay on the UI thread** — that is the standard hosting model and must not change. What moves to the plugin thread is everything that mutates or reads *rendering* state. Parameter/ program changes that the editor itself triggers are forwarded by the plugin internally; the host-side rule we enforce is: **the host never calls rendering-state APIs from the UI thread anymore** — it sends commands to the plugin thread instead.

## 5. Latency budget (must be measured, not assumed)

Render-ahead adds latency to live preview and live MIDI monitoring:

- Ring depth × block size = added buffering latency (e.g. 4 blocks × 256 frames @ 48 kHz ≈ 21 ms).
- Live MIDI: key press → command queue → plugin thread → render → ring → RT out. Target: keep total under ~30–40 ms so monitoring feels immediate; tune block size/ring depth per backend.
- The sequencer actually **improves**: its timing moves off the imprecise 10 ms UI `DispatcherTimer` onto the plugin thread's sample-accurate clock.

These numbers are hypotheses — they are validated with the user's hardware in increment 5 (§7), not assumed.

## 6. What happens to today's locks

| Today | After Option B |
|---|---|
| `renderGate` (preview) | removed — RT reads only the SPSC ring |
| `lock (plugin)` (dialog, sequencer, offline renderer) | removed — replaced by command queue |
| `WithRenderGate` (`MainWindow.VstHosting`) | replaced by `CaptureState` command |
| `recordGate` (MIDI recording state) | stays (managed state only, no native calls) |
| `ringLock` (sequencer) | stays if the sequencer keeps its own ring; otherwise replaced by the shared SPSC ring |

## 7. Migration increments (each ships as a test EXE to the desktop test folder)

| # | Increment | Findings addressed | Risk |
|---|---|---|---|
| 1 | `PluginThread` infrastructure: dedicated thread + command queue + `Task`-based commands; no behavior change (all current callers still work) | — | low |
| 2 | Route `VstPluginDialog` preset/state/preset-file access through commands; preset file write happens on the caller thread after state capture | 8 (UI file IO) | medium |
| 3 | Move sequencer pump onto the plugin thread (sample-accurate clock instead of UI timer) | 6 (sequencer part), 8 | medium — timing behavior changes, needs musical testing |
| 4 | Offline renderer executes via `RenderOffline` command on the plugin thread | 8 (multi-second render off UI) | medium |
| 5 | Interactive preview: render-ahead SPSC ring; RT `Read` copies only; `TryEnter`-free by construction; `Panic`/state commands via queue | 6 + 7 (core) | **high** — latency/buffering behavior changes; extensive user testing required |
| 6 | Remove `renderGate`/`lock (plugin)` split-brain; delete `WithRenderGate`; final lock-ordering re-audit | 6 + 7 (cleanup) | medium |

Increments 1–4 can ship without touching the RT path. Increment 5 is the behavioral heart and gets the most testing time.

## 8. Test plan

- **Per increment:** full suite (661+ tests, `Category!=Hardware`) + format gate + publish test EXE.
- **Hardware (user):** live preview while changing presets, saving state, saving preset files; pattern sequencer playback timing; offline render of a pattern while preview plays; live MIDI monitoring latency feel.
- **Native probes:** existing `Hardware`-category tests (Halion/VST3 native probes) run manually per increment.
- **Regression watch:** `InteractiveVstPreviewTests`, `BlockVstTrackTests`, `Vst3OfflineRendererTests`, `LiveInstrumentRecordingTests`, `Vst3*Tests` after every increment.

## 9. Risks and open questions

1. **Latency feel** (§5) — the main UX risk of Option B; mitigated by tuning, validated in increment 5.
2. **NAudio.Vst3 thread assumptions** — `Vst3Plugin`/`LiveMidiInstrument` must tolerate all process calls coming from one non-UI thread; verify against NAudio sources before increment 1 closes.
3. **Editor-triggered parameter changes** while the plugin thread renders — plugin-internal synchronization is the VST3-standard answer; verify with real plugins (Halion, Dexed, Jun-6).
4. **MCP/job runners** currently call into rendering from their own threads — they become command issuers (no design change, just routing).
