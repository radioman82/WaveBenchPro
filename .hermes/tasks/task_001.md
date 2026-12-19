# Task 001 — VST3 Crash Guard: Structured Exception Handler

**Assigned to:** Hermes  
**Assigned by:** Antigravity  
**Priority:** P0 — Stabilitätskritisch  
**Status:** pending  
**Created:** 2026-11-28  

---

## Kontext

WaveBenchPro lädt VST3-Plugins in-process (selber Prozess wie das UI). Ein abstürzender VST3-Plugin
(Access Violation, Stack Overflow, unhandled native Exception) reißt aktuell den gesamten Host mit runter.
Es gibt keinen Schutzring zwischen Plugin-Code und dem WPF-UI-Thread.

Betroffene Dateien (nach Analyse):
- `BlockVstTrackRenderer.cs` — Render-Loop ruft Plugin auf
- `VstEditorHost.cs` — Editor-Fenster-Lifecycle, öffnet/schließt Plugin-GUI  
- `VstCacheLease.cs` — Lease-Verwaltung
- `Vst3EffectCatalog.cs` — Scan beim Start
- `TrackEffects.cs` — Effect-Chain-Verwaltung
- `NativeEffects.cs` — P/Invoke-Ebene zu VST3

---

## Ziel

Alle VST3-Aufrufstellen in eine strukturierte Fehlerbehandlung einwickeln, sodass:
1. Ein crashendes Plugin den Host **nicht** beendet
2. Beim Crash der betroffene Track/Plugin **deaktiviert** wird (Status: `faulted`)
3. Der Benutzer eine klare Fehlermeldung erhält (Messagebox oder StatusBar-Eintrag)
4. Der Rest der Timeline **weiterläuft**

---

## Konkrete Anforderungen

### A — `BlockVstTrackRenderer.cs`
- Render-Aufruf in `try { ... } catch (Exception ex)` wrappen
- Zusätzlich `RuntimeHelpers.EnsureSufficientExecutionStack()` vor VST3-Aufruf
- Bei Exception: Track stumm schalten (Silence-Output), `IsFaulted = true` setzen, Exception loggen

### B — `VstEditorHost.cs`  
- `OpenEditor()` und `CloseEditor()` in try/catch wrappen
- Bei Exception: Fenster schließen (falls offen), Fehlermeldung in MainWindow StatusBar schreiben
- Kein Re-throw nach Log — UI muss stabil bleiben

### C — `Vst3EffectCatalog.cs`
- Scan-Schleife: jedes Plugin einzeln in try/catch — ein Bad Plugin bricht nicht den ganzen Scan ab
- Bad Plugins → Liste `FailedPlugins` mit Pfad + Exception-Message

### D — Neues Interface `IVstFaultReporter`
- Ein simples Interface: `void ReportFault(string pluginPath, Exception ex)`
- `MainWindow` implementiert es: schreibt in StatusBar + optional in `D:\develop\WellenEditor\artifacts\vst_faults.log`
- Alle VST-Klassen erhalten eine optionale `IVstFaultReporter?` Referenz (Constructor Injection, nullable)

---

## Definition of Done

- [ ] `BlockVstTrackRenderer.cs` hat try/catch um alle `IPlugin.Process()`-Aufrufe
- [ ] `VstEditorHost.cs` hat try/catch um Open/Close
- [ ] `Vst3EffectCatalog.cs` isoliert jeden Scan-Versuch
- [ ] `IVstFaultReporter` Interface existiert
- [ ] `MainWindow` implementiert `IVstFaultReporter`
- [ ] `dotnet build` fehlerfrei (Release-Konfiguration)
- [ ] Alle bestehenden xUnit-Tests weiterhin grün
- [ ] Git Commit mit Message: `fix: VST3 crash guard - structured exception handler (#task001)`

---

## Nicht in Scope

- MIDI, VSTi, ASIO — alles außer VST3 Effects ignorieren
- Keine Out-of-Process Plugin-Sandbox (zu komplex für diesen Task)
- Keine UI-Redesigns

---

## Akzeptanztest (Hermes führt aus)

```powershell
cd D:\develop\WellenEditor
dotnet build -c Release --no-restore 2>&1 | Select-String "error|warning" | head -20
dotnet test --no-build -c Release 2>&1 | tail -20
```

## Ergebnis-Datei

Bitte nach Fertigstellung schreiben: `.hermes\results\result_001.md`  
Format: siehe `.hermes\PROTOCOL.md`
