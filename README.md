# WaveBench Pro

WaveBench Pro (`main`) includes **VST3 Instruments (VSTi)** with offline rendering and real-time pattern preview, the **WaveBench MCP Server** (27 production tools) for AI-driven music and audio production, Master Bus Effect Chains (native & VST3) with global chain bypass, Sample Factory batch rendering, smart audio editing/analysis, external genre skills (`italo-disco`, `house`, `synthwave`, `techno`, etc.), UNC network storage support, and fast editing/navigation workflows (split/trim, selection history, zoom-to-selection/history, and named markers). Project format 3 preserves view/loop state, master effects, chain bypasses, named markers, VSTi/MIDI metadata, and reads format 2. Saves are transactional and cancellable. See [Project format](docs/ProjectFormat.md). (Source builds additionally support MP3, OGG, FLAC, Opus and ASIO; the public portable ZIP uses the WAV/WASAPI release profile.)

[Deutsch](README.de.md) · [User guide](docs/UserGuide.md) · [Architecture](docs/Architecture.md)

A Windows audio editor and multitrack sequencer with AI MCP integration. Built with C#, WPF, .NET 9 and NAudio.

![Waveform editor](docs/images/editor.png)

## Download and start

The **v0.5.0** release is available as a self-contained portable package. See [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases) and the [MCP Tool Reference (27 Tools)](docs/McpTools.md).

Extract the entire portable ZIP into a writable folder and run **WaveBenchPro.exe** (GUI) or **`WaveBenchPro.exe --mcp`** (MCP Server over `stdio`). The self-contained package includes the .NET runtime; users do not need the .NET SDK. Builds are currently unsigned.

**Platform:** Windows 11 x64 with a working WASAPI audio device. Disk and memory needs depend on the material/effects; multitrack preparation can use shared disk cache.

### Portable release profile vs. source build (important for users)

The public GitHub portable ZIP is intentionally built with **`-p:BetaProfile=true`** to avoid redistributing third-party LGPL codec binaries (`libsndfile`, `LAME`, `mpg123`) and unverified ASIO driver paths:

- **What works out of the box in the portable ZIP:**
  - Full **WAV** import, editing, effects, multitrack sequencer, `.wbproj` project save/open/recovery, and WAV mixdown export
  - **VST3 effects & VST3 instruments (VSTi)** (installed separately by the user)
  - **WASAPI** Shared & Exclusive playback, recording (Shared/Loopback), and **MCP Server** (`WaveBenchPro.exe --mcp`)
- **What is disabled in the portable ZIP:**
  - **No MP3, FLAC, OGG Vorbis, or Opus** import/export (WAV only)
  - **No ASIO** audio driver support (WASAPI only)
  - **Cannot be unlocked by copying DLLs:** Because `#if BETA_PROFILE` compiles those format/ASIO paths out of `WaveBenchPro.exe`, dropping external codec DLLs next to the executable will **not** enable them.
