<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro Logo" width="112" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Windows-Audioeditor und Mehrspur-Arbeitsumgebung für Hobbyproduzenten.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/actions/workflows/ci.yml"><img src="https://github.com/radioman82/WaveBenchPro/actions/workflows/ci.yml/badge.svg" alt="CI-Status" /></a>
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/github/v/release/radioman82/WaveBenchPro?color=397eaa&amp;label=Version" alt="Aktuelles Release" /></a>
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lizenz-MIT-51718c" alt="MIT-Lizenz" /></a>
</p>

<p align="center">
  <a href="README.md">English</a> ·
  <a href="docs/first_steps-de.md">Erste Schritte</a> ·
  <a href="docs/UserGuide-de.md">Bedienungsanleitung</a> ·
  <a href="docs/SampleFactory-de.md">SampleFactory</a> ·
  <a href="docs/AI_SETUP-de.md">KI / MCP-Einrichtung</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="https://github.com/radioman82/WaveBenchPro/releases">Releases</a>
</p>

> **Status & Sprache:** WaveBench Pro befindet sich in der **Beta-Phase**. Die Oberfläche lässt sich im laufenden Betrieb über **Ansicht → Sprache / Language** oder **Einstellungen…** zwischen **Deutsch** und **Englisch** umschalten.

![WaveBench Pro MultitrackView](docs/images/mainmulti.png)

WaveBench Pro verbindet einen Einzelspur-Wellenformeditor (**EditView**) mit einem Mehrspur-Sequenzer (**MultitrackView**) für Windows x64. Du kannst Aufnahmen schneiden, Loops arrangieren, installierte VST3-Instrumente per MIDI einspielen, eingebaute sowie VST3-Effekte anwenden und bei Bedarf einen KI-Assistenten über den integrierten MCP-Server einbinden.

## Schnellstart & Download

1. Lade `WaveBenchPro-<version>-win-x64.zip` und die zugehörige Prüfsummendatei (`WaveBenchPro-<version>-win-x64.zip.sha256` ab v0.7.18 bzw. `SHA256SUMS.txt` in v0.7.17) von [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases) herunter.
2. Optionale Prüfsummenkontrolle in PowerShell:
   ```powershell
   Get-FileHash .\WaveBenchPro-<version>-win-x64.zip -Algorithm SHA256
   Get-Content .\SHA256SUMS.txt   # bzw. .\WaveBenchPro-<version>-win-x64.zip.sha256
   ```
3. Entpacke das Archiv in einen beschreibbaren Ordner und starte `WaveBenchPro.exe`.
   - Die portablen EXE-Dateien sind **unsigniert** (`Authenticode: false`), daher kann Windows SmartScreen beim ersten Start eine Warnung anzeigen.
4. Konfiguriere dein Audiogerät unter **Werkzeuge → Audio-Hardware…** und scanne deine VST3-Ordner über **Werkzeuge → VST-Verwaltung**.
   - **Test ohne kommerzielle Plugins:** Du kannst das VST3-Hosting mit einem einzelnen kostenlosen/Open-Source-VST3-Plugin (64 Bit) in einem eigenen Testordner ausprobieren; Audiobearbeitung, Aufnahme, eingebaute Effekte und Mixdown funktionieren auch komplett ohne Drittanbieter-Plugins.
5. Nutze [Erste Schritte](docs/first_steps-de.md) oder die [Bedienungsanleitung](docs/UserGuide-de.md) für den vollständigen Überblick.

## Inhalt

