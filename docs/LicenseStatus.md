# License and redistribution status

## Application code

The owner selected the [MIT License](../LICENSE) for the project's own code. The MIT License permits commercial use and redistribution, including sale, subject to its notice requirements. Third-party components remain subject to their own licenses.

The portable Windows x64 package includes the native compressed-audio codec sidecar DLLs listed below alongside `WaveBenchPro.exe` (for WAV, MP3, FLAC, OGG Vorbis, and Opus import/export), while ASIO remains disabled in the public beta profile. Clean-machine and full audio-hardware acceptance remain ongoing during beta.

## Managed dependencies

Application restore resolves the NAudio family at 3.3.0 (MIT in NuGet metadata), NAudio.Lame 2.1.0 (MIT wrapper) and org.sndfile.runtime.win-x64 1.2.2. See packages.lock.json for exact dependency resolution.

The NAudio 3.3.0 family, including the explicitly added NAudio.Asio 3.3.0 package, records source commit `4f8889e2bd34c3978a25652c6c172fa1502ccba3`. The exact [upstream LICENSE](https://raw.githubusercontent.com/naudio/NAudio/4f8889e2bd34c3978a25652c6c172fa1502ccba3/LICENSE) is now included as licenses/NAudio-MIT.txt (SHA-256 `4b3ae8070462a97121738eed135fc8e6502187bffcbcd4ed8b0ee12e042158d1`). This resolves the earlier source-notice lookup gap, not the separate native-codec gates. The .NET runtime's supplied license/notices are included where available.

## Native codecs

The current portable Windows x64 profile includes the native compressed-audio codec sidecar DLLs alongside `WaveBenchPro.exe` (excluded from the single-file bundle so LGPL libraries remain replaceable) and enables WAV, MP3, FLAC, OGG Vorbis, and Opus import/export.

The runtime package contains sndfile, FLAC, Ogg, Vorbis, Opus, mpg123/out123/syn123 and libmp3lame DLLs. NAudio.Lame supplies native LAME binaries for both Windows architectures. The ordinary development configuration retains codec support. The [native dependency inventory](NativeDependencies.json) records hashes from the restored packages.

The runtime package metadata says Apache-2.0, while the upstream [libsndfile licensing page](https://libsndfile.github.io/libsndfile/#licensing) identifies LGPL terms. Package metadata does not replace each bundled library's license.

- NAudio / NAudio.Lame managed wrappers: MIT metadata/notices.
- libsndfile, LAME and mpg123 family: LGPL-family notices require review against the exact native builds and applicable terms.
- FLAC, Ogg, Vorbis and Opus: upstream permissive notices are collected.
- .NET runtime and Windows desktop runtime: their own bundled notices apply.

[LAME's official licensing notes](https://lame.sourceforge.io/license.txt) also distinguish its library use and historical decoder code. The precise source/build provenance and codec versions of every supplied DLL have not been established merely from a NuGet version. [NativeDependencyProvenance.json](NativeDependencyProvenance.json) adds exported runtime version checks: libsndfile 1.2.2, FLAC 1.4.3, Opus 1.4, Vorbis 1.3.7 and LAME 3.100. Other exact native versions remain unconfirmed. The runtime package records libsndfile commit `12d89d85e1a4dacb17e6ab7e4561920b318b7787`; its direct upstream COPYING lookup returned 404, and exact build recipes/corresponding source have not been recovered.

For libraries distributed under LGPL 2.1, review the applicable route in [section 6](https://spdx.org/licenses/LGPL-2.1-only.html), including notices, permitted modification/reverse engineering for debugging modifications, corresponding source and replacement or relinking as applicable. A local FLAC import with the previous package loaded the extracted sndfile.dll despite a replacement beside the executable. The current publishing target excludes codec DLLs from the single-file bundle and verifies their sidecar hashes against the restored packages. Exact source/build material and the applicable distribution route still require review.

## Release checklist

Before a non-beta production release:

1. Retain all required third-party notices in `licenses/` and `THIRD-PARTY-NOTICES.md`, keeping LGPL codec DLLs as replaceable sidecars beside the executable.
2. Complete hardware acceptance and test the complete archive on a clean supported Windows machine.
3. Add Authenticode code signing if distributing outside GitHub Releases.

The files in licenses/ are third-party texts, not a license grant for WaveBench Pro. They are a preparation inventory, not a declaration that every redistribution condition has been fulfilled. No third-party VST plugin or commercial sample is bundled.
