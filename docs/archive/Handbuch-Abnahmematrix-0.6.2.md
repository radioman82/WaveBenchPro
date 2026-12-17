# Benutzerhandbuch 0.6.2 — Funktions- und Abnahmematrix

Prüfdatum: 10.12.2026. Ziel ist das öffentliche WAV-/WASAPI-Paket.
Tag `v0.6.2` (annotiert), Commit `e5b5853ea4860665b05f715e0d401f572f93c2f7`,
Tree `3f21dac4c1bc625279e3eb4453fb941a11a57be5`.
`BUILD.json` und vorhandene Release-Dateien nennen dieselben Identitäten.
SHA-256 Editor: `69d6a5356c66ca947b04e0e990e302efae23456701c779a47396e976dc21a0b7`.
SHA-256 MCP: `07c9720e4a0101c5757b0bc1a955a26ccaa9a21c67c87c1e2d71991fa81a7466`.
Beide Dateien wurden neu gehasht; Metadaten/Herkunft des öffentlichen Pakets werden
getrennt vom aktuellen Entwicklungsbuild behandelt.

Status: P = am Paket praktisch über einen Produktionspfad geprüft; I = anhand des
Release-Codes implementiert, Windows-Bedienabnahme offen; E = eingeschränkt;
N = außerhalb dieses Releases. Codebefund ist keine GUI-Abnahme.

| Kapitel / Bereich | Status | Nachweis / Rest |
|---|---|---|
| 01 Paketidentität | P/I | Hash-/Tag-/Commit-/Profilabgleich; sauberer Rechner ohne SDK noch offen. |
| 02 Oberfläche | I | XAML des Tags inventarisiert; horizontale Kategorien vorhanden; DPI/aktuelle Bilder offen. |
| 03 WAV-EditView | I | Commands vorhanden; komplette reale Schnitt-/Auswahl-/Undo-Folge offen. |
| 04 Direktimport | I | ContextActions/ContextWorkflowTests vorhanden; Dialog, Explorer-Drop und Klickmessung offen. |
| 05 VSTi/MIDI | E | Historischer DX7-Produktionspfad mit Audio/MIDI/State; physisches Keyboard/Hören offen. HALion-Fixes nach Release. |
| 06 Aufnahme | I | Aufnahmeengine/Spurziele vorhanden; reale Mikrofon-/Fehler-/Overdubabnahme offen. |
| 07 Effekte | E | Master-VST-Mixdown vorhanden, aktive Master-VST-Wiedergabe abgewiesen. Hörparität offen. Rauschminderung deaktiviert. |
| 08 Tempo/Loops | I | BPM-/Loop-/Factory-Pfade vorhanden; vollständige Tempo-/Loopnaht-Hörmatrix offen. |
| 09 Clipkopie | I | Produktionspfade und automatisierte Transaktionstests; gesamte Fenster-/Auswahl-/Zoomabnahme offen. |
| 10 Projekte | P/I | Save/Reopen am Paket erneut prüfen; Relink/Crash/Datenträgerfälle praktisch offen. |
| 11 Export | I | WAV-Dialog 16/24 PCM, 32 Float; Dialogrundlauf und Parameter mit unabhängigem Decoder offen. |
| 12 MCP | P | Tatsächlicher Release-Handshake, tools/list, Instrumentinspektion und Offline-WAV-Pilot durchgeführt. |
| 13 Tastatur | E | Quellbindings inventarisiert; Strg+Umschalt+N kollidiert mit Strg+N-Codepfad. Menüweg dokumentiert; separater Fehler. |
| 14 Problemlösung | I | Bekannte Grenzen beschrieben; vollständiger Anfängerrundgang offen. |
| Samplebibliothek | N | Spätere lokale Entwicklung, keine Fähigkeit der öffentlichen 0.6.2. |

## H01–H07 und Bilder

H01: zwei sprachlich entsprechende Handbücher mit gleicher Struktur (01–14).
H02: Menüs gegen Tag-XAML geprüft; sämtliche Dialog-/Kontextoptionen praktisch noch
nicht abgenommen. Maschinenlesbares Inventar erzeugt `scripts/check_manual.py` unter
`.tooling/orders-20261210/release-menu-inventory.json`.
H03: End-to-End-Anfängerrundgang offen. H04: neue Screenshots der echten Zielversion
offen. Vorhandene Bilder stammen laut `images/README.md` bis aus 0.4.1 und werden
nicht als 0.6.2-Nachweis eingebunden. H05: Releasegrenzen und bekannte Fehler getrennt.
H06: README-/Sprachlinks durch Skript geprüft. H07: diese Matrix hält offene Nachweise
außerhalb der praktischen Anleitungen. Handbücher bleiben bis H02/H03/H04 Entwürfe.

Keine Desktop-, Fokus-, Maus- oder Tastaturübernahme beauftragt. Daher keine behauptete
Windows-Sichtabnahme und keine neuen Desktop-Screenshots. Die explizite Beschränkung
in AGENTS.md bleibt wirksam. Kein öffentliches Release und keine BUILD-Freigabe.

## Separater Fehlerauftrag

Strg+Umschalt+N ruft im Release zunächst `NewDocument_Click` auf, weil der frühe
Strg+N-Zweig `HasFlag(Control)` prüft; danach kann auch `NewFromSelection` laufen.
Im reinen Handbuchauftrag kein Produktcode geändert. Zu reproduzieren und getrennt
zu korrigieren; bis dahin Menü „Neu aus Auswahl“ benutzen.
