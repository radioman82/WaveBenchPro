<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro logo" width="128" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>A Windows audio editor and multitrack studio for precise editing, VST3 mixing, and AI-assisted music production.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="docs/UserGuide.md"><img src="https://img.shields.io/badge/audio-sample--accurate-15a4c7" alt="Sample-accurate audio editing" /></a>
  <a href="docs/UserGuide.md"><img src="https://img.shields.io/badge/plugins-VST3-744bc2" alt="VST3 plugins" /></a>
  <a href="docs/McpTools.md"><img src="https://img.shields.io/badge/AI-MCP-109c85" alt="MCP integration" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-51718c" alt="MIT license" /></a>
</p>

<p align="center"><a href="README.de.md">Deutsch</a> · <a href="docs/UserGuide.md">User Guide</a> · <a href="docs/MCP-Anbindung.md">Connect an AI (German)</a> · <a href="docs/McpTools.md">MCP Tools</a> · <a href="docs/Architecture.md">Architecture</a> · <a href="https://github.com/radioman82/WaveBenchPro/releases">Downloads</a></p>

## New source changes: clip workflow (unreleased)

Split audio in EditView into separate documents without switching views or
changing an open project. Explicitly drag documents to multitrack to arrange them.
Drag freely with the hand cursor (hold Alt for beat snapping). The clip context
menu adds names, colors, copy/cut/paste, duplication, deletion, splitting and
explicit tempo adaptation. Delete a selected range on the active track with
Delete; later clips stay in place. Stop retains the cursor position, and the
transport controls end with the loop toggle.

See [Clip workflow](docs/ClipWorkflow.md) for instructions, tests and limits.
See the [complete outstanding work and acceptance plan](docs/TODO-und-Testabnahme.md)
(German) for menu readability, editing context, requirements A01–A19, practical
tests T01–T04 / TS01–TS03, hardware and publication gates.
Project format 4 persists the new clip data and reads formats 2/3. Double-click a
multitrack clip for isolated EditView editing with Apply/Discard. Delete removes
the selected clip; project clip undo/redo is available in multitrack. Visual and
listening acceptance remain open. These source changes do
not replace the existing release ZIP; some screenshots show the earlier UI.

## Vision: A learning, locally AI-powered audio studio

**WaveBench Pro is an independent Windows environment for audio editing, sound design, sample-library creation, and multitrack music production.** Its long-term ambition is to make local AI a capable creative partner: an assistant that can understand audio, plan and perform edits, work with instruments and effects, produce complete arrangements, and improve from feedback over time.

**Minimalism in the interface. Maximalism in audio quality.**

Reliable everyday editing is the foundation, not the final destination. Recording, cutting, trimming, stretching, mixing, saving, and exporting should work predictably without overwhelming the user with controls. The distinctive direction is **deep AI integration with user control, editable projects, and a growing local knowledge base**.

### Development roadmap

| Stage | Focus | Intended outcome |
| --- | --- | --- |
| **1. Solid audio foundation** | Reliable waveform and multitrack editing; seamless Edit View ↔ Multitrack workflows; recording, non-destructive edits, undo/redo, time-stretching, effects, project recovery, and real-world testing | A dependable editor for everyday audio work |
| **2. AI-operable workspace** | Consistent tool interfaces for editing, analysis, tracks, plugins, and project operations; auditable and reversible AI actions | Local AI agents can safely perform practical audio tasks inside WaveBench Pro |
| **3. Local musical knowledge and learning** | Analyze rhythm, harmony, instrumentation, arrangements, and production techniques; organize samples and styles; store successful workflows and explicit user corrections | An assistant that recalls relevant experience instead of starting from scratch |
| **4. AI-driven multitrack production** | Plan compositions, generate and arrange MIDI and audio parts, select installed VST instruments and samples, mix, evaluate, and iterate | Editable songs with many separate tracks, created collaboratively with AI |
| **Long-term research direction** | Optional model adaptation or fine-tuning using appropriately licensed material and user-approved examples | A more capable, personalized local music-production assistant |

### What “learning” means

The first practical step is **local, persistent memory**, not automatic modification of a model after every action. With user consent, WaveBench Pro should be able to record the task, tools used, settings, resulting audio, and whether the user accepted, corrected, or rejected the result. It can then retrieve relevant experience for future edits and productions.

