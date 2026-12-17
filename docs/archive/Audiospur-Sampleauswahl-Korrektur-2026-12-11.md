# Audiospur-Sampleauswahl – lokaler Testbuild vom 11.12.2026

Status: LOCAL_ONLY; keine öffentliche Release-Freigabe.

- **Audio** im Audiospurkopf und der Pfeil daneben öffnen die Auswahl von Audiosamples.
  Die Dateien werden über die bestehenden Importtransaktionen an der Cursorposition
  in diese Spur eingefügt, einschließlich Mehrfachauswahl und Rückgängig.
- Der Sampledialog startet bevorzugt im unter **Bearbeiten → Einstellungen → Ordner
  für Samplequellen** hinterlegten Verzeichnis. Samplequellen-, Wave- und zuletzt
  verwendeter Audioordner stehen, soweit vorhanden, zusätzlich als Schnellzugriffe bereit.
  Fehlt der Sampleordner, folgt der konfigurierte Wave-Ordner, dann der letzte Audioordner.
  Die bereits eingerichteten Bibliotheksorte werden ebenfalls weiter eingebunden.
- Dieser Dialog bietet ausschließlich Audiodateien an, keine Projekte oder Plugins.
  Im WAV-Testprofil werden WAV-Samples angeboten. Generisches Dateiöffnen bleibt erhalten.
- Nur tatsächliche Instrumentenspuren öffnen einen VSTi-Editor bzw. Instrumentwähler.
  Der Spurname beeinflusst den Spurtyp nicht; ein Audiosample mit „VST“ im Namen bleibt Audio.
  Doppelklick auf den Spurkopf folgt derselben Trennung. Instrumente explizit hinzufügen
  über **+ → Instrumentenspur** oder aus dem VST-Browser bleibt möglich.

Prüfung: fünf neue Regressionstests für die echten WPF-Spurknöpfe, leere/belegte Audiospur,
Instrumentenspur, Ziel-ID/Cursorposition, Audiofilter, Verzeichnispriorität und Schnellzugriffe.
Ein bestehender VSTi-Klicktest wurde auf tatsächliche Instrumentenspuren als Testdaten korrigiert.
Die Gesamtsuite und das kopierte Testpaket werden separat geprüft; Nachweise liegen unter
`.tooling/audio-source-fix-20261211`, Binär-/Quellhashes in `BUILD.json` neben der EXE.

Kein physischer Desktop-/Dateidialogdurchgang und kein Audiogerätetest durch diese Prüfung.
Bestehende Projekte und Audiodateien bleiben erhalten. Keine Commits, Pushes, Tags oder Releases.
