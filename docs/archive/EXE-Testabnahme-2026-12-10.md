# Noch ausstehende Tests der EXE — Prüfung vom 10.12.2026

## Zusatzauftrag: offene EXE-Tests prüfen

Diese Liste ergänzt die historische [Gesamtmatrix](TODO-und-Testabnahme.md) und trennt
die öffentliche 0.6.2 vom neuen Test-Build. Ein grüner xUnit-Lauf ist keine praktische
Windows-/Hörabnahme. Frühere Ergebnisse gelten nur für das jeweils belegte Szenario.
Geplante Produktfunktionen werden nicht als bloß fehlender Test ausgegeben.

## Identitäten und neue automatische Nachweise

Öffentliches 0.6.2-Paket: Commit `e5b5853ea4860665b05f715e0d401f572f93c2f7`,
Tree `3f21dac4c1bc625279e3eb4453fb941a11a57be5`; Tag und BUILD stimmen überein.
Editor-Hash `69d6a5356c66ca947b04e0e990e302efae23456701c779a47396e976dc21a0b7`,
MCP-Hash `07c9720e4a0101c5757b0bc1a955a26ccaa9a21c67c87c1e2d71991fa81a7466`.
Beide vorhandenen Release-EXEs erneut gehasht, nicht nur Versionsnummern verglichen.

Aktueller Entwicklungsstand: Branch `codex/library-drums-manual-2026-12-10`.
Build-/Commit-/Hashnachweis der fertig abgelegten EXEs wird separat im Testordner
geführt. Der neue Test-Build erweitert die Funktionalität gegenüber öffentlicher 0.6.2;
gleiche Basisversionsnummer bedeutet keine identische EXE.

Am 10.12. erneut ausgeführt: Baseline 521 Editor-Tests, danach 538 Editor-Tests und
21 MCP-Tests bestanden. Zwei vorhandene xUnit-Analyzerwarnungen bleiben bestehen.
17 neue Editorfälle prüfen Bibliotheks-/Datensicherheit; zwei zusätzliche MCP-Tests
prüfen echten JSON-RPC-Rundlauf, Grenzen, Bewertungen, Neustart und Clipübernahme.
TRX: `Arbeitsauftraege-Baseline.trx`, `Arbeitsauftraege-Final.trx`, `Library-MCP.trx`.
Handbuch: 107 Tag-XAML-Menüeinträge inventarisiert, Kapitelstruktur und Links geprüft.

Nachtrag Paketprüfung: tatsächlich abgelegte `WaveBenchPro.exe --mcp --headless` und
`WaveBench.Mcp.exe` bestanden Handshake, 33 Tool-Schemata, Bibliotheksübernahme in
beide Ziele mit Hashabgleich, Kit-Abfrage, Sample-Clipübernahme, portables Speichern/
Wiederöffnen, WAV-Mixdown und Metadaten-/Feedback-Neustart in neuen Prozessen.
Isolierte Einstellungen und synthetisches Audio; keine produktive Konfiguration geändert.
Buildquelle `5a59658326da17e0583ef805cfb70778d92132a3`;
Editor `3355ef44b99201697cdcd235aa9519ef11af8030a3eb967e91eead43ff840ad7`,
MCP `327f7cc763c1906fd695e1c300c31b495a63d930d832ce6be5b168e21ea6aed3`.
Die folgende Praxismatrix bleibt dadurch nicht automatisch abgenommen.

Neuester Test-Build: `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\Samplebibliothek-Test-20261210`.
Die ältere EXE im Stammordner blieb wegen einer aktiven bestehenden MCP-Verbindung
unangetastet. Je neuester Paket-EXE außerdem `DHDL Demo.wav` auf zwei Spuren portabel
gespeichert/wieder geöffnet; Originalhash unverändert. Feedbackbereitstellung im
konfigurierten Syncziel tatsächlich nachgewiesen; Provider-Synchronisierung unbekannt.

## Priorisierte praktische EXE-Abnahme

