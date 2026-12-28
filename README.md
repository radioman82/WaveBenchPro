<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro logo" width="112" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Windows audio editor and multitrack workstation for hobby producers.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/github/v/release/radioman82/WaveBenchPro?color=397eaa&amp;label=version" alt="Latest Release" /></a>
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-51718c" alt="MIT license" /></a>
</p>

<p align="center">
  <a href="README.de.md">Deutsch</a> ·
  <a href="docs/first_steps.md">First Steps</a> ·
  <a href="docs/UserGuide.md">User Guide</a> ·
  <a href="docs/UserGuide-de.md">Bedienungsanleitung (DE)</a> ·
  <a href="docs/AI_SETUP.md">AI / MCP Setup</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="https://github.com/radioman82/WaveBenchPro/releases">Releases</a>
</p>

> **Status & UI Language:** WaveBench Pro is currently in **beta**. The application supports **German and English** UI languages, switchable live via **View → Language / Sprache** (**Ansicht → Sprache / Language**) or **Settings…** (**Einstellungen…**).

![WaveBench Pro MultitrackView](docs/images/mainmulti.png)

WaveBench Pro combines a single-file waveform editor (**EditView**) with a multitrack arranger (**MultitrackView**) for Windows x64. You can edit recordings, arrange loops, play and record your installed VST3 instruments via MIDI, apply built-in and VST3 effects, and optionally connect an AI assistant through the built-in MCP server.

## Contents

