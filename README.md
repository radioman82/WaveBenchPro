# WaveBench Pro

WaveBench Pro (`main`) includes **VST3 Instruments (VSTi)** with offline rendering and real-time pattern preview, the **WaveBench MCP Server** (11 production tools) for AI-driven music and audio production, bundled **native audio codecs** (MP3, OGG, FLAC, Opus), UNC network storage support, and refined editing workflows. Project format 3 preserves view/loop state and reads format 2. Saves are transactional and cancellable. See [Project format](docs/ProjectFormat.md).

[Deutsch](README.de.md) · [User guide](docs/UserGuide.md) · [Architecture](docs/Architecture.md)

A Windows audio editor and multitrack sequencer with AI MCP integration. Built with C#, WPF, .NET 9 and NAudio.

![Waveform editor](docs/images/editor.png)

## Download and start

The **v0.4.0** release is available as a self-contained portable package. See [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases).

Extract the entire portable ZIP into a writable folder and run **WaveBenchPro.exe** (GUI) or **WaveBench.Mcp.exe** (MCP Server). Keep companion native DLLs and license notices together. The self-contained package includes the .NET runtime; users do not need the .NET SDK. Builds are currently unsigned.

**Platform:** Windows 11 x64 with a working WASAPI audio device. Disk and memory needs depend on the material/effects; multitrack preparation can use shared disk cache.

## Features

- **WaveBench MCP Server:** Integrated Model Context Protocol server over `stdio` JSON-RPC 2.0 with 11 production tools (`scan_samples`, `create_project`, `add_track`, `add_clip`, `set_track_effects`, `save_project`, `render_mixdown`, `play_project`, `get_project_summary`, `list_instruments`, `render_instrument_clip`).
- **VST3 Instruments (VSTi) & Offline Rendering:** Scan installed VST3 instruments, audition patterns/notes in real time, and render MIDI/patterns offline into audio clips or multitrack tracks.
- **Native Audio Codecs:** Pre-bundled 64-bit native codecs for MP3 (LAME), Ogg Vorbis, FLAC, Opus, and libsndfile.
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
- Track native/VST3 inserts, movable selection loops and block-based WAV mixdown.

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
- Standard RIFF/WAV size limits (~4 GB) apply; RF64 and WASAPI Exclusive capture are not supported. (Building with `-p:BetaProfile=true` additionally disables ASIO and excludes bundled compressed-audio codecs.)
- VST3 plugins run in-process and can hang or crash the application; not every VST3 plugin is compatible or deterministic.
- The built-in peak clipper is a frame-by-frame hard clipper, not a lookahead limiter. BPM hints in sample scanning come from filenames, not audio signal beat detection.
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

The project's own code is available under the [MIT License](LICENSE). Third-party components have their own license terms. See [license status](docs/LicenseStatus.md) and [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md) for outstanding package checks. The beta draft is not approved for redistribution.
