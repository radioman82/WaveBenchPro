# Bedienkorrekturen und Master-FX-Vorschau – lokaler Testbuild, 11.12.2026

Status: LOCAL_ONLY / VERIFIED_LOCAL, keine öffentliche Release-Freigabe.

## Änderungen

- **Spurkopf auswählen → Entf** entfernt diese Spur über denselben bestätigten und
  rückgängig machbaren Produktionspfad wie der Minusknopf. Clip-/Bereichsauswahl bleibt
  ein anderes Löschziel. Entf während der Texteingabe bearbeitet weiterhin den Text.
- **Dateien + / −** besitzen ausdrückliche Befehle für beide Ansichten. Im Mehrspurmodus
  öffnet + den Sampledialog und importiert in die gewählte Audiospur bzw. neue Spuren.
  Das neue Medium wird ausgewählt. Minus ist ohne ausgewählten Dateieintrag deaktiviert.
  Verwendete Medien verlangen Bestätigung; die bestehende Speicherabfrage erfolgt vor
  Projektänderungen. Erst werden Platzierungen entfernt, dann der Listeneintrag geschlossen.
  Originaldateien bleiben erhalten. Undo bringt auch benötigte Dateieinträge zurück.
  Im EditView bleiben Dateiöffnen/-schließen die entsprechenden Aktionen.
- **Pegelanzeige** von maximal 300 auf 450 Pixel verbreitert (+50 % bei ausreichendem Platz).
  Bei schmaleren Fenstern passt sie sich der verfügbaren Breite an.
- Instrument- und aktive FX-Spurknöpfe behalten ihre dunkelblauen/violetten Flächen,
  bekommen aber **weiße Schrift**.
- **Bearbeiten → Einstellungen** enthält jetzt auch die beiden vorhandenen Befehle
  zum Scannen von VST3-Effekten und VST3-Instrumenten. Der gewählte Scan wird nach dem
  Speichern/Schließen der Einstellungen gestartet. Die Befehle im Menü Effekte bleiben verfügbar.
- Der deaktivierte, funktionslose Menüplatzhalter **Fenster** wurde entfernt.
- **Master FX → VST-Effekt → Live ▶** ist mit der Vorschau verbunden. Der geöffnete
  Effekt verarbeitet eine Schleife des Spur-Mixes ab Cursor bzw. Auswahl, begrenzt
  auf 30 Sekunden. Track-Mischung einschließlich Gain/Pan/Mute/Solo und Spureffekten
  bleibt wirksam; die Masterkette wird für diese Vorschau des einzelnen geöffneten
  Effekts nicht doppelt angewendet. Pluginregler wirken auf die laufende Vorschau.
  Das Schließen des Pluginfensters stoppt und entsorgt die Vorschauausgabe.
  Ohne vorhandene Audioclips bzw. bei Cursor hinter dem Audio erscheint ein Hinweis.
- Die spätere Klärung **Audiospur / Audio importieren** steht als **U17** in
  [TODO-und-Testabnahme.md](TODO-und-Testabnahme.md). Diese Menütexte wurden auf ausdrücklichen
  Wunsch bisher nicht umbenannt oder zusammengelegt.

## Nachweise

- 579/579 Editor-xUnit-Tests bestanden. Neue Fälle prüfen das exakte Spur-Löschziel,
  Abgrenzung von Clip-/Programmauswahl, lesbare Instrument-/FX-Beschriftung und die
  Master-Vorschauquelle ohne doppelte Masterverarbeitung, Mute, Cursor und Zeitbegrenzung.
- Tatsächliches MainWindow auf privatem Desktop: Dateien-Plus importiert/selektiert,
  Minus-Abbruch verändert nichts, bestätigtes Entfernen schließt Liste/Platzierungen,
  Originalbytes bleiben gleich, Undo stellt Medium und Projektplatzierungen wieder her.
- Tatsächliche WPF-Spurkopf-Mausroute und Entf-Tastenroute: ausgewählte leere Spur
  entfernt. Entf im Namenseditor entfernt keine Spur. Gemeinsamer Entfernungspfad
  für belegte Spuren mit Abbruch/Bestätigung/Undo separat ausgeführt.
- MainWindow bei 1400, 1180 und 1100 Pixeln gerendert. 450-Pixel-Pegelfeld bei 1400;
  MIDI-Auswahl und Browserknopf überlappen bei geringeren Breiten nicht.
- Tatsächliches Einstellungsfenster: beide Scanbefehle sichtbar; Abbrechen startet
  keinen Scan. Kein aufwendiger Neuscan der gesamten Plugininstallation als Test.
- **TAL-Reverb-4** über tatsächliches Master-FX-Fenster und Pluginfenster geöffnet,
  Live-Schaltfläche betätigt, native Audiobearbeitung liefert ein messbares Signal an
  die Speicherausgabe; Schließen stoppt und gibt die Ausgabe frei. Kein Audiogerät verwendet.
- Startup-Wiederherstellungsangebote auf dem privaten Prüfdesktop wurden mit der
  unveränderten Standardwahl „Später“ geschlossen. Keine Benutzerwiederherstellung verworfen.

Die Prüfung übernimmt weder Maus/Tastatur/Fokus noch Desktop des Anwenders. Ein
physischer Hör-/Hardwaretest, reale DPI-Wechsel und der vollständige manuelle
Bedienungsrundgang stehen weiterhin aus.

Interne Nachweise unter `.tooling/track-delete-meter-20261211`: `workflow-production.log`,
`test-results/ui-final.trx`, `multitrack-1400.png`, `multitrack-1180.png`, `multitrack-1100.png`,
`copied-build.json`, `installed-smoke.json`. Installierte EXEs separat per MCP-Start geprüft;
SHA-256 und Quellhashes stehen im lokalen `BUILD.json` neben der Test-EXE.

Ziel: `C:\Users\fred\Desktop\WaveBench Pro v0.4 Test\WaveBenchPro.exe` samt Begleitdateien.
Keine Commits, Pushes, Tags oder öffentliche Releases durch diesen Auftrag.
