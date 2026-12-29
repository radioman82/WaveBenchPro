<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro Logo" width="112" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Windows-Audioeditor und Mehrspur-Arbeitsumgebung für Hobbyproduzenten.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/github/v/release/radioman82/WaveBenchPro?color=397eaa&amp;label=Version" alt="Aktuelles Release" /></a>
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lizenz-MIT-51718c" alt="MIT-Lizenz" /></a>
</p>

<p align="center">
  <a href="README.md">English</a> ·
  <a href="docs/first_steps-de.md">Erste Schritte</a> ·
  <a href="docs/UserGuide-de.md">Bedienungsanleitung</a> ·
  <a href="docs/UserGuide.md">User Guide (EN)</a> ·
  <a href="docs/AI_SETUP-de.md">KI / MCP-Einrichtung</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="https://github.com/radioman82/WaveBenchPro/releases">Releases</a>
</p>

> **Status & Sprache:** WaveBench Pro befindet sich in der **Beta-Phase**. Die Oberfläche lässt sich im laufenden Betrieb über **Ansicht → Sprache / Language** oder **Einstellungen…** zwischen **Deutsch** und **Englisch** umschalten. Prüfe Plugin-Kompatibilität, Audiohardware-Einstellungen und Exporte auf deinem eigenen System, bevor du dich auf ein Projekt verlässt.

![WaveBench Pro MultitrackView](docs/images/mainmulti.png)

WaveBench Pro verbindet einen Einzelspur-Wellenformeditor (**EditView**) mit einem Mehrspur-Sequenzer (**MultitrackView**) für Windows x64. Du kannst Aufnahmen schneiden, Loops arrangieren, deine installierten VST3-Instrumente per MIDI einspielen, eingebaute sowie VST3-Effekte anwenden und bei Bedarf einen KI-Assistenten über den integrierten MCP-Server einbinden.

## Inhalt

