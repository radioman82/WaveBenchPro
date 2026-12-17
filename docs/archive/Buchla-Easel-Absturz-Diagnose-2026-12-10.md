# Buchla Easel V: Absturz beim Öffnen des Instrumentenfensters

Nachtrag: Auf anschließenden Betreiberauftrag wurde die Korrektur in den
Produktionsdialog übernommen und als lokaler Testbuild gebaut. Siehe
[Buchla-Easel-Testbuild](Buchla-Easel-Testbuild-2026-12-10.md).
Der folgende Text dokumentiert die vorausgegangene Diagnose.

Stand: 10.12.2026. **Auslösender Hostablauf reproduziert; Diagnose LOCAL_ONLY.**
Keine Reparatur in den Produktivcode übernommen und keine neue EXE installiert.

## Ergebnis

Der kritische Ablauf ist die Kombination aus Busprüfung, bereits erzeugter
Live-Instanz und einer weiteren kurzlebigen Prüfinstanz beim Öffnen des Dialogs.
Der Dialog erstellt für jedes Instrument zunächst eine vollständige native
MultiOutSession, einschließlich Controller und Editor-View. Bei einem Instrument
mit nur einem Audio-Ausgangsbus wird diese Sitzung sofort zerstört; danach wird
die eigentliche Dialoginstanz über NAudio erzeugt.

Bei Buchla Easel V mit zuvor vorbereiteter Live-Instanz führt genau dieser Ablauf
im isolierten Test reproduzierbar zu einer nativen Zugriffsverletzung während
`ShowDialog` / `DispatchMessage`. Das Hinzufügen einer Spur allein benötigt diesen
Fensterpfad nicht und kann deshalb funktionieren.

Die Busprüfung allein und zwei NAudio-Instanzen allein haben in den unten
aufgeführten Kontrollversuchen funktioniert. Deshalb ist die Aussage
„Buchla unterstützt grundsätzlich keine zwei Instanzen“ nicht belegt.
Nachgewiesen ist der Fehler beim zusätzlichen Öffnen/Verwerfen der Prüfinstanz
in der konkreten Hostsequenz.

Quellstellen:

- `MainWindow.xaml.cs`, `ArmLiveTrackInstrument` ab Zeile 3916: `Inspect`, dann
  Erzeugung der spielbereiten NAudio-Instanz für Instrumente mit einem Ausgangsbus.
- `MainWindow.xaml.cs`, `OpenOrEditTrackInstrument` ab Zeile 3707:
  ein zweiter Instrumentendialog wird erstellt, während die Live-Instanz existiert.
- `VstPluginDialog.cs`, Zeilen 95–117: zusätzliche `OpenSession`, bei nur einem
  Ausgangsbus sofortiges `Dispose`, anschließend NAudio-Instanz und Editor-View.

## Messungen mit dem tatsächlich installierten Buchla

Plugin: Buchla Easel V, Version 1.13.2.5305, ein Audio-Ausgangsbus.
Testfenster wurden auf einem eigenen, nicht angezeigten Windows-Desktop geöffnet.
Keine Umschaltung des Betreiberdesktops, keine Eingabeübernahme und keine
Audio-/MIDI-Geräteöffnung. Die Gegenproben laufen jeweils in eigenen Prozessen.

| Versuch | Ergebnis |
| --- | --- |
| Unveränderter Dialog ohne zuvor erzeugte Live-Instanz | Zweimal geöffnet und geschlossen, Exit 0 |
| Nur vorangehende Busprüfung, danach unveränderter Dialog | Geöffnet und geschlossen, Exit 0 |
| NAudio-Instanz ohne vorangehende Busprüfung, danach unveränderter Dialog | Geöffnet und geschlossen, Exit 0 |
| Busprüfung + vorhandene NAudio-Live-Instanz + unveränderter Dialog | In mehreren unabhängigen Läufen Absturz, Exit `0xC0000005` |
| Gleicher Ablauf, Live-Instanz vor dem Dialog freigegeben | Geöffnet und geschlossen, Exit 0 |
| Gleicher Ablauf, zweite NAudio-Editorinstanz ohne zusätzliche rohe Prüfinstanz | Geöffnet und geschlossen, Exit 0 |
| Vollständige lokale Dialogkopie, einzige Verhaltensänderung: bekannte Busanzahl nutzen und bei einem Ausgangsbus die zusätzliche Prüfinstanz auslassen | Dreimal geöffnet und geschlossen, Exit 0, Live-Instanz bleibt vorhanden |

