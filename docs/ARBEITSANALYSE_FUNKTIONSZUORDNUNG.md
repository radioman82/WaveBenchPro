# Funktions-, Workflow-, Zustands- und Testmatrix

Stand: 16.12.2026 · Phase A

## Funktionsmatrix

| Bereich | Einstieg | Voraussetzungen/Zielzustand | Gegenoperation / Risiko |
|---|---|---|---|
| Datei öffnen | Datei-Menü, Strg+O, Dateiliste, Explorer | EditView öffnet; Multitrack importiert Audio, Projekt öffnet Projekt | Schließen; aktiver View kann Importziel ändern |
| Projekt | Datei-Menü, Projekt-Plus, Projektliste | anlegen/öffnen/speichern/wiederherstellen | Speichern unter/Schließen; Projektwechsel und Änderungsstatus |
| EditView | Menü, Kontext, Tastatur | Dokument und Auswahl/Cursor | Undo/Redo; Auswahl/Cursor beim Wechsel erhalten |
| Multitrack | Datei-Plus, Spurmenü, Drag, Clipboard | ausgewählte Spur oder freie Fläche als Ziel | Undo/Redo; Medium und Clip nicht verwechseln |
| Instrumente | Browser, Instrument-Plus, Spurmenü | Katalog geladen, gültige Zielspur | Entfernen/Undo; Editorlebensdauer/Audio getrennt prüfen |
| Effekte | Browser, Clip-/Track-/Master-FX | passender Slot/Kette | Entfernen/Undo; Monitoringpfad kann von Rendern abweichen |
| Transport | obere Leiste, Audio-Menü, Tastatur | Dokument/Projekt und Audiogerät | Pause behält Cursor, Stop springt zum Anfang |
| Anzeige | Ansicht, Analyse, Zoom, Theme | aktive View/Panel | Ansicht/Zoom zurück; doppelte Menüeinträge synchron |
| Analyse | Audio > Analyse | Dokument/Auswahl und Parameter | Ergebnis prüfen/übernehmen; Theme-Kontrast |
| Optionen | Hardware, MIDI, Bibliothek, MCP, Engine | jeweilige Integration | Änderung zurücksetzen; Reifegrad markieren |

## Workflowmatrix

| Ablauf | Übergänge, die abgesichert werden müssen |
|---|---|
| Projekt erstellen, benennen, speichern, Samples importieren und öffnen | Projektstatus, Zielspur, Medienreferenz, Undo |
| Clip bearbeiten und übernehmen/verwerfen | Arbeitskopie/Quelle, korrekter Clip, Cursor-/Zoom-Rückkehr |
| Instrument aufnehmen und abspielen | Tracktyp, MIDI-Eingang, Armstatus, Pluginfenster, Note-off |
| Effekt einfügen, übernehmen und live hören | Effektziel, Visual ownership, Monitoring und Commit/Abbruch |
| Medium/Spur entfernen und Undo | Referenzcount, Originalschutz, nicht verwendete Medien |
| Clips/Noten quantisieren bzw. Tempo ändern | Ob Clipposition, MIDI-Noten oder Sample-Stretch verändert wird; keine No-op |

## Zustandsmatrix

Aktive Ansicht (EditView/Multitrack); Dokument (keins/einzeln/mehrere/Arbeitskopie); Projekt (keins/sauber/geändert/recovery); Transport (bereit/play/pause/record/block playback); Auswahl (keine/Zeit/Clip/Gruppe/Datei/Projekt); Ziel (freie Timeline/Audiospur/Instrumentenspur/Spurkopf/Masterkette); Browser (zu/Instrumente/Effekte/leer/nicht gescannt); History (Undo/Redo für Dokument oder Projekt).

## Testmatrix für Folgeschritt

| Klasse | Fälle |
|---|---|
| Produktionspfad | Handler für gültige/ungültige Ziele, Undo/Redo, Abbruch |
| Zustandskombinationen | beide Views × Projekt offen/geschlossen × Transport bereit/laufend × Auswahl leer/vorhanden |
| End-to-End | sechs oben dokumentierte Workflows |
| Regression | VST/VSTi, MCP, Audioqualität/Formate, Projektformat, Recovery/Pluginzustand |
| GUI-Abnahme | Menüstatus, Fokus, DPI, Drag-Ziel, hell/dunkel, Lesbarkeit |
| Integrität | Audioquelle/Assets unverändert, Undo und erneutes Öffnen |

In Phase A wurden keine Tests ausgeführt; dies ist eine Abnahmematrix und keine Erfolgsmeldung.