- [Core Capabilities](#core-capabilities-for-hobby-producers)
- [System Requirements & Known Limits](#system-requirements--known-limits)
- [Getting Started](#getting-started)
- [Building from Source](#building-from-source)
- [License](#license)

---

## Core Capabilities for Hobby Producers

### 1. EditView — Single-File Audio Editing
- **Waveform & Spectrogram:** Zoom horizontally and vertically, inspect frequencies in the spectrogram, and navigate with markers.
- **Precise Cutting & Selection:** Cut, copy, paste, delete, split at cursor, trim to selection, insert silence, or set exact selection boundaries.
- **Built-in & VST3 Effects:** Apply single effects (`Effects` menu: `Amplitude`, `Filters`, `Dynamics`) or open the combined effect chain via the **`Effects…`** button (`Effect Chain (Built-in & VST3)…`) with preview and single-step Undo/Redo.
- **Clip Editing from Multitrack:** Double-clicking a clip in MultitrackView opens an isolated working copy in EditView; returning applies the edit back to that placement while keeping the original source file untouched.

![WaveBench Pro EditView](docs/images/editview.png)

### 2. MultitrackView — Arranging, Recording & Mixing
- **Audio & Instrument Tracks:** Combine audio tracks with VST3 instrument tracks. Drag audio files or VST3 plugins directly from the sidebars onto tracks.
- **Live MIDI Recording & Metronome:** Select a MIDI keyboard (`MIDI Input`), toggle the metronome click (`♩`), play a VST3 instrument live, and record directly onto the timeline while the waveform grows in real time. Audio, MIDI notes, and plugin state are saved with the project.
- **Clip & Bar Workflow:** Snap clips to the bar grid, quantize tracks to `1/4`–`1/32` with the per-track **`Q`** button, duplicate or repeat patterns, mute/solo individual or all tracks, and adjust per-track Gain, Pan, and effect chains.
- **Master Bus & Mixdown:** Add a Master FX chain (`Master FX` or `Effects → Project Master Effects…`), audition a temporary mixdown, and export the final mix as WAV, MP3, FLAC, OGG Vorbis, or Opus.

![WaveBench Pro Effects Chain](docs/images/effects.png)

### 3. File Management, Samples & Workspace
- **Formats:** Import and export WAV, MP3, FLAC, OGG Vorbis, and Opus; batch-convert multiple files (`File → Batch Conversion…`).
- **Two Project Save Modes:** Save `.wbproj` with file references for daily work (`Save Project`), or save **portably** (`Save Portable Project…`) to copy all required audio files into one self-contained folder.
- **Sample Tools:** Auto-detect sample slices by tempo grid, manage sample folders in the Sample Library, and generate basic test/drum samples in Sample Factory.
- **Customizable Layout:** Switch between light and dark themes (`☀` / `☾`) and collapse or expand the Projects, Files, and VST-Browser panes independently. In MultitrackView, independent EditView files stay separated under `Other open files (not in project)`.
- **SampleFactory:** Zero-config VST3 sample & track factory built around **style blueprints** (`Schlager (80s)`, `Italo-Disco`, `Eurodance (90s)`, `Techno`, and custom styles) with full process isolation (`--vst-batch`, `--vst-capture`, `--vst-keymap`, `--vst-midi-track`):
  - **Tab 1 — Style Libraries:** Silently delta-scans your installed VST3 presets (`sf_catalog.py`, Arturia Boost archives + standard `.vstpreset`), matches roles (`piano_organ`, `pad`, `strings`, `brass`, `bass`, `lead`, …) non-destructively (showing `Ready (★ Tip)` for better matches without overwriting locked selections), lets you **Preview** or **Choose Alternative…**, and builds only missing chord/single-note pools directly into your configured `SamplePool`.
  - **Tab 2 — Key-Map Kits *(Experimental)*:** Extracts chromatic 73-key snapshots (`C1`–`C7`, MIDI `24`–`96`, including all `#`/`b` semitones) from drum/multi-sound VST3s (e.g. Korg `WAVESTATION`). Each extraction saves into a unique `kit_YYYYMMDD_HHmmss` folder so nothing is overwritten. After reviewing/assigning roles (`kick`, `snare`, `clap`, `hihat_closed`, `hihat_open`, `crash`, `tom_mid`, `perc`), **Build Drum Kits for Styles** stores each kit separately in a **Multi-Kit Drum Pool** with style-specific DSP shaping (gated reverb, pitch/trim/saturation, `-1.0 dBFS` normalize, `15 ms` fade-out, automatic `reverse_crash.wav`).
  - **On-Demand MIDI-Track Rendering & Style Mix DSP:** Musical roles can be rendered on demand via MCP (`render_midi_track`) as continuous single-pass MIDI tracks (`reset=False`, `buffer_size=512`, velocity + `cc_events`, exact `loop_exact` duration) in isolated child processes. Each style blueprint can include an invisible `mix_profile` (HPF, beat-synced sidechain ducking, tempo-synced stereo delay, reverb, and K-weighted LUFS mastering with `-1.0 dBFS` ceiling limiter on `render_mixdown`).
  - **Clean Storage Layout:** Audio lives in your single configured **SamplePool** (`<SamplePool>/<Synth>/<Preset>/…`, `<SamplePool>/Drums/<style_id>/<kit_id>/`, `<SamplePool>/KeyMap/<VST3>/<kit>/raw/`, `<SamplePool>/_RenderedTracks/`), while catalogs, style JSONs, manifests, captured `.state` files, and worker scripts stay under `%LOCALAPPDATA%\WaveBenchPro\SampleFactory\`.
  - **MCP Workflow:** `list_style_libraries` → `get_style_library(style_id)` (returns roles, `mix_profile`, `drums`, `default_drum_kit`, and all `drum_kits`) → `place_sample_clips` (exact sub-beat drums/FX) + `render_midi_track` (continuous synth tracks) → `render_mixdown`.
  - **Full Guide:** [docs/SampleFactory.md](docs/SampleFactory.md) · **Note:** Beta builds are unsigned and preset exposure varies across third-party VST3 plugins.

![WaveBench Pro Sample Factory](docs/images/samplefactory12.png)

![WaveBench Pro Sample Factory Key-Map Kits](docs/images/result_samplefactory2.png)

### 4. Optional AI / MCP Integration
- WaveBench Pro runs completely standalone without AI.
- Compatible MCP clients (Hermes, Codex, Antigravity, Claude Desktop, Claude Code) can be configured via **Tools → AI / MCP Server** (creates a timestamped `.bak-YYYYMMDD-HHmmss` backup before updating existing configs).
- Style and arrangement guides for the assistant live in `skills/music/`.

---

## System Requirements & Known Limits

- **OS:** Windows 10 / 11 (x64). No separate .NET runtime installation is required for the portable ZIP.
- **Audio & Plugins:** WASAPI (shared/exclusive playback, shared capture), ASIO, and 64-bit VST3 plugins.
- **Known Limits:**
  - Clip editing in EditView is bounded to **128 MiB** of working audio; 64-bit **RF64** (>4 GB WAV) is not supported.
  - Live VST3 instruments and plugin editors run **in-process**—an unstable third-party plugin can crash or hang the application.
  - The portable executables are **unsigned** (`Authenticode: false`), so Windows SmartScreen may show a warning on first launch.
  - Unpacked package size is ~167 MiB (single self-contained `WaveBenchPro.exe` with built-in `--mcp` mode, plus sidecar codec DLLs).

---

## Getting Started

1. Download `WaveBenchPro-<version>-win-x64.zip` from [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases) and extract it into a writable folder (the ZIP contains a top-level folder).
2. Run `WaveBenchPro.exe`.
3. Configure your audio device (**Tools → Audio Hardware…**) and scan your VST3 folders (**Tools → VST Management** or **Tools → Settings…**).
4. Read the [User Guide](docs/UserGuide.md) for a complete walkthrough and full menu reference.

## Building from Source

Requires Windows x64 and the .NET 10 SDK matching [global.json](global.json):

```powershell
dotnet restore WaveBenchPro.csproj --locked-mode
dotnet test tests/WaveBenchPro.Tests/WaveBenchPro.Tests.csproj --filter "Category!=Hardware"
pwsh -File scripts/Publish-Portable.ps1
```

## License

WaveBench Pro source code is licensed under the [MIT License](LICENSE). Third-party components, sidecar LGPL/permissive codec notices, and the LGPL written source offer are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), [licenses/SOURCE_OFFER.md](licenses/SOURCE_OFFER.md), and `licenses/`. See also [CONTRIBUTING.md](CONTRIBUTING.md), [SECURITY.md](SECURITY.md), and [docs/media/CREDITS.md](docs/media/CREDITS.md).

> **Trademarks & Screenshots:** Any VST3 instruments or effects shown in screenshots are third-party plugins installed on the author's system for illustration only. All trademarks belong to their respective owners; no affiliation or endorsement is implied.
