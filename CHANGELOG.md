# Changelog

## 0.7.16 — 2026-12-22 — Leerer Multitrack-Einstieg, persistente Seitenleistenbreite & vollständige EN-Lokalisierung der Projekt-Speicherdialoge

- **Leerer Multitrack-Zustand (`MultitrackEmptyOverlay`):** Statt `+ Spur hinzufügen` und `Datei hinzufügen…` werden nur noch `Projekt öffnen…` und `Neues Projekt…` angeboten (engl. `Open Project…` / `New Project…`), passend zum geführten Projekteinstieg.
- **Persistente Seitenleistenbreite (`LeftPanesWidth`):** Die per `GridSplitter` gezogene Breite der linken Spalte (Projekte/Dateien) wird in `settings.json` gespeichert und bleibt über Dateiauswahl, Ansichtswechsel und Pane-Umschalten hinweg erhalten (`0` = automatischer Standard).
- **Vollständig lokalisierte Projekt-Speicherdialoge (`ProjectSaveAsDialog`):** „Projekt speichern unter…“ und „Portables Projekt speichern unter…“ nutzen einen eigenen WPF-Dialog mit Ordnernavigation, `.wbproj`-Liste, Dateiname/Dateityp sowie einer lokalisierten Überschreiben-Abfrage (`Ja/Nein` bzw. `Yes/No`), sodass die App-Sprache nicht mehr von der Windows-Systemsprache abhängt. Auch „Projekt öffnen“ sowie Kollisionsmeldungen in `ProjectStorage`/`ProjectWorkspace` sind lokalisiert.
- **Tests:** Neue `ProjectSaveAsDialogTests` sowie erweiterte `MainWindowMenuTests` und `ReducedLayoutTests`.

## 0.7.15 — 2026-12-21 — Sample Factory (Experimentell): 80s-Oktav-Sequencer, Drum-Loops & nahtlose Schleifen

> **Hinweis:** Die **Sample Factory** befindet sich weiterhin im **experimentellen Status**. Je nach VST3-Plugin (z. B. Arturia Jun-6 V vs. andere Synthesizer wie DX7/Dexed) unterscheiden sich Preset-Handling, interne Programmlisten, `.vstpreset`-Export und Standard-Oktavlagen deutlich.

- **Sample Factory — Musikalische Loop-Patterns & Tonart-Transponierung (Experimentell):**
  - **Bass (`BassSequencer1451`):** Neues 2-Takt-Pattern **`Sequencer Oktav-Bass (80s/C-F-G-C, 2 Takte)`** mit 8tel-Oktavsprüngen (`C2–C3`, `F2–F3`, `G2–G3`, `C2–C3`), automatisch auf die gewählte **Tonart** (`C`, `Am`, `F`, `G`, `Dm`, `Em`) und **BPM** skaliert.
  - **Drums (`DrumKick4x4`, `DrumSnare8ths`, `DrumHiHat16ths`):** Drei 1-Takt-Bausteine für eigene Synth-Drum-Presets — **`Bass Drum 4/4 (1-2-3-4, 1 Takt)`** auf MIDI `36`, **`Snare auf 2 & 4 (Bum-Tscha, 1 Takt)`** auf MIDI `48` und **`Hi-Hat 8tel (1 Takt)`** auf MIDI `48`.
  - **Nahtlose 2-Pass-Dauerschleifen (`RenderSeamlessLoopNotes`):** Loop-Patterns werden in zwei Durchgängen gerendert und exakt ab dem zweiten Durchgang auf die exakte Taktlänge (`TailSeconds = 0.0`) zugeschnitten, sodass Hall-/Release-Fahne und DSP-Zustand beim ersten Ton sauber in die Schleife übergehen.
  - **Dateinamen bei Pattern-Wahl:** Explizit gewählte Patterns werden an den WAV-Dateinamen angehängt (`_DrumKick4x4`, `_DrumSnare8ths`, `_DrumHiHat16ths`, `_BassSequencer1451`), damit aufeinanderfolgende Durchläufe mit verschiedenen Patterns auf denselben Presets nicht übersprungen werden.
