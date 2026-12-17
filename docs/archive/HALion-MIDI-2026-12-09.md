# HALion: MIDI und Vorhören

## Anlass

HALion Sonic konnte einen importierten Klang über die eigene Bildschirmklaviatur hörbar spielen. Externes MIDI und die WaveBench-Muster-Vorschau blieben stumm. Die Meldung über fehlendes Kit/Preset war dafür keine verlässliche Diagnose.

## Korrekturen

- Der eigene Mehrfachausgang-Host verwendete ein falsches VST3-Eventformat: 40 statt 48 Bytes, Notendaten ab Byte 20 statt ab Byte 24. Auf Windows x64 ist die SDK-Union wegen ihrer Pointer-/Double-Member auf 8 Bytes ausgerichtet. MIDI-Kanal, Tonhöhe und Anschlag wurden dadurch am falschen Offset gelesen.
- Note-Off hat im SDK ein anderes Layout als Note-On. Beide Nachrichten werden jetzt passend aufgebaut. Offline-Notenenden behalten die zugehörige Note-ID; Ereignisse werden nach ihrer Position im Audioblock sortiert.
- Mehrfachausgang-Instrumente speichern und laden nun Komponenten- und Controllerzustand im bestehenden `V3ST`-v1-Format. Die Übernahme vom Plugin-Fenster zur spielbaren Spur erhält dadurch den geladenen Sound.
- Die Live-Spur unterstützt denselben Mehrfachausgang-Host wie das Plugin-Fenster. Aufnahmeabschluss sichert dessen Zustand ebenfalls. Zustandsfehler werden beim Scharfschalten angezeigt.
- Die Stille-Meldung verweist auf Sound und MIDI-Eingang, ohne einen fehlenden Klang als Ursache zu behaupten.

SDK-Referenz: [VST3 Event und NoteOn/NoteOff](https://github.com/steinbergmedia/vst3_pluginterfaces/blob/master/vst/ivstevents.h), [Windows-Ausrichtung](https://github.com/steinbergmedia/vst3_pluginterfaces/blob/master/base/falignpush.h). Das Zustandsformat ist kompatibel mit der verwendeten NAudio.Vst3-Version 3.3.0.

## Nachweise und Grenzen

Die beiden neuen ABI-Prüfungen scheiterten vor der Korrektur: Größe 40 statt 48, MIDI-Kanal 0 statt 3. Danach bestanden sie. Zusätzliche Prüfungen rufen die produktive Eventliste über ihre native COM-Schnittstelle auf und lesen die SDK-Offsets für Note-On/Off und verschiedene Kanäle. Zustandsprüfungen decken das Format, beschädigte Längen und Streamzugriffe mit optionalen Zeigern ab.

517 Editor-Tests und 19 MCP-Tests bestanden. Der separate native Test mit der lokal installierten HALion-Sonic-Version prüfte 16 Audioausgänge, einen MIDI-Eingang, Zustandssicherung und Laden in eine zweite Instanz sowie MIDI-Verarbeitung ohne Fenster und Audiogerät. Die gesicherte Komponente enthielt 51.787 Bytes, der Controller 5.014 Bytes.

In dieser frischen Instanz war kein Klang geladen; der gemessene Audio-Peak war deshalb 0. Das ist **kein Nachweis hörbarer MIDI-Wiedergabe mit einem geladenen Preset**. Der vom Betreiber genannte Ordner enthält `.vstsound`-Bibliotheken, keine exportierte einzelne `.vstpreset`-Datei. Eine visuelle/akustische Abnahme mit seinem importierten Sound und physischem MIDI-Keyboard steht aus. Maus, Tastatur und Fokus wurden nicht übernommen; die installierten Bibliotheken wurden nicht verändert.

## Prüfung mit dem Test-Build

1. Die bisherige WaveBench-Version schließen und die Test-EXE starten.
2. HALion Sonic hinzufügen und den zuvor über seine Bildschirmklaviatur hörbaren Klang laden. Für die Muster-Vorschau den Slot auf den ersten MIDI-Port und Kanal 1 stellen.
3. WaveBench-Muster-Vorschau sowie das gewählte MIDI-Keyboard ausprobieren.
4. Instrument in die Spur übernehmen, MIDI aufnehmen, Projekt unter neuem Namen speichern und nach erneutem Öffnen denselben Klang prüfen.

Quellstand und Test-Build sind separat vom öffentlichen Release zu behandeln. Dieser Auftrag erstellt kein neues öffentliches Release und verschiebt kein Release-Tag.
