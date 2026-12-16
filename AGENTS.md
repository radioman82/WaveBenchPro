# Arbeitsweise bei Tests

- Terminal, vorhandene Test-CLI, xUnit und direkte UI-Automation bevorzugen.
- Maus, Tastatur, Fokus oder Desktop nur mit ausdrücklicher Zustimmung übernehmen. Interaktive Tests gesammelt anbieten und fehlende GUI-Abnahmen ausdrücklich dokumentieren.
- Exklusive Audiogeräte und erhebliche Last vorher ankündigen. Keine 60-Minuten-Tests ohne gesonderten Auftrag.

- Computer Use ist nach ausdrücklicher Betreiberanweisung für die jeweilige Aufgabe zulässig. Ohne eine solche Anweisung keine Fokus-, Maus-, Tastatur- oder Desktopübernahme. GUI-Logik weiterhin headless/über direkte Produktionspfade prüfen; fehlende visuelle Abnahme offen dokumentieren.
- Öffentliche Releases (Tags, GitHub-Releases, `BUILD.json`-Freigabe) erfolgen ausschließlich nach ausdrücklicher Freigabe durch den Betreiber.

# Verbindliche Definition of Done (Remote- & Release-Integrität)

- Zustände: `LOCAL_IMPLEMENTED` → `VERIFIED_LOCAL` → `COMMITTED` → `PUSHED_BRANCH` → `REMOTE_VERIFIED` → `MAIN_VERIFIED` (falls freigegeben). `RELEASE_VERIFIED` ausschließlich nach separater Release-Freigabe und Hash-Abgleich des heruntergeladenen Assets.
- Kein Zustand überspringen, keine Erfolgsmeldung ohne Nachweis. Unveröffentlichte Änderungen als `LOCAL_ONLY` bzw. `AWAITING_APPROVAL` kennzeichnen.
- Fehlende Remote-Nachweise (Commit-/Tree-SHA, Blob-Abgleich, frischer Checkout) sind als Blocker zu behandeln; Erfolg darf nicht aus Agententext abgeleitet werden.

# Verbindliche Bedienungsarchitektur und funktionale Konsistenz

- WaveBenchPro bleibt ein schlanker Audioeditor mit EditView und Multiview, keine überladene DAW. Vorhandene VST/VSTi-, MCP-, Aufnahme-, Speicher-, Konvertierungs- und Exportfunktionen erhalten.
- Vor jeder Änderung die betroffenen Produktionspfade, Aufrufer, Zustände, Datenmodelle, Historien und Ansichtsübergänge erfassen. Nicht isoliert Symptome reparieren.
- Jeder fachliche Befehl besitzt eine eindeutige Semantik und einen gemeinsamen Ausführungspfad pro fachlichem Kontext. Menü, Toolbar, Kontextmenü, Tastatur, Maus und MCP dürfen keine widersprüchlichen Parallelimplementierungen enthalten. Kontextabhängige Unterschiede ausdrücklich spezifizieren; keine künstliche Gleichsetzung von Sample- und Clipbearbeitung.
- Gemeinsame Verfügbarkeitsprüfung (z.B. WPF ICommand/CanExecute) für Auswahl, Fokus, aktive Ansicht, Zielobjekt, Zwischenablage, Wiedergabe, Aufnahme, Hintergrundoperationen und Historie. Unzulässige Befehle dürfen keine versteckten Änderungen verursachen. Kontextmenü-Ziel und Einfügeposition eindeutig bestimmen.
- Tastenkombinationen exakt und konfliktfrei auswerten; ein Eingabeereignis löst höchstens einen fachlichen Befehl aus. Texteingabe und native Navigation respektieren.
- Jede reversible Mutation als atomaren Historieneintrag behandeln: Vorbereitung, Validierung, Ausführung, Synchronisierung, Undo, Redo. Fehler/Abbruch ohne Teiländerungen; neue Mutation nach Undo invalidiert den passenden Redo-Zweig. Audio- und Projekthistorie dürfen getrennt bleiben, ihre Übergänge müssen eindeutig und getestet sein.
- EditView/Multiview: Zielclip, Quelldokument, Auswahl, Cursor, Zoom, Projektposition und Änderungsstatus konsistent halten. Änderungen an gemeinsam genutzten Quellen, Kopien und Clip-Instanzen explizit regeln; keine unbeabsichtigte Änderung anderer Clips. Ansichtswechsel ohne Bearbeitung darf Audio und Projekt nicht verändern.
- Nach Mutation, Undo/Redo, Laden und Ansichtswechsel alle betroffenen Anzeigen, Befehlszustände, Wiedergabedaten und Speicherzustände synchronisieren. Keine unbeabsichtigte Klangänderung; Audioformat, Pegel, Routing, Effekte, Tempo und Pluginzustände berücksichtigen.
- Alternative Bedienwege nur bei erkennbarem Nutzen; keine zusätzlichen Symbole, Menüs oder Fenster ohne Begründung. Bestehende Funktionen nicht stillschweigend entfernen.
- Vor Implementierung Funktions-, Workflow-, Zustands- und Testmatrix in docs pflegen. Jede Funktion mit Ziel, Vorbedingungen, Bedienwegen, Auswirkung, Gegenoperation, Fehlerfällen, Persistenz und Testnachweis dokumentieren. Unklare Produktentscheidungen markieren statt raten.
- Tests müssen echte Produktionspfade abdecken, nicht nur nachgebildete Logik. Positive/negative Fälle, alternative Bedienwege, Ansichtswechsel, Undo/Redo, Abbruch, Speichern/Laden und Regressionen prüfen. Bestehende Test- und Freigaberegeln oben bleiben uneingeschränkt gültig. Kompilierung allein genügt nicht; fehlende GUI-Abnahme offen ausweisen.

# Zielpfad für fertige Test-EXE

- Fertige ausführbare Test-Builds (`WaveBenchPro.exe` samt Begleitdateien) immer nach `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test` kopieren/ablegen.
- Fertige Projektdateien (`.wbproj`, zugehörige `.assets`-Ordner und Mixdowns) in `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\Projekte` ablegen.
