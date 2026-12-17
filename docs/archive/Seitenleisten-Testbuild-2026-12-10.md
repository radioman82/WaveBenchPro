# Getrennte Seitenleisten für Edit View und Multitrack View

Status: VERIFIED_LOCAL / LOCAL_ONLY, keine öffentliche Freigabe.

Die bestehende Oberfläche verwendet jetzt links die zuletzt freigegebene
ansichtsbezogene Anordnung. Die beiden Umschaltbuttons bleiben an ihrer
bisherigen oberen Position; Menü, Transport, Wellenform und Spuren bleiben erhalten.

## Bedienung

- **Edit View:** geöffnete Audiodateien; Öffnen, Schließen, Neu; Kontext der
  aktuellen Datei und „Effekte bearbeiten…“. Dieser Button bietet die vorhandenen
  Standardeffekte und den VST3-Effektkatalog an. Schließen entfernt keine Clips.
- **Multitrack View:** aktuelles Projekt mit aufklappbarer Projektverwaltung;
  nur die Audioquellen des aktuellen Projekts unter „Projektmedien“;
  Audio importieren und Aus Projekt entfernen; ausgewählte Spur, Instrument
  hinzufügen und Spureffekte. Die doppelten Import-/VSTi-Buttons über den Spuren
  entfallen, da diese Aktionen jetzt in der linken Leiste liegen.
- **Projektmenü:** Projekt öffnen, neues Projekt, aktuelles Projekt schließen
  und die in der Sitzung geöffneten Projekte. Kein automatischer Ordnerscan.
- **VST3-Katalog:** über das Menü Effekte erreichbar. Vorhandene Effekt- und
  Instrumentenlisten, Pluginaufrufe und Instrumententfernung bleiben verfügbar.
  Scan-Befehle bleiben im Hauptmenü. Die vier ständigen Organizer-Tabs entfallen.
- Doppelklick auf ein Projektmedium öffnet den bestehenden geschützten
  Clipbearbeitungspfad mit Übernehmen/Verwerfen.

„Aus Projekt entfernen“ entfernt alle Platzierungen der ausgewählten Quelle
in einem rückgängig machbaren Projektschritt. Es schließt keine unabhängigen
Edit-View-Dateien und löscht keine Originaldatei. Beim Schließen eines Projekts
bleiben unabhängige geöffnete Dateien erhalten.

## Prüfung

- 94 gezielte Release-Tests bestanden, 0 fehlgeschlagen: Kontext-/Importabläufe,
  Projektverwaltung, Lebenszyklus des Instrumenteneditors, Erstklick-Aktivierung,
  MIDI-/Zustands-Interop und Live-Aufnahme.
- Neuer Test für vollständiges Entfernen mehrerer Platzierungen einer Quelle
  mit einem Undo-/Redo-Schritt und Erhalt der Quelle. Ungültige unabhängige
  Quellen verändern Projekt und History nicht.
- Tatsächliches Hauptfenster mit produktiven Ressourcen und drei Projektmedien
  plus unabhängiger Gesang-Datei geprüft. Ansichtswechsel, sichtbare Leisten,
  Dateikontext, aktive Spur, Projektmenü, Medienfilterung, Entfernen, Undo/Redo,
  Projekt schließen und anschließendes Datei-Schließen bestanden.
- SHA-256 der synthetischen Test-WAV blieb beim Entfernen unverändert; die
  unabhängige Datei blieb nach Projekt schließen erhalten. Keine native Plugin-
  oder Audioinstanz wurde durch die Seitenleistenaktionen gestartet.
- WPF-Layout aus dem echten Produktionscode bei 1280×820 und 1000×720 gerendert
  und visuell geprüft. Beschriftungen, Leisten, Aktionsbuttons und Arbeitsfläche
  sind sichtbar. Das ersetzt keine reale Windows-DPI-/Mausbedienabnahme.
- Regression am tatsächlichen Hauptfenster: drei Dreiergruppen bis neun VSTi,
  danach Undo/Redo, ohne Plugin-Laden oder Audiostart bestanden.

Die Prüfungen liefen ohne Übernahme von Fokus, Maus oder Tastatur auf einem
nicht angezeigten Testdesktop. Reale Bedienung, tatsächliche Windows-Skalierung
und Audiohardware-Abnahme stehen aus.

## Test-EXE

`C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe`

Passende `WaveBench.Mcp.exe` im gleichen Ordner; Version 0.6.2 als lokaler
Entwicklungsbuild. Der vorige Testbuild wird ersetzt, keine zusätzliche
Desktop-Testkopie. Projekte und Audiodaten des Betreibers werden nicht ersetzt.
Binärdateien werden vor und nach dem Kopieren per SHA-256 verglichen und
anschließend headless über MCP-Initialisierung und `tools/list` gestartet.
Quellstand und Hashes stehen in `BUILD.json`.

Lokale Belege: `.tooling/sidebar-redesign-20261210`, insbesondere
`test-results/sidebar-tests.trx`, `sidebar-production.log`, `batch-production.log`,
`editview-1280.png`, `multitrack-1280.png`, `multitrack-1000.png`,
`copied-build.json` und `installed-smoke.json`.
