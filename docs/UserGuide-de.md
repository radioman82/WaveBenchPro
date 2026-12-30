# WaveBench Pro — Bedienungsanleitung

> **Hinweis:** WaveBench Pro ist ein Windows-x64-Audioeditor und Mehrspur-Sequenzer in der Beta-Phase. Prüfe Audiohardware, VST3-Plugins von Drittanbietern und exportierte Dateien auf deinem System, bevor du dich auf ein Projekt verlässt.

WaveBench Pro gliedert sich in zwei Hauptarbeitsbereiche — **EditView** für die Einzelspur-Audiobearbeitung und **MultitrackView** für das Arrangieren, Aufnehmen und Mischen — sowie eine optionale **KI- / MCP-Schnittstelle**.

---

## 1. Oberflächenübersicht & Transportleiste

![WaveBench Pro MultitrackView](images/mainmulti.png)

Am oberen Fensterrand befindet sich die gemeinsame Transport- und Werkzeugleiste:

- **Ansichtsumschalter:** `EditView` und `MultitrackView` wechseln zwischen Einzelspurbearbeitung und Mehrspur-Timeline.
- **Transportsteuerung:**
  - `|◀` Zum Anfang der Datei oder des Projekts springen.
  - `▶|` Zum Ende springen.
  - `■` Wiedergabe (oder Aufnahme) stoppen und zum Anfang zurückkehren.
  - `Ⅱ` Wiedergabe pausieren und die aktuelle Cursorposition behalten (`▶` setzt dort fort; eine Aufnahme lässt sich nicht pausieren).
  - `▶` Wiedergabe starten.
  - `●` Audio- oder MIDI-Aufnahme starten/stoppen (`Strg+R`).
  - `↻` Endlosschleife (Loop) ein-/ausschalten.
  - `♩` Metronom-Klick während der Mehrspurwiedergabe und -aufnahme ein-/ausschalten.
- **Verlauf & Zeit:** `↶ Undo` und `↷ Redo` gehen im aktiven Kontext schrittweise zurück bzw. vorwärts (Audioverlauf in EditView, Projektverlauf in MultitrackView). Die Zeitanzeige (`00:00:00.000`) zeigt die aktuelle Cursor- oder Wiedergabeposition.
- **Stereo-Pegelanzeige:** Zeigt den Ausgangspegel links/rechts in dBFS.
- **MIDI-Eingang:** Wählt das MIDI-Keyboard zum Spielen und Aufnehmen der aktiven VST3-Instrumentenspur.
- **Darstellung & Browser:** `☀` (Helle Oberfläche), `☾` (Dunkle Oberfläche) und `▣` (rechten VST-Browser ein-/ausblenden).

### Seitenleisten

- **Projekte:** Listet geöffnete oder zuletzt verwendete `.wbproj`-Projekte. `+` erstellt oder öffnet ein Projekt; `−` schließt bzw. entfernt das ausgewählte Projekt ohne Dateien auf der Festplatte zu löschen. `F2` oder Rechtsklick benennt ein Projekt um. Über `‹` lässt sich die Spalte einklappen und über den Reiter `▸ Projekte` wieder öffnen.
- **Dateien:**
  - In der **EditView** stehen hier alle geöffneten Audiodokumente. Ein Klick aktiviert die Datei und behält ihre Position in Dateiliste und Tabs bei. Über Mehrfachauswahl (`Strg`/`Umschalt`) und `→` lassen sich markierte Dateien als separate neue Audiospuren in die MultitrackView übernehmen.
  - In der **MultitrackView** stehen oben die Projektmedien. Unabhängige, nur in EditView geöffnete Dateien erscheinen darunter im standardmäßig eingeklappten Bereich **Weitere geöffnete Dateien (nicht im Projekt)**, sodass du sie bei Bedarf per Drag-and-drop auf Spuren ziehen oder per Doppelklick in der EditView öffnen kannst.
  - `+` öffnet Dateien (EditView) bzw. importiert Audiosamples als neue Spuren (MultitrackView). `−` schließt das Dokument (EditView) bzw. entfernt die Quelle aus dem Projekt (MultitrackView), ohne die Originaldatei auf der Festplatte zu löschen.
- **VST-Browser (rechts):** Durchsuchbarer Katalog gescannter VST3-Instrumente (`Instrumente`) und VST3-Effekte (`Effekte`). Einträge lassen sich per Drag-and-drop auf Spuren, auf die EditView-Wellenform oder auf `Master FX` ziehen.

