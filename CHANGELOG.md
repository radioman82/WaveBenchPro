# Changelog

## 0.7.0 — 2026-12-11 — Neue Studio-Oberfläche und direkte Clipbearbeitung

- Reduzierte Studio-Oberfläche mit unveränderten EditView-/Multitrack-Schaltern, größerer Pegelanzeige, VST-Browser, heller/dunkler Palette und speicherbaren, unabhängig einklappbaren Projekt-/Dateispalten. Sichtbare Reiter öffnen eingeklappte Spalten wieder.
- Vertikale Spur-Bildlaufleiste mit größeren Plus/Minus-Zoomknöpfen; horizontale Zoomgruppe getrennt von Spuraktionen. Entfernen je Spur über ×, Minus oder Entf bei ausgewähltem Spurkopf.
- Eine sichtbare Clipbearbeitung im EditView; Rückkehr übernimmt Änderungen direkt in dieselbe Projektplatzierung. Originalschutz, Undo/Redo, Instrumenten- und MIDI-Zuordnung bleiben erhalten.
- Effektketten als Katalog links/Kette rechts mit Suche, Drag-and-drop, Reihenfolge, Anhören, Übernehmen, Stopp und Schließen. Master-Vorhören und doppelte WPF-Elternzuordnung korrigiert.
- Mehrfachauswahl beim VSTi-Hinzufügen, Browser-Drop auf Instrumentenspuren sowie getrennte Auswahl von Audiomaterial und Instrumenten. Sampleordner und Plugin-Scan in den Einstellungen; Projekte inline umbenennbar.
- Ctrl-Mehrfachauswahl, Gruppenverschieben, Kopieren/Einsetzen und taktweises Wiederholen von Clips.
- Native Editor-/Live-Lebensdauer abgesichert; Stage-73 V nutzt gegen den reproduzierten Live-Absturz einen gezielt geprüften Echtzeit-Host. Transport-Stopp beendet gehaltene Noten und Sustain und verwirft veraltete MIDI-Ereignisse.
- Optionaler Dateisystem-Samplekatalog mit lokalen/synchronisierten Speicherzielen, WAV-Suche, Metadaten und Rückmeldungen. Keine Instrumente, Samplepakete oder KI-Modelle enthalten.
- Projektformat weiterhin v5; öffentliches Paket weiterhin WAV/WASAPI, ohne ASIO und komprimierte Audio-Codecs. Konkrete Plugin-/Audio-/DPI-Grenzen siehe [Releasebericht](docs/Release-0.7.0.md).


## Unreleased — MIDI und Instrumentenzustände

- **Datei-Plus in Multitrack:** Jede dort ausgewählte Audiodatei wird als Clip in
  einer eigenen neuen Audiospur angelegt – auch wenn bereits eine andere Spur
  markiert ist. Die ausgewählte Spur bleibt unverändert; gezielter Import in eine
  vorhandene Spur bleibt den spurbezogenen Importaktionen vorbehalten.
- Regressionstest-Satz: 599/599 Editor-Tests bestanden. GUI-/Audiohardware-Abnahme
  ist davon getrennt und nicht durchgeführt.
- Benutzerhandbuch erweitert: alle sieben Hauptmenüs, Ansichts-/Auswahlabhängigkeit
  und Tastenkürzel erklärt; eigene Screenshot-Galerie für Datei, Bearbeiten, Projekt,
  Ansicht, Effekte, Werkzeuge und Hilfe ergänzt.

- Zuverlässigere MIDI-Verarbeitung für VST3-Instrumente mit mehreren Audioausgängen; Note-on und Note-off werden im nativen Windows-x64-Format übertragen.
- Instrumentenzustände werden auch auf dem Mehrkanal-Pfad beim Vorhören, Übernehmen und bei Live-Aufnahmen gesichert und wiederhergestellt.
- Klarere Hinweise bei stummen Instrumenten; der dauerhafte Hinweis auf fehlende gespeicherte MIDI-Noten entfällt.
- Die kompakte Klangwahl im Plugin bleibt erhalten.


