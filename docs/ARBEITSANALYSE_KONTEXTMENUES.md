# Bestandsaufnahme: Kontextmenüs

Stand: 16.12.2026 · Phase A

## Menüs und Auslöser

- Zwei statische Kontextmenüs in MainWindow.xaml: Wellenform und Projektliste. Das Wellenformmenü öffnet sich durch WaveformView.OnMouseRightButtonDown und enthält Neu aus Auswahl, Teilen/Kürzen, Auswahl wiederherstellen, Zoom/Marker und Clipboard/Löschen/Stille. Datei-Neu/Öffnen wurde daraus entfernt.
- Dynamisches Spurkopfmenü in SequencerView.cs: Audiodatei einfügen, VST-Instrument, Aufnahme vorbereiten, leere Spur, Einfügen, Trennen, EditView bearbeiten. Unpassende Audioaktionen werden bei Instrumentenspuren deaktiviert.
- Dynamisches Clip-/Zeitleistenmenü: Bereich entfernen, Umbenennen, Clipfarbe, Kopieren, Muster wiederholen, Ausschneiden, Clip entfernen (Original behalten), nichtdestruktiv trimmen, Crossfade, Tempo anpassen/folgen/zurücksetzen, Instrument bearbeiten, Loop setzen, vervielfältigen, Clipgain/Fades.
- Zeitleiste bietet Loop auf 2/4/8 Takte oder gesamtes Projekt sowie Loop aufheben.
- MainWindow.ReducedLayout.cs baut Menüs an Plus-Aktionen: Projekt neu/öffnen und Spur leer/Instrument/Audio/Recording.
- Dateiliste und Browser haben Maus-/Drag-Pfade; nicht alle Listenbereiche bieten ein gemeinsames Kontextmenü.

| Ziel | Funktion | Prüffrage |
|---|---|---|
| EditView-Wellenform | Auswahl bearbeiten, teilen/kürzen, Marker, Zoom, Clipboard | Dateiaktionen im lokalen Menü nötig? Auswahl leer/mehrfach? |
| Timeline | Cursor-/Loopbereich und Einfügen | Marker/Loop klar von Clipaktionen abgegrenzt? |
| Spurkopf | Import, Instrument, Aufnahme, leere Spur, Einfügen, Trennen, EditView | richtige Aktionen je Spurtyp? |
| Clip/Gruppe | Editieren, Trim, Tempo, Crossfade, Wiederholen, Löschen, Gain/Fades | Gruppe und Einzelclip mit korrektem Undo? |
| Dateiliste | Auswahl, Doppelklick, Ziehen, Plus/Minus | schließen, aus Projekt entfernen und Originaldatei unterscheiden? |
| VST-Browser | Suche, Kategorien, Doppelklick, Drag | Zielspur und Scanstatus klar? |
| Effektkette | Auswahl und Drag zwischen Katalog/Kette, Übernehmen/Abbrechen | Übernehmen als Commit; kein redundantes Schließen? |

## Abnahmetests

Rechtsklick auf Clip/Gruppe, leere Spurfläche, Spurkopf und Ruler; Einzel-/Mehrfachauswahl; Playback; Audio- und Instrumentenspur als Ziel; deaktivierte Aktion; Undo stellt Medien, Clips und Positionen wieder her; Klickziel und Menüinhalt stimmen überein.

Befund/Umsetzung: Auswahlaktionen im Wellenformmenü werden anhand des aktiven Dokuments und einer vorhandenen Auswahl aktiviert. Die Projektliste behält ihr Rename-Menü. Track-/Clip-/Timeline-Menüs bleiben dynamisch und objektbezogen.
