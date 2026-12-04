# WaveBench Pro

WaveBench Pro (`main`) umfasst **VST3-Instrumente (VSTi)** mit Offline-Rendering und Echtzeit-Pattern-Vorhören, den **WaveBench MCP-Server** (27 Produktions-Tools) für KI-gestützte Musik- und Audioproduktion, eine Master-Effektkette (nativ & VST3) mit globalem Ketten-Bypass, Sample Factory Batch-Rendering, smarte Audio-Analyse/-Bearbeitung, externe Genre-Skills (`italo-disco`, `house`, `synthwave`, `techno` u. a.), UNC-Netzwerkpfade (NAS/Shares) sowie schnelle Schnitt-, Zoom- und Marker-Workflows. Format 3 erhält Ansichts-/Loop-Zustand, Master-Effekte, Ketten-Bypass, benannte Marker sowie VSTi-/MIDI-Metadaten und liest Format 2. Speichern ist transaktional und abbrechbar. Details: [Projektformat](docs/ProjectFormat.md). (Eigene Builds aus dem Quellcode unterstützen zusätzlich MP3, OGG, FLAC, Opus und ASIO; das öffentliche Portable-ZIP nutzt das WAV/WASAPI-Profil.)

[English](README.md) · [Bedienung](docs/UserGuide.md) · [Architektur](docs/Architecture.md)

Windows-Audioeditor und Mehrspur-Sequenzer mit integrierter KI-MCP-Schnittstelle. Entwickelt mit C#, WPF, .NET 9 und NAudio.

![Wellenformansicht](docs/images/editor.png)

## Download und Start

Das Release **v0.5.0** steht als portables Paket bereit. Siehe [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases) und die [MCP-Tool-Referenz (27 Tools)](docs/McpTools.md).

Das portable ZIP vollständig in einen beschreibbaren Ordner entpacken und **WaveBenchPro.exe** (GUI) oder **`WaveBenchPro.exe --mcp`** (MCP-Server über `stdio`) starten. Die .NET-Laufzeit ist enthalten; zum Start wird kein SDK benötigt. Die Builds sind derzeit nicht signiert.

**Plattform:** Windows 11 x64 mit funktionierendem WASAPI-Audiogerät. Speicher- und Platzbedarf hängen vom Material und den Effekten ab.

### Portable-Release-Profil vs. eigener Build (wichtig für Nutzer)

Das öffentliche Portable-ZIP auf GitHub wird bewusst mit **`-p:BetaProfile=true`** gebaut, um keine fremden LGPL-Codec-Binaries (`libsndfile`, `LAME`, `mpg123`) mitzuliefern und ungetestete ASIO-Treiberpfade auszuklammern:

- **Was im Portable-ZIP direkt funktioniert:**
  - Vollständiger **WAV**-Import, Schnitt, Effekte, Mehrspur-Sequenzer, `.wbproj`-Projekte speichern/öffnen/wiederherstellen und WAV-Mixdown-Export
  - **VST3-Effekte & VST3-Instrumente (VSTi)** (separat vom Nutzer installiert)
  - **WASAPI** Shared & Exclusive Wiedergabe, Aufnahme (Shared/Loopback) sowie der **MCP-Server** (`WaveBenchPro.exe --mcp`)
- **Was im Portable-ZIP deaktiviert ist:**
  - **Kein MP3-, FLAC-, OGG-Vorbis- oder Opus**-Import/-Export (nur WAV)
  - **Kein ASIO**-Support (nur WASAPI)
  - **Nicht durch Kopieren von DLLs nachrüstbar:** Da `#if BETA_PROFILE` diese Formate und ASIO bereits beim Kompilieren aus `WaveBenchPro.exe` entfernt, schaltet das nachträgliche Hineinkopieren von Codec-DLLs sie **nicht** frei.
