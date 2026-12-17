# Menüstruktur WaveBench Pro

Stand: 16.12.2026 · Betreiberfreigabe erteilt, Phase B lokal umgesetzt

Die dauerhaften EditView-/MultitrackView-Schalter bleiben bestehen. Die frühere
Ansicht mit sieben Hauptmenüs wurde nach Aufgabenbereichen geordnet. Das frühere
„Audio“-Menü entfällt, weil Aufnahme im Transport liegt und Analyse, Hardware und
MIDI jeweils unter Werkzeuge zu finden sind.

## Eingebaute Struktur

### Datei

- Audiodokument: neue Datei, öffnen, zuletzt verwendet.
- Speichern und Exportieren: Audiodokument speichern, speichern unter,
  exportieren.
- Stapelkonvertierung, schließen, beenden.

### Bearbeiten

- Rückgängig/Wiederholen.
- Ausschneiden/Kopieren/Einfügen/Löschen.
- Stille einfügen oder Auswahl durch Stille ersetzen.
- Neu aus Auswahl, am Cursor teilen, auf Auswahl kürzen.
- Auswahl präzise setzen, letzte Auswahl wiederherstellen, alles auswählen.

### Projekt

- Projekt neu/öffnen/wiederherstellen.
- Projekt speichern, speichern unter, portabel speichern.
- Metadaten, Master-Effektkette, Mixdown anhören/exportieren.

### Ansicht

- Projekt-/Dateispalte.
- Horizontaler/vertikaler Zoom, Auswahlzoom, vorheriger Zoom, gesamte Datei oder
  Timeline anzeigen.
- Marker setzen/navigieren/löschen.
- Spektrogramm, Stereo-Pegelanzeige, helles/dunkles Theme.

### Effekte

- Amplitude, Filter und Dynamik.
- Rauschminderung bleibt als nicht verfügbar gekennzeichnet und deaktiviert.

### Werkzeuge

- Audioanalyse, Sample-Erkennung, Samplebibliothek, Sample Factory.
- VST3-Browser und Scanner.
- Audio-Hardware, MIDI-Eingänge, Einstellungen.
- Experimentelle Blockwiedergabe und Puffer.
- KI-/MCP-Server.

### Hilfe

- Bedienübersicht und Info.

## Verfügbarkeit

Dokument- und Projekt-Speichern sowie Strg+S/Strg+Umschalt+S passen sich der
aktiven Ansicht an. Projektspezifische Aktionen sind in EditView deaktiviert.
EditView-Audioeffekte, Analyse und Auswahlaktionen sind ohne aktives Dokument bzw.
passende Auswahl deaktiviert. Der gemeinsame Zoom bedient beide Ansichten; die
EditView-spezifischen Zoomaktionen sind im Mehrspurmodus deaktiviert.

Die Einträge sind direkt an die bestehenden Handler gebunden. Es wurden keine
neuen Bearbeitungsfunktionen oder alternativen Audio-/Pluginpfade geschaffen.