- **VST3-Dialog (`VstPluginDialog`):** `Preset speichern…` übernimmt den aktiven VST3-Programmnamen (`CurrentProgram`) als Dateinamensvorschlag (`<Plugin>_<Klangname>.vstpreset`, sofern das Plugin ihn über `ProgramLists` meldet).
- **Dokumentation:** TODO-Liste (`docs/TODO.md`) für die weitere Strukturierung (u. a. `Neues Projekt` im leeren Multitrack-Zustand, gezielte Preset-Einzelauswahl und wählbare Drum-Oktave) ergänzt.

## 0.7.14 — 2026-12-21 — 1-Klick Sample Factory, VST-Preset-Speichern & UI-Kontrast

- **1-Klick Sample Factory (`SampleFactoryWindow`):** Vereinfachter, selbsterklärender Workflow (Instrumente links anhaken, Sound-Typen & Spielweise pro Kategorie rechts wählen, Zielordner festlegen, mit einem Klick erzeugen) inklusive Fallback auf den aktiven Plugin-Klang, wenn keine ProgramList/.vstpreset-Liste vorliegt.
- **VST3-Dialog (`VstPluginDialog`):** Neuer Button `Preset speichern…` (`Save .vstpreset…`) direkt in der VSTi-Toolbar zum Speichern von `.vstpreset`-Dateien unter `Documents\VST3 Presets`; Buttons in der VSTi-Toolbar (`Preset speichern…`, `Schließen`, `In Edit View öffnen ♫`, `Vorhören`) mit weißer Schrift (`Brushes.White`) für klaren Kontrast im hellen und dunklen Design korrigiert.
- **Sample-Factory- & Probe-Verbesserungen:** Aktualisierte Rollenmatrix (`SampleRoleMatrix`), `SampleFactory`, `VstAudioProbe`, `VstJobRunner` sowie erweiterte Tests (`PresetInventoryTests`, `SampleSearchTests`).

## 0.7.13 — 2026-12-20 — Preset-Inventar-Fortschritt, Projekt-Schließen & EN-Lokalisierung

- **Preset-Inventar (`PresetInventoryWindow`):** Instrument-Auswahl per Checkboxen (`Alle` / `Keine`), konfigurierbares Limit `Max. Presets/Instrument` (Standard `24`, `0` = alle), Live-Fortschrittsbalken und Preset-Status direkt aus dem Worker (`WB_PROGRESS|…`), sofortiger `Abbrechen`-Button sowie 3× schnelleres Probing (`C3` zuerst, `C2` bei Bedarf).
- **Projektliste beim Schließen:** Beim Schließen oder Entfernen eines Projekts (`CloseSidebarProjectAsync` / `ProjectsListRemove_Click`) wird der Pfad aus `sessionProjectPaths` entfernt, sodass geschlossene Projekte nicht mehr in der Seitenleiste stehen bleiben.
- **Englische Lokalisierung in der MultitrackView:** `SPUREN` → `TRACKS`, `AKTIV:` → `ACTIVE:`, `Takt` / `Takte` → `Bar` / `bars`, Loop-Kontextmenü und `(Quantisiert).wav` → `(Quantized).wav` vollständig auf `UiLocalization.T(...)` umgestellt.
- **Stabilität & Checkpointing:** Worker-Batch-Isolation (`--vst-batch`) in `SampleFactory`, eindeutige `ClassId`-Auflösung statt `Name.Contains`, Checkpointing nach jedem Instrument/Job sowie Behebung der `UiLocalization`-Test-Race-Condition in CI.

## 0.7.12 — 2026-12-20 — Onboarding, Sample Factory 2.0 & Exportformat-Compliance

