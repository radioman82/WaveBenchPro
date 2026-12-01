# WaveBench Pro

WaveBench Pro (`main`) umfasst **VST3-Instrumente (VSTi)** mit Offline-Rendering und Echtzeit-Pattern-Vorhören, den **WaveBench MCP-Server** (11 Produktions-Tools) für KI-gestützte Musik- und Audioproduktion, gebündelte **native Audio-Codecs** (MP3, OGG, FLAC, Opus), UNC-Netzwerkpfade (NAS/Shares) und verfeinerte Editing-Workflows. Format 3 erhält Ansichts-/Loop-Zustand und liest Format 2. Speichern ist transaktional und abbrechbar. Details: [Projektformat](docs/ProjectFormat.md).

[English](README.md) · [Bedienung](docs/UserGuide.md) · [Architektur](docs/Architecture.md)

Windows-Audioeditor und Mehrspur-Sequenzer mit integrierter KI-MCP-Schnittstelle. Entwickelt mit C#, WPF, .NET 9 und NAudio.

![Wellenformansicht](docs/images/editor.png)

## Download und Start

Das Release **v0.4.0** steht als portables Paket bereit. Siehe [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases).

Das portable ZIP vollständig in einen beschreibbaren Ordner entpacken und **WaveBenchPro.exe** (GUI) oder **WaveBench.Mcp.exe** (MCP Server) starten. Begleitende native DLLs und Lizenzhinweise zusammenlassen. Die .NET-Laufzeit ist enthalten; zum Start wird kein SDK benötigt. Die Builds sind derzeit nicht signiert.

**Plattform:** Windows 11 x64 mit funktionierendem WASAPI-Audiogerät. Speicher- und Platzbedarf hängen vom Material und den Effekten ab.

## Funktionen

- **WaveBench MCP-Server:** Integrierter Model Context Protocol Server über `stdio` (JSON-RPC 2.0) mit 11 Produktions-Tools (`scan_samples`, `create_project`, `add_track`, `add_clip`, `set_track_effects`, `save_project`, `render_mixdown`, `play_project`, `get_project_summary`, `list_instruments`, `render_instrument_clip`).
- **VST3-Instrumente (VSTi) & Offline-Rendering:** Installierte VST3-Instrumente scannen, Pattern/Noten live vorhören und MIDI/Pattern offline als Audioclip oder Mehrspur-Track rendern.
- **Native Audio-Codecs:** Vorab gebündelte 64-Bit Codecs für MP3 (LAME), Ogg Vorbis, FLAC, Opus und libsndfile.
- **UNC-Pfad-Unterstützung:** Projekte und Samples direkt von SMB/NAS-Freigaben (`\\server\share\...`) laden und speichern.
- Auswahl, Ausschneiden, Kopieren, Einfügen, Löschen, Undo/Redo und Auswahl-Schleifen.
- Datei -> Neue Audiodatei (`Strg+N`) für leere Audio-Puffer, schnelle EditView-Umschaltung und Doppelklick auf Samples.
- Lineare Drehregler mit `Shift`-Präzisionsmodus, zoom-zentrierte Selektion und optimiertes Polyline-Rendering.
- WAV-Zugriff in Blöcken mit Wellenformanalyse im Hintergrund und WAV-Export.
- Wellenform/Spektrogramm und getrennte horizontale/vertikale Zoomtasten mit Reset.
- Stereo-Pegelanzeige mit Peak, RMS, Peak-Hold und Clipping.
- WASAPI Shared als Standard, optional Exclusive-Wiedergabe und getrennte Ein-/Ausgabe: [Audio-Hardware](docs/AudioHardware.md).
- Verstärkung, Normalisierung, Fades, EQ, Hoch-/Tiefpass, Kompressor und Peak-Clipper.
- Installierte VST3-Effekte scannen, bearbeiten, live abhören und offline anwenden.
- Dateien in Mehrspur ziehen: Spuren entstehen automatisch. Beat-/Taktraster, BPM, Clippositionen, Lautstärke, Panorama, Stumm und Solo.
- Spur-Inserts, verschiebbare Auswahl-Schleifen und blockweiser WAV-Mixdown.
- Mehrspurprojekte speichern/öffnen: unveränderte Quellen bleiben Referenzen,
  bearbeitete und aufgenommene Quellen werden projektsicher als Assets abgelegt.
  Details: [Projektformat](docs/ProjectFormat.md).

![Mehrspuransicht](docs/images/multitrack.png)

![FX-Rack](docs/images/fx-rack.png)

![VST3-Instrumente (VSTi)](docs/images/vsti-organizer.png)

![Spektrogramm](docs/images/spectrogram.png)

## Experimentelle Wiedergabe

Unter **Optionen → Mehrspur: neue Wiedergabe (experimentell)** aktivieren. Private Spurdateien einschließlich Effekten werden vorbereitet; Sprünge/Loops lesen danach diesen kontinuierlichen Render.

Die Mixerregler benötigen keine neue Effektvorbereitung. Bereits gepufferte Daten verzögern die Reaktion: 4/8/16 Blöcke à 1024 Frames entsprechen bei 48 kHz etwa 85/171/341 ms, zuzüglich Ausgangspuffer. Die bisherige Engine bleibt Standard und manuell wählbarer Rückfall. Fehler werden gemeldet; Inserts werden nicht still umgangen.

## Bekannte Grenzen

- Eine vollständige Hardware-Langzeitabnahme steht aus; Kurztests belegen keine Dauerbetriebs-Stabilität über alle Audio-Interfaces hinweg.
- Im experimentellen Modus für vorbereitete Mehrspur-Wiedergabe werden bei Clip- oder Effektänderungen alle belegten Spuren neu in temporäre WAV-Dateien gerendert; große Projekte können Minuten und viel Speicherplatz benötigen.
- Es gelten die Standard-RIFF/WAV-Größenlimits (~4 GB); RF64 und WASAPI-Exclusive-Aufnahme werden nicht unterstützt. (Ein Build mit `-p:BetaProfile=true` deaktiviert zusätzlich ASIO und schließt gebündelte komprimierte Audio-Codecs aus.)
- VST3-Plugins laufen im Programmprozess und können die Anwendung aufhängen oder zum Absturz bringen; nicht jedes VST3-Plugin ist kompatibel oder deterministisch.
- Der integrierte Peak-Clipper arbeitet frameweise ohne Lookahead-Limiter. BPM-Hinweise beim Sample-Scan stammen aus Dateinamen, nicht aus einer Signal-Beat-Erkennung.
- Startzeit, RAM-Bedarf, akustische Latenz und dauerhaft störungsfreie Wiedergabe sind nicht pauschal zugesichert.

Build-Befehle stehen im [englischen README](README.md#build-and-test) und in der [Architektur](docs/Architecture.md#build-and-packaging). Windows und das zu [global.json](global.json) passende .NET-9-SDK sind nötig.

Probleme nachvollziehbar über [Issues](https://github.com/radioman82/WaveBenchPro/issues) melden; private Pfade/Audiodateien weglassen. Es gibt keine zugesagte Reaktionszeit.

Der eigene Projektcode steht unter der [MIT-Lizenz](LICENSE). Für enthaltene Drittanbieterkomponenten gelten ihre jeweiligen Lizenzbedingungen. [Lizenzstatus](docs/LicenseStatus.md) und [Drittanbieterhinweise](THIRD-PARTY-NOTICES.md) erläutern die offenen Prüfungen für das Paket. Der Beta-Entwurf ist noch nicht zur Weitergabe freigegeben.
