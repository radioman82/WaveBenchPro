# WaveBench Pro 0.7.1-beta.1 – Bedienungskorrekturen

Stand: 13.12.2026. **Lokale Beta, keine Produktionsfreigabe.**

## Umgesetzt

- Mehrspur-Dateiliste blendet nicht mehr verwendete Quellen automatisch aus.
  Unter Optionen → Einstellungen abschaltbar. Gemeinsame Quellen bleiben sichtbar;
  Undo stellt entfernte Spuren und Listeneinträge wieder her. Originaldateien auf
  der Festplatte werden nicht automatisch gelöscht.
- Tatsächlicher MP3-, OGG- und FLAC-Import einschließlich Decoder im Testpaket.
  Portables Speichern übernimmt dekodiertes Audio in die Projektassets.
  Der Exportdialog dieser Beta bleibt auf WAV beschränkt; ASIO bleibt deaktiviert.
- Datei-Plus/Minus kann eine laufende Clipbearbeitung sicher übernehmen und den
  Mehrspurablauf fortsetzen. Die bisherige pauschale Sperre entfällt. Fehler beim
  Übernehmen erhalten die Arbeitskopie. Der zusätzliche Weiterbearbeiten-Button
  entfällt; Zurück zu Mehrspur und Änderungen verwerfen haben klare Aufgaben.
- Getrennte Schaltflächen für Stop und Pause in beiden Ansichten: Stop setzt auf
  Anfang, Pause hält den Cursor, Play setzt dort fort. Eine Aufnahme kann mit
  Pause nicht unterbrochen werden; hierfür erscheint ein Hinweis.
- Vertikales Verkleinern hat eine Mindesthöhe für lesbare kompakte und erweiterte
  Spurköpfe. Größere Spurhöhen und vertikales Scrollen bleiben möglich.
- Linke Listen behalten auch während der Wiedergabevorbereitung im deaktivierten
  Zustand ihre dunkle Hintergrundfarbe.
- Unterscheidbare Aktionen Leere Audiospur und Audiosamples hinzufügen.
- Strg+A wählt im Mehrspur-Arbeitsbereich alle Clips, in der Dateiliste alle
  Dateien und in EditView das Audio. Mehrere ausgewählte Dateien lassen sich als
  Gruppe einfügen. Dateieinträge beziehen sich auf Dokumente statt nur Namen.
- Alle M / Alle S schalten sämtliche Spuren mit einem gemeinsamen Undo-Schritt.
  Der Tooltip zeigt den aktuellen Anteil stummer bzw. Solo-Spuren.
- Ein beim Start geöffnetes oder wiederhergestelltes Projekt bleibt nach der
  Initialisierung in der Projektliste sichtbar.

## Nachweise

- 595 Editor-Tests und 21 MCP-Tests bestanden.
- Direkter WPF-Produktionspfad auf einem privaten, unsichtbaren Windows-Desktop:
  Projekt erstellen, speichern, umbenennen, mehrere Samples importieren,
  projektweit auswählen, Clip schneiden, Datei-Plus und Datei-Minus während der
  Bearbeitung, Originalschutz, Spur entfernen, Undo, Alle M, Pause/Play/Stop in
  beiden Ansichten, dunkle deaktivierte Listen und portables Wiederöffnen.
- Beide tatsächlich paketierten EXE-Dateien über ihre Headless-Schnittstelle:
  Versionskennung, 33 MCP-Werkzeuge, MP3/OGG/FLAC dekodieren, Projekt portabel
  speichern und wieder öffnen sowie WAV-Mixdown erzeugen.
- Quellstand und ausgelieferte Binärdateien sind mit SHA-256 im lokalen
  BUILD.json nachgewiesen. Dieser Build hat keinen neuen öffentlichen Tag.

Keine Übernahme von Maus, Tastatur oder Fokus am Betreiberdesktop. Die Wiedergabe
im Ablauf nutzte einen Speicherausgang; sie ersetzt keine Hörprüfung.

## Weiter offen

Die älteren Restpunkte in [TODO-und-Testabnahme.md](TODO-und-Testabnahme.md)
bleiben einzeln erhalten. Insbesondere sind reale VSTi-/MIDI-Aufnahmen,
Audiohardware, längerer Betrieb, mehrere Windows-DPI-Stufen und vollständige
visuelle Abnahme nicht durch diesen Durchgang freigegeben. Ein Prozessschutz für
beliebige Pluginabstürze sowie zusätzliche große DAW-Funktionen sind damit nicht
vollständig implementiert.

Der [Referenzablauf und Ausbauplan](Bedienkonzept-und-Referenzablauf.md) ordnet die
weiteren professionellen Funktionen nach Nutzen und vorhandener Oberfläche.
Diese Vorschläge sind keine Behauptung bereits fertiger Funktionen.
