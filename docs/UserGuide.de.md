# WaveBench Pro 0.7.0 — Benutzerhandbuch

## Beta 0.7.1 – Bedienungskorrekturen

Stop springt immer an den Anfang. Pause hält die Cursorposition; Play setzt fort.
Die Dateiliste zeigt im Mehrspurmodus standardmäßig nur verwendete Medien. Diese
Bereinigung lässt sich in Einstellungen abschalten. Originaldateien bleiben erhalten.
Dateiaktionen und die Rückkehr aus EditView übernehmen die Clipbearbeitung direkt.
„Leere Audiospur“ und „Audiosamples hinzufügen“ sind getrennt beschriftet. Der Import
unterstützt jetzt auch MP3, FLAC und OGG; ASIO bleibt deaktiviert.
Das **+ unter Dateien** legt jedes ausgewählte Sample auf eine eigene neue Spur,
auch wenn vorher eine andere Spur ausgewählt war. Für den Import in eine bestimmte
vorhandene Spur deren spurbezogene Importaktion verwenden.
Strg+A wählt im Mehrspurfenster alle Clips und in der Dateiliste alle Einträge;
mehrere Dateien lassen sich gemeinsam auf eine Spur/freie Fläche ziehen.
„Alle M“ und „Alle S“ schalten sämtliche Spuren gemeinsam; Undo nimmt den Schritt zurück.
Noch eine Beta, keine Freigabe für professionelle Produktion.

## EditView-Dateien und Effekte – aktueller Testbuild

- Eintrag links in **Dateien** auswählen und **F2** drücken oder rechtsklicken → **Umbenennen**.
  Bei gespeicherten Dateien wird die Quelldatei im selben Ordner umbenannt; Dateityp und
  Inhalt bleiben erhalten. Bei noch ungespeicherten Dokumenten ändert sich zunächst der Name.
- Mehrere Einträge in **Dateien** mit Strg-/Umschalt-Klick auswählen und unten auf **→**
  wählen. Jede gewählte Datei kommt als eigene neue Audiospur in das Projekt. Das Projekt-Undo
  entfernt diese Spuren gemeinsam; die Quelldateien bleiben erhalten.
- Ein in EditView angewendeter VST3-Effekt wird in die aktive Datei gerendert. Die Leiste
  unter dem Dateinamen nennt den Effekt. **Effekt entfernen** nimmt genau diesen letzten
  Effektschritt mit Audio-Undo zurück; bei späteren Bearbeitungen müssen diese zuerst
  rückgängig gemacht werden. Wiederholen stellt den Effekt wieder her. Andere geöffnete Dateien
  werden nicht verändert.
- Beim Anklicken einer Projektdatei in der EditView bleibt ihre Position in der Dateiliste und in den Dokument-Tabs erhalten.
- Im Mehrspurmodus zeigt die Dateispalte oben nur Projektmedien; unabhängig in der EditView geöffnete Dateien liegen darunter im standardmäßig eingeklappten Bereich **Weitere geöffnete Dateien (nicht im Projekt)** und lassen sich bei Bedarf direkt in eine Spur ziehen.
- Die Pfeile **↶ Undo / ↷ Redo** stehen rechts neben den Transportknöpfen vor der Zeitanzeige. Sie steuern Undo und Redo kontextabhängig für die aktive EditView-Datei oder das Mehrspurprojekt. Play ist rot markiert.

| Bedienweg | Vorbedingung/Ziel | Änderung | Gegenoperation | Prüfung |
|---|---|---|---|---|
| F2/Rechtsklick → Datei umbenennen | Ein Dateieintrag ist ausgewählt | Quelldatei und alle geöffneten Verweise werden umbenannt; Projekt wird als geändert markiert | Projekt erneut speichern; Audio bleibt identisch | RenameSourceFile Streaming-/Dirty-Test |
| Mehrfachauswahl → → Mehrspur | Keine laufende Clipbearbeitung; Projektimport verfügbar | Je Datei eine Spur, gemeinsamer Projektschritt | Projekt-Undo/Redo | BatchImportCreatesParallelTracks… |
| VST3-Effekt anwenden | Aktive Datei und Plugin erfolgreich geladen | Nur Ziel-Audioquelle ändert sich; Verlauf nennt den Plugin-Namen | Effekt-Undo/Redo | VstEffectReplacementAndUndo…; tatsächliche Plugin-GUI-Abnahme noch offen |
| Undo/Redo-Statusleistenknöpfe | Verlauf im aktiven Kontext | Bedient Audio- oder Projekthistorie wie Strg+Z/Strg+Y | Gegenpfeil | Audio-/Projekt-Undo-Tests |



## Änderungen in Version 0.7.0: VSTi, Notenstopp und Navigation

Eingeklappte Projekte/Dateien lassen sich direkt über die beschrifteten seitlichen
Reiter wieder öffnen. Rechts im Mehrspurfenster liegen die vertikale Bildlaufleiste
und größere Plus/Minus-Knöpfe für die Spurhöhe; horizontaler Zoom bleibt unten.
Stop beendet auch gehaltene Keyboard-Noten und Sustain. Stage-73 V nutzt einen
gezielt geprüften alternativen Live-Host gegen den reproduzierten Absturz.
Prüfumfang und Grenzen: [aktueller Prüfbericht](VSTi-Navigation-Korrektur-2026-12-11.md).


## Reduzierte Oberfläche in Version 0.7.0

