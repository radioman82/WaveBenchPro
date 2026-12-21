# Samplebibliothek — lokaler Entwicklungsstand

Die [Bedienungsanleitung](Bedienungsanleitung.md) und der [User Guide](UserGuide.md) beschreiben das aktuelle Paket.

## Bedienung / operation

**Werkzeuge → Samplebibliothek…** öffnet die kompakte Einstellung. Einen vorhandenen
lokalen Bibliotheksordner wählen, optional einen Drive-/NAS-/OneDrive-/Dropbox-Ordner,
Bibliothek aktivieren und Speicherziel Lokal/Synchronisationsordner/Beide einstellen.
Cachepfad ist optional; die Transfergrenze ist in MiB je Datei angegeben.
**Pfade prüfen** meldet Dateisystem-Erreichbarkeit, keine Cloud-Bestätigung.
**Speichern** hält die Einstellungen für GUI und MCP in derselben Benutzerkonfiguration.
Keine Anmeldung/Zugangsdaten werden in WaveBench gespeichert.

Für isolierte Paketprüfungen kann der gestartete Prozess `WAVEBENCH_SETTINGS_PATH`
auf eine separate JSON-Datei setzen. Ohne diese Variable gilt der normale
Benutzer-Einstellungsordner. Die Paketprüfung verändert damit keine produktiven Einstellungen.

In English: open **Tools → Sample Library…**, choose
an existing local root and optional filesystem sync root, enable the library and choose
Local/Sync folder/Both. Save persists the same settings for GUI and MCP. Reachable
means filesystem-accessible; provider synchronization remains unknown. No cloud account
is required.

Die konfigurierten Wurzeln erscheinen als Orte in den Öffnen-/Speichern-/Exportdialogen.
Audio aus diesen Wurzeln wird vor dem kontextbezogenen Öffnen/Import vollständig lokal
bereitgestellt; Multitrack, Strg+O und Explorer-Drops verwenden den gemeinsamen Import.
Ein Projekt wird niemals automatisch in die Bibliothek verschoben.

**Sample Factory...** bietet eine ausdrückliche Bibliotheksübernahme. Bei Aktivierung
rendert sie zuerst unter der lokalen Bibliothek und stellt anschließend die Dateien
in den gewählten Zielen bereit. **Exportieren...** bietet für WAV ein entsprechendes,
standardmäßig ausgeschaltetes Kontrollkästchen. Normale Exporte bleiben eigenständige
Dateien. In English: explicitly tick the library option in Sample Factory or WAV Export
to copy outputs to the configured library destinations. No automatic upload of every
recording, plugin or preset takes place.

Lokale Medien unter `Available` sind dauerhaft und können von Projekten referenziert
werden. **Transfer-Cache leeren** löscht nur eigene, nicht aktiv gesperrte Transferreste;
keine Bibliothek, keine Aufnahmen, keine Undo-Medien und keine dauerhaften Projektquellen.
Portable Projekte weiterhin mit dem bestehenden portablen Speichern einschließlich
Assets sichern. Bibliotheksdateien werden nicht automatisch gelöscht.

## Dateistruktur und Integrität

Vorhandene Verzeichnisse werden nicht umgebaut. Erzeugte Dateien verwenden:

| Relativer Pfad | Inhalt |
|---|---|
| `Samples/Imported/<sha256>.wav` | Inhaltsadressierte validierte WAVs |
| `Knowledge/InstrumentCatalog/<sha256>.json` | Metadaten v1 pro Inhalt |
| `Knowledge/Metadata/<uuid>.json` | Neue Version einer Kategorie-/Tagkorrektur |
| `Knowledge/Experience/<uuid>.json` | Getrenntes ausdrückliches Betreiberfeedback |
| `DrumKits/*.json` | Kits mit stabilen Sample-IDs und offenen Rollen |
| `Knowledge/MusicStyles/*` | Getrennte Stilregeln, keine automatische Modellschulung |
| `Recovery/*.wav` | Vollständige lokale Kopien für Wiederholung/Fehlerrettung |
| `Available/<sha256>.wav` | Dauerhaft lokal bereitgestellte Projektmedien |
| `Generated/<uuid>` | Lokale Factory-Ergebnisse vor Bibliotheksübernahme |