---

## 2. EditView — Einzelspur-Audiobearbeitung

![WaveBench Pro EditView](images/editview.png)

![WaveBench Pro Effektkette](images/effects.png)

Nutze die **EditView**, um einzelne Audiodateien zu prüfen, zu schneiden, zu bereinigen und zu bearbeiten.

### Aufbau & Kontextleiste
- **Kontextzeile:** Zeigt an, ob eine eigenständige Datei (`Eigenständige Datei · <Dateiname>`) oder ein isolierter Clip aus einem Projekt (`Clip bearbeiten · <Projekt> · <Spur>`) bearbeitet wird.
- **Button `Effekte…` (oben rechts):** In der EditView dauerhaft sichtbar. Öffnet den zweispaltigen Effektketten-Editor mit eingebauten Effekten und gescannten VST3-Effekten.
- **Dokument-Tabs:** Zwischen geöffneten Dateien wechseln, weitere Dateien über `+` öffnen oder einen Tab mit `✕` (`Strg+W`) schließen.
- **Wellenform & Bildlaufleiste:** Klicken setzt den Cursor, Ziehen markiert einen Bereich, Rechtsklick öffnet schnelle Bearbeitungsbefehle; unten rechts liegen Zoom- und Scroll-Steuerung.

### Eingebaute & VST3-Effekte in der EditView
- **Schnelle Einzeleffekte:** Über das Menü **`Effekte`** (`Amplitude`, `Filter`, `Dynamik`) wendest du einen Effekt direkt auf die Auswahl an (oder auf die gesamte Datei, wenn nichts markiert ist).
- **Kombinierte Effektkette (`Effekte…` oder `Effekte → Effektkette (Native & VST3)…`):**
  1. Wähle links eingebaute oder VST3-Effekte und übernimm sie mit `→` (oder per Drag-and-drop) in die rechte Kette.
  2. Sortiere mit `↑` / `↓`, schalte einzelne Slots um, umgehe bei Bedarf die gesamte Kette mit `Kette umgehen` oder öffne über `Bearbeiten…` die Parameter-/Pluginoberfläche.
  3. `▶ Anhören` spielt eine temporäre Vorschau ab, `■ Stopp` beendet sie, `Übernehmen` rendert die komplette Kette als einen einzigen Undo-Schritt.

### Clip aus der MultitrackView bearbeiten
1. Doppelklicke einen Audioclip in der MultitrackView (oder wähle eine Projektdatei in der EditView).
2. Eine isolierte Arbeitskopie öffnet sich mit der Leiste **Zurück zu Mehrspur** / **Änderungen verwerfen**.
3. Führe deine Bearbeitungen aus und klicke **Zurück zu Mehrspur** (oder wechsle zur MultitrackView), um die Änderung direkt in diese Clip-Platzierung zu übernehmen. Originaldateien bleiben geschützt.

---

## 3. MultitrackView — Arrangieren, Aufnehmen & Mischen

Nutze die **MultitrackView**, um Audioclips zu arrangieren, VST3-Instrumente zu spielen und aufzunehmen sowie Spuren abzumischen.

### Projektkopf & Spursteuerung
- **Projektkopf:** Zeigt den Projektnamen, das **BPM**-Feld (`Enter` übernimmt das Tempo) und den Button **`Master FX`** (öffnet die Master-Effektkette; akzeptiert auch hineingezogene VST3-Effekte).
- **Globale Spur-Schalter:** `Spuren` `M` und `S` schalten alle Spuren gemeinsam stumm oder solo (als ein Projekt-Undo-Schritt).
- **Spur-Buttons (unten links):** `+ Spur` fügt eine leere Audiospur hinzu oder öffnet die Instrumentenauswahl; `− Spur` entfernt die ausgewählte Spur.
- **Spurkopf-Bedienelemente:** Jede Spur bietet Wiedergabe (`▶`), Entfernen (`×`), Stumm (`M`), Solo (`S`), Aufnahmebereitschaft (`R`), Quantisieren (`Q` — Linksklick richtet auf `1/16` aus, Rechtsklick wählt `1/4`, `1/8`, `1/16` oder `1/32` mit Undo-Unterstützung), Instrumentenwahl (bei Instrumentenspuren), `FX`-Button (Spur-Effektkette) sowie Lautstärke- und Panorama-Regler.

