# Buchla Easel V: Übergang zwischen Live-Spur und Instrumentenfenster

Status: VERIFIED_LOCAL / LOCAL_ONLY; keine öffentliche Freigabe.

## Erneuter Betreiberabsturz und Befund

Die Windows-Ereignisse vom 10.12.2026 um 16:53:23 und 16:53:48 zeigen
`0xC0000005` im nativen `IAudioProcessor.Process`, aufgerufen über
`Vst3MidiInstrument.Read`, `InteractiveVstPreview.Read` und den WASAPI-Thread.
Die früheren Fenstertests ohne laufende Audioverarbeitung haben diesen Fall
nicht abgedeckt. Die bestehende Cache-Korrektur allein genügt dafür nicht.

Im bisherigen Produktionsablauf wurde die neue native Dialoginstanz konstruiert,
während die Live-Spur noch verarbeitet wurde. Erst der anschließende Aufruf von
`ConnectInteractivePreview` hat die vorige Live-Instanz beendet. Ein isolierter
Versuch mit dieser Reihenfolge und aktivierter Audioverarbeitung des Dialogs
beendete sich ebenfalls mit `0xC0000005`.

## Korrektur

Beide Instrumenteneinstiege stoppen die laufende Audioausgabe und geben die
Live-Instanz jetzt **vor** dem Konstruktor des neuen Instrumentendialogs frei.
Zuvor wird ihr Zustand unter dem Render-Lock gesichert und im Projekt behalten.
Wenn sich die Audioinstanz nicht sicher stoppen lässt, wird kein neuer Dialog
mit einer weiteren nativen Instanz erzeugt.

`InstrumentEditorLifetime` blockiert während des gesamten Fensterlebenszyklus
das automatische Scharfschalten einer Live-Spur, auch aus Dispatcher-Aufrufen.
Erst nach dem Schließen des Dialogs und dessen nativer Freigabe wird die aktive
Spur wieder vorbereitet. Ein geschlossener Scope kann nur einmal fortsetzen.
Der Erstklick-Fix und die VSTi-Mehrfachauswahl bleiben enthalten.

## Verifikation

- 57 gezielte Release-Tests bestanden, 0 fehlgeschlagen. Enthalten sind
  Editor-Lebenszyklus, zurückgestellte Aktivierung, Mehrfachauswahl,
  Zustandssicherung, MIDI-Interop und Live-Aufnahme.
- Neuer nativer Regressionstest mit dem installierten Buchla Easel V:
  dreimal vollständig Live-Spur → Instrumentenfenster mit Audio → Live-Spur.
  Der Test verwendet die Produktionsklassen `InstrumentEditorLifetime`,
  `VstPluginDialog`, `InteractiveVstPreview` und das echte installierte Plugin.
- Echte MIDI-Noten wurden programmgesteuert an das Plugin gesendet. Die native
  Audioverarbeitung lief in einem Hintergrundthread: 56 Live-Spurblöcke und
  366 Dialogblöcke mit nichtstummem Ausgang. Die 83.476 Byte großen Pluginzustände
  wurden zwischen Dialog und wiederhergestellter Live-Spur weitergegeben.
  Alle drei Übergänge endeten regulär; Testprozess Exit 0.
- Die Fenster liefen auf einem separaten, nicht angezeigten Desktop. Die PCM-
  Ausgabe wurde in einem Testsink verarbeitet; keine Maus-/Fokusübernahme,
  keine Audioausgabe auf einem Lautsprecher und kein exklusives Audiogerät.

Der genaue interne Arturia-Fehler ist ohne Plugin-Symbole weiterhin unbekannt.
Geprüft ist die Vermeidung der problematischen Instanzüberlappung. Sichtbare
Bedienung und der vollständige Hardware-WASAPI-Ablauf bleiben zur Abnahme offen.

## Bereitstellung

`C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe`

Passende `WaveBench.Mcp.exe` im gleichen Ordner, Version 0.6.2 als lokaler
Entwicklungsbuild. Der vorige Testbuild wird ersetzt, Projekte und Audiodaten
bleiben erhalten. Die Kopien werden per SHA-256 abgeglichen; beide installierten
EXE-Dateien werden anschließend headless über MCP-Initialisierung und
`tools/list` geprüft. Hashes und lokaler Quellstand stehen in `BUILD.json`.

Belege: `.tooling/buchla-audio-fix-20261210`, insbesondere
`test-results/buchla-audio-tests.trx`, `audio-production.log`,
`transition-audio-production.log` und `installed-smoke.json`.
