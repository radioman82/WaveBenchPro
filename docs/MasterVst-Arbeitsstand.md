# A12 Master-VST-Wiedergabe — verifizierter Arbeitsstand

**Stand:** 08.12.2026  
**Branch:** `codex/master-vst-live-2026-12-07`  
**Status:** Implementiert, lokal automatisiert verifiziert und kurzer manueller Hörtest vom Betreiber als sauber bestätigt; erweiterte A12-Abnahme offen.

## Umsetzung

- Die blockweise Projektwiedergabe bereitet Spurketten weiter vor, lässt aber die Mastereffekte beim Rendern der einzelnen Spuren aus. So werden Mastereffekte erst auf die Summe angewandt und nicht irrtümlich einzeln auf jede Spur.
- Jeder Wiedergabe-Renderer erzeugt eine eigene Masterkette aus dem gespeicherten Effektzustand. Native und VST3-Effekte laufen in der gespeicherten Reihenfolge. Bypass bleibt über `EffectiveMasterEffects` wirksam.
- Die VST3-Kette bleibt über Audioblöcke hinweg zustandsbehaftet. Bei Wiedergabestart oder Sprung zu einer späteren Cursorposition wird das Eingangssignal ab Projektanfang bis zum Cursor vorverarbeitet, damit ein zustandsbehafteter Mastereffekt denselben Verlauf erhält.
- Export verwendet weiter den bestehenden Premaster- und Master-Renderpass. Die neue Option `deferMaster` wird nur für die Wiedergabevorbereitung je Spur verwendet.
- Plugin- und Modulressourcen gehören dem Renderer und werden beim Schließen freigegeben. Ein unvollständiger Masterblock bricht die Wiedergabe mit einem Fehler ab; er wird nicht still übersprungen.

## Automatisierte Nachweise

`BlockVstTrackTests` enthält vier neue headless Produktionspfadprüfungen:

- `PreparedLivePlaybackProcessesMasterVstAfterTrackSumming`: ein Testeffekt begrenzt die Summe zweier Spuren; dadurch wird nachgewiesen, dass die Masterkette nach dem Summieren läuft.
- `PreparedLivePlaybackHonorsMasterBypass`: der globale Bypass lässt die Master-VST-Kette aus und erhält das unverarbeitete Summensignal.
- `PreparedLivePlaybackPreservesNativeAndVstMasterInsertOrder`: prüft beide Reihenfolgen mit einem nativen Gain und einem deterministischen VST-Testeffekt.
- `PreparedLivePlaybackPrimesStatefulMasterVstWhenStartingAtCursor`: ein zustandsbehafteter Testeffekt liefert denselben zweiten Block beim linearen Abspielen und beim Start am zweiten Block.

Lauf mit dem lokalen .NET 9 SDK:

- Editor: **470/470 bestanden** (08.12.2026).
- MCP: **19/19 bestanden**.
- `BlockVstTrackTests`: **14/14 bestanden**.

## Noch offene A12-Abnahme

- Der kurze TAL-Reverb-Hörtest wurde manuell als sauber bestätigt. Playback/Export-Parität, Plugin-Latenz und Tail, GUI-Parameteränderung während des Spielens sowie Langzeit-/Projektgrößenverhalten sind noch nicht systematisch abgenommen.
- Kurzer manueller Hörtest am aktuellen Master-VST-Signalweg: Betreiber meldet DHDL Demo.wav mit TAL Reverb 4 als sauber; Cursor- und Pegelanzeige ebenfalls in seiner Konfiguration bestätigt. Diese Rückmeldung ersetzt keine vollständige GUI-/Hardware-Matrix. Automatisierte Verifikation erfolgte headless.
- Liveverarbeitung schaltet die Offline-Latenzkompensation und Tail-Drain-Funktion des NAudio-Wrappers aus. Hardware-Latenz, Plugin-Latenzänderungen zur Laufzeit, Tail am Ende, Plugin-GUI/Parameteränderung während des Spielens und hörbare Playback/Export-Parität sind gesonderte Abnahmepunkte. Effektänderungen erfordern den bestehenden Neustart der vorbereiteten Wiedergabe.
- Beim Start an einem Cursor wird der Masterzustand vom Projektanfang aufgebaut. Das ist bei langen Projekten zusätzlicher Vorbereitungsaufwand und muss mit echten Projekten hinsichtlich Dauer/Abbruch gemessen werden.
- Der direkte `MultitrackWaveProvider` und der blockvorbereitete Wiedergabepfad müssen gemeinsam gegen reale Routing-/Fallback-Situationen geprüft werden; der unterstützte Master-VST-Pfad ist blockvorbereitet.

Keine Tags, Releases oder Änderungen an `main` wurden in diesem Arbeitsstand vorgenommen. Branch-Push und Remote-Verifikation stehen nach dem Commit noch aus.
