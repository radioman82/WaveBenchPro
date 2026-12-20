# WaveBench Pro — Erste Schritte

> WaveBench Pro ist ein Windows-x64-Audioeditor und eine Mehrspur-Arbeitsumgebung in der Beta-Phase. Prüfe Audiogeräte, Plugins und Exporte auf deinem eigenen System, bevor du dich auf ein Projekt verlässt.

**Schon installiert?** Beginne bei Schritt 2. **Du suchst die vollständige Referenz?** Siehe die [Bedienungsanleitung](Bedienungsanleitung.md).

## 1. Installieren und starten

1. Lade die aktuelle `WaveBenchPro-<version>-win-x64.zip` von [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases) herunter.
2. Entpacke das gesamte ZIP in einen beschreibbaren Ordner; die zusätzlichen Dateien müssen neben `WaveBenchPro.exe` bleiben.
3. Starte `WaveBenchPro.exe`. Da die portable Anwendung unsigniert ist, kann Windows SmartScreen eine Warnung anzeigen.

## 2. Sprache und Audiogerät wählen

- Wechsle über **Ansicht → Sprache / Language** zwischen Deutsch und Englisch. Die Auswahl wird gespeichert.
- Öffne **Werkzeuge → Audio-Hardware…** und wähle das passende Ausgabegerät und Backend. Wenn du unsicher bist, beginne mit WASAPI im Shared-Modus; ASIO ist eine gute Wahl, wenn ein passender Treiber installiert ist.
- Spiele eine kurze Testdatei ab und beobachte die Stereo-Pegelanzeige. Bei Stille prüfe das ausgewählte Ausgabegerät, die Windows-Lautstärke und ob eine andere Anwendung das Gerät exklusiv verwendet.

## 3. Erstes Mehrspurprojekt erstellen

1. Erstelle ein Projekt über **Projekt → Projekt neu/öffnen → Neues Mehrspurprojekt…**.
2. Importiere Audio über **Datei → Audiodokument → Audiodatei öffnen…**, während die MultitrackView aktiv ist, oder ziehe eine Datei aus der Dateiseitenleiste auf die Timeline. Audiodateien werden als Clips auf Spuren angelegt.
3. Drücke **Wiedergabe**, um den Mix anzuhören. Ziehe Clips zum Arrangieren; mit **M** und **S** auf einer Spur kannst du sie stummschalten oder solo abhören.
4. Speichere über **Projekt → Projekt speichern → Projekt speichern** (`Ctrl+S`). Für den Umzug auf einen anderen Computer verwende **Projekt portabel speichern…**; dabei werden die Medien in den Projektordner kopiert.

## 4. Einen Klang bearbeiten

- Wechsle zur **EditView** und öffne eine Audiodatei über **Datei → Audiodokument → Audiodatei öffnen…**.
- Ziehe über die Wellenform, um einen Bereich auszuwählen. Unter **Bearbeiten** findest du Ausschneiden, Kopieren, Einfügen und Löschen; mit **Ctrl+Z** machst du den letzten Schritt rückgängig.
- Für einen Clip aus einem Mehrspurprojekt doppelklicke auf den Clip. Er wird als isolierte Arbeitskopie geöffnet. Kehre zur MultitrackView zurück, um die Änderung auf diese Clip-Platzierung anzuwenden; die Originaldatei bleibt geschützt.

## 5. Mix exportieren

Wähle in der MultitrackView **Projekt → Mixdown exportieren…**, lege Ziel und Format fest (WAV, MP3, FLAC, OGG Vorbis oder Opus) und exportiere. Öffne oder spiele die exportierte Datei zur Kontrolle ab, bevor du sie weitergibst.

## Optional: Instrumente und KI

- Für ein VST3-Instrument scanne deine Plugin-Ordner über **Werkzeuge → VST-Verwaltung** oder **Werkzeuge → Einstellungen…**, füge eine Instrumentenspur hinzu und wähle für Live-Spiel einen MIDI-Eingang. Verwende nur Plugins, denen du vertraust; Drittanbieter-Plugins laufen im selben Prozess wie WaveBench Pro.
- Die KI- / MCP-Anbindung ist optional. WaveBench Pro funktioniert auch ohne sie; die Einrichtung findest du unter **Werkzeuge → KI / MCP-Server**.
- **Sample Factory (optional):** 1) VST3-Instrumente scannen. 2) **Werkzeuge → Preset-Inventar…** öffnen und Presets in Eimer (`Bass`, `Pad`, `Keys`, `Lead`, `Pluck`, `Drums`) einteilen lassen. 3) **Werkzeuge → Sample Factory…** öffnen, einzelnes Preset oder Inventarfilter wählen und die Vorschau (`Jobs / MB / min`) prüfen. 4) In einen Zielordner (z. B. `D:\Samples\Projekt_120_C`) rendern, `rejected.json` prüfen und fertige WAVs in die MultitrackView oder Samplebibliothek übernehmen.

Weitere Bedienelemente, Tastenkürzel und Hinweise zur Fehlerbehebung stehen in der [Bedienungsanleitung](Bedienungsanleitung.md) und den [Audio-Hardware-Hinweisen](AudioHardware.md).

