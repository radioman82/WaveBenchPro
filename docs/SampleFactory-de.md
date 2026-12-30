# SampleFactory

[English](SampleFactory.md) · [Zurück zu WaveBench Pro](../README.de.md)

SampleFactory verwandelt deine installierten VST3-Instrumente und Presets in stilbezogene Sample-Pools und durchgehende On-Demand-MIDI-Spuren für WaveBench Pro und MCP-Clients (z. B. Hermes).

> **Experimentelle Funktion:** SampleFactory ist experimentell; Preset-Erkennung, Rollen-Klassifikation und Mix-Profile basieren auf Heuristiken. Die Ausgabequalität hängt stark vom jeweiligen Drittanbieter-VST3-Plugin ab.
>
> **Keine externe Laufzeit nötig:** Der Preset-Katalogscan läuft nativ in C# (`SampleFactoryCatalogScanner`, liest SQLite read-only über Windows `winsqlite3.dll`). Es wird **kein Python** benötigt.

## Pipeline im Überblick

```mermaid
flowchart LR
    Scan["Scan (SampleFactoryCatalogScanner)"] --> Match["Match & Rollenmatrix (SampleFactoryMatcher / SampleRoleMatrix)"]
    Match --> Render["Isoliertes Rendering (--vst-batch / --vst-keymap / --vst-midi-track)"]
    Render --> Gate["Qualitätsprüfung & Index (preset_index.json / kits_index.json)"]
    Gate --> Mix["Heuristisches Mix-DSP & LUFS-Mastering (StyleMixDsp)"]
```

## Speicherstruktur & Architektur

WaveBench Pro trennt **Audiodaten** sauber von **lokalen Metadaten**:

- **Primärer SamplePool (konfiguriert unter Einstellungen → SamplePool):**
  - `<SamplePool>/<Synth>/<Preset>/<profile>/` — gerenderte Akkord- und Einzelton-WAV-Pools samt `preset_index.json`
  - `<SamplePool>/Drums/<style_id>/<kit_id>/` — stilgeformte Drum-Kits samt `preset_index.json` und `kits_index.json` (`default_kit_id`)
  - `<SamplePool>/KeyMap/<VST3>/<kit_name>/raw/` — chromatisch extrahierte 73-Tasten-Snapshots (`C1`–`C7`, MIDI `24`–`96`, inkl. aller `#`/`b`-Halbtöne) als Ausgangsmaterial für Rollenanpassung und erneutes Shaping
  - `<SamplePool>/_RenderedTracks/<Project>/<Track>.wav` — durchgehende MIDI-Spuren, die per `render_midi_track` erzeugt werden
