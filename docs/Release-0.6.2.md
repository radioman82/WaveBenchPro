# WaveBench Pro 0.6.2 — Live-Aufnahme mit VST-Instrumenten

**Aufgeräumtes Windows-Tonstudio für präzisen Audioschnitt, VST3-Produktion und KI-gestütztes Arbeiten.**

WaveBench Pro verbindet einen schnellen Einzelspur-Audioeditor mit einer Mehrspur-Umgebung für eigene Musikprojekte. Du kannst Audio auf Sample-Ebene schneiden, deine vorhandenen VST3-Instrumente und -Effekte nutzen und bei Bedarf eine lokale KI einbinden, die im Projekt mitarbeitet.

### Neu in Version 0.6.2

* **Direktes Einspielen:** VST3-Instrumente im Mehrspurfenster laden und über ein MIDI-Keyboard aufnehmen, während die Wellenform live mitläuft.
* **Speicherung deiner Aufnahme:** Audio, MIDI-Noten und bei unterstützten Instrumenten die Klangeinstellungen bleiben im Projekt erhalten. Die Plugin-Verträglichkeit wird weiter ausgebaut.
* **Bessere Projektverwaltung:** Neue Projekte direkt beim Anlegen benennen, sofort in der Projektübersicht finden und WAV-Dateien ohne Umwege einfügen.

WaveBench funktioniert auch ohne KI. Mit einem passenden KI-Client kann der Assistent Spuren anlegen, Instrumente laden, Schnitte setzen und erste Arrangements aufbauen. Eigene Stilvorlagen helfen, deine Arbeitsweise bei späteren Aufgaben wieder aufzugreifen.

[Deutsche README](../README.de.md) · [KI verbinden](MCP-Anbindung.md) · [English AI setup](AI_SETUP.md) · [Changelog](../CHANGELOG.md)

<details>
<summary>Was sich außerdem verbessert hat</summary>


- Stabilerer Live-Klang durch weniger Rücksetzungen im Audiopfad, Übersteuerungsschutz und Anpassung abweichender Sample-Raten an das Ausgabegerät.
- Am Projektende springt der Cursor an den Anfang und bleibt stehen. Nur bei aktiviertem Loop wird weitergespielt.
- Nach einer VSTi-Aufnahme steht der Cursor wieder am Anfang, sodass anschließend importierte WAV-Dateien dort eingefügt werden.
- Beim ersten Hinzufügen eines Instruments oder einer Audiodatei kann das neue Projekt sofort benannt werden. Es erscheint anschließend links unter Projekte.
- Enthält außerdem die bisherigen Clip-, MIDI- und Mehrspurverbesserungen seit 0.5.1.

</details>

## Download und Start

`WaveBenchPro-0.6.2-win-x64.zip` vollständig in einen eigenen Ordner entpacken und `WaveBenchPro.exe` starten. Eine separate .NET-Installation ist nicht erforderlich. `WaveBench.Mcp.exe` ist der optionale MCP-Server für Automatisierung.

Das öffentliche Paket unterstützt wie bisher WAV. Komprimierte Audioformate und ASIO sind in diesem Paket deaktiviert. VST3-Instrumente und MIDI-Hardware werden vom Anwender bereitgestellt; Plugins, private Aufnahmen und Testprojekte sind nicht enthalten. Die erreichbare Latenz hängt von Audiogerät, Treiber und Plugin ab.

Projekte werden im Format v5 gespeichert; v2/v3/v4 bleiben lesbar. Vor dem Wechsel zwischen älteren und neuen Programmversionen eine Projektkopie behalten.

<details>
<summary>Build-Informationen und Prüfung</summary>

`BUILD.json` nennt Quellcommit, Quellbaum und EXE-Prüfsummen. `SHA256SUMS.txt` enthält die SHA-256-Prüfsumme des ZIP-Pakets. Beide EXE-Dateien tragen Version 0.6.2 und den Quellcommit in ihrer Produktversion.

## Prüfung

Editor- und MCP-Tests sowie ein Test des entpackten Pakets über den produktiven Headless-Pfad prüfen Funktionen und Projektöffnung. Die bereits durchgeführte Live-Abnahme mit DX7, MIDI und Audioausgabe ist in [Live-VSTi-Aufnahme](Live-VSTi-Aufnahme-2026-12-09.md) dokumentiert. Eine erneute visuelle Desktop-Abnahme ist nicht Teil dieser Veröffentlichung.

</details>
