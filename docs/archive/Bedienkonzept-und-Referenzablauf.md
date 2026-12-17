# WaveBench Pro – Referenzablauf und weiterer Ausbau

Stand: 13.12.2026. **Beta, noch keine professionelle Produktionsfreigabe.**

Zuerst muss dieser zusammenhängende Ablauf vorhersehbar funktionieren. Einzelne
bestandene Tests ersetzen die Abnahme des gesamten Arbeitsprozesses nicht.

## Verbindlicher Beispielablauf

1. In Multitrack ein neues Projekt anlegen und benennen. Es erscheint in Projekte.
2. Speichern und direkt in der Projektliste umbenennen. Projektdatei und zugehörige
   Assets müssen weiterhin zusammen passen; bestehende Namen nicht überschreiben.
3. Mehrere WAV/MP3/OGG/FLAC-Samples gemeinsam importieren. Freie Fläche erzeugt
   eigene Spuren; eine ausgewählte Audiospur nimmt die Clips nacheinander auf.
4. Strg+A wählt die Clips projektweit. In der Dateiliste gilt Strg+A dagegen für
   die Dateien. Gruppen lassen sich kopieren, einsetzen und verschieben.
5. Einen Clip in EditView öffnen, einen Teil ausschneiden und zurückgehen. Dieselbe
   Platzierung wird geändert, andere Verwendungen und die Originaldatei bleiben erhalten.
6. Auch ein Datei-Plus während der Clipbearbeitung muss den normalen Ablauf
   fortsetzen: Änderung sicher übernehmen, zurück ins Projekt, Samples hinzufügen.
   Bei einem Konflikt bleibt die Arbeitskopie erhalten und es gibt eine konkrete Meldung.
7. Spur entfernen: ein ausschließlich dort benutztes Medium verschwindet aus der
   Projektliste. Eine gemeinsam benutzte Quelle bleibt sichtbar. Undo stellt Spur,
   Clips und Listeneinträge wieder her; Originaldateien werden nicht gelöscht.
8. Play, Pause, Play: Pause hält den hörbaren Cursor, Play setzt dort fort. Stop
   setzt in beiden Ansichten auf Anfang. Gehaltene Noten/Sustain dürfen nicht hängen.
9. Helle/dunkle Ansicht, kleinstmögliche Spurhöhe und Wiedergabevorbereitung prüfen:
   Beschriftungen bleiben lesbar, linke Spalten blitzen nicht weiß auf.
10. Projekt portabel speichern und erneut öffnen: Spuren, Schnitte, Quellen,
    Effekte, MIDI und Pluginzustände müssen zum gespeicherten Stand passen.

Der lokale Produktionspfad-Test verwendet einen eigenen privaten Windows-Desktop,
synthetische Audiodaten und einen Speicherausgang. Er übernimmt weder Maus noch
Fokus des Betreiberdesktops. Physisches Hören, Gerätetests und Windows-DPI-Wechsel
bleiben gesonderte Abnahmen. Aufnahme-Pause gehört noch nicht zu diesem Durchgang.

## Funktionsprüfung und Prioritäten

Vorhandene Funktionen nicht neu erfinden: Audio-/Projekt-Undo, Wiederherstellung,
Clip-Gruppen, Marker, einfache Fades, Clip-Gain, Spurpegel/Panorama und Effektketten
sind vorhanden. Folgende Ausbauschritte sind im aktuellen Quellstand noch nicht
vollständig umgesetzt oder für professionellen Einsatz abgenommen:

| Priorität | Funktion / tatsächliche Lücke | Benutzerfreundliche Platzierung | Bezug |
|---|---|---|---|
| P0 | Verlässliche Projekt-/Medienverwaltung, kein Verlust bei Abbruch/Recovery | Ein Datei-Menü; aussagekräftige Projektliste, verständliche Statusmeldungen | U09/U13/U16/U18/U20, A09 |
| P0 | Plugin-Absturzschutz über Prozessgrenzen; vollständige Playback-/Export-Parität | Im Hintergrund; ein fehlerhaftes Plugin am betroffenen Slot anzeigen | U10, A12 |
| P1 | Nichtdestruktive Trim-Kanten, echte Crossfades und Nullpunkt-Suche | Direkt an Clipkanten; genaue Werte im Kontextmenü | A05/A06/A11 |
| P1 | Lautstärke-/Panorama-Hüllkurven, später ausgewählte Effektparameter | Pro Spur einblendbare Kurve; kein ständig zusätzliches Fenster | A03/A11 |
| P1 | Busse, Sends und geprüfte Latenzkompensation | Optional aufklappbarer Mixer; kompakter Ein-/Ausgang am Spurkopf | A12/A15 |
| P1 | Einzähler/Metronom, Aufnahme ab Cursor, sichere Overdub-/Latenzabnahme | Bei Transport/Aufnahme, erweiterte Werte unter Audio-Einstellungen | A08 |
| P1 | Einfacher MIDI-Noteneditor für aufgenommene Melodien | Kontextbezogen zur gewählten Instrumentenspur, Audio-EditView erhalten | A04/A08 |
| P1 | Vollständige Lautheits-/True-Peak-Messung, Exportkontrolle | Im Exportdialog und optionalem Master-Meter | A11/A13/A14 |
| P2 | Take-Auswahl, Punch-in, fortgeschrittenes Warp/Comping | Erst nach stabiler Basis, nur bei Bedarf sichtbar | A08/A19 |