## 0.6.2 — 2026-12-09 — Live-MIDI, VSTi und direkter Mehrspur-Workflow

- VSTi direkt in Multitrack hinzufügen und per MIDI aufnehmen; die Wellenform wächst während der Aufnahme aus den tatsächlich gespielten Audiodaten. Nach Stopp kein ersetzendes Offline-Rendern.
- Live-Signal ohne wiederholte MIDI-Eingangsresets und ohne harte ±0,95-Begrenzung; 128-Frame-MIDI-Verarbeitung, geglättete Pegeländerungen und nativer WASAPI-Shared-Low-Latency-Pfad, wenn vom Gerät unterstützt.
- Audio, MIDI-Noten und Instrumentenzustand bleiben zusammen gespeichert und rückgängig machbar. Ein langsamer Datenträger blockiert den Live-Ton nicht; Teilaufnahmen werden zur Rettung behalten.
- Direkter WAV-Mehrfachimport in Multitrack; gemeinsame Öffnen-/Strg+O-/Drag-and-drop-Pfade und zielbezogene Kontextaktionen.
- Erste Mehrspuraktion bietet die Namenseingabe an und legt einen sichtbaren, ausgewählten Eintrag unter „Projekte“ an. Vorhandene Projektnamen werden nicht überschrieben; Abbruch erhält das bisherige Projekt.
- Normale Mehrspurwiedergabe endet am letzten Clip und kehrt auf 0 zurück. Nur Loop wiederholt; eine Liveaufnahme darf über das bisherige Ende hinauslaufen. Nach Aufnahmestopp steht auch der nächste Audioimport wieder bei 0.
- Geschützte Clipbearbeitung mit Übernehmen/Verwerfen und Rückkehr zu Projekt, Spur und Ausschnitt.
- Versionsidentität vereinheitlicht: EXE, MCP-Handschlag, Tag und BUILD.json weisen denselben Release und Quellcommit aus. Zusätzliches eigenständiges `WaveBench.Mcp.exe` im ZIP.
- Öffentliches Paket weiterhin WAV-only, ohne native komprimierte Audio-Codecs, ASIO, fremde Plugins oder private Aufnahmen. Tatsächliche Latenz und Klangverhalten hängen von Instrument, Preset und Gerät ab.


## 0.6.1 — 2026-12-08 — Hellblaues Studio-Design, Projektliste & Live-MIDI-Spuraufnahme

- **Oberfläche & Projektverwaltung (`MainWindow`, `App.xaml`, `WaveformView`, `SequencerView`):**
  - Komplettes Studio-Design von Türkis-Grün auf **Hellblau** (`#56B6E8` / `#8AD4FA` / `#1E4968`) umgestellt; 6 klar unterscheidbare Spurfarben in der Multitrack View.
  - **Speichern-Button (`💾`, `Strg+S`)** direkt in der oberen Symbolleiste ergänzt.
  - **Projektliste links:** startet beim Öffnen leer, zeigt saubere Projektnamen ohne Ordnerzusatz, behält die Reihenfolge beim Anklicken bei, wechselt per Klick direkt in die TrackView und hebt das aktive Projekt dauerhaft blau hervor; *„Neu“* fragt nach einem Projektnamen und legt das neue Projekt zusätzlich an.
- **Live-VSTi & MIDI-Aufnahme in der Multitrack-Spur (`InteractiveVstPreview`, `MultitrackWaveProvider`, `VstPluginDialog`):**
  - Gefundene MIDI-Keyboards stehen an erster Stelle; `InteractiveVstPreview` implementiert direkt `IWaveProvider` + `IHardwareReadyWaveProvider` (ohne `DispatcherTimer` und ohne 185-ms-`HardwareReadAhead`-Latenz) mit `1024`-Float-Blöcken (512 Stereo-Frames).
  - Gemeinsamer Ein-Stream-Mixer (`MultitrackWaveProvider.SetLiveOverlay`): Live-VSTi und vorhandene WAV-/Instrumentenspuren laufen über denselben Audio-Stream; `●` nimmt auf einer Instrumentenspur taktsynchron MIDI-Noten zur laufenden Musik auf und rendert sie bei `■` direkt auf die Spur.

