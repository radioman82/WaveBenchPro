<p align="center">

> **Beta / Vorabversion:** WaveBench Pro ist noch nicht für produktive/professionelle Audiobearbeitung freigegeben. Der aktuelle lokale Bedienungstest basiert auf 0.7.1-beta.2; veröffentlichte 0.7.0 ist ebenfalls als Vorabversion gekennzeichnet.

  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro logo" width="128" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Your Windows studio for the sound in your head. Play, shape and create — with your own instruments and your AI.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/releases/tag/v0.7.0"><img src="https://img.shields.io/badge/version-0.7.0-397eaa" alt="Version 0.7.0" /></a>
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="docs/UserGuide.md"><img src="https://img.shields.io/badge/play-MIDI-15a4c7" alt="Live MIDI" /></a>
  <a href="docs/UserGuide.md"><img src="https://img.shields.io/badge/plugins-VST3-744bc2" alt="VST3 plugins" /></a>
  <a href="docs/McpTools.md"><img src="https://img.shields.io/badge/AI-optional-109c85" alt="Optional AI assistant" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-51718c" alt="MIT license" /></a>
</p>

<p align="center"><a href="README.de.md">Deutsch</a> · <a href="docs/UserGuide.md">User guide</a> · <a href="docs/Menu-Screenshots.md">Menu screenshots</a> · <a href="docs/AI_SETUP.md">Connect your AI</a> · <a href="https://github.com/radioman82/WaveBenchPro/releases/tag/v0.7.0">Download</a></p>

> **A melody on your keyboard. A recording worth keeping. An idea you want to hear. Make room for it.**

Play your favourite synth, build a track around it, or turn a rough recording into something you want to share. WaveBench Pro brings audio editing, live instruments and a creative AI partner into one uncluttered Windows studio.

![WaveBench Pro multitrack studio with coloured waveforms](docs/images/studio-light-0.7.0.png)

