<p align="center">
  <img src="docs/images/wavebench-logo.png" alt="WaveBench Pro logo" width="128" />
</p>

<h1 align="center">WaveBench Pro</h1>

<p align="center"><strong>Dein Windows-Tonstudio für die Musik in deinem Kopf. Spielen, formen und gestalten — mit deinen Instrumenten und deiner KI.</strong></p>

<p align="center">
  <a href="https://github.com/radioman82/WaveBenchPro/releases"><img src="https://img.shields.io/badge/Windows-x64-0078D4?logo=windows&amp;logoColor=white" alt="Windows x64" /></a>
  <a href="docs/UserGuide.md"><img src="https://img.shields.io/badge/play-MIDI-15a4c7" alt="Live MIDI" /></a>
  <a href="docs/UserGuide.md"><img src="https://img.shields.io/badge/plugins-VST3-744bc2" alt="VST3 plugins" /></a>
  <a href="docs/McpTools.md"><img src="https://img.shields.io/badge/AI-optional-109c85" alt="Optional AI assistant" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-51718c" alt="MIT license" /></a>
</p>

<p align="center"><a href="README.md">English</a> · <a href="docs/UserGuide.md">Bedienungsanleitung</a> · <a href="docs/MCP-Anbindung.md">KI verbinden</a> · <a href="https://github.com/radioman82/WaveBenchPro/releases/latest">Download</a></p>

> **Eine Melodie auf deinem Keyboard. Eine Aufnahme, die bleiben soll. Eine Idee, die du endlich hören willst. Hier ist Platz dafür.**

Spiel deinen Lieblingssynth, bau einen Track darum herum oder mach aus einer rohen Aufnahme etwas, das du teilen möchtest. WaveBench Pro bringt Audioschnitt, Live-Instrumente und die Zusammenarbeit mit deiner KI in ein aufgeräumtes Windows-Tonstudio.

![Das Mehrspur-Studio von WaveBench Pro mit farbigen Wellenformen](docs/images/projektview.png)

