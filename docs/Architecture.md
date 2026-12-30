# Architecture

## Application and documents

WaveBench Pro is a Windows x64 WPF application targeting .NET 10 with NAudio 3.4.0, VST3/SoundFile hosting, NAudio.Lame and a Windows libsndfile runtime.

AudioDocument owns state and undo. WAVs can reference source segments with independent IAudioSource readers; compressed imports decode into memory. Waveform peaks/spectra are separate background work. History has no fixed count limit, but disk/memory capacity still applies.

## Rendering

`ClipEditing` is the shared audio split/range-removal path for the EditView
transition and sequencer actions. It prepares the dry clip once, including
clip-local gain/fades/stretch, then creates new audio documents. Track/master
inserts are excluded from that preparation, preventing double processing.
These operations currently require at most 128 MiB raw/rendered clip audio and
remain distinct from non-destructive edge trim: format 5 stores source windows, read by AudioSliceSource in both playback and block export.
ProjectWorkspace and ProjectHistory provide session-local clip undo/redo. See [Clip workflow](ClipWorkflow.md).

MultitrackProject holds tracks/clips. BlockMixdownRenderer sums sequential blocks using an active-clip interval index. Resampling and WSOLA retain sequential state. VST tracks are prepared as private, length-limited float WAVs with insert order preserved.

Float mixing retains headroom; quantization/encoding happens at export. Peak clipping is a separate effect.

## Experimental transport

PreparedMultitrackSession renders occupied tracks using the block kernel. No cross-session reuse is performed; changes create a new snapshot/preparation.

PreparedMultitrackPlayback serializes generations and owns even unpublished queues until workers/cancellation complete. Session completion includes active readers and actual lease cleanup.

BufferedBlockWaveProvider is a bounded single-producer/single-consumer ring. A dedicated producer performs disk IO and mixer controls. The callback copies blocks, records positions and signals space; it does not call plugins, decode or wait for the producer. Underrun silence pauses the source timeline.

A fixed position history approximates the audible cursor from delivered frames and backend-reported latency. These values do not measure acoustic roundtrip latency. Selection bounds are independent of seeks.

## Ownership and errors

Private cache files use ownership markers, active leases and a process-shared 16-GiB reservation budget. Orphan cleanup only removes recognized files under a verified inactive lease. Other processes can still change free disk space.

Stop requests cancellation with bounded waiting. Success follows actual worker/lease completion; timeout differs from cleanup error. Synchronous native/plugin/driver/filesystem calls cannot be forcibly interrupted.

Recording uses a dedicated writer and preallocated bounded packet queue. Native span callbacks only copy data; overflow/discontinuity stops capture and preserves a partial WAV instead of silently dropping material.

## Hardware backends

AudioHardwareBackend centralizes endpoint enumeration, capability queries and playback/capture adapters. NAudio 3.4.0 WasapiPlayerBuilder / WasapiRecorderBuilder replace obsolete WASAPI constructors. Both development and portable builds include ASIO (with optional input monitoring) and WASAPI (Shared/Exclusive) alongside native compressed-audio codecs (WAV, MP3, FLAC, OGG, Opus). Shared remains the default. Exclusive playback validates the explicit source/output format without an implicit backend fallback.

Both previous and prepared multitrack engines feed the same hardware abstraction. File-backed and live-plugin providers use HardwareReadAhead: the producer runs file IO/plugin processing and the native callback copies bounded blocks. Memory-backed previous-engine audio and already buffered prepared playback avoid an additional queue. No cross-session cache reuse or mixer architecture change was added.

AudioPlaybackLifetime retains sources when native retirement fails and prevents a concurrent replacement. Native close must finish before releasing read-ahead workers/endpoints. BufferedBlockWaveProvider shutdown includes its wait-handle disposal after active reads finish. Native calls can still block indefinitely without isolation.

Stable endpoint IDs/driver names and modes persist independently for input/output. Native device/default/format notifications stop the affected stream and require explicit reselection. Default output binding does not imply automatic default-input recording. See [Audio hardware](AudioHardware.md).

## Build and packaging

