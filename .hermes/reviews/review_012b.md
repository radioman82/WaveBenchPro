# Review: Task 012B – Neue Audiodatei (Strg+N) & EditView-Aktivierung

**Status:** APPROVED  
**Reviewer:** Antigravity (Coordinator)  
**Datum:** 28.11.2026 17:55  
**Commit:** `19511ff`  

---

## 1. Überprüfte Anforderungen
1. **Menüpunkt „Neue Audiodatei“ (`Strg+N`)**:
   - `AudioDocument.CreateEmpty(channels, sampleRate, sourcePath)` implementiert.
   - Menüeintrag `Datei -> Neue Audiodatei` (`Strg+N`) in `MainWindow.xaml` eingebunden.
   - `NewDocument()` erzeugt `Unbenannt X.wav`, fügt es zu `openDocuments` hinzu, aktiviert es und schaltet direkt auf `EditView`.
2. **EditView-Aktivierung bei geladenem Projekt**:
   - Beim Umschalten auf `EditView` (`EditView_Click`): Wenn noch kein Dokument im Waveform-Editor aktiv ist (`document == null`), wird automatisch das in der Dateiliste selektierte bzw. das erste geladene Sample aktiviert und gerendert.
3. **Doppelklick auf Dateiliste (`FileList_MouseDoubleClick`)**:
   - Doppelklick auf ein Sample in der linken Spalte schaltet sofort in die `EditView` um und aktiviert die ausgewählte Datei zur direkten Bearbeitung.

---

## 2. Testergebnisse & Verifikation
- **Unit Tests:** `dotnet test tests\WellenEditor.Tests\WellenEditor.Tests.csproj -c Release --no-restore`
  - Ergebnis: **324 / 324 bestanden** (0 Fehler, 0 Warnungen).
- **Desktop-Build:**
  - Frisch publiziert nach `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe` (Standalone win-x64, 158 MB).
  - Alle 12 nativen Codec-DLLs und `examples/` sind einsatzbereit.
