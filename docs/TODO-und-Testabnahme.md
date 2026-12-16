# WaveBench Pro – vollständige To-do- und Testabnahme-Liste

Stand: **11.12.2026**. Die Änderungen sind in [Version 0.7.0](Release-0.7.0.md) enthalten; die nachstehenden lokalen Statusangaben beziehen sich auf die jeweiligen historischen Teststände. 592 Editor- und 21 MCP-Tests bestanden. Reale Audio-/DPI-Abnahme bleibt offen. Aktueller lokaler Acht-Punkte-Auftrag siehe Abschnitt vor der Restmatrix und [Prüfbericht](Acht-Bedienungswuensche-Testbuild-2026-12-11.md); ältere Messwerte/Hashes unten sind historische Stände. Neue Betreiberbefunde: Dateiliste U09, mehrere VSTi-Abstürze einschließlich DX7 V unter U10. Die Ausgangsstände vom 06./07.12. bleiben unten als historische Nachweise erhalten.

## Nachtrag 16.12.2026 — Datei-Plus legt immer eine Spur an

**Befund:** Beim zweiten Klick auf **+** unter **Dateien** wurde eine WAV in die
aktuell markierte Spur importiert, statt eine weitere Spur zu erstellen.
**Ursache:** Der Sidebar-Import übergab die ausgewählte Audiospur als gezieltes
Importziel. Die Projekt-Importtransaktion legte deshalb korrekt einen Clip in dieser
Spur an.

**Korrektur:** Datei-Plus übergibt kein Trackziel mehr. Im Mehrspurmodus wird jede
ausgewählte Audiodatei als Clip in einer eigenen neuen Spur an der Cursorposition
angelegt. Spurbezogene Importaktionen behalten ihr gezieltes Einfügeverhalten.

**Lokaler Nachweis:** Editor-Testlauf 599/599 bestanden; MCP-Testlauf 21/21 bestanden.
GUI- und Audiohardware-Abnahme nicht durchgeführt. Der Testbuild ist lokal und nicht
als öffentliches Release freigegeben. Die README-Bilder zeigen die vorhandene helle
und dunkle Studioansicht sowie EditView und Effektkette.

Diese Liste führt die bekannten Restarbeiten aus dem Audio-/Sprachauftrag A01–A19,
den verbindlichen Tests T01–T04 und TS01–TS03, dem Anforderungskatalog sowie den
älteren Audit-Nachträgen zusammen. Sie ist eine Arbeits- und Abnahmeliste, keine
Behauptung vollständiger Audacity-Parität. Ungeprüfte Funktionen gelten nicht als
fehlend; vor einer Umsetzung ist der tatsächliche Produktionspfad zu prüfen.

## P0-01-Nachtrag · 07.12.2026

[Ergebnisbericht mit I01–I08-Matrix](P001-Ergebnis.md). 446 Editor- und 17 MCP-Tests bestehen; tatsächliche Bedienprüfungen liefen an der veröffentlichten internen Test-EXE. Das ist noch keine vollständige P0-01-Abnahme.

- U01: Menügestaltung umgesetzt; aktuelle Skalierung visuell geprüft, 125/150/200 % noch offen.
- U02: Kontextanzeigen in beiden Ansichten umgesetzt, isolierter Workflow sichtbar bedient.
- U03: Gemeinsame Quellen öffnen als unabhängige EditView-Kopie; Schutz automatisch geprüft.
- U04: Explizite neue Instrumentenspurversion oder Verwerfen alter Audiobearbeitung, Regressionstest bestanden; reale Plugin-/Hörabnahme noch offen.
- U05: Fehlende Plugin-Identität, Preset und MIDI im wiederholten Roundtrip automatisch geprüft.
- U07: MCP startet standardmäßig ohne Fenster; Prozess-/EOF-Prüfung siehe Bericht. Autostartursachen aus alten Aufträgen dadurch nicht pauschal erledigt.
- Neues Format 5 speichert nichtdestruktive Quellfenster; Trim und Stretch sind getrennte Befehle.
- Rest P001-E1: **implementiert** — `ProjectWorkspace.ExecuteProject` koordiniert atomare Mutationen (`AddTrack`, `SetTrackEffects`, `SetMasterEffects`, `SetBpm`, `SetTrackProps`, `ReorderTracks`) mit einheitlicher History, Dirty-Flag und Undo/Redo. Ältere MCP-Projekt-/Spur-/Effekt-Tools in `McpServer.cs` wurden noch nicht auf diese Pipeline umgelegt, um `PrepareSharedEditAsync`/`RefreshSharedEdit` nicht zu destabilisieren; das ist Folgearbeit.
- Rest P001-G1: eigene WPF-Dialoge mit Eingaben praktisch abnehmen; Computer-Use-Eingabefokus dort nicht zuverlässig steuerbar. Keine erfolgreiche Bedienung vortäuschen.
- Rest P001-G2: vollständige I04-Sprachpausen-/Snap-Bedienmatrix sowie I05 mit echtem Plugin erneut rendern und hören.
- Rest P001-DPI: I07 bei tatsächlichen 125/150/200 % abnehmen.
- Rest P001-R1: Standalone nach tatsächlichem Prozessabbruch über GUI wiederhergestellt (0,974 s), bestanden; offene Clipkopie nach Prozessabbruch noch praktisch abnehmen. Portable Generationen und Konflikte automatisch geprüft.
- Keine 60-Minuten-Läufe, keine öffentliche Freigabe und kein Merge allein durch P0-01. Alle folgenden A-/T-/TS-/Hardware-Aufgaben bleiben erhalten.

## 1. Verbindlicher Ausgangsstand

- Produktcode: Commit `ef084d1b8e7c7350e2fc3e8f3bfcb0bad8335981`, Tree
  `aef599441fbfde9e475f7955d20f17fd02a3e6c5`, Branch `codex/clip-workflow-2026-12-06`.
- **437 Editor-Tests bestanden.** Zusätzlich lief der Instrument-Splittest mit
  dem realen `Acceptance_01_Pure_VSTi.wbproj`: drei Spuren geteilt, Klangvergleich
  innerhalb 1e-6 pro Float-Sample, Undo/Redo, Speichern/Öffnen und Erhalt von
  Instrument-/Preset-/MIDI-Daten. Das Originalprojekt wurde nicht überschrieben.
- **17 MCP-Tests zuletzt bei `94cb84c` bestanden**; nicht als neuer Lauf für
  `ef084d1` ausgeben. Die späteren Änderungen betrafen vor allem GUI/Clipfunktionen.
- Aktuelle interne Test-EXE:
  `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe`.
  SHA-256: `81823556c2fc1aae6d63c5aacfe9a14e042d81b5ec2200404207f9eb3336cf23`.
  Publish und Zielkopie stimmen überein. Vollprofil: `BetaProfile=false`;
  `PublishReadyToRun=false`. Kein öffentlich freigegebenes Release.
- Quellcode wurde auf den Entwicklungszweig gepusht; Commit, Tree und geänderte
  Blobs wurden in einem unabhängigen HTTPS-Checkout abgeglichen. Dieser Nachweis
  betrifft den Produktcode oben, nicht automatisch spätere Dokumentationscommits.
- **Nutzer bestätigt:** Trennen im Instrumentenprojekt funktioniert. Cursor,
  Ton und Pegelanzeige sowie unmittelbare BPM-Übernahme mit Enter wurden zuvor
  für seine Konfiguration bestätigt. Das ersetzt keine vollständige Testmatrix.

Statusbegriffe: **offen** = auszuführen; **teilweise** = Teilfunktion/Nachweis
vorhanden; **Bestand prüfen** = nicht vorschnell neu implementieren;
**historisch bestanden** = belegter älterer Stand, keine aktuelle Gesamtfreigabe;
**zurückgestellt** = nicht automatisch beginnen.

## 2. Neue und unmittelbar wichtige Bedienungs-/Sicherheitsaufgaben