**[Download for Windows](https://github.com/radioman82/WaveBenchPro/releases/tag/v0.7.0)** · [Connect your AI](docs/AI_SETUP.md) · [See what's new](CHANGELOG.md)

The ZIP includes the studio, built-in effects and music-style guides. Bring your own VST3 instruments, recordings and, optionally, an AI client. No separate .NET installation is needed. The public download works with WAV and WASAPI; compressed audio formats and ASIO are disabled.

## New in 0.7.0

The studio now has a simpler layout, a searchable VST browser and **light and dark themes**. Projects and files have independent folding panes with visible tabs to reopen them; EditView keeps the project pane out of the way. A vertical scrollbar and larger zoom buttons sit beside the tracks.

- **Edit the placement you hear.** Open a recorded clip in EditView and return to Multitrack to adopt the edit into the same placement. Audio, MIDI and instrument settings stay together; source recordings remain protected.
- **Build an effect chain visually.** Choose effects on the left, arrange the chain on the right, then listen, apply or stop. Track and master effects share this workflow.
- **Arrange groups of samples.** Ctrl-select clips to copy, paste or move them together, or repeat a pattern across bars. Each track also has its own remove button.
- **Use instruments more easily.** Add several VSTi at once, drag them from the browser, and keep playing after closing the plugin window. The release includes a targeted Stage-73 V live-host fix and a direct held-note/sustain stop.
- **Keep your sounds organised.** Configure audio sample folders and plugin scanning in Settings, rename projects in the project list, and use the optional local/synchronised sample-library catalogue.

![WaveBench Pro 0.7.0 dark studio](docs/images/studio-dark-0.7.0.png)

![Effect catalogue and chain in WaveBench Pro 0.7.0](docs/images/effects-dark-0.7.0.png)

[Release notes and verification limits](docs/Release-0.7.0.md). Plugin compatibility and physical audio/DPI acceptance remain dependent on your setup.

## An idea. A few words. A track taking shape.

**What if your next studio session started with a conversation?** Connect a compatible AI assistant and describe the music you have in mind. It can use WaveBench's tools to create projects, arrange your WAV loops, try installed instruments, build MIDI parts and prepare a mixdown you can keep working on.

> “Start a synthwave project at 110 BPM. Show me which of my instruments could make a warm bass, then build an eight-bar idea on its own track.”

> “Use the drum loops in this folder to sketch a house groove. Keep the bass on a separate track so I can change it later.”

> “Check the mix for clipping, lower any overloaded tracks and save a new project version.”

**Your sounds. Your decisions. An editable project.** The assistant works with the plugins and samples you provide. You can listen, change the arrangement, play a part yourself and ask for another version. The available sounds and your connected assistant shape the result.

### Give your assistant a feel for your sound

Love warm basses, restrained reverb or a particular kind of groove? Put that into your own production notes. WaveBench includes readable style guides for **Synthwave, Italo-Disco, House, Techno, Pop, Hip-Hop and Schlager/Discofox**, plus arrangement and drum-design guides.

Your assistant can read these guides before starting a session. Add your preferences in a text editor, or ask an assistant with file-editing access to help you update them. That gives the next session a starting point that feels more like you. [Make your own style guide →](docs/AI_SETUP.md#make-it-your-studio)

## Plug in. Pick a sound. Play.

That bassline you just played deserves a place in your track. Add a VST3 instrument in Multitrack, choose your MIDI keyboard and record. **As you play, the waveform grows right on the timeline.**

- **Hear your own instruments.** Use your installed synths, samplers and effects, including their original plugin windows.
- **Keep the performance.** The project stores the recorded audio, MIDI notes and instrument settings, ready for your next session.
- **Build around your idea.** Add drums, layer another melody and balance the tracks with volume, pan and effects.

Live MIDI and growing waveforms are included in **0.7.0**, together with the new layout and editing workflow. [Get the release →](https://github.com/radioman82/WaveBenchPro/releases/tag/v0.7.0)

![Installed VST3 instruments in WaveBench Pro](docs/images/studio-dark-0.7.0.png)

## Give every recording its best take

A podcast sentence that needs tightening. A vocal with an awkward pause. A sample with just the right attack. Open it in Edit View, zoom in and shape what matters.

- Cut, split and trim precisely, then soften transitions with fades.
- Bring levels into balance with normalization, EQ and compression; add your own VST3 effects for more colour.
- Switch between waveform and spectrogram views to see more of the sound.
- Move between detailed audio editing and the full multitrack arrangement as your idea develops.

![WaveBench Pro audio editor](docs/images/editview-light-0.7.0.png)

## Turn a good moment into your next loop

Found a groove in a recording or a phrase in a synth session? Use tempo and bar analysis to find useful sections, then export WAV loops for your own sound library. Listen, adjust the cut and make it yours: the analysis helps you get started; your ears finish the job.

## Your first session in three steps

1. **Download and open.** Extract the whole [Windows ZIP](https://github.com/radioman82/WaveBenchPro/releases/tag/v0.7.0) into a writable folder and launch `WaveBenchPro.exe`.
2. **Bring in a sound.** Open a WAV file, or add an installed VST3 instrument in Multitrack and choose your MIDI keyboard. The interface currently uses German labels.
3. **Invite your AI, if you want.** Follow the [AI Setup Guide](docs/AI_SETUP.md), then start with a small musical idea. You can use the studio on its own, too.

No instruments, sample library, AI model or provider subscription are bundled. Your installed plugins remain subject to their own requirements. Keep those plugins available when reopening projects that use them.

## Explore further

- [User guide](docs/UserGuide.md) — editing, recording, menus and projects.
- [Menu screenshot gallery](docs/Menu-Screenshots.md) — all seven main menus.
- [AI setup](docs/AI_SETUP.md) · [German setup guide](docs/MCP-Anbindung.md) · [Music styles](skills/music/README.md).
- [What's new](CHANGELOG.md) · [Release notes](docs/Release-0.7.0.md).
- [Architecture and building from source](docs/Architecture.md#build-and-packaging) · [MCP tools](docs/McpTools.md) · [Audio hardware](docs/AudioHardware.md).

WaveBench Pro is actively developing. Plugin compatibility and live latency depend on your setup; keep copies of important projects when trying new versions. [Report an issue](https://github.com/radioman82/WaveBenchPro/issues) with the version and steps that reproduce it.

WaveBench Pro's own code is [MIT licensed](LICENSE). Third-party components retain their own licenses: [notices](THIRD-PARTY-NOTICES.md) · [license details](docs/LicenseStatus.md).