Samples/Bass, Drums, Synths, Vocals, Effects, Instruments, Loops und Exports können
als vorhandene Struktur eingebunden bleiben; der Rebuild verschiebt keine WAVs.
Die stabile Inhalts-ID ist SHA-256. Identische Ziele schreiben nicht doppelt.
Bestehender gleicher Inhalt wird wiederverwendet; anderer Zielinhalt führt zu CONFLICT.
Neue Zielkopien werden im Zielordner temporär geschrieben, validiert und ohne
Überschreiben umbenannt. JSON-Grundeinträge sind unveränderlich; Korrekturen und Feedback
werden als neue Dateien angelegt. Parallele Änderungen gehen dadurch nicht still verloren.
Verzeichnis-Umbenennungen sind vom Dateisystem abhängig; keine universelle Crashgarantie.

Katalogschema v1: `id`, `relativePath`, `sha256`, `format`, `bitsPerSample`, `sampleRate`,
`channels`, `durationSeconds`, `category`, `styles[]`, `bpm`, `key`, `origin`, `license`,
`source`, `analysis`, `schemaVersion`. Unbekannte Werte sind `null` bzw. `unknown`.
`source` kann die Factory-Provenienz oder Plugin-/Preset-/Notenparameter des Drum-Piloten
enthalten. Automatische Messungen ändern keine Betreiberbewertungen.
JSON-Beispiel, gekürzt:

```json
{"id":"<sha256>","relativePath":"Samples/Drums/kick.wav","sha256":"<sha256>",
 "format":"WAV","bitsPerSample":24,"sampleRate":48000,"channels":2,
 "durationSeconds":0.6,"category":"kick","styles":["italo-disco"],
 "bpm":null,"key":null,"origin":"unknown","license":"unknown","schemaVersion":1}
```

Ein Kit enthält `id`, `style`, `roles` (Rolle → Sample-ID oder null), `missing_roles`
und optional `alternatives`, `gain`, `pan`, `velocity_recommendation`, `choke_groups`.
Ein Stil enthält `id`, `kit_id`, Tempoempfehlung und Rhythmus-/Klangregeln.
Bewertungen: Sample-ID, Stil, -5 bis +5, Kommentar, Rolle, UTC-Datum. Suchergebnisse
liefern die Feedbackereignisse und priorisieren bewertete Samples. Unbestätigte Pilotkits
werden ausdrücklich als unvollständig geführt.

## MCP-Schemata und Beispiele

`tools/list` der tatsächlich verwendeten EXE ist maßgeblich (aktuell 33 Werkzeuge: 27 Kernwerkzeuge plus 6 Bibliothek-Werkzeuge).
dieser Entwicklungsstand: 33 Tools. Bibliotheksoperationen lesen die konfigurierten
Wurzeln und begrenzen relative Pfade darauf. Traversal, absolute Quellpfade, ADS und
Symlinks/Junctions werden abgewiesen. Cloud-Platzhalter dürfen normale Datei-I/O zur
Bereitstellung verwenden. Keine Drive-API und keine Hermes-/9Router-Konfigurationsänderung.

| Tool | Parameter |
|---|---|
| `get_library_status` | keine; enabled, roots/reachable/error, destination, cache; Synchronisierung unknown |
| `search_library` | optional category, style, text, min_bpm, max_bpm; rebuild bool und root local/sync zum expliziten Indexaufbau |
| `load_library_sample` | id erforderlich; optional insert_into_project=false, track_index (0-basiert, bei Einfügen erforderlich), start_bar (1-basiert) |
| `save_library_sample` | root und relative_path erforderlich; optional category, style, origin, license |
| `get_library_kit` | optionale id; sonst Kit-/Stilübersicht |
| `update_library_metadata` | id erforderlich; optional category, tags[]; bei rating (-5..5) operator_confirmed=true erforderlich, optional style/comment/role |

```json
{"name":"search_library","arguments":{"category":"kick","style":"italo-disco"}}
{"name":"search_library","arguments":{"rebuild":true,"root":"local"}}
{"name":"load_library_sample","arguments":{"id":"<id>","insert_into_project":true,"track_index":0,"start_bar":1}}
{"name":"save_library_sample","arguments":{"root":"local","relative_path":"Generated/new.wav","category":"kick","license":"unknown"}}
{"name":"update_library_metadata","arguments":{"id":"<id>","style":"house","rating":4,"comment":"Betreiber: passt","operator_confirmed":true}}
{"name":"get_library_kit","arguments":{"id":"pilot-italo-disco"}}
```

Nur tatsächlich vom Betreiber geäußertes Feedback darf als solches eingetragen werden.
Tags/Kategorien können unabhängig davon ergänzt werden. Feedback und Tagkorrekturen
werden zuerst dauerhaft lokal gespeichert und entsprechend dem konfigurierten
Speicherziel atomar im Synchronisationsordner bereitgestellt. Teilerfolge werden
je Ziel gemeldet; eine abgeschlossene Cloud-Synchronisierung wird nicht behauptet.