### Clips arrangieren, Plugin-Sequencer & aufnehmen
- **Audio platzieren:** Ziehe Audiodateien aus der Spalte `Dateien` auf eine vorhandene Spur oder in den freien Bereich darunter, um eine neue Spur anzulegen.
- **Clip-Bearbeitung:** Ziehe Clips am Taktraster entlang, wähle mehrere Clips mit `Strg` zum gemeinsamen Verschieben/Kopieren/Einfügen, teile am Cursor oder wiederhole Muster über das Clip-Kontextmenü.
- **Plugin-Sequencer (Host-Transport):** Für VST3-Drum-Machines, Grooveboxen oder Arpeggiatoren mit eigenem Sequencer gibt es im Instrumentendialog die Option **Plugin-Sequencer (Host-Transport, ohne MIDI-Noten)**. Sie nimmt nahtlose 2-Pass-Loops auf; wenn ein Plugin einen `Tempo`/`BPM`-Parameter anbietet, synchronisiert WaveBench Pro das Tempo automatisch (inkl. Übernahme in leere Mehrspurprojekte).
- **Live-MIDI- & Audioaufnahme:** Schalte eine Spur scharf (`R`) oder wähle eine Instrumentenspur und dein Keyboard unter `MIDI-Eingang`. Drücke `●` (`Strg+R`), um aufzunehmen; die Wellenform wächst live auf der Timeline mit, und Audio, MIDI-Noten sowie Plugin-Zustand werden im Projekt gespeichert.

---

## 4. SampleFactory (Experimentell)

> **Experimentelle Funktion:** SampleFactory ist experimentell. Preset-Zuordnung, Rollen-Klassifikation und Mix-Profile basieren auf Heuristiken; die Ausgabequalität hängt stark vom jeweiligen Drittanbieter-VST3-Plugin ab.

![WaveBench Pro SampleFactory](images/samplefactory-overview.png)

Öffne **Werkzeuge → Sample Factory…**, um gescannte VST3-Presets in stilbezogene Sample-Pools zu überführen:

- **Stil-Bibliotheken:** Wähle eine Stilvorlage (z. B. *Schlager (80er)*, *Italo-Disco*, *Eurodance (90er)*, *Techno* oder eigene Stile), höre Vorschläge vor, lade über **Alternative wählen…** bei Bedarf eine externe `.vstpreset`-Datei, wähle die Oktave/Lage pro Slot (`C1–C4`) und baue nur fehlende Samples in deinen konfigurierten `SamplePool`.
- **Key-Map & Multi-Kit-Drums:** Extrahiert chromatische 73-Tasten-Snapshots (`C1–C7`) aus Multi-Sound-VST3-Plugins in eindeutige `kit_YYYYMMDD_HHmmss`-Ordner, lässt Rollen (`kick`, `snare`, `clap`, `hihat_closed`, `hihat_open`, `crash`, …) prüfen und speichert separate stilgeformte Kits samt `kits_index.json`.
- **On-Demand-MIDI-Rendering & Mastering:** Über MCP rendert `render_midi_track` durchgehende Synth-Spuren mit den `mix_profile`-Standardwerten; `render_mixdown` unterstützt K-gewichtetes LUFS-Mastering mit weichem Limiter.
- **Details:** Siehe [SampleFactory.md](SampleFactory.md).

---

## 5. KI- / MCP-Anbindung (optional)

WaveBench Pro arbeitet vollständig eigenständig ohne KI. Wenn ein KI-Assistent Projekte prüfen oder aufbauen soll, steht der direkt in `WaveBenchPro.exe --mcp` integrierte **MCP-Server** bereit (ausschließlich lokales `stdio`, kein Netzwerkport).

1. Öffne **Werkzeuge → KI / MCP-Server** und wähle deinen Client (**Hermes**, **Codex**, **Antigravity**, **Claude Desktop** oder **Claude Code**), oder öffne **Erweiterte Einstellungen und Befehle…**, um den Startbefehl manuell zu kopieren.
2. `WaveBenchPro.exe --mcp` startet **standardmäßig headless**; `--show-ui` öffnet ein neues sichtbares Studio-Fenster für diese MCP-Sitzung. Eine Verbindung zu einem **bereits geöffneten** WaveBench-Pro-Fenster wird **nicht** unterstützt.
3. Optionale Stilvorlagen und Musik-Regeln liegen unter `skills/music/`. Das integrierte Werkzeug `critique_audio` (**Audio-Critic**) führt standardmäßig reine C#-DSP-Prüfungen (Stage 1) aus und unterstützt optional einen lokalen Stage-2-CLAP-Worker (`scripts/Setup-AudioCritic.ps1`).
4. Details zur Einrichtung stehen in [AI_SETUP-de.md](AI_SETUP-de.md), die vollständige Liste der 42 Werkzeuge in [McpTools.md](McpTools.md).

