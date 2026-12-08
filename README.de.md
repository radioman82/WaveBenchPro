<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro logo" width="128" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Audioeditor und Mehrspur-Studio für Windows – für präzisen Schnitt, VST3-Mixing und KI-gestützte Musikproduktion.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="docs/UserGuide.md"><img src="https://img.shields.io/badge/audio-sample--accurate-15a4c7" alt="Sample-accurate audio editing" /></a>
  <a href="docs/UserGuide.md"><img src="https://img.shields.io/badge/plugins-VST3-744bc2" alt="VST3 plugins" /></a>
  <a href="docs/McpTools.md"><img src="https://img.shields.io/badge/AI-MCP-109c85" alt="MCP integration" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-51718c" alt="MIT license" /></a>
</p>

<p align="center"><a href="README.md">English</a> · <a href="docs/UserGuide.md">Bedienungsanleitung</a> · <a href="docs/MCP-Anbindung.md">KI verbinden</a> · <a href="docs/McpTools.md">MCP-Tools</a> · <a href="docs/Architecture.md">Architektur</a> · <a href="https://github.com/radioman82/WaveBenchPro/releases">Downloads</a></p>

## Neuer Quellstand: Clip-Bedienung (noch nicht veröffentlicht)

EditView teilt Audio am Cursor in getrennte Dokumente und bleibt dabei in EditView.
Ein geöffnetes Mehrspurprojekt bleibt unverändert. Dokumente lassen sich bewusst
aus dem Organizer nach Mehrspur ziehen. Dort gibt es Hand-Ziehen (frei; Alt für Beat-Raster),
ein Clip-Kontextmenü für Namen, Farben, Kopieren/Ausschneiden/Einfügen,
Duplizieren, Löschen, Teilen und bestätigte Tempoanpassung. Markierte Bereiche
lassen sich auf der aktiven Spur mit Entf entfernen; die Lücke bleibt erhalten.
Stopp behält die Cursorposition, und die Transportgruppe endet mit dem Loop-Schalter.

Details, Tests und Einschränkungen: [Clip-Bedienung](docs/ClipWorkflow.md).
**Aktuelle Restarbeiten und vollständiger Abnahmeplan:**
[To-do- und Testliste](docs/TODO-und-Testabnahme.md) – einschließlich Menülesbarkeit,
Bearbeitungskontext, A01–A19, T01–T04, TS01–TS03 und Hardware-/Release-Grenzen.
Projektformat 4 speichert die neuen Clipdaten und liest bestehende Formate 2/3.
Doppelklick auf einen Mehrspurclip öffnet eine isolierte EditView-Bearbeitung
mit Übernehmen/Verwerfen. Entf löscht den ausgewählten Clip; Rückgängig und
Wiederholen arbeiten in Mehrspur auf dem Projekt. Visuelle/hörbare Abnahme bleibt offen.
Diese Änderungen gehören zum Entwicklungszweig; das bisherige Release-ZIP
wird dadurch nicht ersetzt. Ältere Screenshots zeigen teilweise die bisherige Bedienung.

## Vision: Eine lernende Audioumgebung mit lokaler KI

**WaveBench Pro ist eine eigenständige Windows-Umgebung für Audiobearbeitung, Klanggestaltung, Samplebibliotheken und mehrspurige Musikproduktion.** Langfristig soll eine lokale KI zum kreativen Partner werden: Sie analysiert Audiomaterial, plant und erledigt Bearbeitungsschritte, nutzt Instrumente und Effekte, erstellt vollständige Arrangements und verbessert ihre Arbeit anhand von Rückmeldungen.

**Minimalismus in der Bedienung. Maximalismus bei der Audioqualität.**

Zuverlässige Grundfunktionen sind das Fundament, aber nicht das Endziel. Aufnehmen, schneiden, trimmen, zeitlich anpassen, mischen, speichern und exportieren sollen selbstverständlich und übersichtlich funktionieren. Die besondere Entwicklungsrichtung ist die **tiefe KI-Integration mit voller Kontrolle durch den Anwender, editierbaren Projekten und einem wachsenden lokalen Wissensspeicher**.