Dieser Abschnitt beschreibt die Oberfläche in Version 0.7.0. Datierte Testberichte
behalten ihren ursprünglichen Entwicklungskontext.

- Links stehen **Projekte** und **Dateien** nebeneinander. Das jeweilige **+** öffnet die
  passenden Aktionen. **−** schließt einen Listeneintrag bzw. entfernt eine Projektzuordnung;
  Originaldateien werden nicht gelöscht. Beim Entfernen verwendeter Medien und gefüllter
  Spuren erfolgt eine Rückfrage; Projektänderungen lassen sich rückgängig machen.
- **EditView** und **MultitrackView**, Transport, Zeit und Stereopegel stehen gemeinsam oben.
  Dokumentbefehle liegen unter **Datei**, Projektbefehle unter **Projekt**, Audio-Hardware
  und Live-MIDI unter **Werkzeuge**. Die Ansichtsschalter bleiben an derselben Stelle.
- Der **VST-Browser** rechts bietet eine gemeinsame Suche nach Name/Hersteller und die
  ausklappbaren Gruppen Instrumente und Effekte. **×** oder **▣** oben blendet ihn vollständig
  aus/ein. Breite und Sichtbarkeit werden gespeichert. Die Umschaltung erhält die laufende
  Wiedergabe/Aufnahme, Cursor, Auswahl und den bestehenden Zoom; sie lädt keine Plugins.
- Instrumente können auf freie Mehrspurfläche oder eine leere Spur gezogen werden.
  Ein bestehendes Instrument wird erst nach Bestätigung ersetzt. MIDI, Audioclips und FX
  bleiben dabei erhalten; der vorige Instrumentzustand ist per Rückgängig wiederherstellbar.
  Gefüllte reine Audiospuren sind kein Instrumentziel. Der Instrumentname öffnet den Editor;
  der Pfeil daneben wählt ein anderes Instrument. Mehrfachauswahl bleibt beim Hinzufügen
  neuer Instrumentenspuren über die Instrumentauswahl verfügbar.
- Effekte auf eine Spur bzw. **Master FX** ziehen, um sie am Ende der jeweiligen Kette
  anzufügen. Freie Mehrspurfläche ist kein Effektziel. Im EditView führt ein Effekt zur
  vorhandenen Effektanwendung für die Auswahl/Datei. Die Kataloglisten löschen keine Plugins.
- **+ / − Spuren** unten verwaltet die Spuren. **M**, **S**, **R**, Instrument und FX sind im
  Spurkopf erreichbar. Der Aufklapppfeil zeigt Lautstärke und Panorama. Horizontale und
  vertikale Zoomtasten bleiben unten.

Automatisierte Funktionsprüfung und WPF-Renderprüfung sind dokumentiert in
[Testbericht zur reduzierten Oberfläche](Reduzierte-Oberflaeche-Testbuild-2026-12-11.md).
Ein interaktiver Durchgang mit echten Geräten, Pluginfenstern und Windows-DPI-Wechsel
steht noch aus. Siehe dazu die aktuellen [Versionshinweise](Release-0.7.0.md).

[English](UserGuide.md) · [KI-Anbindung](MCP-Anbindung.md)

Ziel: öffentliches Windows-Paket mit WAV/WASAPI, Tag `v0.7.0`. Quellcommit, Quellbaum
und EXE-Prüfsummen stehen in `BUILD.json`. Die aktuellen Screenshots zeigen die
tatsächliche Oberfläche. Die vollständige Audio-/DPI-Abnahme bleibt offen; dieses
Handbuch bestätigt nicht sämtliche Plugin-/Hardwarekombinationen.

### VSTi-Korrekturen im aktualisierten Testbuild

Der **MIDI-Eingang** ist oben sichtbar. Die im Pluginfenster gewählte Keyboardquelle
wird beim Schließen in die Mehrspuransicht übernommen, sodass die ausgewählte Spur
weiter spielbar bleibt. **R** im Spurkopf startet die Instrumentenaufnahme; **Stopp**
oder **●** oben beendet sie und übernimmt Audio sowie bearbeitbare MIDI-Noten.
Bei einem einzigen Eingang kann R diesen auswählen, bei mehreren Eingängen zuerst
die angezeigte Quelle wählen. **Werkzeuge → MIDI-Eingänge aktualisieren** erneuert die Liste.

Im Pluginfenster stehen MIDI-Bedienung oben und **Schließen** fest unten rechts.
Sound und Preset bleiben beim Schließen in der Spur erhalten. Optionale Muster-/Tempo-
und Renderfunktionen stehen unter **Notenmuster und Rendern**; **Muster als Clip übernehmen**
rendert das ausgewählte Muster. Instrumente können aus dem Browser auf freie Fläche
oder passende Spurköpfe gezogen werden. Details im
[Prüfbericht](VSTi-Bedienkorrekturen-Testbuild-2026-12-11.md).

### Sampleauswahl im Audiospurkopf

**Audio** und der Pfeil daneben öffnen die Audiosample-Auswahl für diese Spur,
keine VSTi-Auswahl. Startordner: **Bearbeiten → Einstellungen → Ordner für Samplequellen**.
Vorhandene eingestellte Audioordner stehen auch als Schnellzugriffe bereit.
Mehrere Samples können an der Cursorposition importiert und per Rückgängig entfernt
werden. VSTi-Editor und Instrumentwechsel erscheinen nur bei Instrumentenspuren.

