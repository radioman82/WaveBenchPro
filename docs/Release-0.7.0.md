# WaveBench Pro 0.7.0 – Übersichtlicher arbeiten, direkt weiterbearbeiten

Die neue Version bringt die reduzierte Studio-Oberfläche, helle und dunkle
Ansichten und einen direkteren Weg zwischen Mehrspurprojekt und Audioeditor.

## Oberfläche und Navigation

EditView und MultitrackView bleiben oben an derselben Stelle. Projekte und Dateien
lassen sich unabhängig einklappen und über sichtbare seitliche Reiter wieder
öffnen. Im EditView bleibt die Projektspalte verborgen. Der VST-Browser steht
rechts; eine dauerhafte vertikale Bildlaufleiste mit größeren Zoomknöpfen steuert
die Spuren. Der horizontale Zoom ist von den Spuraktionen getrennt.

![Helle Mehrspuransicht](images/studio-light-0.7.0.png)

![Dunkle Mehrspuransicht](images/studio-dark-0.7.0.png)

## Clips, Instrumente und Effekte

- Ein Projektclip erscheint einmal im EditView. Beim Wechsel zurück wird die
  Bearbeitung in dieselbe Platzierung übernommen. Originalaufnahme, Instrumenten-
  und MIDI-Zuordnung bleiben geschützt; die Änderung ist rückgängig machbar.
- Mehrere Clips lassen sich mit Strg gemeinsam auswählen, verschieben, kopieren
  und einsetzen oder als Muster taktweise wiederholen.
- Effekte stehen links im Katalog, die Effektkette rechts. Suche, Drag-and-drop,
  Reihenfolge sowie Anhören, Übernehmen, Stopp und Schließen sind zusammengefasst.
  Auch Master FX nutzt diesen Ablauf.
- Mehrere VSTi gleichzeitig hinzufügen oder aus dem Browser auf Instrumentenspuren
  ziehen. Audiospuren öffnen die konfigurierten Sampleordner. Die Einstellungen
  enthalten Samplepfade und Plugin-Scan; Projekte lassen sich direkt umbenennen.
- Native Editor-/Live-Übergänge und der Stage-73-V-Live-Absturz wurden korrigiert.
  Stage-73 V nutzt dafür einen gezielt geprüften alternativen Echtzeit-Host. Stop
  löst gehaltene Noten und Sustain und verwirft veraltete wartende MIDI-Ereignisse.
- Optionaler Dateisystem-Samplekatalog mit lokalen und synchronisierten Ordnern,
  WAV-Suche, Metadaten und Rückmeldungen. Der tatsächliche Cloud-Synchronisationsstand
  wird dadurch nicht bestätigt.

![Effektkatalog und Effektkette](images/effects-dark-0.7.0.png)

![EditView](images/editview-light-0.7.0.png)

Die Screenshots sind tatsächliche Programmansichten mit synthetischem Demo-Audio.
Angezeigte externe Instrumente und Effekte gehören zur lokalen Installation und
sind nicht im Download enthalten.

## Download und Start

`WaveBenchPro-0.7.0-win-x64.zip` vollständig in einen beschreibbaren Ordner entpacken
und `WaveBenchPro.exe` starten. Eine separate .NET-Installation ist nicht nötig.
`WaveBench.Mcp.exe` ist der optionale MCP-Server. Das Paket enthält Programm,
Dokumentation, eingebaute Effekte und Stilvorlagen. Eigene VST3-Plugins, Aufnahmen,
Samples und gegebenenfalls ein KI-Client werden separat bereitgestellt.

Das öffentliche Paket unterstützt WAV und WASAPI. ASIO und komprimierte
Audio-Codecs sind deaktiviert. Projektformat weiterhin v5; ältere unterstützte
Projektformate bleiben lesbar. Vor einem Versionswechsel eine Projektkopie behalten.

## Prüfung und verbleibende Grenzen

- **592 Editor-Tests und 21 MCP-Tests** im integrierten Release-Quellstand.
- Native Produktionspfade mit Stage-73 V, Buchla Easel V und DX7 V: wiederholtes
  Öffnen/Schließen, MIDI-Audio, Zustandsübergabe und erneutes Mithören.
- Zwei Aufnahmen nacheinander einschließlich WAV, editierbarer MIDI-Noten und
  Instrumentenzuständen gespeichert und wieder geöffnet.
- Direkte UI-Prüfung der Wiederöffnungsreiter, vertikalen Bildlaufleiste, großen
  Zoomknöpfe, hellen/dunklen Ansicht und des Notenstopps mit wartenden Ereignissen.
- Version, Quellcommit und Quellbaum stehen in `BUILD.json`; die enthaltenen EXEs
  tragen dieselbe Releaseversion und den Quellcommit. `SHA256SUMS.txt` identifiziert
  das ZIP. Das veröffentlichte Asset wird zum Abschluss erneut heruntergeladen und
  mit dem gebauten Paket verglichen.

Die Tests ersetzen keinen vollständigen Hörvergleich aller Plugins und Audiogeräte.
Die Audio-/Bedienabnahme am realen System sowie 125/150/200-%-DPI bleiben offen.
Ein gemeldeter konkreter Schließhänger ließ sich nicht identisch rekonstruieren;
die dokumentierten Aufnahme-/Wechsel-/Schließabläufe wurden geprüft. Die
Zusammenführung von „Audiospur“ und „Audio importieren“ bleibt auf der Aufgabenliste.
Ältere datierte Testberichte beschreiben historische lokale Builds.

[Anleitung](UserGuide.de.md) · [Changelog](../CHANGELOG.md) ·
[Aufgaben und Testabnahme](TODO-und-Testabnahme.md) · [KI-Anbindung](MCP-Anbindung.md)
