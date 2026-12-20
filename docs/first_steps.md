# WaveBench Pro — First Steps

> WaveBench Pro is a Windows x64 audio editor and multitrack workstation in beta. Check your audio device, plugins, and exports on your own system before relying on a project.

**Already installed?** Start with step 2. **Need the full reference?** See the [User Guide](UserGuide.md).

## 1. Install and launch

1. Download the latest `WaveBenchPro-<version>-win-x64.zip` from [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases).
2. Extract the complete ZIP to a writable folder; keep the sidecar files next to `WaveBenchPro.exe`.
3. Run `WaveBenchPro.exe`. Windows SmartScreen may warn because the portable executable is unsigned.

## 2. Choose your language and audio device

- Switch between English and German via **View → Language / Sprache**. The choice is remembered.
- Open **Tools → Audio Hardware…** and select the output device and backend that suit your setup. Start with WASAPI shared mode if unsure; ASIO is useful when you have a suitable driver.
- Play a short test file and check the stereo meter. If you hear nothing, verify the selected output device, Windows volume, and that another application has not taken exclusive control.

## 3. Make a first multitrack project

1. Create a project from **Project → New/Open → New Multitrack Project…**.
2. Import audio with **File → Audio Document → Open…** while MultitrackView is active, or drag a file from the Files sidebar onto the timeline. Audio files become clips on tracks.
3. Press **Play** to audition. Drag clips to arrange them; use the track **M** and **S** buttons to mute or solo.
4. Save with **Project → Save Project → Save Project** (`Ctrl+S`). For a project you can move to another computer, use **Save Project Portably…** so its media is copied into the project folder.

## 4. Edit a sound

- Switch to **EditView** and open an audio file with **File → Audio Document → Open…**.
- Drag across the waveform to select a region. Use **Edit** to cut, copy, paste, or delete; **Ctrl+Z** undoes the last edit.
- For a clip already in a multitrack project, double-click it to edit an isolated working copy. Return to MultitrackView to apply the change to that clip placement; the original source file is protected.

## 5. Export your mix

In MultitrackView, choose **Project → Mixdown Export…**, select a destination and format (WAV, MP3, FLAC, OGG Vorbis, or Opus), then export. Reopen or play the exported file to check it before sharing.

## Optional: instruments and AI

- To use a VST3 instrument, scan your plugin folders via **Tools → VST Management** or **Tools → Settings…**, add an instrument track, and select a MIDI input if you want to play live. Only use plugins you trust; third-party plugins run in-process.
- AI / MCP integration is optional. WaveBench Pro works without it; setup is under **Tools → AI / MCP Server**.
- **Sample Factory (optional):** 1) Scan VST3 instruments. 2) Open **Tools → Preset Inventory…** to classify presets into buckets (`Bass`, `Pad`, `Keys`, `Lead`, `Pluck`, `Drums`). 3) Open **Tools → Sample Factory…**, choose a single preset or inventory filters, and review the preview (`jobs / MB / min`). 4) Render into a neutral output folder (e.g. `D:\Samples\Project_120_C`), check `rejected.json` for filtered candidates, and drag accepted WAVs into MultitrackView or your Sample Library.

For detailed controls, shortcuts, and troubleshooting, see the [User Guide](UserGuide.md) and [Audio Hardware notes](AudioHardware.md).