## Unreleased — 2026-12-06 — Clip workflow and transport

- User confirmed rendered VSTi splitting works. Active/disabled menu commands
  are difficult to distinguish; stronger contrast is recorded as pending U01,
  not implemented. Consolidate requirements A01–A19, practical tests T01–T04 /
  TS01–TS03 and historical hardware evidence in `docs/TODO-und-Testabnahme.md`.
- Allow splitting and range deletion of already rendered audio placements on
  VSTi tracks. Instrument/preset/MIDI state is retained; the command explicitly
  names rendered audio. Regenerating the instrument audio can replace audio edits.
- Keep the split command visible on track-header and empty-lane context menus;
  resolve the clip under the cursor and explain disabled states with a tooltip.
- Standalone EditView split now creates two documents and stays in EditView;
  an open multitrack project is left unchanged. Adding the parts to a project
  requires explicit organizer drag/drop.

- Selected clip + Delete removes that placement, independently of a playback
  loop. Explicit Shift-drag range deletion remains on the active track.
- Double-click an audio clip for isolated EditView editing; Apply/Discard returns
  to multitrack. Apply replaces only that placement and is one project undo step.
  Conflicts retain the editing copy; unresolved sessions block accidental file
  switches and are resolved before project save/close.
- Session-local project undo/redo for recorded structural/clip changes, separate
  from audio-document undo. Media referenced by undo is retained on organizer close.

- Explicit active track/clip selection: highlighted track header/lane,
  **AKTIV:** caption and a gold clip outline. Split commands honor the selected
  clip rather than choosing an overlapping clip on another track.

- Follow-up interaction fixes: single-click positions the multitrack cursor,
  dragging begins only past the system threshold, and the context menu offers
  **Trennen am Cursor** first. The upper scissors button is removed. Removing
  the last organizer source of an audio lane removes that lane; independent
  empty lanes and MIDI/instrument tracks remain.

- Separate standalone EditView splitting from multitrack clip splitting; free clip dragging with a hand
  cursor and optional Alt/beat snapping. Clip context menu: name/color,
  copy/cut/paste, delete, duplication, split, manual source-tempo adaptation and
  explicit follow-project-tempo toggle. Source files remain untouched.
- Split-delete of a marked time range on the active audio track with Delete,
  toolbar or context menu. Gaps and other track positions are preserved.
- Split/range processing preserves the audible clip gain/fades/stretch in new
  media versions, applying track/master inserts only at their original stages.
- Format 4 saves clip names, colors and confirmed source/target tempo settings;
  formats 2/3 remain readable. Preserve marker IDs when loading projects.
- Stop holds the cursor; beginning/end buttons are grouped with play/stop and
  record, followed by loop. BPM Enter commits immediately and marks the project
  dirty. Filenames no longer trigger implicit stretching; project BPM changes
  affect only clips explicitly opted into tempo following.
- Organizer uses Open/Remove consistently. Removing a document in multitrack
  removes its placements; removing a project closes/hides it without deleting
  saved media. Reopening restores its organizer visibility.
- Correct native/VST master insert order in WAV export. Unsupported active
  master VST playback now fails visibly instead of silently bypassing plugins.
- Remove duplicate main-window keyboard registration and focus the timeline
  after a user click so Delete is handled in the active view.
- Validation: 437 core Release tests; further verification is
  recorded in `docs/ClipWorkflow.md`. This is not a public release or full
  A01–A19 acceptance. Larger-than-128-MiB split/range processing and
  visual/real-plugin/hardware acceptance remain limitations.

## 0.5.1 — 2026-12-05 — Beatgenaue Loop-Erkennung, Song-Slicing & Validierung

