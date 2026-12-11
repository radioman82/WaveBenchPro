# VSTi-Fenster beim ersten Klick: lokaler Testbuild

Status: VERIFIED_LOCAL / LOCAL_ONLY, keine öffentliche Freigabe.

## Änderung

Spuren werden bei der Auswahl weiterhin sofort markiert. Das native Laden für
das Live-Spiel läuft jedoch nicht mehr synchron im `PreviewMouseDown`-Ereignis.
`DeferredTrackActivation` wartet mit einem DispatcherTimer, bis die linke
Maustaste losgelassen ist. Bei schnellen Auswahlwechseln bleibt nur der letzte
Aufruf vorgemerkt. Vor dem Ausführen wird geprüft, ob die Spur noch ausgewählt
ist und zum aktuellen Projekt gehört und ob Wiedergabe oder Aufnahme die
Aktivierung inzwischen ausschließen.

Der VSTi-Button wählt seine Spur auch bei einem direkten bzw. Tastatur-Aufruf
aus. Beim Öffnen des Instrumentenfensters werden vorgemerkte Live-Aufrufe
verworfen, damit sie nicht während der modalen Fensterschleife anlaufen.
Explizites Aktivieren, Freigeben und Schließen der App räumt die Vormerkung auf.
Die bestehenden Korrekturen für Buchla und VSTi-Mehrfachauswahl bleiben enthalten.

## Prüfung

- 35 gezielte Release-Tests bestanden, 0 fehlgeschlagen:
  `DeferredTrackActivationTests`, `ContextWorkflowTests`,
  `Vst3StateInteropTests`, `Vst3EventAbiTests`, mit `BetaProfile=true`.
- Gedrückte Maustaste verhindert das Ausführen; nach Freigabe genau ein Aufruf.
- Schnelle Spurwechsel führen nur die jüngste Auswahl aus; Abbrechen verwirft
  vorgemerkte Arbeit.
- Ein einzelnes geroutetes Click-Ereignis auf dem tatsächlichen Sequencer-VSTi-
  Button wählt die richtige Spur, fordert genau einmal den Editor an und lässt
  keine vorgemerkte Live-Vorbereitung in die modale Schleife nachlaufen.
- Der reale DispatcherTimer führt seine Arbeit erst nach Rückkehr des Aufrufers
  aus; die Tests prüfen nicht nur eine synchrone Hilfsfunktion.
- Buchla Easel V mit bestehender Live-Instanz erneut zweimal über die echte
  Produktionsklasse geöffnet und geschlossen, Exit 0. Die Fensterprüfung lief
  auf einem separaten, nicht angezeigten Desktop ohne Audio-/MIDI-Geräteöffnung.

Der ursprüngliche sporadische physische Klickverlust wurde nicht mit echter
Mausbedienung reproduziert. Die auslösende synchrone Pluginvorbereitung im
MouseDown-Pfad ist entfernt und die neue Reihenfolge automatisiert geprüft.
Die sichtbare Erstklick-Abnahme und reale Audio-/MIDI-Abnahme stehen aus.

## Bereitstellung

`C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe`

Passende `WaveBench.Mcp.exe` im gleichen Ordner. Binärdateien werden vor und nach
dem Kopieren per SHA-256 verglichen und anschließend headless über MCP-
Initialisierung und `tools/list` geprüft. `BUILD.json` dokumentiert lokale
Quelländerungen, Buildzeit und Hashes. Kein zusätzlicher Desktop-Testordner;
Projekte und Audiodaten werden nicht ersetzt.

Lokale Belege: `.tooling/vsti-first-click-20261210`.
