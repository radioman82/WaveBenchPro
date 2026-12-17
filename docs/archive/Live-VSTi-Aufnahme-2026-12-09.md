# VSTi-Liveaufnahme: Wellenform und Audiopfad

Entwicklungsstand vom 09.12.2026 auf `codex/live-vsti-recording-2026-12-09`.
Entwicklungs-Testpaket, kein stabiles Release. Der Auftrag setzt die vorhandene
VSTi-Aufnahme fort; das direkte Hinzufügen eines Instruments war bereits vorhanden.

## Ursachen und Änderungen

Die bisherige Mehrspuraufnahme sammelte MIDI-Noten und renderte erst nach Stopp
neues Audio. Deshalb lief der Cursor während des Einspielens ohne Wellenform.
Die Spur zeigt jetzt eine wachsende Wellenform aus den tatsächlich live erzeugten
Synth-Samples. Ein Schreibthread übernimmt die Daten über die vorhandene reservierte
Capture-Queue. Kein Dateischreiben, UI-Dispatch oder Peak-Aufbau im Audiocallback.
Die Anzeige nutzt Peak-Daten und zeichnet nur die Aufnahme über die bestehende
Spuransicht; die vorherigen Clipbilder werden dabei nicht ständig neu aufgebaut.

Nach Stopp wird genau dieses Liveaudio als Clip übernommen. Es wird nicht mit einer
zweiten Plugin-Ausführung ersetzt. Instrument, Preset und MIDI-Noten bleiben erhalten.
Neue Noten verwenden die Audio-Frame-Uhr; bestehende Noten werden ergänzt. Die
Startposition wird samplegenau übernommen und nicht nachträglich auf Beats gerundet.
Audio, MIDI und Klangzustand landen zusammen in einem Undo-/Redo-Schritt.
Die Aufnahme ist vor dem Spurfader; Lautstärke/Pan werden beim Abhören und späteren
Abspielen angewendet. Aufnahmen laufen linear, auch wenn vorher ein Loop aktiviert war.

Im vorhandenen Livepfad lagen außerdem vermeidbare Unterbrechungs-/Verzerrungsquellen:

- Erneute Auswahl desselben MIDI-Eingangs schloss den Eingang und löste Panic aus.
  Die Auswahl ist jetzt idempotent; gehaltene Noten werden dabei nicht beendet.
- Jedes Synth-Sample wurde hart auf ±0,95 begrenzt. Diese Verzerrung wurde entfernt;
  nicht endliche Werte werden weiterhin abgefangen. Pegeländerungen werden kurz geglättet.
- MIDI wurde in größeren Renderabschnitten abgearbeitet. Ereignisse werden jetzt spätestens
  beim nächsten 128-Frame-Abschnitt verarbeitet, etwa alle 2,9 ms bei 44,1 kHz.
- Mono-/Mehrkanal-Instrumente werden an der Live-Monitorgrenze konsistent auf Stereo abgebildet.
- Der Liveausgang verwendet Event-Synchronisierung statt Polling und fordert höchstens
  10 ms Gerätepuffer an. Shared-Low-Latency wird über die vorhandene NAudio-API angefordert.

Auf dem geprüften Gerät unterscheiden sich Projekt-/Aufnahmerate (44,1 kHz) und
Windows-Mixrate (48 kHz). Damit der native Shared-Low-Latency-Modus tatsächlich greift,
erfolgt die nötige laufende Abtastratenwandlung einmal an der Ausgabegrenze. Projekt,
Aufnahme und MIDI-Uhr bleiben bei ihrer ursprünglichen Rate. Explizit festgelegte Raten,
ASIO und Exclusive werden dadurch nicht umgestellt. Dauerhafte Geräteeinstellungen
werden nicht überschrieben.

Die frühe Vermutung eines zusätzlichen HardwareReadAhead-Puffers traf auf den tatsächlichen
Multitrackpfad nicht zu: Der vorhandene Meter-Wrapper umging diesen bereits. Das wurde
nicht als behobene Ursache ausgegeben. Der vorbereitete Mixer trägt den Vertrag nun
zusätzlich direkt, damit er auch ohne Meter-Wrapper keinen solchen Vorlauf erhält.

Bei Schreibfehler oder voller Aufnahmequeue bleibt der Live-Ton ungebremst. Die
unvollständige Aufnahme wird gestoppt und ihre Datei zur Rettung behalten. Auch ein
Fehler bei der Presetsicherung darf den bereits aufgenommenen Ton nicht verwerfen.
Beim Abschluss ist die Spurbearbeitung kurz gesperrt; die Aufnahmegrafik bleibt bis
zur Übernahme sichtbar. Es gibt keinen zusätzlichen Übernehmen-Dialog.

## Automatisierte Prüfung

- **493/493 Editor-Tests**, ohne den separat aktivierten Hardwaretest.
- **1/1 expliziter DX7-Hardwaretest** mit gleichzeitiger WAV-Wiedergabe und WPF-Aktualisierung.
- **19/19 MCP-Regressionstests**.
- Produktionsbuild ohne Warnungen; zwei bereits vorhandene Test-Analyzer-Warnungen bleiben.

