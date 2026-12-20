# Written Offer for Corresponding Source Code (LGPL-2.0 / LGPL-2.1)

**Effective Date / Ausstellungsdatum:** 2026-12-20  
**Valid Until / Gültig bis mindestens:** 2029-12-20 (3 years from distribution)

---

## English

WaveBench Pro distributes the following native libraries as replaceable sidecar DLLs alongside `WaveBenchPro.exe` under the terms of the GNU Lesser General Public License (LGPL):

| DLL(s) | Library | Confirmed Version | License | Bundled Upstream Source Archive |
|---|---|---|---|---|
| `sndfile.dll` | libsndfile | `1.2.2` (PE VersionInfo / `sf_version_string`) | LGPL-2.1 | `licenses/sources/libsndfile-1.2.2.tar.gz` |
| `mpg123.dll`, `out123.dll`, `syn123.dll` | mpg123 | Unconfirmed (`not exposed` in binary; reference archive `1.32.8`) | LGPL-2.1 | `licenses/sources/mpg123-1.32.8.tar.bz2` |
| `libmp3lame.dll` | LAME (`org.sndfile.runtime.win-x64 1.2.2`) | `3.100` (PE VersionInfo) | LGPL-2.0 | `licenses/sources/lame-3.100.tar.gz` |
| `libmp3lame.64.dll` | LAME (`NAudio.Lame 2.1.0`) | `3.100` (PE VersionInfo) | LGPL-2.0 | `licenses/sources/lame-3.100.tar.gz` |

In addition, the permissive BSD-3 upstream source archives (`flac-1.4.3.tar.gz`, `ogg-1.3.5.tar.gz`, `vorbis-1.3.7.tar.gz`, `opus-1.4.tar.gz`) are included in `licenses/sources/` for completeness. Exact URLs, sizes, and SHA-256 checksums are recorded in `licenses/SOURCES.json`.

### Written Offer (LGPL-2.1 §6 / LGPL-2.0 §6)

Although the upstream source archives are already included in `licenses/sources/` inside the portable distribution package, WaveBench Pro additionally offers to provide any recipient of `WaveBenchPro.exe` with a complete machine-readable copy of the corresponding upstream source code listed above, for a period of at least **three (3) years** from the date of distribution (`2026-12-20` through at least `2029-12-20`), for a charge no more than the cost of physically performing source distribution (or free of charge electronically).

**Contact for source requests:**
- **Primary / Issue Tracker:** <https://github.com/radioman82/WaveBenchPro/issues/new?template=source_request.yml>
- **Repository:** <https://github.com/radioman82/WaveBenchPro>

### Transparency Note on NuGet Build Recipes

The sidecar DLLs are restored from the locked NuGet packages `org.sndfile.runtime.win-x64` (`1.2.2`) and `NAudio.Lame` (`2.1.0`) as recorded in `packages.lock.json` and `docs/NativeDependencies.json`. The exact compiler/CMake build recipes used by those NuGet package authors are **not published** by the package authors. WaveBench Pro therefore supplies the official upstream release archives and documents this provenance gap explicitly in `docs/LicenseStatus.md` and `docs/NativeDependencyProvenance.json`.

### Modification & Reverse Engineering

WaveBench Pro's own code is licensed under the MIT License (`LICENSE`). Nothing in the MIT License restricts modifying the LGPL sidecar libraries or reverse engineering for debugging modifications to those libraries.

---

## Deutsch

WaveBench Pro liefert die folgenden nativen Bibliotheken als austauschbare Sidecar-DLLs neben `WaveBenchPro.exe` unter den Bedingungen der GNU Lesser General Public License (LGPL) aus:

- `sndfile.dll` — **libsndfile 1.2.2** (LGPL-2.1, Archiv: `licenses/sources/libsndfile-1.2.2.tar.gz`)
- `mpg123.dll`, `out123.dll`, `syn123.dll` — **mpg123** (Fassung im Binary nicht bestätigt; Referenzarchiv `1.32.8`, LGPL-2.1, Archiv: `licenses/sources/mpg123-1.32.8.tar.bz2`)
- `libmp3lame.dll` — **LAME 3.100** aus `org.sndfile.runtime.win-x64 1.2.2` (LGPL-2.0, Archiv: `licenses/sources/lame-3.100.tar.gz`)
- `libmp3lame.64.dll` — **LAME 3.100** aus `NAudio.Lame 2.1.0` (LGPL-2.0, Archiv: `licenses/sources/lame-3.100.tar.gz`)

### Schriftliches Quellenangebot (LGPL-2.1 §6 / LGPL-2.0 §6)

Obwohl die Upstream-Quellarchive bereits im Verzeichnis `licenses/sources/` des portablen Pakets beiliegen, bietet WaveBench Pro jedem Empfänger von `WaveBenchPro.exe` zusätzlich an, den vollständigen maschinenlesbaren Quellcode der oben genannten LGPL-Bibliotheken für mindestens **drei (3) Jahre** ab Auslieferungsdatum (`2026-12-20` bis mindestens `2029-12-20`) höchstens gegen Erstattung der physischen Distributionskosten (elektronisch kostenlos) bereitzustellen.

**Kontaktweg für Quellenanfragen:**
- **GitHub Issue (Vorlage):** <https://github.com/radioman82/WaveBenchPro/issues/new?template=source_request.yml>

**Hinweis zu den NuGet-Build-Rezepten:** Die exakten Compiler-/CMake-Build-Rezepte der NuGet-Paketautoren (`org.sndfile.runtime.win-x64 1.2.2` / `NAudio.Lame 2.1.0`) sind von den Paketautoren nicht veröffentlicht worden. WaveBench Pro liefert daher die offiziellen Upstream-Quellarchive mit und dokumentiert diesen Sachstand offen in `docs/LicenseStatus.md` und `docs/NativeDependencyProvenance.json`.