- **Sample Factory 2.0 (Etappen 1–6):**
  - *Etappe 1:* Gezielte Program-/Preset-Auswahl (`PresetIndex`, `PresetPath`, `VstProgramQuery`), kollisionsfreie Dateinamen und erweiterte Manifest-Felder (`programName`, `programIndex`, `presetPath`, `presetHash`).
  - *Etappe 2:* Persistentes Preset-Inventar (`preset_inventory.json`, `PresetInventoryWindow`), Register-Probe (`C2`/`C3`/`C5`), inkrementeller Cache, Duplikat-/Unsupported-Erkennung und Worker-Isolation (`--vst-job`).
  - *Etappe 3:* Kanonische 6 Eimer (`SampleBuckets`), datengetriebene `SampleRoleMatrix`, deterministischer Job-Planer (`BuildJobs` / `BuildPlan` mit Speicher-/Dateilimit), Vorschau und Abbruch im Dialog.
  - *Etappe 4:* Qualitätsgates (`SampleGate`), Audio-Hash-Deduplizierung, `rejected.json`, Loop-Naht-Prüfung nur für Loop-Rollen sowie `--vst-batch`-Worker pro Instrument.
  - *Etappe 5:* `sample_index.json`, erweiterte Suche (`FilterEntries` / `SearchLibrary`), Batch-Bibliotheksimport (`SaveBatchAsync`) sowie MCP-Tool `search_samples` und Aktion `inventory`.
  - *Etappe 6:* KI-Arrangement-Skill `skills/music/sample-assembly.md` und reproduzierbares Rezept (`docs/SampleSongRecipe.md` + `docs/examples/hook_2bars_cmaj.mid`).
- **Exportformat-Compliance (LGPL / BSD-3):** 7 Upstream-Quellarchive unter `licenses/sources/`, schriftliches 3-Jahres-Quellenangebot (`licenses/SOURCE_OFFER.md`), bereinigte `THIRD-PARTY-NOTICES.md` & `docs/LicenseStatus.md`, automatisierte `LicenseComplianceTests`, Pack-Gate in `Publish-Portable.ps1` und `Lizenzhinweise` im Über-Dialog.
- **Überspringbarer Einstiegsdialog (`WelcomeWindow`), Demo-Projekt (`DemoProjectBuilder`) & leere Zustände:** Kontexthinweise und direkte Start-Buttons in leerer EditView und MultitrackView, visuelle Gruppentrenner in der Toolbar sowie stärkere Hervorhebung aktiver Spur-Buttons.

## 0.7.11 — 2026-12-19 — Dynamischer Fenstertitel & lesbare Available-Sample-Namen

- **Dynamischer Fenstertitel:** `MainWindow.xaml` hatte noch hartcodiert `WaveBench Pro 0.7.3` stehen; der Titel wird jetzt im Konstruktor direkt aus `BuildIdentity.Version` (`WaveBench Pro 0.7.11`) gesetzt.
- **Lesbare Sample-Namen auch aus `Available/`:** `MaterializeAsync` in `SampleLibrary.cs` behält den lesbaren Dateinamen bei, und `TryResolveLibraryDisplayName` in `MainWindow.xaml.cs` löst Hash-Dateien sowohl aus `Available/` als auch aus `Samples/Imported/` anhand von `Knowledge/InstrumentCatalog/` auf.

## 0.7.10 — 2026-12-19 — Release-Workflow, SHA256-LF, ZIP-Filter & McpServer-Aufteilung

- **Getrennter Release-Workflow (`.github/workflows/release.yml`):** Tag-Pushes (`v*`) laufen nicht mehr doppelt über `ci.yml`, sondern direkt über `release.yml` (Test + Package + automatische Release-Notes aus `CHANGELOG.md`).
- **Paket- & Summen-Hygiene (`scripts/Publish-Portable.ps1`):** `SHA256SUMS.txt` wird mit LF (`\n`, UTF-8 ohne BOM) geschrieben, sodass `sha256sum -c` unter Git Bash/Linux funktioniert; interne Dev-Matrizen (`*_MATRIX.md`) werden aus dem Nutzer-ZIP gefiltert.
- **Assembly-Metadaten (`Directory.Build.props`):** `<Company>` und `<Copyright>` zentral ergänzt.
- **Code-Struktur:** `Mcp/McpServer.cs` von 2.096 auf 1.379 Zeilen verkleinert (`Mcp/McpServer.EditingAndAnalysisTools.cs` ausgelagert).

## 0.7.9 — 2026-12-19 — Lesbare Sample-Dateinamen in EditView, vollständige EN-Statusleiste & Schließen-Dialog

