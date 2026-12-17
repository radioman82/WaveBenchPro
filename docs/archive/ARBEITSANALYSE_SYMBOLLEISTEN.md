# Bestandsaufnahme: Symbolleisten und sichtbare Bedienelemente

Stand: 16.12.2026 · Phase A

MainWindow.xaml enthält 40 deklarierte Button-/ToggleButton-Elemente im ganzen Fenster, einschließlich Ansichtsbuttons. Die obere Leiste bündelt:

- EditView / MultitrackView
- Anfang, Ende, Stopp, Pause, Wiedergabe, Aufnahme, Loop
- Zeitposition und Stereo-Pegelmeter
- MIDI-Eingang
- Hell-/Dunkel-Theme und Sichtbarkeit des VST-Browsers

Die Ansichtsbuttons bleiben nach bisherigem Produktwunsch erhalten. Viele Symbole sind Unicode-Zeichen statt eines gemeinsamen Iconsets. Tooltips erklären einige Aktionen, aber zugängliche Namen und Darstellung bei DPI sind gesondert zu prüfen.

Projekt- und Dateiliste haben Plus/Minus; Spuren besitzen Hinzufügen/Entfernen und Zoomsteuerung; Spurköpfe haben S/M/R und FX; der Browser hat Suche, Kategorien und Auswahl-/Dragpfade. Plus/Minus ist visuell ähnlich, bewirkt aber je Bereich anderes. Track-S/M/R müssen direkt im Spurkopf bleiben und ihren Zustand klar anzeigen. Zoom darf nicht mit Spurzahlaktionen verwechselt werden.

Abnahmepunkte: sinnvolle AccessibleName/Tooltips, konsistente Symbolgröße, Zustandsfeedback für ToggleButtons, Zoom optisch von Hinzufügen/Entfernen trennen, Toolbar- und Menüaktionen synchronisieren. Keine Leistenänderung in Phase A.