- **Automatische Loop-Analyse (`LoopAnalyzer` & `LoopAnalysisCache`)**:
  - Klassifikation in `OneShot`, `RhythmicLoop`, `TonalLoop` und `Unclassified`, 200-Hz-Multi-Band-Onset-BPM-Schätzung (`0.05 BPM`-Feinsuche, Takt-Einrasten), Downbeat-Erkennung und getrennte `TempoConfidence` / `PhaseConfidence`.
  - Persistenter Analyse-Cache (`%LOCALAPPDATA%\WaveBenchPro\loop_cache.json`) mit SHA-256-Invalidierung.
- **Taktgenaues Song-Slicing & Batch-WAV-Export**:
  - `ExtractAndValidateAllLoops` zerlegt komplette Songs oder längere Aufnahmen ab dem Downbeat in alle aufeinanderfolgenden `1 / 2 / 4 / 8 / 16`-Takt-Loops auf dem absoluten Takt-Raster, überspringt Stille-Blöcke, setzt klickfreie Boundary-Micro-Crossfades und prüft Framezahl, 32×-Rasterdrift (`<= 1` Frame), Übergangssprung und Clipping.
  - GUI (*Analyse → Samples automatisch erkennen*) mit manueller BPM-/Downbeat-Korrektur, Marker-Navigation (`L1`, `L2`, …) und Batch-WAV-Export sowie MCP (`analyze_loop`, `extract_loops`, `validate_loop`) und `SampleFactory` (`validated_only`).

## Entwicklungsstand vom 04.12.2026 — in 0.5.1 enthalten — Master-Effekte, Vollbild-Performance, Medienintegrität & Bedienpaket

- **EditView & 16-Spur-Vollbild-Performance:**
  - `WaveformView`: `RenderTargetBitmap`-Wellenform-Caching und subpixelgenauer Abspielcursor (`playbackClock`).
  - `SequencerView`: Eigenes `SequencerPlayheadOverlay` entkoppelt Cursor-Updates von der 16-Spur-Vektor-Zeitleiste (kein Vollbild-Stocken von Cursor und Meter mehr) plus `RenderTargetBitmap`-Pufferung.
  - `StereoLevelMeter` / `AudioHardwareBackend` / `MeteringWaveProvider`: Hardware-/256-Frame-synchronisierte Aussteuerungsanzeige mit feingranularem Skalenverlauf.
- **Master-Effektkette & Globaler Ketten-Bypass:**
  - `MasterEffects` und `MasterEffectsBypassed` im Projektmodell, `.wbproj`-Format, Multitrack-Playback, `BlockMixdownRenderer` (inkl. VST3-Master-Pass), GUI (*Effekte → Master-Effekte (Mehrspur)...*) und MCP (`set_master_effects`, `bypass_chain` bei `set_track_effects`).
  - Globaler Ketten-Bypass (`Kette stumm (Bypass)`) erhält individuelle `slot.Enabled`-Zustände.
- **Medienintegrität & Export-Absicherung:**
  - `ProjectStorage.ValidateProjectMedia` prüft vor jedem Mixdown/Export (GUI & MCP `render_mixdown`) auf fehlende oder unlesbare Clip-Quelldateien.
- **Phase 3 Paket 1–3 (Bedienung, Audio-Grundoperationen, Clip-Gain/Fades & MRU):**
  - *Am Cursor teilen* (EditView & Multitrack-Clip-Kontextmenü), *Auf Auswahl kürzen* (`AudioDocument.Keep`), *Letzte Auswahl wiederherstellen*.
  - *Auf Auswahl zoomen*, *Vorheriger Zoom* (Zoom-Verlauf) und sichtbarer horizontaler Scrollbalken mit proportionalem Thumb.
  - Benannte `ProjectMarker` (`F2` / `Umschalt+F2`), sichtbar in EditView und Sequencer-Zeitleiste, persistent in `.wbproj`.
  - Audio-Grundoperationen: *Stille einfügen...*, *Auswahl durch Stille ersetzen*, *Polarität umkehren*, *Audio rückwärts*, *DC-Offset entfernen* (inkl. Undo/Redo).
  - Clip-Lautstärke (`GainDb`) und Clip-Ein-/Ausblendungen (`FadeInMs`, `FadeOutMs`) in Wiedergabe, Export und `.wbproj`.
  - *Datei → Zuletzt verwendet* (MRU für Projekte und Audiodateien), Mehrfachauswahl beim Öffnen (`Multiselect`), sowie *Bearbeiten → Einstellungen...* (`AppSettings` für Standardordner & zuletzt geöffnete Ordner).
