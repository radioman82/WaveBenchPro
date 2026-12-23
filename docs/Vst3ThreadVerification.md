# NAudio.Vst3 3.4.0 — Source-Verifikation der Thread-Annahmen (T1–T4)

Date: 2026-12-23 · Status: **verified** · Zugehörig zu [VstPluginThreadDesign.md](VstPluginThreadDesign.md) v3, Abschnitt 3.

Quelle: `naudio/NAudio`, Pfad `src/NAudio.Vst3`, Ref `refs/tags/v3.4.0` (sha `012a90b`). Alle 19 Dateien unter `src/NAudio.Vst3` sind identisch zwischen `v3.4.0` und `main`. Zeilenangaben beziehen sich auf diese Dateien. Read-only-Inspektion, keine Änderungen am NAudio-Code.

## T1 — Noten-Marshaling

- `SendNoteOn`/`SendNoteOff`/`AllNotesOff` (Vst3Plugin.cs L1491–1522) rufen nie nativ auf: `_activeNotes` (`ConcurrentDictionary`, L108) + `_liveEvents` (`ConcurrentQueue<(long TargetSample, Event Ev)>`, L105) — lock-free.
- Konsumiert innerhalb `Process` (L1350, L1378–1379): `DrainLiveEventsIntoPending()` (L1824) → `DispatchPendingLiveEvents(blockEnd, numSamples)` (L1842).
- Einziger Lock der Klasse: `_clockLock` (L136) — Critical Section mit zwei Stores/Loads (L1318–1322 writer, L1807 reader), **niemals über den nativen Call hinweg** (`_processor.Process(ref data)`, L1400). Kein `Monitor.Wait`/Latch/blocking irgendwo.
- **Folge für striktes B:** Noten über den Plugin-Thread zu routen ist sicher; NAudio-Queue wird auf dem Thread konsumiert, der `Process` ausführt (= Plugin-Thread) — konsistent, kein Double-Queueing, kein Deadlock auch nicht re-entrant.

## T2 — Read/Render-Affinität

- `Vst3InstrumentSampleProvider.Read` (L88) → `_plugin.Process(...)` L126; `Vst3EffectSampleProvider.Read` (L131) → `ReadCore`/`ReadFromSource` → Process L200, Tail-Phase L242.
- **Keine Thread-Affinitäts-Durchsetzung**: kein `ManagedThreadId`-Capture, kein Thread-Check in `Vst3Plugin.cs` oder den Providern. "Audio render thread" ist nur Dokumentation (Instrument L22–23, Effect L41: "strictly single-consumer").
- `Read` kann auf einem beliebigen dedizierten Thread laufen — aber **single-consumer**: konkurrierende `Read`s würden auf Scratch-Buffern (`_inputBlock`/`_outputBlock`/`_scratchInput`) und audio-thread-eigenem State (`_pendingLiveEvents`, `_inputBuffers`, `_samplePosition`) racen.
- **Folge:** kein managed Blocker für einen dedizierten Render-Thread. Restrisiko plugin-seitig (RT-Prioritäts-Annahmen) → Hardware-Probes (Halion/Dexed/Jun-6) bleiben geplant.

## T3 — Process-Threading

- `Process` (L1277–1428): Arg-Validierung → De-Interleave nach `_inputBuffers` → `_outputBuffers` leeren → Clock-Snapshot unter `lock (_clockLock)` (L1318–1322, zwei Stores) → Parameter-Writes zu Blockbeginn in `inputParameterChanges` drainen (L1330–1342) → bei Instrumenten Events in `IEventList` drainen (L1353–1379) → `ProcessData` (u. a. `ProcessMode = Offline`, L1386) → nativer Call L1400 (wirft bei hr ≠ kResultOk, L1405–1408) → Re-Interleave → `_samplePosition += numSamples` (L1427).
- Host-seitige Helfer (`Vst3HostParameterChanges`/`Vst3HostEventList`) sind lock-free plain `List`/`Dictionary` mit der dokumentierten Annahme, dass nichts host-seitig sie während des Audio-Calls berührt.
- `SetParameterNormalized` (L850–864): enqueued (`_immediateParamChanges`, L863) **und** spiegelt sofort auf dem Aufrufer-Thread via `controller.SetParamNormalized` (L864) — Kommentar L859–862: Parameters-API ist *"single-threaded per the VST 3 controller contract: drive it from one thread"*.
- **Folge:** striktes B (alle Parameter-Calls auf den Plugin-Thread) erfüllt genau diesen Vertrag.

## T4 — State-APIs

- `SaveState` (L950–970): ruft **beide** `IComponent::getState` (L955) und `IEditController::getState` (L956) und bündelt sie mit "V3ST"-Magic + Version. **Kein Lock, keine Processing-Klammer.**
- `LoadState` (L981) → `ApplyComponentAndControllerState` (L1032–1085): SDK-"not processing"-Klammer — Kommentar L1037–1048: *"The SDK forbids calling setState while a process() is in flight, so we toggle processing off and back on."* Aber: `SetProcessing(0)` ist ein nativer Call **an das Plugin**, keine Mutual Exclusion — er wartet nicht auf ein in-flight `process()` auf einem anderen Thread. `_processing` ist ein plain, unsynchronisiertes `bool`. Danach: `component.SetState` (L1058), `controller.SetComponentState` (L1061), `controller.SetState` (L1065), Queued-Writes verwerfen (L1069), `SetProcessing(1)` (L1075–1082).
- `SavePreset` (L1094–1111): gleiche getState-Captures (L1108–1109) + `Vst3Preset.Write(...)` (L1110). `LoadPreset` (L1120–1150) → gleicher Apply-Pfad.
- Gleichzeitiger State-Call während in-flight `Process`: auf managed Ebene **truly unsafe**, kein Guard. Der Caller muss serialisieren.

## Gesamt-Inventar der Synchronisation in `Vst3Plugin`

1. `_clockLock` (L136) — nur Clock-Snapshot zwischen `Process` und `Send*`/`ComputeTargetSample`.
2. Lock-free `ConcurrentQueue`/`ConcurrentDictionary` für Cross-Thread-Event/Parameter-Marshaling (L105, L108, L117–118, L156).

**Kein** Lock/Latch/Guard serialisiert `Process` gegen `SaveState`/`LoadState`/`SavePreset`/`LoadPreset`, die Parameters-API, `Initialise` oder `Dispose`. Klassen-Doku L34–37: *"`Dispose` is **not** synchronised against an in-flight `Process` — disposing while the audio thread is inside `Process` releases the native objects underneath it."* — **Der Caller ist vollständig für die Serialisierung verantwortlich.**

## Konsequenz für WaveBenchPro

- Das heutige Split-Brain (`lock (plugin)`/`renderGate` aus verschiedenen Threads) ist nativ wirklich unsicher (T4) — striktes Option B beseitigt das by construction.
- T1/T3 bestätigen: Noten + Parameter auf einen Thread zu ziehen ist NAudio-konsistent.
- T2: kein managed Blocker für einen dedizierten Render-Thread; Restrisiko plugin-seitig → Hardware-Probes.
- Offen: Hardware-Probes T1–T4 (Increment 1/5, Kategorie `Hardware`, Halion/Dexed/Jun-6).