- **Metadaten (`%LOCALAPPDATA%\WaveBenchPro\SampleFactory\`):**
  - `catalog_snapshot.json` & `catalog_meta.json` — Delta-Index deiner Presets (`SampleFactoryCatalogScanner`, rein C#, unterstützt Standard-`.vstpreset`-Dateien sowie optionale Hersteller-SQLite-Datenbanken, z. B. Arturia, read-only via `winsqlite3.dll`)
  - `styles/*.json` — Stilvorlagen (`schlager_80er`, `italo_disco`, `eurodance`, `techno` sowie eigene Stile) inkl. optionalem `mix_profile`
  - `manifests/*_manifest.json` — gesperrte Preset-Auswahlen, Vorschläge und Standard-Drum-Kit-Verweise
  - `states/*.state` — gespeicherte VST3-Zustände für Key-Map-Kits

Es wird kein `SamplePool`-Ordner unter `%LOCALAPPDATA%` angelegt.

## Tab 1: Style Libraries (Stil-Bibliotheken)

![SampleFactory Style Libraries](images/samplefactory-overview.png)

1. **Stiller Delta-Scan:** Beim Start (und über **Katalog scannen**) prüft `SampleFactoryCatalogScanner` deine VST3-Verzeichnisse, Standard-`.vstpreset`-Ordner und optionale Hersteller-Adapter (z. B. read-only SQLite-Kataloge via `winsqlite3.dll`) nativ in C#. Unveränderte Kataloge überspringt der SHA-256-Fingerprint.
2. **Nicht-destruktives Matching:** Jede Stilvorlage definiert Rollen (z. B. `piano_organ`, `pad`, `bass`, `lead`), Render-Profile (`unique_chords` / `single_notes`) und Match-Regeln. Vorhandene oder gesperrte Slots bleiben unangetastet; bessere Treffer erscheinen als `Ready (★ Tip)`.
3. **Vorschau, Alternativen & Oktave:** Rechtsklick oder **Preview** (isolierter Einzelakkord/-ton), **Choose Alternative…** (Top-10-Treffer sowie **Load .vstpreset file…** für externe Presets) und das Oktav-/Lagen-Dropdown pro Slot (**`C1–C4`**) für Drums und Synth-Presets.
4. **Fehlende Samples bauen:** Rendert ausschließlich fehlende Slots in prozessisolierten Kindprozessen (`--vst-batch`, `buffer_size=512`, `WB_PROGRESS|`-Fortschritt, Temp-Dateien in `%TEMP%`).

Eingebaute Stilnamen, Hinweise und Rollenbezeichnungen folgen automatisch der aktiven UI-Sprache (`de` / `en`).

## Tab 2: Key-Map Kits (Experimentell)

![SampleFactory Key-Map Kits](images/samplefactory-results-1.png)

Für Drum- und Multi-Sound-VST3-Instrumente (z. B. Drum-Machines, Sampler oder Workstations):

1. VST3-Plugin auswählen (`★` markiert erkannte Key-Map-/Drum-Plugins).
2. **Choose Kit in Editor** öffnet das Plugin in einem isolierten Kindprozess (`--vst-capture`) und speichert seinen `.state`.
3. **Extract Keys** (`--vst-keymap`, `buffer_size=512`, `reset=False`) schneidet alle Halbtöne (Standard `24`–`96`) nach `<SamplePool>/KeyMap/<VST3>/kit_YYYYMMDD_HHmmss/raw/`. Jeder Lauf legt einen neuen eindeutigen Unterordner an, ohne ältere Aufnahmen zu überschreiben.
4. Rollen (`kick`, `snare`, `clap`, `hihat_closed`, `hihat_open`, `crash`, `tom_mid`, `perc`) prüfen, ggf. vorhören und anpassen (`role_map.json`).
5. Zielstile markieren und **Build Drum Kits for Styles** ausführen — jedes Kit landet in einem eigenen Multi-Kit-Unterordner unter `<SamplePool>/Drums/<style_id>/<instrument>_<kit_name>/` mit stilbezogenem DSP-Shaping, `-1.0 dBFS`-Normalisierung, `15 ms`-Fade-out und automatischem `reverse_crash.wav`.

Erweiterte Einstellungen (**MIDI Range**, **Slot sec**, **Slice Recorded WAV**, optionaler **Kit Name**, **Load Extracted Kit**) liegen im eingeklappten Bereich **Advanced**.

## On-Demand-MIDI-Track-Rendering & Style-Mix-DSP

Für melodische Rollen (`bass`, `pad`, `strings`, `brass`, `piano_organ`, `epiano_bell`, `lead`) sollten MCP-Clients `render_midi_track` nutzen:

- **Prozessisolation:** Eigener kurzlebiger `--vst-midi-track`-Kindprozess pro Spur/VST3.
- **Ein-Pass-Rendering:** `buffer_size=512`, `reset=False`, `START_PAD=0.05 s`, volle Note-Velocity und samplegenaue `cc_events`.
- **Exakte Looplänge:** Bei `loop_exact=true` Zuschnitt auf exakt `total_beats * (60 / bpm)` Frames mit `15 ms`-Fade-out und `-1.0 dBFS`-Normalisierung.
- **Stil-Mix-DSP (`StyleMixDsp`):** `mix_profile` (HPF, beat-synchronisiertes Sidechain-Ducking, Delay, Reverb) und K-gewichtetes LUFS-Mastering bei `render_mixdown` (`-12.5` Eurodance, `-13.0` Schlager, Limiter `-1.0 dBFS`).

## Bekannte Grenzen

- **BetaProfile:** Portable Releases werden mit `-p:BetaProfile=true` gebaut; SampleFactory ist in UI und Doku klar als **Experimentell** gekennzeichnet.
- **Preset-Erkennung:** Basiert auf VST3-`ProgramLists`, Standard-`.vstpreset`-Dateien oder optionalen Hersteller-SQLite-Katalogen (z. B. Arturia `db.db3`). Bei Plugins ohne aktualisiertes `CurrentProgram` nutzt `VstProgramQuery.ResolveActiveProgramName` XML-/JSON-Metadaten aus dem gespeicherten State-Chunk sowie den zuletzt gesetzten Programmindex; opake Binärformate fallen auf den aktiven Listeneintrag zurück.
- **Heuristik:** Automatisch erkannte Drum-Rollen und Mix-Profile sind Heuristiken — Ergebnisse hängen stark vom Plugin und Ausgangsmaterial ab.
- **Stabilität:** Live-Editoren und Live-Preview laufen im selben Prozess (mit `VstCrashGuard`-Quarantäne nach Abstürzen); Offline-Batch, Key-Map und MIDI-Track-Rendering laufen isoliert in Kindprozessen.

## MCP-Workflow

1. `list_style_libraries` — verfügbare Stilvorlagen und Status auflisten.
2. `get_style_library(style_id)` — Rollen (`vst3_path`, `preset_path`, `supports_midi_track_render`, Samples), `mix_profile`, `drums` (Standard-Kit), `default_drum_kit` und **`drum_kits`** (alle gebauten Multi-Kits).
3. `place_sample_clips` — Drum-/FX-One-Shots sub-beat-genau platzieren.
4. `render_midi_track` — komplette musikalische Spuren auf Abruf rendern (`clear_existing=true`).
5. `render_mixdown` — finalen Mix exportieren inkl. optionalem LUFS-Mastering.

![Beispielergebnis — Eurodance Drums in der MultitrackView](images/samplefactory-results-2.png)

## Herstellerneutrale Drum-Extraktionspipeline (`--drum-extract`)

Um größere Drum-Sammlungen von Drittanbietern herstellerneutral zu extrahieren, trennt die Pipeline **Katalog-Adapter** von der **Audio-Extraktion**:

- **Steckbare Hersteller-Adapter (`Vendors/`):** Übersetzen herstellerspezifische Katalogeinträge in neutrale JSONL-Jobpläne (Schema v1) mit stabiler `plugin_id`, `strategy` (`single_one_shot`, `key_scan_kit`, `loop_tempo_sync`, `manual_review`, `skip`), optionalen Root-Keys, Key-Range-Grenzen und `config_hash`. Ein optionaler Beispiel-Adapter liegt unter `Vendors/Arturia/`.
- **Herstellerblinder Orchestrator (`DrumExtractionOrchestrator`):** Preflight-Prüfung (`available: false` ohne Batch-Abbruch), prozessisoliertes Batching (`--vst-batch` / `--vst-keymap`), Watchdog-Quarantäne (`quarantine.json`), atomare `.tmp`-Writes mit Validierung, `6 s`-Cap, `-1.0 dBFS`-Normalisierung, `15 ms`-Fade-out und SHA-256-Idempotenz nach `<SamplePool>/DrumLibrary/<category>/`.
- **CLI:** `WaveBenchPro.exe --drum-extract plan|batch1|batch2|batch3|all`.

## Legacy-Batch-API (`sample_factory_batch` / `search_samples`)

Aus Kompatibilitätsgründen bleiben `sample_factory_batch` (`plan`, `execute`, `filter`, `inventory`) und `search_samples` erhalten. Sie schreiben `sample_manifest.json`, `sample_index.json` und `rejected.json` (mit `SampleGate`-Prüfungen über die 6 Eimer `Bass`, `Pad`, `Keys`, `Lead`, `Pluck`, `Drums`). Für neue Projekte empfiehlt sich der Ablauf über **Style Libraries**, **Key-Map Kits** und **`render_midi_track`**.