For musical styles, the goal is to learn **general musical characteristics**—such as groove, harmony, instrumentation, arrangement, phrasing, and production aesthetics—from appropriately usable reference material, and apply that knowledge to **new, original work**. This is not a promise to reproduce a particular recording or an artist's distinctive voice.

Local data ownership, transparent actions, undo/redo, protection of original recordings, and user control over what is remembered or removed are core design principles.

**Status:** This roadmap describes goals, not features that are all available today. The current MCP bridge, editable style definitions, VST3/VSTi integration, audio analysis, and multitrack projects are starting points. Future learning, autonomous production, and advanced editing workflows remain development targets and must be validated before being presented as finished.

---

## Download: What's included and what do I need?

Download the **Windows x64 ZIP** from the [latest release](https://github.com/radioman82/WaveBenchPro/releases/latest), extract it completely, and start `WaveBenchPro.exe` from the extracted folder. No separate .NET installation is required.

**Included in the ZIP:** WaveBench Pro with its audio editor, multitrack sequencer, built-in effects and local MCP server; editable music style and production instructions in `skills/music`; documentation, license notices and a small silence file for the example project.

**Bring your own when needed:**

- **Instruments and effects:** Install your own VST3 instruments and effects. Third-party plugins are not included; WaveBench's built-in effects are included.
- **Samples and recordings:** Supply your own WAV files, loops or recordings. No sample or song library is bundled. Loop analysis assists sample creation; listen to the results and adjust cuts as needed.
- **AI connection:** Use an AI application that supports local MCP servers and, if needed, its own model access. WaveBench does not include an AI model or provider subscription. See the [connection and style guide](docs/MCP-Anbindung.md) (German).

**Public ZIP format limits:** WAV is supported. MP3, FLAC, OGG, Opus and ASIO are disabled in this package. Third-party VST3 plugins have their own system and license requirements.

---

## Key features at a glance

<table>
<tbody>
<tr>
<td width="50%" valign="top">
<img src="docs/images/editor.png" alt="Waveform editor" width="100%" />
<p><strong>Precise audio editing.</strong> Select, cut, split and refine audio in the waveform editor.</p>
</td>
<td width="50%" valign="top">
<img src="docs/images/multitrack.png" alt="Multitrack view" width="100%" />
<p><strong>Multitrack arrangement.</strong> Arrange audio clips and instruments on separate tracks and build your mix.</p>
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/images/sample_ident.png" alt="Audio analysis" width="100%" />
<p><strong>Analyze audio.</strong> Inspect audio properties and estimated tempo and key as a starting point for sample creation.</p>
</td>
<td width="50%" valign="top">
<img src="docs/images/sample_download.png" alt="Waveform selection" width="100%" />
<p><strong>Create samples.</strong> Select and refine sections from longer recordings. Loop analysis and WAV export assist the workflow; check and adjust cuts by ear.</p>
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/images/fx-rack.png" alt="Effects rack" width="100%" />
<p><strong>Effects and mixing.</strong> Shape individual tracks and the master with built-in tools and your VST3 effects.</p>
</td>
<td width="50%" valign="top">
<img src="docs/images/vsti-organizer.png" alt="VST3 instruments" width="100%" />
<p><strong>Your instruments.</strong> Use your installed VST3 instruments and their plugin interfaces in your projects.</p>
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/images/spectrogram.png" alt="Spectrogram" width="100%" />
<p><strong>Spectral view.</strong> Inspect audio in the spectrogram alongside the waveform editor.</p>
</td>
<td width="50%" valign="top">
<img src="docs/images/italo-multitrack.png" alt="Multitrack music project" width="100%" />
<p><strong>Music production with AI.</strong> Use the MCP connection with an AI assistant to work on editable multitrack projects.</p>
</td>
</tr>
</tbody>
</table>

---

## What is WaveBench Pro — and who is it for?

Many modern DAWs feel overloaded with hundreds of menus, tiny knobs, and gigabytes of bundled bloat. **WaveBench Pro** takes the opposite approach: it is a **deliberately lean, focused audio editor and multitrack sequencer** for Windows with a calm, dark studio interface.

**Our goal:** Give you everything you actually need to cut, clean up, mix, and produce music — fast, transparent, and without getting in your way.

**Who is WaveBench Pro made for?**
- **Podcasters, creators & sound designers** who want to open audio files quickly, cut/trim precisely, remove silence, normalize, apply fades or VST3 effects, and export clean results.
- **Musicians & hobby producers** who want to arrange WAV loops, record audio, host their favorite **VST3 instruments (VSTi)** and **VST3 effects**, and mix tracks with a clear master bus.
- **AI-assisted music creators** who want an AI partner (like Antigravity, Claude, or Codex) to compose, arrange, and mix complete songs directly inside a real multitrack project — using **your own VST3 plugins and WAV sample library**.

---

## Produce Complete Songs with AI & Style Definitions

WaveBench Pro isn't just a passive editor — it comes with a built-in **AI Studio Bridge (MCP Server)** that you can set up with one click under **Optionen → KI / MCP-Server**.

Instead of writing code or clicking through endless tracks yourself, you simply describe the song you want:

> *"Create a driving 80s Italo-Disco track at 120 BPM using my Arturia synths, add a clean master chain, and save the mixdown."*  
> *"Build a 126 BPM House groove from my WAV drum and bass loops, balance the levels, and check for clipping."*

**How it works for you:**
1. **Pick a style:** WaveBench Pro ships with editable **style definitions** (`skills/music/` — e.g., *Italo-Disco*, *Synthwave*, *House*, *Techno*, *Pop*, *Schlager/Discofox*, *Hip-Hop*, plus arrangement & drum design guides). These tell the AI the right tempo, chord feel, groove, and mix balance.
2. **Use your own sounds:** The AI automatically discovers your installed **VST3 instruments (VSTi)**, **VST3 effects**, and **WAV sample folders**, auditions presets to pick fitting bass/pad/lead sounds, and renders MIDI parts or arranges your audio loops on the multitrack timeline.
3. **Full control remains yours:** Every AI production lands as a real, editable **`.wbproj` multitrack project** with separate tracks, clips, track effects, and master bus effects. Open it in WaveBench Pro, swap a sound, adjust a fader, cut a clip, or re-export whenever you like.

*(Technical details & the full list of 27 MCP tools are documented in [MCP Tool Reference](docs/McpTools.md).)*

---

## What You Can Do in WaveBench Pro

- **Fast, sample-accurate editing:** Cut, copy, paste, delete, **split at cursor** (in both Edit View and Multitrack clips), **trim to selection**, **new file from selection**, and **restore your last selection** even after moving the cursor.
- **Effortless navigation:** Zoom to selection, jump back through your **zoom history**, switch to **spectrogram view**, and drop **named markers** (`F2` / `Shift+F2`) that stay saved with your project.
- **Built-in studio tools + your VST3s:** Gain, normalization, fades, EQ, high/low-pass, compressor, peak clipper — plus full support for your installed **VST3 effects** and **VST3 instruments (VSTi)** with their original plugin GUIs.
- **Clean multitrack mixing & live MIDI track recording:** Drag & drop WAVs or VST3 instruments onto tracks, duplicate clips with a single drag handle (`×N` preview), dial in volume, pan, mute, solo, **track & master effect chains**, and toggle a **global chain bypass** for instant A/B comparison without losing individual slot settings. Select your MIDI keyboard right in the transport bar (`🎹`) to play and record live onto any instrument track in a single shared audio stream alongside existing WAV tracks.

![Light-blue studio theme & live MIDI track workflow](docs/images/light-blue-midi-studio.png)
- **Reliable project safety:** Transactional `.wbproj` saving (referenced or portable `.assets` mode), automatic recovery generations, and pre-export media checks so missing files never cause silent partial exports.
- **Accurate metering & smooth fullscreen performance:** Hardware-synchronized horizontal stereo peak/RMS meter and lag-free playhead rendering even in fullscreen 16-track projects.
- **Beat-accurate loop slicing & batch WAV export (helper tool):** As an additional workflow aid for creating your own sample library, WaveBench Pro can analyze an audio file or an entire song for tempo (BPM), downbeat, and bar alignment (`1 / 2 / 4 / 8 / 16` bars), place named loop markers (`L1`, `L2`, …) across the track, and **batch-export many individual WAV files** into a target folder in one step — with manual BPM/downbeat override and post-export validation. *Note: This feature is intentionally designed as a supportive first step when building samples, not a blind replacement for your own ears and fine-tuning.*

---

## Download and Quick Start

Download **`WaveBenchPro-0.5.1-win-x64.zip`** from [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases/latest). The Windows x64 package includes the application, music style definitions, documentation and licenses; no separate .NET installation is needed.

1. Extract the entire ZIP into a writable folder, keeping the files and folders together.
2. Start **`WaveBenchPro.exe`** for the studio GUI — or **`WaveBenchPro.exe --mcp`** to connect an AI client.

The public package supports WAV. MP3, FLAC, OGG, Opus and ASIO are disabled in this package; see the details below.

### Portable Release vs. Building from Source

The public GitHub portable ZIP is intentionally built with **`-p:BetaProfile=true`** to keep licensing clean (no redistributed third-party LGPL codec binaries) and focus on verified audio paths:
- **Included in the portable ZIP:** Full **WAV** import/export, editing, effects, multitrack sequencer, `.wbproj` projects, **VST3 effects & VSTi instruments**, **WASAPI** playback/recording, and the **MCP Server**.
- **Disabled in the portable ZIP:** MP3, FLAC, OGG Vorbis, Opus, and ASIO (cannot be enabled by dropping DLLs next to the `.exe`).
- **Want MP3, FLAC, OGG, Opus & ASIO?** Build directly from source without `BetaProfile=true` (see [Build and test](#build-and-test) below) — NuGet restores the codec packages automatically.

---

## Current Limitations

- **Experimental prepared multitrack playback:** Under *Optionen → Mehrspur: neue Wiedergabe (experimentell)*, clip or effect changes rerender occupied tracks into temporary WAVs (large projects take extra time and disk space; the default engine remains available as fallback).
- **Audio limits & hardware:** Standard RIFF/WAV size limits (~4 GB) apply; RF64 and WASAPI Exclusive capture are not supported. Full long-session hardware acceptance across all audio interfaces is still ongoing, so startup time, RAM usage, acoustic latency, and glitch-free playback are not guaranteed on every system.
- **VST3 stability:** Live VST3 plugin editors and real-time playback run in-process and can hang or crash the app with faulty plugins; VST3 scanning, preset/effect auditioning, and offline MCP rendering run in crash-isolated worker processes. Not every VST3 plugin is deterministic.
- **Built-in clipper & analysis:** The built-in peak clipper works frame-by-frame (not a lookahead limiter). `scan_samples` reads BPM hints from filenames, while `analyze_audio` estimates BPM and key from the audio signal with confidence scores.

---

## Build and Test

Install the Windows .NET 9 SDK matching [global.json](global.json). From the repository root:

```powershell
dotnet restore .\WellenEditor.csproj --locked-mode
dotnet restore .\tests\WellenEditor.Tests\WellenEditor.Tests.csproj
dotnet test .\tests\WellenEditor.Tests\WellenEditor.Tests.csproj --no-restore
dotnet build .\WellenEditor.csproj -c Release --no-restore
powershell -ExecutionPolicy Bypass -File .\scripts\Publish-Portable.ps1
```

Build details: [Architecture](docs/Architecture.md#build-and-packaging) · Project format: [ProjectFormat.md](docs/ProjectFormat.md) · Audio hardware: [AudioHardware.md](docs/AudioHardware.md).

---

## Support & Licensing

Report reproducible issues via [GitHub Issues](https://github.com/radioman82/WaveBenchPro/issues) (include version, Windows/audio device, steps, and a synthetic example if possible; omit private paths/recordings).

WaveBench Pro's own source code is licensed under the [MIT License](LICENSE). Third-party components retain their respective licenses; see [License Status](docs/LicenseStatus.md) and [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md).

### P0-01 development update · 2026-12-07

Independent EditView copies, clip source-window trim, explicit crossfades, protected VSTi audio versions and shared GUI/MCP clip operations are available on the development branch. [Verified scope and remaining tests](docs/P001-Ergebnis.md). Internal test build; no new public release.
