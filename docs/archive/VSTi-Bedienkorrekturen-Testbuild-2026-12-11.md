# VSTi-Bedienkorrekturen – lokaler Testbuild vom 11.12.2026

Status: **LOCAL_ONLY / VERIFIED_LOCAL**, keine öffentliche Release-Freigabe.

## Änderungen

- Instrumente aus dem rechten Browser: Descriptor direkt aus dem angeklickten Listeneintrag
  übernehmen; ein zentraler Preview-Drop-Pfad auf der gesamten Sequencerfläche nimmt
  Instrumente entgegen. Er verwendet Spur-IDs und berücksichtigt Scrollpositionen.
  Freie Fläche (auch im leeren Spurkopfbereich) erstellt eine Spur; gefüllte reine
  Audiospuren lehnen das Instrument ab. Bestehende Instrumente verlangen weiterhin
  Bestätigung vor dem Wechsel. Die funktionierende Effektzuordnung bleibt erhalten.
- MIDI-Eingang oben im Hauptfenster sichtbar. Das Pluginfenster verwendet den bereits
  ausgewählten Eingang; seine Auswahl wird beim Schließen an die Mehrspuransicht
  übergeben. Die Editorinstanz gibt Audio/MIDI vollständig frei, bevor die Liveinstanz
  der Spur mit dem gespeicherten Pluginzustand wieder startet. Kein paralleler Betrieb
  zweier nativer Instrumentinstanzen und kein automatisches Laden beim Mehrfach-Einfügen.
- Spur-**R** startet die Aufnahme auf der angeklickten Spur. Bei genau einem MIDI-Eingang
  kann der ausdrückliche Aufnahmeauftrag diesen wählen. Bei mehreren Eingängen wird die
  sichtbare Auswahl geöffnet, bei fehlendem Eingang erscheint ein konkreter Hinweis.
  Der Spurknopf zeigt während der Aufnahme **■**; Stopp bzw. **●** oben beendet den Take.
  Audio und bearbeitbare MIDI-Noten werden zusammen übernommen; Monitoring läuft weiter.
- Pluginfenster: MIDI/Keyboard oben, optionale Muster-/Tempo-/Renderfunktionen in der
  ausklappbaren Gruppe **Notenmuster und Rendern**, **Schließen** fest unten rechts.
  Sound und Preset werden beim Schließen in der Spur behalten. Die explizite Funktion
  **Muster als Clip übernehmen** rendert dagegen das ausgewählte Notenmuster.

## Nachweise

- **558/558 xUnit-Tests bestanden**, inklusive drei neuer Tests für den tatsächlichen
  WPF-PreviewDrop-Pfad, ungültige Audioziele und genaue Spurzuordnung.
- Private MainWindow-Prüfung mit gefiltertem Browser und echtem WPF-Mausereignis als
  Drag-Quelle sowie PreviewDrop-Ereignis: leeres Projekt erhält eine Instrumentenspur;
  gescrollte Spurköpfe liefern die korrekte Ziel-ID. Kein OLE-Ziehen mit physischer Maus.
- Tatsächlichen Spur-R-Knopf ausgelöst, reale Record-/Mixer-/Take-Pfade durchlaufen,
  MIDI-Testnoten geschickt und Audiodaten in einer Speicherausgabe gemessen: Ton vor,
  während und nach Aufnahme vorhanden. Audio und MIDI bleiben nach Wiederöffnen erhalten.
- **Installiertes DX7 V** im tatsächlichen Spur-Editor geöffnet/geschlossen, mit dem
  vorhandenen Arturia-MiniLab-MIDI-Eingang. Übergabe an die native Liveinstanz geprüft:
  gespeicherter Pluginzustand vorhanden, gesendete Testnote liefert Audiodaten nach
  Rückkehr zur Mehrspuransicht. MIDI-Port geöffnet/freigegeben; kein Audioausgabegerät
  verwendet. Dies ersetzt keinen vom Anwender gespielten Keyboard-/Lautsprechertest.
- WPF-Layout des Pluginfensters mit 1180 und 900 Pixeln Breite geprüft. Native Plugin-HWNDs
  erscheinen in WPF-RenderTargetBitmap nicht; die Bilder belegen die Hostbedienelemente.
- Bestehende Prüfung der reduzierten Oberfläche einschließlich Browser/Zoom/Undo erneut
  ausgeführt. Installierte Editor- und MCP-EXE separat per initialize/tools/list geprüft.

Interne Nachweise: `.tooling/instrument-workflow-20261211/instrument-production.log`,
`test-results/instrument-final.trx`, `installed-smoke.json`, `copied-build.json` sowie
`vsti-controls-1180.png`, `vsti-controls-expanded-900.png` und `mainwindow-midi.png`.
Die bisherige Layoutprüfung liegt in `.tooling/reduced-ui-20261211/reduced-production.log`.

## Auslieferung und Grenzen

`C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe`, mit passender
MCP-EXE und Begleitdateien. Binär-/Quellhashes stehen im lokalen `BUILD.json`.
Bestehende Projekte und Audiodateien werden nicht gelöscht. Öffentliche Version bleibt
0.6.2; dieses Paket ist ausschließlich ein lokaler Testbuild ohne Commit/Push/Release.

Noch offen: physische Maus-/Keyboardbedienung auf dem Benutzerdesktop, hörbarer Test
über dessen Audiohardware, weitere Plugin-/Gerätekombinationen und Windows-DPI-Wechsel.
