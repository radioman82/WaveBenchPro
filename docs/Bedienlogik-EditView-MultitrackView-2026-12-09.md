# Bedienlogik EditView und MultitrackView

Entwicklungsstand vom 09.12.2026 auf `codex/context-edit-multitrack-2026-12-09`.
Kein öffentliches Release und keine Freigabe als stabile Version. Praktische Windows-GUI- und Audio-/MIDI-Hardwareabnahme stehen aus.

Nachfolgender, separater Auftrag: [VSTi-Liveaufnahme und Knackser](Live-VSTi-Aufnahme-2026-12-09.md).
Dieser setzt die hier noch ausgeklammerten Live-Audiothemen fort.

## Bestand und Umsetzung

Vor Änderungen geprüft: `Open_Click`, Strg+O, Explorer- und Dateilisten-Drops,
`SequencerView` einschließlich Spurkopf- und Clipmenüs, `OpenOrEditTrackInstrument`,
`ClipEditSession`, `ProjectWorkspace`, Projektspeicherung und gemeinsame History.

| Anforderung | Ergebnis |
|---|---|
| UI-01 | EditView öffnet Audio wie bisher direkt. MultitrackView importiert die Mehrfachauswahl unmittelbar ins Projekt. Auf einer Audiospur werden Dateien in Auswahlreihenfolge hintereinander platziert; auf freier Fläche erhält jede Datei eine eigene Spur an derselben Startposition. |
| UI-02 | „VSTi hinzufügen…“ und das Kontextmenü öffnen die vorhandenen Instrumente als direkte Auswahl. Anschließend wird eine Instrumentenspur angelegt oder eine leere Audiospur verwendet. Kein Rendern und kein EditView-Wechsel sind dafür erforderlich. MIDI-Eingang und Aufnahmetaste nutzen den bestehenden Live-Pfad. Audio auf anderen Spuren bleibt erhalten. |
| UI-03 | Freie Fläche und konkrete Spurköpfe/-bahnen bieten Audioimport, Instrument, Aufnahmespur, leere Spur und Einfügen. Unpassende Audioaktionen auf Instrumentenspuren sind deaktiviert. „Aufnahmespur vorbereiten“ wählt das Aufnahmeziel; die Aufnahme startet erst mit ●. |
| UI-04 | Menü, Strg+O und Explorer verwenden dieselbe Dateitypentscheidung. `.wbproj` öffnet ein Projekt, Audio folgt der aktiven Ansicht. Projektdateien werden einzeln geöffnet; eine gemischte Auswahl wird ohne Teilimport abgewiesen. Vor dem ersten Einfügen in eine leere, ungespeicherte Sitzung kann die Projekterstellung abgebrochen werden. |
| UI-05 | Explorer-Mehrfachauswahl und Dateilisten-Drops verwenden dieselbe Importtransaktion. Zeitleiste und Spurkopf berücksichtigen das Ziel. Zeitleiste/Dateilisten-Ziehen zeigen eine Zielspur und Einfügelinie im Beat-Raster. |
| UI-06 | Bestehende P001-Arbeitskopie, Konfliktschutz und Apply/Discard bleiben erhalten. Bei Rückkehr werden zusätzlich nach dem Ansichtswechsel Cursor, Zoom, Zeitbereich, horizontaler Ausschnitt, Spur-/Clipauswahl und vertikaler Ausschnitt wiederhergestellt. |
| UI-07 | Der bestehende VSTi-Spurknopf bzw. Doppelklick auf den Spurkopf öffnet ein zugeordnetes Instrument. Doppelklick auf einen Audioclip öffnet weiterhin dessen private Audiokopie. |
| UI-08 | Horizontale Seitenleistenkategorien und Projektverwaltung bleiben bestehen. „Clip entfernen (Originaldatei behalten)“ unterscheidet den Clip vom Entfernen einer Medienreferenz in der Seitenleiste. Die vorhandenen Öffnen-/Entfernen-Aktionen bleiben erhalten. Keine neue physische Dateilöschung. |

