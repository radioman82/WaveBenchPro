# VSTi-Einfügen ohne ungewollten Audiostart

Status: VERIFIED_LOCAL / LOCAL_ONLY, keine öffentliche Freigabe.

## Fehlerpfad und Änderung

Die Betreiberabstürze um 17:06:16 und 17:06:38 liefen im nativen
`IAudioProcessor.Process` auf dem WASAPI-Thread. Das gemeinsame Einfügen weist
den Spuren Instrumentenbeschreibungen zu. Anschließend wählt die GUI die letzte
Spur aus. Diese Programmauswahl löste bisher dieselbe Live-Vorbereitung aus wie
eine bewusste Auswahl zum Spielen. Da beim Start automatisch der erste MIDI-
Eingang gewählt wurde, konnte das reine Einfügen bereits Audioverarbeitung starten.

Die Programmauswahl und das bewusste Aktivieren einer Live-Spur sind jetzt
getrennte Ereignisse. `TrackSelected` aktualisiert nur den Bearbeitungskontext.
`LiveTrackActivationRequested` wird für bewusste Benutzerauswahl verwendet und
führt weiterhin durch die nach dem Mausklick zurückgestellte Aktivierung.
Einfügen, Ansichtsaktualisierung und Rückgängig/Wiederholen fordern keine
Live-Aktivierung an. Das gilt auch bei bereits ausgewähltem MIDI-Eingang.

Die MIDI-Auswahl startet auf „MIDI Aus“. Ein Eingang wird vom Benutzer bewusst
gewählt. VSTi-Button, Instrumentenoberflächen, Live-Spiel und MIDI-Aufnahme
bleiben verfügbar. Beim VSTi-Button wird die Spur ausgewählt und direkt der
Editor aufgerufen. Die vorherigen Korrekturen für Erstklick, Buchla und den
sicheren Wechsel von Live-Spur zu Instrumentenfenster bleiben erhalten.

## Verifikation am tatsächlichen Hauptfenster

Der Regressionstest erzeugt `MainWindow` mit den produktiven Ressourcen und
führt die produktive Methode `InsertInstruments` aus. Ein künstlicher bereits
ausgewählter MIDI-Eingang prüft zusätzlich, dass die Korrektur nicht allein
davon abhängt, ob MIDI beim Start ausgeschaltet ist.

- Drei Dreiergruppen mit echten Katalogbeschreibungen, einschließlich Buchla:
  nach den Durchläufen 3, 6 und 9 Instrumentenspuren.
- Die Dispatcher-Schleife wurde nach jedem Einfügen weiter ausgeführt.
- Keine Live-Aktivierungsanforderung, kein neu geladenes natives VST3-Modul.
- Native Plugin-, MultiOut-, Live-Preview- und Audioplayer-Felder bleiben leer.
- Rückgängig reduziert auf 6 Spuren, Wiederholen stellt 9 Spuren wieder her;
  beide Vorgänge starten ebenfalls kein Instrument.
- Reguläres Schließen des Testfensters; Testprozess Exit 0.

Zusätzlich: 58 gezielte Release-Tests bestanden, 0 fehlgeschlagen. Ein neuer
Sequencer-Regressionstest prüft ausdrücklich Einfügen von drei Instrumenten,
Programmauswahl und Ansichtsaktualisierung ohne Live-Anforderung und eine
anschließende bewusste Live-Aktivierung.

Der Buchla-Fenster-/Audiotest wurde außerdem mit kaltem Buscache und ohne
vorbereitete Live-Spur gestartet. Zwei vollständige Fenster-/Live-Übergänge
mit echter MIDI- und PCM-Verarbeitung bestanden, 307 Dialog- und 28 Liveblöcke,
Pluginzustände jeweils 83.476 Byte, Exit 0.

Die Tests liefen auf einem separaten, nicht angezeigten Desktop. Die PCM-
Verarbeitung nutzte einen Testsink ohne Audiogerät. Die sichtbare Bedienung
und die tatsächliche Hardware-WASAPI-Ausgabe sind weiterhin nicht abgenommen.

## Bereitstellung

`C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe`

Version 0.6.2 als lokaler Entwicklungsbuild, passende `WaveBench.Mcp.exe` im
gleichen Ordner. Der vorige Build wird ersetzt; keine zusätzliche Testkopie
auf dem Desktop, keine Änderung an Projekten oder Audiodateien. SHA-256-Abgleich
der kopierten Binärdateien und anschließender headless MCP-Starttest für beide
EXE-Dateien. Der tatsächliche lokale Quellstand steht in `BUILD.json`.

Belege: `.tooling/vsti-insert-fix-20261210`, insbesondere `batch-production.log`,
`transition-audio-cold-production.log`, `test-results/multi-insert-tests.trx`
und `installed-smoke.json`.