The application version is defined in [Directory.Build.props](https://github.com/radioman82/WaveBenchPro/blob/main/Directory.Build.props). `global.json` pins the SDK; `packages.lock.json` pins application dependency resolution.

```powershell
dotnet restore .\WaveBenchPro.sln --locked-mode
dotnet test .\tests\WaveBenchPro.Tests\WaveBenchPro.Tests.csproj -c Release --no-restore --filter "Category!=Hardware"
dotnet test .\tests\WaveBench.Mcp.Tests\WaveBench.Mcp.Tests.csproj -c Release --no-restore
dotnet build .\WaveBenchPro.sln -c Release --no-restore
pwsh -File .\scripts\Publish-Portable.ps1
```

The script requires a clean committed source tree, performs locked restore/self-contained win-x64 Release publish into a fresh ignored directory, copies public instructions/notices, creates a ZIP and computes SHA256SUMS.txt. It packages the single `WaveBenchPro.exe` binary (which also hosts `--mcp` and `--vst-job` modes) with embedded version and source commit. BUILD.json records source identity and binary hashes. It rejects existing directories rather than deleting them. Extract the complete ZIP, keeping the files together.

Public packages use `BetaProfile=true` with `EnableCompressedAudio=true`: WAV, MP3, FLAC, OGG, Opus, WASAPI, and ASIO are all enabled. Ordinary source builds also restore all relevant packages through NuGet, with codec sidecars copied beside the output binary.

Deterministic compiler paths are enabled. This is a repeatable procedure, not a claim of byte-identical output across toolchains/ZIP timestamps.

Tests include simulated failures. Benchmarks are separate; playback/device-check modes really use audio hardware. Short success does not establish long-session reliability.

RF64 and WASAPI Exclusive capture are not supported. Standard RIFF/WAV size limits apply. Live VST3 processing and plugin editors run in-process; scanning, offline rendering and preset/effect auditioning use isolated workers. A faulty live plugin can still hang or crash the host. Device buffer sizes do not establish acoustic roundtrip latency or glitch-free operation on every system.

The peak clipper is not a lookahead limiter. `scan_samples` reads BPM hints from filenames; `analyze_audio` estimates tempo from audio with confidence scores. Loop extraction assists sample preparation and still needs listening and manual adjustment when appropriate.

## P0-01 workflow services

AudioWorkingCopy writes isolated float WAVs in blocks; ClipEditSession validates the original target/version, applies one placement and restores the captured project view. Shared project sources opened in standalone EditView first receive an independent copy. DocumentRecovery and ClipEditSession.RecoverySnapshot preserve working edits in portable generations. Conflict copies are recovered separately, never forced over a changed target.

ClipOperations supplies shared clip validation/mutation semantics to the sequencer and MCP edit_clip; ProjectWorkspace owns their history. ProjectStorage is the common atomic persistence path. InstrumentAudioVersions explicitly preserves the previous track as a muted version or replaces its audio only after confirmation; missing instrument descriptors remain serializable.

All MCP project, track, clip, effect, and instrument-preset mutations route through the unified `ProjectWorkspace.ExecuteProject` transaction contract (including exact sub-beat `place_clip`, atomic `place_clips_batch`, and `apply_instrument_preset` with pre-validation and snapshot rollback), guarded by `ViewModelArchitectureTests`. Music skills are readable Markdown instructions; they do not automatically train a model or save user feedback. More persistent musical learning and autonomous production remain development goals.

## Modular architecture & boundaries

- **MVVM ViewModels (`Ui/ViewModels/`):** Presentation state and commands for project workspace, document session, playback, track list, recording, VST browser, and workspace layout live in WPF-free ViewModels decoupled via `IDialogService` and `IStatusReporter`.
- **Session abstraction (`Ui/Services/IProjectSession.cs`):** `McpServer` and UI services interact with the active project through `IProjectSession` instead of referencing `MainWindow` directly.
- **Vendor adapters (`Vendors/`):** Pure C# vendor-neutral adapter registry (`VendorRegistry.cs`) and isolated plugin-specific adapters (e.g., `Vendors/Arturia/`), kept out of `Audio/`, `Vst/`, and `Project/` (no bundled third-party binaries or DLLs).
- **Native SQLite reader (`Audio/WinSqlite.cs`):** `WinSqliteReader` reads vendor preset databases read-only via Windows built-in `winsqlite3.dll`, removing any Python dependency from catalog scanning.
- **Audio-Critic (`Audio/AudioCritic.cs` + optional `tools/audio-critic/clap_worker.py`):** Stage-1 deterministic DSP analysis runs purely in C#. Optional Stage-2 zero-shot semantic tagging runs in an isolated Python JSONL worker (`UseShellExecute = false`, `ArgumentList`) only after explicit setup via `scripts/Setup-AudioCritic.ps1`.