## Technische Entscheidungen

- `ContextOpenRequest` entscheidet gemeinsam über Audio und Projektdateien.
- `MainWindow.ContextActions` verbindet Dialoge und direkte Aktionen mit den bestehenden Produktionspfaden.
- `ProjectWorkspace.ExecuteProject` erhält `import_audio` und `assign_instrument`. Ein Mehrfachimport ist ein gemeinsamer Undo-/Redo-Schritt. Alle Dateien werden vor der Projektänderung geladen; bei Lesefehler/Abbruch werden nicht übernommene Dokumente freigegeben.
- Kopieren, Ausschneiden und Einfügen sind auch per Tastatur in Multitrack nutzbar. Die Einfügeaktion funktioniert ebenfalls auf freier Fläche.
- Presetänderungen ohne weitere Spuränderung werden nun ebenfalls von der gemeinsamen Projekt-History erkannt.
- Eine Audioaufnahme in Multitrack wird auf dem ausgewählten Audioziel an der vorherigen Cursorposition eingefügt und verändert kein zufällig im EditView geöffnetes Dokument.
- Audioengine, Projektformat, MCP-Protokoll und VST-Verarbeitung wurden nicht umgebaut. Live-Knackser und Live-Wellenform bleiben separate Aufgaben.

## Prüfungen und Abnahmegrenzen

Verifiziert: Release-Build und beide selbstenthaltenen win-x64-Pakete (Editor und
MCP-CLI), **479/479 Editor-Tests** und **19/19 MCP-Tests**. Zwei bestehende
Test-Analyzer-Warnungen bleiben; der Produktionsbuild ist ohne neue Warnungen.
Ergebnisdateien: `tests/WellenEditor.Tests/TestResults/Bedienlogik-Editor.trx` und
`tests/WaveBench.Mcp.Tests/TestResults/Bedienlogik-MCP.trx`.

Die tatsächlich gepackte `WaveBenchPro.exe` wurde mit `--mcp --headless` gestartet:
27 Werkzeuge verfügbar, `DHDL Demo.wav` zweimal als getrennte Spuren eingefügt,
portabel gespeichert und wieder geöffnet. Beide Clips vorhanden, SHA-256 der
Original-WAV unverändert. Dieses Paket-Smoke-Test verwendet die bestehende
MCP-Schnittstelle; er ersetzt keine Sichtprüfung der neuen GUI-Importaktionen.
Das Prüfprojekt liegt unter `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\Projekte\Bedienlogik-Abnahme-20261209.wbproj` samt Assets.

Die neuen `ContextWorkflowTests` prüfen Dateitypentscheidung, mehrdeutige Auswahl,
Batch-Undo/-Redo, konkrete Zielspuren, Reihenfolge und Abtastraten, ungültige Ziele,
Schutz bestehender Audioclips, Instrumente ohne Audioclip, Persistenz von Preset/MIDI,
Preset-Undo und tatsächliche WPF-Menüereignisse ohne sichtbares Fenster.
Die vorhandenen P001-/Clip-/Recovery-/Speicher- und MCP-Regressionstests werden mit ausgeführt.

Die folgenden Klickzahlen sind aus den vorherigen und neuen Codepfaden abgeleitete
Bedienfolgen. Sie sind **keine praktisch gemessenen Windows-GUI-Ergebnisse**.
Gezählt wird ein einfacher Klick als 1, ein Doppelklick als 2; ein Ziehen wird separat ausgewiesen.
Voraussetzung: aktives Projekt und bereits gescannter Instrumentenkatalog, ohne Ordnernavigation.