- **So erhältst du MP3/FLAC/OGG/Opus & ASIO:**
  - Kompiliere das Projekt selbst aus dem Quellcode (siehe [engl. README: Build and test](README.md#build-and-test)). Dafür wird das zu [global.json](global.json) passende **Windows .NET 9 SDK** benötigt; `dotnet build -c Release` lädt die nativen Codec-Pakete (`org.sndfile.runtime.win-x64`, `NAudio.Lame`) automatisch über NuGet herunter und aktiviert ASIO.

## Funktionen

- **WaveBench MCP-Server (27 Tools):** Integrierter Model Context Protocol Server über `stdio` (JSON-RPC 2.0) inkl. Projekt-Öffnen, gezielter Spur-/Clip-Bearbeitung, Master-Effektkette (`set_master_effects`), Preset-/Effekt-Audition (`audition_instrument_presets`, `list_vst_effects`, `audition_effect`), Checkpoints/Undo, MIDI-Import/-Export, Audio-Analyse, Smart-Editor, Sample Factory, Skill-Loader und Qualitätsbewertung.
- **Master-Effektkette & Globaler Ketten-Bypass:** Native und VST3-Effekte auf dem Master-Bus (GUI, Wiedergabe, Mixdown, `.wbproj` und MCP) sowie vorübergehender Ketten-Bypass (`bypass_chain`), bei dem individuelle Slot-Bypass-Zustände erhalten bleiben.
- **Medienintegrität & Export-Absicherung:** Prüft alle Clip-Quelldateien vor dem Mixdown/Export und meldet fehlende oder unlesbare Dateien eindeutig mit Spur- und Clip-Bezug.
- **Flüssige Darstellung auch im Vollbild (16+ Spuren):** `RenderTargetBitmap`-Wellenform-Cache, entkoppeltes `SequencerPlayheadOverlay` ohne Neu-Rasterung der Spuren sowie hardware-/256-Frame-synchronisierte `StereoLevelMeter`.
- **Schnitt, Auswahl-Zoom & Benannte Marker:** Am Cursor teilen (EditView & Multitrack-Clips), Auf Auswahl kürzen, Letzte Auswahl wiederherstellen, Auf Auswahl zoomen, Vorheriger Zoom und projektgespeicherte Marker (`F2` / `Umschalt+F2`).
- **Sample Factory & Smarter Audioeditor:** Batch-Sample-Generierung mit JSON-Manifest und Bibliotheksfilter, Stille-/Transientenerkennung, Auto-Slicing, Crossfade-Loops, Normalisierung sowie signalbasierter BPM-/Tonart-/Spektrumanalyse mit Konfidenzwerten.
- **Externe Musik-Skills & Qualitätskontrolle:** Versionierte Markdown-Genre-Skills außerhalb der `.exe` (`skills/music/italo-disco.md`) und strukturierte Qualitätsbewertung.
- **VST3-Instrumente (VSTi) & Offline-Rendering:** Installierte VST3-Instrumente scannen, Pattern/Noten live vorhören und MIDI/Pattern offline als Audioclip oder Mehrspur-Track rendern.
- **Audioformate & Codecs:** WAV-Import/Export im Portable-Release (`BetaProfile`); eigene Builds aus dem Quellcode unterstützen zusätzlich MP3 (LAME), Ogg Vorbis, FLAC, Opus und `libsndfile` über NuGet.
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
- Clips vervielfältigen über das Viereck an der rechten Clip-Kante (mit gestrichelter `×N`-Vorschau) oder per Rechtsklick; lesbare Quell-/Spurnamen in der linken `Dateien`-Liste.
- Organizer-Tabs (`Dateien | Projekte | Effekte | Instrumente`) mit direktem Projekt-Doppelklick, VSTi-Klang-/Preset-Dropdown und Multi-Out-Bus-VST3-Unterstützung.
- Spur-Inserts, verschiebbare Auswahl-Schleifen und blockweiser WAV-Mixdown.
- Mehrspurprojekte speichern/öffnen: unveränderte Quellen bleiben Referenzen,
  bearbeitete und aufgenommene Quellen werden projektsicher als Assets abgelegt.
  Details: [Projektformat](docs/ProjectFormat.md).

![96-Takt Italo-Disco Mehrspurprojekt](docs/images/italo-multitrack.png)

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
- Es gelten die Standard-RIFF/WAV-Größenlimits (~4 GB); RF64 und WASAPI-Exclusive-Aufnahme werden nicht unterstützt.
- **Umfang des Portable-Releases (`-p:BetaProfile=true`):** Das öffentliche GitHub-ZIP unterstützt ausschließlich WAV und WASAPI (kein MP3/FLAC/OGG/Opus und kein ASIO; auch nicht durch nachträgliches Kopieren von DLLs aktivierbar). Für komprimierte Formate und ASIO ist ein eigener Build ohne `BetaProfile=true` nötig.
- Live-VST3-Plugin-Editoren und Echtzeit-Wiedergabe laufen im Programmprozess und können die Anwendung bei fehlerhaften Plugins aufhängen oder zum Absturz bringen; VST3-Scanning, Preset-/Effekt-Auditioning und das Offline-MCP-Instrumenten-Rendering laufen hingegen in absturzisolierten Worker-Prozessen. Nicht jedes VST3-Plugin ist kompatibel oder deterministisch.
- Der integrierte Peak-Clipper arbeitet frameweise ohne Lookahead-Limiter. `scan_samples` liest BPM-Hinweise aus Dateinamen; `analyze_audio` liefert eine signalbasierte BPM- und Tonart-Schätzung samt Konfidenzwert.
- Startzeit, RAM-Bedarf, akustische Latenz und dauerhaft störungsfreie Wiedergabe sind nicht pauschal zugesichert.

Build-Befehle stehen im [englischen README](README.md#build-and-test) und in der [Architektur](docs/Architecture.md#build-and-packaging). Windows und das zu [global.json](global.json) passende .NET-9-SDK sind nötig.

Probleme nachvollziehbar über [Issues](https://github.com/radioman82/WaveBenchPro/issues) melden; private Pfade/Audiodateien weglassen. Es gibt keine zugesagte Reaktionszeit.

Der eigene Projektcode steht unter der [MIT-Lizenz](LICENSE). Für enthaltene Drittanbieterkomponenten gelten ihre jeweiligen Lizenzbedingungen. Siehe [Lizenzstatus](docs/LicenseStatus.md) und [Drittanbieterhinweise](THIRD-PARTY-NOTICES.md).
