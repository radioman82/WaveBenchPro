# WaveBench Pro – vollständige To-do- und Testabnahme-Liste

Stand: **08.12.2026**. Der Ausgangsstand vom 06.12. bleibt unten als historische Basis erhalten; der neue P0-01-Nachweis steht im folgenden Nachtrag.

Diese Liste führt die bekannten Restarbeiten aus dem Audio-/Sprachauftrag A01–A19,
den verbindlichen Tests T01–T04 und TS01–TS03, dem Anforderungskatalog sowie den
älteren Audit-Nachträgen zusammen. Sie ist eine Arbeits- und Abnahmeliste, keine
Behauptung vollständiger Audacity-Parität. Ungeprüfte Funktionen gelten nicht als
fehlend; vor einer Umsetzung ist der tatsächliche Produktionspfad zu prüfen.

## P0-01-Nachtrag · 07.12.2026

[Ergebnisbericht mit I01–I08-Matrix](P001-Ergebnis.md). Aktueller Branchstand: 474 Editor- und 19 MCP-Tests bestanden; Release-Build ohne Warnungen/Fehler. Historische Nachweise im P001-Bericht bleiben datiert und getrennt. Das ist noch keine vollständige P0-01-Abnahme.

- U01: Menügestaltung umgesetzt; aktuelle Skalierung visuell geprüft, 125/150/200 % noch offen.
- U02: Kontextanzeigen in beiden Ansichten umgesetzt, isolierter Workflow sichtbar bedient.
- U03: Gemeinsame Quellen öffnen als unabhängige EditView-Kopie; Schutz automatisch geprüft.
- U04: Explizite neue Instrumentenspurversion oder Verwerfen alter Audiobearbeitung, Regressionstest bestanden; reale Plugin-/Hörabnahme noch offen.
- U05: Fehlende Plugin-Identität, Preset und MIDI im wiederholten Roundtrip automatisch geprüft.
- U07: MCP startet standardmäßig ohne Fenster; Prozess-/EOF-Prüfung siehe Bericht. Autostartursachen aus alten Aufträgen dadurch nicht pauschal erledigt.
- Neues Format 5 speichert nichtdestruktive Quellfenster; Trim und Stretch sind getrennte Befehle.
- Rest P001-E1: **Produktionspfade migriert** — MCP-Spur-, Clip-, Effekt- und Instrumenteinfügungen verwenden nun `ProjectWorkspace`-Transaktionen und die gemeinsame GUI/MCP-History. `add_clip` validiert Quelle, Frame und Dauerfaktor vor der Mutation. Neue E1-Regressionen prüfen atomare Fehler, Undo/Redo und Instrumentenclips; echte GUI/MCP-Gemischabnahme bleibt offen.
- Rest P001-G1: eigene WPF-Dialoge mit Eingaben praktisch abnehmen; Computer-Use-Eingabefokus dort nicht zuverlässig steuerbar. Keine erfolgreiche Bedienung vortäuschen.
- Rest P001-G2: vollständige I04-Sprachpausen-/Snap-Bedienmatrix sowie I05 mit echtem Plugin erneut rendern und hören.
- Rest P001-DPI: I07 bei tatsächlichen 125/150/200 % abnehmen.
- Rest P001-R1: Standalone nach tatsächlichem Prozessabbruch über GUI wiederhergestellt (0,974 s), bestanden; offene Clipkopie nach Prozessabbruch noch praktisch abnehmen. Portable Generationen und Konflikte automatisch geprüft.
- Keine 60-Minuten-Läufe, keine öffentliche Freigabe und kein Merge allein durch P0-01. Alle folgenden A-/T-/TS-/Hardware-Aufgaben bleiben erhalten.


## Projektverwaltung · Stand 08.12.2026