| Vorgang | Vorher | Jetzt |
|---|---|---|
| Einzelne WAV über Öffnen/Dateidialog ins Projekt | 3 Klicks (Öffnen, Datei, Bestätigen) + Ziehen aus Dateiliste | 3 Klicks (Audio einfügen, Datei, Bestätigen), ohne Ziehen und ohne Ansichtswechsel |
| VSTi über Seitenleiste hinzufügen | Mindestens Kategorie wählen + Instrument wählen + Ziehen; anschließend bisheriger Instrument-/Renderdialog. Keine belastbare Gesamtklickzahl ohne GUI-Abnahme. | 3 Klicks (VSTi hinzufügen, Instrument wählen, Hinzufügen); alternativ 2 Klicks auf Listeneintrag statt Auswahl/Bestätigung. Keine Ansicht wechseln oder vorher Audio rendern. |
| Clip öffnen und übernehmen/verwerfen | 2 Klicks zum Öffnen + 1 Rückkehraktion | 2 + 1; gleicher kurzer Weg, Rückkehrzustand nach Ansichtswechsel abgesichert |

Die praktische Vorher-/Nachher-Messung für A07 bleibt ausdrücklich offen. Der nachgewiesene
WAV-Vorteil ist der entfallende Ziehschritt; eine verringerte Zahl einfacher Klicks wird dafür nicht behauptet.

Noch durch den Betreiber praktisch abzunehmen:

1. A01/A02/A05: Dialoge, Mehrfachauswahl, tatsächliches Explorer-Ziehen, Zielmarkierung und Abbruch in Windows; Undo/Redo nach Import.
2. A03/UI-07: reales VSTi öffnen, Keyboard wählen, MIDI einspielen, aufnehmen und zusammen mit vorhandenen WAV-Spuren hören.
3. A04: zwei Instanzen derselben WAV; Clip bearbeiten, übernehmen/verwerfen, Cursor/Ausschnitt/Spur prüfen und Originaldatei vergleichen.
4. A06: bestehendes Projekt wechseln, speichern, wieder öffnen; fehlende Medien verknüpfen, Presets und MIDI sowie tatsächliche Audioaufnahme prüfen.
5. A07: Klickzahlen praktisch messen und Darstellung bei den verwendeten DPI-Einstellungen prüfen.

Es wurde keine Maus-, Tastatur-, Fokus- oder Desktopübernahme vorgenommen. Ein lokaler
Test-Build im vorgeschriebenen Desktop-Ordner ist keine Betreiberabnahme. `main`, Tags,
GitHub-Releases und `BUILD.json`-Freigabe sind nicht Teil dieses Entwicklungsauftrags.

## Nachtrag: Namenseingabe und sichtbarer Projekteintrag

Beim ersten VSTi-/Audio-Hinzufügen ohne aktives Projekt ersetzt der vorhandene
„Neues Projekt erstellen“-Dialog die bisherige bloße OK-/Abbrechen-Frage.
Der Projektname ist direkt editierbar, mit vorausgewähltem Vorschlag.
Nach „Erstellen“ wird eine echte `.wbproj` im Projektordner angelegt und über die
bestehende Projektverwaltung registriert. Die horizontale Kategorie „Projekte“
wird angezeigt, der neue Eintrag ist ausgewählt. Anschließend wird das gewählte
VSTi in Multitrack hinzugefügt. Ein EditView-Wechsel ist dafür nicht nötig.

„Neu“ und die implizite Projekterstellung benutzen denselben Ablauf. Bei Abbruch
entstehen weder ein neues Projekt noch eine Instrumentenspur. Bereits geöffnete
Audiodateien bleiben bei der impliziten Erstellung verfügbar, insbesondere für
das anschließende Einfügen aus der Dateiliste. Bestehende Namen erhalten wie bisher
einen freien Dateinamen mit Suffix; vorhandene Dateien werden nicht überschrieben.
Ein Schreibfehler/Abbruch vor dem Speichern des neuen Projekts erhält das bisherige
Projekt samt Pfad und Undo-History.

Prüfung: 503 Editor-Tests und 19 MCP-Tests bestanden. Neue Regressionen prüfen den
benannten, sofort vorhandenen Projektpfad, anschließenden Audioimport und Wiederöffnen,
Abbruch/Schreibfehler und gleichzeitig angelegte Dateien. GUI-Bedienung wurde nicht
übernommen; Dialog und Registrierung wurden über die Produktionspfade geprüft.
