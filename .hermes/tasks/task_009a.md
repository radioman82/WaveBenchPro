# Task 09A — Fertigstellung: View-Persistenz, Tests, Commit

**Assigned to:** Hermes  
**Assigned by:** Antigravity  
**Priority:** P0 — Abschluss vor Task 10  
**Status:** pending  
**Erstellt:** 2026-11-28  
**Worktree:** `D:\develop\_worktrees\WB09-hermes`  
**Branch:** `hermes/09-nacharbeit`  

---

## Ausgangslage (von Antigravity geprüft)

Dein letzter Commit war `cd7fe1e` (Baseline-Fix: `using System.IO`).  
Danach hast du 3 Dateien geändert aber **nicht committed**:

| Datei | Was du geändert hast |
|---|---|
| `MultitrackProject.cs` | +13 Properties: SelectionStart/End, CursorPosition, VerticalZoom, ViewportStart/Frames, LoopPlaybackEnabled, LoopStartFrame, LoopFrameCount + Snapshot()-Kopie |
| `ProjectFileFormat.cs` | Version 3 eingeführt (LegacyVersion 2 lesbar), `View`-Record, `ValidateView()`, Manifest-Erweiterung |
| `ProjectStorage.cs` | `SaveAsync` schreibt View, `LoadReferenceAsync` liest View zurück, `ToManifestView()` Helper |

Die Änderungen sind **inhaltlich korrekt** — Antigravity hat den diff geprüft.

---

## Offene Punkte (alle im Worktree `D:\develop\_worktrees\WB09-hermes`)

### 1. xUnit-Tests ergänzen

Erstelle neue Testdatei `tests\WellenEditor.Tests\ProjectViewPersistenceTests.cs` mit:

```csharp
// Test A: View-Roundtrip — Felder werden nach Save/Load erhalten
// Setze SelectionStart=100, SelectionEnd=500, CursorPosition=200,
// VerticalZoom=2.0, ViewportStart=50, ViewportFrames=1000,
// LoopPlaybackEnabled=true, LoopStartFrame=100, LoopFrameCount=400
// Speichere Projekt, lade es neu — prüfe alle Felder exakt

// Test B: View-Defaults — ein v2-Projekt (kein View-Block) lädt sauber,
// alle View-Properties sind null/default (kein Crash)

// Test C: ValidateView rejects out-of-range — VerticalZoom=0.1 (< 0.25)
// soll InvalidDataException werfen
```

### 2. Tests ausführen

```powershell
cd D:\develop\_worktrees\WB09-hermes
dotnet test tests\WellenEditor.Tests\WellenEditor.Tests.csproj -c Release --no-restore
```

Erwartung: **≥ 295 bestanden** (deine 295 Baseline + neue Tests), 0 fehlgeschlagen.

### 3. Build prüfen

```powershell
dotnet build WellenEditor.csproj -c Release --no-restore
```

Muss: 0 Errors, 0 Warnings.

### 4. Git Commit erstellen

```powershell
cd D:\develop\_worktrees\WB09-hermes
git add -A
git commit -m "feat: persist View state (selection, cursor, zoom, viewport, loop) in .wbproj format v3 (#09A)"
```

### 5. Ergebnis-Datei schreiben

Schreibe `H:\Meine Ablage\Projekte\WaveBenchPro_Hermes_Ergebnis_09A_final.md` mit:
- Commit-Hash
- Build-Ergebnis (Exitcode)
- Test-Ergebnis (X bestanden, Dauer)
- Bestätigung: alle 4 offenen Punkte aus vorherigem 09A-Bericht erledigt
- Bekannte Einschränkungen

### 6. `.hermes\status.json` aktualisieren

```json
{
  "current_task": "task_009a",
  "state": "review",
  "notes": "09A fertig. Commit: <hash>. Tests: X bestanden."
}
```

---

## Definition of Done

- [ ] `ProjectViewPersistenceTests.cs` existiert mit ≥ 3 Tests
- [ ] `dotnet build` → 0 Errors, 0 Warnings
- [ ] `dotnet test` → ≥ 295 passed, 0 failed
- [ ] `git commit` auf `hermes/09-nacharbeit` mit obiger Message
- [ ] `WaveBenchPro_Hermes_Ergebnis_09A_final.md` in `H:\Meine Ablage\Projekte\`
- [ ] `status.json` auf `state: review` gesetzt

---

## Nicht in Scope

- Task 10 (Native Codecs) — kommt danach
- UI-Tests / Desktop-Automation — verboten per AGENTS.md  
- ASIO, MIDI, VSTi — nicht Teil dieses Projekts