**[Für Windows herunterladen](https://github.com/radioman82/WaveBenchPro/releases/latest)** · [Deine KI verbinden](docs/MCP-Anbindung.md) · [Was ist neu?](CHANGELOG.md)

Im ZIP stecken das Studio, eingebaute Effekte und Musik-Stilvorlagen. Deine VST3-Instrumente, Aufnahmen und bei Bedarf dein KI-Programm bringst du mit. Eine separate .NET-Installation brauchst du nicht. Der öffentliche Download arbeitet mit WAV und WASAPI; komprimierte Audioformate und ASIO sind darin deaktiviert.

## Eine Idee. Ein paar Worte. Und dein Track nimmt Gestalt an.

**Wie wäre es, wenn deine nächste Studiosession mit einem Gespräch beginnt?** Verbinde einen passenden KI-Assistenten und beschreibe, welche Musik du im Kopf hast. Über die WaveBench-Werkzeuge kann er Projekte anlegen, deine WAV-Loops arrangieren, installierte Instrumente ausprobieren, MIDI-Passagen aufbauen und einen Mixdown vorbereiten, an dem du weiterarbeiten kannst.

> „Starte ein Synthwave-Projekt mit 110 BPM. Zeig mir, welche meiner Instrumente einen warmen Bass hinbekommen, und bau daraus eine Idee über acht Takte auf einer eigenen Spur.“

> „Skizziere mit den Drum-Loops aus diesem Ordner einen House-Groove. Lass den Bass auf einer eigenen Spur, damit ich ihn später ändern kann.“

> „Prüfe den Mix auf Übersteuerung, senke zu laute Spuren ab und speichere eine neue Projektversion.“

**Deine Klänge. Deine Entscheidungen. Ein Projekt zum Weiterbauen.** Die KI arbeitet mit deinen Plugins und Samples. Du hörst hinein, änderst das Arrangement, spielst selbst eine Melodie ein und lässt dir eine weitere Variante bauen. Welche Klänge vorhanden sind und welchen Assistenten du verbindest, prägt das Ergebnis.

### Gib deinem Assistenten ein Gefühl für deinen Sound

Warme Bässe, dezenter Hall oder ein bestimmter Groove? Halte das in deinen eigenen Produktionsnotizen fest. WaveBench bringt lesbare Stilvorlagen für **Synthwave, Italo-Disco, House, Techno, Pop, Hip-Hop und Schlager/Discofox** mit, dazu Anregungen für Arrangement und Drum-Sounds.

Dein Assistent kann diese Vorlagen vor einer Session lesen. Ergänze deine Vorlieben im Texteditor oder lass dir von einer KI mit Dateizugriff beim Aktualisieren helfen. So startet die nächste Session schon ein Stück näher an deinem Geschmack. [Deine eigene Stilvorlage anlegen →](docs/MCP-Anbindung.md#dein-studio-dein-geschmack)

## Anschließen. Sound wählen. Losspielen.

Die Basslinie, die du gerade gespielt hast, gehört in deinen Track. Füge im Mehrspurfenster ein VST3-Instrument hinzu, wähle dein MIDI-Keyboard und starte die Aufnahme. **Während du spielst, wächst die Wellenform direkt auf der Spur mit.**

- **Spiel deine eigenen Instrumente.** Nutze installierte Synthesizer, Sampler und Effekte mit ihren gewohnten Plugin-Fenstern.
- **Behalte deine Performance.** Das Projekt speichert das aufgenommene Audio, deine MIDI-Noten und die Instrumenteneinstellungen für die nächste Session.
- **Mach mehr aus deiner Idee.** Ergänze Drums, lege eine zweite Melodie darüber und bring die Spuren mit Lautstärke, Panorama und Effekten zusammen.

Live-MIDI und die mitwachsende Wellenform sind neu in **0.6.2**. [Zum Release →](https://github.com/radioman82/WaveBenchPro/releases/tag/v0.6.2)

![Installierte VST3-Instrumente in WaveBench Pro](docs/images/vsti.png)

## Hol die beste Fassung aus deiner Aufnahme

Ein Podcast-Satz, der etwas Straffung braucht. Eine Gesangsspur mit einer störenden Pause. Ein Sample, dessen Anfang genau sitzen soll. Öffne die Aufnahme im EditView, zoome hinein und forme die Stelle, auf die es ankommt.

- Schneide, teile und kürze präzise; mit Fades werden Übergänge weich.
- Bring Pegel mit Normalisierung, Equalizer und Kompressor zusammen. Deine VST3-Effekte liefern weitere Klangfarben.
- Wechsle zwischen Wellenform und Spektrogramm, um mehr vom Klang zu sehen.
- Geh vom einzelnen Audioschnitt zurück ins ganze Mehrspur-Arrangement, während deine Idee wächst.

![Der Audioeditor von WaveBench Pro](docs/images/editview2.png)

## Aus einem guten Moment wird dein nächster Loop

Du hast einen Groove in einer Aufnahme oder eine schöne Phrase beim Spielen gefunden? Tempo- und Taktanalyse helfen dir, passende Abschnitte zu finden und als WAV-Loops für deine eigene Sound-Bibliothek zu exportieren. Hör hinein, passe den Schnitt an und mach deinen Loop daraus: Die Analyse hilft beim Einstieg, deine Ohren machen den Feinschliff.

## Deine erste Session in drei Schritten

1. **Herunterladen und öffnen.** Entpacke das vollständige [Windows-ZIP](https://github.com/radioman82/WaveBenchPro/releases/latest) in einen beschreibbaren Ordner und starte `WaveBenchPro.exe`.
2. **Einen Klang mitbringen.** Öffne eine WAV-Datei oder füge im Mehrspurfenster ein installiertes VST3-Instrument hinzu und wähle dein MIDI-Keyboard.
3. **Wenn du möchtest: KI dazuholen.** Folge der [Anleitung zur KI-Anbindung](docs/MCP-Anbindung.md) und probiere eine kleine musikalische Idee aus. Du kannst das Studio auch ganz für sich nutzen.

Instrumente, Sample-Bibliotheken, KI-Modell und Anbieter-Abo sind nicht enthalten. Für deine Plugins gelten deren eigene Voraussetzungen. Halte die verwendeten Plugins verfügbar, wenn du ein entsprechendes Projekt wieder öffnest.

## Hier geht es weiter

- [Bedienungsanleitung](docs/UserGuide.md) — Schnitt, Aufnahme und Projekte.
- [KI verbinden](docs/MCP-Anbindung.md) · [English AI setup](docs/AI_SETUP.md) · [Musik-Stilvorlagen](skills/music/README.md).
- [Alle Neuerungen](CHANGELOG.md) · [Release-Notizen](docs/Release-0.6.2.md).
- [Architektur und selbst bauen](docs/Architecture.md#build-and-packaging) · [MCP-Werkzeuge](docs/McpTools.md) · [Audio-Hardware](docs/AudioHardware.md).

WaveBench Pro wird aktiv weiterentwickelt. Plugin-Verträglichkeit und Live-Latenz hängen von deinem System ab. Behalte beim Ausprobieren neuer Versionen eine Kopie wichtiger Projekte. [Melde Probleme](https://github.com/radioman82/WaveBenchPro/issues) mit Versionsnummer und nachvollziehbaren Schritten.

Der eigene Programmcode von WaveBench Pro steht unter der [MIT-Lizenz](LICENSE). Für Fremdkomponenten gelten eigene Lizenzen: [Hinweise](THIRD-PARTY-NOTICES.md) · [Lizenzdetails](docs/LicenseStatus.md).