- **Phase 4 (Analyse, Stapelkonvertierung, Metadaten, Sample Factory & Wellenform):**
  - *Analyse → Audioanalyse...* (inkl. `LufsIntegrated` und 4×-oversampled `TruePeakDbtp`) sowie verbesserte BPM-Erkennung (Log-Flux + 1-Takt-Comb).
  - *Analyse → Samples automatisch erkennen (1/2/4 Takte)...* mit Downbeat-/Nulldurchgangs-Snap, Marker-Setzung und Direkt-Export.
  - `WaveformPeakCache` auf 128 Frames verfeinert + zweischichtige Peak-/RMS-Wellenform in `WaveformView`.
  - `BatchAudioConverter` (*Datei → Stapelkonvertierung...*), `ProjectMetadata` (*Datei → Projekt-Metadaten...*) und *Datei → Sample Factory...*.
  - 4 GM-Drum-Beat-Muster (House, Italo-Disco, Techno, Hip-Hop) und Multi-Out-Live-Vorschau / Audio-Eingangsbus-Support in `Vst3MultiOutRenderer`.
- **Testabdeckung & Akzeptanz:** 407 automatisierte Unit-Tests bestanden (391 in `WellenEditor.Tests` + 16 in `WaveBench.Mcp.Tests`) sowie 3 MCP-Akzeptanzproduktionen (reines VSTi, reine WAV-Samples, Hybrid) mit 0 Clipping verifiziert.

## Entwicklungsstand vom 02.12.2026 — in 0.5.1 enthalten — Organizer Projekte-Tab, Clip-Duplikation & Multi-Out-VST3-Stabilität

- **Organizer-Erweiterung:** Neuer Tab **Projekte** an 2. Stelle (`Dateien | Projekte | Effekte | Instrumente`) mit `Öffnen`, `Neu`, `↻`, automatischer Erkennung von `.wbproj`-Dateien und direktem Öffnen per Doppelklick; `−`-Button zum Entfernen von Einträgen im `Instrumente`-Tab.
- **Sequencer & Clip-Workflow:** Verdeckter Hintergrundtext in der Taktleiste entfernt; neues `8×8`-Viereck an der rechten Clip-Kante (inkl. gestrichelter `×N`-Vorschau) sowie Rechtsklick-Einträge zum schnellen Vervielfältigen von Clips.
- **VST3 / VSTi-Verbesserungen:** Multi-Output-Bus-Hosting (`Vst3MultiOutRenderer`) auf deterministische COM-Vtable-Aufrufe umgestellt (behebt `ComObject.Finalize()`-/`FreeLibrary`-Crashes), `IComponentHandler`/`IPlugFrame` und native `IConnectionPoint`-Verbindung ergänzt, JSON-MIDI-Noten in `ParseCustomNotes` unterstützt, Live-Preset-Dropdown (`Klang:`) im Dialog ergänzt und beim Klangwechsel alle Clip-Positionen der Spur per `ReplaceClipsSource` beibehalten.
- **Schließen & Projekt-Dateinamen:** `Datei -> Schließen` schließt in der Multitrack-Ansicht sauber das Projekt; Fenster-Kreuz schließt ohne Doppelklick über `Dispatcher.BeginInvoke`; `ProjectFileFormat.Source` speichert lesbare `DisplayName`s (mit Fallback auf den Spurnamen statt `wbp-<sha256>.wav`).
- **Testabdeckung:** 386 automatisierte Unit-Tests bestanden (375 in `WellenEditor.Tests` + 11 in `WaveBench.Mcp.Tests`).

