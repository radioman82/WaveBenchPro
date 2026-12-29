# Verbesserungsbericht: Oberfläche und Einstieg in WaveBench Pro

**Zielgruppe:** Hobbyproduzentinnen und -produzenten, die WaveBench Pro zum ersten Mal starten  
**Umfang:** Oberfläche, erster Start und Orientierung — keine neue Audio-Engine oder Plugin-Funktionalität  
**Stand:** 19. Dezember 2026

## Zusammenfassung

WaveBench Pro bietet bereits zwei klar unterscheidbare Arbeitsbereiche: **EditView** für einzelne Audiodateien und **MultitrackView** für Arrangieren, Aufnehmen und Mischen. Die Oberfläche zeigt viele wichtige DAW-Steuerelemente direkt an, und es gibt bereits deutsch- und englischsprachige Bedienungsanleitungen sowie neue „Erste Schritte“-Anleitungen.

Der größte Nutzen liegt deshalb nicht in einer zusätzlichen Funktionsfülle, sondern darin, die vorhandenen Möglichkeiten schneller verständlich und konsistent zu machen. Empfohlen werden drei Schwerpunkte:

1. **Visuelle Hierarchie und sprachliche Konsistenz verbessern.**
2. **Den ersten Start und die Auswahl der nächsten Aktion vereinfachen.**
3. **Eine kurze, durchgängige erste Erfolgserfahrung anbieten.**

Die Vorschläge sind bewusst inkrementell gehalten und sollen die dichte, arbeitsorientierte DAW-Oberfläche nicht durch zusätzliche Panels überfrachten.

## Ausgangslage

WaveBench Pro ist ein Windows-x64-Audioeditor und eine Mehrspur-Arbeitsumgebung. Die vorhandene Oberfläche enthält unter anderem Transportsteuerung, Pegelanzeige, EditView/MultitrackView-Umschaltung, Projekt- und Dateiseitenleisten, Spursteuerung und Master FX.

Die Dokumentation umfasst inzwischen allgemeine Einstiegsanleitungen und eigene Anleitungen zum Laden und Bearbeiten einer einzelnen Audiodatei:

- [Erste Schritte](../first_steps-de.md)
- [First Steps (English)](../first_steps.md)
- [Bedienungsanleitung](../UserGuide-de.md)
- [User Guide (English)](../UserGuide.md)

### Beobachtungen am vorhandenen MultitrackView-Screenshot

Der ursprüngliche Screenshot der Multitrack-Ansicht (zwischenzeitlich entfernt) zeigte eine funktionsreiche, kompakte Arbeitsfläche. Das passt zu einer DAW, erzeugt für neue Nutzer aber eine hohe Informationsdichte. Im Screenshot schienen außerdem Menüleiste und untere Statusanzeige unterschiedliche Sprachen zu verwenden. Das ist zunächst ein Prüfhinweis anhand des Screenshots — vor einer Änderung sollte verifiziert werden, ob dies auch in der aktuellen Anwendungsversion auftritt.

## Empfehlungen

### 1. Visuelle Hierarchie und Konsistenz

**Problem, das gelöst werden soll:** Neue Nutzer müssen viele Steuerelemente gleichzeitig einordnen. Uneinheitliche Abstände, abgeschnittene Bezeichnungen oder uneinheitliche Sprache erschweren das schnelle Erfassen der Oberfläche.

**Vorschläge:**

- Transport, Aufnahme, Undo/Redo, Zeitposition und Pegelanzeige optisch in nachvollziehbare Gruppen gliedern.
- Einheitliche Abstände, Höhen, Beschriftungsstile und Zustände für Buttons und Eingabefelder verwenden.
- Texte in Spurköpfen und Seitenleisten auf Kürzung, Skalierung und kleinere Fenstergrößen prüfen.
- Sicherstellen, dass Menüs, Dialoge, Statusmeldungen und Statusleiste die gewählte Sprache konsistent verwenden.
- Aktive, ausgewählte, stummgeschaltete und aufnahmebereite Zustände mit ausreichendem Kontrast unterscheiden; nicht ausschließlich Farbe als Hinweis verwenden.
- Hochkontrast- und DPI-Skalierung unter Windows mit mindestens einem kleineren und einem hochauflösenden Display prüfen.