| ID | Priorität | To-do und konkretes Abnahmekriterium |
|---|---|---|
| U01 | P0 Bedienbarkeit | **Aktive und deaktivierte Menüeinträge deutlich unterscheiden.** Aktive Schrift kräftig/hell, deaktivierte Schrift klar zurückgenommen, eventuell kontrastreicher Menühintergrund; Hover und Auswahl eindeutig. Nicht nur Farbe als Hinweis verwenden. Gründe für Sperren im Tooltip. Auf dunklem Theme und bei Skalierung prüfen. Nutzer hielt den funktionierenden Trennbefehl für ausgegraut. **Gestaltung umgesetzt; Mehr-DPI-Abnahme offen.** |
| U02 | P0 | **Bearbeitungskontext jederzeit sichtbar:** Projektname, Spur, Clip und Modus „eigenständige Datei“ oder „isolierte Clipkopie“. Kein überraschender Ansichtswechsel. Die Empfehlung einer gemeinsamen Arbeitsfläche ist eine Architekturentscheidung, noch kein beauftragter Komplettumbau. Bis dahin beide Ansichten klar kennzeichnen. |
| U03 | P0 Datensicherheit | **Direkte Bearbeitung gemeinsam genutzter Quelldokumente absichern.** Die isolierte Doppelklick-Sitzung schützt nur den ausgewählten Clip. Direktes Editieren eines referenzierten Quelldokuments kann weiterhin mehrere Platzierungen betreffen. Standardmäßig unabhängige Kopie oder ausdrücklich bestätigte Bearbeitung aller Referenzen; Wirkung vor dem Editieren anzeigen. |
| U04 | P0 | **VSTi nach Audioschnitt neu rendern:** definieren und prüfen, ob Anordnung/Schnitte erhalten werden oder eine ausdrücklich gewählte neue Spurversion entsteht. `ReplaceClipsSource` setzt aktuell dieselbe neue Quelle auf mehrere Platzierungen; nach Teilung können dadurch neue Überlappungen/Längen entstehen. Mit geteilten und verschobenen Clips gezielt reproduzieren; kein stilles Überschreiben der Audiobearbeitung. |
| U05 | P0 | **Fehlendes Instrument beim Öffnen und erneuten Speichern:** Plugin-Identität neben Preset/MIDI auch ohne lokal verfügbares Plugin erhalten. Codebefund: `RestoreTrackInstrument` lässt `Instrument` bei fehlendem Katalogtreffer leer; beim Speichern kann die Zuordnung entfallen. Eigenen Roundtrip-Test ohne Plugin ergänzen; vorhandenes Audio muss abspielbar bleiben. |
| U06 | P1 | Kontextmenüs und obere Befehle konsistent: Clip, Spur, Zeitbereich und Loop unterscheiden; Löschen im Organizer gegenüber Löschen einer Platzierung verständlich machen. Instrument-Audioteilung als solche beschriften; sie ist keine MIDI-Notenteilung. |
| U07 | P1 | Hintergrund-MCP darf den Testeditor nicht unerwartet starten oder die EXE sperren. Wiederholt verbliebene `--mcp`-Prozesse und Autostartquelle prüfen; expliziten Start/Stopp und saubere Prozessfreigabe nachweisen. |
| U08 | P1 | Schließen, Datei-/Projektwechsel und lesbare Dateinamen aus dem älteren Auftrag 12 erneut abnehmen. Aktuelle Save/Discard/Cancel- und DisplayName-Pfade bestehen; alte Hash-Namen/Mehrfachabfragen nicht pauschal als behoben bewerten. |
| U09 | P1 Bedienbarkeit · **offen, Änderung beauftragt am 10.12.2026** | **Dateiliste im Mehrspurmodus nach Projektzugehörigkeit verständlich gliedern.** Betreiberbefund: Ein Mehrspurprojekt mit VSTi und Sample ist geladen; zusätzlich erscheint ein weiteres, nur in EditView geöffnetes Sample in der linken Dateiliste. Ohne Kennzeichnung wirkt es wie ein Bestandteil des Projekts und verwirrt. Im Mehrspurmodus Projektmedien im Vordergrund anzeigen; unabhängige EditView-Dateien unter einem standardmäßig eingeklappten Bereich **„Weitere geöffnete Dateien“** mit eindeutigem Hinweis **„nicht im Projekt“** führen. Dateien geöffnet und zum ausdrücklichen Hineinziehen verfügbar halten; keine automatische Projektübernahme, kein Schließen oder Löschen. Horizontale Seitenleistenkategorien erhalten, keine neue Registerkarte. Abnahme: Mit Projektmedien plus unabhängiger EditView-Datei sowie nach Ansichts-/Projektwechsel prüfen; Zuordnung muss vor dem Import erkennbar sein und nach Import/Undo korrekt aktualisieren. Umsetzung erst nach den laufenden Betreibertests; aktuell ausschließlich vorgemerkt. |

### U10 — Mehrere VSTi-Fenster verursachen App-Absturz · P0 · in Prüfung

[Diagnose mit Windows-Nachweisen und Quellvergleich](VSTi-Fensterabstuerze-Diagnose-2026-12-10.md).

Betreiber meldet am 10.12.2026: Die App stürzt beim Aufruf des VST-Instruments
**SEM V2** (Betreiberschreibweise „SEMv2“) ab. Der Betreiber entfernt den Eintrag
vorläufig selbst, um weiterzutesten. Das ist eine vorläufige Umgehung, keine Fehlerbehebung.

Weiterer Betreiberbefund am selben Tag: **Synclavier V** verursacht beim Aufruf
ebenfalls einen App-Absturz („gleicher Fehler“). Beide Instrumente getrennt
reproduzieren; eine gemeinsame Ursache ist bislang nicht nachgewiesen. Eine Entfernung
von Synclavier V durch den Betreiber wurde nicht bestätigt.

Weiterer Betreiberbefund am selben Tag: **OP-Xa V** (Betreiberschreibweise „op-xaV“)
verursacht beim Aufruf ebenfalls denselben gemeldeten App-Absturz. Als drittes
betroffenes Instrument getrennt prüfen; eine gemeinsame Ursache ist nicht bestätigt.
Eine Entfernung von OP-Xa V durch den Betreiber wurde nicht bestätigt.

Weiterer Betreiberbefund am selben Tag: **MiniBrute V** (Betreiberschreibweise
„minibruteV“) verursacht beim Aufruf ebenfalls denselben gemeldeten App-Absturz.
Als viertes betroffenes Instrument getrennt prüfen; eine gemeinsame Ursache ist
nicht bestätigt. Eine Entfernung von MiniBrute V durch den Betreiber wurde nicht bestätigt.

Weitere Betreiberbefunde am 10.12.2026: **Matrix-12 V2** (gemeldet als „MatrixV12 V2“),
**DX7 V** und **Buchla Easel V** (gemeldet als „Buchla esel“) sind ebenfalls betroffen.
Gemeinsamer präzisierter Ablauf: Im Mehrspurprojekt wird **„VSTi“** gedrückt;
das eigentliche Pluginfenster öffnet sich nicht und die App beendet sich ohne
Fehlermeldung. Mehrere dieser Instrumente funktionierten laut Betreiber am Vortag.
Damit besteht ein ausdrücklicher **Regressionsverdacht im gemeinsamen Host-/Fensterpfad**;
die Plugins nicht einzeln als generell inkompatibel einstufen.

Prüfauftrag ab diesem Nachtrag: Crash-/Windows-Protokolle, verwendete EXE und
Codeänderungen seit dem funktionierenden Stand untersuchen. Erste Windows-Nachweise:
Application Error 1000 und .NET Runtime 1026 am 10.12., `0xc0000005`, mehrfach gleicher
Offset `0x218d94`; betroffene EXE unter `Samplebibliothek-Test-20261210`.
Die verwaltete Aufrufkette führt über `OpenOrEditTrackInstrument` / `ShowDialog` /
`DispatchMessage`. Das belegt einen nativen Absturz beim Fensteraufruf, noch keine
gesicherte Plugin- oder Host-Ursache und keine Zuordnung jedes Ereignisses zu einem
einzelnen Plugin.

Exakter Build/EXE-Hash, Plugin-Version, Aufrufweg und Crashursache sind noch nicht
bestätigt. Später gezielt reproduzieren und Crashlog/gegebenenfalls Dump auswerten;
Pluginladen, Öffnen der Instrumentenoberfläche und Zustandswiederherstellung getrennt
prüfen. Abnahme: Alle sieben gemeldeten Instrumente lassen sich im jeweils betroffenen Ablauf öffnen oder melden einen
kontrollierten Fehler, ohne den Editor und ungesicherte Projektarbeit zu verlieren.
Die frühere Beschränkung auf Dokumentation wird durch den neuen Prüfauftrag um
Diagnose erweitert. Keine Desktop-/Fokusübernahme, keine automatische Entfernung/
Deinstallation und keine Unterbrechung laufender Projekte oder MCP-Verbindungen.
Noch keine Fehlerbehebung oder Freigabe behauptet.