Neue Prüfungen umfassen: bitgleiche PCM-Aufnahme gegenüber dem Live-Render,
Peaks schon vor Stopp, tatsächlich gerenderte Live-Wellenform ohne sichtbares Fenster,
keine Änderung des Projekts pro Anzeigeframe, keine verwalteten Allokationen im
stationären Capture-Callback, 128-Frame-MIDI-Reaktion, idempotente MIDI-Auswahl,
Mono/Stereo/Mehrkanal, Gain-Glättung, keine harte Synth-Begrenzung, blockierter
Datenträger, Rettung nicht übernommener Takes, Ausgangsratenanpassung und gemeinsames
Undo/Redo sowie Speichern/Wiederöffnen von Audio/MIDI/Preset.

## Kurzer Hardwaretest

Tatsächlich installiertes **Arturia DX7 V**, gewählter Ausgang
**Lautsprecher (BEHRINGER USB WDM AUDIO 2.8.40)**, WASAPI Shared.
Gehaltene Dreiklangsnoten und 32 schnelle Noten wurden über den MIDI-Ereignispfad
eingespielt. Gleichzeitig liefen die vorhandene `DHDL Demo.wav` und die WPF-Anzeige.
Kein Pluginfenster, kein exklusiver Gerätemodus, keine Desktopübernahme.

| Messung | Ergebnis des abgeschlossenen Tests |
|---|---|
| Angeforderter / gemeldeter Gerätepuffer | 10 / 10 ms |
| Nativer Shared-Low-Latency-Modus | Aktiv |
| Ausgabeformat / Aufnahmeformat | 48 kHz Stereo Float / 44,1 kHz Stereo Float |
| MIDI-Noten | 35 |
| Aufgenommene Frames | 95.436 |
| Aktualisierungen der Live-Wellenform | 124 vor Stopp |
| Synth-Peak vor Spurfader | 0,288483 |
| Plugin-Renderzeit P99 / Maximum | 0,5214 / 3,7834 ms je gemessenem Abschnitt |
| Aufnahmequeue / Renderfehler | Kein Überlauf / kein gemeldeter Fehler |
| HardwareReadAhead-Unterläufe | 0; dieser Vorlauf ist für Live ausgeschaltet |
| Loopback-Discontinuities nach den ersten 100 ms | 0 |
| Wiederöffnen | Audio bitgleich, MIDI und Preset erhalten, WAV-Spur vorhanden |

Die anfängliche strenge Prüfung aller Loopback-Gerätepositionsdeltas war ungeeignet:
Der WDM-Zähler zeigt Sprünge, die nicht zur Aufnahmezeit passen und nicht mit
Data-Discontinuity-Flags einhergehen. Diese Rohwerte bleiben Diagnosewerte, keine
Behauptung über verlorene Audioframes. Zwei Flags im Anlauf lagen auf den ersten
Paketen vor dem Einspielen; im eigentlichen Spielabschnitt gab es keine weiteren.

10 ms ist der gemeldete Gerätepuffer, keine akustisch gemessene Keyboard-zu-Lautsprecher-
Gesamtlatenz. Der Test verwendet eingespeiste MIDI-Ereignisse über denselben internen
Pfad, keine physisch gedrückten Keyboardtasten. Er belegt weder jedes Preset/jedes VSTi
noch eine allgemeine Garantie gegen sämtliche hörbaren Knackser. Der persönliche
Hör-/Spieltest mit dem verwendeten Keyboard bleibt Teil der Betreiberabnahme.

Prüfprojekt: `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\Projekte\Live-VSTi-Abnahme-20261209.wbproj`
mit eigenem Assets-Ordner. Das Bild `DX7-Live-Wellenform-headless.png` im Testordner
wurde aus der tatsächlichen WPF-Spuransicht während dieses Tests gerendert.
Messprotokoll und TRX liegen zusätzlich unter `.tooling/live-vsti-20261209` bzw.
den `TestResults`-Verzeichnissen. Keine `main`-, Tag-, GitHub-Release- oder
`BUILD.json`-Freigabe.

## Nachtrag: Wiedergabeende

Normale Mehrspurwiedergabe endet am letzten Clip bzw. am gewählten Wiedergabebereich,
auch wenn ein MIDI-Instrument spielbereit ist. Der Cursor kehrt auf 0 zurück und
bleibt stehen. Nur ein eingeschalteter Loop wiederholt den Bereich. Eine laufende
Liveaufnahme darf weiterhin über das bisherige Clipende hinausgehen. Leere Projekte
starten keinen endlosen Transport. Regression: 497 Editor-Tests bestanden; reale
GUI-Bedienung wurde für diese kleine Korrektur nicht übernommen.

Auch der manuelle Stopp einer VSTi-Aufnahme setzt den sichtbaren und gespeicherten
Projektcursor jetzt sofort und nach dem asynchronen Aufnahmeabschluss auf 0.
Der nächste Audioimport über Öffnen/Audio einfügen beginnt dadurch am Projektanfang.
Der aufgenommene Clip behält seine ursprüngliche Startposition. Der manuelle Stopp
normaler Wiedergabe behält weiterhin die gewählte Position. Regression einschließlich
Aufnahmestopp → WAV-Import: 498 Editor-Tests, headless ohne Desktopübernahme.
