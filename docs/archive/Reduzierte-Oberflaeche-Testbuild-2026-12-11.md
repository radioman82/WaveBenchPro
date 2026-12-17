# Reduzierte Oberfläche – lokaler Testbuild, 11.12.2026

Status: **LOCAL_ONLY / VERIFIED_LOCAL**, keine öffentliche Release-Freigabe.
Umsetzung der bereitgestellten Layoutskizze und des Entwicklungsauftrags:
helle gemeinsame Transportleiste, parallele Projekt-/Dateilisten mit Plus/Minus,
zentraler Arbeitsbereich und vollständig ausblendbarer rechter VST-Browser.
Bestehende Instrumentstabilitäts- und Mehrfachauswahlkorrekturen bleiben enthalten.

## Prüfumfang

| Punkt | Lokaler Nachweis | Noch interaktiv abzunehmen |
|---|---|---|
| A01 | Tatsächliche MainWindow-WPF-Darstellung beider Ansichten; identische Position der Ansichtsschalter; gemeinsame Transportzeile, Menü statt redundanter Verwaltungsleiste | Bediengefühl und Transport im Gerätebetrieb |
| A02 | Bestehende Projekt-/Medienpfade wiederverwendet; Spurlöschung mit Abbruch und Undo direkt über Produktionsmethode geprüft; Kontextworkflowtests für Medienentfernung/Originalschutz | Native Datei- und Bestätigungsdialoge mit Maus/Tastatur |
| A03 | Menühandler kontextabhängig an vorhandene Audio-/Projektspeicher- und Exportpfade gebunden; Speicher-/Projektregressionstests | Interaktiver Speichern-unter-/Exportdurchgang |
| A04 | Produktionsmethoden: Instrumentwechsel Abbruch/Bestätigung/Undo, Audiotarget ablehnen, Effekt an Spur/Master anhängen; Suchfilter; DnD-Routing und Ablehnungsanzeige implementiert; EditView nutzt vorhandene Effektanwendung | Reales Ziehen mit Maus und native Pluginoberflächen |
| A05 | Rechter Browser und Splitter werden vollständig nullbreit; Fläche wächst; Breite/Sichtbarkeit gespeichert; Zoom, Scrollposition, Cursor und Auswahl erhalten; EditView auch am Dateiende ohne Streckung geprüft | Breitenziehen mit Maus |
| A06 | Vorhandene horizontale/vertikale Zoommethoden und Tests erhalten; Multitrack-Pixelskala bleibt gleich; EditView passt sichtbare Frames an zusätzliche Pixel an | Alle Maus-/Tastaturgesten und Mehrmonitorbetrieb |
| A07 | Gesamte xUnit-Suite; Projekt speichern/wiederöffnen; kein automatischer Audio-/Pluginstart durch Layout/Katalog; Transportflags bleiben bei Browserwechsel unverändert; installierte EXEs separat per MCP geprüft | Tatsächliche Wiedergabe, Live-MIDI, Audioaufnahme/Live-Wellenform, echte Geräte/Pluginkombinationen |
| A08 | MainWindow-Renderprüfung bei 1400×800 und 1180×720 sowie 144-DPI-Rasterisierung; deutsche/englische Handbücher aktualisiert | Physischer Windows-DPI-Wechsel, verschiedene Monitore und vollständige GUI-Abnahme |

Die WPF-Prüfung lief ohne Übernahme des Benutzerdesktops auf einem separaten, unsichtbaren
Desktop. 144-DPI-Rasterisierung ersetzt keinen tatsächlichen Windows-DPI-Wechsel.
Der Transporttest prüft hier Zustandsbewahrung, nicht eine laufende Hardwareaufnahme.
Die Renderprojekte verwenden synthetische Audiodaten und Katalogmetadaten ohne Pluginstart.

## Nachweise und Auslieferung

- Automatisierte Gesamtsuite: `.tooling/reduced-ui-20261211/test-results/reduced-ui-final.trx`.
- Direkte MainWindow-Prüfung: `.tooling/reduced-ui-20261211/reduced-production.log`.
- WPF-Bilder: `multitrack-1400.png`, `multitrack-1180.png`, `multitrack-150percent.png`,
  `editview-1400.png`, `editview-browser-hidden.png` im gleichen internen Prüfverzeichnis.
- Installations-Smoke und Hashes: `installed-smoke.json` und `copied-build.json` dort;
  `BUILD.json` direkt neben der fertigen Test-EXE.
- Ziel: `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe` samt Begleitdateien.
  Projekte bleiben im Unterordner `Projekte` unverändert erhalten.

Kein Commit/Push, kein Tag und kein öffentliches Release durch diesen Auftrag.
Die Binärdateien enthalten die bisherigen lokalen Änderungen zusammen mit diesem Layout.
Interne Basisversion bleibt 0.6.2; Datum, Featureumfang und SHA-256 im lokalen Manifest
unterscheiden diesen Testbuild vom älteren öffentlichen Paket.