---

## 6. Vollständige Menüreferenz

### Datei
- **Audiodokument → Neue Audiodatei** (`Strg+N`): Erstellt ein neues leeres Stereo-Audiodokument in der EditView.
- **Audiodokument → Audiodatei öffnen…** (`Strg+O`): Öffnet Audiodateien in der EditView oder importiert sie in der MultitrackView ins Projekt.
- **Audiodokument → Zuletzt verwendet**: Zeigt zuletzt geöffnete Audiodateien und Projekte zum schnellen Wiederöffnen.
- **Speichern und Exportieren → Audiodokument speichern** (`Strg+S`, nur EditView): Speichert Änderungen an der aktiven Audiodatei.
- **Speichern und Exportieren → Audiodokument speichern unter…** (`Strg+Umschalt+S`, nur EditView): Speichert das aktive Audiodokument unter einem neuen Namen oder Pfad.
- **Speichern und Exportieren → Audiodokument exportieren…** (`Strg+E`, nur EditView): Exportiert das aktive Audiodokument in ein Ausgabeformat.
- **Stapelkonvertierung…**: Konvertiert mehrere Audiodateien nacheinander.
- **Schließen** (`Strg+W`): Schließt das aktive Audiodokument.
- **Beenden**: Beendet WaveBench Pro.

### Bearbeiten
- **Rückgängig**: Macht die letzte Audiobearbeitung (EditView) bzw. Projektaktion (MultitrackView) rückgängig.
- **Wiederholen**: Stellt den zuletzt rückgängig gemachten Schritt wieder her.
- **Ausschneiden** (`Strg+X`): Schneidet die Audioauswahl oder markierte Clips in die Zwischenablage aus.
- **Kopieren** (`Strg+C`): Kopiert die Audioauswahl oder markierte Clips in die Zwischenablage.
- **Einfügen** (`Strg+V`): Fügt Audio aus der Zwischenablage am Cursor (EditView) bzw. Clips an Abspielposition/ausgewählter Spur (MultitrackView) ein.
- **Löschen** (`Entf`): Entfernt die aktuelle Audioauswahl (EditView) oder markierte Clips/Spur (MultitrackView).
- **Stille einfügen…**: Fügt an der Cursorposition in der EditView Stille mit wählbarer Dauer ein.
- **Auswahl durch Stille ersetzen**: Ersetzt den ausgewählten Bereich in der EditView durch Stille.
- **Neu aus Auswahl** (`Strg+Umschalt+N`): Erstellt ein neues Audiodokument aus der aktuellen EditView-Auswahl.
- **Am Cursor teilen**: Teilt Audio oder den ausgewählten Clip an der aktuellen Cursorposition.
- **Auf Auswahl kürzen**: Kürzt das aktive EditView-Dokument auf die aktuelle Auswahl.
- **Auswahl präzise setzen…**: Öffnet einen Dialog zur genauen Eingabe von Start und Ende der EditView-Auswahl.
- **Letzte Auswahl wiederherstellen**: Stellt die zuletzt verwendete EditView-Audioauswahl wieder her.
- **Alles auswählen** (`Strg+A`): Wählt die gesamte Wellenform (EditView), alle Clips (MultitrackView) oder alle Einträge in einer fokussierten Dateiliste aus.

### Projekt
- **Projekt neu/öffnen → Neues Mehrspurprojekt…**: Erstellt ein neues leeres Mehrspurprojekt.
- **Projekt neu/öffnen → Projekt öffnen…**: Öffnet eine vorhandene `.wbproj`-Projektdatei.
- **Projekt neu/öffnen → Projekt wiederherstellen…**: Stellt eine verfügbare Absturz-/Wiederherstellungssicherung wieder her.
- **Projekt speichern → Projekt speichern** (`Strg+S`, nur MultitrackView): Speichert die `.wbproj`-Datei mit Verweisen auf bestehende Audiodateien auf der Festplatte.
- **Projekt speichern → Projekt speichern unter…** (`Strg+Umschalt+S`, nur MultitrackView): Speichert das Projekt unter einem neuen Namen oder Speicherort.
- **Projekt speichern → Projekt portabel speichern…**: Speichert das Projekt und kopiert alle benötigten Audiodateien in den Medienordner des Projekts für Backups oder die Weitergabe.
- **Projekt-Metadaten…** (nur MultitrackView): Zeigt und bearbeitet Projekt-Metadaten (Titel, Künstler, Notizen usw.).
- **Mixdown anhören** (nur MultitrackView): Rendert den Gesamtmix vorübergehend und spielt ihn ab.
- **Mixdown exportieren…** (nur MultitrackView): Rendert und exportiert den Mehrspurmix als WAV, MP3, FLAC, OGG oder Opus.