- [Wesentliche Funktionen](#wesentliche-funktionen-für-hobbyproduzenten)
- [Systemvoraussetzungen & bekannte Grenzen](#systemvoraussetzungen--bekannte-grenzen)
- [Erste Schritte](#erste-schritte)
- [Aus dem Quellcode bauen](#aus-dem-quellcode-bauen)
- [Lizenz](#lizenz)

---

## Wesentliche Funktionen für Hobbyproduzenten

### 1. EditView — Einzelspur-Audiobearbeitung
- **Wellenform & Spektrogramm:** Horizontal und vertikal zoomen, Frequenzen im Spektrogramm prüfen und mit Markern navigieren.
- **Präziser Schnitt & Auswahl:** Ausschneiden, Kopieren, Einfügen, Löschen, am Cursor teilen, auf Auswahl kürzen, Stille einfügen oder Start-/Endpunkte exakt eingeben.
- **Eingebaute & VST3-Effekte:** Direkte Einzeleffekte über das Menü `Effekte` (`Amplitude`, `Filter`, `Dynamik`) anwenden oder über den Button **`Effekte…`** (`Effektkette (Native & VST3)…`) eine kombinierte Effektkette mit Vorhörfunktion in einem Undo-Schritt rendern.
- **Clipbearbeitung aus der Mehrspur:** Ein Doppelklick auf einen Clip in der MultitrackView öffnet eine isolierte Arbeitskopie in der EditView; beim Zurückwechseln wird die Änderung in genau diese Platzierung übernommen, während die Originaldatei unverändert bleibt.

![WaveBench Pro EditView](docs/images/editview.png)

### 2. MultitrackView — Arrangieren, Aufnehmen & Mischen
- **Audio- und Instrumentenspuren:** Kombiniere Audiospuren mit VST3-Instrumentenspuren. Audiodateien und VST3-Plugins lassen sich direkt aus den Seitenleisten auf Spuren ziehen.
- **Live-MIDI-Aufnahme & Metronom:** Wähle ein MIDI-Keyboard (`MIDI-Eingang`), schalte bei Bedarf den Metronom-Klick (`♩`) zu, spiele ein VST3-Instrument live und nimm direkt auf der Timeline auf, während die Wellenform mitwächst. Audio, MIDI-Noten und Plugin-Zustand werden im Projekt gespeichert.
- **Clip- & Takt-Workflow:** Clips am Taktraster ausrichten, Spuren über den **`Q`**-Button pro Spur auf `1/4`–`1/32` quantisieren, Muster duplizieren oder wiederholen, Spuren einzeln oder gemeinsam stumm-/soloschalten sowie Lautstärke, Panorama und Spur-Effektketten einstellen.
- **Master-Bus & Mixdown:** Eine Master-Effektkette (`Master FX` oder `Effekte → Projekt-Master-Effekte…`) anlegen, den Mixdown vorhören und als WAV, MP3, FLAC, OGG Vorbis oder Opus exportieren.

![WaveBench Pro Effektkette](docs/images/effects.png)

### 3. Dateiverwaltung, Samples & Oberfläche
- **Formate:** Import und Export von WAV, MP3, FLAC, OGG Vorbis und Opus; Stapelkonvertierung mehrerer Dateien (`Datei → Stapelkonvertierung…`).
- **Zwei Projektspeicher-Modi:** `.wbproj` mit Dateiverweisen für die tägliche Arbeit speichern (`Projekt speichern`) oder **portabel speichern** (`Projekt portabel speichern…`), um alle verwendeten Audiodateien in einen eigenständigen Projektordner zu kopieren.
- **Sample-Werkzeuge:** Samples automatisch anhand des Taktrasters erkennen und Sampleordner in der Samplebibliothek verwalten.
- **Anpassbare Oberfläche:** Helles und dunkles Farbschema umschalten (`☀` / `☾`) sowie die Seitenleisten für Projekte, Dateien und VST-Browser unabhängig ein- und ausblenden. In der MultitrackView bleiben unabhängige EditView-Dateien unter `Weitere geöffnete Dateien (nicht im Projekt)` getrennt.
- **SampleFactory *(Experimentell)*:** Erprobt einen heuristischen Ansatz, um installierte VST3-Presets in spielbare Sample-Pools und On-Demand-MIDI-Spuren zu überführen; Ergebnisse hängen vom Plugin-Verhalten ab und sind experimentell.
  - **Stil-Bibliotheken:** Wähle eine Stilvorlage (z. B. *Schlager (80er)*, *Italo-Disco*, *Eurodance (90er)* oder *Techno*). WaveBench Pro schlägt heuristisch passende Presets aus deinem Katalog vor, lässt dich Auswahlen vorhören oder tauschen und rendert fehlende Slots in deinen Sample-Pool.
  - **Drum- & Key-Map-Kits *(Experimentell)*:** Extrahiert chromatische Snapshots aus Multi-Sound-Plugins (wie *WAVESTATION*), lässt dich die vorgeschlagenen Rollen (`Kick`, `Snare`, `Hi-Hat`, `Crash`, …) prüfen und anpassen und speichert sie pro Stil ohne vorherige Kits zu überschreiben.
  - **MCP-Integration:** Verbundene Assistenten können auf deine erzeugten Drum-Kits zugreifen und heuristische MIDI-Track-Renders mit Stil-Mix-Voreinstellungen anstoßen; die Klangqualität variiert je nach Plugin und Preset.
  - **Technische Details:** [docs/SampleFactory.md](docs/SampleFactory.md)

> **Experimentelle Funktion (SampleFactory):** SampleFactory ist experimentell; Preset-Erkennung, Rollen-Klassifikation und Mix-Profile basieren auf Heuristiken, und die Ausgabequalität variiert deutlich je nach Drittanbieter-VST3-Plugin.

![SampleFactory — Style Libraries](docs/images/samplefactory12.png)

![SampleFactory — Key-Map Kits](docs/images/result_samplefactory2.png)

![Ergebnis in der MultitrackView — Eurodance Drums](docs/images/result_samplefactory12_result.png)

### 4. Optionale KI- / MCP-Anbindung
- WaveBench Pro arbeitet vollständig eigenständig ohne KI.
- Kompatible MCP-Clients (Hermes, Codex, Antigravity, Claude Desktop, Claude Code) lassen sich über **Werkzeuge → KI / MCP-Server** einrichten (legt vor Änderungen an bestehenden Konfigurationen automatisch ein `.bak-YYYYMMDD-HHmmss`-Backup an).
- Musik-Stilvorlagen für den Assistenten liegen unter `skills/music/`.

---

## Systemvoraussetzungen & bekannte Grenzen

- **Betriebssystem:** Windows 10 / 11 (x64). Für das portable ZIP ist keine separate .NET-Installation nötig.
- **Audio & Plugins:** WASAPI (Shared/Exclusive-Wiedergabe, Shared-Aufnahme), ASIO und 64-Bit-VST3-Plugins. Es wird keine Python-Installation benötigt.
- **Bekannte Grenzen:**
  - Die Clipbearbeitung in der EditView ist auf **128 MiB** Arbeitsaudio begrenzt; 64-Bit-**RF64** (>4 GB WAV) wird nicht unterstützt.
  - Live-VST3-Instrumente und Plugin-Editoren laufen **im selben Prozess** — ein fehlerhaftes Drittanbieter-Plugin kann WaveBench zum Absturz bringen.
  - Die EXE-Dateien sind **unsigniert** (`Authenticode: false`), daher kann Windows SmartScreen beim ersten Start eine Warnung anzeigen.
  - Entpackte Paketgröße ca. 167 MiB (einzelne Self-Contained-EXE `WaveBenchPro.exe` inkl. `--mcp`-Modus sowie Sidecar-Codec-DLLs).

---

## Erste Schritte

1. Lade `WaveBenchPro-<version>-win-x64.zip` von [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases) herunter und entpacke das Archiv in einen beschreibbaren Ordner.
2. Starte `WaveBenchPro.exe`.
3. Wähle dein Audiogerät unter **Werkzeuge → Audio-Hardware…** und scanne deine VST3-Ordner über **Werkzeuge → VST-Verwaltung** oder **Werkzeuge → Einstellungen…**.
4. Lies die [Bedienungsanleitung](docs/UserGuide-de.md) für eine vollständige Übersicht und Menüreferenz.

## Aus dem Quellcode bauen

Erfordert Windows x64 und das .NET-10-SDK gemäß [global.json](global.json):

```powershell
dotnet restore WaveBenchPro.csproj --locked-mode
dotnet test tests/WaveBenchPro.Tests/WaveBenchPro.Tests.csproj --filter "Category!=Hardware"
pwsh -File scripts/Publish-Portable.ps1
```

## Lizenz

Der eigene Quellcode von WaveBench Pro steht unter der [MIT-Lizenz](LICENSE). Hinweise zu Drittkomponenten, mitgelieferten LGPL-/Open-Source-Codecs sowie das schriftliche LGPL-Quellenangebot stehen in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), [licenses/SOURCE_OFFER.md](licenses/SOURCE_OFFER.md) und `licenses/`. Siehe auch [CONTRIBUTING.md](CONTRIBUTING.md), [SECURITY.md](SECURITY.md) und [docs/media/CREDITS.md](docs/media/CREDITS.md).

> **Marken & Screenshots:** In Screenshots gezeigte VST3-Instrumente und -Effekte dienen ausschließlich der Illustration. Alle Marken gehören ihren jeweiligen Inhabern; es besteht keine Verbindung oder Billigung.