### U11 — Laufende GUI kann externe Bibliothekseinstellungen zurückschreiben · P1 · offen

Am 10.12.2026 bei der beauftragten Eurodance-Sampleproduktion beobachtet:
Die gespeicherte Bibliothek war ausgeschaltet, der Syncpfad enthielt umschließende
Anführungszeichen. Nach gesicherter Korrektur/Aktivierung funktionierten MCP-Speichern,
Suche und Wiederfinden des neuen Kits nach Prozessneustart. Während die bereits
vorher gestartete GUI weiterverwendet wurde, stand `Enabled` später wieder auf false.
Codebefund: Die GUI hält eine eigene AppSettings-Instanz; `Save()` schreibt jeweils
das gesamte Objekt. Ein veralteter GUI-Snapshot kann damit zwischenzeitlich von
einem anderen Prozess gespeicherte Werte überschreiben. Der genaue auslösende
GUI-Speichervorgang wurde nicht mitgeschnitten.

Änderungsbedarf: GUI/MCP-Konfiguration vor Verlust konkurrierender Änderungen schützen,
externe Änderungen gezielt einlesen bzw. Änderungen feldweise zusammenführen.
Ordnerpfade beim Speichern validieren und umschließende Anführungszeichen behandeln.
Abnahme mit gleichzeitig laufender GUI und MCP: Bibliothek aktivieren/ändern,
anschließend Dateiimport und sonstige Settings-Speicherwege; Aktivierung und Pfad
müssen konsistent bleiben. Keine bloße wiederholte Aktivierung aus der Ferne als Lösung.
Vorläufig im laufenden Editor **Optionen → Samplebibliothek... → Samplebibliothek
verwenden** aktivieren und den Drivepfad ohne Anführungszeichen speichern.
Die erzeugten Samples/Kitdateien bleiben auch bei ausgeschaltetem Schalter vorhanden.

### U12 — Arturia-Werkspresets über MCP nicht direkt ladbar · P1 · offen

Am 10.12.2026 bei der angeforderten Synth-Drumproduktion geprüft: Pigments, Mini V4
und KORG MS-20 V besitzen lokal benannte Drum-/Percussion-Werkspresets. Ihre
VST3-ProgramLists liefern jedoch nur generische ProgramChange-Namen, keine verlässliche
Zuordnung zum Herstellerbrowser. Der vorhandene MCP-Parameter `preset_path` verwendet
den Standard-`.vstpreset`-Lader. Ein isolierter Ladeversuch mit Pigments „Titan Kick
Drum“ wurde kontrolliert abgewiesen: `Not a .vstpreset file (missing 'VST3' header)`.
Die Arturia-Werksdatei ist kein Standard-VST3-Preset. Keine Herstellerdatenbank verändert
und keine erfolgreiche Nutzung dieses Werkspresets behaupten.

Gezielter Folgeauftrag: unterstützten Zugriff auf Herstellerpresets bzw. Export/
Wiederverwendung eines tatsächlich geladenen Pluginzustands prüfen; sichere,
reproduzierbare Presetwahl für GUI und MCP nachweisen. Keine proprietären Datenbanken
umschreiben und keine erfundenen ProgramChange-Zuordnungen. Als funktionierender
Alternativweg wurden zwölf eigene Mini-V4-Drumpatches über tatsächlich exponierte
VST3-Parameter gerendert; sie sind ausdrücklich keine importierten Werkspresets.

### U13 — EditView: sichtbare Kopien beim Öffnen von Projekt-WAVs vermeiden · VERIFIED_LOCAL, Betreiberabnahme offen

Betreiberbefund vom 10.12.2026: Beim Anhören einzelner WAVs aus dem Mehrspurprojekt
erscheinen in EditView zusätzliche Kopien. Das ist unübersichtlich und unpraktisch.
Codeprüfung: `EditView_Click` ruft `ActivateStandaloneAsync` auf. Wird das Dokument
bereits als Clipquelle im aktiven Projekt verwendet, entsteht sofort eine unabhängige
Arbeitskopie über `AudioWorkingCopy.CreateAsync`, mit zusätzlichem sichtbarem Namen
„(Kopie)“. Eine wirklich unabhängige, nicht im Projekt referenzierte WAV wird nach
diesem Codepfad dagegen ohne solche Schutzkopie geöffnet. Bereits bekannte Kopien
werden unter bestimmten Bedingungen wiederverwendet; der Betreiberbefund „immer“
ist noch mit dem genauen Klickablauf praktisch nachzustellen.

Änderungsziel: Beim reinen Öffnen, Ansichtswechsel und Abspielen keine zusätzlichen
sichtbaren Dokumente/Kopien erzeugen. Schutz der Projektquelle weiterhin sicherstellen;
eine benötigte private Arbeitskopie erst beim tatsächlichen Bearbeiten intern
bereitstellen, ohne die Dateiliste mit Dubletten zu füllen. Bestehende Clipbearbeitung
mit Übernehmen/Verwerfen erhalten, gemeinsamen Quellen-/Projektbezug klar anzeigen
und mit U09 abstimmen. Unabhängige WAVs weiterhin direkt bearbeiten können.
Abnahme: dieselbe WAV wiederholt öffnen/anhören und Ansichten wechseln, ohne neue
Listeneinträge; bei anschließender Bearbeitung Originaldatei/andere Clips geschützt,
Übernahme/Verwerfen sowie Undo/Redo nachvollziehbar. Noch nicht umgesetzt.

### U14 — Zweiter Stopp setzt den Cursor an den Anfang · P1 · offen

Betreiberanforderung vom 10.12.2026: Zweimal Stopp soll zum Anfang zurückführen.
Codeprüfung bestätigt die Lücke in `Stop_Click`: Der erste Stopp hält die Wiedergabe
an der aktuellen Position an; bei bereits gestoppter Wiedergabe wird weder der
EditView-Cursor noch die Mehrspurposition auf null zurückgesetzt.

Gewünschte einheitliche Bedienung in EditView und MultitrackView: Während Wiedergabe
erster Stopp = anhalten und Position behalten; erneuter Stopp im Stillstand = Anfang
der Datei bzw. des Projekts (Zeit 0). Kein zeitkritischer Doppelklick erforderlich.
Audio-/Zeitauswahl und Loop nicht unbeabsichtigt löschen, keine neue Wiedergabe starten,
keine reine Transportbewegung als Projektänderung markieren. Aufnahme und asynchrone
Finalisierung gesondert absichern. Abnahme während Wiedergabe, nach natürlichem Ende,
im bereits gestoppten Zustand und mit aktiver Auswahl/Loop in beiden Ansichten.
Noch nicht umgesetzt; laufende Test-EXE unverändert.

### U15 — Globale S-/M-Schalter oben in MultitrackView · P1 · offen

Betreiberanforderung vom 10.12.2026: Zwei kompakte Schalter **S** und **M** oben in
der bestehenden Mehrspur-Symbolleiste, für sämtliche Spuren des aktiven Projekts.
**S: Alle Spuren Solo ein/aus. M: Alle Spuren stumm ein/aus.** Beim gemischten Zustand
schaltet ein Klick alle betreffenden Zustände ein; sind bereits alle eingeschaltet,
schaltet der nächste Klick sie aus. Tooltips müssen den globalen Geltungsbereich
klar nennen. Den Zustand vollständig/gemischt sichtbar machen; ohne Spuren deaktivieren.

Bestehende gegenseitige Solo-/Stumm-Regel der einzelnen Spuren konsistent anwenden.
Eine Sammelaktion als gemeinsame Projektänderung mit einem Undo-/Redo-Schritt führen;
Spurköpfe und Wiedergabezustand sofort entsprechend aktualisieren. Horizontale
Seitenleistenkategorien und bestehende Oberfläche erhalten; keine zusätzliche Ansicht.
Abnahme mit mehreren Audio-/Instrumentenspuren, gemischten Solo-/Stummzuständen,
laufender Wiedergabe, Undo/Redo und Speichern/Wiederöffnen. Noch nicht umgesetzt.

### U16 — Linke Projekt-/Dateiverwaltung insgesamt vereinfachen · P1 · teilweise umgesetzt, Acht-Punkte-Auftrag vom 11.12. unten