### Projekt direkt in der Liste umbenennen

Projekt links auswählen, **F2** oder **Rechtsklick → Umbenennen…** wählen. Der Name
ist vollständig markiert. **Enter** bzw. Verlassen der Eingabe übernimmt, **Escape**
bricht ab. Die Projektdatei bleibt im selben Ordner; Quellen und Assetverknüpfungen
bleiben erhalten. Ausstehende Bearbeitungen werden dadurch nicht gespeichert und
ihre Undo-Historie bleibt bestehen. Vorhandene Zieldateien werden nicht überschrieben.

### Aktuelle Bedienkorrekturen: Spuren, Dateien und Master FX

- **Spurkopf anklicken → Entf** entfernt die Spur wie der Minusknopf, bei Inhalt mit
  Rückfrage und mit Undo. Clip-/Bereichsauswahl und Texteingabe behalten ihre eigene Löschwirkung.
- **Dateien +** importiert im Mehrspurmodus Samples und wählt den neuen Eintrag aus.
  **−** entfernt nach Bestätigung dessen Projektplatzierungen und schließt den Eintrag;
  Originaldateien bleiben gespeichert. Rückgängig stellt das Medium wieder bereit.
- Pegelanzeige bei ausreichendem Platz 50 % breiter; blaue/violette Instrument-/FX-Knöpfe
  mit weißer Schrift. Der ungenutzte Menüpunkt Fenster entfällt.
- Unter **Bearbeiten → Einstellungen** sind beide VST3-Scanbefehle erreichbar.
- **Master FX → Effekt bearbeiten → Live ▶** hört den geöffneten Effekt auf einer
  Schleife des Spur-Mixes ab Cursor/Auswahl vor (maximal 30 Sekunden). Die gesamte
  Masterkette wird dabei nicht zusätzlich angewendet. Schließen stoppt die Vorschau.
  Vorhandene Audioclips sind erforderlich. Hör-/Hardwareabnahme weiterhin offen.

### Acht aktuelle Bedienungsänderungen

- Im **EditView** ist die Projektspalte ausgeblendet. Beide linken Spalten lassen sich
  über **‹** zuklappen und unter **Ansicht → Projektspalte / Dateispalte** wieder öffnen.
- Eine aufgenommene Instrumentenspur über ihren Clip oder **EditView** bearbeiten:
  sichtbar ist nur eine Datei. Rückwechsel zu **MultitrackView** übernimmt die Änderung
  direkt in dieselbe Platzierung; keine zusätzliche WAV-Spur nötig. Originaldatei,
  Instrumentzustand und MIDI bleiben geschützt. **Verwerfen und zurück** bleibt möglich.
- Effektfenster: Katalog links mit Suche, Kette rechts. Auswahl mit **→**, Doppelklick
  oder Ziehen hinzufügen. Rechts ordnen/bearbeiten/entfernen. **Anhören** testet den Entwurf,
  **Stopp** kehrt zur übernommenen Kette zurück, **Übernehmen** speichert. Schließen fragt
  bei nicht übernommenen Änderungen nach. Es wird kein Standardeffekt automatisch gewählt.
- Das **×** im Spurkopf entfernt die Spur. **+ Spur / − Spur** stehen getrennt von den
  kompakten Zoomgruppen **↔ / ↕** mit **⊖ / ⊕ / ↺**.
- **Strg-Klick** wählt mehrere Clips. **Strg+C/X/V** verarbeitet die Gruppe und erhält
  relative Zeit-/Spurabstände. Ausgewählte Gruppen gemeinsam horizontal ziehen; für
  Spurwechsel ausschneiden und auf der Zielspur einfügen. Der Kontextbefehl
  **Auswahl als Taktmuster 4× wiederholen** eignet sich z. B. für Kick auf 1 und 4 im 4/4-Takt.
- **☀ / ☾** oben wählt hell/dunkel; die Einstellung bleibt gespeichert.

Prüfungen und noch offene physische Bedien-/Hardwareabnahme im
[Acht-Punkte-Testbericht](Acht-Bedienungswuensche-Testbuild-2026-12-11.md).

## 01 — Installation und erster Start

Ziel: Programm starten und Geräte auswählen.

1. `WaveBenchPro-0.6.2-win-x64.zip` vollständig in einen beschreibbaren Ordner entpacken.
2. `WaveBenchPro.exe` starten; die Begleitdateien zusammenlassen.
3. **Werkzeuge → Audio-Hardware…** öffnen, Ausgang und Eingang getrennt auswählen
   und bestätigen. Zunächst WASAPI Shared verwenden.
4. Eine WAV öffnen und kurz abspielen; Pegelanzeige und Ausgabelautstärke prüfen.

Die .NET-Laufzeit ist enthalten. VST3-Plugins und MIDI-Geräte stellt der Anwender bereit.
Komprimierte Formate und ASIO sind im öffentlichen Paket deaktiviert. Das Vollprofil
der Entwicklung bietet zusätzliche Formate; diese gehören nicht zu dieser Anleitung.

## 02 — Oberfläche

Die Menüleiste ist nach Aufgabe gruppiert. Deaktivierte Befehle sind in der aktuellen
Ansicht oder mit der aktuellen Auswahl nicht verfügbar. Beim Überfahren eines Befehls
erscheint seine Kurzbeschreibung unten in der Statuszeile.

### Menüreferenz