- **Lesbare Samplebibliothek-Dateinamen:** `SampleLibrary` speichert importierte Samples nun unter `<Name>_<kurzerHash>.wav` (statt nur `<64-Zeichen-Hash>.wav`), und `OpenAudio` löst bei älteren Hash-Dateien automatisch den Originalnamen aus dem Katalog auf.
- **Statusleiste (EN):** `Gestoppt – Cursor am Anfang.`, `Aufnahme wird abgeschlossen.`, `Metronom-Klick aktiv/ausgeschaltet`, `Endlosschleife aktiviert/deaktiviert`, `Raster auf …`, `Mixdown als …`, `MIDI-Aufnahme …` und `VST3-Instrument …` in `UiLocalization` ergänzt.
- **Schließen-Dialog (EN):** `ShowSavePrompt` („Speichern / Schließen / Abbrechen“) vollständig lokalisiert.

## 0.7.8 — 2026-12-19 — Struktur-Refactoring, AppDialog/Trace-Hygiene, .resx & Reflection-freie Tests

- **Projektstruktur & Monolith-Abbau:** Über 110 C#-Dateien per `git mv` in `Audio/`, `Vst/`, `Project/` und `Ui/` organisiert; `MainWindow.xaml.cs` von 4.975 auf 3.030 Zeilen verkleinert (`MainWindow.Playback.cs`, `MainWindow.SampleTools.cs`, `MainWindow.VstHosting.cs`).
- **Fehler- & Dialog-Hygiene:** Verbleibende `MessageBox.Show`-Aufrufe in `MainWindow.xaml.cs`, `MainWindow.SampleTools.cs`, `MainWindow.VstHosting.cs`, `ExportDialog.cs`, `SelectionDialog.cs` und `VstPluginDialog.cs` auf `AppDialog` umgestellt; stille Cleanup-`catch`-Blöcke protokollieren über `AppDialog.TraceCatch`.
- **`.resx`-Ressourcen & Reflection-freie Tests:** `Resources/Strings.resx` und `Resources/Strings.en.resx` über `ResourceManager` in `UiLocalization` angebunden; `BindingFlags`-Reflection aus `MainWindowMenuTests.cs` und `UsabilityTests.cs` durch `internal`-Testzugänge ersetzt.

## 0.7.7 — 2026-12-19 — Zentrale Versionierung, Solution/EditorConfig, CI-Release-Automation & UX-Fixes

- **Zentrale Versionierung (`Directory.Build.props`) & Solution:** Version für `WellenEditor.csproj`, `WaveBench.Mcp.csproj` und `scripts/Publish-Portable.ps1` in `Directory.Build.props` vereinheitlicht; `WaveBenchPro.sln` und `.editorconfig` ergänzt.
- **Skripte & GitHub-Hygiene:** `START_WaveBenchPro.cmd` auf `net10.0-windows` aktualisiert, veraltete `build_img.*`-Skripte und interne Agenten-Spuren aus `.gitignore` entfernt, dynamischen Release-Badge in `README.md`/`README.de.md` eingebunden.
- **Automatisierter CI-Release-Job:** `.github/workflows/ci.yml` baut, testet, paketiert (`Publish-Portable.ps1`) und veröffentlicht Releases bei Tag-Push (`v*`) jetzt reproduzierbar direkt aus der GitHub-CI.
- **Sample Factory & Samplebibliothek:** `OpenFolderDialog` startet jetzt im eingestellten Ordner (`InitialDirectory`); Sample Factory zeigt den Zielordner direkt im Dialog an und meldet ihn nach dem Rendern in der Statusleiste.
- **Dialog- & Doku-Bereinigung:** Weitere `MessageBox.Show`-Aufrufe in `MainWindow.xaml.cs` auf `AppDialog` umgestellt und LGPL-Quell-/Relinking-Hinweise in `docs/LicenseStatus.md` konkretisiert.

## 0.7.6 — 2026-12-19 — StudioClipboard, AppDialog-Bereinigung, CI- & Test-Ausbau

- **Einheitliches `StudioClipboard`:** Gemeinsamer typisierter Clipboard-Zustand (`StudioClipboard.cs`) für EditView-Audioauswahlen und MultitrackView-Clip-Batches.
- **Dialog-Vereinheitlichung (`AppDialog`):** Direkte `MessageBox.Show`-Meldungen in den Bearbeitungs-, Effekt-, VST3-Scan- und Instrument-Pfaden von `MainWindow.xaml.cs` auf lokalisiertes `AppDialog` umgestellt.
- **CI & Tests:** Markdown-Link-Check in `.github/workflows/ci.yml` auf `CONTRIBUTING.md`, `SECURITY.md`, `THIRD-PARTY-NOTICES.md` sowie Pfade mit Leerzeichen erweitert; zusätzliche Tests für DE/EN-Rückumschaltung, `StudioClipboard` und ASIO-Konfiguration ergänzt.

