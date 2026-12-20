# Export Formats, Codecs & Patent Research Status

**Status Date:** 2026-12-20  
*(Technical documentation with source references, not legal advice.)*

## Format Matrix

| Format | Import | Export | Encoder / Decoder | Patent Research Status (to current knowledge) | Source Reference |
|---|---|---|---|---|---|
| **WAV** (PCM / IEEE Float) | Yes | Yes | Built-in (`WavFileAudioSource` / NAudio `WaveFileWriter`) | Unencumbered standard PCM/RIFF container | — |
| **MP3** | Yes | Yes | Import: `sndfile.dll` + `libmp3lame.dll` / `mpg123.dll` (`Audio/AudioDocument.cs:185-189`) · Export: `LameMP3FileWriter` -> `libmp3lame.64.dll` (`Audio/AudioDocument.cs:888, 916, 1005`) | Last Technicolor/Fraunhofer MP3 patents expired in April 2017 | [Fraunhofer IIS MP3 licensing announcement (2017)](https://www.iis.fraunhofer.de/en/ff/amm/consumer-electronics/mp3.html) |
| **FLAC** | Yes | Yes | `sndfile.dll` + `FLAC.dll` (`org.sndfile.runtime.win-x64 1.2.2`) | Royalty-free, open format (Xiph.Org, BSD-3) | [Xiph.Org FLAC FAQ / License](https://xiph.org/flac/license.html) |
| **OGG Vorbis** | Yes | Yes | `sndfile.dll` + `ogg.dll`, `vorbis.dll`, `vorbisenc.dll`, `vorbisfile.dll` | Royalty-free, open format (Xiph.Org, BSD-3) | [Xiph.Org Vorbis](https://xiph.org/vorbis/) |
| **Opus** | Yes | Yes | `sndfile.dll` + `ogg.dll`, `opus.dll` | Royalty-free IETF RFC 6716 codec (BSD-3) | [Opus Codec Licensing](https://opus-codec.org/license/) |
| **AAC / M4A / WMA** | Yes | **No** | Import only via Windows Media Foundation (`NAudio.Wave.AudioFileReader` in `Audio/AudioDocument.cs:191-192`) | No AAC/M4A/WMA encoder or patent-encumbered library is bundled | `Audio/AudioDocument.cs:191-192`, `Ui/ExportDialog.cs:41-47` |

## Code Verification

- **Import dispatch (`Audio/AudioDocument.cs:185-192`):** Only `.flac`, `.ogg`, `.opus`, and `.mp3` are routed to `SoundFileReader`; all other non-WAV extensions fall through to `new AudioFileReader(fullPath)` (Windows Media Foundation).
- **Export dialog (`Ui/ExportDialog.cs:41-47`):** Exposes strictly `{ WAV, MP3, FLAC, OGG Vorbis, Opus }`. `LicenseComplianceTests.ExportDialog_FormatList_IsClosedToWavMp3FlacOggOpus` enforces that no additional export format (such as AAC) can be added unnoticed.
