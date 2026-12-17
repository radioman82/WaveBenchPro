# VST3: MIDI und gespeicherte Instrumentenklänge

Die native Verarbeitung von Instrumenten mit mehreren Audioausgängen verwendet nun das vollständige 48-Byte-Ereignisformat des VST3-SDK für Windows x64. Note-on und Note-off haben unterschiedliche Nutzdaten; zusammengehörige Noten behalten dieselbe ID und werden nach ihrer Position im Audioblock sortiert.

Komponenten- und Controller-Zustand werden über native Streams gespeichert. Das Zustandsformat ist mit dem vorhandenen V3ST-Container kompatibel. Beschädigte Längen und unbekannte Formatversionen werden vor dem Laden in ein Plugin abgewiesen. Vorhören, Klangübernahme und Live-Spuraufnahme nutzen denselben gesicherten Instrumentenzustand.

Die direkte Klangwahl im Plugin bleibt erhalten. Bei stummen Noten verweist die Meldung auf Sound, MIDI-Port und Kanal. Der dauerhafte Hinweis auf fehlende gespeicherte MIDI-Noten wurde entfernt.

## Prüfung

- Automatisierte Tests prüfen das native Ereignisformat über einen COM-Aufrufer sowie Zustandscontainer, ungültige Daten und Stream-Verhalten.
- Ein optionaler Test kann ein lokal installiertes Instrument ohne Audiogerät und ohne Fenster laden, MIDI verarbeiten und den Zustand in einer zweiten Instanz wiederherstellen. Dafür `WAVEBENCH_VST3_PROBE` auf den Ergebnisordner und `WAVEBENCH_VST3_INSTRUMENT` auf den exakten Namen im lokalen Instrumentenkatalog setzen. Optional lädt `WAVEBENCH_VST3_PRESET` eine eigene Preset-Datei.
- Ohne diese Variablen werden keine fremden Plugins oder Audiogeräte geöffnet. Plugin-spezifische Klang- und Latenztests bleiben eine gesonderte Prüfung.

Am 9. Dezember 2026 bestanden 519 Editor-Tests und 19 MCP-Tests im Release-Build. Der optionale Test mit einem installierten Instrument war dabei nicht aktiviert. Eine erneute GUI- oder Hardware-Abnahme war nicht Teil dieser GitHub-Aktualisierung.

Es werden keine fremden Instrumente, Soundbibliotheken oder privaten Musikprojekte mitgeliefert.
