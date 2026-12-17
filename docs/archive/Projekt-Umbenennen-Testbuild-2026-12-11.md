# Projekte in der Liste umbenennen – lokaler Testbuild vom 11.12.2026

Status: LOCAL_ONLY / VERIFIED_LOCAL, keine öffentliche Release-Freigabe.

## Bedienung

Projekt in der linken Projektspalte auswählen und **F2** drücken oder per Rechtsklick
**Umbenennen…** wählen. Der gesamte Name wird direkt im Listeneintrag markiert.
**Enter** oder Verlassen des Eingabefelds übernimmt, **Escape** bricht ab.
Ungültige Namen und bereits vorhandene Zielnamen werden abgewiesen; der eingegebene
Name bleibt zur Korrektur markiert. `.wbproj` kann mit eingegeben werden.

Die Projektdatei wird im selben Verzeichnis umbenannt und der gespeicherte Projektname
angepasst. Quellen, relative Assetpfade, Projekt-ID, Spuren, Noten und Pluginzustände
bleiben erhalten. Assetordner werden bewusst weiterverwendet und nicht umbenannt.
Bei einem geöffneten Projekt werden Pfad, Titel, Projektliste und letzter Zugriff
aktualisiert. Andere Projekte werden dafür nicht geöffnet.

Umbenennen speichert keine ausstehenden Audio-/Projektbearbeitungen und leert deren
Undo-Historie nicht. Die Umbenennung der Datei selbst gehört nicht zur musikalischen
Undo-Historie. Aufnahme, laufende Projekt-I/O und geschützte Clipbearbeitung sperren
das Umbenennen. Doppelklick zum Projektöffnen bleibt außerhalb der Namenseingabe erhalten.

## Prüfung

- 573/573 Editor-xUnit-Tests bestanden. Neue Fälle: ungültige Namen/Pfade, bestehende
  Zieldatei, Abbruch, Groß-/Kleinschreibung, portables Projekt und Wiederöffnen,
  unveränderte Assets/Projekt-ID sowie ungespeicherte Änderungen mit Undo/Redo.
- Tatsächliches MainWindow auf privatem Desktop: markiertes Eingabefeld,
  Escape-Abbruch und Enter-Übernahme über WPF-Tastenereignisse; tatsächliche Datei,
  Listenauswahl und mittlerer Titel geprüft; Dirty-Zustand und Undo bleiben erhalten.
- Kein Zugriff auf Fokus, Maus oder Tastatur des Benutzerdesktops. Physische
  GUI-/Dateisystembedienung bleibt zur Abnahme offen.
- Lokal veröffentlichte Testpakete im bekannten Desktopordner ersetzt, SHA-256 und
  installierter Editor-/MCP-Start geprüft. Keine öffentliche Veröffentlichung.

Nachweise: `.tooling/project-rename-20261211/rename-production.log`,
`test-results/rename-final.trx`, `copied-build.json`, `installed-smoke.json`.
Binär-/Quellhashes stehen auch in `BUILD.json` neben der fertigen Test-EXE.
