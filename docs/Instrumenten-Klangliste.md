# Eigene Instrumentenklänge

Im VST-Instrumentenfenster gibt es die Zeile **Eigene Klänge**. Sie ist eine persönliche Auswahl gespeicherter Instrumentenzustände und ersetzt den Factory-Browser des Plugins nicht.

1. Im Instrument, zum Beispiel HALion Sonic, den gewünschten Sound laden.
2. Neben der Liste einen Namen eingeben und **Klang merken** anklicken.
3. Den Klang später aus der Liste auswählen. Er wird geladen; mit **Bei Auswahl vorhören** startet dabei das gewählte WaveBench-Notenmuster. Der vorhandene Vorhören/Stopp-Knopf beendet es.
4. Bei ausgeschaltetem automatischen Vorhören wird der Sound geladen und kann direkt per MIDI-Keyboard gespielt werden.

**Laden** lädt auch den bereits ausgewählten Eintrag erneut, zum Beispiel wenn du Regler im Plugin verändert hast und zum gemerkten Klang zurückkehren möchtest.

**Importieren…** fügt eine einzelne passende `.vstpreset`-Datei hinzu. `.vstsound`-Container werden weiterhin im HALion-Browser geladen. Danach kann ihr gewählter Klang mit **Klang merken** in die persönliche Liste aufgenommen werden.

**Umbenennen** verwendet den Namen aus dem Textfeld. **Entfernen** entfernt den gewählten Listeneintrag; ein bereits gespeichertes Projekt behält seine eigene Kopie des Instrumentenzustands. Gleiche Namen beim Merken bekommen einen Zusatz, sodass vorhandene Klänge erhalten bleiben. Die Anfangsbuchstaben im Auswahlfeld helfen beim Suchen.

Ein HALion-Eintrag enthält den vollständigen Instrumentenzustand, einschließlich belegter Slots. Das Umschalten lädt diesen Zustand. Die benötigten Plugins und Sound-Bibliotheken müssen weiterhin installiert sein; Samples und Lizenzen werden nicht kopiert.

## Speicherung

Die Liste liegt pro Instrumentenklasse unter `%LOCALAPPDATA%\WaveBenchPro\InstrumentPresets`. Namen und Prüfsummen stehen in einem atomar ersetzten Katalog, die Zustände in separaten Dateien. Beschädigte Daten und Presets anderer Instrumente werden vor dem Laden abgelehnt. Die Zustandsgröße entspricht dem bestehenden Projektlimit. Scheitert ein Plugin beim Umschalten, versucht WaveBench, den vorherigen Klang wiederherzustellen.

## Prüfung

527 Editor-Tests und 19 MCP-Tests bestanden. Die neue Liste wurde über ihre tatsächlichen WPF-Schaltflächen ohne Fenster, Maus oder Fokusübernahme geprüft: merken, auswählen, automatisches Vorhören ein-/ausschalten, umbenennen, entfernen und erneut laden. Zusätzlich wurden Dateifehler, beschädigte Daten, Plugin-Zuordnung und Wiederherstellung nach fehlgeschlagenem Klangwechsel geprüft.

Ein separater Test mit dem gespeicherten HALion-Sonic-Projektklang des Betreibers lud den Sound vor und nach dem Durchlauf durch die Liste in jeweils eine frische native Instanz. Beide erzeugten auf MIDI-Kanal 1 einen Peak von etwa 0,19644. Dabei wurden weder ein Audiogerät noch ein Plugin-Fenster geöffnet. Eine Bedien- und Hörabnahme der neuen Liste durch den Betreiber steht aus.
