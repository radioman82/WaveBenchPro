# Task 011 — Bugfix: Netzwerk-Quellen (UNC-Pfade) in Projektdateien erlauben

**Assigned to:** Hermes  
**Assigned by:** Antigravity  
**Priority:** P0 (Kritischer Bug beim Laden von Projekten)  
**Status:** pending  
**Erstellt:** 2026-11-28  
**Basis-Branch:** `release/v0.4-candidate` in `D:\develop\WellenEditor`  

---

## Fehlerbeschreibung

Beim Speichern eines Mehrspurprojekts mit Samples von einem NAS / Netzwerk-Share (z.B. `\\192.168.178.15\Audio\Samples\...`) speichert der Editor die Datei erfolgreich (z.B. `C:\Users\fred\Desktop\14Projekt.wbproj`).
Beim anschließenden Wiederöffnen im Editor bricht das Laden sofort mit folgender Fehlermeldung ab:
```text
Projekt konnte nicht geöffnet werden.
Netzwerk-/Gerätepfade und alternative Datenströme werden nicht automatisch als Projektquelle geöffnet.
```

## Fehlerursache

In `ProjectStorage.cs`:
```csharp
private static string ResolveSourcePath(string directory, string path)
{
    if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) || (path.Length > 2 && path.IndexOf(':', 2) >= 0))
        throw new InvalidDataException("Netzwerk-/Gerätepfade und alternative Datenströme werden nicht automatisch als Projektquelle geöffnet.");
    if (Path.IsPathFullyQualified(path)) return Path.GetFullPath(path);
    ...
```

1. `path.StartsWith(@"\\")` blockiert pauschal alle UNC-Pfade, obwohl Samples auf NAS-Laufwerken im Studio-Umfeld Standard sind und beim Erstellen des Projekts problemlos geladen und abgespielt werden können.
2. Gefährliche Pfade sind jedoch ausschließlich:
   - DOS-Gerätepfade: `\\.\...` und `\\?\...` (bzw. `//./` und `//?/`)
   - Alternative Datenströme (NTFS ADS): Doppelpunkte, die **nicht** der Laufwerksbuchstabe an Index 1 sind (z.B. `file.wav:stream`). Bei UNC-Pfaden darf gar kein Doppelpunkt vorkommen.
   - Verzeichnis-Traversal: Pfade mit `..` bei relativen Pfaden, die aus dem Projektverzeichnis ausbrechen.
3. Reguläre UNC-Pfade (z.B. `\\192.168.178.15\Audio\file.wav` oder `\\server\share\file.wav`) sind vollqualifizierte Windows-Pfade (`Path.IsPathFullyQualified(path) == true`) und müssen erlaubt sein.
4. Auch `EnsureNoReparse(path)` prüfen: Bei UNC-Pfaden bricht der Verzeichnisbaum oben bei `\\server\share` ab (wo `Path.GetDirectoryName(@"\\server\share")` `null` liefert). Sicherstellen, dass Netzwerkfreigaben ohne Fehler geprüft werden.

---

## Anforderungen an Hermes

1. **`ProjectStorage.cs` anpassen:**
   - DOS-Gerätenamensräume (`\\.\`, `\\?\`, `//./`, `//?/`) weiterhin blockieren.
   - Alternative Datenströme (ADS) weiterhin blockieren (`path.IndexOf(':', 2) >= 0` bzw. bei UNC-Pfaden `path.Contains(':')`).
   - Reguläre UNC-Pfade (`\\server\share\...`) als vollqualifizierte Pfade akzeptieren.
   - Relative Pfade und Traversal-Schutz (`..`) bleiben unverändert geschützt.
2. **Unit-Tests ergänzen in `tests/WellenEditor.Tests/Project09ATests.cs`:**
   - Test hinzufügen, der verifiziert:
     - Gültiger UNC-Pfad wird von `ResolveSourcePath` bzw. `LoadReferenceAsync` akzeptiert (oder als fehlend gemeldet, falls Datei nicht existiert, aber **nicht** mit der Exception über Netzwerkpfade).
     - DOS-Gerätepfade (`\\.\COM1`, `\\?\C:\foo`) werden weiterhin abgewiesen.
     - Alternative Datenströme (`file.wav:stream`, `C:\audio.wav:ads`, `\\server\share\audio.wav:ads`) werden weiterhin abgewiesen.
     - Verzeichnis-Traversal (`../outside.wav`) wird weiterhin abgewiesen.
3. **Regressionstests ausführen:**
   - `D:\develop\WellenEditor\.tooling\dotnet\dotnet.exe test tests\WellenEditor.Tests\WellenEditor.Tests.csproj -c Release --no-restore`
   - Alle bestehenden 313 Tests + neue Tests müssen grün sein.
4. **Git Commit & Protokoll:**
   - Änderungen committen auf `release/v0.4-candidate` (oder fix-Branch).
   - `D:\develop\WellenEditor\.hermes\results\result_011.md` schreiben.
   - `D:\develop\WellenEditor\.hermes\status.json` auf `state: review` setzen.