**Abnahmekriterien:**

- Bei ausgewählter deutscher oder englischer Sprache erscheinen alle zentralen Menü- und Statusbereiche in derselben Sprache.
- In einem festgelegten Referenzfenster werden zentrale Steuerelemente nicht abgeschnitten.
- Die Zustände „aktiv“, „Mute“, „Solo“ und „Aufnahmebereit“ sind auch ohne Farberkennung unterscheidbar.
- Die bestehenden Arbeitsabläufe sind nach der visuellen Anpassung weiterhin ohne zusätzliche Klicks erreichbar.

### 2. Klarer erster Start mit freiwilligem Setup

**Problem, das gelöst werden soll:** Beim ersten Start ist nicht sofort klar, ob man eine einzelne Datei bearbeiten oder ein Mehrspurprojekt beginnen sollte und ob zuerst Audioeinstellungen notwendig sind.

**Vorschlag:** Eine leichte Startseite oder ein einmaliger, überspringbarer Einstiegsdialog mit wenigen Aktionen:

- **Audiodatei bearbeiten** — Datei öffnen und in EditView starten.
- **Mehrspurprojekt erstellen** — leeres Projekt starten.
- **Projekt öffnen** — vorhandenes `.wbproj` laden.
- **Beispielprojekt öffnen** — sofern ein geeignetes, kleines Demo-Projekt bereitgestellt wird.

Audioausgabe und Sprache sollten als optionale Einrichtung angeboten werden. VST3-Scan, MIDI-Eingang und KI/MCP bleiben optionale Schritte und dürfen den Start ohne diese Komponenten nicht blockieren. Den Einstieg sollte man später erneut über **Hilfe** oder **Werkzeuge** aufrufen können.

**Abnahmekriterien:**

- Der Nutzer kann den Einstieg überspringen und direkt mit der Anwendung arbeiten.
- „Audiodatei bearbeiten“ führt unmittelbar zum Dateiauswahldialog und danach in die EditView.
- „Mehrspurprojekt erstellen“ öffnet ein neues Projekt, ohne vorherige Plugin- oder MIDI-Konfiguration zu verlangen.
- Nicht konfigurierte Audiogeräte werden verständlich angezeigt und können später geändert werden.
- Die Auswahl ist auf Deutsch und Englisch verfügbar.

### 3. Eine kurze erste Erfolgserfahrung

**Problem, das gelöst werden soll:** Dokumentation erklärt die Bedienung, aber ein direkt hörbares Beispiel vermittelt schneller, wie Timeline, Clips, Spursteuerungen und Export zusammenspielen.

**Vorschlag:** Ein kurzes, frei nutzbares Demo-Projekt mit wenigen Audiospuren und klarer Struktur bereitstellen. Es sollte beim Öffnen nicht automatisch laut abspielen. Eine kurze Begleitansicht kann zeigen, wie man den Mix startet, Spuren solo/mutet und einen Mix exportiert.

Das Projekt sollte klein bleiben, alle benötigten Medien enthalten und ohne installierte VST3-Plugins funktionieren. Falls eine Lizenzprüfung oder Wartung der Beispielmedien zu aufwendig ist, zunächst auf das Demo-Projekt verzichten und stattdessen eine leere Projektvorlage mit klaren Importhinweisen verwenden.

**Abnahmekriterien:**

- Das Beispielprojekt öffnet sich auf einer frischen Installation ohne fehlende Medien oder Plugins.
- Es lässt sich direkt abspielen und als WAV exportieren.
- Die Medien und Beispielinhalte haben eine nachvollziehbare, mit dem Projekt kompatible Lizenz.
- Das Projekt beansprucht nur wenig Speicherplatz und verändert keine Quelldateien außerhalb des Projektordners.

### 4. Leere Zustände und kontextbezogene Hinweise

**Problem, das gelöst werden soll:** Leere Seitenleisten oder eine leere Timeline zeigen nicht immer, was als Nächstes zu tun ist.