- **Datei** – einzelne Audiodateien neu anlegen, öffnen und zuletzt verwendete Dateien
  aufrufen. **Speichern**, **Speichern unter** und **Exportieren** gelten für das aktive
  EditView-Dokument. **Stapelkonvertierung** verarbeitet mehrere Dateien nacheinander;
  **Schließen** schließt das aktive Dokument, **Beenden** die Anwendung. Projekte werden
  im Menü **Projekt** verwaltet.
- **Bearbeiten** – Undo/Redo für die aktive Ansicht; Ausschneiden, Kopieren, Einfügen
  und Löschen für die aktuelle Auswahl. In EditView bearbeiten die Befehle Audioauswahl
  und Cursor; in MultitrackView die ausgewählten Clips oder Spuren. **Stille einfügen**,
  **Auswahl durch Stille ersetzen**, **Neu aus Auswahl**, **Am Cursor teilen** und
  **Auf Auswahl kürzen** ändern Audio bzw. Platzierung. **Auswahl präzise setzen** und
  **Letzte Auswahl wiederherstellen** helfen beim genauen Arbeiten. **Alles auswählen**
  richtet sich nach dem fokussierten Bereich.
- **Projekt** – Mehrspurprojekte erstellen, öffnen oder wiederherstellen und speichern.
  **Projekt portabel speichern** bündelt die benötigten Projektmedien für die Weitergabe.
  **Projekt-Metadaten** zeigt Projektdaten; **Master-Effektkette** bearbeitet den Mixbus.
  **Mixdown anhören** spielt einen vorübergehend gerenderten Gesamtmix, **Mixdown als WAV
  exportieren** schreibt ihn in eine Datei. Diese Befehle sind im Mehrspurmodus verfügbar.
- **Ansicht** – Projekt- und Dateispalte unabhängig ein-/ausblenden. **Zoom, Marker und
  Anzeige** bündelt horizontalen/vertikalen Zoom, Auswahlzoom, vorherigen Zoom und
  Gesamtansicht; Marker setzen, anspringen oder entfernen; Spektrogramm und Stereo-
  Pegelanzeige schalten. **Helle Oberfläche** und **Dunkle Oberfläche** wechseln das
  Farbschema. Die Ansichtsschalter EditView/MultitrackView bleiben oben neben dem Transport.
- **Effekte** – kontextabhängig zur aktiven Ansicht:
  - In der EditView: **Effektkette (Native & VST3)…** (auch direkt über den Button **Effekte…** oben rechts in der EditView erreichbar) sowie auswahlbezogene Einzelaktionen über Amplitude (Verstärken, Normalisieren, Fades, Polarität, Rückwärts, DC-Offset), Filter (Hoch-/Tiefpass, Equalizer) und Dynamik (Kompressor, Peak-Clipper). **Rauschminderung** ist derzeit ausdrücklich nicht verfügbar.
  - In der MultitrackView: **Spur-Effektkette…** für die ausgewählte Spur, **Projekt-Master-Effekte…** für den Mixbus sowie **Ausgewählten Clip in EditView bearbeiten…** (alternativ auch direkt bei den Spuren bzw. unter **Projekt → Master-Effektkette**).
- **Werkzeuge** – Audioanalyse, automatische Sampleerkennung, Samplebibliothek und
  Sample Factory. Unter **VST-Verwaltung** den rechten Browser über **VST3-Effektbrowser anzeigen** ein-/ausblenden (mit Fokus auf das Suchfeld) oder Effekte/Instrumente
  neu scannen. **Audio-Hardware** wählt Ein-/Ausgänge und Parameter; **MIDI-Eingänge
  aktualisieren** liest Keyboards neu ein; **Einstellungen** enthält Ordner, Scanpfade,
  Dateilisten-Filter sowie die optionale experimentelle Mehrspur-Blockwiedergabe samt Wiedergabepuffer. Unter
  **KI / MCP-Server** wird die Verbindung zu kompatiblen Clients eingerichtet.
- **Hilfe** – **Bedienübersicht** fasst Ansichten, Speichern, Transport und Kürzel
  zusammen; **Info zu WaveBench Pro** zeigt Versionsinformationen.

