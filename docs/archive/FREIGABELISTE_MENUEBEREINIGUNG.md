# Freigabe und Umsetzung: Menübereinigung

Stand: 16.12.2026 · Phase B lokal umgesetzt

Die Betreiberfreigabe „ja alles freigegeben“ gilt für den vorgelegten Vorschlag.
Fachliche Funktionen und bestehende Handler wurden weiterverwendet; es wurden
keine Audio-Engine-, Projektformat-, Plugin- oder MCP-Protokolländerungen gemacht.

## Kategorien und Entscheidung

| Kategorie | Aktuelle Bezeichnung / Ort | Tatsächliche Funktion | Umsetzung |
|---|---|---|---|
| BEHALTEN | Neue Audiodatei / Datei | Leeres EditView-Dokument | Im Datei-Menü unter „Audiodokument“; Strg+N bleibt. |
| BEHALTEN | Öffnen / Datei, Strg+O | Einzeldatei öffnen oder je Ansicht ins Projekt importieren | Unter „Datei > Audiodokument“. |
| BEHALTEN | Projekt neu/öffnen/wiederherstellen und speichern | Projektverwaltung | Unter eigenem Hauptmenü „Projekt“. |
| BEHALTEN | Dokument speichern/exportieren | Speichert/exportiert einzelnes Audiodokument | Eigene, eindeutig benannte Gruppe unter „Datei“. Nur in EditView aktiv. |
| BEHALTEN | Editieren und Undo/Redo | Dokument- oder Clipbearbeitung mit vorhandener History | Unter „Bearbeiten“, Handler unverändert. Auswahlabhängige Befehle werden ohne Auswahl deaktiviert. |
| BEHALTEN | Aufnahme | Audio-/Instrumentenaufnahme | Transportbutton und Strg+R bleiben primäre Bedienwege; redundanter Menüweg entfällt. |
| BEHALTEN | Zoom, Marker, Theme, Pegel | Ansicht und Bedienkomfort | Unter „Ansicht“; Zoom bedient beide Views, Auswahlzoom/Spektrogramm sind kontextabhängig. |
| BEHALTEN | Audioeffekte (Amplitude, Filter, Dynamik) | Bearbeitet aktive EditView-Auswahl | Bleibt unter „Effekte“; gesamtes Menü deaktiviert ohne EditView-Dokument. |
| BEHALTEN | Export-/Projekt-Mixdown | Rendert/überwacht den Mehrspurmix | Unter „Projekt“; in EditView deaktiviert. |
| BEHALTEN | VST/VSTi und Effektbrowser | Plugins suchen, hinzufügen oder erneut scannen | Katalog und Scanner unter „Werkzeuge > VST-Verwaltung“; Browser/Dragpfade bleiben. |
| BEHALTEN | Hardware, MIDI, Samplebibliothek, Sample Factory, MCP, Wiedergabepuffer | Konfiguration/Analyse/Integration | Unter „Werkzeuge“, experimentelle Blockwiedergabe bleibt ausdrücklich markiert. |
| VERSCHIEBEN | Projektbefehle / ursprünglich „Datei“ | Betrifft Projektdatei/-assets | In das neue „Projekt“-Hauptmenü, getrennt von Audiodokumentoperationen. |
| VERSCHIEBEN | Master-Effektkette / ursprünglich „Effekte“ | Effektkette auf Projekt-Master | Unter „Projekt“; in EditView nicht verfügbar. |
| VERSCHIEBEN | VST-Katalog und Scans / ursprünglich „Effekte“ | Pluginverwaltung, keine destruktive Audioeffektbearbeitung | Unter „Werkzeuge > VST-Verwaltung“. |
| VERSCHIEBEN | Audioanalyse und Sample-Erkennung / ursprünglich „Audio“ | Analyse des aktiven Audios | Unter „Werkzeuge“; ohne aktives EditView-Dokument deaktiviert. |
| VERSCHIEBEN | Hardware/MIDI/Samplebibliothek/MCP / ursprünglich „Optionen“ | Gerätekonfiguration und Integrationen | Unter „Werkzeuge“; „Einstellungen“ ebenfalls dort. |
| ZUSAMMENFÜHREN | Spektrogramm und Pegelanzeige / „Ansicht“ plus „Audio > Analyse“ | Darstellung | Ein Hauptmenüort: „Ansicht“. Die Anzeigezustände bleiben dort ansprechbar. |
| ZUSAMMENFÜHREN | Aufnahme / Audio-Menü plus Transport | Startet/stoppt Aufnahme | Transport und Strg+R bleiben; das separate Audio-Menü entfällt. |
| ZUSAMMENFÜHREN | Dokument- und Projektspeichern / ähnliche Bezeichnungen | Unterschiedliche Speicherziele | Getrennt als Audiodokument- und Projektaktionen beschriftet; Strg+S/Strg+Umschalt+S nur für die aktive Ansicht angezeigt. |
| UMBENENNEN | „Speichern“, „Speichern unter“, „Exportieren“ | Einzeldateioperationen | „Audiodokument speichern“, „Audiodokument speichern unter“, „Audiodokument exportieren“. |
| UMBENENNEN | „Gesamte Datei“ und allgemeine Zoomtexte | Zoomt EditView oder Multitrack passend ein | „Gesamte Datei oder Timeline anzeigen“, Erklärung benennt beide Ansichten. |
| UMBENENNEN | „Rauschminderung“ | Nicht implementiert | Sichtbar als „Rauschminderung (nicht verfügbar)“, deaktiviert; keine vorhandene Funktion verloren. |
| OPTIONAL | Blockwiedergabe / Werkzeuge | Experimenteller Wiedergabepfad und Puffergröße | Bleibt sichtbar und als experimentell gekennzeichnet. |
| OPTIONAL | Sample Factory / Datei | Sampleerzeugung | In Werkzeuge verschoben, Funktion bleibt erreichbar. |
| ENTFERNEN -- nur als Vorschlag | Datei-Neu/Öffnen im Wellenform-Kontextmenü | Globale Dokumentaktionen | Aus dem lokalen Kontextmenü entfernt; weiterhin im Hauptmenü und per Shortcut erreichbar. |
| ENTFERNEN -- nur als Vorschlag | Doppelte Anzeige-/Aufnahme-Menüpunkte | Doppelte Wege ohne abweichende Wirkung | Duplikate im Hauptmenü entfernt; häufige Anzeige/Transportaktionen bleiben in Ansicht bzw. Transport. |
| UNKLAR -- Rückfrage erforderlich | Keine offenen Strukturentscheidungen nach der Freigabe | – | Für die lokale Umsetzung kein Produktblocker offen. Manuelle GUI-/Audioabnahme steht noch aus. |

