# Task 013 — WaveBench MCP-Server (Autonome KI-Musikproduktion & Hit-Arrangement)

**Assigned to:** Hermes  
**Assigned by:** Antigravity  
**Priority:** P1 (Neues Feature: KI-gestützte Musikproduktion per Model Context Protocol)  
**Status:** pending  
**Erstellt:** 2026-11-28  
**Basis-Branch:** `release/v0.4-candidate` in `D:\develop\WellenEditor`  
**Dotnet SDK Pfad:** `D:\develop\WellenEditor\.tooling\dotnet\dotnet.exe`  

---

## Ziel & Vision

Eine leichtgewichtige, performante Konsolenanwendung `WaveBench.Mcp.exe` (im selben Repository / Projektmappe), die das **Model Context Protocol (MCP)** über `stdio` (JSON-RPC 2.0) implementiert.

Jede KI (Hermes, Claude Desktop, Antigravity, 9router usw.) kann sich als MCP-Client verbinden und WaveBench Pro wie ein professioneller Musikproduzent fernsteuern:
- Sample-Libraries (auch auf NAS/UNC-Pfaden `\\192.168.178.15\...`) scannen und analysieren.
- Neue Mehrspurprojekte anlegen (BPM, Taktart, Samplerate).
- Tracks anlegen (Drums, Bass, Chords, Vocals, Leads).
- Clips taktgenau platzieren (z.B. Bar 1, Bar 5, Drop bei Bar 17) inklusive Timestretch / DurationScale.
- Mixer & Effekte einstellen (Lautstärke, Panning, EQ-Filter, Dynamik).
- Fertige Hits als WAV, FLAC oder MP3 exportieren – und als `.wbproj` speichern, sodass Fred das Arrangement direkt in der WaveBench Pro GUI öffnen und weiterbearbeiten kann.

---

## Technische Architektur

1. **Projekt:**
   - Neues Projekt `WaveBench.Mcp` (C# .NET 9 Console Application) in der Projektmappe `WellenEditor.sln` (oder neben `WellenEditor.csproj`).
   - Referenziert `WellenEditor.csproj` (Headless-Kernelemente: `MultitrackProject`, `AudioDocument`, `ProjectStorage`, `Mixer`, `NativeEffects`, etc. – **ohne** UI/WPF-Abhängigkeiten).
2. **Protokoll (MCP Standard über `stdio`):**
   - Liest Zeilenweise JSON-RPC von `Console.In`, schreibt Antworten auf `Console.Out`.
   - Logging ausschließlich auf `Console.Error` (stderr), damit stdio sauber bleibt!
   - Unterstützt:
     - `initialize` (MCP Handshake: protocolVersion "2024-11-05", capabilities.tools)
     - `notifications/initialized`
     - `tools/list`
     - `tools/call`

---

## MCP-Tools im Server

Folgende Tools müssen im Tool-Katalog (`tools/list`) registriert sein:

1. **`scan_samples`**
   - Parameter: `directory` (string, lokaler Pfad oder UNC `\\192.168.178.15\...`), `filter` (optional, z.B. `*.wav`), `recursive` (bool, default true).
   - Rückgabe: Liste von gefundenen Audiodateien mit Name, Pfad, Dauer (Sekunden/Frames), SampleRate, Kanälen.

2. **`create_project`**
   - Parameter: `name` (string), `bpm` (double, default 120), `sample_rate` (int, default 44100), `beats_per_bar` (int, default 4).
   - Rückgabe: Projekt-Identifikator oder Session-Status.

3. **`add_track`**
   - Parameter: `name` (string), `gain` (double, default 1.0), `pan` (double, default 0.0).
   - Rückgabe: `track_id` (Guid).

4. **`add_clip`**
   - Parameter: `track_id` (Guid), `audio_path` (string), `start_bar` (double) ODER `start_frame` (long), `duration_scale` (double, default 1.0).
   - Rückgabe: `clip_id` (Guid).

5. **`set_track_effects`**
   - Parameter: `track_id` (Guid), `effects` (Array von Objekten mit `kind` ("Equalizer", "Compressor", etc.), `settings` (GainDb, Frequency, Q, ThresholdDb, etc.)).
   - Rückgabe: Status OK.

6. **`save_project`**
   - Parameter: `file_path` (string, Ziel-`.wbproj`), `portable` (bool, default false).
   - Rückgabe: Pfad der gespeicherten `.wbproj`-Datei.

7. **`render_mixdown`**
   - Parameter: `output_path` (string, z.B. `.wav` oder `.mp3`).
   - Führt Mixdown aus und schreibt die Audiodatei über die vorhandenen Codecs.
   - Rückgabe: Dateipfad, Render-Dauer, Dateigröße.

8. **`get_project_summary`**
   - Rückgabe: Aktuelle BPM, Taktart, Dauer, Tracks mit ihren Clips (Startzeiten, Dateinamen) und Effekten.

---

## Akzeptanzkriterien & Tests

1. `dotnet build` baut die Solution inkl. `WaveBench.Mcp` fehlerfrei.
2. Neues Testprojekt oder Testklasse `McpServerTests.cs` mit Tests für:
   - MCP `initialize` Handshake.
   - `tools/list` liefert alle definierten Tools.
   - Ein vollständiger Hit-Bau-Durchlauf im Test (Projekt erstellen → Tracks anlegen → Clips platzieren → als .wbproj speichern → Mixdown rendern → Datei existiert und ist gültiges Audio).
3. `dotnet test` → alle bestehenden 324 Tests + neue MCP-Tests sind grün (0 Fehler).
4. Git Commit auf `release/v0.4-candidate`.
5. Ergebnisbericht in `.hermes\results\result_013.md`.
6. `.hermes\status.json` auf `state: review` setzen.
