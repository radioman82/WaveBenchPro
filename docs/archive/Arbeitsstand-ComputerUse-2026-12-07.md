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

## Offene Clipkopie nach Prozessabbruch: praktischer Nachweis

Das portable Testprojekt `GUI-MCP-vor-Korrektur.wbproj` in der EXE geöffnet,
den Clip per Doppelklick isoliert und in der Auswahl 492–220.254 Frames einen
Fade-in angewendet. Nicht übernommen und nicht gespeichert. Reguläre
zweiminütige Autosicherung abgewartet; neue portable Recovery-Generation
`20261207-1538056419191-2120001de2f148cc99aba154970f63a6` mit bearbeiteter Quelle
auf dem Datenträger nachgewiesen. Eigene Testinstanz anschließend kontrolliert
beendet, EXE neu gestartet und genau diesen Eintrag im Recovery-Dialog geladen.

Die wiederhergestellte Projektfassung enthält die vorher ungespeicherte
Bearbeitung. Erneutes Öffnen als Clipkopie zeigt den erwarteten Fade-in bei
unveränderter Länge von zehn Sekunden. Diese unveränderte Kontrollsitzung
geschlossen und das gerettete Projekt über Speichern unter separat abgelegt:
`Projekte/Abnahme-Speichern-20261207/GUI-Clip-Recovery-Nachweis.wbproj`
mit eigenem portablen Assetordner.

Objektiver Vergleich gegen Original plus erwartete Fade-Kurve:
441.000 Stereo-Frames, 126 BPM, maximaler Samplefehler
7,257298983986971e-9. Originalmanifest und sämtliche ursprünglichen portablen
Assets unverändert (SHA-256-Abgleich). Gerettetes Asset:
`4a87d9b361607d57ae67612f52a2552825e692db7d5c34a3bf2b79ccd05a5122`.
Messbericht: `clip-recovery-signalvergleich.json` neben dem Ergebnisprojekt.
Damit ist der konkrete P001-R1-Fall praktisch nachgewiesen; vollständige
Aufnahmejournal-/Datenträger-/Recovery-Matrix bleibt offen.

Zusätzlich im UI gefunden: nach Projektladen stand das Tempo-Eingabefeld
noch auf 120, während Modell und Spurinfo 126 zeigten. Nach Speichern unter
blieb der Kontext auf altem Namen und Änderungsstern. Lokale Korrekturen:
RefreshMultitrack synchronisiert das unfokussierte Tempo-Eingabefeld;
erfolgreiches Projektspeichern aktualisiert den Bearbeitungskontext. Build
mit 0 Warnungen/0 Fehlern erfolgreich; sichtbare Nachprüfung dieser beiden
Anzeigeänderungen noch ausstehend.

## Übergabe an Hermes bei knappem Codex-Limit

### Verbindlicher Übergabestand

- Entwicklungsbranch `codex/clip-workflow-2026-12-06`, Commit
  `f83a0af9b7d110e4e6f6032397ae0199ae9dfe61`, Tree
  `7c40027be4bc0eae94ed2b54769df87a2194b1b4` ist REMOTE_VERIFIED:
  Branch-Ref, frischer HTTPS-Checkout und alle 221 getrackten Einträge stimmen.
- 462 Editor- und 19 MCP-Tests bestanden für diesen Produktstand.
- Danach lokal: zwei kleine UI-Anzeigekorrekturen in MainWindow.xaml.cs und
  dieser erweiterte Recovery-Nachweis. Noch nicht committet/gepusht; Build
  erfolgreich, sichtbare Nachprüfung dieser Anzeigeänderungen fehlt.
- Die Änderung an AGENTS.md stammt vom Betreiber und ist getrennt zu erhalten.
- main wurde in dieser Arbeit nicht aktualisiert; kein öffentliches Release.
- Hermes hat A12 bereits als Implementierungsauftrag erhalten. Sein Worktree:
  `C:\Users\fred\.codex\worktrees\wb-master-vst\WellenEditor`, Branch
  `codex/master-vst-live-2026-12-07`, Ausgang f83a0af. Bei Übergabe ist dort
  noch kein geänderter Produktcode nachgewiesen; UI-Status zuletzt
  „Summarizing thread“. Auftrag nicht als erledigt behandeln.

