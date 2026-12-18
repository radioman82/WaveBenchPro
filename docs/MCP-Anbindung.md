# Deine erste Session mit einem KI-Co-Produzenten

[English](AI_SETUP.md) · [Zurück zu WaveBench Pro](../README.de.md)

Fang mit einer kleinen Idee an: eine Basslinie skizzieren, ein paar Loops arrangieren oder den Mix prüfen lassen. Du bringst die Idee und die Klänge mit; WaveBench gibt deinem Assistenten Werkzeuge für ein echtes Projekt.

## 1. Dein Studio vorbereiten

Entpacke den vollständigen [Windows-Download](https://github.com/radioman82/WaveBenchPro/releases/latest) in einen beschreibbaren Ordner. `WaveBenchPro.exe` und `skills/music` bleiben zusammen. Außerdem brauchst du ein KI-Programm, das lokale MCP-Server unterstützt, und einen dort eingerichteten Modellzugang. WaveBench enthält weder ein Modell noch ein Anbieter-Abo.

## 2. Deinen Assistenten verbinden

Öffne WaveBench und wähle **Werkzeuge → KI / MCP-Server**. Gibt es dort einen Einrichtungsmenüpunkt für dein KI-Programm, nutze ihn und folge den Hinweisen. Starte danach das KI-Programm beziehungsweise seine MCP-Verbindung neu.

Für andere passende Clients findest du unter **Erweiterte Einstellungen / Befehle…** den tatsächlichen Programmpfad. Trage WaveBench in deinem KI-Programm als lokalen MCP-Server ein:

| Einstellung | Wert |
| --- | --- |
| Name | `wavebench` |
| Programm | Vollständiger Pfad zu `WaveBenchPro.exe` |
| Argument | `--mcp` |
| Verbindung | Lokaler Prozess / `stdio` |

Das KI-Programm startet einen eigenen WaveBench-Prozess. Du musst keinen Port freischalten; die Verbindung übernimmt auch kein bereits geöffnetes Studiofenster. Standardmäßig läuft sie im Hintergrund. Lass die KI ein bestehendes `.wbproj` über seinen vollständigen Pfad öffnen, bevor sie daran arbeitet oder erstell ein neues Projekt und speichere es leer ab.

**Du möchtest beim Arbeiten zusehen?** Ergänze `--show-ui` als zweites Argument. Dann öffnet diese Verbindung ein eigenes WaveBench-Fenster und kann dessen Wiedergabe steuern. Speichere Änderungen in einer anderen Instanz vorher und bearbeite dieselbe Projektdatei nicht gleichzeitig in beiden Fenstern.

### JSON-Beispiel für Clients mit `mcpServers`

Ersetze den Beispielpfad durch deinen entpackten Ordner. Ergänze bei einer vorhandenen Konfiguration nur den Eintrag `wavebench`; andere Server bleiben erhalten. Manche Clients verwenden ein anderes Format. Nutze dann deren Einstellungen für lokale Server.

```json
{
  "mcpServers": {
    "wavebench": {
      "command": "C:\\Audio\\WaveBench Pro\\WaveBenchPro.exe",
      "args": ["--mcp"]
    }
  }
}
```

Für ein sichtbares Studiofenster lautet die Argumentliste `"args": ["--mcp", "--show-ui"]`. `--headless` fordert ausdrücklich Hintergrundbetrieb an und hat Vorrang vor `--show-ui`. Für Hintergrund-Clients steht auch `WaveBench.Mcp.exe` ohne diese Argumente bereit.

## 3. Die erste Idee ausprobieren

Lass dir zuerst die Musik-Stile und verfügbaren Instrumente zeigen:

> „Liste die WaveBench-Musikstile und meine verfügbaren VST3-Instrumente auf. Lade die Synthwave- und Arrangement-Vorlagen und schlage mir einen warmen Bass-Sound vor.“

Danach kommt ein kleiner, konkreter Auftrag:

> „Erstelle ein Projekt mit 110 BPM. Spiele mit dem ausgewählten Instrument eine Bass-Idee über acht Takte auf einer eigenen Spur ein. Speichere sie als portables Projekt unter dem Pfad, den ich dir angebe.“

Oder starte mit einer eigenen Aufnahme:

> „Öffne dieses Projekt, zeig mir die enthaltenen Spuren und prüfe den Mix auf Übersteuerung. Frag mich, bevor du etwas änderst.“

Gib vollständige Pfade für Projekt und Sample-Ordner an. Der öffentliche Download unterstützt WAV. wenn du andere Formate einbinden willst musst Du die Hinweise zur Einbindung lesen(mp3, ogg, flac). VST3-Instrumente und Effekte installierst du selbst; sie müssen im WaveBench-Plugin-Katalog gefunden worden sein. Dein KI-Programm bestimmt, wann Werkzeuge ausgeführt werden und welche Freigaben es verlangt.

## Du bestimmst letztendlich die Umsetzung der KI Arbeit

Dein Assistent kann die Genre- und Produktionsvorlagen aus `skills/music` lesen. Eine eigene Datei `mein-stil.md` könnte so anfangen:

```markdown
# Mein Sound

Warmer Synth-Pop um 110 BPM. Runde Bässe, klare Melodien und dezenter Hall.
Meine installierten VST3-Instrumente und WAV-Samples verwenden. Bass, Drums
und Melodie auf eigenen Spuren halten. Headroom lassen und vor größeren
Änderungen eine neue Projektversion speichern.
```

Speichere die Datei als UTF-8 in `skills/music` und bitte die KI, vor dem Komponieren `mein-stil` zu laden. Ergänze nach dem Anhören, was gut funktioniert hat. Du kannst die Datei selbst bearbeiten oder einen Client mit Schreibzugriff dabei helfen lassen. Das WaveBench-Werkzeug `get_music_skill` liest diese Dateien; es speichert Vorlieben nicht automatisch und trainiert kein Modell.

Lokale Modelle lassen sich über kompatible Clients nutzen. Ob dein Assistent Projektinformationen an einen Cloud-Anbieter überträgt, hängt von deinem KI-Programm und dessen Modelleinstellungen ab.

## Wenn etwas hakt

- **Keine WaveBench-Werkzeuge sichtbar:** Prüfe den Programmpfad und lade die Verbindung im KI-Programm neu. Nach dem Verschieben des Studioordners muss der Pfad angepasst werden. Für den Hintergrundbetrieb brauchst du kein zusätzlich geöffnetes WaveBench-Fenster.
- **Die KI sieht ein anderes Projekt:** Jede Verbindung hat einen eigenen Prozess. Lass das gespeicherte Projekt über den vollständigen Pfad öffnen oder nutze `--show-ui`, um den Arbeitsbereich zu sehen.
- **Wiedergabe nicht verfügbar:** Im Hintergrund kann die KI Audio analysieren und rendern. Die GUI-Wiedergabe benötigt `WaveBenchPro.exe --mcp --show-ui`.
- **Ein Instrument fehlt:** Prüfe den Plugin-Scan in WaveBench und lass die KI danach die Instrumente auflisten. Welche Presets und Parameter steuerbar sind, unterscheidet sich je nach Plugin.
- **Musik-Stile fehlen:** Halte den Ordner `skills/music` neben der EXE und lass die Stile erneut auflisten.

Weitere Details: [MCP-Werkzeuge](McpTools.md) · [Musik-Stile](../skills/music/README.md) · [Bedienungsanleitung](UserGuide.md).