| Priorität / Bereich | Noch konkret an der tatsächlichen EXE auszuführen | Erfolgskriterium |
|---|---|---|
| P0 UI-01/04/05 | WAV in EditView; zwei WAVs direkt in Multitrack; Strg+O mit Audio/Projekt; Explorer-/Dateilisten-Drop auf Spur/freie Fläche; Abbruch und Undo/Redo | Richtige Ansicht/Zielspur/Position, keine Teilimporte oder ungewollte Projektanlage |
| P0 UI-02/07, MIDI | VSTi direkt hinzufügen; Sound laden; echtes Keyboard wählen; mit WAV spielen/aufnehmen; Stopp, Save/Close/Reopen | Audio, MIDI und Klangzustand bleiben erhalten, keine Begleitspur verloren; persönliche Hörprüfung |
| P0 HALion | Geladenen, hörbaren HALion-Sonic-Sound mit physischem MIDI und WaveBench-Vorschau prüfen; Zustand nach Wiederöffnen | Tatsächlich hörbarer Sound außerhalb der Bildschirmklaviatur; der alte Test mit ungeladenem Instrument bewies das nicht |
| P0 UI-06, T02 | Eine Quelle zweimal einsetzen; eine Clipkopie bearbeiten, übernehmen/verwerfen; Auswahl/Cursor/Zoom/Scroll und Undo | Andere Instanz/Original unverändert; Rückkehr an richtige Spur/Position |
| P0 T03, UX03 | Projektwechsel nach Play/Stop, Save/Discard/Cancel, Speichern unter, fehlende Medien, portables Projekt aus anderem Pfad | Keine unnötige Savefrage nur durch Transport; tatsächliche Änderungen geschützt; sichere Wiederzuordnung |
| P0 A08/A09/HW02 | Kurze reale Mikrofonaufnahme in beiden Ansichten, Finalisierung, simulierte Geräte-/Plattenfehler, offene Clipkopie nach Prozessabbruch retten | Bereits aufgezeichnetes Audio und Arbeitskopien gesichert; verständliche Fehlerpfade |
| P0 VST01/02 | Reale native-/VST-Spurketten, Einzel-/Ketten-Bypass, Plugin-GUI/State/Tails; bearbeitetes/geteiltes VSTi erneut rendern | Hörvergleich Playback/Export/Reopen; kein Verlust der Audiobearbeitung, keine veralteten Rendercaches |
| P0 B01–B04 | Bibliothekseinstellungen in Windows ändern/neustarten; echtes Drive gespiegelt und gestreamt, Online-only-WAV; lokal/sync/beide exportieren | Vollständige lokale Bereitstellung vor Nutzung, gleiche Hashes, korrekte Teilerfolge und Offlinefehler |
| P0 B05/B06 | Langsame Drive-Synchronisation/Netzunterbrechung während kurzer Wiedergabe/Aufnahme; echter Platzmangel/Abbruch/Konflikt | Kein Cloudzugriff im Audio-Callback, Aufnahme bleibt rettbar; kein stilles Überschreiben |
| P1 UX01/H04 | Menüs/Dialogs und Rückkehrzustand bei 100/125/150/200 % DPI; aktuelle Screenshots der Ziel-EXE | Aktiv/deaktiviert/Hover unterscheidbar, keine abgeschnittenen Knöpfe, echte 0.6.2-Bilder für Releasehandbuch |
| P1 H03/H13 | Anfängerfolge WAV-Schnitt → Projekt → WAV/VSTi → MIDI → Clipedit → Save → Export; alle Tastaturkontexte | Ohne Entwicklerwissen möglich; Strg+Umschalt+N-Konflikt getrennt reproduzieren |
| P1 TS01–03 | BPM-/Halb-/Doppeltempo, 100↔120/130→120, Loopnähte, Stereo/Pitch/Timing, Export und Reopen | Keine kumulative Taktdrift, dokumentierte Messgrenzen und menschliche Hörprüfung |
| P1 WAV-Export | Auswahl/Gesamtdatei, WAV 16/24 PCM und 32 Float, Spur/Mix, Abbruch/Überschreiben mit unabhängigem Decoder | Rate/Kanäle/Länge/Bit-Tiefe stimmen; kein behaupteter RF64-Support |
| P1 PKG01 | Vollständiges Testpaket auf sauberem Windows ohne SDK starten | Start, WAV, Projekte, Export, Fehler und Dokumentation funktionieren |
| P1 D02/D05/B08 | BucketPops-Kandidaten hören, CMI-Einzelrender-Stille klären, Kitrollen bestätigen; danach Hermes-Suche/Übernahme/Neustart praktisch prüfen | Erst echte Rollen, dann sechs reproduzierbare Stilpattern; keine erfundenen Kits |
| P2 PERF01 | Startzeit/RAM, lange WAV und viele Spuren, Scroll/Peak-Cache/Samplezoom | Gemessene Werte statt unbelegter 60-FPS-/GPU-Zusagen |

## Grenzen und zurückgestellte Arbeit

- **Master-VST-Live-Wiedergabe** fehlt im vorhandenen Pfad; zunächst Implementierungsauftrag,
  anschließend Playback-/Export-Parität testen. Als Einschränkung im Handbuch beschrieben.
- **RF64, Hüllkurven und weitere DAW-Funktionen** sind Entwicklungsrestpunkte der alten
  Matrix; kein Test kann fehlende Implementierung ersetzen.
- **ASIO und komprimierte Formate** gehören zum Vollprofil, nicht zum öffentlichen
  WAV-/WASAPI-Paket. HW03/BUG-075 (ASIO-Handle-Retention) bleibt im Vollprofil offen.
- **HW04/T01-lang**: längere Aufnahme-/Last- und 60-Minuten-Läufe nur nach gesondertem
  Auftrag. Der historische 66-Minuten-Wiedergabetest ist keine aktuelle Langzeitaufnahme.
- **Drum-Vollscan** erst nach Pilotabnahme gemäß dem beigefügten Auftrag.
- Aktuelle 0.6.2-Screenshots und vollständige praktische Handbuchabnahme fehlen;
  alte 0.4.1-Bilder werden nicht als aktuelle Nachweise verwendet.

## Gesammelter interaktiver Abnahmeblock

Sinnvolle erste Sitzung: Direktimport/Drop/Abbruch → Clipkopie/Rückkehr → Projektwechsel/
portabel → DX7 und HALion mit Keyboard → kurzer WAV-Export → Drive online/offline.
Für jeden Block EXE-Hash, Datum, Hardware/Treiber/Puffer, Schritte und Soll/Ist festhalten.
Erst danach DPI-/Fehler-/Performancematrix erweitern.

Es wurde keine Fokus-, Maus-, Tastatur- oder Desktopübernahme ausgeführt.
AGENTS.md verlangt: „Maus, Tastatur, Fokus oder Desktop nur mit ausdrücklicher
Zustimmung übernehmen.“ Eine solche Zustimmung für diese Aufgabe liegt nicht vor.
Exklusive Audiogeräte und erhebliche Last wären zusätzlich vorher anzukündigen.
Öffentliche Freigabe und Betreiberabnahme bleiben getrennt vom Test-Build.
