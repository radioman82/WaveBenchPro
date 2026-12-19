# Task 010 — Native Codecs: libsndfile, LAME, mpg123 (Windows x64 Build)

**Assigned to:** Hermes  
**Assigned by:** Antigravity  
**Priority:** P1 — nach 09A-Abschluss  
**Status:** pending  
**Erstellt:** 2026-11-28  
**Quelle:** `H:\Meine Ablage\Projekte\WaveBenchPro_Arbeitsauftrag_10.md`  

---

## Vorbedingung

**09A wird parallel durch eine externe KI abgeschlossen** — kein Warten nötig.  
Basis für Task 10: **Commit `e68315e`** (`main`, nicht `hermes/09-nacharbeit`).  
Neuen Branch `hermes/10-codecs` und eigenen Worktree `D:\develop\_worktrees\WB10-codecs` anlegen.  
Keine Abhängigkeit von 09A-Änderungen annehmen — 09A berührt nur Projektspeicher, Task 10 betrifft native DLLs.

---

## Ziel

Vollständig nachvollziehbare Windows-x64-Builds der nativen Audio-Codec-DLLs,  
die WaveBenchPro benötigt. Keine unbekannten vorgefertigten Binaries.

---

## Wichtige Leitplanken für Hermes (Host-Sicherheit & Tooling)

> [!IMPORTANT]
> **Keine Toolchain-Installationen:** Auf diesem Host sind weder `cmake.exe` noch `cl.exe` / C++-Compiler im Standard-Pfad installiert. Führe **keine** Admin-Installationen, SDK-Downloads oder globalen Setup-Skripte aus!
>
> **Vorhandene DLLs nutzen:** Die 13 benötigten, auditierten Windows-x64-DLLs liegen bereits fertig vor unter:  
> `D:\develop\WellenEditor\.tooling\native08e\marked-sndfile-sidecar\`  
> (Inklusive `BUILD.json` mit allen Prüfsummen, Quell-Commits und Lizenzen aus Audit 08E).
>
> **Dein primärer Fokus in Task 10:**
> 1. Nutze das vorhandene Sidecar-Paket als verifizierte Basis.
> 2. Verifiziere die SHA-256-Hashes und ABI der 13 DLLs (`sndfile.dll`, `FLAC.dll`, `libmp3lame.dll`, `mpg123.dll`, `opus.dll`, `vorbis*.dll`, `ogg.dll`).
> 3. Binde sie für das Vollprofil im Entwicklungsbranch ein (neben die EXE / Output-Verzeichnis). Das Beta-Profil bleibt unverändert schlank ohne Codecs.
> 4. Dokumentiere das reproduzierbare Build-Skript (`Build-NativeCodecs.ps1`) rein deklarativ als Referenz für spätere CI-Builds.
> 5. Aktualisiere `NativeDependencies.json` und `THIRD-PARTY-NOTICES.md`.
> 6. Führe die xUnit-Regressionstests und Codec-Ladetests durch.

---

## Schritt 1 — Inventar & Hashes prüfen (aus Audit 08E)

Bestimme aus tatsächlichen Projektdateien welche DLLs wirklich gebraucht werden:
- Referenz Audit 08E: `sndfile.dll`, `libmp3lame.dll`/`libmp3lame.64.dll`, `mpg123.dll`/`out123.dll`/`syn123.dll`, `FLAC.dll`, `ogg.dll`, `vorbis.dll`/`vorbisenc.dll`/`vorbisfile.dll`, `opus.dll`
- Referenz Audit 08F: 13 ausgeschlossene Namen — klären ob aktuell noch ausgeschlossen
- Ergebnis: `NativeDependencies_10.json` mit `{"dll": "...", "needed": true/false, "reason": "..."}`

## Schritt 2 — Build-Skript & Herkunftsnachweis dokumentieren

Erstelle das PowerShell-Skript `scripts\Build-NativeCodecs.ps1`:
- Dokumentiert die Upstream-Quellen, festen Release-Tags und SHA-256-Prüfsummen der Quellarchive.
- Beinhaltet die CMake-/vcpkg-Befehle als reproduzierbare Build-Anleitung für CI-Umgebungen.
- Auf der aktuellen Entwicklungsmaschine: Da keine C++-Buildwerkzeuge installiert sind, bricht das Skript sauber mit einer Meldung über fehlende lokale C++-Toolchain ab und verweist auf die verifizierten DLLs in `marked-sndfile-sidecar`.
- Output-Manifest: `artifacts\native-codecs\manifest.json` dokumentiert die 13 DLLs mit SHA-256, Version und Lizenz (LGPL/BSD).

## Schritt 3 — Integration

Nur im Branch `hermes/10-codecs` (neuer Worktree `D:\develop\_worktrees\WB10-codecs`):
- DLLs in Build-Output einbinden
- Vollprofil aktiviert, Beta-Profil bleibt ohne native Codecs
- `NativeDependencies.json` und `THIRD-PARTY-NOTICES.md` aktualisieren

## Schritt 4 — Tests

```powershell
dotnet test -c Release --no-restore
# Mindestens: alle Basis-Tests bestanden + neue Codec-Tests
```

Synthetische Fixtures: WAV, FLAC, Ogg/Vorbis, MP3 — Mono/Stereo, mehrere Sample-Rates

## Schritt 5 — Übergabe

- Commit auf `hermes/10-codecs`
- Ergebnis: `H:\Meine Ablage\Projekte\WaveBenchPro_Audit_Ergebnis_10_Hermes.md`
- `.hermes\status.json` → `state: review`

---

## Definition of Done

- [ ] `NativeDependencies_10.json` vollständig
- [ ] `Build-NativeCodecs.ps1` lauffähig + reproduzierbarer zweiter Build
- [ ] `dotnet build` → 0 Errors
- [ ] `dotnet test` → ≥ Baseline passed, 0 failed
- [ ] `WaveBenchPro_Audit_Ergebnis_10_Hermes.md` geschrieben
- [ ] `status.json` → `state: review`

---

## Nicht in Scope

- 09A-UI-Nacharbeit (separater Branch)
- ASIO-Leak, Full Duplex, RF64/BWF
- MCP/KI-Integration
- Öffentliche Beta-Freigabe
- Merge in `main` ohne explizite Freigabe durch Eigentümer