## Sample Factory 2.0 (Inventar, Eimer, Qualitätsgates & Suche)

- **Preset-Inventar (`%LOCALAPPDATA%\WaveBenchPro\preset_inventory.json`):** Automatischer Scan über `Werkzeuge → Sample Factory…` (bzw. MCP `sample_factory_batch` mit `action: "inventory"`) probt VST3-Programme und `.vstpreset`-Dateien isoliert über `--vst-job` (inkl. Register-Probe C2/C3/C5). Plugins ohne Programme/Presets werden als `unsupported` geführt; abgestürzte Worker markieren nur das betroffene Instrument als `failed`.
- **6 kanonische Eimer (`SampleBuckets`):** `Bass`, `Pad`, `Keys`, `Lead`, `Pluck`, `Drums` — abgeleitet aus der gemessenen Audio-Klassifikation (`VstAudioProbe`), nicht aus Plugin-Namen.
- **Erweiterte Manifest-Felder (`sample_manifest.json`):** Optional und abwärtskompatibel: `bucket`, `programName`, `programIndex`, `presetPath`, `presetHash`, `register`, `bars`, `audioHash`, `tags[]`.
- **Qualitätsgates & `rejected.json`:** `SampleGate` verwirft Stille (`< -50 dBFS`), Clipping, DC-Offset, zu kurze Dateien, Einzelimpuls-Spikes, Duplikate (per Audio-SHA-256) sowie fehlerhafte Loop-Nähte (nur bei Loop-Rollen; `Drums`/`OneShot` ausgenommen) und protokolliert sie mit Messwerten in `rejected.json`.
- **Kompakt-Index & Suche:** Beim Schreiben von `sample_manifest.json` entsteht automatisch `sample_index.json` (Zähler nach Eimer, Instrument, Tonart, BPM-Bereich). Das MCP-Tool `search_samples` durchsucht das Manifest nach `bucket`, `key`, `register`, `bars`, `min_bpm`/`max_bpm`, `text`, `limit` und `random_seed`.
`sample_factory_batch` verwendet optional `use_library=true`; Ausgabe enthält pro
Datei `library_results`. Bestehende `scan_samples`, `analyze_audio`, `add_clip` und
`get_music_skill` bleiben nutzbar. Musik zuerst in Bibliothek und Kits suchen; neue
Renderings erst bei Bedarf. Zusätzliche Sequencer-Oberfläche ist nicht erforderlich.

## Fehler und verbleibende Abnahme

Fehler erscheinen im vorhandenen MCP-Fehlerformat `isError=true`, Text mit Prefix.
Wichtige Codes: LIBRARY_DISABLED, ROOT_NOT_CONFIGURED, ROOT_UNAVAILABLE, INVALID_ROOT,
INVALID_PATH, UNSAFE_LINK, INVALID_AUDIO, INCOMPLETE_FILE, HASH_MISMATCH, CONFLICT,
CACHE_LIMIT, SAMPLE_UNAVAILABLE, SAMPLE_NOT_FOUND und OPERATOR_FEEDBACK_REQUIRED.
Bei Speichern gelten `saved_local`, `provided_for_sync_unconfirmed`, `same_target`,
`failed` oder `cancelled` getrennt je Ziel. `RecoveryPath` erlaubt erneute Übernahme.
Nach begonnener Übernahme bleibt die vollständige lokale Kopie auch bei Teilerfolg.
Ein Fehler vor vollständiger Quellkopie verändert die Originaldatei nicht.

Automatisiert geprüft: lokale Ordner, simuliertes nicht erreichbares Syncziel,
Hashkonflikt, Duplikat, Abbruch, Cache-Lock, portable Projekte und Feedback-Neustart.
Dies ist keine echte Drive-Desktop-Abnahme. Gespiegelte/gestreamte Online-only-Dateien,
Provider-Abmeldung, langsame Synchronisation bei Aufnahme/Wiedergabe, echter Platzmangel
und Windows-Dialoge müssen praktisch geprüft werden. Keine bestätigte Cloud-Synchronisation.
Die Dateisystemenumeration überspringt Reparse-Verzeichnisse konservativ; Dateien in
solchen Drive-Verzeichnissen gegebenenfalls direkt auswählen statt Rebuild voraussetzen.
Die Transfergrenze gilt pro Datei, nicht als globales Festplattenkontingent.
