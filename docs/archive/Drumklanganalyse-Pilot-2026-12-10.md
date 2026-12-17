# KI-Drumklanganalyse — Pilot vom 10.12.2026

## Tatsächlicher Umfang und Ergebnis

Ausgeführt über den vorhandenen stdio-MCP-Server der öffentlichen 0.6.2, Quellcommit
`e5b5853ea4860665b05f715e0d401f572f93c2f7`. Handshake und `tools/list` mit 27 tatsächlichen
Werkzeugen gespeichert; Parameterschemata wurden vor dem Rendern gelesen.
Keine Hermes-/9Router-Konfiguration geändert, kein neuer Dienst/API-Verbrauch,
keine Desktopübernahme und kein exklusives Audiogerät verwendet.

| Kennzahl | Tatsächlich |
|---|---:|
| Einträge im vorhandenen Instrumentenkatalog | 33 |
| Mit get_instrument_details inspiziert | 3 |
| Mit audition_instrument_presets untersucht | 2 |
| Programmindizes je untersuchtem Instrument | 0 und 1 |
| Einzelnoten-Renderinstrumente | 2 |
| Einzelnoten je Instrument | 36, 38, 42 auf Kanal 1 |
| Velocity-Stufen | 64, 100, 127 |
| Erzeugte Einzelproben | 36 (zwei begrenzte Durchläufe zu je 18) |
| Verschiedene WAV-Hashes einschließlich Stille | 4 |
| Technisch stumme Proben | 18 |
| Nicht stumme Proben | 18, entsprechend 3 verschiedenen WAV-Inhalten |
| Fein kategorisierte/bestätigte Drumrollen | 0 |
| Spielbare vollständig bestätigte Kits | 0 |
| Als unvollständig markierte Stil-/Kitentwürfe | 6 |

Die WAVs belegen echte Renderausgaben, keine erfundenen Presets. Die drei Noten sind
repräsentative Proben, keine Behauptung einer GM-Belegung. Es wurde kein Bereichsscan
0–127 und keine vollständige Instrumenten-/Presetanalyse durchgeführt.

## Inventar und Grenzen der Presetquellen

- **Arturia CMI V 1.5.1.3457:** generische ProgramLists, keine aussagekräftigen
  Klangnamen und keine gefundenen `.vstpreset`-Dateien. Die zwei Audition-Programme
  unterscheiden sich technisch. Die separaten Einzelnoten von Programmindex 0 waren
  dagegen alle stumm. Diese Abweichung bleibt als Reproduktions-/MCP-Lücke offen;
  daraus wird kein brauchbarer Arturia-Drumklang abgeleitet.
- **BucketPops 1.1.5:** 64 benannte Programme, darunter Kitbezeichnungen. Die Audition
  von „Classic 1“ und „Classic 2“ lieferte gleiches Audio, der Toolbefund lautet
  ProgramChange unwirksam. Die drei Einzelnoten erzeugen unterschiedliche Inhalte,
  aber die getesteten Velocity-Stufen je Note sind bitgleich. Keine wirksame
  Velocity-Dynamik und kein verlässlicher Presetwechsel werden behauptet.
- **HALion Sonic 7.1.0:** im lokalen Katalog vorhanden, im frisch inspizierten Zustand
  keine geladenen Programme, keine gefundenen `.vstpreset`-Dateien. Kein zugänglicher
  spielbarer Sound belegt. Keine Herstellerdatenbank verändert. Neuere HALion-Fixes
  im Entwicklungsstand werden nicht rückwirkend dem Release zugeschrieben.
- **Groove Agent:** nicht im vorhandenen 33-Einträge-Katalog gefunden; das ist kein
  vollständiger Scan aller Datenträger und kein Nachweis genereller Inkompatibilität.

Die Herstellerdatenbanken von Arturia/Steinberg wurden nicht geöffnet, verändert oder
als vollständig erfasst ausgegeben. Katalogeinträge sind ein vorhandener Cache, kein
erneuter vollständiger Plugin-Scan. Nutzungsrechte sind unbekannt; private Auswertung,
keine Samples, Presets oder Plugin-Dateien auf GitHub/Cloud veröffentlicht.

## Lokale Lieferdateien

Unter `Dokumente\WaveBenchLibrary\DrumPilot-2026-12-10`:

- `inventory.json`, `*-details.json`, `*-audition.json`, `handshake.json`, `tools.json`.
- `Samples/*.wav`: 36 unveränderte Originalproben, 48 kHz Stereo Float; insgesamt
  15.208.488 Bytes. Keine Normalisierung und kein Abschneiden von Transienten/Ausklingzeit.
