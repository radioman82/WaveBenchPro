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