- Rückmeldung des Betreibers: drei bestehende Projekte werden angezeigt und lassen sich aus der Liste entfernen; Einfügen von Samples/VSTi in Multitrack und Bearbeiten in EditView funktionieren. Diese Arbeitsabläufe sollen bei weiteren Änderungen erhalten bleiben.
- Die Projektliste startet ohne automatisch geladene zuletzt geöffnete oder aus Ordnern gefundene Projekte. Das aktuell geöffnete Projekt wird während der Sitzung angezeigt, ohne automatisch dauerhaft in die Sammlung aufgenommen zu werden. Über „Hinzufügen“ lassen sich mehrere Projektdateien gleichzeitig in die persistente, zunächst leere Sammlung aufnehmen. „Öffnen“ lädt weiterhin ein einzelnes Projekt und zeigt es danach in der Liste. „Neu“ erzeugt ein ungespeichertes Projekt, das unmittelbar in der linken Projektliste erscheint. Der Name lässt sich direkt am aktuellen Listeneintrag bearbeiten und wird im Manifest gespeichert. Das Entfernen eines Projekts unterdrückt den leeren Folgezustand in der Liste; es erzeugt kein zweites „Unbenannt“-Projekt. Entfernen blendet eine gespeicherte Projektdatei aus der Liste aus, löscht sie aber nicht. Beim Öffnen einer Datei mit einem alten Platzhalternamen (u. a. `tol2l.wbproj`) wird nun der Projektdateiname als sichtbarer Name verwendet; die Projektliste nutzt denselben Fallback. Automatisierte Save/Reopen-Regressionen bestehen; neue UI-Abläufe warten noch auf manuelle Bestätigung.
- Oberfläche: Akzentfarbe und Wellenform in EditView auf Hellblau umgestellt; eine sichtbare Speichern-Schaltfläche ergänzt. Der Kreis-Pfeil in der Transportleiste ist Loop-Wiedergabe und trägt nun eine sichtbare Beschriftung sowie genauere Erklärung.
- Noch manuell zu prüfen: Programmstart ohne automatische Projektübernahme, ein extern geöffnetes Projekt wird sofort links mit richtigem Namen angezeigt und erscheint nach Neustart nicht automatisch; mehrere Projekte gemeinsam hinzufügen und nach Neustart wiederfinden; Entfernen aus der Sammlung ohne Dateilöschung. Neu → sofort sichtbarer Eintrag → Namen direkt überschreiben → Speichern → Wechsel/Neustart → richtiger Name nach Wiederöffnen; Entfernen eines gespeicherten Eintrags und Bestätigung, dass kein leeres Projekt zurückbleibt und Datei/Assets erhalten bleiben. Speichern-Schaltfläche im EditView und Multitrack prüfen; Loop-Schalter in beiden Ansichten prüfen. Visuelle Hellblau-Abnahme auf lesbaren Kontrast und Tastaturfokus prüfen. Zusätzlich Sample- und VSTi-Einfügen in Multitrack sowie EditView-Workflow als Regression erneut kurz durchspielen.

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
| A12 / P0 | Native-/VST-Spurketten und Master-Export vorhanden. Die blockvorbereitete Wiedergabe wendet Mastereffekte nach dem Spurensummen an; Reihenfolge, Bypass und Cursorzustand automatisiert geprüft. Kurzer manueller Hörtest mit DHDL Demo.wav und TAL Reverb 4 sowie Cursor-/Pegelanzeige vom Betreiber als sauber bestätigt. | Playback/Export-Parität, Plugin-Latenz und Tail, GUI-Parameteränderung während des Spielens und Langprojekt-Vorbereitung messen. Siehe [A12-Arbeitsstand](MasterVst-Arbeitsstand.md). |
| A13 / P1 | Native Effekte und Analyse vorhanden; Bestand vor Ergänzung prüfen. | Rauschprofil/-minderung mit Vorschau, Hoch-/Tiefpass, parametrischer EQ, Kompressor/Limiter, De-Esser, Gate, DC-Korrektur, Klick-/Clipping-Reparatur mit Grenzen, Peak/LUFS und Pausenkürzung vollständig gegen Sprachmaterial abnehmen. Nicht bereits vorhandene Funktionen doppelt bauen. Selektive spektrale Reparatur P2; Spektrogramm selbst vorhanden. |
| A14 / P1 | Vollprofil besitzt komprimierte Formate; öffentlicher Beta-Pfad beschränkt WAV/WASAPI. Exportqualität ist einstellbar. | WAV/FLAC/MP3/OGG/Opus-Matrix; zusätzlich vorhandene AAC/M4A/AIFF-Pfade inventarisieren. Auswahl/Spur/Mix, Samplerate, Mono/Stereo, Bit-Tiefe, CBR/VBR/Qualität, Resampling, Dither, Metadaten/Cover, Stapel, RF64, Abbruch und große Dateien prüfen. Fehlende/unlesbare Medien vor Export klar melden. |
| A15 / P1 | Kompakte klassische Oberfläche, Kontextmenüs und MCP vorhanden; zentrale MCP-Projekt-/Clip-/Instrumentmutationen nutzen die gemeinsame Transaktionspipeline. | U01/U02/U06; noch nicht inventarisierte Tools und die GUI/MCP-Gemischabnahme vollständig vergleichen. Keine dauerhaften Zusatzpanels oder doppelte Signalwege. |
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
