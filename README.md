<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro logo" width="112" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Windows audio editor and multitrack workstation for hobby producers.</strong></p>

<p align="center">
  <a href="README.de.md">Deutsch</a> ·
  <a href="docs/UserGuide.md">User Guide</a> ·
  <a href="docs/Bedienungsanleitung.md">Bedienungsanleitung (DE)</a> ·
  <a href="docs/AI_SETUP.md">AI / MCP Setup</a> ·
  <a href="https://github.com/radioman82/WaveBenchPro/releases">Releases</a>
</p>

> **Status:** WaveBench Pro is currently in beta. Verify plugin compatibility, audio hardware settings, and exports on your own system before relying on a project.

![WaveBench Pro MultitrackView with audio and VST3 instrument tracks](docs/images/multiview.png)

WaveBench Pro combines a single-file waveform editor (**EditView**) with a multitrack arranger (**MultitrackView**) for Windows x64. You can edit recordings, arrange loops, play and record your installed VST3 instruments via MIDI, apply built-in and VST3 effects, and optionally connect an AI assistant through the built-in MCP server.

---

## Core Capabilities for Hobby Producers

### 1. EditView — Single-File Audio Editing
- **Waveform & Spectrogram:** Zoom horizontally and vertically, inspect frequencies in the spectrogram, and navigate with markers.
- **Precise Cutting & Selection:** Cut, copy, paste, delete, split at cursor, trim to selection, insert silence, or set exact selection boundaries.
- **Built-in & VST3 Effects:** Apply single effects (Gain, Normalize, Fade In/Out, Invert Polarity, Reverse, DC Offset, High-Pass, Low-Pass, Equalizer, Compressor, Peak Clipper) or build a combined chain of built-in and VST3 effects with preview and single-step Undo/Redo.
- **Clip Editing from Multitrack:** Double-clicking a clip in MultitrackView opens an isolated working copy in EditView; returning applies the edit back to that placement while keeping the original source file untouched.

![WaveBench Pro EditView with effect chain editor](docs/images/editview.png)

### 2. MultitrackView — Arranging, Recording & Mixing
- **Audio & Instrument Tracks:** Combine audio tracks with VST3 instrument tracks. Drag audio files or VST3 plugins directly from the sidebars onto tracks.
- **Live MIDI Recording:** Select a MIDI keyboard, play a VST3 instrument live, and record directly onto the timeline while the waveform grows in real time. Audio, MIDI notes, and plugin state are saved with the project.
- **Clip & Bar Workflow:** Snap clips to the bar grid, quantize tracks to `1/4`–`1/32` with the per-track **`Q`** button, duplicate or repeat patterns, mute/solo individual or all tracks, and adjust per-track Gain, Pan, and effect chains.
- **Master Bus & Mixdown:** Add a Master FX chain, audition a temporary mixdown, and export the final mix as a WAV file.

![WaveBench Pro MultitrackView with five tracks and collapsed sidebars](docs/images/multiview2.png)

### 3. File Management, Samples & Workspace
- **Formats:** Import WAV, MP3, FLAC, OGG, and Opus; export documents and multitrack mixdowns as WAV; batch-convert multiple files.
- **Two Project Save Modes:** Save `.wbproj` with file references for daily work, or save **portably** to copy all required audio files into one self-contained folder.
- **Sample Tools:** Auto-detect sample slices by tempo grid, manage sample folders in the Sample Library, and generate basic test/drum samples in Sample Factory.
- **Customizable Layout:** Switch between light and dark themes and collapse or expand the Projects, Files, and VST-Browser panes independently.

### 4. Optional AI / MCP Integration
- WaveBench Pro works completely standalone without AI.
- If you use a compatible MCP client (such as Hermes, Codex, Antigravity, Claude Desktop, or Claude Code), you can configure it directly from **Tools → AI / MCP Server** (`Werkzeuge → KI / MCP-Server`).
- The connected assistant can create projects, add tracks, place clips, load installed VST3 instruments, and prepare arrangements that you can inspect and refine in the studio.

---

## Getting Started

1. Download a release package from [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases) and extract the archive into a writable folder.
2. Run `WaveBenchPro.exe` (self-contained for Windows x64; no separate .NET installation required).
3. Configure your audio device (**Tools → Audio Hardware…**) and scan your VST3 folders (**Tools → VST Management** or **Settings…**).
4. Read the [User Guide](docs/UserGuide.md) for a complete walkthrough of EditView, MultitrackView, AI/MCP, and every menu command.

## License

WaveBench Pro source code is licensed under the [MIT License](LICENSE). Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