Betreiberbefund vom 10.12.2026: Der runde Pfeil **„Projektliste aus Ordnern
aktualisieren“** füllt die Liste mit unerwarteten Projekten. Die Kombination aus
linken Kategorien, EditView/MultitrackView und gleichzeitig sichtbaren Befehlen
**Neu / Entfernen / Öffnen** ist insbesondere bei vielen Mehrspurdateien weiterhin
zu komplex. Als zusammenhängende Bedienungsaufgabe bearbeiten; U09 (Projektmedien
gegenüber unabhängigen Dateien) und U13 (sichtbare Kopien) darin einordnen, nicht
weitere parallele Bedienwege hinzufügen.

Geprüfter Istzustand:

- Der Pfeil setzt `projectsListScanned=true`. `RefreshProjectsList` ergänzt die
  Sitzungsprojekte und das aktive Projekt um `.wbproj`-Dateien aus mehreren Ordnern:
  konfigurierter Projektordner, Ordner des aktuellen Projekts, `Projekte` neben der
  EXE, `Projekte` im Arbeitsordner sowie `Dokumente\WaveBench Pro`. Keine rekursive
  Vollplattensuche, aber auch keine Beschränkung auf bewusst geöffnete Projekte.
- Diese Suche bleibt danach bei weiteren Listenaktualisierungen der Sitzung aktiv.
  Der Pfeil selbst öffnet die gefundenen Projekte nicht; ein einfacher Klick auf
  einen anderen Projekteintrag öffnet ihn jedoch bereits und wechselt die Ansicht.
- „Öffnen“ in Projekte öffnet einen Dateidialog, obwohl Listenanklicken ebenfalls
  bereits öffnet. „Neu“ erzeugt ein Mehrspurprojekt. „Entfernen“ kann das aktive
  Projekt schließen und blendet den Eintrag aus der Liste aus; die Datei bleibt.
- „Entfernen“ bei Dateien hat einen anderen Geltungsbereich: In EditView Dokument
  schließen, in Multitrack gegebenenfalls auch seine Clipplatzierungen entfernen.
  Ähnlich beschriftete Aktionen mit verschiedener Tragweite und zwei unabhängige
  Kategorien-/Ansichtswechsel machen den aktuellen Kontext schwer vorhersehbar.

Vereinfachungsziel für die Umsetzung nach Abschluss der laufenden Betreibertests:

1. Horizontale Seitenleistenkategorien und bestehendes hellblaues Grundlayout erhalten.
   Projektwechsel, Projektmedien und eigenständige Dateibearbeitung verständlich
   zuordnen; keine neue Registerkarte und kein zusätzlicher Browser als Pflichtweg.
2. Projekte zunächst auf aktives/bewusst geöffnete Projekte begrenzen. Öffnen eines
   weiteren Projekts als ausdrückliche Aktion; einfacher Auswahlklick soll nicht
   überraschend laden/umschalten. Eine klare Aktivierung statt redundanter Klick-,
   Doppelklick- und Öffnen-Wege festlegen.
3. Der runde Pfeil soll im normalen Arbeitsablauf keine zusätzlichen Standardordner
   einsammeln. Falls eine Ordnersuche erhalten bleibt, nur ausdrücklich gewählten
   Umfang verwenden und den Unterschied zur Liste geöffneter Projekte klar machen.
4. Globale Befehle Neu/Öffnen über den bestehenden zentralen Dateiweg bündeln;
   redundante ständig sichtbare Schaltflächen links entfernen bzw. durch wenige
   zielbezogene Kontextaktionen ersetzen. Konkrete Platzierung am Bestand prüfen.
5. Aktionen nach Wirkung beschriften: etwa „Datei schließen“, „Medium aus Projekt
   entfernen“, „Projekt schließen“ und „Aus Liste entfernen“. Umfang vor Entfernung
   erkennbar machen; physisches Dateilöschen bleibt eine getrennte bewusste Aktion.
6. Im Mehrspurmodus Projektmedien zeigen; unabhängige EditView-Dateien gemäß U09
   absetzen. Ansichtswechsel und bloßes Anhören dürfen keine Dubletten gemäß U13
   erzeugen. Aktives Projekt/Datei und Auswahl müssen jederzeit eindeutig bleiben.

Abnahme mit vielen Projektmedien, mehreren bekannten Projektpfaden und gleichzeitig
geöffneter unabhängiger WAV: Auflisten/Auswählen/Öffnen/Schließen/Entfernen sind
vorhersagbar, kein unbeabsichtigter Projektwechsel oder Clipverlust, keine ungefragte
Ordnersuche; Save/Discard/Cancel und Undo bleiben sicher. Ein kompakter Bedienablauf
ist vor Codeänderungen festzulegen. Aktuell dokumentiert, Test-EXE unverändert.

### U17 — Audioaktionen im Spur-Plus-Menü verständlich unterscheiden · P1 · später verbessern

Betreiberbefund vom 11.12.2026: **Audiospur** und **Audio importieren** führen nach der
Sampleauswahl oft zum gleichen Ergebnis und wirken redundant. Aktuell erstellt Audiospur
eine leere Spur; Audio importieren wählt Dateien sofort und fügt sie in die ausgewählte
Audiospur bzw. neue Spuren ein. Für einen späteren Bedienungsdurchgang vormerken:
Beschriftungen **„Leere Audiospur“** und **„Audiosamples hinzufügen…“** prüfen, gegebenenfalls
gemeinsamen Weg anbieten. Leere Spuren für Aufnahme und Vorbereitung weiterhin ermöglichen.
Jetzt ausdrücklich nur dokumentiert; keine Umbenennung oder Zusammenlegung umgesetzt.
Abnahme später: Wirkung vor dem Klick klar, keine unnötigen Zwischenschritte, bestehende
Mehrfachauswahl, Zielspur und Aufnahmevorbereitung erhalten.

### Betreiberauftrag vom 11.12.2026 – acht Bedienungsänderungen

Alle acht Anforderungen aufgenommen und lokal umgesetzt; Hardware-/Bedienabnahme bleibt offen.

| Nr. | Aufgabe | Stand / Bezug |
|---|---|---|
| 1 | Projektspalte im EditView ausblenden | Lokal geprüft; Ergänzung zu U16. |
| 2 | Projekte und Dateien unabhängig zuklappen | Lokal geprüft, Wiederöffnen direkt über sichtbare seitliche Reiter und zusätzlich über Ansicht, Einstellungen gespeichert; U16. |
| 3 | Eine sichtbare Instrumenten-Audiodatei bearbeiten, Rückkehr direkt in dieselbe Spur | Lokal geprüft einschließlich Originalschutz, Undo/Redo und Wiederöffnen; U13. Interne Schutzkopien unsichtbar. |
| 4 | Effektkette über Katalog links und Kette rechts bauen; Anhören/Übernehmen/Stopp/Schließen | Lokal geprüft; Suche, Auswahl, Drag-and-drop, Reihenfolge und Entwurfs-/Übernahmelogik. |
| 5 | × zum Spurentfernen zurückbringen | Lokal geprüft; bestehender Schutz-/Undo-Pfad. |
| 6 | Spur-Plus/Minus klar von horizontalem/vertikalem Zoom unterscheiden | Lokal gerendert; beschriftete Spuraktionen und kleine getrennte Zoomgruppen. |
| 7 | Mehrfachauswahl, Kopieren/Verschieben/Einsetzen und wiederkehrende Kickmuster | Strg-Klick und Gruppenaktionen implementiert; relative Abstände, vierfaches Taktmuster und Undo getestet. Physische Mausgesten noch abnehmen. |
| 8 | Helle/dunkle Oberfläche per Symbol im Fenster | ☀/☾ implementiert, beide Ansichten und Effektlisten geprüft; gespeichert. |

Details, Bedienung und ehrliche Prüfgrenzen: [Acht-Punkte-Testbericht](Acht-Bedienungswuensche-Testbuild-2026-12-11.md).
Die separate, frühere Menüvereinfachung U17 bleibt weiterhin für später vorgemerkt.


### Nachkorrektur vom 11.12.2026 – VSTi und Navigation

- U10: Stage-73 V im aktuellen Crash-Dump gefunden, Live-Renderabsturz isoliert
  reproduziert; gezielte Echtzeit-Host-Kompatibilität umgesetzt und mit Editor,
  Aufnahmen, Instrumentenwechsel, Klangzuständen und Wiederöffnen geprüft.
  Keine pauschale Pluginfreigabe. Neuer unklarer Schließhänger bleibt in der Betreiberabnahme.
