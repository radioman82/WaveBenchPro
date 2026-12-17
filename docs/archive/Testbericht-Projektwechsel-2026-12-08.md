# WaveBench Pro: Projektwechsel und Wiedergabe

Stand: 8. Dezember 2026

## Umgesetzte Korrekturen

- Das Stoppen der Mehrspur-Wiedergabe setzt das Projekt nicht mehr als geändert. Die aktualisierte Abspielposition ist ein Transportzustand und löst beim Projektwechsel keinen Speicherdialog mehr aus.
- Nach dem Aktualisieren der Projektliste wird genau der Eintrag des in der Mehrspuransicht geladenen Projekts ausgewählt. Die alte Markierung wird durch das Ersetzen der Listeneinträge verworfen.

## Automatisierte Prüfung

- `WellenEditor.Tests`: 462 bestanden, 0 fehlgeschlagen, 0 übersprungen.
- Beim Testlauf erschienen zwei vorhandene xUnit-Analyzer-Warnungen in `P001E1TransactionTests.cs` und `TrackEffectsTests.cs`.

## Noch ausstehende manuelle GUI-Tests

1. Drei Projekte in der linken Projektliste öffnen. Nach jedem Wechsel darf nur das aktuell in der Mehrspuransicht geladene Projekt markiert sein; die vorherige Markierung muss verschwinden.
2. Ein Projekt abspielen, die Wiedergabe stoppen und direkt ein anderes Projekt öffnen. Ohne weitere Änderung darf kein Speicherdialog erscheinen.
3. Ein Projekt abspielen und während der Wiedergabe ein anderes Projekt öffnen. Das automatische Beenden der Wiedergabe beim Wechsel darf ebenfalls keinen Speicherdialog auslösen.
4. In einem Projekt tatsächlich einen Clip verschieben oder eine Spur ändern und anschließend wechseln. Hier muss weiterhin die Nachfrage zum Speichern erscheinen.
5. Den Speicherdialog mit „Speichern“ und „Verwerfen“ durchspielen und jeweils prüfen, dass das Zielprojekt korrekt geladen wird.

Diese GUI-Prüfungen wurden in dieser Änderung nicht ausgeführt. Es wurde keine neue Test-EXE erstellt oder in den Desktop-Testordner kopiert.
