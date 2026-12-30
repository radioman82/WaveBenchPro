<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro logo" width="112" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Windows audio editor and multitrack workstation for hobby producers.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/actions/workflows/ci.yml"><img src="https://github.com/radioman82/WaveBenchPro/actions/workflows/ci.yml/badge.svg" alt="CI status" /></a>
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/github/v/release/radioman82/WaveBenchPro?color=397eaa&amp;label=version" alt="Latest Release" /></a>
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-51718c" alt="MIT license" /></a>
</p>

<p align="center">
  <a href="README.de.md">Deutsch</a> ·
  <a href="docs/first_steps.md">First Steps</a> ·
  <a href="docs/UserGuide.md">User Guide</a> ·
  <a href="docs/SampleFactory.md">SampleFactory</a> ·
  <a href="docs/AI_SETUP.md">AI / MCP Setup</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="https://github.com/radioman82/WaveBenchPro/releases">Releases</a>
</p>

> **Status & UI Language:** WaveBench Pro is currently in **beta**. The application supports **German and English** UI languages, switchable live via **View → Language / Sprache** (**Ansicht → Sprache / Language**) or **Settings…** (**Einstellungen…**).

![WaveBench Pro MultitrackView](docs/images/mainmulti.png)

WaveBench Pro combines a single-file waveform editor (**EditView**) with a multitrack arranger (**MultitrackView**) for Windows x64. You can edit recordings, arrange loops, play and record installed VST3 instruments via MIDI, apply built-in and VST3 effects, and optionally connect an AI assistant through the built-in MCP server.

## Quickstart & Download

1. Download `WaveBenchPro-<version>-win-x64.zip` and its checksum file (`WaveBenchPro-<version>-win-x64.zip.sha256` from v0.7.18 onward, or `SHA256SUMS.txt` in v0.7.17) from [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases).
2. Optional checksum verification in PowerShell:
   ```powershell
   Get-FileHash .\WaveBenchPro-<version>-win-x64.zip -Algorithm SHA256
   Get-Content .\SHA256SUMS.txt   # or .\WaveBenchPro-<version>-win-x64.zip.sha256
   ```
3. Extract the ZIP into a writable folder and run `WaveBenchPro.exe`.
   - Portable executables are **unsigned** (`Authenticode: false`), so Windows SmartScreen may show a warning on first launch.
4. Configure your audio device (**Tools → Audio Hardware…**) and scan your VST3 folders (**Tools → VST Management**).
   - **Trying without commercial plugins:** You can test VST3 hosting with any single free or open-source 64-bit VST3 instrument/effect placed in a dedicated test folder; audio editing, recording, built-in effects, and mixdowns work without third-party plugins.
5. Follow [First Steps](docs/first_steps.md) or the [User Guide](docs/UserGuide.md) for a full walkthrough.

## Contents