Die letzte Variante liegt ausschließlich im Diagnoseprojekt unter `.tooling`.
Die sichtbare Darstellung wurde nicht visuell abgenommen; erfolgreiche Aufrufe
und `ContentRendered` wurden über den tatsächlichen Windows/WPF-Fensterpfad geprüft.

## Nativer Fehler und Grenzen des Nachweises

Der Betreiberabsturz vom 10.12.2026 um 16:20:20 wird von Windows als
`0xC0000005` mit verwaltetem Stack über `OpenOrEditTrackInstrument`, `ShowDialog`
und `DispatchMessage` protokolliert. Die installierte EXE ist unverändert:
SHA-256 `92fda45078cb7287c7ac7860f4dff53df09414718d268ee864674decacb7f18f`.

Der isolierte Debugger erfasst im reproduzierten Test eine erste native
Zugriffsverletzung in `Buchla Easel V.vst3` bei Moduloffset `0x70b8f2`,
Lesezugriff auf Adresse `0x8`, Register `RAX = 0`. Anschließend endet der
Testprozess mit `0xC0000005`. Der erste native Fehlerort ist vom abschließenden
Windows-Fehleroffset des gebündelten Editorprozesses zu unterscheiden.

Die genaue interne Arturia-Funktion und die konkrete Lebensdauerverletzung
innerhalb des Plugins sind ohne dessen Symbole nicht bewiesen. Ein vollständiger
nativer Stack ließ sich mit dem vorhandenen DbgHelp nicht zuverlässig abwickeln;
der Dumpversuch schlug fehl. Aus den unzuverlässigen Folgeframes wird keine
Ursache abgeleitet. Die Diagnose stützt sich auf die kontrollierten A/B-Aufrufe
und den direkt erfassten Ausnahmeort.

## Abgeleitete Korrektur

Die Busanzahl wiederverwenden, statt beim Öffnen jedes Instrumentenfensters
erneut eine vollständige native Prüfinstanz zu erstellen und zu verwerfen.
Bei einem bekannten Instrument mit einem Ausgangsbus direkt den NAudio-Dialogpfad
verwenden. Bei echten Instrumenten mit mehreren Ausgangsbussen die benötigte
MultiOutSession behalten. Die separate Live-Instanz muss für diesen Ansatz im
erfolgreichen Vergleichstest nicht entfernt werden.

Vor einer allgemeinen Freigabe zusätzlich unbekannte Katalogeinträge, echte
Multi-Output-Instrumente und den Betrieb mit Live-Audio prüfen. Die drei
erfolgreichen Buchla-Aufrufe sind keine allgemeine Freigabe sämtlicher Plugins.

## Lokale Belege

Verzeichnis `.tooling/buchla-crash-20261210`:

- `operator-crash-events.json`: aktuelle Windows-Ereignisse des Editors.
- `Program.cs`, `Probe.csproj`, `run-private.py`: reproduzierbare isolierte Proben.
- `live-production-debug.log`: fehlschlagende unveränderte Produktionslogik
  mit angehängtem Debugger; der spätere erfolgreiche Lauf des korrigierten
  Produktionsdialogs liegt unter `../buchla-testexe-20261210/live-production-fixed.log`.
- `production.log`, `inspect-production.log`, `naudio-production.log`,
  `disposed-production.log`, `direct-production.log`: Kontrollversuche.
- `BuchlaProbePluginDialog.cs`, `cached-production.log`: vollständige Dialogkopie
  mit nur der experimentellen Prüfpfadänderung und drei erfolgreichen Aufrufen.
- `debug-private.py`, `live-production-native-stack.json`: direkt erfasste
  Ausnahme und Register; Folgeframes ausdrücklich nicht als belastbaren Stack lesen.
- `identities.json`: SHA-256 der EXE, des installierten Plugins und der Quellstände.
