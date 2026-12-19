# Audit-Ergebnis: Task 011 — Bugfix: Netzwerk-Quellen (UNC-Pfade) in Projektdateien erlauben

**Datum:** 2026-11-28  
**Worktree:** `D:\develop\WellenEditor`  
**Branch:** `release/v0.4-candidate`  
**Commit:** `fa7ebf6`  

## 1. Status Zusammenfassung
- Der kritische Bug, der das Laden von Projekten mit UNC-Netzwerkpfaden blockierte, wurde behoben.
- Reguläre UNC-Pfade (`\\server\share\...`) werden nun korrekt als Projektquellen akzeptiert.
- Sicherheitsmechanismen gegen DOS-Gerätenamensräume und Alternative Datenströme (ADS) bleiben erhalten.
- `EnsureNoReparse` wurde angepasst, um bei UNC-Pfaden korrekt zu terminieren.

## 2. Implementierung
- `ProjectStorage.cs`: Die Methode `ResolveSourcePath` wurde umgeschrieben, um nur noch DOS-Gerätenamensräume (`\\.\`, `\\?\`, `//./`, `//?/`) und Alternative Datenströme (`path.IndexOf(':', 2) >= 0` oder `path.Contains(':')` bei UNC-Pfaden) abzulehnen. Reguläre UNC-Pfade (`path.StartsWith("\\")` und `Path.IsPathFullyQualified`) werden nun akzeptiert.
- `ProjectStorage.cs`: Die Methode `EnsureNoReparse` wurde um eine Abbruchbedingung für UNC-Wurzelpfade erweitert, um Endlosschleifen zu vermeiden (`Path.GetDirectoryName(root)` liefert `null`).

## 3. Tests
- **Unit-Tests (`tests/WellenEditor.Tests/Project09ATests.cs`):** Es wurden 4 neue Testfälle hinzugefügt und bestehende korrigiert, um die korrekte Behandlung von UNC-Pfaden, DOS-Gerätenamensräumen, Alternative Datenströmen und Verzeichnis-Traversal zu verifizieren.
  - `ValidUncSourceIsNotRejectedAsNetworkPath`: Verifiziert, dass gültige UNC-Pfade nicht mehr pauschal abgelehnt werden. (Erfolgreich, Fehlertyp korrigiert).
  - `DosDeviceNamespaceIsRejected`: Verifiziert, dass DOS-Gerätepfade weiterhin abgelehnt werden. (Erfolgreich).
  - `AlternateDataStreamsAreRejected`: Verifiziert, dass Alternative Datenströme weiterhin abgelehnt werden. (Erfolgreich).
  - `TraversalViaDotDotIsStillRejected`: Verifiziert, dass Verzeichnis-Traversal (`../`) weiterhin abgelehnt wird. (Erfolgreich).
- **Regressionstests:** `dotnet test tests/WellenEditor.Tests/WellenEditor.Tests.csproj -c Release --no-restore` führte zu **324/324 bestandenen Tests, 0 Fehler**. Dies beinhaltet die 313 Basistests plus die 11 neuen Tests, die alle erfolgreich durchliefen.

## 4. DoD-Check
- [x] `ProjectStorage.cs` anpassen (UNC-Pfade erlauben, DOS/ADS blockieren)
- [x] `EnsureNoReparse` UNC-kompatibel machen
- [x] Unit-Tests ergänzen
- [x] Regressionstests erfolgreich ausführen (324/324)
- [x] Git Commit auf `release/v0.4-candidate`
- [x] `D:\develop\WellenEditor\.hermes\results\result_011.md` schreiben
- [ ] `D:\develop\WellenEditor\.hermes\status.json` auf `state: review` setzen (Noch zu tun)
