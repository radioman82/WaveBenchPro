<p align="center">

> **Beta / Vorabversion:** WaveBench Pro ist noch nicht für produktive/professionelle Audiobearbeitung freigegeben. Der aktuelle lokale Bedienungstest basiert auf 0.7.1-beta.2; veröffentlichte 0.7.0 ist ebenfalls als Vorabversion gekennzeichnet.

  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro logo" width="128" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Einfaches Windows-Tonstudio für präzisen Audioschnitt, VST3-Produktion und KI-gestütztes Arbeiten.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/releases/tag/v0.7.0"><img src="https://img.shields.io/badge/version-0.7.0-397eaa" alt="Version 0.7.0" /></a>
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="docs/UserGuide.de.md"><img src="https://img.shields.io/badge/play-MIDI-15a4c7" alt="Live MIDI" /></a>
  <a href="docs/UserGuide.de.md"><img src="https://img.shields.io/badge/plugins-VST3-744bc2" alt="VST3 plugins" /></a>
  <a href="docs/McpTools.md"><img src="https://img.shields.io/badge/AI-optional-109c85" alt="Optional AI assistant" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-51718c" alt="MIT license" /></a>
</p>

<p align="center"><a href="README.md">English</a> · <a href="docs/UserGuide.de.md">Bedienungsanleitung</a> · <a href="docs/Menu-Screenshots.md">Menü-Screenshots</a> · <a href="docs/MCP-Anbindung.md">KI verbinden</a> · <a href="https://github.com/radioman82/WaveBenchPro/releases/tag/v0.7.0">Download</a></p>

![Mehrspur-Ansicht von WaveBench Pro mit farbigen Wellenformen](docs/images/studio-light-0.7.0.png)

WaveBench Pro verbindet einen schnellen Einzelspur-Audioeditor mit einer Mehrspur-Umgebung für eigene Musikprojekte. Du kannst Audio auf Sample-Ebene schneiden, deine vorhandenen VST3-Instrumente und -Effekte nutzen und bei Bedarf eine lokale KI einbinden, die direkt im Projekt mitarbeitet.

---

### Was du mit dem Programm machen kannst

* **Audio schneiden und bearbeiten:** Sprachaufnahmen, Podcasts oder einzelne Samples lassen sich exakt schneiden, normalisieren und im Tempo anpassen (Time-Stretching). Die Spektrogramm-Ansicht hilft dabei, auffällige Frequenzen und Störungen zu erkennen.
* **Mehrspur-Projekte aufnehmen und mischen:** Nimm Mikrofon-Signale oder VST-Instrumente per MIDI-Keyboard in deinem Mehrspur-Projekt auf, lade deine eigenen VST3-Synthesizer und -Effekte und speichere den Projektzustand einschließlich der von unterstützten Plugins bereitgestellten Klangeinstellungen.
* **Loops und eigene Sample-Packs erstellen:** Aus bestehenden Aufnahmen oder Synthesizern lassen sich taktgenaue Loops schneiden, prüfen und als eigene Sound-Bibliothek exportieren. Die Analyse unterstützt dich dabei; für saubere Übergänge bleiben Hören und bei Bedarf genauer Nachschnitt wichtig.
* **Mit einem KI-Assistenten zusammenarbeiten:** Über die integrierte MCP-Schnittstelle kannst du eine lokale KI oder einen passenden KI-Client mit API-Zugang anbinden. Der Assistent kann Spuren anlegen, Instrumente laden, Schnitte setzen oder erste Arrangements aufbauen, die du anschließend von Hand verfeinerst.

---

### So läuft die Arbeit mit der KI ab

Die KI ist kein fest verbauter Chatbot, sondern greift über standardisierte Werkzeuge auf ihr WaveBench-Projekt zu:

