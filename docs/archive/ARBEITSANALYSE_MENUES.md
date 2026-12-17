# Bestandsaufnahme: Hauptmenüs

Stand: 16.12.2026 · Phase A (Analyse; keine Bedienungsänderung freigegeben)

Die Untersuchung basiert auf dem lokalen Quellstand inklusive vorhandener, nicht committeter Änderungen. Geprüft wurden MainWindow.xaml, MainWindow*.cs, WaveformView.cs, SequencerView*.cs und die Bedienkonzepte. Keine GUI-Übernahme. Bedienzustände wurden aus XAML und Handlern abgeleitet.

Die statische XAML enthält 7 Hauptmenüs und 118 MenuItem-Elemente insgesamt (einschließlich Untermenüs und der beiden statischen Kontextmenüs). Das ist die deklarierte Anzahl, keine Anzahl jeweils sichtbarer oder ausführbarer Aktionen.

| Menü | Vorhandener Inhalt | Abhängigkeit / Prüfpunkte |
|---|---|---|
| Datei | Einzeldatei neu/öffnen/zuletzt; Dokument speichern/exportieren; Stapelkonvertierung; schließen/beenden | Projektaktionen sind in eigenes Projektmenü getrennt. Dokument-Speicherbefehle werden in Multitrack deaktiviert. |
| Bearbeiten | Undo/Redo, Zwischenablage, Löschen/Stille, Teilen/Kürzen, Auswahl | Auswahlabhängige Einträge werden deaktiviert, wenn keine passende Auswahl besteht. |
| Projekt | Projekt neu/öffnen/wiederherstellen, speichern/portabel, Metadaten, Master-FX, Mixdown | Alle Aktionen beziehen sich auf das Mehrspurprojekt; projektspezifische Einträge werden in EditView deaktiviert. |
| Ansicht | Projekt-/Dateispalte, Zoom, Marker, Spektrogramm, Pegelanzeige, Theme | Zoom bedient beide Ansichten; Auswahlzoom/Spektrogramm sind EditView-spezifisch. Darstellung steht nur hier im Hauptmenü. |
| Effekte | Amplitude, Filter, Dynamik, deaktivierte Rauschminderung | EditView-Audioeffekte; Master-FX und Pluginverwaltung sind ausgelagert. |
| Werkzeuge | Analyse/Sample-Erkennung, Samplebibliothek/Factory, Pluginverwaltung, Hardware/MIDI, Einstellungen, experimentelle Playbackoptionen, MCP | Verwaltungs- und Analysefunktionen zusammen; experimentelle Optionen bleiben klar markiert. |
| Hilfe | Bedienübersicht und Info | Bedienübersicht erklärt die wichtigsten Shortcuts; Detailhilfe bleibt ein möglicher späterer Ausbau. |

## Doppelungen und Konflikte

- Spektrogramm und Pegelanzeige stehen nur unter Ansicht im Hauptmenü.
- Datei-Neu/Öffnen sind aus dem Wellenform-Kontextmenü entfernt; Neu aus Auswahl bleibt als lokale Aktion.
- Aufnahme bleibt über Transport und Strg+R erreichbar; ein redundanter Audio-Menüeintrag entfällt.
- VST-Scans, Hardware/MIDI, Samplewerkzeuge und Einstellungen sind unter Werkzeuge zusammengeführt.
- Dokument- und Projektspeichern sind getrennt beschriftet und je Ansicht ein-/ausgeschaltet.

## Zustandsprüfung für Phase B

Jeden Befehl für EditView/Multitrack, leere/aktive Auswahl, laufende Wiedergabe und Undo/Redo prüfen. Marker/Zoom müssen auf Datei oder Projekt wirken, Sichtbarkeit/Enabled-Zustand muss zum aktiven View passen. Experimentelle Funktionen deutlich kennzeichnen. Die freigegebene Zuordnung und ihr Status stehen in VORSCHLAG_MENUESTRUKTUR.md und FREIGABELISTE_MENUEBEREINIGUNG.md.
