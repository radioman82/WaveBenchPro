# License and redistribution status

**Status Date:** 2026-12-20

## Application code

WaveBench Pro's own source code is licensed under the [MIT License](../LICENSE). The MIT License permits commercial use and redistribution, including sale, subject to its copyright and permission notice requirements. The MIT License does not restrict modifying bundled LGPL sidecar libraries or reverse engineering for debugging such modifications.

The portable Windows x64 package includes the native compressed-audio codec sidecar DLLs listed in [NativeDependencies.json](NativeDependencies.json) alongside `WaveBenchPro.exe` (for WAV, MP3, FLAC, OGG Vorbis, and Opus import/export), as well as ASIO and WASAPI audio hardware support.

## Decisions Recorded (2026-12-20)

- **E-01 (Corresponding Source):** **Variant A** active now — official upstream source tarballs are bundled in `licenses/sources/` together with a formal three-year written source offer in [SOURCE_OFFER.md](../licenses/SOURCE_OFFER.md). The missing build recipes of the upstream NuGet package authors are stated transparently as an open provenance fact.
- **E-02 (Two LAME Copies):** **Variant A** active now — both `libmp3lame.dll` (from `org.sndfile.runtime.win-x64 1.2.2`, used by libsndfile for MP3 decoding) and `libmp3lame.64.dll` (from `NAudio.Lame 2.1.0`, used for MP3 encoding) are documented separately without altering audio behavior.
- **E-03 (Source Request Contact):** GitHub Issues at `https://github.com/radioman82/WaveBenchPro/issues` with the dedicated template `.github/ISSUE_TEMPLATE/source_request.yml`.
- **E-04 (Bundle Sources + Offer):** Both the 7 upstream source tarballs (`licenses/sources/`) and the written offer (`licenses/SOURCE_OFFER.md`) are included in the portable ZIP archive.

## Managed dependencies

Application restore resolves `NAudio` 3.4.0 family (`NAudio`, `NAudio.Asio`, `NAudio.Vst3`, `NAudio.SoundFile`, all MIT), `NAudio.Lame` 2.1.0 (MIT wrapper), and `org.sndfile.runtime.win-x64` 1.2.2. Exact package versions and hashes are locked in `packages.lock.json`.

## Native codecs & LGPL compliance

All 12 native codec DLLs are excluded from the single-file bundle (`WaveBenchPro.exe`) and placed as replaceable sidecars beside the executable (`WaveBenchPro.csproj`, `scripts/Publish-Portable.ps1`). Users may replace any sidecar `.dll` with an ABI-compatible build without recompiling `WaveBenchPro.exe`.

The NuGet metadata of `org.sndfile.runtime.win-x64` (`1.2.2`) declares `Apache-2.0`, whereas the upstream [libsndfile licensing page](https://libsndfile.github.io/libsndfile/#licensing) and bundled `COPYING` texts identify LGPL/BSD terms per library. The aggregate NuGet label is non-authoritative and does not replace each library's license.

### Two LAME DLL paths (E-02 = Variant A)

1. **`libmp3lame.64.dll` (`NAudio.Lame 2.1.0`, LGPL-2.0):** Loaded for MP3 encoding via `LameMP3FileWriter` in `Audio/AudioDocument.cs` (`SaveAsMp3` line 888, `SaveRangeAsMp3` line 916, `SaveStreamingMp3` line 1005).
2. **`libmp3lame.dll` (`org.sndfile.runtime.win-x64 1.2.2`, LGPL-2.0):** Paired with `sndfile.dll` for MP3 decoding via `NAudio.SoundFile.SoundFileReader` in `Audio/AudioDocument.cs` lines 185–189.

Per [LAME's official licensing notes](https://lame.sourceforge.io/license.txt), `libmp3lame` is licensed under **LGPL-2.0** (no GPL requirement is imposed on applications linking against `libmp3lame`).

### LGPL-2.0 / LGPL-2.1 obligation status

- **Notice & copyright holders:** Documented per library in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md) with full license texts in `licenses/`.
- **Replaceability & reverse engineering:** Sidecar DLLs sit beside `WaveBenchPro.exe`; MIT license permits modification and reverse engineering for debugging.
- **Corresponding source & written offer:** Upstream source archives (`libsndfile-1.2.2.tar.gz`, `lame-3.100.tar.gz`, `mpg123-1.32.8.tar.bz2`, plus permissive Xiph archives) are bundled in `licenses/sources/` with SHA-256 checksums in `licenses/SOURCES.json`, accompanied by the three-year written offer in [licenses/SOURCE_OFFER.md](../licenses/SOURCE_OFFER.md).
- **Known provenance limit (stated as fact):** The sidecar DLLs are built and published by the upstream NuGet package authors (`org.sndfile.runtime.win-x64 1.2.2` by the Bassoon project; `NAudio.Lame 2.1.0`). Their exact compiler/CMake build recipes are not published by those package authors. Exported/PE version checks confirm `libsndfile 1.2.2`, `LAME 3.100`, `FLAC 1.4.3`, `libopus 1.4`, and `libVorbis 1.3.7`, while `mpg123.dll`, `out123.dll`, `syn123.dll`, `ogg.dll`, `vorbisenc.dll`, and `vorbisfile.dll` do not expose version symbols (`not exposed`, checked 2026-12-20; see [NativeDependencyProvenance.json](NativeDependencyProvenance.json)).

## Export formats and patent status

See [ExportFormats.md](ExportFormats.md) for the complete format matrix, patent research status (MP3 patents expired in 2017; FLAC/Ogg/Opus royalty-free; AAC/M4A/WMA import-only via Windows Media Foundation `AudioFileReader` at `Audio/AudioDocument.cs:191-192`), and verification rules.

## Verification & release gates

- Automated xUnit compliance tests (`tests/WaveBenchPro.Tests/LicenseComplianceTests.cs`) verify that every DLL in the package has an inventory entry, a license text in `licenses/`, a pinned source URL (no `/master/` or `/main/`), no open-status placeholders, and that the export dialog format list remains closed (`WAV`, `MP3`, `FLAC`, `OGG Vorbis`, `Opus`).
- `scripts/Publish-Portable.ps1` verifies DLL hashes against `docs/NativeDependencies.json`, validates `licenses/sources/` and `licenses/SOURCE_OFFER.md`, blocks packaging if unpinned URLs or open markers appear, excludes internal matrix docs from the user ZIP, and records the SHA-256 of `THIRD-PARTY-NOTICES.md` in `BUILD.json`.
- Authenticode code signing is not enabled for beta builds (tracked separately from licensing).