- Direkter Notenstopp einschließlich Sustain und alter MIDI-Warteschlange;
  Transport-Stopp bleibt anschließend wieder spielbar.
- U16: Sichtbare Wiederöffnungsreiter für beide eingeklappten Spalten, auch Dateien
  im EditView. Wiederholte Clickpfade lokal geprüft.
- Dauerhafte vertikale Bildlaufleiste und größere Zoomzeichen für die Spurhöhe;
  horizontaler Zoom unten ebenfalls vergrößert.
- [Prüfbericht](VSTi-Navigation-Korrektur-2026-12-11.md); lokal umgesetzt/geprüft,
  reale Audio-/Bedienabnahme bleibt offen. Frühere Aufgaben bleiben erhalten.

### Neue Betreiber-Fehlerliste vom 11.12.2026 – für den nächsten Arbeitstag

Diese Befunde entstanden während des abschließenden Tests. Hier erfasst, noch
nicht implementiert; keine zusätzliche Programmänderung während der Veröffentlichung.

| Kennung | Betreiberbefund | Geplante Klärung/Korrektur |
|---|---|---|
| U18 | Nach dem Löschen von Spuren bleiben die zugehörigen Dateien sichtbar in der Dateispalte. | Nicht mehr im Projekt verwendete Einträge automatisch aus der Liste entfernen; optional einstellbare automatische Medienbereinigung prüfen. Gemeinsam genutzte Quellen und Undo müssen erhalten bleiben. Originaldateien auf der Festplatte nicht ohne ausdrücklichen Löschauftrag entfernen. |
| U19 | Audiospur/Sampleauswahl bietet nur WAV; MP3, OGG und FLAC fehlen. | Der öffentliche Build ist bewusst WAV-only und verteilt keine komprimierten Audio-Codecs. Gewünschte Erweiterung von Import, Dateifilter, Decoder-Verteilung und Prüfung gemeinsam planen; nicht nur den Filter erweitern. |
| U20 | Die +/− der Dateispalte sind durch eine laufende EditView-Bearbeitung blockiert; welcher Vorgang offen ist, wird nicht verständlich gezeigt. Erst Übernehmen/Verwerfen und Zurück löst die Sperre. „Weiterverarbeiten“ wirkt unnötig. | EditView-Rückkehr und Medienaktionen zusammen prüfen; eine sichtbare Datei und direkte Rückübernahme sollen ohne überraschende Sperren funktionieren. Den Button „Weiterverarbeiten“ erklären, umbenennen oder entfernen, wenn der natürliche Bearbeitungsablauf ausreicht. Originalschutz und Konfliktbehandlung erhalten. Ergänzung zu U13/U16. |
| U21 | Vertikales Verkleinern reduziert die Spurhöhe so weit, dass Namen/Bedienelemente im Spurkopf abgeschnitten werden. | Mindesthöhe aus den tatsächlich sichtbaren Spurkopf-Inhalten ableiten; kompakte und aufgeklappte Spurregler berücksichtigen. Minus darf die Beschriftung nicht unlesbar machen; mit mehreren Zoomstufen und DPI prüfen. |

Die bisher offene Vereinfachung „Audiospur“/„Audio importieren“ (U17) bleibt bestehen.


### Bedienungsdurchgang vom 13.12.2026 – Beta 0.7.1-beta.1

Status: lokal umgesetzt/geprüft, keine professionelle Produktionsfreigabe. Alte
Statusformulierungen weiter oben beschreiben die jeweiligen historischen Builds.

| Bezug | Umsetzung / Nachweis |
|---|---|
| U15 | Alle M / Alle S in der vorhandenen Spurleiste; gemeinsame Änderung mit Undo/Redo, Anzeige für aus/ein/gemischt und Geltungsbereich im Tooltip. |
| U17 | Klare getrennte Aktionen „Leere Audiospur“ und „Audiosamples hinzufügen…“. |
| U18 | Im Mehrspurmodus nur verwendete Medien zeigen; abschaltbar in Einstellungen. Geteilte Quellen/Originaldateien und Undo bleiben erhalten. |
| U19 | MP3-, FLAC- und OGG-Import mit echten Decodern und ausgelieferten Codec-Abhängigkeiten; Roundtrip in portable Projekte geprüft. ASIO bleibt deaktiviert. |
| U20 | Dateiaktionen übernehmen eine offene Clipbearbeitung automatisch und kehren ins Projekt zurück; der redundante Weiterbearbeiten-Button entfällt. Fehler/Konflikte behalten die Arbeitskopie. |
| U21 | Minimale Spurkopfhöhe: kompakt 120 DIP, ausgeklappt 200 DIP; tatsächlicher Inhalt passt auch bei maximalem Herauszoomen. |
| U22 | Stop immer an den Anfang; separate Pause behält den hörbaren Cursor und Play setzt dort fort. Pause während einer laufenden Aufnahme ist ausdrücklich nicht freigegeben. |
| U23 | ListBox-Template verwendet auch bei deaktiviertem Elternbereich die dunklen Ressourcen; kein weißer Disabled-Hintergrund während der Wiedergabevorbereitung. |
| U24 | Referenzablauf: Projekt erstellen/speichern/umbenennen, mehrere Samples importieren und auswählen, Clip bearbeiten, währenddessen Dateien hinzufügen, Spur löschen/Undo, Pause/Stop, speichern/wieder öffnen. |
| U25 | Profifunktionen und sinnvolle Platzierung im [Bedienkonzept](Bedienkonzept-und-Referenzablauf.md) geprüft/priorisiert. Große Erweiterungen bleiben eigenständige offene Aufgaben der Restmatrix. |

Die Rückmeldung „Beta, nicht veröffentlichungsreif“ gilt ausdrücklich. GitHub 0.7.0
wurde als Pre-release markiert; die neue EXE wird lokal als Beta bereitgestellt.

### Rückmeldungen zu Beta 0.7.1-beta.2 – offen

| ID | Beobachtung | Erwartetes Verhalten |
|---|---|---|
| U26 | Bei mehreren Audiospuren in Mehrspur springt ein Dateieintrag beim Anklicken in EditView an eine andere Position in der Liste. | Die Reihenfolge bleibt beim Wechsel zwischen Dateien stabil. |
| U27 | Nach dem Einfügen eines kopierten Audioausschnitts in ein leeres Audiodokument erscheint zunächst nur ein Strich. Die Wellenform wird erst nach einem Dateiwechsel sichtbar. | Das eingefügte Audio erscheint sofort als Wellenform. |
| U28 | Neue Audiodokumente lassen sich in der Dateiliste nicht direkt umbenennen. Das betrifft leere Dokumente und „Neu aus Auswahl“. | Der Name lässt sich direkt in der Dateiliste ändern und wird beim ersten Speichern vorgeschlagen. |
| U29 | Beim Drücken von Pause springt die Darstellung zum Anfang. | Pause hält den zuletzt sichtbaren Abspielcursor und den Bildausschnitt fest. Play setzt dort fort. Stop führt zum Anfang. |

## 3. Vollständige Restmatrix A01–A19