## 0.7.5 — 2026-12-19 — Restliche Statusleisten- & Spur-Tooltip-Übersetzungen

- **Statusleiste (EN):** Fehlende Wiedergabe- und Datei-Meldungen (`Wiedergabe gestoppt.`, `Mehrspur-Schleife läuft.`, `Mehrspurprojekt wird gemeinsam wiedergegeben.`, `Schleifenwiedergabe der Auswahl.`, `Endlosschleife aktiv – Stopp beendet die Wiedergabe.`, `Einmalige Wiedergabe der Auswahl.`, `Wiedergabe ab Cursorposition.`, `Instrument-Vorschau aktiv: …`, Datei-Schließen-/Entfernen-Meldungen) in `UiLocalization` ergänzt.
- **Spur-Header-Tooltips (EN):** Tooltips für die Spur-Buttons `R`, `M`, `S`, `Q`, `FX` und `▾` in `ControlTranslationsEn` ergänzt, damit sie auch bei bestehenden Spuren beim Sprachwechsel sofort auf Englisch erscheinen.

## 0.7.4 — 2026-12-19 — Vollständige EN-Lokalisierung, vereinfachte Samplebibliothek & EditingContext-Umbau

- **Vollständige englische UI-Lokalisierung:** Statusleiste (statische und dynamische Meldungen in EditView und MultitrackView), VST-Browser-Platzhalter, alle `+`/`−`/Zoom-/Transport-/Pegelanzeige-/Theme-Tooltips, Spur-`R`-Button, Marker-Dialoge, Samplebibliothek, Sample Factory, Auto-Detect Samples, VST3-Scan-Dialoge, MCP-Einrichtungsdialoge, Effekt-Dialoge (inkl. Presets) und Projekt-Wiederherstellung vollständig ins Englische übersetzt; unnötiges Präfix `Nur dieser Clip:` in EditView entfernt.
- **Samplebibliothek vereinfacht:** Schlanker Hauptdialog mit `Sample-Ordner` und `Ordner öffnen`; Cloud-Sync- und Cache-Optionen in `Erweitert (Cloud-Sync & Cache)` zusammengefasst; verständliche Statusmeldung nach Export/Übernahme.
- **Bedienungsarchitektur (`EditingContextSnapshot` / `MainWindow.Commands.cs`):** Einheitliche Kontextprüfung und Befehlsausführung für `Undo`, `Redo`, `Cut`, `Copy`, `Paste`, `Delete`, `SelectAll`, `Save`, `SaveAs` und `Export`; `Strg+A` funktioniert nun auch in MultitrackView ohne geöffnetes EditView-Dokument; `UpdateUndoRedoState` überschreibt keine MultitrackView-Statusmeldungen mehr.
- **Dokumentations-Matrizen & CI-Bereinigung:** `docs/FUNCTION_MATRIX.md`, `docs/WORKFLOW_MATRIX.md`, `docs/STATE_MODEL.md` und `docs/TEST_MATRIX.md` ergänzt.

## 0.7.3 — 2026-12-18 — Stabilitäts-, MCP-, Lizenz- und Dokumentationsbereinigung

