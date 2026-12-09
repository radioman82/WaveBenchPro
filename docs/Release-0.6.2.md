# WaveBench Pro 0.6.2 — Live-MIDI und VSTi

**Anschließen. Sound wählen. Losspielen. Deine nächste Melodie gehört in deinen Track.**

Lade deinen Lieblingssynth ins Mehrspur-Studio, wähle dein MIDI-Keyboard und drücke Aufnahme. Während du spielst, wächst die Wellenform direkt auf der Spur mit. Drum-Loop dazu, eine zweite Melodie darüber — und aus dem ersten Einfall wird deine nächste musikalische Idee.

- **Halte den Moment fest.** Das Projekt behält dein aufgenommenes Audio, die MIDI-Noten und die Instrumenteneinstellungen für die nächste Session.
- **Arbeite mit deinen Sounds.** Nutze deine installierten VST3-Instrumente und Effekte mit ihren gewohnten Plugin-Fenstern.
- **Hol deine KI ins Studio.** Lass einen verbundenen Assistenten eine Bass-Idee skizzieren, deine WAV-Loops arrangieren oder den Mix prüfen. Du hörst hinein und entscheidest, wie es weitergeht.

[Deine KI verbinden](MCP-Anbindung.md) · [English AI setup](AI_SETUP.md) · [Alle Änderungen](../CHANGELOG.md)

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
