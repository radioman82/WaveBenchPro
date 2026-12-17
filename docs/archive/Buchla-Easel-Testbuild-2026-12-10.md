# Buchla Easel V: korrigierter lokaler Testbuild

Status: VERIFIED_LOCAL / LOCAL_ONLY, keine öffentliche Freigabe.

Die zuvor isoliert geprüfte Korrektur ist jetzt in `VstPluginDialog` übernommen.
Der Instrumentendialog nutzt `Vst3MultiOutRenderer.Inspect` und dessen vorhandenen
Cache. Für Instrumente mit einem Ausgangsbus wird keine zusätzliche rohe
MultiOutSession nur zur Busprüfung erstellt und sofort verworfen. Für Instrumente
mit mehreren Ausgangsbussen wird weiterhin eine MultiOutSession gehalten.

Die Änderungen an VSTi-Mehrfachauswahl und „Alle hinzufügen“ bleiben enthalten.

## Prüfung

- Echte Produktionsklasse `VstPluginDialog`, ohne experimentelle Dialogkopie:
  Buchla Easel V 1.13.2.5305 mit vorbereiteter, weiterhin vorhandener Live-Instanz
  dreimal geöffnet und geschlossen. `ContentRendered` wurde jedes Mal erreicht;
  Testprozess beendet sich mit Exit 0 statt `0xC0000005`.
- Erster Dialogaufruf ohne vorbereitete Live-Instanz und ohne bereits gefüllten
  Buscache, danach erneuter Aufruf: zweimal geöffnet und geschlossen, Exit 0.
- 31 gezielte Release-Tests bestanden, 0 fehlgeschlagen: `ContextWorkflowTests`,
  `Vst3StateInteropTests`, `Vst3EventAbiTests`, jeweils `BetaProfile=true`.
- Die nativen Fensterprüfungen liefen auf einem separaten, nicht angezeigten
  Desktop, ohne Übernahme von Fokus/Eingabegeräten und ohne Audioausgabe.
- Beide tatsächlich installierten EXE-Dateien anschließend headless gestartet:
  MCP-Initialisierung und `tools/list` mit jeweils 33 Werkzeugen erfolgreich,
  beide Prozesse regulär mit Exit 0 beendet.

Visuelle Abnahme, reale Live-Audio-/MIDI-Abnahme und Fensterabnahme echter
Multi-Output-Instrumente stehen weiterhin aus. Die Ergebnisse sind keine
allgemeine Freigabe aller installierten Plugins.

## Bereitstellung

`C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe`

Version 0.6.2, lokaler Entwicklungsbuild. `WaveBench.Mcp.exe` wird passend dazu
gebaut. Binärdateien werden vor und nach dem Kopieren per SHA-256 verglichen;
`BUILD.json` enthält Hashes und den tatsächlichen lokalen Quellstand einschließlich
uncommitteter Änderungen. Keine Veröffentlichung, kein Tag und keine neue
Desktop-Testkopie. Projekte und Audiodaten werden nicht ersetzt.

Build- und Prüfbelege: `.tooling/buchla-testexe-20261210`.
