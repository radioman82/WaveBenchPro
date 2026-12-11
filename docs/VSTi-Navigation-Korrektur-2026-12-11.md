# VSTi, Notenstopp und Navigation – lokaler Testbuild 11.12.2026

Status: LOCAL_ONLY; Betreiberabnahme an der Audiohardware offen. Keine öffentliche Veröffentlichung.

## Absturz und Dauerton

Der Windows-Dump `WaveBenchPro.exe.8776.dmp` vom 11.12.2026 enthält Stage-73 V.
Das zugehörige .NET-Ereignis zeigt den nativen Abbruch in `IAudioProcessor.Process`
über `Vst3MidiInstrument.Read` und `InteractiveVstPreview.Read` auf dem WASAPI-Thread.
Das unterscheidet sich vom früheren Buchla-Fenster-/Lebensdauerfehler.

Der Fehler wurde auf einem separaten, nicht angezeigten Windows-Desktop mit dem
installierten Stage-73 V reproduziert: Fensteraufbau ohne Audiopulls erfolgreich,
mit anschließender Live-Verarbeitung nativer Abbruch `0xC0000005`. Der vorhandene
NAudio-MIDI-Pfad arbeitet im Offline-Prozessmodus; der alternative vorhandene
Bus-Host stellt Echtzeitmodus und eigene Ereignis-/Parameterpuffer bereit.

Stage-73 V verwendet nun beim Öffnen, Mithören und Aufnehmen diesen bereits für
Multi-Out-Instrumente vorhandenen Echtzeit-Host. Modulpfad statt veränderbarer
Spurnamen entscheidet über die Kompatibilitätsregel. Andere Instrumente behalten
ihren bisherigen Host. Das V3ST-Zustandsformat bleibt kompatibel. Die einzelne
plugininterne Absturzursache bzw. der entscheidende Unterschied der beiden Hosts
ist ohne Pluginsymbole nicht abschließend bestimmt; der gezielte Hostwechsel wurde
am reproduzierten Ablauf geprüft. Daraus folgt keine Freigabe sämtlicher Plugins.

Zusätzlich fehlte beim Transport-Stopp ein verlässlicher Notenstopp. Der bisherige
Live-Wrapper schickte lediglich CC120, das ein Instrument ignorieren kann. Jetzt
verwirft Panic die bisherige MIDI-Warteschlange, löst Sustain auf allen Kanälen und
ruft den direkten Instrumenten-Notenstopp unter der Render-Sperre auf. Stop beendet
gehaltene Noten, bevor das normale Mithören wieder startet; neue Noten bleiben spielbar.

## Linke Spalten und Zoom

- Eingeklappte Projekte/Dateien hinterlassen jeweils einen sichtbaren beschrifteten
  Reiter. Ein Klick öffnet die betreffende Spalte wieder. Auch beide Spalten können
  zusammen eingeklappt und unabhängig wieder geöffnet werden.
- Im EditView bleibt die Projektspalte ausgeblendet. Der Dateireiter funktioniert dort ebenfalls.
- Rechts an der Mehrspuransicht steht dauerhaft eine vertikale Bildlaufleiste.
  Darüber/darunter liegen größere `+`, `−` und Zurücksetzen für die Spurhöhe.
- Die horizontale Zoomgruppe unten verwendet ebenfalls größere Zeichen und Klickflächen.

## Lokale Prüfung

- 591 xUnit-Tests, einschließlich Modulrouting und Panic mit gehaltenen sowie noch
  wartenden Noten; endgültiges Ergebnis siehe BUILD.json und Testprotokoll.
- Direkter Produktionspfad: Stage-73 V → Buchla Easel V → DX7 V → Stage-73 V;
  je zweimal echte native Editorfenster geöffnet/geschlossen, MIDI-Noten gerendert,
  Zustand übernommen und Mithören nach dem Schließen geprüft.
- Zwei Aufnahmen nacheinander (Stage-73 und Buchla), WAV und editierbare MIDI-Noten
  in derselben Projektdatei gespeichert und wieder geöffnet; Klangzustände erhalten.
- Wiederöffnung beider Spalten wiederholt über die tatsächlichen Reiter-Clickpfade;
  vertikales Scrollen sowie Plus/Minus geprüft; helle und dunkle Ansicht gerendert.
- Audio im Testspeicher; MIDI-Eingang kurz geöffnet/freigegeben. Keine Maus-, Fokus-
  oder Desktopübernahme. Kein Hörvergleich über die physische Audioausgabe und keine
  vollständige Abnahme aller Plugins, Geräte und DPI-Stufen.
- Zusätzlich die tatsächlich gebündelte EXE mit dem gespeicherten Testprojekt
  gestartet: per direkter UI-Automation im privaten Desktop Stage-73 → Buchla →
  Stage-73 geöffnet/geschlossen und die Anwendung regulär beendet (Exit 0).
  Vor jedem Aufruf die Mehrspuransicht explizit gewählt. Die konfigurierte
  Audioausgabe wurde dabei kurz geöffnet, ohne neue Testnoten einzuspielen.
  Frühere UIA-Versuche scheiterten an der Erkennung untergeordneter Dialogfenster
  bzw. der Ansichtsauswahl; der korrigierte Testlauf ist `published-ui.log`.

Messungen und isolierte Testprogramme: `.tooling/vsti-navigation-fix-20261211`.
Die zuvor gemeldete konkrete Situation mit blockiertem Schließen ist nicht exakt
rekonstruierbar; die getesteten Aufnahme-/Wechsel-/Schließabläufe sind im Protokoll dokumentiert.