### Ansicht
- **Projektspalte**: Blendet die linke Projektliste ein oder aus.
- **Dateispalte**: Blendet die linke Dateiliste ein oder aus.
- **Zoom, Marker und Anzeige → Horizontal vergrößern**: Vergrößert die Wellenform oder Timeline horizontal.
- **Zoom, Marker und Anzeige → Horizontal verkleinern**: Verkleinert die horizontale Darstellung.
- **Zoom, Marker und Anzeige → Vertikal vergrößern**: Vergrößert die vertikale Wellenform- oder Spurhöhe.
- **Zoom, Marker und Anzeige → Vertikal verkleinern**: Verkleinert die vertikale Darstellung.
- **Zoom, Marker und Anzeige → Auf Auswahl zoomen**: Passt den horizontalen Ausschnitt auf die aktuelle Audioauswahl an.
- **Zoom, Marker und Anzeige → Vorherigen Zoom wiederherstellen**: Stellt den vorherigen Zoombereich wieder her.
- **Zoom, Marker und Anzeige → Gesamte Datei oder Timeline anzeigen**: Zeigt die gesamte Audiodatei oder Projekttimeline an.
- **Zoom, Marker und Anzeige → Marker → Marker setzen…**: Setzt einen Marker an der aktuellen Cursorposition.
- **Zoom, Marker und Anzeige → Marker → Nächster Marker** (`F2`): Springt zum nächsten Marker.
- **Zoom, Marker und Anzeige → Marker → Vorheriger Marker** (`Umschalt+F2`): Springt zum vorherigen Marker.
- **Zoom, Marker und Anzeige → Marker → Marker am Cursor entfernen**: Entfernt den Marker an der Cursorposition.
- **Zoom, Marker und Anzeige → Marker → Alle Marker löschen**: Entfernt alle Marker des aktiven Dokuments.
- **Zoom, Marker und Anzeige → Spektrogramm** (nur EditView): Schaltet die Frequenz-Spektrogramm-Ansicht um.
- **Zoom, Marker und Anzeige → Stereo-Pegelanzeige** (`Strg+M`): Blendet die Stereo-Pegelanzeige in der oberen Leiste ein oder aus.
- **Helle Oberfläche**: Wechselt zum hellen Farbschema.
- **Dunkle Oberfläche**: Wechselt zum dunklen Farbschema.
- **Sprache / Language → Deutsch / English**: Schaltet Menüs, Tooltips, Dialoge und Spurbeschriftungen im laufenden Betrieb zwischen Deutsch und Englisch um und speichert die Auswahl.

### Effekte

In der **EditView** werden folgende Einträge angezeigt:
- **Effektkette (Native & VST3)…**: Öffnet den kombinierten Effektketten-Editor für eingebaute und VST3-Effekte.
- **Amplitude → Verstärken…**: Ändert Lautstärke/Pegel der Auswahl.
- **Amplitude → Normalisieren…**: Skaliert die Auswahl auf einen gewählten Spitzenpegel.
- **Amplitude → Einblenden**: Blendet den Anfang der Auswahl ein.
- **Amplitude → Ausblenden**: Blendet das Ende der Auswahl aus.
- **Amplitude → Polarität umkehren**: Kehrt Phase/Polarität der Auswahl um.
- **Amplitude → Audio rückwärts**: Spielt die Auswahl rückwärts ab.
- **Amplitude → DC-Offset entfernen**: Entfernt den Gleichspannungsanteil der Auswahl.
- **Filter → Hochpass…**: Dämpft Frequenzen unterhalb einer Grenzfrequenz.
- **Filter → Tiefpass…**: Dämpft Frequenzen oberhalb einer Grenzfrequenz.
- **Filter → Equalizer…**: Passt Frequenzbereiche der Auswahl an.
- **Dynamik → Kompressor…**: Verringert den Lautstärkeunterschied zwischen lauten und leisen Signalanteilen.
- **Dynamik → Peak-Clipper…**: Begrenzt kurze Spitzenpegel.

