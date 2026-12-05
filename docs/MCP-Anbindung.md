# WaveBench Pro mit einem KI-Programm verbinden

WaveBench Pro bietet einen lokalen MCP-Server. Ein **MCP-kompatibles KI-Programm** kann darüber WaveBench-Werkzeuge aufrufen, zum Beispiel Projekte erstellen, Audio analysieren und WAV-Loops exportieren. Das KI-Modell und dessen Zugang richtest du im jeweiligen KI-Programm ein; WaveBench stellt weder ein Modell noch einen Cloud-Zugang bereit. Nicht jede KI-App unterstützt lokale MCP-Server.

## Vorbereitung

1. Das WaveBench-ZIP vollständig in einen festen, beschreibbaren Ordner entpacken. `WaveBenchPro.exe` und der Ordner `skills/music` müssen zusammenbleiben.
2. WaveBench starten und **Optionen → KI / MCP-Server** öffnen. Für einige Programme gibt es dort eigene Einrichtungsmenüpunkte. Unter **Erweiterte Einstellungen / Befehle** zeigt WaveBench seinen Pfad und ein allgemeines Beispiel.
3. Im KI-Programm die MCP-Verbindung aktivieren und das Programm gegebenenfalls neu starten. Wie das geht, hängt von diesem Programm ab. Bei einer Verschiebung des WaveBench-Ordners muss der eingetragene Pfad angepasst werden.

## Allgemeine Verbindung für eigene MCP-Clients

Der Transport heißt **stdio**: Das KI-Programm startet den lokalen Prozess und kommuniziert über dessen Standardeingabe und -ausgabe. Es ist kein HTTP-Port erforderlich.

| Einstellung | Wert |
|---|---|
| Name | `wavebench` |
| Programm | Vollständiger Pfad zu `WaveBenchPro.exe` |
| Argument | `--mcp` |
| Transport | `stdio` / lokaler Prozess |

Bei `--mcp` öffnet WaveBench eine Oberfläche. Für reinen Hintergrundbetrieb kann `--headless` als **zweites Argument** ergänzt werden. Dann steht die GUI-Wiedergabesteuerung über `play_project` nicht zur Verfügung. Beim Starten und Beenden einer MCP-Verbindung können WaveBench-Prozesse entstehen und wieder verschwinden.

Einige KI-Programme verwenden JSON in dieser Form. Der konkrete Speicherort und die genaue Struktur unterscheiden sich je nach Client. Windows-Pfade in JSON mit doppelten Rückstrichen schreiben. Wenn bereits weitere Server eingetragen sind, nur den `wavebench`-Eintrag unter dem vorhandenen `mcpServers` ergänzen:

```json
{
  "mcpServers": {
    "wavebench": {
      "command": "C:\\Programme\\WaveBench Pro\\WaveBenchPro.exe",
      "args": ["--mcp"]
    }
  }
}
```

Der Pfad ist ein Beispiel und muss durch den tatsächlichen Pfad ersetzt werden. Manche Programme verwenden ein anderes Format; etwa benötigt Codex TOML statt dieses JSON. Bestehende Einstellungen anderer MCP-Server nicht überschreiben.

## Verbindung prüfen

Bitte den KI-Client nach seinen verfügbaren WaveBench-Werkzeugen zu schauen und mit `get_music_skill` und `skill: "list"` die vorhandenen Musik-Stile aufzulisten. Anschließend kann er z. B. `italo-disco` und `arrangement-mixing` laden. Die vollständige Übersicht steht in [McpTools.md](McpTools.md). Ob und wie ein KI-Programm Werkzeuge ausführt, hängt von seinen eigenen Einstellungen und Freigaben ab.

Der MCP-Server arbeitet mit lokalen Dateien und Werkzeugen. Welche Inhalte ein KI-Programm an seinen Modellanbieter weitergibt, richtet sich nach dem verwendeten Programm und Anbieter.

## Eigene Musik-Stile

Die Dateien in `skills/music` sind Beispiele und lassen sich mit einem Texteditor lesen und bearbeiten. Eigene Stile können als UTF-8-Textdatei mit der Endung `.md` im selben Ordner ergänzt werden, zum Beispiel `mein-stil.md`. Der Client kann sie dann mit `get_music_skill` und `skill: "mein-stil"` laden. Dateinamen einfach halten; keine Unterordner angeben. Bereits bestehende Dateien vor größeren Änderungen sichern.

Beispiel für `mein-stil.md`:

```markdown
# Mein Stil

## Charakter
Warmer, tanzbarer Synth-Pop mit klarer Melodie.

## Tempo und Rhythmus
Etwa 110–120 BPM; gerader Groove mit zurückhaltender Kick und Snare.

## Instrumente und Arrangement
Eigene VST3-Synthesizer und WAV-Samples verwenden. Intro, Strophe, Refrain und Schluss aufbauen.

## Mix
Bass und Kick kontrollieren, ausreichend Headroom lassen und auf Clipping prüfen.
```

Stilvorlagen sind Anweisungen und Beispiele, keine garantierten Klangergebnisse. Welche Instrumente, Samples und Programme verfügbar sind, hängt von der jeweiligen Installation ab. Die automatische Loop-Erkennung unterstützt die Samplegenerierung; Ergebnisse mit Gehör und bei Bedarf manuell nachbearbeiten.
