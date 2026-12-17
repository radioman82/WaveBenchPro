# VSTi-Fensterabstürze — Diagnose vom 10.12.2026

Nachtrag: Für **Buchla Easel V** ist der auslösende Hostablauf inzwischen durch
isolierte A/B-Fensteraufrufe reproduziert. Siehe
[Buchla-Easel-Absturz-Diagnose](Buchla-Easel-Absturz-Diagnose-2026-12-10.md).
Die folgenden Angaben beschreiben den früheren allgemeinen Ermittlungsstand.

Status: **Fehler bestätigt, konkrete Ursache noch nicht bewiesen; keine Reparatur freigegeben.**
Bezug: U10 in [To-do/Testabnahme](TODO-und-Testabnahme.md).

## Betreiberbefund

Betroffen gemeldet: SEM V2, Synclavier V, OP-Xa V, MiniBrute V, Matrix-12 V2,
DX7 V und Buchla Easel V. Im Mehrspurprojekt wird „VSTi“ gedrückt; die native
Instrumentenoberfläche erscheint nicht, die App beendet sich ohne Fehlermeldung.
Mehrere Instrumente funktionierten laut Betreiber am Vortag. Diesen Ablauf als
Regression behandeln, nicht sieben Instrumente pauschal als inkompatibel ausmustern.

## Tatsächlich geprüft

- Application-Error-, .NET-Runtime- und WER-Ereignisse der letzten 24 Stunden ausgelesen.
- Zehn passende Application-Error-Ereignisse am 10.12. zwischen 11:24:57 und 11:44:42
  (Europe/Berlin): jedes Mal `0xc0000005` und Offset `0x218d94` im Modul WaveBenchPro.exe.
- Betroffener Anwendungspfad: `Desktop\WaveBench Pro v0.4 Test\Samplebibliothek-Test-20261210\WaveBenchPro.exe`.
  Dessen bekannter Build ist Quellcommit `5a59658326da17e0583ef805cfb70778d92132a3`,
  Version 0.6.2.0, SHA-256 `3355ef44b99201697cdcd235aa9519ef11af8030a3eb967e91eead43ff840ad7`.
- Verwaltete Aufrufkette: Spurknopf → `OpenOrEditTrackInstrument` → `ShowDialog` →
  WPF `DispatchMessage`. Das grenzt den Fehler auf den nativen Fenster-/Nachrichtenpfad
  ein; es ist keine normale abgefangene Import-/Bibliotheksfehlermeldung.
- Die Windows-Ereignisse belegen noch nicht die konkrete Zuordnung jedes Absturzes
  zu einem Instrument. Ein vorhandener WER-Bericht führt Matrix-12 V2 und dessen
  Prozessor-DLL als geladene Module auf.
- `crash.log` wurde zuletzt am 08.12. geändert; es enthält diese aktuellen nativen
  Abstürze nicht. Die vorhandenen verwalteten Fehlerdialoge erreichen den nativen
  Abbruch offenbar nicht. Deshalb kann der Editor ohne eigene Meldung verschwinden.
- Im betrachteten Vortagsfenster gibt es außerdem ältere, anders signierte Abstürze
  im AMD-Modul `atidxx64.dll` (`0x3be36`) sowie einen MCP-Absturz mit `0x218d94`.
  Diese älteren Signaturen nicht mit der aktuellen Serie gleichsetzen; eine alleinige
  Treiberursache oder eine alleinige Ursache der heutigen Änderungen ist nicht bewiesen.

Rohbelege bleiben lokal unter `.tooling/vsti-crash-20261210/windows-events.json` und
`wer-reports.json`. Die gefundenen WER-Archive enthalten Report.wer, keine dort
aufbewahrten Dumps. Es wurden weder Treiber noch Plugins geändert.

## Quellvergleich seit der öffentlichen 0.6.2

Der VSTi-Fensterhost läuft weiterhin im Editorprozess. Die isolierten MCP-Renderworker
schützen diesen interaktiven Fensterpfad nicht. Ein nativer Fehler kann damit den
gesamten Editor einschließlich ungesicherter Arbeit beenden.

`VstEditorHost.cs` ist gegenüber dem öffentlichen Release unverändert. Auch die
Bibliothekserweiterung ändert `OpenOrEditTrackInstrument` und den nativen Fensterhost
nicht. Daraus folgt noch nicht, dass andere Laufzeitzustände keinen Einfluss haben.

Eine relevante spätere Änderung ist Commit `88b804a`: Beim Vorbereiten der spielbaren
Spur wird jetzt zunächst `Vst3MultiOutRenderer.Inspect` verwendet und gegebenenfalls
der Mehrfachausgang-Host gewählt; zusätzlich wurde die Zustandssicherung erweitert.
`Inspect` öffnet eine native Sitzung einschließlich View-Erzeugung und verwirft diese
wieder. Anschließend kann die reguläre Instrumenteninstanz bzw. ein Dialog geöffnet
werden. Zu prüfen sind deshalb insbesondere doppelte Instanzen, Lebensdauer von
nativen Views/Host-Callbacks und gleichzeitiger Live-/Dialogbetrieb.
Das ist ein konkreter Prüfpfad, **kein Nachweis, dass dieser Commit die Ursache ist**.
MIDI-Ereignisformat-Korrekturen nicht pauschal zurücknehmen.

## Konsequenz für die bisherigen Tests

Die grünen Editor-/MCP-Suiten und Paketprüfungen deckten Projektmedien, Rendering,
Speichern und Wiederöffnen ab. Sie öffneten nicht die Originaloberflächen aller
gemeldeten Plugins über den Spurknopf. Die früher ausdrücklich offene visuelle/native
Abnahme hat hier einen echten Fehler aufgedeckt; die Testzahlen belegen diesen
Fensterpfad nicht.

Nächster gezielter Nachweis: ein betroffenes Instrument mit gesichertem Testprojekt
und eindeutigem Build vergleichen — ohne/mit scharfgeschalteter Live-Spur, Öffnen aus
Instrumentenliste gegenüber Spurknopf, erster gegenüber erneutem Aufruf. Native
Crashursache anschließend mit verwertbarem Dump/Stack bestimmen. Separate Prozesse
für riskante Proben verwenden; bestehende Projekte und MCP-Verbindungen nicht beenden.
Eine sichtbare Desktop-/Fokusübernahme ist für diesen Auftrag nicht autorisiert und
wurde nicht durchgeführt. Keine reparierte EXE und keine allgemeine Pluginfreigabe behauptet.
