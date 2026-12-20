# Native Codec Provenance & Build Status

WaveBench Pro does **not** compile native codec DLLs from source during CI or `scripts/Publish-Portable.ps1`. Instead, `dotnet restore WellenEditor.csproj --locked-mode` restores the exact NuGet packages locked in `packages.lock.json`:

| NuGet Package | Version | Bundled DLLs | Publisher |
|---|---|---|---|
| `org.sndfile.runtime.win-x64` | `1.2.2` | `sndfile.dll`, `FLAC.dll`, `ogg.dll`, `opus.dll`, `vorbis.dll`, `vorbisenc.dll`, `vorbisfile.dll`, `mpg123.dll`, `out123.dll`, `syn123.dll`, `libmp3lame.dll` | Bassoon project (`https://gitlab.com/PlatinumLucario/Bassoon`) |
| `NAudio.Lame` | `2.1.0` | `libmp3lame.64.dll` | Corey Murtagh (`https://github.com/Corey-M/NAudio.Lame`) |

## Verified Hashes & Upstream Archives

- Exact byte sizes and SHA-256 checksums for all 12 sidecar DLLs are recorded in [NativeDependencies.json](NativeDependencies.json) and verified at package time by `scripts/Publish-Portable.ps1`.
- Exported/PE version inspection results are recorded in [NativeDependencyProvenance.json](NativeDependencyProvenance.json).
- Pinned upstream source release archives and checksums are stored in `licenses/sources/` and indexed in [licenses/SOURCES.json](../licenses/SOURCES.json).

## Open Build Recipe Fact

The exact CMake/compiler flags used by the NuGet package authors to produce the prebuilt binaries inside `org.sndfile.runtime.win-x64` and `NAudio.Lame` are **not published** by those package authors. Until a self-hosted native Windows toolchain build replaces the NuGet binaries, WaveBench Pro fulfills LGPL obligations by shipping the sidecar DLLs unbundled beside `WaveBenchPro.exe`, bundling the official upstream source archives, and providing a three-year written source offer in [licenses/SOURCE_OFFER.md](../licenses/SOURCE_OFFER.md).
