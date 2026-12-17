# Acht Bedienungswünsche – lokaler Testbuild vom 11.12.2026

Status: VERIFIED_LOCAL / LOCAL_ONLY, keine öffentliche Release-Freigabe.

| Nr. | Betreiberwunsch | Umsetzung |
|---|---|---|
| 1 | Projektspalte im EditView hinterfragen | Im EditView automatisch ausgeblendet; bleibt im Mehrspurmodus verfügbar. |
| 2 | Projekte und Dateien zuklappen | Beide Spalten unabhängig mit ‹ im Kopf ausblendbar; unter Ansicht wieder einblenden. Die komplette freigegebene Breite fällt dem Arbeitsbereich zu. Sichtbarkeit bleibt gespeichert. |
| 3 | Instrumentenaufnahme einfach bearbeiten | Aufnahmeclip wählen und EditView oder Doppelklick verwenden. Eine sichtbare Datei/Tab, interne Schutzkopien unsichtbar. Rückwechsel zu MultitrackView übernimmt die Änderung direkt in dieselbe Platzierung. Kein Export und keine weitere Audiospur nötig. Auch nach Undo/Redo bleiben interne Altversionen aus der Liste herausgefiltert. |
| 4 | Effektketten mit zwei Listen | Verfügbare Effekte links mit Suche, Kette rechts. Gewählte Einträge über →, Doppelklick oder Ziehen hinzufügen. Rechts per Ziehen bzw. ↑/↓ ordnen, bearbeiten, umgehen und entfernen. Keine vorgewählte Standardwirkung. Unten Anhören, Übernehmen, Stopp, Schließen. |
| 5 | × im Spurkopf | Wieder vorhanden, derselbe geschützte Entfernungspfad wie Minus/Entf. |
| 6 | Spurverwaltung und Zoom unterscheiden | + Spur / − Spur links, kompakte gerahmte Zoomgruppen rechts mit ↔/↕, ⊖/⊕/↺. |
| 7 | Mehrere Samples kopieren, verschieben, einsetzen | Strg-Klick wählt mehrere Clips. Strg+C/X/V verarbeitet die Gruppe mit relativen Zeit-/Spurabständen. Eine ausgewählte Gruppe lässt sich gemeinsam horizontal ziehen. Spurwechsel per Ausschneiden/Einfügen auf die Zielspur. Kontextbefehl Auswahl als Taktmuster 4× wiederholen für wiederkehrende 4/4-Muster, z. B. Kick auf 1 und 4. Kleine Clips bevorzugen Verschieben statt eines übergroßen Größenänderungsgriffs. |
| 8 | Helle und dunkle Oberfläche | ☀ und ☾ oben im Fenster; Einstellung gespeichert. Hauptfenster, Wellenform, Sequencer, Bedienelemente und Effektketten folgen der Palette. Native Pluginoberflächen behalten ihr eigenes Aussehen. |

## Bearbeitungs- und Speicherverhalten

Die Clipbearbeitung nutzt den vorhandenen geschützten Produktionspfad. Übernommen wird
nur die gewählte Platzierung; andere Kopien desselben Samples und die ursprüngliche
Datei werden nicht still überschrieben. Instrumentenzuordnung, Pluginzustand und MIDI
bleiben an der Spur. Übernehmen/Rückwechsel ist ein rückgängig machbarer Projektschritt.
Verwerfen bleibt ausdrücklich möglich. Projektänderungen müssen weiterhin gespeichert
werden. Ein manuelles Neu-Rendern des Instruments bleibt eine eigene, bisher abgesicherte Aktion.

Im Effektfenster wird eine Kette zunächst zusammengestellt. Anhören aktiviert sie als
Vorschau, Stopp stellt die zuletzt übernommene Kette wieder her. Übernehmen speichert
den Entwurf im Projekt. Beim Schließen mit Änderungen wird Übernehmen/Verwerfen/Abbrechen
angeboten. Das Bearbeiten einzelner VST-Effekte samt Live-Vorschau bleibt verfügbar.

## Nachweise und Grenzen

- 586 Editor-xUnit-Tests bestanden. Sieben neue Fälle für relative Musterkopien,
  gemeinsames Verschieben, ungültige Einfügeziele ohne Teilmutation, Taktwiederholung,
  Auswahl/Entfernen und den Effektketten-Entwurf.
- Tatsächliches MainWindow auf privatem Desktop: Instrumentenaudio halbiert, nur eine
  sichtbare Bearbeitungsdatei, Rückwechsel ersetzt denselben Clip auf derselben Spur.
  Originalbytes, MIDI und Pluginzustand bleiben erhalten; Undo/Redo und portables
  Speichern/Wiederöffnen geprüft. Keine privaten Altversionen nach Undo/Redo sichtbar.
- Spalten vollständig kollabiert/wiederhergestellt; Themewechsel speichert sich und
  erhält Projektzustand, Cursor, Zoom und Scrollposition.
- Effektfenster: kein automatischer Standardeffekt, bewusste Auswahl und tatsächliches
  WPF-Drop-Ereignis, Vorschau/Stop-Rücknahme und explizites Übernehmen geprüft.
- Helle/dunkle MainWindow-, EditView- und Effektketten-Renderings bei 1400/1180 Pixeln
  geprüft. Native Plugin-HWNDs werden von WPF-RenderTargetBitmap nicht erfasst.
- Vorheriger Funktionsnachweis erneut mit der neuen Oberfläche ausgeführt: Dateien
  +/− mit Undo/Originalschutz, Spur-Entf/Textschutz, Einstellungen-Scans und tatsächlicher
  Master-FX/TAL-Reverb-Liveknopf. Native Verarbeitung liefert Audio an die Speicherausgabe;
  das Schließen gibt sie frei. Kein Audiogerät verwendet und kein Gesamtscan durchgeführt.
- Installierte Editor-/MCP-EXE per Start/Toolliste geprüft, Hash-Abgleich der Auslieferung.

Physisches Strg-Klicken/Ziehen mit der Benutzermaus, Hardwareaufnahme/Hörtest und
echte Windows-DPI-/Mehrmonitorwechsel bleiben zur Betreiberabnahme offen. Die direkte
WPF-Prüfung übernimmt den Benutzerdesktop nicht. Startup-Wiederherstellungsangebote
auf dem Prüfdesktop wurden mit Später geschlossen, keine Benutzerwiederherstellung verworfen.

Interne Nachweise unter `.tooling/ergonomics-20261211`: `ergonomics-production.log`,
`test-results/ergonomics.trx`, Renderbilder und `copied-build.json`/`installed-smoke.json`.
Der wiederholte native TAL-/Datei-/Entf-Nachweis liegt unter
`.tooling/track-delete-meter-20261211/workflow-production.log`.

Ziel: `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe` samt Begleitdateien.
Quell-/Binärhashes in `BUILD.json`. Vorherige lokale Korrekturen bleiben enthalten.
Keine Commits, Pushes, Tags oder öffentlichen Releases durch diesen Auftrag.