### Entwicklungs-Roadmap

| Phase | Schwerpunkt | Ziel |
| --- | --- | --- |
| **1. Solide Audiobasis** | Zuverlässige Wellenform- und Mehrspurbearbeitung; nahtloser Austausch zwischen EditView und MultitrackView; Aufnahme, nichtdestruktive Bearbeitung, Undo/Redo, Time-Stretching, Effekte, Wiederherstellung und Praxistests | Ein verlässlicher Editor für alltägliche Audioaufgaben |
| **2. Durch KI steuerbare Arbeitsumgebung** | Einheitliche Schnittstellen für Schnitt, Analyse, Spuren, Plugins und Projektfunktionen; nachvollziehbare und rückgängig zu machende KI-Aktionen | Lokale KI-Agenten können praktische Audioaufgaben sicher direkt in WaveBench Pro ausführen |
| **3. Lokales Musikwissen und Lernen** | Rhythmik, Harmonik, Instrumentierung, Arrangements und Produktionstechniken analysieren; Samples und Stilwissen organisieren; erfolgreiche Abläufe und ausdrückliche Korrekturen speichern | Ein Assistent, der Erfahrungen wiederverwendet, statt bei null zu beginnen |
| **4. KI-gestützte Mehrspurproduktion** | Kompositionen planen, MIDI- und Audiospuren erzeugen und arrangieren, installierte VST-Instrumente und Samples auswählen, mischen, bewerten und verbessern | Vollständig editierbare Songs mit vielen Einzelspuren in Zusammenarbeit mit der KI |
| **Langfristige Forschung** | Optionales Anpassen oder Nachtrainieren von Modellen mit rechtmäßig nutzbarem Material und vom Anwender freigegebenen Beispielen | Eine leistungsfähigere, personalisierte lokale Musikproduktions-KI |

### Was „Lernen“ konkret bedeutet

Der erste sinnvolle Schritt ist ein **dauerhafter lokaler Wissens- und Erfahrungsspeicher**, nicht das automatische Verändern von Modellgewichten nach jedem Arbeitsschritt. Mit Zustimmung des Anwenders soll WaveBench Pro festhalten können, welche Aufgabe gestellt wurde, welche Werkzeuge und Einstellungen verwendet wurden, welches Ergebnis entstand und ob es angenommen, korrigiert oder verworfen wurde. Bei späteren Projekten kann die KI passende Erfahrungen wieder abrufen.

Bei musikalischen Stilen geht es darum, **allgemeine musikalische Merkmale** wie Groove, Harmonik, Instrumentierung, Arrangement, Phrasierung und Produktionsästhetik aus rechtmäßig nutzbarem Referenzmaterial zu erkennen und für **neue, eigenständige Werke** zu verwenden. Ziel ist nicht das Kopieren einer bestimmten Aufnahme oder der unverwechselbaren Stimme eines Künstlers.

Lokale Datenhoheit, transparente KI-Aktionen, Undo/Redo, der Schutz von Originalaufnahmen und die Kontrolle darüber, was gespeichert oder wieder entfernt wird, sind grundlegende Entwicklungsprinzipien.

**Entwicklungsstand:** Diese Roadmap beschreibt Ziele, nicht ausschließlich bereits verfügbare Funktionen. Die vorhandene MCP-Anbindung, bearbeitbare Stildefinitionen, VST3/VSTi-Integration, Audioanalyse und Mehrspurprojekte bilden den Ausgangspunkt. Weitergehendes Lernen, autonome Musikproduktion und erweiterte Bearbeitungsabläufe bleiben Entwicklungsziele, die vor einer Freigabe getestet werden müssen.

---

## Download: Was ist dabei und was brauche ich noch?