| ID / Prio | Vorhanden bzw. nachgewiesen | Noch zu erledigen oder vollständig abzunehmen |
|---|---|---|
| A01 / P0 | Audioclip-Doppelklick öffnet isolierte EditView-Kopie; Clip-/Projekt-/Spur-ID bleiben für Übernahme zugeordnet. | Kontextbefehl zum Öffnen ergänzen/prüfen; Clipbereich und gesamte Spur als ausdrücklicher Bearbeitungsauftrag; bei mehreren Clips Quellen einzeln oder neue gerenderte Spurversion mit Originalerhalt. Quelloffset, Auswahl und Zeitabbildung vollständig erhalten. |
| A02 / P0 | Übernehmen/Verwerfen/Weiterbearbeiten; normale Audiofunktionen auf Arbeitskopie; unveränderter Wechsel übernimmt nichts. | Alle Schnitt-, Filter-, Gain-, Fade-, Reparatur- und Analysefunktionen in der Sitzung prüfen. Abbruch, Konflikt und Speicherfehler ohne Verlust behandeln; kein manueller Export/Reimport. |
| A03 / P0 | Übernahme ersetzt eine Platzierung; andere Referenzen/Originaldatei bleiben erhalten. Position, Clipwerte, Spur-/Mastereffekte bleiben; spätere Clips rücken nicht nach. | U03; atomare Medienversionen/Cache-Invalidierung umfassend prüfen; auswählbares Ripple, Überlappungen und zeitabhängige Parameter. Hüllkurven fehlen in diesem Ablauf. Copy-on-write verwendet derzeit eine private Float-WAV-Kopie, kein vollständiges Quelloffset-/Trim-Modell. |
| A04 / P0 | Übernahme als Projektschritt; Projekt-Undo/Redo und Konflikterkennung; Rückkehrposition/Clipauswahl vorhanden. VSTi-Audiosplit erhält Instrument/MIDI. | Cursor, Audio-/Zeitauswahl, horizontalen/vertikalen Zoom, Scrollposition, aktive Spur und Wiedergabekontext über alle Wechsel vollständig prüfen. Ganze Spur/MIDI-Renderauftrag mit Originalerhalt; U04. |
| A05 / P0 | Einzelclip bewegen, teilen, duplizieren, kopieren/ausschneiden/einfügen; expliziten Bereich einer aktiven Spur mit Lücke löschen. | Bereichs-Zwischenablage, spurenübergreifende Bereichs-/Mehrfachauswahl, Stille einfügen/stummschalten, Trennen an Auswahlgrenzen, Zusammenfügen und Verschieben zwischen Spuren. Ripple Delete/Insert mit eindeutigem Geltungsbereich für Spur/verknüpfte Spuren/Projekt. |
| A06 / P0 | Freies Ziehen; optional Alt/Beat-Raster. Split erhält den trockenen Klang einschließlich Gain/Fades/Dehnung in neuen Medien. | Samplegenaue Eingabe/Positionierung, Zeit-/Beat-/Taktraster und Sprachzeitbasis vollständig prüfen. Nichtdestruktives Trimmen beider Ränder mit Quelloffset und wiederherstellbarem Material; Nulldurchgangssuche; explizite Überlappungen/Crossfades. Wiederholen von Trim klar trennen. 128-MiB-Kopiergrenze überwinden. |
| A07 / P0 | Projektverlauf für gemeldete Struktur-/Clipänderungen; Medienreferenzen für Undo erhalten; Dokument-Undo getrennt. | Vollständige Operationsmatrix für Einsetzen/Verschieben/Teilen/Trim/Einfügen, Spuränderungen, Effekte, Ansichtsübernahme und KI-Änderungen. Spur umordnen/verknüpfen/synchron bearbeiten. Änderungsnamen und optional kleine Verlaufsliste erst nach korrekter Abdeckung. Undo-Verlauf wird derzeit nicht im Projekt gespeichert; dauerhafter Verlauf ist optional. |
| A08 / P0 | Aufnahmeengine, Dateischreiben, Gerätewahl und Monitoring vorhanden; ältere kurze Hardwaretests vorhanden. | EditView und neue/gewählte Mehrspur, Eingangskanal/Pegel, Pause/Fortsetzen, Aufnahme ab Cursor, Latenzkorrektur und Overdub praktisch prüfen. Gerätefehler, Platzmangel und Absturz mit Rettung aufgezeichneter Daten. Aktueller Langzeit-Aufnahmetest offen. Punch-and-Roll P1. |
| A09 / P0 | Atomare Projektdatei, Assets, Referenz/portabel, Relink, Projekt-Recovery; Speichern vor Projektwechsel wird abgewartet. | Eindeutiges Strg+S je Kontext; Einzeldatei-/unbenanntes Dokument-Autosave, offene Clipkopie und Aufnahmejournal, mehrere Recovery-Generationen und tatsächlich gemessenes Intervall. Crash-/Datenträgerfälle praktisch testen. U05; sämtliche Schließen/Fehlerpfade. |
| A10 / P1 | Zoom, Marker, numerische Auswahl, Cursor/Playback-Follow und Peak-/Spektralansicht vorhanden. Nutzer bestätigt Cursor/Pegel-Synchronität in seiner Konfiguration. | Gesamt/Auswahl/Cursor, vorheriger/nächster Zoom, Mausanker, horizontale/vertikale Navigation und Erhaltung bei Wechseln systematisch prüfen. Sekunden-/Beatlineal, lange Dateien, Sampleansicht und Marker-Roundtrip; objektive Anzeigeabweichung bei verschiedenen Puffern messen. |
| A11 / P1 | Clip-/Spur-Gain, Pan, Peak/RMS und Fades vorhanden. | Nichtdestruktive Clip-/Spurhüllkurve mit Punkten, numerischer Bearbeitung, Interpolation, Undo/Persistenz; korrekte Zeitbasis nach Bewegung/Stretch; geeignete Crossfade-Kurven; Ducking als bearbeitbare Hüllkurve; Peak-/LUFS-Abnahme. |
| A12 / P0 | Native-/VST-Spurketten, Bypass und Export vorhanden; Master-Export verarbeitet die Reihenfolge. Aktive Master-VST-Wiedergabe wird ausdrücklich abgelehnt. | **Master-VST-Live-Wiedergabe implementieren**, dann echte Playback-/Export-Parität. Track-/Clip-/Master-Scope, Liveparameter, Bypass-Rückkehr, Plugin-GUI/-State, Latenzkompensation, Tail und Fehlerverhalten testen. Keine stillen Fallbacks/veralteten Rendercaches. In-process-Hosting bleibt eine bekannte Grenze. |
| A13 / P1 | Native Effekte und Analyse vorhanden; Bestand vor Ergänzung prüfen. | Rauschprofil/-minderung mit Vorschau, Hoch-/Tiefpass, parametrischer EQ, Kompressor/Limiter, De-Esser, Gate, DC-Korrektur, Klick-/Clipping-Reparatur mit Grenzen, Peak/LUFS und Pausenkürzung vollständig gegen Sprachmaterial abnehmen. Nicht bereits vorhandene Funktionen doppelt bauen. Selektive spektrale Reparatur P2; Spektrogramm selbst vorhanden. |
| A14 / P1 | Vollprofil besitzt komprimierte Formate; öffentlicher Beta-Pfad beschränkt WAV/WASAPI. Exportqualität ist einstellbar. | WAV/FLAC/MP3/OGG/Opus-Matrix; zusätzlich vorhandene AAC/M4A/AIFF-Pfade inventarisieren. Auswahl/Spur/Mix, Samplerate, Mono/Stereo, Bit-Tiefe, CBR/VBR/Qualität, Resampling, Dither, Metadaten/Cover, Stapel, RF64, Abbruch und große Dateien prüfen. Fehlende/unlesbare Medien vor Export klar melden. |
| A15 / P1 | Kompakte klassische Oberfläche, Kontextmenüs und MCP vorhanden. | U01/U02/U06; alle Bearbeitungsoperationen über dieselben Regeln für Undo/Speichern/Validierung in GUI und MCP führen. Keine dauerhaften Zusatzpanels oder doppelte Signalwege. Vollständigen Funktions-/Menü-/MCP-Abgleich dokumentieren. |
| A16 / P0 | Dateiname dehnt nicht automatisch; Projekt-BPM und Quelltempo getrennt. Manuelle Anpassung, WSOLA und optionales Tempo-Folgen. 130→120 entspricht 130/120; gewöhnliche Clips werden nicht ungewollt verschoben. | Engine-/Cache-/Pitch-/Stereo-/Längenmessungen und Grenzen vollständig nachweisen. Zeitabhängige Parameter über Stretch prüfen; große Dateien ohne Vollkopien. |
| A17 / P0 | Manueller Quell-BPM-Dialog im Clipmenü; Ziel aktuelles Projekt; Metadaten und Follow-Flag im Format 4; Projekt-Undo. | Vollständiger Import-/Kontextdialog mit automatischer Erkennung und Konfidenz, manueller Korrektur, wählbarem Ziel, Halb-/Doppeltempo, Tonhöhe-an/aus, Originaltempo, Vorher/Nachher-Vorschau, Rückgängig/Abbrechen. Erkennung allein ist noch kein vollständiger Dialog. |
| A18 / P0 | Downbeat-/Loopanalyse und optionale Beatpositionierung vorhanden. | Einsatz/Downbeat separat setzen/erkennen; Auftakt/Vorlauf erhalten; Sample-/Rasterkonsistenz ohne Drift. Parameter, andere Spuren, Wiedergabe/Export/Reopen und Cache-Invalidierung messen. |
| A19 / P1 | WSOLA als Baseline vorhanden. | Qualitätsmodi für Stimme, Perkussion und Polyphonie; Transienten, Stereo, Formanten und Latenz prüfen. Extreme Faktoren warnen. Variable Tempi/Warp-Marker mit editierbaren, rückgängig und persistenten Ankern separat spezifizieren. Keine Artefaktfreiheit behaupten. Größerer Warp-Editor bleibt gezielte spätere Funktion, keine manuelle DAW-Ausweitung. |

