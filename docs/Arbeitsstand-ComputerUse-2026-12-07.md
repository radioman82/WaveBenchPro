# Computer-Use-Prüfung am 07.12.2026

Status: LOCAL_ONLY. Keine Gesamtfreigabe und kein Nachweis für main.

## Tatsächlich bediente EXE

Gestartet wurde der aktuelle Release-Build aus
`bin/Release/net9.0-windows/win-x64/WaveBenchPro.exe`.
Der angebotene ältere Recovery-Eintrag wurde mit „Später“ erhalten.

- `portable-wasapi/DHDL Demo.wav` über den nativen Öffnen-Dialog geladen:
  44.100 Hz, Stereo, 32-bit float, 1:20.012.
- Wiedergabe über BEHRINGER USB WDM AUDIO 2.8.40, WASAPI Shared,
  angeforderter/gemeldeter Puffer 50 ms; sichtbarer Cursorfortschritt und
  beide Pegelbalken beobachtet, gemeldete Vorlauf-Unterläufe 0.
- Stopp bedient; Datei blieb als unverändert gekennzeichnet.
- Am Cursor bei 869.359 Frames geteilt: Original und zwei getrennte Dokumente
  im Organizer; EditView blieb geöffnet; rechter Teil 1:00.299.

Das ist ein visueller Bediennachweis, keine akustische Hörabnahme.

## Beim Praxistest gefundener Speicherfehler

Strg+S auf dem unbenannten rechten Teil speicherte mit dem alten Code unter
`C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\wavefiles\DHDL Demo.wav`.
`Path.GetFileNameWithoutExtension` entfernte bei Namen wie
`DHDL Demo.wav – Teil 2` auch den unterscheidenden Teil-Suffix.
Der vorherige Inhalt dieses Zielpfads wurde vor dem Test nicht gesichert oder
inventarisiert; ein Überschreiben einer dort bereits vorhandenen Datei kann
deshalb nicht ausgeschlossen werden. Die geladene Quelldatei im Repository
war nicht das Speicherziel. Das neue Testresultat am Desktop-Ziel wurde erhalten.

Lokale Korrektur: Teilnamen erhalten, bei vorhandenem automatischem Ziel den
Speichern-unter-Dialog verwenden und nach erfolgreichem Erstspeichern den
Quellpfad setzen. Vier Namensregressionen ergänzt; erneute GUI-Abnahme der
Korrektur steht aus. Die eigene Testinstanz wurde zum Entsperren des Builds
beendet; der andere ungespeicherte Testteil war eine reproduzierbare Kopie.

## Automatisierte Nachweise

- 461 Editor-Tests bestanden nach der Speicherkorrektur.
- 19 MCP-Tests zuletzt bestanden vor dieser zusätzlichen GUI-Speicherkorrektur.
- MCP: Spur anlegen/ändern, Spur-/Mastereffekte über Transaktionskern;
  Clip hinzufügen wird separat in der History erfasst. Zwei JSON-RPC-Tests
  prüfen die Undo-/Redo-Reihenfolge und getrenntes Undo von Import/Spuränderung.
- Kein neuer fertiger Desktop-Publish, Commit, Push oder Merge aus diesem Stand.

## Hermes

Neuer Hermes-Chat „Analysieren fehlende MCP-…“ angelegt und rein lesendes Audit
gesendet. Die zweite Prüfung nennt unter anderem veraltete Projektreferenzen,
gemischte Undo-Verläufe und Projektauswahl als Prüfbereiche. Hypothetische
zukünftige Operationen und erwartetes History-Reset bei Projektwechsel sind
keine bestätigten Defekte. Konkrete Reproduktionen und GUI-/MCP-Prüfungen sind
weiter erforderlich; Hermes-Text ersetzt keine eigene Abnahme.

Alle übrigen A-/T-/TS-/Roadmap-Punkte bleiben gemäß
`TODO-und-Testabnahme.md` offen beziehungsweise teilweise umgesetzt.

## Nachprüfung der Speicherkorrektur

Korrigierte EXE erneut gestartet. Eigene Stereo-Testdatei mit 441.000 Frames
(10 s, 44.100 Hz, 16-Bit PCM) geladen und bei 220.254 Frames geteilt.
Beide Teile über Strg+S gespeichert. Resultate haben unterschiedliche Namen
`SaveRegression_20261207_1615.wav – Teil 1.wav` und `… Teil 2.wav`.
Die GUI zeigt danach jeweils den richtigen Quellpfad und den Zustand unverändert.

- Links 220.254 Frames, rechts 220.746 Frames, zusammen genau 441.000 Frames.
- Gespeicherte Dateien: Stereo, 44.100 Hz, 24-Bit PCM.
- Konkatenierte Ausschnitte stimmen mit dem Eingang nach Umrechnung auf 24 Bit
  exakt überein (maximaler Samplefehler 0).
- Quellhash blieb `f641eb3d99487de25e61855deb6e84ca0be7366102a04ae9e87a89ea9b0fad51`.
- Erneutes Teilen des Originals und Strg+S auf gleichnamigem Teil öffnete
  Speichern unter. Escape brach ab; beide gespeicherten Teilhashes blieben gleich.