Lade das **Windows-x64-ZIP** aus dem [aktuellen Release](https://github.com/radioman82/WaveBenchPro/releases/latest) und entpacke es vollständig. Starte anschließend `WaveBenchPro.exe` im entpackten Ordner. Eine separate .NET-Installation ist nicht nötig.

**Im ZIP enthalten:**

- WaveBench Pro mit Audioeditor, Mehrspur-Sequenzer, integrierten Audioeffekten und lokalem MCP-Server.
- Beispiele für Musik-Stile und Produktionsanweisungen im Ordner `skills/music`. Du kannst sie lesen, bearbeiten und eigene `.md`-Dateien ergänzen.
- Dokumentation, Lizenzhinweise und eine kleine Stille-Datei für das Beispielprojekt.

**Das bringst du bei Bedarf selbst mit:**

- **Instrumente und Effekte:** Eigene installierte VST3-Instrumente und VST3-Effekte; Plugins anderer Hersteller sind nicht enthalten. Die integrierten Effekte von WaveBench sind bereits dabei.
- **Samples und Aufnahmen:** Eigene WAV-Dateien, Loops oder Aufnahmen. Eine fertige Sample- oder Songbibliothek ist nicht enthalten. Die Loop-Analyse unterstützt dich beim Erstellen eigener Samples; überprüfe die Ergebnisse nach Gehör und schneide bei Bedarf nach.
- **KI-Anbindung:** Ein KI-Programm, das lokale MCP-Server unterstützt, und gegebenenfalls dessen eigener Modellzugang. WaveBench bringt kein KI-Modell und kein Anbieter-Abo mit. Die [Anleitung zur KI-Verbindung](docs/MCP-Anbindung.md) erklärt Einrichtung und eigene Stilvorlagen.

**Formatgrenze des öffentlichen ZIPs:** WAV wird unterstützt. MP3, FLAC, OGG, Opus und ASIO sind in diesem Paket deaktiviert. Für VST3-Plugins gelten die Systemvoraussetzungen und Lizenzen der jeweiligen Hersteller.

---

## Die wichtigsten Funktionen im Überblick

<table>
<tbody>
<tr>
<td width="50%" valign="top">
<img src="docs/images/editor.png" alt="Wellenform-Editor" width="100%" />
<p><strong>Präziser Audioschnitt.</strong> Audio in der Wellenform auswählen, schneiden, teilen und bearbeiten.</p>
</td>
<td width="50%" valign="top">
<img src="docs/images/multitrack.png" alt="Mehrspuransicht" width="100%" />
<p><strong>Mehrspur-Arrangement.</strong> Audioclips und Instrumente auf einzelnen Spuren arrangieren und abmischen.</p>
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/images/sample_ident.png" alt="Audioanalyse" width="100%" />
<p><strong>Audio analysieren.</strong> Audioeigenschaften sowie geschätztes Tempo und Tonart als Ausgangspunkt für die Samplegenerierung prüfen.</p>
</td>
<td width="50%" valign="top">
<img src="docs/images/sample_download.png" alt="Wellenform mit Auswahl" width="100%" />
<p><strong>Samples erstellen.</strong> Abschnitte aus längeren Aufnahmen auswählen und bearbeiten. Loop-Analyse und WAV-Export unterstützen dabei; Schnitte nach Gehör prüfen und anpassen.</p>
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/images/fx-rack.png" alt="Effekt-Rack" width="100%" />
<p><strong>Effekte und Mixing.</strong> Spuren und Master mit integrierten Werkzeugen und eigenen VST3-Effekten bearbeiten.</p>
</td>
<td width="50%" valign="top">
<img src="docs/images/vsti-organizer.png" alt="VST3-Instrumente" width="100%" />
<p><strong>Deine Instrumente.</strong> Installierte VST3-Instrumente samt Plugin-Oberfläche in Projekten verwenden.</p>
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/images/spectrogram.png" alt="Spektrogramm" width="100%" />
<p><strong>Spektralansicht.</strong> Audio neben der Wellenform auch im Spektrogramm untersuchen.</p>
</td>
<td width="50%" valign="top">
<img src="docs/images/italo-multitrack.png" alt="Mehrspur-Musikprojekt" width="100%" />
<p><strong>Musikproduktion mit KI.</strong> Über die MCP-Verbindung mit einem KI-Assistenten an editierbaren Mehrspurprojekten arbeiten.</p>
</td>
</tr>
</tbody>
</table>

---

## Was ist WaveBench Pro — und für wen ist es gedacht?

Viele moderne DAWs sind mit hunderten Menüs, winzigen Reglern und gigabytegroßen Zusatzpaketen überladen. **WaveBench Pro** geht bewusst den anderen Weg: Es ist ein **schmal gehaltener, auf das Wesentliche konzentrierter Audioeditor mit Mehrspur-Sequenzer** für Windows in einer ruhigen, dunklen Studio-Oberfläche.

**Ziel und Absicht:** Alles bereitstellen, was man im Alltag für saubere Audiobearbeitung, mehrspuriges Arrangieren, VST3-Mixing und moderne KI-Musikproduktion wirklich braucht — direkt, übersichtlich und ohne Ballast.

**Für wen ist WaveBench Pro gemacht?**
- **Podcaster, Creator & Sounddesigner**, die Audiodateien schnell öffnen, samplegenau schneiden, teilen, kürzen, normalisieren, mit Fades oder VST3-Effekten veredeln und sauber exportieren möchten.
- **Musiker & Hobby-Produzenten**, die WAV-Loops arrangieren, Audio aufnehmen, ihre installierten **VST3-Instrumente (VSTi)** und **VST3-Effekte** einbinden und Spuren über eine klare Effekt- und Master-Kette abmischen wollen.
- **Nutzer mit KI-Assistent (Antigravity, Claude, Codex u. a.)**, die komplette Songs direkt in einem echten Mehrspurprojekt entstehen lassen möchten — auf Basis **eigener VST3-Plugins, eigener WAV-Samples und editierbarer Stildefinitionen**.

---

## Ganze Songs mit KI & Stildefinitionen erstellen (VSTi & Samples)

WaveBench Pro lässt sich über **Optionen → KI / MCP-Server** mit einem Klick an deinen KI-Assistenten anbinden. Statt unzählige Spuren manuell zusammenzuklicken, beschreibst du einfach deine musikalische Idee:

> *„Produziere mir einen treibenden 80er-Italo-Disco-Song mit 120 BPM mit meinen Arturia-VSTi-Synths, setze eine saubere Master-Effektkette und erstelle den Mixdown.“*  
> *„Baue aus meinem WAV-Sample-Ordner einen 126-BPM-House-Track, stimme die Pegel ab und prüfe auf Clipping.“*

**So entsteht Schritt für Schritt dein fertiger Song:**
1. **Stildefinition als Leitplanke:** WaveBench Pro bringt anpassbare **Stil-Skills** mit (`skills/music/` — z. B. *Italo-Disco*, *Synthwave*, *House*, *Techno*, *Pop*, *Schlager/Discofox*, *Hip-Hop* sowie Guides für Arrangement und Drum-Design). Dadurch kennt die KI das passende Tempo, die Harmonik, den Groove und die richtige Mix-Balance.
2. **Deine VSTi-Instrumente oder deine WAV-Samples:** Die KI scannt auf Wunsch deinen lokalen Sample-Ordner und deine installierten VST3-Instrumente/Effekte, hört Presets automatisch vor, rendert MIDI-Basslines, Pads und Leads über deine VSTis oder arrangiert deine WAV-Loops taktsynchron im Sequenzer.
3. **Volle Kontrolle im Editor:** Jede KI-Produktion landet als ganz normales, editierbares **`.wbproj`-Mehrspurprojekt** mit einzelnen Spuren, Clips, Spur-Effekten und Master-Effekten. Du kannst das Projekt sofort in WaveBench Pro öffnen, anhören, einzelne Spuren stummschalten, Sounds tauschen, Clips schneiden und jederzeit neu exportieren.

*(Alle technischen Details und die Übersicht der 27 MCP-Tools stehen in der [MCP-Tool-Referenz](docs/McpTools.md).)*

---

## Was WaveBench Pro im Alltag bietet

- **Schneller, präziser Audioschnitt:** Ausschneiden, Kopieren, Einfügen, Löschen, **Am Cursor teilen** (in der Wellenform-Ansicht und direkt am Multitrack-Clip), **Auf Auswahl kürzen**, **Neue Datei aus Auswahl** sowie **Letzte Auswahl wiederherstellen** (unabhängig vom Audio-Undo).
- **Klare Orientierung:** Auf Auswahl zoomen, über den **Zoom-Verlauf (*Vorheriger Zoom*)** zurückspringen, zwischen Wellenform und **Spektrogramm** umschalten und **benannte Marker** setzen (`F2` / `Umschalt+F2`), die direkt im Projekt gespeichert werden.
- **Eigene Studio-Effekte & deine VST3-Plugins:** Verstärken, Normalisieren, Ein-/Ausblenden, EQ, Hoch-/Tiefpass, Kompressor und Peak-Clipper — ergänzt durch deine installierten **VST3-Effekte** und **VST3-Instrumente (VSTi)** samt originaler Plugin-Oberfläche.
- **Übersichtliches Mehrspur-Mixing & Live-MIDI-Spuraufnahme:** WAVs oder VST3-Instrumente per Drag-and-drop auf Spuren ziehen, Clips über das Griff-Viereck vervielfältigen (`×N`-Vorschau), Lautstärke, Panorama, Mute, Solo, **Spur- und Master-Effektketten** einstellen und mit dem **globalen Ketten-Bypass** direkt A/B-vergleichen. Wähle dein MIDI-Keyboard direkt in der Transportleiste (`🎹`), spiele die aktive Instrumentenspur im hellblauen Studio-Design live zu vorhandenen WAV-Spuren über einen gemeinsamen Audio-Stream und nimm mit `●` direkt auf die Spur auf.

![Hellblaues Studio-Design & Live-MIDI-Spuraufnahme](docs/images/light-blue-midi-studio.png)
- **Sichere Projekte & saubere Exporte:** Transaktionales Speichern als `.wbproj` (als Referenz oder portabel mit `.assets`-Ordner), automatische Wiederherstellungs-Generationen und eine Medienprüfung vor dem Export, die fehlende Dateien sofort meldet.
- **Ruhige, flüssige Darstellung auch im Vollbild:** Hardware-synchronisierte horizontale Stereo-Pegelanzeige und ruckelfreier Abspielcursor selbst bei komplexen 16-Spur-Projekten im Vollbild.
- **Beatgenaues Sample-Schneiden & Batch-WAV-Export (Unterstützung):** Als zusätzliches Hilfswerkzeug beim Aufbau eigener Samples kann WaveBench Pro eine einzelne Aufnahme oder einen ganzen Song auf Tempo (BPM), Downbeat und Takt-Raster (`1 / 2 / 4 / 8 / 16` Takte) analysieren, alle Abschnitte als Marker (`L1`, `L2`, …) markieren und in einem Schritt **viele einzelne WAV-Dateien** in einen Zielordner exportieren — inklusive manueller BPM-/Downbeat-Korrektur und Validierungsstatus. *Wichtig: Diese Funktion versteht sich bewusst als Unterstützung und erster Schritt bei der Sample-Erzeugung, nicht als vollautomatischer Ersatz für das eigene Gehör und den Feinschliff.*

---

## Download und Start

Lade **`WaveBenchPro-0.5.1-win-x64.zip`** unter [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases/latest) herunter. Das Windows-x64-Paket enthält das Programm, Musik-Stildefinitionen, Dokumentation und Lizenzhinweise; eine separate .NET-Installation ist nicht nötig.

1. Das gesamte ZIP in einen beschreibbaren Ordner entpacken und die enthaltenen Dateien und Ordner zusammenlassen.
2. **`WaveBenchPro.exe`** für die Studio-Oberfläche starten — oder **`WaveBenchPro.exe --mcp`** für die KI-Kopplung.

Das öffentliche Paket unterstützt WAV. MP3, FLAC, OGG, Opus und ASIO sind in diesem Paket deaktiviert; Details stehen direkt darunter.

### Portable-Release vs. eigener Build aus dem Quellcode

Das öffentliche Portable-ZIP auf GitHub wird bewusst mit **`-p:BetaProfile=true`** gebaut, um keine fremden LGPL-Codec-Binaries mitzuliefern und nur verifizierte Audiopfade zu aktivieren:
- **Im Portable-ZIP enthalten:** Vollständiger **WAV**-Import/-Export, Schnitt, Effekte, Mehrspur-Sequenzer, `.wbproj`-Projekte, **VST3-Effekte & VSTi-Instrumente**, **WASAPI**-Wiedergabe/Aufnahme sowie der **MCP-Server**.
- **Im Portable-ZIP deaktiviert:** MP3, FLAC, OGG Vorbis, Opus und ASIO (lassen sich nicht durch nachträgliches Kopieren von DLLs freischalten).
- **MP3, FLAC, OGG, Opus & ASIO aktivieren:** Projekt einfach selbst ohne `BetaProfile=true` aus dem Quellcode kompilieren (siehe [Build and Test](README.md#build-and-test)) — NuGet lädt die Codec-Pakete automatisch herunter.

---

## Bekannte Grenzen

- **Experimentelle vorbereitete Mehrspur-Wiedergabe:** Unter *Optionen → Mehrspur: neue Wiedergabe (experimentell)* werden belegte Spuren bei Clip- oder Effektänderungen in temporäre WAV-Dateien vorgerendert (bei großen Projekten dauert das länger und braucht zusätzlichen Speicherplatz; die Standard-Engine bleibt als Rückfall wählbar).
- **Audio-Limits & Hardware:** Es gelten die Standard-RIFF/WAV-Größenlimits (~4 GB); RF64 und WASAPI-Exclusive-Aufnahme werden nicht unterstützt. Eine vollständige Langzeit-Abnahme über alle Audio-Interfaces steht noch aus; Startzeit, RAM-Bedarf, Latenz und durchgehend störungsfreie Wiedergabe sind daher nicht pauschal zugesichert.
- **VST3-Stabilität:** Live-VST3-Plugin-Editoren und Echtzeit-Wiedergabe laufen im Programmprozess und können die Anwendung bei fehlerhaften Plugins aufhängen oder zum Absturz bringen; VST3-Scanning, Preset-/Effekt-Auditioning und das Offline-MCP-Instrumenten-Rendering laufen hingegen in absturzisolierten Worker-Prozessen. Nicht jedes VST3-Plugin ist deterministisch.
- **Integrierter Clipper & Analyse:** Der eingebaute Peak-Clipper arbeitet frameweise ohne Lookahead-Limiter. `scan_samples` liest BPM-Hinweise aus Dateinamen; `analyze_audio` schätzt BPM und Tonart signalbasiert samt Konfidenzwert.

---

## Support & Lizenz

Reproduzierbare Probleme bitte über [GitHub Issues](https://github.com/radioman82/WaveBenchPro/issues) melden (mit Version, Windows-/Audiogerät, Schritten und möglichst einem synthetischen Beispiel; private Pfade/Aufnahmen weglassen).

Der eigene Projektcode steht unter der [MIT-Lizenz](LICENSE). Für Drittanbieterkomponenten gelten deren jeweilige Lizenzen; Details unter [Lizenzstatus](docs/LicenseStatus.md) und [Drittanbieterhinweise](THIRD-PARTY-NOTICES.md).

### P0-01 development update · 2026-12-07

Independent EditView copies, clip source-window trim, explicit crossfades, protected VSTi audio versions and shared GUI/MCP clip operations are available on the development branch. [Verified scope and remaining tests](docs/P001-Ergebnis.md). Internal test build; no new public release.