- [Wesentliche Funktionen](#wesentliche-funktionen)
- [Systemvoraussetzungen & bekannte Grenzen](#systemvoraussetzungen--bekannte-grenzen)
- [Repository-Struktur](#repository-struktur)
- [Aus dem Quellcode bauen](#aus-dem-quellcode-bauen)
- [Lizenz](#lizenz)

---

## Wesentliche Funktionen

### 1. EditView — Einzelspur-Audiobearbeitung
- **Wellenform & Spektrogramm:** Horizontal und vertikal zoomen, Frequenzen im Spektrogramm prüfen und mit Markern navigieren.
- **Präziser Schnitt & Auswahl:** Ausschneiden, Kopieren, Einfügen, Löschen, am Cursor teilen, auf Auswahl kürzen, Stille einfügen oder Start-/Endpunkte exakt eingeben.
- **Eingebaute & VST3-Effekte:** Direkte Einzeleffekte über `Effekte` (`Amplitude`, `Filter`, `Dynamik`) anwenden oder über **`Effekte…`** (`Effektkette (Native & VST3)…`) eine kombinierte Effektkette mit Vorhörfunktion rendern (jede übernommene Kette ist ein einzelner Schritt im mehrstufigen Undo/Redo-Verlauf).
- **Clipbearbeitung aus der Mehrspur:** Ein Doppelklick auf einen Clip in der MultitrackView öffnet eine isolierte Arbeitskopie in der EditView; beim Zurückwechseln wird die Änderung nur in dieser Platzierung übernommen, während die Originaldatei unverändert bleibt.

![WaveBench Pro EditView](docs/images/editview.png)

### 2. MultitrackView — Arrangieren, Aufnehmen & Mischen
- **Audio- und Instrumentenspuren:** Kombiniere Audiospuren mit VST3-Instrumentenspuren. Audiodateien und VST3-Plugins lassen sich direkt aus den Seitenleisten auf Spuren ziehen.
- **Live-MIDI-Aufnahme & Metronom:** Wähle ein MIDI-Keyboard (`MIDI-Eingang`), schalte den Metronom-Klick (`♩`) zu, spiele ein VST3-Instrument live und nimm direkt auf der Timeline auf, während die Wellenform mitwächst. Audio, MIDI-Noten und Plugin-Zustand werden im Projekt gespeichert.
- **Clip- & Takt-Workflow:** Clips am Taktraster ausrichten, Spuren über **`Q`** auf `1/4`–`1/32` quantisieren, Muster duplizieren oder wiederholen, Spuren stumm-/soloschalten sowie Lautstärke, Panorama und Effektketten pro Spur einstellen.
- **Unterstützung für Plugin-Sequencer:** Für VST3-Drum-Machines, Grooveboxen oder Arpeggiatoren mit eigenem Sequencer gibt es **Plugin-Sequencer (Host-Transport, ohne MIDI-Noten)** für taktgenaue Loops inkl. automatischer `Tempo`/`BPM`-Synchronisation.
- **Master-Bus & Mixdown:** Master-Effektkette (`Master FX` oder `Effekte → Projekt-Master-Effekte…`) anlegen, Mixdown vorhören und als WAV, MP3, FLAC, OGG Vorbis oder Opus exportieren.

![WaveBench Pro Effektkette](docs/images/effects.png)

### 3. SampleFactory (Experimentell)

> **Experimentelle Funktion:** SampleFactory ist experimentell. Preset-Erkennung, Rollen-Klassifikation und Mix-Profile basieren auf Heuristiken; die Ausgabequalität hängt stark vom jeweiligen Drittanbieter-VST3-Plugin ab.

- **Stil-Bibliotheken:** Wähle eine Stilvorlage (z. B. *Schlager (80er)*, *Italo-Disco*, *Eurodance (90er)* oder *Techno*). WaveBench Pro schlägt passende Presets aus deinem Katalog vor, lässt dich Auswahlen vorhören oder tauschen (inkl. Laden einer externen `.vstpreset`-Datei), die Oktave pro Slot (`C1–C4`) einstellen und fehlende Slots in deinen Sample-Pool rendern.
- **Drum- & Key-Map-Kits:** Extrahiert chromatische Snapshots aus Multi-Sound-VST3-Plugins, lässt dich Rollenvorschläge (`Kick`, `Snare`, `Hi-Hat`, `Crash`, …) prüfen und anpassen und speichert sie pro Stil ohne vorherige Kits zu überschreiben.
- **MCP-Integration:** Verbundene Assistenten können erzeugte Drum-Kits auslesen und On-Demand-MIDI-Track-Renders mit Stil-Mix-Voreinstellungen anstoßen.
- **Technische Details:** [docs/SampleFactory-de.md](docs/SampleFactory-de.md)

![SampleFactory — Style Libraries](docs/images/samplefactory-overview.png)

![SampleFactory — Key-Map Kits](docs/images/samplefactory-results-1.png)

![Ergebnis in der MultitrackView — Eurodance Drums](docs/images/samplefactory-results-2.png)

### 4. Dateiverwaltung, Samples & Oberfläche
- **Formate:** Import und Export von WAV, MP3, FLAC, OGG Vorbis und Opus; Stapelkonvertierung mehrerer Dateien (`Datei → Stapelkonvertierung…`).
- **Zwei Projektspeicher-Modi:** `.wbproj` mit Dateiverweisen (`Projekt speichern`) oder **portabel speichern** (`Projekt portabel speichern…`), um alle verwendeten Audiodateien in einen eigenständigen Projektordner zu kopieren.
- **Sample-Werkzeuge:** Samples automatisch anhand des Taktrasters erkennen und Sampleordner in der Samplebibliothek verwalten.
- **Anpassbare Oberfläche:** Helles und dunkles Farbschema (`☀` / `☾`) sowie unabhängig ein-/ausblendbare Seitenleisten für Projekte, Dateien und VST-Browser. Unabhängige EditView-Dateien bleiben unter `Weitere geöffnete Dateien (nicht im Projekt)` getrennt.

### 5. Optionale KI- / MCP-Anbindung
- WaveBench Pro arbeitet vollständig eigenständig ohne KI.
- Kompatible MCP-Clients (Hermes, Codex, Antigravity, Claude Desktop, Claude Code) lassen sich über **Werkzeuge → KI / MCP-Server** einrichten (atomares Schreiben inkl. `.bak-YYYYMMDD-HHmmss`-Backup).
- Der MCP-Server lauscht ausschließlich lokal über **`stdio`** — es wird kein TCP- oder HTTP-Netzwerkport geöffnet.
- Musik-Stilvorlagen liegen unter `skills/music/`. Siehe [docs/AI_SETUP-de.md](docs/AI_SETUP-de.md) und [docs/McpTools.md](docs/McpTools.md).

---

## Systemvoraussetzungen & bekannte Grenzen

- **Betriebssystem:** Windows 10 / 11 (x64). Für das portable ZIP ist keine separate .NET-Installation nötig.
- **Audio & Plugins:** WASAPI (Shared/Exclusive-Wiedergabe, Shared-Aufnahme), ASIO und 64-Bit-VST3-Plugins.
- **Python-Laufzeit:** Für Haupt-App, MCP-Server und Stage-1-DSP-Analysen wird **kein Python** benötigt. Nur der **optionale** Stage-2-Audio-Critic (`tools/audio-critic/`) nutzt bei expliziter Einrichtung via `scripts/Setup-AudioCritic.ps1` eine isolierte Python-Umgebung mit CLAP-Modellgewichten.
- **Bekannte Grenzen:**
  - Die Clipbearbeitung in der EditView ist auf **128 MiB** Arbeitsaudio begrenzt (ca. **5,8 min** bei 48 kHz bzw. **6,3 min** bei 44,1 kHz, 32-Bit-Float Stereo); 64-Bit-**RF64** (>4 GB WAV) wird nicht unterstützt.
  - Die EditView nutzt einen mehrstufigen Undo/Redo-Stack (`UndoHistoryManager`) ohne feste Schrittbegrenzung; begrenzt wird er nur durch freien Arbeitsspeicher und Festplattenplatz.
  - Live-VST3-Instrumente und Plugin-Editoren laufen **im selben Prozess** — ein fehlerhaftes Drittanbieter-Plugin kann WaveBench zum Absturz bringen.
  - Die portablen EXE-Dateien sind **unsigniert** (`Authenticode: false`), daher kann Windows SmartScreen beim ersten Start eine Warnung anzeigen.
  - Entpackte Paketgröße ca. 176 MiB (ca. 184 MB dezimal; Download-ZIP ca. 79 MiB / ca. 82 MB — Self-Contained `WaveBenchPro.exe` inkl. `--mcp`-Modus, austauschbare LGPL-/BSD-Codec-Sidecar-DLLs, Doku und gebündelte LGPL-Quellarchive).

---

## Repository-Struktur

| Pfad | Zweck |
|---|---|
| `WaveBenchPro.sln` / `WaveBenchPro.csproj` | Haupt-WPF-Anwendung (inkl. `--mcp`, `--vst-job`, `--vst-batch`, `--vst-keymap`, `--vst-midi-track`, `--drum-extract`). |
| `Audio/`, `Project/`, `Vst/`, `Ui/` | Audio-Engine, Projektpersistenz/Undo-Redo, VST3-Hosting & Offline-Rendering, WPF-UI & MVVM-ViewModels. |
| `Mcp/` | Gemeinsamer MCP-Server-Kern, Tool-Definitionen, Client-Config-Installer, isolierte VST-Worker und Audio-Critic-Runner (direkt in `WaveBenchPro.exe` enthalten). |
| `WaveBench.Mcp/` | Schlanker eigenständiger Konsolen-Host rund um `Mcp/` (nutzt dieselbe Server-Implementierung). |
| `Vendors/` | Herstellerneutrale Adapter-Registry (`VendorRegistry.cs`) und isolierte C#-Adapter (`Vendors/Arturia/`); **keine** Binärdateien oder DLLs. |
| `tools/audio-critic/` | Optionaler Python-JSONL-Worker (`clap_worker.py`) für lokales Stage-2-CLAP-Tagging (keine gebündelte Python-Laufzeit). |
| `benchmarks/MixdownBench/` | Eigenständiges Messwerkzeug für ASIO-/Playback-/VST3-Benchmarks. |
| `scripts/` | Paketierung (`Publish-Portable.ps1`), optionales CLAP-Setup (`Setup-AudioCritic.ps1`) und Dev-Starter (`Start-WaveBenchPro.cmd`). |
| `tests/` | Unit- und Integrationstests (`WaveBenchPro.Tests`, `WaveBench.Mcp.Tests`). |

---

## Aus dem Quellcode bauen

Erfordert Windows x64, das .NET-10-SDK gemäß [global.json](global.json) sowie **PowerShell 7+ (`pwsh`)** für die Paketierung (Windows PowerShell 5.1 wird von `Publish-Portable.ps1` nicht unterstützt):

```powershell
dotnet restore WaveBenchPro.sln --locked-mode
dotnet build WaveBenchPro.sln -c Release --no-restore
dotnet test WaveBenchPro.sln -c Release --no-restore --filter "Category!=Hardware"
pwsh -File scripts/Publish-Portable.ps1
```

Zum lokalen Starten des fertigen Release-Builds steht `scripts/Start-WaveBenchPro.cmd` bereit.

## Lizenz

Der eigene Quellcode von WaveBench Pro steht unter der [MIT-Lizenz](LICENSE). Hinweise zu Drittkomponenten, austauschbaren LGPL-/BSD-Codec-Sidecar-DLLs sowie das schriftliche LGPL-Quellenangebot stehen in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), [licenses/SOURCE_OFFER.md](licenses/SOURCE_OFFER.md) und `licenses/`. Siehe auch [CONTRIBUTING.md](CONTRIBUTING.md), [SECURITY.md](SECURITY.md) und [docs/media/CREDITS.md](docs/media/CREDITS.md).

> **Marken & Screenshots:** In Screenshots gezeigte VST3-Instrumente und -Effekte dienen ausschließlich der Illustration. Alle Marken gehören ihren jeweiligen Inhabern; es besteht keine Verbindung oder Billigung.