Die momentane Lautheitsanalyse besitzt bereits eine RMS-basierte LUFS-Näherung
und eine True-Peak-Schätzung. Das ist keine nachgewiesene vollständige normgerechte
Lautheitsmessung. Eine umfangreiche Effekt-/DAW-Menüparität ist kein Ziel.

## Anordnung ohne weitere Dauer-Panels

| Bereich | Aufgabe |
|---|---|
| Oben, immer gleich | EditView / MultitrackView; Anfang, Ende, Stop, Pause, Play, Aufnahme, Loop; Zeit und Pegel |
| Links, einklappbar | Bewusst geöffnete Projekte und im Kontext relevante Dateien; keine automatische Ordnersammlung |
| Mitte | Große Arbeitsfläche: Clip-Anordnung oder Detailbearbeitung; eine sichtbare Auswahl |
| Am Spurkopf | Name, M/S/R, Quelle und FX; Pegel/Panorama nur bei aufgeklappten Reglern |
| Rechts, ausblendbar | Bestehender Browser; künftige Eigenschaften nur bei gezieltem Aufruf statt weiterer ständiger Fenster |
| Direkt am Inhalt | Fade-/Trimgriffe und ggf. Automationskurven; keine zusätzliche Werkzeugleiste je Funktion |
| Unten, optional | Später ein einblendbarer Mixer. Zoom bleibt an Zeitachse/vertikaler Bildlaufleiste. |

Die jetzige Beta setzt die konkreten Bedienungsfehler um. Der spätere Mixer und
die genannten Profierweiterungen sind Vorschläge/Restaufgaben, keine bereits
vorhandenen oder abgenommenen Funktionen.

