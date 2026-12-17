<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro Logo" width="112" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Windows-Audioeditor und Mehrspur-Arbeitsumgebung für Hobbyproduzenten.</strong></p>

<p align="center">
  <a href="README.md">English</a> ·
  <a href="docs/Bedienungsanleitung.md">Bedienungsanleitung</a> ·
  <a href="docs/UserGuide.md">User Guide (EN)</a> ·
  <a href="docs/MCP-Anbindung.md">KI / MCP-Einrichtung</a> ·
  <a href="https://github.com/radioman82/WaveBenchPro/releases">Releases</a>
</p>

> **Status:** WaveBench Pro befindet sich in der Beta-Phase. Prüfe Plugin-Kompatibilität, Audiohardware-Einstellungen und Exporte auf deinem eigenen System, bevor du dich auf ein Projekt verlässt.

![WaveBench Pro MultitrackView mit Audio- und VST3-Instrumentenspuren](docs/images/multiview.png)

WaveBench Pro verbindet einen Einzelspur-Wellenformeditor (**EditView**) mit einem Mehrspur-Sequenzer (**MultitrackView**) für Windows x64. Du kannst Aufnahmen schneiden, Loops arrangieren, deine installierten VST3-Instrumente per MIDI einspielen, eingebaute sowie VST3-Effekte anwenden und bei Bedarf einen KI-Assistenten über den integrierten MCP-Server einbinden.

---

## Wesentliche Funktionen für Hobbyproduzenten

### 1. EditView — Einzelspur-Audiobearbeitung
- **Wellenform & Spektrogramm:** Horizontal und vertikal zoomen, Frequenzen im Spektrogramm prüfen und mit Markern navigieren.
- **Präziser Schnitt & Auswahl:** Ausschneiden, Kopieren, Einfügen, Löschen, am Cursor teilen, auf Auswahl kürzen, Stille einfügen oder Start-/Endpunkte exakt eingeben.
- **Eingebaute & VST3-Effekte:** Direkte Einzeleffekte anwenden (Verstärken, Normalisieren, Ein-/Ausblenden, Polarität umkehren, Audio rückwärts, DC-Offset entfernen, Hoch-/Tiefpass, Equalizer, Kompressor, Peak-Clipper) oder eine kombinierte Kette aus eingebauten und VST3-Effekten mit Vorhörfunktion in einem Undo-Schritt rendern.
- **Clipbearbeitung aus der Mehrspur:** Ein Doppelklick auf einen Clip in der MultitrackView öffnet eine isolierte Arbeitskopie in der EditView; beim Zurückwechseln wird die Änderung in genau diese Platzierung übernommen, während die Originaldatei unverändert bleibt.

![WaveBench Pro EditView mit Effektketten-Editor](docs/images/editview.png)

### 2. MultitrackView — Arrangieren, Aufnehmen & Mischen
- **Audio- und Instrumentenspuren:** Kombiniere Audiospuren mit VST3-Instrumentenspuren. Audiodateien und VST3-Plugins lassen sich direkt aus den Seitenleisten auf Spuren ziehen.
- **Live-MIDI-Aufnahme:** Wähle ein MIDI-Keyboard, spiele ein VST3-Instrument live und nimm direkt auf der Timeline auf, während die Wellenform mitwächst. Audio, MIDI-Noten und Plugin-Zustand werden im Projekt gespeichert.
- **Clip- & Takt-Workflow:** Clips am Taktraster ausrichten, Spuren über den **`Q`**-Button pro Spur auf `1/4`–`1/32` quantisieren, Muster duplizieren oder wiederholen, Spuren einzeln oder gemeinsam stumm-/soloschalten sowie Lautstärke, Panorama und Spur-Effektketten einstellen.
- **Master-Bus & Mixdown:** Eine Master-Effektkette für den Gesamtmix anlegen, den Mixdown vorhören und als WAV-Datei exportieren.

![WaveBench Pro MultitrackView mit fünf Spuren und eingeklappten Seitenleisten](docs/images/multiview2.png)

### 3. Dateiverwaltung, Samples & Oberfläche
- **Formate:** Import von WAV, MP3, FLAC, OGG und Opus; Export von Dokumenten und Mehrspur-Mixdowns als WAV; Stapelkonvertierung mehrerer Dateien.
- **Zwei Projektspeicher-Modi:** `.wbproj` mit Dateiverweisen für die tägliche Arbeit speichern oder **portabel speichern**, um alle verwendeten Audiodateien in einen eigenständigen Projektordner zu kopieren.
- **Sample-Werkzeuge:** Samples automatisch anhand des Taktrasters erkennen, Sampleordner in der Samplebibliothek verwalten und einfache Test-/Drum-Samples in der Sample Factory erzeugen.
- **Anpassbare Oberfläche:** Helles und dunkles Farbschema umschalten sowie die Seitenleisten für Projekte, Dateien und VST-Browser unabhängig ein- und ausblenden.

### 4. Optionale KI- / MCP-Anbindung
- WaveBench Pro funktioniert vollständig eigenständig ohne KI.
- Wenn du einen kompatiblen MCP-Client nutzt (z. B. Hermes, Codex, Antigravity, Claude Desktop oder Claude Code), kannst du ihn direkt unter **Werkzeuge → KI / MCP-Server** einrichten.
- Der verbundene Assistent kann Projekte anlegen, Spuren hinzufügen, Clips platzieren, installierte VST3-Instrumente laden und Arrangements vorbereiten, die du anschließend im Studio anhörst und verfeinerst.

---

## Erste Schritte

1. Lade ein Release-Paket von [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases) herunter und entpacke das Archiv in einen beschreibbaren Ordner.
2. Starte `WaveBenchPro.exe` (eigenständiges Windows-x64-Paket; keine separate .NET-Installation nötig).
3. Wähle dein Audiogerät unter **Werkzeuge → Audio-Hardware…** und scanne deine VST3-Ordner über **Werkzeuge → VST-Verwaltung** oder **Einstellungen…**.
4. Lies die [Bedienungsanleitung](docs/Bedienungsanleitung.md) für eine vollständige Übersicht zu EditView, MultitrackView, KI/MCP und jedem einzelnen Menüeintrag.

## Lizenz

Der eigene Quellcode von WaveBench Pro steht unter der [MIT-Lizenz](LICENSE). Hinweise zu Drittkomponenten stehen in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