## 4. Vollständiger noch offener Praxistestplan

Jede Zeile braucht Build-/EXE-Hash, Datum, Hardware-/Treiber-/Pufferangaben,
Eingaben, erwartetes/tatsächliches Ergebnis und gegebenenfalls Log/Audio/Screenshot.
Automatische Nachweise und menschliche Hör-/Sichtabnahme getrennt führen.

| Test | Verfahren und noch fehlender Nachweis |
|---|---|
| T01-kurz | Zehn Minuten echte Mikrofonaufnahme; zwischenspeichern, fünf Versprecher entfernen, Pausen von 150 ms/500 ms/2 s einfügen, teilen/trimmen, Gain/Fades. Zweite Spur importieren, zeitgenau platzieren, filtern, absenken/ausblenden; Gesamt-/Detailzoom und Undo/Redo. Hüllkurvenanteil erst nach Implementierung abnehmen. |
| T01-lang | 45–60 Minuten echte Aufnahme mit dem aktuellen Build. Regelmäßige Journal-/Dateischreibnachweise, Framezahl, Header, Queue, RAM/CPU, Aussetzer, Abbruch/Rettung. Separater Auftrag vor Start; derzeit nicht gestartet. |
| T02 | Derselbe Quellclip zweimal: einen per Doppelklick bearbeiten, schneiden/filtern, übernehmen; anderen unverändert lassen. Verwerfen, No-op-Wechsel, Konflikt, Undo/Redo, Kontext/Cursor/Zoom prüfen. Ripple an/aus, Auswahl-/ganze-Spur-Bearbeitung und MIDI-Originalerhalt nach Implementierung. Automatische Teilnachweise vorhanden, komplette Nutzerabnahme offen. |
| T03 | Projekt speichern/schließen/öffnen: Medien, Clipwerte, Positionen, Effekte, Instrumente/MIDI, Marker, Loop, Ansicht. Aufnahmeprozess sowie offene ungespeicherte Clipbearbeitung kontrolliert abbrechen und Recovery/Datenverlust messen. Schreibfehler, fehlende/unlesbare Medien, Relink, unterbrochener Export. Reales Playback gegen Export mit nichtkommutativen Effektketten vergleichen. |
| T04 | Fehlende Regressionen für Quelloffset/Trim, Hüllkurve, Ripple, Medienversionen, alle Undo-Operationen und Recovery ergänzen. Reale Windows-Bedienung sowie CPU/RAM, Startzeit, Zoomreaktion, Anzeigeverzug und Dropouts messen. 437 Tests sind keine komplette Produktabnahme. |
| TS01 | Referenz-Vocal 130→120: vier Quelltakte ergeben vier Projekttakte, Startbeat/Auftakt separat; manuell und automatisch erkannte BPM. Pitch mit Testsignal messen, Verständlichkeit/Artefakte anhören. |
| TS02 | 100→120, 120→100, 130→120, 120→120, Halb-/Doppeltempo, falsche/fehlende BPM, Stereo, Gain/Fades/Hüllkurve, Split, Undo, Ansichtswechsel, Autosave/Recovery und Export. Wiederholungen bei nicht ganzzahliger Samples-pro-Beat-Relation ohne kumulativen Drift. Warp-Anteil erst nach Implementierung. |
| TS03 | Identische Clipkonfiguration in Playback/Export/Reopen; Timing-/Pitch-Messung, Loopübergänge anhören, andere Clips/Originaldatei unverändert. Messwerte und konkrete Toleranzen dokumentieren. |
| UX01 | Menü aktiv/deaktiviert/Hover bei 100/125/150/200 % Skalierung und dunklem Theme unterscheiden. Audio-, gerenderte VSTi-, leere Spur und Clipgrenzen prüfen. Nutzer soll ohne Probieren erkennen, was anklickbar ist. Abnahme für U01 nach Umsetzung. |
| UX02 | Unterschied zwischen Spurkopf, Clip, Zeitbereich und Loop; Klick/Drag/Rechtsklick; Teilen/Verschieben/Entf und Rückgängig. Aktuelle Teilung vom Nutzer bestätigt; vollständige Bedienmatrix offen. |
| UX03 | Paralleles Projekt und unabhängige Datei, gemeinsam genutzte Quelle, isolierte Kopie: keine unbeabsichtigte Änderung/Übertragung. Schließen/Übernehmen/Verwerfen/Weiterbearbeiten, Organizer-Entfernen und Abbrechen. Nach U02/U03 vollständig abnehmen. |
| VST01 | Echte native/VST-Ketten in EditView und Spur: deutlicher EQ/Gain/Kompressor, Parameteränderung, individueller/globaler Bypass, Original-GUI, State-Roundtrip, Tail/Latenz, Pluginfehler und Cache-Neuberechnung. Master-Live erst nach A12. |
| VST02 | Instrumentenprojekt nach Audio-Split/Bewegung erneut öffnen; VSTi-/Preset-/MIDI-Zustand prüfen. Danach bewusst neu rendern: U04 lösen, Original/Anordnung schützen. Plugin fehlt/kommt wieder: U05. |
| IO01 | Vollprofil-Formate und Exportoptionen aus A14 mit unabhängigen Decodern prüfen; Rundlauf-Frames, Kanäle, Rate, Qualität, Metadaten, Dither, Überschreiben/Abbruch. Beta-Profil muss ausgeschlossene Formate/ASIO verständlich abweisen. |
| HW01 | WASAPI Shared/Exclusive und optional ASIO: reale getrennte Ein-/Ausgänge, unterstützte/nicht unterstützte Raten/Puffer, Aufnahme/Wiedergabe/Monitoring; hörbarer Vergleich und Kanalzuordnung. Exklusiven Zugriff vorher ankündigen. |
| HW02 | Physischer Geräteverlust, Wiederanschluss, Gerätewechsel, volle/langsame Platte, Roundtrip-/Overdub-Latenz und Aufnahme-/Stop-/Finalisierungsfehler. Bereits aufgezeichnetes Audio retten; keine hängenden Prozesse/Dateihandles. |
| HW03 | **BUG-075 / ASIO-Thread-Handle-Retention:** ältere direkte Start/Stop-Messung zeigt lineare Retention bereits beendeter Threads. Unabhängige native Referenz fehlt; Ursache NAudio/Treiber nicht abschließend zugeordnet. Reproduzierbaren Vergleich, Treiber-/NAudio-Version, Handle-/Threadkurve und Ressourcenfreigabe protokollieren. Kein pauschales „ASIO repariert“. |
| HW04 | **BUG-079 / Aufnahme-Langzeitabnahme:** ältere 180-s-Läufe bestanden; lange Aufnahme ohne/mit definierter Last und Wiedergabe bei 44,1/48 kHz sind nicht durch den alten Achtspur-Looptest abgedeckt. Nur nach eigenem Auftrag starten. |
| PERF01 | Unter einer Sekunde Start als ursprüngliches Ziel messen; RAM im Leerlauf, 2-Stunden-WAV und viele Spuren, Streaming/Peak-Cache/Samplezoom und flüssige Vollbilddarstellung. CPU, Private Bytes/Working Set, Allokationen und Pufferunterläufe dokumentieren; tatsächlichen Renderer prüfen, keine unbelegte GPU-/60-FPS-Zusage. |
| REG01 | MIDI Import/Export, Plugin-/Sample-Scanner, Sample Factory, Smart Editor, Analyse und Musik-Skills erhalten. Sampleerkennung und beatgenaue Loopausgabe mit bekannten BPM-/Taktreferenzen, Dateinamen, Grenzen und Loopnähten prüfen. |
| AI01 | Die drei vorhandenen Akzeptanzprojekte (nur VSTi, nur Samples, Hybrid) vollständig öffnen/abspielen/exportieren/wiederöffnen: Struktur, Tempo/Tonart, hörbare FX, Medien, Instrument-/MIDI-/Preset-State und Clipping prüfen. Technische Messwerte getrennt von menschlicher Hörbewertung. Der VSTi-Splittest allein schließt diese Abnahme nicht. |
| MCP01 | GUI-/MCP-Parität für sämtliche neuen Clip-/Undo-/Speicheroperationen und Fehler-/Abbruchpfade. Aktuelle MCP-Suite erneut am endgültigen Code-/Paketstand laufen lassen; ungewollten Appstart verhindern. |
| PKG01 | Vollständiges portables Paket auf sauberem unterstütztem Windows ohne SDK testen, inklusive Start, WAV, Projekte, Export, Fehlermeldungen, fehlender Plugins und Dokumentation. Aktuelles Testpaket und öffentliches Beta-Profil getrennt bewerten. |