## Implementierte Struktur

1. **Datei** – Audiodokument neu/öffnen/zuletzt; Dokument speichern/exportieren;
   Stapelkonvertierung; Schließen/Beenden.
2. **Bearbeiten** – Undo/Redo, Zwischenablage, Löschen/Stille, Auswahl,
   Teilen/Kürzen.
3. **Projekt** – Projekt neu/öffnen/wiederherstellen/speichern, Metadaten,
   Master-FX, Mixdown.
4. **Ansicht** – Projekt-/Dateispalte, Zoom/Marker, Spektrogramm, Pegel, Themes.
5. **Effekte** – Amplitude, Filter, Dynamik; nicht verfügbare Rauschminderung
   deutlich gekennzeichnet.
6. **Werkzeuge** – Analyse, Samples, Pluginverwaltung, Hardware/MIDI,
   Einstellungen, experimentelle Wiedergabe, MCP.
7. **Hilfe** – kurze Bedienübersicht und Info.

## Inventarumfang

- 7 Hauptmenüs, 12 verschachtelte Untermenügruppen und 105 Einträge unter dem
  Hauptmenü in der statischen XAML.
- 118 MenuItem-Elemente insgesamt in MainWindow.xaml, einschließlich beider
  statischer Kontextmenüs.
- 2 statische Kontextmenüs und 4 dynamische Menüfabriken (Projekt-Plus,
  Spur-Plus, Spurkopf sowie Clip/Timeline). Anzahl sichtbarer Clipbefehle hängt
  von Auswahl und Spurtyp ab.
- 40 deklarierte Buttons/ToggleButtons in MainWindow.xaml. Laufzeitgenerierte
  Spur- und Clipknöpfe sind darin nicht enthalten.

## Technische Änderungen

- Menübeschreibungen stehen in Tooltips und werden beim Überfahren zusätzlich
  vorübergehend in der Statuszeile angezeigt.
- Dokument- und Projekt-Speicheraktionen zeigen abhängig von der Ansicht nur den
  passenden Eintrag und die dazugehörige Tastenkombination.
- Auswahlaktionen werden bei fehlender Auswahl deaktiviert; Projektbefehle sind
  in EditView deaktiviert, EditView-Effekte in MultitrackView.
- Das Wellenform-Kontextmenü enthält lokale Bearbeitungsaktionen und keinen
  globalen Öffnen-/Neu-Befehl. Einfügen ist am Cursor verfügbar.
- Die Hilfeübersicht erklärt die Ansicht-abhängige Speicherwirkung und die F2-
  Bedeutungen.

## Test- und Freigabestatus

`VERIFIED_LOCAL` für Build und automatisierte Tests: Release-Build mit 0
Warnungen/Fehlern; Editor-Tests 599/599 bestanden, einschließlich neuer
WPF-Menü-/Zustandstests; MCP-Tests 21/21 bestanden. Ein früher parallel zum
MCP-Lauf ausgeführter Editor-Testlauf meldete zwei Fehler in nicht menübezogenen
Playback-/VST-Tests; der danach einzeln wiederholte vollständige Editorlauf war
grün.

Eine manuelle Sicht-/Audiogeräteabnahme steht noch aus. Keine Test-EXE erstellt,
kein Commit, Push, Merge oder Release im Rahmen dieses Schritts.