- Gespeicherten linken Teil per Menü vollständig in der Polarität umgekehrt und
  Strg+S gedrückt: derselbe linke Pfad aktualisiert, keine zusätzliche Datei;
  rechter Teilhash unverändert. Ein anschließendes Strg+Z zeigte keine
  Rückgängig-Schritte; diesen Befund separat reproduzieren und untersuchen,
  bevor Undo nach Speichern als abgenommen gilt.

Signalvergleich vor der zusätzlichen Polaritätsänderung:
`Projekte/Abnahme-Speichern-20261207/signalvergleich.json` im Desktop-Testordner.
Das Wiederöffnen in der GUI und die gemischte GUI/MCP-Operationsmatrix sind
noch nicht durch diese Nachprüfung abgedeckt.

## Untersuchung Undo nach Speichern

Der Status „Keine Rückgängig-Schritte“ stammt auch aus der Aktualisierung nach
einem erfolgreichen letzten Undo; er belegt für sich keinen verlorenen Verlauf.
Codebefund: AudioDocument.Undo/Redo markierten den wiederhergestellten Inhalt
nicht erneut als geändert. Nach zwischenzeitlichem Speichern konnte dadurch
die Änderungsanzeige falsch sauber bleiben; auch ContentVersion wurde nicht
erhöht. Materialisierte Undo-/Redo-Daten aktualisierten zudem nicht die separate
Wellenformreferenz und invalidierten ihre Caches nicht.

Lokale Korrektur: Undo/Redo markieren den Inhalt als geändert; materialisierte
Wiederherstellung aktualisiert Wellenformreferenz und invalidiert Peak- und
Spektralcaches. Streaming-Undo/Redo markieren ebenfalls den Inhalt als geändert.
Ein Regressionstest speichert tatsächlich, macht Undo, speichert erneut und
führt Redo aus; er prüft Audiodaten, Wellenform, Änderungszustand, Version und
den separat wieder geladenen Dateistand. 462 Editor-Tests bestehen.
Konservative Änderungsanzeige: Undo auf einen identischen früheren Speicherstand
kann weiterhin geändert anzeigen; kein persistenter Undo-Verlauf über Neustarts.

Hermes wurde im bestehenden neuen Audit-Chat zusätzlich mit unabhängiger
Untersuchung dieses Ablaufs und kurzen vorhandenen Tests beauftragt. Seine
Rückmeldung und die erneute sichtbare Bedienprüfung der Undo-Korrektur stehen aus.

## Sichtbare Undo- und gemeinsame MCP-Prüfung

- Korrigierter Build: gespeicherten Testteil erneut geöffnet, Polarität über
  das Menü geändert, Strg+S, Strg+Z, Strg+Y. Nach Undo und Redo ist die
  Änderungsanzeige korrekt gesetzt; abschließendes Speichern setzt sie sauber.
  Die Testinstanz wurde anschließend ohne Speicherabfrage geschlossen.
- Sichtbaren Host mit `--mcp --show-ui` und echtem JSON-RPC betrieben.
  MCP-Spur und importierter 10-s-Clip erschienen in der Oberfläche. Eine GUI-
  Tempoänderung auf 126 BPM wurde unmittelbar durch MCP korrekt ausgelesen.
- Fehler reproduziert: nach MCP-Umbenennung und GUI-Undo zeigte GUI den alten
  Namen, MCP-summary jedoch noch den neuen. Ursache: zwischengespeicherte
  Projektreferenz nach Ersetzung des Workspace-Projekts durch Undo.
- Korrigiert: privates MCP-Projekt wird explizit von gemeinsamem GUI-Projekt
  unterschieden; Summary liest den aktuellen GUI-Workspace auf dem Dispatcher.
  Default-GUI-Zugriffe werden bei Projektwechsel/Undo aktualisiert.
- Erneute EXE-Prüfung: `Original-GUI-MCP` → MCP `Geaendert-MCP` → GUI-Undo →
  Summary `Original-GUI-MCP`; MCP-Redo → GUI `Geaendert-MCP`. Bestanden.
- Anschließende Speicheranbindung nutzt ebenfalls Workspace.SaveAsync;
  automatische MCP-Tests bestehen. Diese zusätzliche Änderung ist noch nicht
  separat im sichtbaren Host abgenommen.

Protokolle vor/nach der Referenzkorrektur liegen lokal unter
`.tooling/gui-mcp-20261207` und `.tooling/gui-mcp-fixed-20261207`.
Portable Ergebnisprojekte liegen im Desktop-Testordner unter
`Projekte/Abnahme-Speichern-20261207`.

Hermes-Gegenprüfung bestätigt den erhaltenen Undo-Stack im Speicherpfad und
nennt mögliche Dokumentwechsel als weitere Prüfbereiche. Ein konkreter
Verlust des Undo-Stacks durch Speichern ist damit nicht nachgewiesen; der
nachgewiesene Änderungszustandsfehler und die stale MCP-Summary wurden selbst
reproduziert und korrigiert. Der vollständige Clip-/FX-/Recovery-/Hardware-
Katalog und die spätere Roadmap bleiben offen. Kein main-/Release-Nachweis.