- [Core Capabilities](#core-capabilities)
- [System Requirements & Known Limits](#system-requirements--known-limits)
- [Repository Layout](#repository-layout)
- [Building from Source](#building-from-source)
- [License](#license)

---

## Core Capabilities

### 1. EditView — Single-File Audio Editing
- **Waveform & Spectrogram:** Zoom horizontally and vertically, inspect frequencies in the spectrogram, and navigate with markers.
- **Precise Cutting & Selection:** Cut, copy, paste, delete, split at cursor, trim to selection, insert silence, or set exact selection boundaries.
- **Built-in & VST3 Effects:** Apply single effects (`Effects` menu: `Amplitude`, `Filters`, `Dynamics`) or open the combined effect chain via **`Effects…`** (`Effect Chain (Built-in & VST3)…`) with preview and multi-level Undo/Redo (each applied chain is one Undo step).
- **Clip Editing from Multitrack:** Double-clicking a clip in MultitrackView opens an isolated working copy in EditView; returning applies the edit back to that placement while keeping the original source file untouched.

![WaveBench Pro EditView](docs/images/editview.png)

### 2. MultitrackView — Arranging, Recording & Mixing
- **Audio & Instrument Tracks:** Combine audio tracks with VST3 instrument tracks. Drag audio files or VST3 plugins directly from the sidebars onto tracks.
- **Live MIDI Recording & Metronome:** Select a MIDI keyboard (`MIDI Input`), toggle the metronome click (`♩`), play a VST3 instrument live, and record directly onto the timeline while the waveform grows in real time. Audio, MIDI notes, and plugin state are saved with the project.
- **Clip & Bar Workflow:** Snap clips to the bar grid, quantize tracks to `1/4`–`1/32` with **`Q`**, duplicate or repeat patterns, mute/solo tracks, and adjust per-track Gain, Pan, and effect chains.
- **Plugin-Sequencer Transport Support:** For VST3 drum machines, grooveboxes, or arpeggiators with internal sequencers, choose **Plugin Sequencer (Host Transport, no MIDI notes)** to preview and capture bar-locked loops with automatic `Tempo`/`BPM` parameter sync when exposed.
- **Master Bus & Mixdown:** Add a Master FX chain (`Master FX` or `Effects → Project Master Effects…`), audition a temporary mixdown, and export as WAV, MP3, FLAC, OGG Vorbis, or Opus.

![WaveBench Pro Effects Chain](docs/images/effects.png)

### 3. SampleFactory (Experimental)

> **Experimental Feature:** SampleFactory is experimental. Preset discovery, role classification, and mix profiles are heuristic; output quality varies significantly depending on third-party VST3 plugin behavior.

- **Style Libraries:** Pick a style blueprint (e.g. *Schlager (80s)*, *Italo-Disco*, *Eurodance (90s)*, or *Techno*). WaveBench Pro suggests matching presets from your scanned catalog, lets you preview or swap alternatives (including loading an external `.vstpreset` file), adjust the per-slot octave/register (`C1–C4`), and render missing slots into your sample pool.
- **Drum & Key-Map Kits:** Extracts chromatic snapshots from multi-sound VST3 plugins, lets you review and adjust role guesses (`Kick`, `Snare`, `Hi-Hat`, `Crash`, …), and saves them as separate style-specific kits without overwriting prior captures.
- **MCP Integration:** Connected assistants can inspect built drum kits and request on-demand MIDI-track renders using style mix defaults.
- **Technical Guide:** [docs/SampleFactory.md](docs/SampleFactory.md)

![SampleFactory — Style Libraries](docs/images/samplefactory-overview.png)

![SampleFactory — Key-Map Kits](docs/images/samplefactory-results-1.png)

![Result in MultitrackView — Eurodance Drums](docs/images/samplefactory-results-2.png)

### 4. File Management, Samples & Workspace
- **Formats:** Import and export WAV, MP3, FLAC, OGG Vorbis, and Opus; batch-convert multiple files (`File → Batch Conversion…`).
- **Two Project Save Modes:** Save `.wbproj` with file references (`Save Project`), or save **portably** (`Save Portable Project…`) to copy all required audio files into one self-contained folder.
- **Sample Tools:** Auto-detect sample slices by tempo grid and manage sample folders in the Sample Library.
- **Customizable Layout:** Switch between light and dark themes (`☀` / `☾`) and collapse or expand the Projects, Files, and VST-Browser panes independently. Independent EditView files stay separated under `Other open files (not in project)`.

### 5. Optional AI / MCP Integration
- WaveBench Pro runs completely standalone without AI.
- Compatible MCP clients (Hermes, Codex, Antigravity, Claude Desktop, Claude Code) can be configured via **Tools → AI / MCP Server** (creates a timestamped `.bak-YYYYMMDD-HHmmss` backup and writes atomically).
- The MCP server binds strictly to local **`stdio`** — no TCP or HTTP network port is opened.
- Optional style and arrangement guides live in `skills/music/`. See [docs/AI_SETUP.md](docs/AI_SETUP.md) and [docs/McpTools.md](docs/McpTools.md).

---

## System Requirements & Known Limits

- **OS:** Windows 10 / 11 (x64). No separate .NET runtime installation is required for the portable ZIP.
- **Audio & Plugins:** WASAPI (shared/exclusive playback, shared capture), ASIO, and 64-bit VST3 plugins.
- **Python Runtime:** **Not required** for the main application, MCP server, or Stage-1 DSP audio checks. Only the **optional** Stage-2 semantic audio tagger (`tools/audio-critic/`) uses an isolated Python virtual environment with CLAP model weights installed via `scripts/Setup-AudioCritic.ps1`.
- **Known Limits:**
  - Clip editing in EditView is bounded to **128 MiB** of working audio (approx. **5.8 min** at 48 kHz or **6.3 min** at 44.1 kHz, 32-bit float stereo); 64-bit **RF64** (>4 GB WAV) is not supported.
  - EditView uses a multi-level Undo/Redo stack (`UndoHistoryManager`) with no fixed step count limit, bounded only by available memory and disk space.
  - Live VST3 instruments and plugin editors run **in-process**—an unstable third-party plugin can crash or hang the application.
  - Portable executables are **unsigned** (`Authenticode: false`), so Windows SmartScreen may show a warning on first launch.
  - Unpacked package size is ~176 MiB (~184 MB decimal; compressed ZIP ~79 MiB / ~82 MB — self-contained `WaveBenchPro.exe` with built-in `--mcp` mode, replaceable LGPL/BSD codec sidecar DLLs, docs, and bundled LGPL source archives).

---

## Repository Layout

| Path | Purpose |
|---|---|
| `WaveBenchPro.sln` / `WaveBenchPro.csproj` | Main WPF application (includes `--mcp`, `--vst-job`, `--vst-batch`, `--vst-keymap`, `--vst-midi-track`, `--drum-extract` modes). |
| `Audio/`, `Project/`, `Vst/`, `Ui/` | Core audio engine, project persistence/undo-redo, VST3 hosting & offline rendering, WPF UI & MVVM ViewModels. |
| `Mcp/` | Shared MCP server core, tool definitions, client config installer, isolated VST worker runners, and audio critic runner (compiled into `WaveBenchPro.exe`). |
| `WaveBench.Mcp/` | Thin standalone console host wrapper around `Mcp/` (shares the same server implementation for dedicated CLI hosting). |
| `Vendors/` | Vendor-neutral catalog/extraction registry (`VendorRegistry.cs`) plus isolated C# adapter code (`Vendors/Arturia/`); contains **no** binaries or DLLs. |
| `tools/audio-critic/` | Optional Python JSONL worker (`clap_worker.py`) for local Stage-2 CLAP semantic audio tagging (not bundled as a Python runtime). |
| `benchmarks/MixdownBench/` | Standalone measurement harness for ASIO/playback/VST3 profiling (outside normal user builds). |
| `scripts/` | Build/packaging (`Publish-Portable.ps1`), optional CLAP setup (`Setup-AudioCritic.ps1`), and local dev launcher (`Start-WaveBenchPro.cmd`). |
| `tests/` | Unit & integration tests (`WaveBenchPro.Tests`, `WaveBench.Mcp.Tests`). |

---

## Building from Source

Requires Windows x64, the .NET 10 SDK matching [global.json](global.json), and **PowerShell 7+ (`pwsh`)** for packaging scripts (Windows PowerShell 5.1 is not supported by `Publish-Portable.ps1`):

```powershell
dotnet restore WaveBenchPro.sln --locked-mode
dotnet build WaveBenchPro.sln -c Release --no-restore
dotnet test WaveBenchPro.sln -c Release --no-restore --filter "Category!=Hardware"
pwsh -File scripts/Publish-Portable.ps1
```

To launch the built Release binary locally after building, you can run `scripts/Start-WaveBenchPro.cmd`.

## License

WaveBench Pro source code is licensed under the [MIT License](LICENSE). Third-party components, replaceable LGPL/BSD codec sidecar notices, and the LGPL written source offer are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), [licenses/SOURCE_OFFER.md](licenses/SOURCE_OFFER.md), and `licenses/`. See also [CONTRIBUTING.md](CONTRIBUTING.md), [SECURITY.md](SECURITY.md), and [docs/media/CREDITS.md](docs/media/CREDITS.md).

> **Trademarks & Screenshots:** Any VST3 instruments or effects shown in screenshots are third-party plugins installed on the author's system for illustration only. All trademarks belong to their respective owners; no affiliation or endorsement is implied.