1. **Aufgaben delegieren:** Du gibst eine konkrete Anweisung vor – etwa *„Erstelle auf Spur 2 eine Basslinie im aktuellen Projekttempo“* oder *„Schneide die Stille am Anfang von Spur 1 weg“*.
2. **Direkte Umsetzung im Projekt:** WaveBench Pro führt die Schritte aus. Mit einem sichtbaren KI-Arbeitsfenster siehst du die entstehenden Spuren, Audioclips und Effektketten und kannst manuell eingreifen. Im Hintergrundbetrieb öffnest du das gespeicherte Projekt anschließend im Studio. Die [KI-Anleitung](docs/MCP-Anbindung.md) erklärt beide Möglichkeiten.
3. **Anpassung an deinen Arbeitsstil:** In Musik-Regeln und Stilvorlagen hältst du fest, welche Instrumente, Lautstärkeverhältnisse oder Abläufe du bevorzugst. Dein Assistent kann sie bei der nächsten Aufgabe wieder laden. Ergänze dein Feedback selbst oder lass dir von einem KI-Client mit Schreibzugriff dabei helfen.

*(Hinweis: WaveBench Pro funktioniert komplett eigenständig ohne KI – die Anbindung ist rein optional.)*

---

### Neu in Version 0.7.0: klare Ansichten, Effektketten und Clipbearbeitung

* **Helle und dunkle Oberfläche:** direkt per Symbol umschalten. Projekte und Dateien lassen sich getrennt einklappen und über sichtbare Reiter wieder öffnen. Im EditView bleibt die Projektspalte ausgeblendet.
* **Clip bearbeiten und direkt zurück:** Ein aufgenommener Clip erscheint einmal im EditView. Beim Wechsel zurück wird die Änderung in dieselbe Mehrspur-Platzierung übernommen; Audio, MIDI und Instrumentenzustand bleiben zusammen. Originalaufnahmen bleiben geschützt.
* **Effektketten mit zwei Listen:** verfügbare Effekte links, die Kette rechts; mit Anhören, Übernehmen, Stopp und Schließen. Das gilt auch für Master FX.
* **Samples gemeinsam arrangieren:** mehrere Clips mit Strg auswählen, zusammen verschieben, kopieren und einsetzen oder ein Muster taktweise wiederholen.
* **Leichtere Instrumentenbedienung:** mehrere VSTi gleichzeitig hinzufügen und aus dem Browser auf Spuren ziehen. Enthalten sind Korrekturen für Stage-73 V beim Live-Spielen und ein direkter Notenstopp einschließlich Sustain.
* **Mehr Übersicht:** vertikale Bildlaufleiste mit größeren Zoomknöpfen, ein Entfernen-Knopf je Spur, Projektumbenennung sowie Sampleordner und Pluginsuche in den Einstellungen. Der optionale Samplekatalog unterstützt lokale und synchronisierte Ordner.

![Dunkle Mehrspuransicht in WaveBench Pro 0.7.0](docs/images/studio-dark-0.7.0.png)

![Effektkatalog und Effektkette](docs/images/effects-dark-0.7.0.png)

[Versionshinweise und Prüfumfang](docs/Release-0.7.0.md). Die Verträglichkeit einzelner Plugins und die Audio-/DPI-Abnahme hängen weiterhin vom eingesetzten System ab.

---

### Herunterladen und loslegen

**[Windows-Version herunterladen](https://github.com/radioman82/WaveBenchPro/releases/tag/v0.7.0)**, das ZIP vollständig in einen beschreibbaren Ordner entpacken und `WaveBenchPro.exe` starten. Eine separate .NET-Installation brauchst du nicht.

Das Paket enthält das Studio, eingebaute Effekte, Musik-Stilvorlagen und Dokumentation. Eigene VST3-Plugins, Aufnahmen und Samples bringst du mit; ein KI-Modell oder Anbieter-Abo ist nicht enthalten. Der öffentliche Download unterstützt WAV und WASAPI. Komprimierte Audioformate und ASIO sind darin deaktiviert.

[Bedienungsanleitung](docs/UserGuide.de.md) · [Menü-Screenshots](docs/Menu-Screenshots.md) · [KI verbinden](docs/MCP-Anbindung.md) · [Musik-Stilvorlagen](skills/music/README.md) · [Architektur und selbst bauen](docs/Architecture.md#build-and-packaging)

Der eigene Programmcode steht unter der [MIT-Lizenz](LICENSE). Für Fremdkomponenten gelten eigene [Lizenzhinweise](THIRD-PARTY-NOTICES.md). Probleme kannst du mit Versionsnummer und nachvollziehbaren Schritten bei [GitHub Issues](https://github.com/radioman82/WaveBenchPro/issues) melden.