In der **MultitrackView** wechselt das Menü auf Mehrspur-Befehle:
- **Spur-Effektkette…**: Öffnet die Effektkette für die aktuell ausgewählte Spur.
- **Projekt-Master-Effekte…**: Öffnet die Master-Effektkette.
- **Ausgewählten Clip in EditView bearbeiten…**: Öffnet den ausgewählten Clip in der EditView für Wellenform-Effekte.

### Werkzeuge
- **Audioanalyse…** (nur EditView): Analysiert Spitzenpegel, RMS und Signaleigenschaften des aktiven Audios.
- **Samples automatisch erkennen…** (nur EditView): Erkennt Samplegrenzen anhand des gewählten Takt-/Temporasters.
- **Samplebibliothek…**: Verwaltet konfigurierte Sampleordner und die Bibliotheksindizierung.
- **Sample Factory…**: Öffnet die eingebauten Werkzeuge zur Sample-Erzeugung.
- **VST-Verwaltung → VST3-Effektbrowser anzeigen**: Blendet den rechten VST-Browser ein oder aus und fokussiert beim Öffnen das Suchfeld.
- **VST-Verwaltung → VST3-Effekte neu scannen**: Sucht installierte VST3-Effekt-Plugins erneut.
- **VST-Verwaltung → VST3-Instrumente neu scannen**: Sucht installierte VST3-Instrument-Plugins erneut.
- **Audio-Hardware…**: Konfiguriert **WASAPI** (Shared/Exclusive) und **ASIO** (Geräte/Treiber, Abtastrate, Kanal-/Frame-Puffer, ASIO-Control-Panel und Eingangs-Monitoring).
- **MIDI-Eingänge aktualisieren**: Liest verbundene MIDI-Eingabegeräte erneut ein.
- **Einstellungen…**: Konfiguriert Standardordner (Projekte, Samplequellen, Wave-Dateien), VST3-Plugin-Scans, das Ausblenden ungenutzter Projektdateien, die optionale experimentelle Mehrspur-Blockwiedergabe samt Puffergröße (`4`, `8` oder `16` Blöcke) sowie die UI-Sprache (`Deutsch` / `English`).
- **KI / MCP-Server → Für Hermes / Codex / Antigravity / Claude Desktop / Claude Code einrichten**: Richtet die MCP-Anbindung für den gewählten KI-Client ein.
- **KI / MCP-Server → Erweiterte Einstellungen und Befehle…**: Öffnet den Dialog für erweiterte MCP-Einstellungen.

### Hilfe
- **Bedienübersicht**: Zeigt eine kompakte Übersicht zu Ansichten, Speichern, Transport und Tastenkürzeln.
- **Info zu WaveBench Pro**: Öffnet den „Über & Diagnose“-Dialog mit Version, Commit/Build, .NET-Runtime, aktiven Audio-Backends, `crash.log`-Pfad und GitHub-Issues-Link.

---

## 7. Tastenkürzel

| Tastenkürzel | Aktion |
|---|---|
| `Leertaste` | Wiedergabe starten / pausieren |
| `Strg+N` | Neues Audiodokument |
| `Strg+O` | Audiodatei öffnen (EditView) bzw. ins Projekt importieren (MultitrackView) |
| `Strg+S` | Aktives Dokument speichern (EditView) bzw. Projekt speichern (MultitrackView) |
| `Strg+Umschalt+S` | Aktives Dokument bzw. Projekt speichern unter |
| `Strg+E` | Aktives Dokument exportieren (EditView) bzw. Mixdown als WAV exportieren (MultitrackView) |
| `Strg+W` | Aktives Audiodokument schließen |
| `Strg+R` | Aufnahme starten / stoppen |
| `Strg+Z` / `Strg+Y` | Rückgängig / Wiederholen |
| `Strg+X` / `Strg+C` / `Strg+V` | Ausschneiden / Kopieren / Einfügen |
| `Entf` | Auswahl bzw. markierte Clips oder Spur löschen |
| `Strg+Umschalt+N` | Neu aus Auswahl |
| `Strg+A` | Alles auswählen (fokussierte Liste, Wellenform oder Mehrspur-Clips) |
| `F2` / `Umschalt+F2` | Nächster / vorheriger Marker (Wellenform) · Eintrag umbenennen (bei Fokus auf Projekte oder Dateien) |
