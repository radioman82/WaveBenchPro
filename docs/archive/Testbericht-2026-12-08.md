# Test- und Arbeitsbericht — WaveBench Pro (08.12.2026)

Status: `MAIN_VERIFIED` (automatisierte Tests bestanden; Build lokal unter `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe` veröffentlicht; finale Hörabnahme des letzten 512-Frame-/Cursor-Builds steht für den nächsten Termin aus).

## 1. Heute umgesetzte & geprüfte Verbesserungen

### A. Projektliste, Projektwechsel & Bedienoberfläche
- **Leere Projektliste beim Start ([MainWindow.xaml.cs](file:///d:/develop/WellenEditor/MainWindow.xaml.cs)):** Liste startet leer und füllt sich durch Öffnen/Neu oder **↻**.
- **Stabile Reihenfolge & saubere Namen:** Entfernt das redundante `(Projekte)` aus dem Listeneintrag; angeklickte Projekte behalten ihre Position.
- **Direkte TrackView-Umschaltung & aktive Markierung ([MainWindow.xaml](file:///d:/develop/WellenEditor/MainWindow.xaml)):** Ein Klick auf ein Projekt lädt es direkt in der Mehrspuransicht; das aktive Projekt bleibt dauerhaft mit blauem Hintergrund und hellblauem Randbalken hervorgehoben.
- **Neues Projekt (`Neu`):** Fragt nach dem Projektnamen, legt eine eigene `.wbproj`-Datei an und fügt sie zusätzlich in die Liste ein, ohne das bestehende Projekt zu überschreiben.
- **Speichern-Button (`💾`):** Direkt in der oberen Symbolleiste (`Strg+S`) ergänzt.
- **Hellblaues Studio-Design & mehrfarbige Spuren:** Alle bisherigen grünen/türkisen Akzente (`App.xaml`, `WaveformView.cs`, `SequencerView.cs`, `RotaryKnob.cs`, `VstPluginDialog.cs`, `McpServerWindow.xaml`) auf Studio-Hellblau umgestellt; 6 deutlich unterscheidbare Spurfarben in der Multitrack View.
- **Vom Betreiber in der GUI abgenommen:** Projektwechsel, Umbenennen, Spur hinzufügen, Effekte, Speichern/Schließen/Wiederöffnen und **A12 Master-VST-Effekte** erfolgreich getestet.

### B. VSTi & Live-MIDI-Integration im Hauptfenster
- **MIDI-Keyboard zuerst ([VstPluginDialog.cs](file:///d:/develop/WellenEditor/VstPluginDialog.cs)):** Gefundene Keyboards stehen an Position 1; nach dem Schließen des VSTi-Fensters wird der gewählte Sound (`ResultState`) gesichert und die Spur automatisch scharfgeschaltet.
- **Ein-Stream-DAW-Architektur ([InteractiveVstPreview.cs](file:///d:/develop/WellenEditor/InteractiveVstPreview.cs), [MultitrackWaveProvider.cs](file:///d:/develop/WellenEditor/MultitrackWaveProvider.cs)):**
  - `DispatcherTimer` und doppelten Ringpuffer entfernt; direktes Audio-Thread-Rendering mit `IWaveProvider` + `IHardwareReadyWaveProvider` (umgeht die 185-ms-`HardwareReadAhead`-Vorpufferung).
  - Live-VSTi läuft beim Abspielen/Aufnehmen über `MultitrackWaveProvider.SetLiveOverlay(...)` im **selben** Audio-Stream zusammen mit vorhandenen WAV-Spuren (kein zweiter konkurrierender `WasapiOut`-Stream).
  - Transportleiste mit `🎹`-MIDI-Auswahl; `●` startet bei aktiver Instrumentenspur direkt die MIDI-Aufnahme zur laufenden Musik und rendert bei `■` auf die Spur.
  - **Letzter Fix (17:26 Uhr, Hörabnahme ausstehend):** `AudibleFrame` bei `liveOverlay` nicht mehr auf `window.End` festgeklemmt (Cursor läuft bei leerem Projekt/Aufnahme mit), `SubBlockFloats = 1024` (= 512 Stereo-Frames passend zur Plugin-`blockSize`) und `30 ms` `PollingSync`.

## 2. Automatisierte Testergebnisse (nach letzter Code-Änderung)
- **`WellenEditor.Tests`**: **466 / 466 bestanden** (0 fehlgeschlagen, 0 übersprungen), inkl.:
  - `InteractiveVstPreviewTests` (**6 / 6 bestanden**, inkl. echtem End-to-End-Test `Dx7LiveOverlay_WavePlusMidiRecording_ProducesAudioAndDisposesCleanly` mit `Arturia DX7 V.vst3` + WAV-Backing-Spur + MIDI-Aufnahme + Rendering).
- **`WaveBench.Mcp.Tests`**: **19 / 19 bestanden** (0 fehlgeschlagen, 0 übersprungen).
- **Gesamt**: **485 / 485 automatisierte Tests bestanden**.

## 3. Nächste Schritte für die nächste Sitzung (09.12.2026)
1. **VSTi-Aufnahme grundlegend verbessern (P0):**
   - **Aussetzer & Klangqualität beheben:** Bei Live-VSTi-Aufnahme mit vorhandenen WAV-Spuren treten weiterhin deutliche Aussetzer und schlechter Klang auf (Puffer-/Threading-Architektur für Live-VSTi im laufenden Stream überarbeiten, z. B. dedizierter Echtzeit-Audio-Ringpuffer / Lock-freiheit gegenüber UI & Plugin-Thread).
   - **Live-Wellenform während der Aufnahme:** Bisher erscheint die Wellenform erst nach dem Stoppen; während der Aufnahme soll die aufgenommene Spur live als wachsende Wellenform bzw. Vorschau mitgezeichnet werden.
2. Weiter mit **U04 / U05 Instrumenten-Rundlauf**, **A07 / P001-E1** und **A01–A06** gemäß [TODO-und-Testabnahme.md](TODO-und-Testabnahme.md).
