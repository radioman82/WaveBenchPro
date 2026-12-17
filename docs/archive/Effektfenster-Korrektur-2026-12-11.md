# Effektfenster-Korrektur – lokaler Testbuild vom 11.12.2026

Status: LOCAL_ONLY / VERIFIED_LOCAL, keine öffentliche Release-Freigabe.

Der gemeldete Fehler bei kHs Tape Stop entstand durch die letzte Host-Layoutänderung:
Die Effekt-Toolbar wurde zuerst als Inhalt eines nicht verwendeten Instrument-Expanders
angelegt und danach direkt in die Kopfzeile eingefügt. WPF verbietet zwei logische
Eltern. Der Fehler liegt im Hostaufbau, nicht im gemeldeten Plugin.

Der gemeinsame Aufbau wählt jetzt zuerst den richtigen Container. Effekte erhalten
die Toolbar direkt, nur Instrumente den Expander. Die bisherige VSTi-/MIDI-/Aufnahmekorrektur
bleibt enthalten. Es gibt keine Änderung an Plugin-Interop oder Audiobearbeitung.

Nachweise:

- Drei neue Layout-Regressionsfälle prüfen Effekt, Instrument und vorhandene
  Instrumentenspur mit genau einem logischen Elternteil und bedienbarem Vorschauknopf.
- Gesamte Editor-xUnit-Suite: 561 Tests bestanden.
- kHs Tape Stop, kHs Reverb und TDR Nova: jeweils zweimal das tatsächliche Effektfenster
  auf einem privaten Desktop öffnen, Vorschau-/Footer-Schaltflächen prüfen, **Anwenden**
  auslösen, Zustand erfassen und das Fenster schließen; zweites Öffnen mit gespeichertem Zustand.
- Kein Zugriff auf Maus, Tastatur oder Fokus des Benutzerdesktops, keine Audioausgabe.
  Der Vorschauknopf wurde auf Vorhandensein geprüft; hörbare Effektverarbeitung und
  physische Bedienung bleiben gesondert abzunehmen.
- Editor-/MCP-Testpaket im bekannten Desktopordner ersetzt; SHA-256 und MCP-Start der
  installierten EXEs geprüft. Projekte und Audiodateien werden nicht gelöscht.

Interne Nachweise unter `.tooling/effect-dialog-fix-20261211`: `effect-production.log`,
`test-results/effect-final.trx`, `installed-smoke.json`, `copied-build.json`.
Die Binär-/Quellhashes stehen zusätzlich in `BUILD.json` neben der Test-EXE.

Ziel: `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe`.
Kein Commit, Push, Tag oder öffentliches Release durch diesen Auftrag.