Als Referenzen wurden die Trennung von Spursteuerung, Timeline und optionalem
Mixer in [Adobe Audition](https://helpx.adobe.com/audition/desktop/mixing-multitrack-sessions/multitrack-editor-overview.html)
sowie die kontextbezogenen, getrennten Projektzonen in
[Cubase](https://www.steinberg.help/r/cubase-pro/15.0/en/cubase_nuendo/topics/project_window/project_window_overview_r.html)
herangezogen. Übernommen wird das Prinzip klarer Zuständigkeiten, nicht deren gesamte
Funktionsfülle. Die bestehenden beiden Ansichtsschalter bleiben erhalten.

## Lokaler Änderungsauftrag 16.12.2026 – Dateiaktionen und EditView-Effekt

| Funktion | Ziel / Vorbedingungen | Bedienweg und Produktionspfad | Zustand / Gegenoperation | Fehler und Persistenz | Testnachweis |
|---|---|---|---|---|---|
| Datei umbenennen | Ein Eintrag links in Dateien; gespeicherte Quelle muss erreichbar sein | F2 oder Kontextmenü; Quelldatei bleibt im selben Verzeichnis, alle offenen Verweise werden synchronisiert | Dokumentname und Pfad aktualisieren; geänderte Audiodaten bleiben geändert | Vorhandener Zielname/ungültiger Name stoppt ohne Überschreiben; Projektverweise werden als geändert markiert | `RenameSourceFileKeepsStreamingAudioAndModifiedState`; Konfliktziel wird ohne Überschreiben abgewiesen |
| EditView → Multitrack | Keine nicht abgeschlossene Clipbearbeitung; eine oder mehrere Dateien ausgewählt | Pfeil `→` unter der Dateiliste ruft `ImportDocuments` auf; jede Quelle erhält eine eigene Spur | Ein gemeinsamer Projekt-History-Schritt; Projekt-Undo/Redo | Bei Abbruch vor Import keine Spuren; Quelldokumente bleiben unverändert | `BatchImportCreatesParallelTracksAndOneUndoStepWithoutTouchingSources` |
| VST3-Offlineeffekt | Aktives Dokument und geladener Effekt; Auswahl oder ganze Datei | VST3-Browser → anwenden; Ziel-`AudioDocument` wird vor Dialogöffnung eingefangen | Effektname im Audio-Undo; sichtbare Statusleiste; letzter Effekt-Undo entfernt, Redo stellt wieder her | Fehler im Pluginrendering ändert die Samples nicht; andere Dokumente sind unabhängig | `VstEffectReplacementAndUndoStayOnOneDocumentAndExposeRemovalState` |
| Undo / Redo | Verlauf des aktiven Kontextes vorhanden | Pfeile oben neben den Transportknöpfen; dieselben `Undo_Click`/`Redo_Click`-Befehle wie Tastatur | EditView nutzt Dokumenthistorie; Multitrack nutzt Projekthistorie | Schaltflächen deaktiviert bei leerem Verlauf; Werkzeughinweis nennt Änderung bzw. Kontext | Audioundo-Tests plus Projekthistorie-Tests; WPF-Klickabnahme offen |
| Play-Farbe | Immer sichtbar | Rote Play-Schaltfläche in Transportleiste | Kein Audiostatus wird geändert | Heller/dunkler Modus muss lesbar bleiben | XAML kompiliert; visuelle WPF-Abnahme offen |

Lokale Verifikation dieses Auftrags: Anwendungstestsuite **602/602 erfolgreich**.
Der Test belegt den Audioeffekt-Datenpfad ohne ein installiertes reales VST3-Plugin.
Plugin-GUI, tatsächliche Wiedergabe, Rechtsklick/F2-Bedienung sowie Statusleisten- und
Farbkontrast sind noch nicht interaktiv abgenommen. Der Build ist `LOCAL_ONLY` und
keine Veröffentlichung.


### EditView-Effektkette im Testbuild beta.11

VST3-Effekte aus dem Browser werden zunächst in die Effektkette vorgemerkt. **Effekte hinzufügen…** öffnet den Ketteneditor: links stehen verfügbare Effekte, rechts die aktive Reihenfolge. Dort lassen sich Effekte hinzufügen, verschieben, deaktivieren, konfigurieren und einzeln aus dem Entwurf entfernen. **Anhören** erstellt eine temporäre Vorschau. **Übernehmen** rendert die ganze Kette auf die aktuelle Auswahl oder die gesamte Datei und schließt das Fenster. Der gesamte Renderlauf ist ein einzelner Undo-Schritt.

Die Statuszeile nennt vorgemerkte und gerenderte Ketten. Dieser Name ist ein Hinweis der laufenden Sitzung und keine WAV-Metadatei. Das Audio bleibt gerendert; zum Entfernen des Klangs wird Undo verwendet. Automatisierte Tests: 605/605 bestanden. Interaktive Plugin-GUI- und Hörabnahme ist nicht erfolgt.


### Testbuild beta.12: VST-Livevorschau und erhaltene Slots

Der **Live**-Schalter im Editor eines Rack-VSTs spielt jetzt den gewählten EditView-Bereich durch genau die Plugin-Instanz, deren Parameter gerade geändert werden. Ausschalten oder Schließen beendet diese Wiedergabe. Bereits gerenderte Effekt-Slots bleiben beim erneuten Öffnen in der Effektkette stehen. Wird eine neue Stufe angehängt, rendert WaveBench nur diese neuen Stufen; die bereits im Audio enthaltenen Effekte werden nicht doppelt angewendet. Einen bereits gerenderten Slot ändern oder entfernen: zuerst den letzten Render-Schritt rückgängig machen, dann Kette bearbeiten und erneut übernehmen. Undo/Redo stehen rechts neben der Pegelanzeige in derselben oberen Zeile; ihre Rücksprung-Symbole unterscheiden sich vom Loop-Kreis.
\n\n### Testbuild beta.13: kompakte Toolbar und klare Importaktionen\n\nUndo und Redo bleiben direkt bei den Transporttasten, mit geringem Abstand rechts neben Loop; die beschrifteten Tasten **Undo** und **Redo** sind klar vom Loop-Symbol getrennt. Der EditView-Button heißt **Effektkette bearbeiten**. Die Dateispalte ordnet **+**, **−** und den farbigen Übernahme-Pfeil in dieser Reihenfolge an. Das Menü **+ Spur** enthält nur leere Audiospur und Instrumentenspur. Audiodateien werden über **+ Datei** ausgewählt und durch den Importpfad als eigene Spuren ins Projekt eingefügt.\n