Wichtige Kürzel: **Strg+O** öffnet Audio oder ein Projekt passend zur aktiven Ansicht;
**Strg+S** und **Strg+Umschalt+S** speichern das aktive Dokument bzw. Projekt;
**Strg+E** exportiert Audio bzw. Projektmix; **F2/Umschalt+F2** springt zum nächsten/
vorherigen Marker; **Strg+R** startet/stoppt Aufnahme; Leertaste startet oder pausiert.
Weitere Auswahl- und Clipkürzel stehen unter [Tastatur und Kontextmenüs](#13--tastatur-und-kontextmenues).

![WaveBench Pro: Studioansicht mit Menüleiste, Projekt-/Dateispalte und Multitrack](images/studio-light-0.7.0.png)

Weitere Ansichten: [EditView](images/editview-light-0.7.0.png) ·
[dunkle Mehrspuransicht](images/studio-dark-0.7.0.png) ·
[Effektkette](images/effects-dark-0.7.0.png) ·
[Instrumentenspur und VSTi](images/vsti.png).
Die sieben Menüs sind zusätzlich als [Screenshot-Galerie](Menu-Screenshots.md) zu sehen.

Die Stereo-Pegelanzeige zeigt Peak/RMS und Übersteuerung; sie garantiert keine bestimmte
Lautheit.

Links bleiben die Kategorien für Projekte, Dateien, Effekte und Instrumente horizontal
angeordnet. Eine Datei ist eine Quelle; ein Mehrspurclip ist deren Platzierung.
**Edit View** bearbeitet ein Audiodokument, **Multitrack View** ein Projekt. Die
Kontextanzeige nennt Dokument bzw. Projekt/Spur/Clip. **Start**, **Ende** und **Dauer**
beschreiben eine Auswahl; Zahlenwerte im Dialog für präzise Auswahl eingeben.

## 03 — EditView

Ziel: einen Abschnitt entfernen und das Original behalten.

1. In **Edit View** über **Datei → Audiodatei öffnen...** oder Strg+O eine WAV öffnen.
2. Über die Wellenform ziehen oder **Bearbeiten → Auswahl präzise setzen...** verwenden.
   Start, Ende und Dauer kontrollieren.
3. **Ausschneiden**, **Kopieren**, **Einfügen** oder **Löschen** verwenden.
   **Rückgängig** nimmt Änderungen zurück, **Wiederholen** stellt sie wieder her.
4. **Datei → Audio speichern unter...** mit einem neuen Dateinamen wählen.

Ergebnis: eine getrennte bearbeitete WAV. **Audio speichern** kann die Quelldatei ersetzen.
Weitere Aktionen: **Stille einfügen...**, **Auswahl durch Stille ersetzen**, **Am Cursor
teilen**, **Auf Auswahl kürzen**, **Letzte Auswahl wiederherstellen**, **Alles auswählen**
und **Neu aus Auswahl**. Letzteres erzeugt ein weiteres Dokument; Teilen in EditView
erzeugt getrennte Dokumente.

**Ansicht** bietet horizontalen/vertikalen Zoom, **Auf Auswahl zoomen**, **Vorheriger
Zoom** und **Gesamte Datei**. Die unteren +/−/R-Gruppen vergrößern/verkleinern bzw.
setzen die beiden Achsen zurück. Unter **Marker** lassen sich Marker setzen, anspringen
und entfernen. **Spektrogramm** zeigt Zeit/Frequenz, kein Live-Eingangsspektrum.

## 04 — MultitrackView

Ziel: zwei WAV-Dateien direkt in ein benanntes Projekt einfügen.

1. **Datei → Neues Mehrspurprojekt** wählen, Namen eingeben, **Erstellen** bestätigen.
2. In **Multitrack View** **Audio einfügen…**, Strg+O oder Rechtsklick auf freie Fläche
   → **Audiodatei einfügen…** verwenden. Mehrere WAVs gemeinsam auswählen.
3. Auf freier Fläche entsteht je Datei eine Spur an der Einfügeposition. Auf einer
   Audiospur werden die ausgewählten Dateien auf dieser Spur hintereinander eingefügt.
4. Clips durch Ziehen verschieben; Alt schaltet das Beat-Raster zu. Projekt speichern.

Explorer-Dateien und Quellen aus der Dateiliste lassen sich auf Spur oder freie Fläche
ziehen; die Einfügemarkierung zeigt das Ziel. Instrumentenspuren sind keine normalen
Audioimport-Ziele. Abgebrochene Projekterstellung lässt die Sitzung unverändert.
Strg+O behandelt Audio nach aktiver Ansicht und `.wbproj` als Projekt; beides getrennt auswählen.

Spurköpfe bieten **Stumm**, **Solo**, **FX** und ×; der Pfeil klappt Lautstärke/Pan auf.
Mehrere Solo-Spuren sind möglich. Stumm und Solo schließen sich auf einer Spur aus.
Spur-/Flächenkontext: **Audiodatei einfügen…**, **VST-Instrument hinzufügen…**,
**Aufnahmespur vorbereiten**, **Leere Spur hinzufügen**, **Einfügen**.

Clipkontext: **Umbenennen…**, **Clipfarbe**, Kopieren/Ausschneiden,
**Clip entfernen (Originaldatei behalten)**, am Cursor trennen,
**Clipränder trimmen (nichtdestruktiv)…**, **Mit folgendem Clip überblenden…**,
Gain/Fades und Tempo. Trim erhält verdecktes Quellmaterial. Das Teilen gerenderten
Instrumenten-Audios teilt keine MIDI-Noten. Umschalt+Ziehen markiert einen Bearbeitungsbereich
auf einer Spur; Löschen hinterlässt eine Lücke. Ein Wiedergabeloop allein ist keine
Löschauswahl. Rückgängig/Wiederholen in Multitrack verwendet den Projektverlauf.

## 05 — VSTi und MIDI

Ziel: ein Instrument mit WAV-Begleitung aufnehmen. Voraussetzungen: kompatibles
installiertes VST3, spielbarer Klang, Ausgabegerät und MIDI-Eingang.

1. Instrumentenordner über **Effekte → VST3-Instrumente neu scannen** prüfen.
2. Im Begleitprojekt **VSTi hinzufügen…** oder im Spurkontext **VST-Instrument
   hinzufügen…** wählen, Instrument auswählen und **Hinzufügen** bestätigen.
3. Über den Instrumentenknopf der Spur oder Doppelklick auf den Instrumentenspurkopf
   öffnen. In der Pluginoberfläche einen spielbaren Klang laden.
4. MIDI-Eingang oben im Mehrspurfenster wählen und Noten ausprobieren. Im Instrumentendialog erneuert **↻ MIDI**
   die Geräteliste; **Alle Noten aus** beendet hängende Noten. Klang anwenden/Schließen.
5. Instrumentenspur am Spurkopf auswählen, Cursor setzen, ● drücken und zur WAV spielen.
   Mit ■ stoppen und den Abschluss abwarten.
6. Speichern, schließen, erneut öffnen; Audio, Instrumentenzuordnung, MIDI und
   unterstützten Klangzustand prüfen.

Liveaufnahme zeichnet Instrumentenaudio und MIDI-Ereignisse auf; die Wellenform wächst
während der Aufnahme. Der Clip behält die Startposition; nach VSTi-Aufnahmestopp steht
der Cursor auf null. Ein im Dialog gerendertes Muster ist ein getrennter Offlinevorgang.
Zustandsspeicherung hängt vom Plugin ab. Generische ProgramChange-Indizes beweisen
keinen Klangwechsel. HALion im öffentlichen Release hat erst später im Entwicklungscode
bearbeitete Grenzen. Physisches Keyboard und Klang müssen persönlich geprüft werden;
keine allgemeine Garantie für Knackserfreiheit oder Keyboard-Gesamtlatenz.

## 06 — Audioaufnahme

1. Tatsächlichen Eingang unter **Werkzeuge → Audio-Hardware…** wählen und Pegel prüfen.
2. In EditView Zieldokument/Cursor wählen; in Multitrack auf der gewünschten Audiospur
   **Aufnahmespur vorbereiten** verwenden.
3. ● oder **Aufnahme → Aufnahme starten/stoppen** betätigen; Übersteuerung vermeiden.
4. Stoppen, Abschluss abwarten und Audio/Projekt speichern.

Mehrspuraufnahme landet auf der vorbereiteten Spur an der ursprünglichen Cursorposition.
Monitoring und Overdub hängen von den Geräteeinstellungen ab: zuerst eine kurze Probe
machen. Pause, automatische Latenzkorrektur und Punch-Aufnahme nicht voraussetzen.
Bei Eingangs-/Plattenfehlern die Rettungs-WAV am angezeigten Pfad sichern.
Siehe [Audio-Hardware](AudioHardware.md).

## 07 — Effekte

**Effekte** in EditView bearbeiten die Auswahl bzw. ohne wirksame Auswahl das Dokument.
**Amplitude** bietet Verstärken/Normalisieren, Ein-/Ausblenden, Polarität, Rückwärts
und DC-Entfernung. **Filter** bietet Hochpass, Tiefpass und Equalizer. **Dynamik**
bietet Kompressor und Peak-Clipper. **Rauschminderung** ist im Release deaktiviert.

1. Gewünschtes Dokument/Bereich oder Spur auswählen.
2. Für eine Spur **FX** anklicken, Effekt wählen, **Hinzufügen**, einstellen, bestätigen.
3. Wiedergabe und kurzen Export vergleichen; Einzel-/Ketten-Bypass prüfen.

Spureffekte erhalten die Quelldateien. **VST3-Effekte neu scannen** aktualisiert den
Effektkatalog. Pluginoberfläche/Parameter hängen vom Plugin ab. **Master-Effekte
(Mehrspur)...** wirken auf die Mixdown-Summe. Aktive Master-VST-Inserts blockieren
die Wiedergabe: für Wiedergabe umgehen/entfernen und den Export kontrollieren.
Der Peak-Clipper ist kein vorausschauender Lautheitslimiter. Vor fremden Plugins
speichern; sie können hängen oder abstürzen.

## 08 — Tempo, Samples und Loops

1. Projekt-BPM eingeben und Enter drücken; damit steht das Raster.
2. Im Clip **Tempo anpassen (Tonhöhe erhalten)…** wählen und tatsächliche Quell-BPM
   bestätigen. Ein Dateiname ist nur ein Hinweis.
3. **Mit Projekttempo dehnen** für spätere BPM-Änderungen einschalten.
   **Originaltempo wiederherstellen** nimmt die Anpassung zurück.
4. Timing/Übergänge anhören und speichern. Extreme Dehnung kann Artefakte erzeugen.

Im Lineal ziehen erzeugt eine Wiedergabeauswahl; Ränder/Körper verändern Länge/Position;
Doppelklick ins Lineal löscht sie. Nur aktivierter Loop wiederholt. Ohne Loop endet
Mehrspurwiedergabe und setzt zurück; normaler manueller Stopp behält die Position.

**Analyse → Samples automatisch erkennen (1/2/4 Takte)...** öffnet die Loopanalyse.
BPM/Taktanzahl kontrollieren, Grenzen prüfen und exportieren. Dauer und Loopnaht
prüfen: Analyse unterstützt das samplegenaue Schneiden. **Datei → Sample Factory...**
erzeugt Chargen: Ziel, Instrument und BPM wählen, **Generieren**. WAV-Manifeste behalten.
Herstellerinterne Klangdatenbanken werden nicht automatisch erschlossen.
**Audioanalyse...** liefert technische Messwerte.

## 09 — Clipbearbeitung zwischen Ansichten

1. Audioclip doppelklicken oder dessen EditView-Kontextaktion wählen.
2. Projekt/Spur/Clip kontrollieren und die private Arbeitskopie bearbeiten.
3. **Übernehmen und zurück** ändert diese Platzierung; **Verwerfen und zurück**
   erhält das Projektaudio unverändert.
4. Wiederhergestellte Spur/Cursor/Ansicht prüfen. Projekt-Rückgängig nimmt die Übernahme zurück.

Quelldateien und andere Platzierungen bleiben geschützt. Vor Öffnen einer anderen
Datei oder Aufnahme die Sitzung abschließen. Instrumentenclips zeigen hier gerendertes
Audio; MIDI und Instrumenteneinstellungen bleiben an der Spur. Erneutes Rendern
verlangt eine Versions-/Verwerfen-Entscheidung statt stillen Verlusts von Audioschnitt.
Konflikte und Speicherfehler zuerst lösen.

## 10 — Projektverwaltung, Assets und Wiederherstellung

Unter Datei **Projekt speichern**, **Projekt speichern unter...**, **Projekt öffnen...**
und **Projekt portabel speichern...** verwenden. `.wbproj` enthält Spuren/Clips und
Medienreferenzen. Normales Speichern kann unveränderte WAVs referenzieren;
bearbeitete/aufgenommene Medien werden Assets. Portables Speichern kopiert sämtliche
Medien in den benachbarten `.assets`-Ordner: beides gemeinsam bewegen und die Kopie
aus einem anderen Verzeichnis prüfen.

Fehlende/veränderte Medien lösen die Wiederzuordnung mit Längen-/Hashprüfung aus.
Abbrechen erhält das aktuelle Projekt; erfolgreiche Zuordnung speichern.
**Projekt wiederherstellen...** öffnet unerledigte Rettungsgenerationen als geändert:
ausdrücklich speichern. Rettung ersetzt keine bewusst gespeicherte Projektfassung.
Crash-Rettung einer offenen Clipkopie benötigt noch praktische Abnahme. Geschrieben
wird Format v5, lesbar sind v2/v3/v4; vor älteren Programmversionen Sicherung behalten.

Clip entfernen betrifft eine Platzierung. Quelle im Organizer entfernen kann nach
Bestätigung deren Projektplatzierungen entfernen. Beides löscht nicht das physische
Original. Speichern/Verwerfen/Abbrechen schützt Änderungen; Speicherfehler vor Schließen lösen.

## 11 — Export

1. In EditView **Datei → Exportieren...** wählen.
2. **Gesamte Datei** oder **Nur Auswahl**, Ziel sowie **16 Bit PCM**, **24 Bit PCM**
   oder **32 Bit Float** als WAV-Qualität wählen.
3. **Exportieren** bestätigen; Ergebnis öffnen und Dauer/Pegel/Grenzen prüfen.

Export erzeugt eine Kopie mit Rate/Kanälen des Dokuments. Beliebiges Resampling und
Kanalwandlung bietet dieser Dialog nicht. **Mixdown als WAV** exportiert das Projekt
direkt: Ziel wählen, abwarten oder **Abbrechen**. Die normale Mixdown-Aktion erstellt
stattdessen ein Audiodokument zum anschließenden Export. Öffentlich ist WAV verfügbar;
RF64 und unbegrenzte RIFF-Größen sind nicht unterstützt. Vor Überschreiben Originale sichern.

## 12 — Optionale KI-Anbindung

WaveBench funktioniert ohne KI. **Werkzeuge → KI / MCP-Server** richtet Clients ein;
Details unter [KI-Anbindung](MCP-Anbindung.md). `WaveBench.Mcp.exe` und
`WaveBenchPro.exe --mcp --headless` bieten Hintergrundbetrieb über stdio; ein sichtbarer
Editor kann sein Projekt bereitstellen.

Am Paket geprüfte Folge: Projekt erstellen → Spuren hinzufügen → WAV einsetzen →
portabel speichern → wieder öffnen → Zusammenfassung lesen. Instrumentensuche/Rendern
und technische Analyse garantieren keine musikalische Qualität. Stilregeln laden,
Fähigkeiten prüfen und getrennte Testprojekte verwenden. Keine wertvollen Projekte
überschreiben oder private Samples automatisch veröffentlichen lassen.
Die [Samplebibliothek](SampleLibrary.md) ist eine spätere Entwicklungsfunktion außerhalb
der öffentlichen 0.6.2; ihre separate Anleitung gilt für den Test-Build.

## 13 — Tastatur und Kontextmenüs

Diese Belegungen gelten außerhalb von Textfeldern. Praktische Tastaturabnahme und
Konflikte stehen getrennt in der Matrix.

| Tasten | Geltungsbereich / Aktion |
|---|---|
| Strg+N | Neue Audiodatei |
| Strg+O | Audio je Ansicht öffnen/importieren; Projekt nach Dateityp öffnen |
| Strg+W | Aktuelles Dokument schließen |
| Strg+S / Strg+Umschalt+S | Speichern / Speichern unter: Projekt in Multitrack, Audio in EditView |
| Strg+E | Aktuelles Audiodokument exportieren |
| Strg+R | Aufnahme starten/stoppen |
| Strg+M | Stereo-Pegelanzeige umschalten |
| Leertaste / Tab | Transport der aktiven Ansicht |
| F2 / Umschalt+F2 | Nächster / vorheriger Marker im Audiodokument |
| Entf | Auswahl bzw. gewählter Mehrspurclip/-bereich löschen |
| Strg+Z / Strg+Y / Strg+Umschalt+Z | Kontextbezogen Rückgängig / Wiederholen |
| Strg+A | Alles in EditView auswählen |
| Links / Rechts | EditView-Cursor ±1 Sample; Strg: 100; Umschalt: Auswahl erweitern |
| Pos1 / Ende | Anfang/Ende in EditView |
| Alt+Ziehen | Beat-Raster beim Mehrspurclip |

Ausschneiden/Kopieren/Einfügen über Menüs nutzen; nicht jede Tastenbelegung gilt in
beiden Ansichten. Strg+Umschalt+N ist für Neu aus Auswahl vorgesehen, passt im Release
aber auch auf den Strg+N-Handler; bis zur Konfliktabnahme **Datei → Neu aus Auswahl** nutzen.
Wellenformkontext: Öffnen/Neu, Neu aus Auswahl, Teilen/Kürzen, Auswahl/Zoom wiederherstellen,
Marker, Kopieren/Ausschneiden/Löschen und durch Stille ersetzen. Spur-/Clipaktionen
stehen in Kapitel 04. Instrumentenspuraktionen öffnen das Instrument statt einer
Audiokopie. Gesperrte Aktionen benötigen gültige Ziele/Bereiche.

## 14 — Problemlösung

| Symptom | Vorgehen |
|---|---|
| Kein Ton | Ausgang, Systemlautstärke, Stumm/Solo, Clipinhalt und Master-VST-Bypass prüfen. |
| MIDI ohne Klang | Eingang, spielbaren Klang und Kanal prüfen; Alle Noten aus, erneut versuchen. HALion benötigt eventuell spätere Korrekturen. |
| Plugin fehlt | VST3-Ordner neu scannen; Architektur, Installation/Lizenz prüfen; Projekt/Audio sichern. |
| Knackser/Verzögerung | Kurzes einfaches Projekt testen, Rate/Puffer prüfen; mehr Puffer versuchen und Gerät/Treiber/Plugin notieren. |
| Medien fehlen | Passende Dateien zuordnen oder vollständigen portablen Assets-Ordner wiederherstellen. |
| Aufnahme-/Plattenfehler | Angezeigte Rettungs-WAV sichern, Platz schaffen und gerettetes Audio prüfen. |
| Vorbereitete Wiedergabe langsam | Experimenteller Modus erstellt private Renderdateien: warten/abbrechen. Puffer: 4/8/16 Blöcke. Experiment ausschalten nutzt den anderen Wiedergabepfad. |

Fehler mit Version/EXE-Hash, Windows, Gerät/Treiber, Rate/Puffer, Ansicht, Schritten
und Soll/Ist melden. Synthetisches Beispiel bevorzugen und private Pfade/Aufnahmen/
Plugin-Schlüssel entfernen. [Issues](https://github.com/radioman82/WaveBenchPro/issues).


### EditView: mehrere Effekte als Kette anwenden

Ziehe einen Effekt aus dem VST-Browser auf die EditView oder öffne **Effekte hinzufügen…**. Der Effekt wird zunächst vorgemerkt. Im Rack links weitere Effekte auswählen und mit **→** in die rechte Kette übernehmen. Dort kannst du die Reihenfolge ändern, Slots deaktivieren, bearbeiten oder einzeln aus dem Entwurf entfernen. **Anhören** spielt eine temporär gerenderte Vorschau ab.

**Übernehmen** rendert die gesamte aktive Kette auf die markierte Auswahl; ohne Auswahl wird die ganze Datei verarbeitet. Alle Effekte bilden zusammen genau einen Audio-Undo-Schritt. Nach dem Rendern kannst du den Effektklang mit **Rückgängig** entfernen. Die Statuszeile zeigt vorgemerkte und gerenderte Kettennamen. Diese Namen werden als Sitzungshinweis geführt und nicht in die WAV-Datei geschrieben.


### beta.12: VST live anhoeren und Effekt-Slots behalten

Im VST-Editor einer Effektkette startet **Live** jetzt eine Schleife des aktuellen EditView-Bereichs durch das gerade geöffnete Plugin. So hörst du Parameter direkt beim Einstellen. Mit **Live** erneut oder durch Schließen des Pluginfensters stoppst du die Vorschau.

Nach **Übernehmen** bleiben die Effekt-Slots beim erneuten Öffnen sichtbar. Bereits gerenderte Effekte werden nicht noch einmal auf das Audio angewendet; neu angehängte Effekte werden als eigener Undo-Schritt ergänzt. Zum Ändern oder Entfernen eines schon gerenderten Effekts zuerst **Rückgängig** ausführen, die gespeicherte Kette anpassen und erneut übernehmen. Undo/Redo befinden sich nun weiter rechts neben der Pegelanzeige; **↩ / ↪** sind von der Loop-Taste **↻** unterscheidbar.
\n\n### beta.13: Toolbar und Dateien\n\n**Undo** und **Redo** stehen in der oberen Zeile unmittelbar rechts neben Loop, mit kleinem Abstand. Ihre Beschriftung unterscheidet sie vom Loop-Kreissymbol. Der Button im Effektstatus heißt **Effektkette bearbeiten**. Unten in der Dateispalte stehen **+**, **−** und der farblich hervorgehobene Pfeil zum Übernehmen der Auswahl in die Mehrspuransicht.\n\nÜber **+ Spur** erstellst du eine leere Audio- oder Instrumentenspur. Audiosamples lädst du über **+ Datei**; im Mehrspurmodus wird jede ausgewählte Datei über den Projektimport als eigene Audiospur eingefügt.\n