- **Sprachumschalter (Deutsch / English):** Die Oberfläche (Menüs, Tastenkürzel-Hinweise, Tooltips, Dialoge, Seitenleisten und Spurbeschriftungen) lässt sich über `Ansicht → Sprache / Language` sowie in `Einstellungen…` im laufenden Betrieb zwischen Deutsch und Englisch umschalten und wird in `AppSettings.UiLanguage` gespeichert.
- **Fehlerbehandlung (`App.xaml.cs`):** Unbehandelte UI-Exceptions zeigen einen sichtbaren Dialog mit Pfad zu `crash.log` (statt stillem Verschlucken), `crash.log` rotiert ab 1 MB, `TaskScheduler.UnobservedTaskException` wird protokolliert.
- **MCP-Einrichtung (`McpClientInstaller`, `McpServerWindow`):** Vor dem Schreiben fremder Client-Konfigurationen erscheint eine Bestätigung mit Zielpfad; bestehende Dateien erhalten automatisch ein `.bak`-Backup und werden atomisch ersetzt. Startbefehl zwischen Dialog und Installer vereinheitlicht; `--show-ui` und `--headless` dokumentiert.
- **Menü- und Bedienkonsistenz:** Doppelter Eintrag `Projekt → Master-Effektkette…` entfernt (bleibt unter `Effekte → Projekt-Master-Effekte…` und `Master FX`), `Projekt portabel speichern…` in EditView deaktiviert, `WaveformContextMenu` und Clip-Kontextmenü bereinigt, `Tab`-Taste von Wiedergabe getrennt (Fokusnavigation), `Strg+M` im Menü angezeigt.
- **Lizenz- & Build-Hygiene:** Widersprüche zu den mitgelieferten Codec-DLLs in `THIRD-PARTY-NOTICES.md`, `docs/LicenseStatus.md`, `docs/Architecture.md` und `Publish-Portable.ps1` behoben; ZIP enthält Top-Level-Ordner `WaveBenchPro-<version>/` und schließt interne Entwicklerdokumente aus.

## 0.7.2 — 2026-12-17 — Metronom, Quantisierung (`Q`) und Multi-Format-Export

- **Metronom-Klick (`♩`):** Taktgenauer Klick in der Mehrspurwiedergabe und -aufnahme, ohne Einfluss auf den Mixdown.
- **Quantisierung pro Spur (`Q`):** Linksklick richtet VSTi-MIDI-Noten (inkl. VSTi-Neurender) bzw. Audio-Clips auf `1/16` aus; Rechtsklick bietet `1/4`, `1/8`, `1/16`, `1/32` mit vollem Undo/Redo.
- **Export & Mixdown:** WAV, MP3, FLAC, OGG Vorbis und Opus in EditView-Export, Stapelkonvertierung und Projekt-Mixdown verfügbar.
- **Oberfläche:** Dauerhafter `Effekte…`-Button in EditView, `Effektkette (Native & VST3)…` im Menü, `Undo/Redo` und Zeitleiste weiter rechts, Blockwiedergabe in `Einstellungen…` verschoben, Platzhalter `Rauschminderung (nicht verfügbar)` entfernt.

## 0.7.1 — 2026-12-16 — Bedienungskorrekturen und U09-Dateigruppierung

- Unabhängige EditView-Dateien erscheinen im Mehrspurmodus unter dem eingeklappten Bereich `Weitere geöffnete Dateien (nicht im Projekt)`.
- Stabile Dateireihenfolge beim Anklicken von Projektdateien in EditView; kontextabhängiges `_Effekte`-Menü in MultitrackView; `VST3-Effektbrowser anzeigen` als Toggle mit Suchfokus.
- Getrennte `Stopp`- und `Pause`-Tasten, `Alle M`/`Alle S`-Umschalter, Datei-Plus legt je ausgewählte Datei eine eigene Spur an.

## 0.7.0 — 2026-12-11 — Neue Studio-Oberfläche und direkte Clipbearbeitung

- Reduzierte Studio-Oberfläche mit hellem/dunklem Farbschema, unabhängig einklappbaren Projekt-/Dateispalten, vertikalem Zoom/Scroll und VST-Browser.
- Isolierte Clipbearbeitung im EditView mit Rückkehr in dieselbe Projektplatzierung.
- Zweispaltige Effektketten (Katalog links / Kette rechts) mit Suche, Drag-and-drop und Vorhörfunktion.
- Mehrfachauswahl von Clips, Gruppenverschieben/-kopieren/-wiederholen, Stage-73-V-Hostfix und direkter Notenstopp.

## 0.6.2 — 2026-12-09 — Live-MIDI, VSTi und direkter Mehrspur-Workflow

- VSTi direkt in Multitrack hinzufügen und per MIDI aufnehmen mit live wachsender Wellenform.
- Gemeinsamer Ein-Stream-Mixer (`MultitrackWaveProvider.SetLiveOverlay`), eigenständige `WaveBench.Mcp.exe`, Projektformat v5.