### Reihenfolge der verbleibenden Arbeitspakete

1. **Lokale Reständerungen übernehmen und abnehmen.** Hauptcheckout-Diff lesen,
   Tempoanzeige nach Öffnen eines 126-BPM-Projekts prüfen; nach Speichern unter
   müssen Projektname und Änderungsstern stimmen. Recovery-Nachweis oben in
   TODO/P001-Ergebnis einordnen, ohne die restliche Recovery-Matrix abzuhaken.
   Keine Änderungen des Betreibers verwerfen.
2. **A12 Master-VST abschließen (laufender Hermes-Auftrag).** Reale Verarbeitung
   der Masterkette in Playback, gleiche Reihenfolge wie Export, Bypass und
   Rückkehr, Parameter/Plugin-State, Latenz, Tail, Fehler und Ressourcenfreigabe.
   Deterministische Tests mit injiziertem Testprozessor; anschließend echte
   installierte Plugins prüfen. Kein stilles Überspringen aktiver Effekte.
3. **A07/A15/P001-E1 gemeinsamen GUI/MCP-Vertrag vervollständigen.** Bereits
   angebundene Spur-/Effektbefehle erhalten. Restliche direkte Änderungen
   insbesondere Instrument-Rendering und MIDI-Import inventarisieren. Gemischte
   History für Struktur, Clip, Tempo, Track-/Master-FX und Save/Reload prüfen.
   Nach GUI-Undo/-Redo und Projektwechsel müssen Summary, Export und Speichern
   den aktuellen gemeinsamen Zustand verwenden. Private MCP-Projekte müssen
   unabhängig bleiben. Fehler dürfen keine Teiländerungen hinterlassen.
   Zusätzliche Workspace-Speicheranbindung noch im sichtbaren MCP-Host prüfen.
4. **A01–A06 Clip-/Bereichsbearbeitung vervollständigen.** Bearbeiten eines
   Bereichs oder einer ganzen Spur mit Originalerhalt; Mehrfach-/spurenübergreifende
   Auswahl und Zwischenablage, Stille, Trennen an Auswahlgrenzen, Zusammenfügen,
   Spurwechsel und definiertes Ripple Insert/Delete. Samplegenaue Eingabe,
   Nulldurchgangssuche, große Dateien und 128-MiB-Kopiergrenze behandeln.
   Trim/Quellfenster/Crossfade-Grundlagen existieren bereits: zuerst aktuellen
   Bestand prüfen, keine zweite Implementierung daneben bauen.
5. **U04/U05 Instrumentenrundlauf praktisch abnehmen.** Geteilte/verschobene
   VSTi-Audiospuren erneut rendern; explizite neue Version beziehungsweise
   Verwerfen wählen. Keine stillen Überschreibungen. Instrumentidentität,
   MIDI und Preset bei fehlendem Plugin und erneutem Speichern erhalten.
   Automatische Teilnachweise bestehen; echter Plugin-/Bedienablauf fehlt.
6. **A08/A09 Aufnahme und übrige Datensicherheit.** Aufnahme in EditView und
   Mehrspur, Pause/Fortsetzen, Cursorstart, Overdub, Latenzkorrektur und
   Eingangskanäle prüfen. Aufnahmejournal, Platzmangel, Schreib-/Gerätefehler,
   Prozessabbruch, mehrere Generationen und tatsächlich gemessenen Verlust
   behandeln. Offene Clipkopie nach Prozessabbruch ist oben bereits praktisch
   nachgewiesen. Keine neue 45–60-Minuten-Aufnahme ohne gesonderten Auftrag.
7. **A16–A19 Tempo-/Stretch-Paket und TS01–TS03.** Erkennung mit Konfidenz,
   manuelle Korrektur, Zieltempo, Halb-/Doppeltempo, Originaltempo, Preview,
   Abbruch und Undo. Downbeat/Auftakt separat; Timing, Pitch, Stereo, Längen,
   Cache und Drift objektiv messen. 100→120, 120→100, 130→120, 120→120 sowie
   falsche/fehlende BPM prüfen. Sprach-/Percussion-/Polyphonie-Modi später
   gezielt ergänzen; Warp-Editor separat spezifizieren.