- `InstrumentCatalog/*.json`: Plugin-ID/Version, tatsächlicher Index, Note/Kanal/Velocity,
  Renderparameter, relative WAV-Referenz, SHA-256, Messungen, Stumm/Unklar und Prüfstatus.
- `Knowledge/InstrumentCatalog`: gemeinsames Bibliotheksschema mit 4 Inhalts-IDs.
- `Pilot-Uebersicht.csv`, `pilot-summary.json`: lesbare Übersicht und echte Zählwerte.
- `DrumKits` und `Knowledge/MusicStyles`: Italo Disco, Schlager/Discofox, Synthpop,
  Synthwave, House und Techno. Alle unbestätigten Rollen sind null/fehlend. Tempo und
  Rhythmus sind Empfehlungen; es wird kein fertig zusammengestelltes Kit behauptet.

Rohwerte (Peak/RMS/Clipping, Spektralverteilung/-schwerpunkt, Tonalität/Dynamik soweit
vorhanden) bleiben von Bewertungen getrennt. Attack/Decay sind im Einzelkatalog
ausdrücklich unbekannt. Die grobe Audition-Rolle beweist keine feine Drumkategorie.
Hashduplikate sind markiert. Programmnamen werden nicht als gesicherter Pluginzustand
ausgegeben; vollständige Zustandssicherung der Proben ist noch nicht bestätigt.

## Wiederaufnahme und Hermes-Bedienung

`scripts/drum_pilot.py --exe <WaveBench.Mcp.exe> --output <Pilotordner> --render`
führt nur die begrenzten Gruppen aus. Unveränderte Kandidaten mit passendem SHA-256
werden nicht neu gerendert. Details und Audition bleiben als Checkpoints erhalten.
`scripts/finalize_drum_pilot.py <Pilotordner>` erzeugt die lesbare Übersicht und
gemeinsamen Metadaten; vorhandene Feedbackdateien werden nicht überschrieben.
Der Ordner lässt sich in den neuen Bibliothekseinstellungen lokal einbinden;
`search_library`, `get_library_kit` und versionierte Bewertungen verwenden dieselben IDs.

Für Hermes: zuerst `get_library_status`, passende `search_library`/`get_library_kit`
und `get_music_skill` aufrufen. Unklare Proben vor Verwendung hören. Keine stummen
Proben wählen, keine fehlende Rolle erfinden, Bewertungen nur nach wirklichem
Betreiberfeedback speichern. Neue Varianten lokal rendern und erst nach Prüfung
ausdrücklich mit `save_library_sample` übernehmen.

## D01–D07 und notwendige Erweiterungen

D01 teilweise: vorhandenes Inventar und drei echte Inspektionen, keine vollständige
Presetabdeckung. D02 technisch: Arturia und anderes Instrument geprüft, Hörabnahme
offen. D03: WAVs/Katalog vorhanden, feine Kategorien offen. D04: Hashbasierte Wiederaufnahme
implementiert und erneut ausgeführt: alle 36 Checkpoints bitgleich erhalten, keine
neuen Katalogeinträge und kein Neurendern unveränderter Kandidaten. D05 offen: kein belegtes vollständiges
instrumentenübergreifendes Kit, deshalb keine fingierten Testpattern-WAVs/Projekte.
D06: Feedbackspeicherung und Auswahlgewichtung im Bibliotheksdienst automatisch
geprüft; kein echtes Betreiberurteil vorgetäuscht. D07: Fehler-/Lückenbefunde dokumentiert.

Gezielte Folgepunkte: reproduzierbarer Snapshot bei Einzelrendern, konsistente
ProgramChange-Anwendung zwischen Audition und Einzelnoten, program-/instrumentbezogene
Noten-/Velocity-Mappings und fachlich bestätigte Unterkategorien. Die sechs neuen
Bibliothekstools schließen Suche/Speichern/Feedback, aber nicht diese Klanglücken.
Begrenzte VST-Worker-Zeitlimits sind vorhanden; keine unbegrenzten Wiederholungen.

Gemäß beigefügtem Auftrag: „Pilot zuerst abnehmen, anschließend vollständigen Scan
freigeben.“ Der Vollscan bleibt daher **AWAITING_APPROVAL**. Vorher CMI-Widerspruch
klären und die drei BucketPops-Kandidaten hören; danach erst Umfang/Platz abschätzen.
