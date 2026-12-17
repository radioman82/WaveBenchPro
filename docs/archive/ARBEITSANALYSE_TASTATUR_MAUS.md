# Bestandsaufnahme: Tastatur und Maus

Stand: 16.12.2026 · Phase A

## Tastatur laut MainWindow_PreviewKeyDown

| Eingabe | Aktion |
|---|---|
| Strg+N / Strg+Umschalt+N | neue Audiodatei / Neu aus Auswahl |
| Strg+O / Strg+W / Strg+S | öffnen / schließen / speichern |
| Strg+R / Strg+M / Strg+E | Aufnahme / Pegelanzeige umschalten / Export |
| Leertaste / Tab | Wiedergabe starten (beide Tasten lösen denselben Handler aus) |
| F2 | Umbenennen oder Markeraktion, abhängig vom Fokus |
| Entf | kontextabhängiges Löschen |
| Strg+C/X/V/A, Strg+Z/Y | Clipboard, Auswahl und History |
| Pfeil links/rechts, Pos1/Ende | Cursornavigation |

Das Menü weist F2 und Umschalt+F2 zusätzlich dem nächsten/vorherigen Marker zu; global wird F2 auch für Umbenennen verwendet. Eingabefelder, Pluginfenster und Listenfokus sind auf Konflikte zu prüfen.

## Mauspfade

- Wellenform: Linksklick setzt Cursor/Auswahl, Rechtsklick öffnet das Wellenformmenü.
- Multitrack: Clips anklicken/gruppe auswählen/ziehen; Rechtsklick öffnet Clip- oder Zeitleistenmenü.
- Dateiliste: Doppelklick aktiviert/öffnet; Ziehen kann importieren.
- Instrumenten-/Effektbrowser: Doppelklick, Auswahl und Drag & Drop zu Multitrack/Spur/Kette.
- Spurkopf: Doppelklick öffnet Instrument bzw. Audiobearbeitung; Rechtsklick bietet Spuraktionen.

Zu prüfen sind identische Undo- und Quellenlogik für Tastatur, Kontextmenü und Knöpfe; gültige Drop-Ziele; Abbruch ohne Nebenwirkung; Fokuswechsel bei F2/Entf. Diese Matrix beschreibt Quellpfade, keine GUI-Abnahme. Keine Desktopbedienung wurde vorgenommen.