## 0.5.0 — 2026-12-01 — Complete P1–P4 Roadmap, 22 MCP Tools & External Music Skills

- **22 MCP Tools (`docs/McpTools.md`):** Added iterative composition & editing tools (`open_project`, `update_track`, `edit_clip`, `checkpoint_project`), Standard MIDI File import/export (`import_midi`, `export_midi`), technical audio analysis (`analyze_audio`), smart audio editing (`smart_edit_audio`), batch sample generation (`sample_factory_batch`), external music skill loading (`get_music_skill`), and mix quality evaluation (`evaluate_mix_quality`).
- **VSTi / MIDI Persistence (`MidiFileCodec` & `ProjectFileFormat`):** Persisted MIDI patterns, custom notes, and BPM alongside rendered audio in `.wbproj` projects.
- **Sample Factory (`SampleFactory`):** Batch rendering with dry-run planning, tail handling, SHA256 manifests, and library filtering/indexing.
- **Smart Audio Editor (`SmartAudioEditor`):** Headless silence/transient detection, auto-slicing, loop point finding, normalization, and tempo/key estimation with confidence.
- **External Music Skills (`skills/music/`):** Added genre and production Markdown skills (`italo-disco`, `schlager-discofox`, `synthwave`, `pop`, `house`, `techno`, `hip-hop`, `sound-design-drums`, `arrangement-mixing`).
- **Test Coverage:** 385 automated unit tests passing (374 in `WellenEditor.Tests` + 11 in `WaveBench.Mcp.Tests`, including automatic MCP schema/documentation sync check).

## 0.4.1 — 2026-12-01 — VST3 Instruments (VSTi) & 11 MCP Tools

- **VST3 Instruments (VSTi):** Added VST3 instrument catalog (`Vst3InstrumentCatalog`), scan explorer, instrument dialog with native GUI / rotary parameter controls, real-time pattern sequencer preview (`Vst3PatternSequencerProvider`), drag-and-drop into multitrack, and offline rendering (`Vst3OfflineRenderer`).
- **WaveBench MCP Server (11 Tools):** Added `play_project`, `list_instruments`, and `render_instrument_clip` (supports predefined patterns and custom MIDI notes, BPM timing, and direct multitrack insertion).
- **UI & Playback Polish:** Initial zoom-to-fit, smooth EditView cursor/meter, BPM tempo sync, and measure-aligned loop playback.
- **Test Coverage:** 376 automated unit tests passing (367 in `WellenEditor.Tests` + 9 in `WaveBench.Mcp.Tests`).

## 0.4.0 — 2026-11-29

- **WaveBench MCP Server:** Integrated Model Context Protocol server (`WaveBench.Mcp.exe`) over `stdio` (JSON-RPC 2.0) exposing 8 tools for AI agents (`scan_samples`, `create_project`, `add_track`, `add_clip`, `set_track_effects`, `save_project`, `render_mixdown`, `get_project_summary`).
- **Native Codec Integration:** Bundled 64-bit native codecs (FLAC, MP3 LAME, OGG Vorbis, Opus, libsndfile) for robust multi-format import/export.
- **UNC Path Storage:** Supported loading and saving projects and samples directly from SMB/NAS network paths (`\\server\share\...`).
- **UI & Workflow Polish:**
  - Linear `RotaryKnob` adjustments with `Shift` key precision mode.
  - Zoom centering anchored to the current waveform selection.
  - High-performance Polyline waveform rendering.
  - Track deletion directly via track header context menu (`Delete` key / menu).
  - Dynamic parameter dialogs for VST3 plugins without native GUI.
  - `File -> New Audio File` (`Ctrl+N`) for blank waveform editing.
  - Automatic document activation when switching to EditView and double-click activation from the sample browser.
- **Test Coverage:** All 333 automated unit tests passing (324 core DAW tests + 9 MCP server tests).

## 09A — project recovery and safe project workflows