**Vorschläge:**

- In einer leeren EditView eine kurze Aktion „Audiodatei öffnen“ anbieten.
- In einer leeren MultitrackView Import per Öffnen/Drag-and-drop und das Anlegen einer Spur knapp erklären.
- Hinweise nach der ersten erfolgreichen Aktion zurücknehmen oder dauerhaft ausblendbar machen.
- Hilfetexte kontextbezogen und kurz halten; keine zusätzlichen dauerhaft sichtbaren Erklärungspanels hinzufügen.

**Abnahmekriterien:**

- Neue Nutzer finden aus einer leeren EditView und MultitrackView jeweils einen klaren nächsten Schritt.
- Hinweise verdecken keine Wellenform, Clips, Spursteuerungen oder Transportelemente.
- Hinweise sind lokalisierbar und mit Tastatur sowie Screenreader erreichbar, soweit die vorhandene UI-Technik dies unterstützt.

## Priorisierung und Umsetzung

| Priorität | Arbeitspaket | Erwarteter Nutzen | Aufwand |
|---|---|---|---|
| **P0** | Sprachkonsistenz, abgeschnittene Beschriftungen und UI-Zustände prüfen | Schneller sichtbarer Qualitätsgewinn; weniger Verwirrung | Niedrig bis mittel |
| **P1** | Leere Zustände und Startaktionen ergänzen | Nutzer wissen, wie sie beginnen | Mittel |
| **P1** | Überspringbarer Audio-/Spracheinstieg | Weniger Einrichtungsfriktion bei Erstnutzung | Mittel |
| **P2** | Kleines, lizenzgeprüftes Beispielprojekt | Erste hörbare Erfolgserfahrung | Mittel; inklusive Pflege |
| **P2** | DPI-, Kontrast- und Fenstergrößen-Polish | Bessere Lesbarkeit und professioneller Eindruck | Mittel |

## Nicht empfohlen als erster Schritt

- Eine Session-/Clip-Launch-Ansicht oder modulares Routing nach Vorbild umfangreicher DAWs.
- Zusätzliche Theme-Sammlungen, bevor Kontrast, Abstände und Sprachkonsistenz stimmen.
- Ein verpflichtender Setup-Assistent, der Plugin-Scan, MIDI oder KI/MCP voraussetzt.
- Dauerhaft sichtbare Hilfepanels, die Timeline- und Wellenformfläche verkleinern.

Diese Änderungen würden Komplexität und Wartungsaufwand erhöhen, ohne die ersten Nutzungsschritte so direkt zu verbessern wie die oben genannten Maßnahmen.

## Vorgeschlagene nächste Schritte

1. Aktuelle deutsche und englische Oberfläche mit gleicher Fenstergröße aufnehmen und den beobachteten Sprachmix verifizieren.
2. Kurze UI-Prüfliste für EditView, MultitrackView, leere Zustände, DPI-Skalierung und Kontrast erstellen.
3. Mit einem kleinen, klar abgegrenzten UI-Polish-Paket beginnen.
4. Startseite oder leere Zustände als separaten, testbaren Schritt implementieren.
5. Erst danach entscheiden, ob ein Demo-Projekt anhand Lizenz, Größe und Wartbarkeit sinnvoll ist.

## Erfolgsmessung

Die Verbesserung sollte nicht nur nach persönlichem Geschmack bewertet werden. Für einen kurzen Usability-Test können neue Nutzer ohne Anleitung gebeten werden:

1. Eine Audiodatei zu öffnen und in EditView einen Bereich auszuwählen.
2. Ein leeres Mehrspurprojekt zu erstellen und eine Datei zu importieren.
3. Einen Export zu finden und anzustoßen.

Beobachtet werden: Zeit bis zum ersten erfolgreichen Schritt, Fehlklicks, Rückfragen und ob die Nutzer zwischen EditView und MultitrackView unterscheiden können. Bereits wenige Tests mit frischen Nutzern zeigen, ob Startseite und visuelle Hierarchie tatsächlich helfen.

docs/UI-Onboarding-Verbesserungsbericht.txt