### Bereits erledigte Tests nicht erneut als erstmalig offen führen

- **26.11.2026:** belegter 66:03-Minuten-WASAPI-Shared-Lauf am Behringer,
  vorbereiteter Achtspur-Loop, 48 kHz, null gemeldete Underruns; anschließend
  100 Start/Stop-Zyklen. Commit `7237c40...`. Das war Wiedergabe eines bestimmten
  Szenarios, keine 60-Minuten-Aufnahme oder Live-VST-Abnahme des aktuellen Builds.
- **27.11.2026:** kurzer Behringer-ASIO-Software-Monitoring-Hörtest bei 44,1 kHz /
  256 Frames mit ausgeschaltetem Direct Monitor vom Nutzer bestätigt. Nicht
  automatisch alle Raten/Puffer oder die Thread-Retention damit schließen.
- **06.12.2026:** Nutzer bestätigt Cursor/Ton/Pegel, BPM-Enter und schließlich
  Trennen des gerenderten VSTi-Audios. Offen bleibt dessen schlechte visuelle
  Erkennbarkeit im Menü (U01), nicht eine erneut behauptete Teilungssperre.

## 5. Weitere Katalog-, Audit- und Freigabepunkte

- [ ] Durchgehende VST-/VSTi-Zustands-, Tail- und Wiedergabe/Export-Abnahme aus
  Katalogkapiteln 6–9, 17 und 20 mit den Tests oben abschließen.
- [ ] Gemeinsamer temporärer Effektketten-Bypass muss individuelle Bypasszustände
  korrekt wiederherstellen. Effektketten-Presets, Scannerfehler und fehlende
  Plugins mit dem tatsächlichen Bestand abgleichen.
- [ ] Große-Dateien-Architektur: Quelloffset/Trim statt Vollkopien, RF64 und
  Medienversionen für große Aufnahmen. Bisherige 128-MiB-Split-/Range-Grenze und
  WAV-Limit der privaten EditView-Kopie transparent anzeigen.
- [ ] Echte Song-/Hörabnahme der vorhandenen Sample-, VSTi- und Hybridproduktionen;
  ältere Italo-/80er-Piloten musikalisch bewerten, bei Bedarf gezielt Presets,
  Drum-/Chor-Layer und Arrangement verbessern. Vorhandene neun Musik-Skills nicht
  erneut als fehlend aufführen. Analyse ersetzt menschliches Hören nicht.
- [ ] Noch nicht über Menüs erreichbare vorhandene Analyse-, Smart-Edit-,
  Sample-Factory- oder MIDI-Funktionen inventarisieren; nur gezielt ergänzen.
- [ ] Optionaler separater VST-Renderworker zur Fehlerisolierung bleibt spätere
  Härtung. Kein neuer Plugin-/Frameworkwechsel allein für diesen Punkt.
- [ ] Pausiertes direktes VSTi-/MIDI-Livespiel und optionale Assistenzoberfläche /
  audiofähige Modelle bleiben **zurückgestellt**, bis der Nutzer sie wieder
  beauftragt. Keine automatische Wiederaufnahme aus alten Roadmaps.
- [ ] **MIT ist entschieden und umgesetzt: 2026 radioman82.** Nicht erneut nach
  einer eigenen Lizenz fragen. Offene Beitragsrechte und Bedingungen Dritter
  getrennt prüfen; diese Liste ist keine neue Rechtsbewertung.
- [ ] Native Codec-Provenienz, passende Quellen/Buildrezepte, Notices sowie
  anwendbare Austausch-/Relinking-Bedingungen vor einem Codec-Paket klären;
  `docs/LicenseStatus.md` und die Inventare sind die Detailquelle. Entwicklungs-
  Codecs und externe kommerzielle Plugins/Samples nicht ungefragt veröffentlichen.
- [ ] Dokumentation/Screenshots an tatsächliches UI anpassen; ältere Screenshots
  nicht als aktuelle visuelle Abnahme ausgeben. Version, Tag, Commit, Paket und
  Binärhash bei einer späteren Freigabe konsistent halten.
- [ ] Integration nach `main`, Tag, öffentliches Release und `BUILD.json`-
  Freigabe nur nach separater ausdrücklicher Betreiberfreigabe. Danach Release-
  Asset erneut herunterladen und Hash prüfen. Ein Branch-Push ist keine Freigabe.

## 6. Durchführung und sinnvolle Reihenfolge

1. U01 Menülesbarkeit und U02/U03 Kontext/Quellschutz zuerst; anschließend kurze
   Nutzerabnahme UX01–UX03. Heute nur dokumentiert, keine neue Theme-Änderung.
2. Daten-/Medienrisiken U04/U05, A01–A09 und Master-VST-Signalweg A12 lösen;
   fehlende Produktionspfadtests hinzufügen. Bereits funktionierende Teilung
   nicht erneut umbauen, solange kein reproduzierbarer Fehler vorliegt.
3. Kurze T01/T02/T03-, Plugin-, Export- und Hardwaretests gesammelt anbieten.
   GUI-Tests führt der Nutzer durch: **kein Computer Use und keine Fokus-,
   Maus-, Tastatur- oder Desktopübernahme** gemäß AGENTS.md.
4. Langläufe separat beauftragen; keine 45–60-Minuten-Aufnahme, große Last oder
   exklusive Geräte still starten. Keine Langläufe in dieser Dokumentationsarbeit.
5. Tempoabnahme TS01–TS03 und P1-Funktionen anschließend; P2 separat.
6. Je Punkt dokumentieren: Implementierungscommit, Test-ID, Ergebnis/Beleg,
   Restgrenzen, Abnehmer. Kein Haken allein aufgrund erfolgreicher Builds.

## 7. Quellen und Abgrenzung

- [Audio-/Sprachauftrag vom 05.12.2026](https://docs.google.com/document/d/1Y-t59XPeOES7EWZeEvnnCvUjV3e8UzbxFXiiO52oUoY/edit):
  A01–A19, T01–T04, TS01–TS03. Lokale vollständige Markdown-Fassung aus Downloads gelesen.
- [Verbindlicher Anforderungskatalog, 04.12.2026](https://docs.google.com/document/d/1SpOylHRAHAaJdWfVTdarIONR917bgahTaDjLsRC0OGY/edit):
  Kapitel 1–20; vollständige lokale Markdown-Fassung in Projekte/alt abgeglichen.
- [Automatische Sampleerkennung/Loops](https://docs.google.com/document/d/1sx3CxjQdCEB07NzNNscqTTkJdVFrX3Or9rBEXbZlig4/edit):
  Bestand nicht durch die Clipänderungen regressieren lassen; REG01.
- Ältere Berichte `WaveBenchPro_Audit_Ergebnis_08D.md`, `08E.md`, `08F.md`,
  `09.md`, `09A.md`, `WaveBenchPro_Testnachtrag_60min_2026-11-26.md`,
  `WaveBenchPro_Roadmap_Status_12.md`, `WaveBenchPro_Ergebnis_12_P0_P5.md` in
  Projekte/alt. Zeitlich widersprüchliche Altstände nicht ungeprüft fortschreiben;
  spätere Nachträge und konkrete Nutzerbestätigungen haben Vorrang.
- Aktueller Code, [Clip-Ablauf](ClipWorkflow.md), [Hardware](AudioHardware.md),
  [Projektformat](ProjectFormat.md), [Lizenzstatus](LicenseStatus.md) und die
  Testdateien sind die technischen Nachweise. Der P0-01-Nachtrag enthält neue GUI-Prüfungen; Hardware-/Langzeittests und eine neue Rechtsprüfung wurden dabei nicht durchgeführt.

**Gesamtstatus:** Teilfunktionen implementiert und geprüft; die vollständige
Produktabnahme und der Auftrag A01–A19 bleiben offen. Der zuletzt gemeldete
Trennfehler ist laut Nutzer behoben; U01 ist gestalterisch umgesetzt, die vollständige Skalierungsabnahme bleibt offen.