- Added recovery selection, verified source relinking and portable project saving.
- Preserved view/loop state and stable source/project identities, including legacy v2 loading.
- Made project operations transactional; protected committed files, recovery assets and unsaved edits on cancellation or I/O failure.
- Added 18 regression cases, including headless WPF checks and injected storage failures.
- No public release or work order 10 changes.

## Unreleased — project files

- Added validated, versioned `.wbproj` persistence for multitrack routing,
  mixer state, clip timing/stretch and native/VST3 insert state.
- Project saves atomically, records hashes for references and writes durable
  WAV assets for edited/recorded sources; loading is transactional.
- Added Project New/Open/Save/Save As commands. No public release is implied.

## 0.3.0-beta.3 — candidate

- The beta profile offers WAV import/export and excludes the native compressed-audio codec binaries pending source and licensing review.
- ASIO is disabled in this profile pending resolution of retained thread handles and further hardware acceptance. WASAPI Shared remains the default.
- The project code is MIT-licensed. The package includes its license and separate third-party notices.
- This unsigned candidate remains subject to acceptance, contributor-rights checks and clean-host testing.

## Unreleased — hardware backends

- Unified NAudio 3.3.0 builder-based WASAPI playback/capture, retaining Shared default and both multitrack engines.
- Optional explicit-format Exclusive playback; installed ASIO drivers with independent playback/recording, channel maps, driver buffer and control panel.
- Persisted input/output identity and mode, device-loss reselection, actual hardware status and partial-recording recovery.
- Preallocated capture packets, read-ahead for file/live-plugin sources, failed native-retirement ownership and playback wait-handle cleanup.
- Corrected persisted WAVEFORMATEXTENSIBLE decoding; expanded deterministic regressions and separate hardware measurements.
- Avoided NAudio's per-packet ASIO capture event allocation through its public raw buffer API; preserved partial recordings on failed native retirement.
- Kept a valid waveform viewport when undo shortens a recording beyond the previous visible window.
- Exact NAudio MIT source notice and native codec provenance inventory. Redistribution and clean-host gates remain open.

No new version/tag/release approval is implied; the existing beta.2 draft assets remain unchanged.

## 0.3.0-beta.2 — unreleased draft

- Fixed file export reading WPF dialog controls from a background thread.
- Default and relative export filenames now use the source folder (Documents for unsaved audio), independent of the launcher's working directory.
- Retains all beta.1 features and the same acceptance/licensing gates.
- Supersedes the unapproved beta.1 draft; its tag is preserved unchanged.

## 0.3.0-beta.1 — unreleased draft

- Optional prepared multitrack playback with private disk files and bounded queues.
- Controlled seek/loop transport, generations, buffer choices and underrun/errors.
- Preserved selection bounds; corrected cleanup, stop status and view switching.
- Float headroom, length-limited inserts and block-based WAV export.
- Corrected anti-phase WSOLA correlation in both rendering paths.
- Cache ownership/orphan cleanup and dedicated playback/recording IO workers.
- Additional regressions and public bilingual documentation.

Known limits: no saved projects, RF64, ASIO, Exclusive or isolated plugins. Changes prepare all occupied tracks again. Controls include queue latency. Full acceptance, clean-machine testing and licensing remain release gates.

## Earlier snapshots

See [GitHub release notes](https://github.com/radioman82/WaveBenchPro/releases). These are development snapshots.

## Unreleased · P0-01 · 2026-12-07

- Isolated EditView copy-on-write for shared project audio, preserved return view and explicit apply/discard.
- Non-destructive source windows (project format 5), direct clip trim/crossfade and common GUI/MCP clip operations with undo/redo.
- Standalone/open-copy portable recovery; conflicts keep both versions.
- Missing instrument identity persists; rerender explicitly chooses a new version or discards old audio edits.
- Stronger menu states and persistent file/project/track/clip context; MCP headless by default.
- See docs/P001-Ergebnis.md for automated evidence and outstanding visual/hearing acceptance.