8. **A11 Hüllkurven und Mischung.** Nichtdestruktive Clip-/Spurhüllkurven mit
   editierbaren Punkten, Interpolation, numerischer Eingabe, Undo/Persistenz
   sowie korrekter Zeitbasis nach Verschieben/Stretch. Crossfade-Kurven und
   Ducking als bearbeitbare Hüllkurve; Peak-/LUFS-Messungen.
9. **A10/A13/A14 Bedienung, Sprachwerkzeuge und Formate.** Vorhandene Funktionen
   inventarisieren, Lücken gezielt ergänzen. Zoom/Marker/Viewport-Rundlauf;
   Sprachfilter, Dynamik, Rauschminderung/Preview und Reparaturgrenzen prüfen.
   Format-/Exportmatrix mit unabhängigen Decodern: Frames, Rate, Kanäle,
   Bit-Tiefe, Resampling/Dither, Metadaten, Auswahl/Spur/Mix, große Dateien,
   Fehler/Abbruch; Beta-Einschränkungen ausdrücklich testen.
10. **Gesammelte Produktabnahme.** Restliche T01–T04, TS01–TS03, UX01–UX03,
    IO01, HW01–HW03 und REG01 anhand TODO ausführen. Echte DPI-Stufen
    100/125/150/200 %, Plugin-GUI, Aufnahme/Playback/Monitoring und
    ASIO-Thread-/Handle-Retention konkret prüfen. Objektive Signaltests und
    tatsächliche menschliche Hörabnahme getrennt dokumentieren. Jede Zeile
    braucht Buildhash, Eingabe, Erwartung, Ergebnis und Beleg.
11. **Spätere Gesamtroadmap: KI-Wissen und Produktion.** Nach stabiler Audiobasis
    lokale Wissens-/Erfahrungsablage mit freigegebenem Feedback, Abruf und
    Löschung spezifizieren und implementieren. Darauf aufbauend editierbaren
    Planungs-/MIDI-/Instrument-/Arrangement-/Mix-Workflow umsetzen und an
    reproduzierbaren vollständigen Projekten abnehmen. Vorhandene Musik-Skills
    und MIDI-/VSTi-Funktionen sind Grundlage, kein Fertignachweis dieser Phasen.
12. **Integration und Lieferung.** Hermes-Diff unabhängig prüfen und testen;
    Konflikte lösen, Anforderungen/Anleitung aktualisieren. Fertigen Testbuild
    samt Begleitdateien nach `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test`,
    Ergebnisprojekte nach dessen `Projekte`-Ordner liefern. Commit und Push,
    frischen Checkout samt SHA/Tree/Blobs vergleichen; main-Aktualisierung ist
    vom Betreiber nach Abschluss autorisiert. Main danach separat verifizieren.
    Tags, öffentliche Releases und BUILD.json-Freigabe benötigen weiterhin die
    ausdrückliche separate Release-Freigabe. Codec-Provenienz/Notices und
    Paketinhalt vor Verteilung prüfen.

### Weiterhin zurückgestellt

Direktes VSTi-/MIDI-Livespiel, neue audiofähige Modelle und Modell-Nachtraining
nicht automatisch beginnen. Keine Modell-/SDK-Downloads oder fremden
kommerziellen Plugin-/Samplepakete hinzufügen. Größerer Warp-Editor und
selektive spektrale Reparatur bleiben separate spätere Pakete.

### Arbeitsregel für Hermes

Ein Paket nach dem anderen: Bestand prüfen, implementieren, kurze passende
Tests ausführen, Bedienpfad abnehmen, Ergebnis und Grenzen dokumentieren.
Erfolgreicher Build ersetzt keine Funktionsabnahme. Keine erledigten Punkte
aus älteren Tabellen erneut entwickeln. Änderungen aus verschiedenen
Worktrees kontrolliert integrieren. Fehlende Nachweise ausdrücklich offen
lassen; kein „alles fertig“ aus einer Testanzahl oder Agentenantwort ableiten.