- **How to get MP3/FLAC/OGG/Opus & ASIO:**
  - Build from source yourself (see [Build and test](#build-and-test) below). Install the Windows **.NET 9 SDK** matching `global.json` and run `dotnet build -c Release` — NuGet automatically restores the native codec packages (`org.sndfile.runtime.win-x64`, `NAudio.Lame`) and enables ASIO.

## Features

- **WaveBench MCP Server (27 Tools):** Integrated Model Context Protocol server over `stdio` JSON-RPC 2.0 (`scan_samples`, `create_project`, `open_project`, `add_track`, `update_track`, `add_clip`, `edit_clip`, `checkpoint_project`, `set_track_effects`, `set_master_effects`, `save_project`, `render_mixdown`, `play_project`, `get_project_summary`, `list_instruments`, `get_instrument_details`, `render_instrument_clip`, `audition_instrument_presets`, `list_vst_effects`, `audition_effect`, `analyze_audio`, `import_midi`, `export_midi`, `smart_edit_audio`, `sample_factory_batch`, `get_music_skill`, `evaluate_mix_quality`).
- **Master Effect Chain & Global Chain Bypass:** Configure native and VST3 effect chains on the multitrack master bus (GUI, playback, block mixdown, `.wbproj`, and MCP `set_master_effects`) and toggle global chain bypass (`bypass_chain`) while preserving individual slot `Enabled` states.
- **Media Integrity & Export Validation:** Validates all clip source files before mixdown/export and reports missing, unreadable, or externally modified files with track/clip details.
- **High-FPS EditView & 16-Track Fullscreen Sequencer:** `RenderTargetBitmap` waveform caching, `SequencerPlayheadOverlay` decoupling cursor updates from track vector redraws, and hardware/256-frame `StereoLevelMeter` synchronization.
- **Editing, Zoom & Named Markers:** Split at cursor (EditView & Multitrack clips), trim to selection, restore last selection independent of audio undo, zoom to selection, zoom history (`Vorheriger Zoom`), and persistent named `ProjectMarker`s (`F2` / `Shift+F2`).
- **Sample Factory & Smart Audio Editor:** Batch sample generation with JSON manifests and library filtering, silence/transient detection, auto-slicing, zero-crossing crossfade loops, normalization, and signal-based BPM/key/spectral analysis with confidence scores.
- **External Music Skills & Quality Control:** Versioned Markdown genre skills outside the executable (`skills/music/italo-disco.md`) and structured technical/creative quality scorecards.
- **VST3 Instruments (VSTi) & Offline Rendering:** Scan installed VST3 instruments, audition patterns/notes in real time, and render MIDI/patterns offline into audio clips or multitrack tracks.
- **Audio Formats & Codecs:** WAV import/export in the portable release (`BetaProfile`); source builds additionally include MP3 (LAME), Ogg Vorbis, FLAC, Opus, and `libsndfile` via NuGet.
- **UNC Path Support:** Load and save projects directly from SMB/NAS network shares (`\\server\share\...`).
- Versioned `.wbproj` multitrack projects with atomic saves, source hashes,
  durable assets for edited/recorded audio and local recovery generations.
  See [Project format](docs/ProjectFormat.md).

- Waveform selection, cut/copy/paste/delete, undo/redo and selection playback loops.
- File -> New Audio File (`Ctrl+N`) for blank audio buffers, fast EditView switching, and sample double-click activation.
- Linear rotary knobs with `Shift` precision mode, selection-anchored zoom, and polyline waveform rendering.
- Block-based WAV access with background waveform analysis and WAV export.
- Waveform/spectrogram, independent horizontal/vertical zoom and reset.
- Stereo peak/RMS metering, peak hold and clipping indication.
- WASAPI Shared by default, with optional Exclusive playback and separate input/output settings. See [audio hardware](docs/AudioHardware.md).
- Gain, normalization, fades, EQ, high/low-pass, compressor and **peak clipper**.
- Installed VST3 effects: scanning, plugin editors, state, live audition and offline processing.
- Multitrack drag-and-drop, automatic tracks, beat/bar grid, tempo, clip placement, volume, pan, mute and solo.
- Clip duplication via the right-edge square handle (with live `×N` ghost preview) or clip context menu, plus readable track/source names in the left `Dateien` list.
- Organizer sidebar tabs (`Dateien | Projekte | Effekte | Instrumente`) with one-click/double-click project loading, VSTi preset dropdowns, and multi-output-bus VST3 instrument support.
- Track native/VST3 inserts, movable selection loops and block-based WAV mixdown.

![96-Bar Italo-Disco Multitrack Project](docs/images/italo-multitrack.png)

![Multitrack workspace](docs/images/multitrack.png)

![FX Rack](docs/images/fx-rack.png)

![VST3 Instruments (VSTi)](docs/images/vsti-organizer.png)

![Spectrogram](docs/images/spectrogram.png)

## Experimental playback

Enable **Optionen → Mehrspur: neue Wiedergabe (experimentell)**. The interface currently uses German labels.

This engine prepares private track files before playback. Seeking/looping then read that continuous render. Mixer controls do not rerender effects, but already queued audio delays their response. The buffer offers 4/8/16 blocks of 1024 frames: about 85/171/341 ms at 48 kHz, plus device buffering.

The previous engine remains the default and a manual fallback. Failed inserts are reported rather than silently bypassed.

## Current limitations

- Full hardware acceptance is pending; short tests do not establish long-session reliability across all audio interfaces.
- In the experimental prepared multitrack playback mode, clip or effect changes rerender all occupied tracks into temporary WAV files; long projects can take minutes and substantial disk space.
- Standard RIFF/WAV size limits (~4 GB) apply; RF64 and WASAPI Exclusive capture are not supported.
- **Portable release scope (`-p:BetaProfile=true`):** The public GitHub ZIP supports WAV and WASAPI only (no MP3/FLAC/OGG/Opus and no ASIO, and these cannot be enabled by adding DLLs). Build from source without `BetaProfile=true` to enable compressed formats and ASIO.
- Live VST3 plugin editors and real-time playback run in-process and can hang or crash the application with faulty plugins; VST3 scanning, preset/effect auditioning, and offline MCP instrument rendering run in crash-isolated worker processes. Not every VST3 plugin is compatible or deterministic.
- The built-in peak clipper is a frame-by-frame hard clipper, not a lookahead limiter. `scan_samples` reads BPM hints from filenames; `analyze_audio` provides signal-based BPM and key estimation with confidence scores.
- Startup time, RAM usage, acoustic latency and glitch-free playback are not guaranteed.

## Build and test

Install the Windows .NET 9 SDK matching [global.json](global.json). From the checkout root:

```powershell
dotnet restore .\WellenEditor.csproj --locked-mode
dotnet restore .\tests\WellenEditor.Tests\WellenEditor.Tests.csproj
dotnet test .\tests\WellenEditor.Tests\WellenEditor.Tests.csproj --no-restore
dotnet build .\WellenEditor.csproj -c Release --no-restore
powershell -ExecutionPolicy Bypass -File .\scripts\Publish-Portable.ps1
```

The package script uses a fresh ignored output directory. [Build details](docs/Architecture.md#build-and-packaging).

## Support and licensing

Report reproducible problems through [Issues](https://github.com/radioman82/WaveBenchPro/issues). Include version, Windows/audio device, steps and a synthetic example where possible; omit private paths/recordings. No response time is guaranteed.

The project's own code is available under the [MIT License](LICENSE). Third-party components have their own license terms. See [license status](docs/LicenseStatus.md) and [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md) for third-party notices and package checks.
