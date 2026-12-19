# Antigravity ↔ Hermes Coordination Protocol v1

## Rollen

| Agent | Rolle | Darf Quellcode anfassen |
|---|---|---|
| **Antigravity** | Planer, Reviewer, Qualitätsprüfer | ❌ Nein |
| **Hermes** | Implementierer, Tester | ✅ Ja |

---

## Verzeichnisstruktur

```
D:\develop\WellenEditor\.hermes\
  status.json          ← Maschinenlesbarer Handshake (Antigravity schreibt, Hermes aktualisiert)
  PROTOCOL.md          ← Diese Datei
  tasks\
    task_001.md        ← Antigravity schreibt: Spec + Acceptance Criteria
    task_002.md
    ...
  results\
    result_001.md      ← Hermes schreibt: Was wurde getan, Tests, Git-Hash
    ...
  reviews\
    review_001.md      ← Antigravity schreibt: Review-Ergebnis (approved/rejected + nächster Task)
    ...
```

---

## Workflow-Zyklus

```
Antigravity                         Hermes
    │                                  │
    ├─ schreibt task_NNN.md            │
    ├─ setzt status.json state=pending │
    │                                  │
    │                 ◄────────────────┤ liest task_NNN.md
    │                                  ├─ setzt state=in_progress
    │                                  ├─ implementiert Änderungen
    │                                  ├─ führt dotnet build + test aus
    │                                  ├─ git commit
    │                                  ├─ schreibt result_NNN.md
    │                 ─────────────────► 
    │                                  ├─ setzt state=review
    │                                  │
    ├─ liest result_NNN.md             │
    ├─ liest git diff                  │
    ├─ prüft Acceptance Criteria       │
    ├─ schreibt review_NNN.md          │
    │                                  │
    │  APPROVED → schreibt task_N+1    │
    │  REJECTED → schreibt task_NNN v2 │
    └─────────────────────────────────►│
                                       └─ nächster Zyklus
```

---

## status.json Schema

```json
{
  "protocol_version": 1,
  "project": "WaveBenchPro",
  "repo": "D:\\develop\\WellenEditor",
  "coordinator": "antigravity",
  "implementer": "hermes",
  "current_task": "task_001",
  "state": "pending | in_progress | review | approved | rejected",
  "last_updated": "<ISO-8601>",
  "loop_count": 0,
  "notes": "Freitext für den jeweils anderen Agenten"
}
```

---

## result_NNN.md Format (Hermes schreibt)

```markdown
# Result NNN — <Titel>
**Task:** task_NNN  
**Status:** completed | partial | failed  
**Git Commit:** <hash>  
**Build:** OK | FAILED  
**Tests:** X passed, Y failed  

## Was wurde gemacht
...

## Dateien geändert
- `Foo.cs` — Zeilen X–Y: ...

## Test-Output (gekürzt)
\`\`\`
...
\`\`\`

## Offene Punkte / Einschränkungen
...
```

---

## review_NNN.md Format (Antigravity schreibt)

```markdown
# Review NNN — <Titel>
**Task:** task_NNN  
**Verdict:** APPROVED | REJECTED  
**Reviewed:** <ISO-8601>  

## Bewertung
...

## Nächster Schritt
- APPROVED: Nächster Task → task_N+1.md  
- REJECTED: Überarbeitung nötig → Grund + konkreter Fix
```

---

## Regeln

1. **Hermes berührt niemals** `status.json` Felder außer `state` und `last_updated`
2. **Antigravity schreibt niemals** in `D:\develop\WellenEditor\` Quelldateien direkt
3. Jeder Task bekommt eine eigene Nummer — keine Wiederverwendung
4. Bei Build-Fehler: Hermes schreibt `result_NNN.md` mit `Status: failed`, Antigravity entscheidet ob Retry oder Fix-Task
5. AGENTS.md des Repos gilt immer — kein GUI-Testing ohne explizite Freigabe
