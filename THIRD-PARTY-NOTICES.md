# Third-party notices

WaveBench Pro's own code is licensed under the [MIT License](LICENSE). Third-party software has separate licenses.

The portable Windows x64 package includes the native compressed-audio codec sidecar DLLs listed below (for WAV, MP3, FLAC, OGG Vorbis, and Opus import/export) as well as ASIO and WASAPI audio hardware support.

## Replaceability, Modification & Reverse Engineering (LGPL)

**English:** All native LGPL codec libraries (`sndfile.dll`, `libmp3lame.dll`, `libmp3lame.64.dll`, `mpg123.dll`, `out123.dll`, `syn123.dll`) are excluded from the single-file executable bundle and distributed as replaceable sidecar DLLs beside `WaveBenchPro.exe`. Any recipient may replace these DLLs with ABI-compatible builds. WaveBench Pro's own [MIT License](LICENSE) imposes no restriction on modifying these libraries or on reverse engineering for debugging modifications to them. Corresponding upstream source archives and a written three-year source offer are provided in [licenses/SOURCE_OFFER.md](licenses/SOURCE_OFFER.md) and `licenses/sources/`.

**Deutsch:** Alle nativen LGPL-Codec-Bibliotheken (`sndfile.dll`, `libmp3lame.dll`, `libmp3lame.64.dll`, `mpg123.dll`, `out123.dll`, `syn123.dll`) sind vom Single-File-Bundle ausgenommen und liegen als austauschbare Sidecar-DLLs neben `WaveBenchPro.exe`. Jede Empfängerin und jeder Empfänger darf diese DLLs durch ABI-kompatible Builds ersetzen. Die eigene [MIT-Lizenz](LICENSE) von WaveBench Pro schränkt weder Änderungen an diesen Bibliotheken noch Reverse Engineering zum Debuggen solcher Änderungen ein. Die zugehörigen Upstream-Quellarchive sowie ein schriftliches Drei-Jahres-Quellenangebot befinden sich in [licenses/SOURCE_OFFER.md](licenses/SOURCE_OFFER.md) und `licenses/sources/`.

## Components

| Component | DLL(s) / Package | Copyright Holder | License & Notice | Source Offer |
|---|---|---|---|---|
| NAudio Core, MIDI, WinMM, WASAPI, SoundFile | NAudio 3.4.0 family (managed) | Mark Heath and contributors | MIT — `licenses/NAudio-MIT.txt` | — |
| ASIO driver integration | NAudio.Asio 3.4.0 (managed) | Mark Heath and contributors | MIT — `licenses/NAudio-MIT.txt` (uses system ASIO driver) | — |
| VST3 hosting | NAudio.Vst3 3.4.0 (managed) | Mark Heath and contributors | MIT — `licenses/NAudio-MIT.txt` (plugins carry own terms) | — |
| NAudio.Lame (managed wrapper) | NAudio.Lame 2.1.0 | Corey Murtagh | MIT — `licenses/NAudio-Lame-MIT.txt` | — |
| libsndfile 1.2.2 | `sndfile.dll` (`org.sndfile.runtime.win-x64 1.2.2`) | Erik de Castro Lopo and contributors | LGPL-2.1 — `licenses/libsndfile-COPYING.txt`, `licenses/LGPL-2.1.txt` | [SOURCE_OFFER.md](licenses/SOURCE_OFFER.md) |
| LAME 3.100 (libsndfile runtime build) | `libmp3lame.dll` (`org.sndfile.runtime.win-x64 1.2.2`, MP3 read via libsndfile) | The LAME Project | LGPL-2.0 — `licenses/LGPL-2.0.txt` | [SOURCE_OFFER.md](licenses/SOURCE_OFFER.md) |
| LAME 3.100 (NAudio.Lame build) | `libmp3lame.64.dll` (`NAudio.Lame 2.1.0`, MP3 export via `LameMP3FileWriter`) | The LAME Project | LGPL-2.0 — `licenses/LGPL-2.0.txt` | [SOURCE_OFFER.md](licenses/SOURCE_OFFER.md) |
| mpg123 (version unconfirmed in binary) | `mpg123.dll`, `out123.dll`, `syn123.dll` (`org.sndfile.runtime.win-x64 1.2.2`) | Michael Hipp and contributors | LGPL-2.1 — `licenses/mpg123-COPYING.txt`, `licenses/LGPL-2.1.txt` | [SOURCE_OFFER.md](licenses/SOURCE_OFFER.md) |
| FLAC 1.4.3 | `FLAC.dll` (`org.sndfile.runtime.win-x64 1.2.2`) | Xiph.Org Foundation and Josh Coalson | BSD-3-Clause — `licenses/FLAC-COPYING.Xiph.txt` | `licenses/sources/` |
| libogg (version unconfirmed in binary) | `ogg.dll` (`org.sndfile.runtime.win-x64 1.2.2`) | Xiph.Org Foundation | BSD-3-Clause — `licenses/libogg-COPYING.txt` | `licenses/sources/` |
| libvorbis 1.3.7 | `vorbis.dll`, `vorbisenc.dll`, `vorbisfile.dll` (`org.sndfile.runtime.win-x64 1.2.2`) | Xiph.Org Foundation | BSD-3-Clause — `licenses/libvorbis-COPYING.txt` | `licenses/sources/` |
| libopus 1.4 | `opus.dll` (`org.sndfile.runtime.win-x64 1.2.2`) | Xiph.Org Foundation and contributors | BSD-3-Clause — `licenses/Opus-COPYING.txt` | `licenses/sources/` |
| .NET / WPF runtime | `Microsoft.NETCore.App.Runtime.win-x64` / `Microsoft.WindowsDesktop.App.Runtime.win-x64` (10.0.x) | .NET Foundation and Microsoft | MIT + bundled third-party notices in `licenses/` | — |
| System.Numerics.Tensors | `9.0.0`, source revision `9d5a6a9aa463d6d10b0b0ba6d5982cc82f363dc3` | .NET Foundation and Microsoft | MIT (matches bundled .NET runtime notices) | — |

See [docs/LicenseStatus.md](docs/LicenseStatus.md), [docs/NativeDependencies.json](docs/NativeDependencies.json), [docs/NativeDependencyProvenance.json](docs/NativeDependencyProvenance.json), [licenses/SOURCES.json](licenses/SOURCES.json), and [licenses/SOURCE_OFFER.md](licenses/SOURCE_OFFER.md). Native codec terms are not superseded by an aggregate NuGet package's license label.

VST is a registered trademark of Steinberg Media Technologies GmbH. WaveBench Pro hosts VST3 through NAudio; no Steinberg endorsement or third-party plugin license is implied.

The portable package includes no installed VST plugins or user audio material. All bundled third-party license texts and upstream source archives are included in `licenses/`.
