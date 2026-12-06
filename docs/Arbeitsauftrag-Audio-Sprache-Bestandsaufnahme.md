# Audio- und Sprachbearbeitung: Bestandsaufnahme

> **Historische Erstinventur, nicht der aktuelle Status.** Die nachfolgenden
> Aussagen zu fehlender Clipkopie, Undo und Tempo-Dialog stammen vom Anfang der
> Arbeit. Seitdem wurden Teilfunktionen implementiert und geprüft. Maßgeblich
> für den Stand vom 06.12.2026 sind die vollständige aktuelle
> [A01–A19-Matrix und To-do-/Testliste](TODO-und-Testabnahme.md) sowie der
> [Clip-Ablauf](ClipWorkflow.md). 437 Editor-Tests bestehen; das Trennen gerenderten
> VSTi-Audios ist vom Nutzer bestätigt. Eine vollständige Produktabnahme ist offen.

Basis: `3dcac9035fed45637a1a0edae82f7a10482a43a5`, Arbeitsauftrag vom 05.12.2026. Diese erste Inventur ist keine Abnahme; ein Teil der vorhandenen Funktionen muss noch gegen Produktionspfade und Tests geprüft werden. Keine Hardware- oder GUI-Abnahme erfolgt.

| ID | Vorläufiger Status | Hinweise und Nachweis |
|---|---|---|
| A01 | Teilweise | `SequencerView.cs`, `MultitrackProject.cs`: Clips und Quellen vorhanden; vollständiger EditView-Rückweg mit Identität zu prüfen. |
| A02 | Teilweise | `MainWindow.xaml.cs`, `NativeEffects.cs`: EditView-Effekte vorhanden; Übernahme/Verwerfen in Projekt zu prüfen. |
| A03 | Teilweise | `ProjectStorage.cs`: Asset-Speicherung vorhanden; clipbezogenes Copy-on-write und Ripple nicht nachgewiesen. |
| A04 | Teilweise | Projektzustand in `MultitrackProject.cs`, `ProjectStorage.cs`; projektweite Undo-Transaktion und Konflikte offen. |
| A05 | Teilweise | `SequencerView.cs`: Clipoperationen vorhanden; vollständige Bereichsbearbeitung und Ripple offen. |
| A06 | Teilweise | `SequencerView.cs`, `ProjectFileFormat.cs`: Beatpositionierung vorhanden; Quelloffset/Trim noch nicht vollständig unterstützt. |
| A07 | Teilweise | Spur-/Clipfunktionen vorhanden; vollständiges projektweites Undo/Redo nicht nachgewiesen. |
| A08 | Teilweise | `RecordingEngine.cs`, `MainWindow.xaml.cs`: Aufnahme vorhanden; Overdub, Pause und Recovery gesondert prüfen. |
| A09 | Teilweise | `ProjectStorage.cs`, `ProjectRecovery.cs`: Projektpersistenz, Relink und Recovery vorhanden; Einzeldateien/Aufnahmejournal offen. |
| A10 | Teilweise | `SequencerView.cs`, `WaveformView.cs`, `MultitrackProject.cs`: Zoom, Darstellung und Marker; Umfang und Erhaltung zu prüfen. |
| A11 | Teilweise | `MultitrackProject.cs`: Clip-Gain und Fades sowie Track-Gain/Pan; Hüllkurve, Ducking und Crossfades offen. |
| A12 | Teilweise | `TrackEffects.cs`, `BlockMixdownRenderer.cs`, `MultitrackWaveProvider.cs`: Effektketten vorhanden; Master-/Track-VST-Parität und Fehlerverhalten prüfen. |
| A13 | Teilweise | `NativeEffects.cs`: EQ, Filter, Kompressor und Limiter vorhanden; Sprachrestauration und LUFS prüfen. |
| A14 | Teilweise | `AudioDocument.cs`, `ExportDialog.cs`: mehrere Formate vorhanden; Beta-Einschränkungen, Exporte und Dither prüfen. |
| A15 | Teilweise | Bestehende Menüs und MCP vorhanden; gemeinsame Undo-/Speicherregeln für alle Operationen prüfen. |
| A16 | Teilweise | `BlockStretchSource.cs`, `MultitrackWaveProvider.cs`, `MultitrackProject.cs`: WSOLA und DurationScale vorhanden; Import nahm Dateinamen bisher als verlässlich an. |
| A17 | Teilweise | `LoopAnalyzer.cs`, `MainWindow.xaml.cs`: Analyse vorhanden; clipbezogener Tempo-Dialog, Preview und persistente Metadaten offen. |
| A18 | Teilweise | Downbeat-Analyse vorhanden; getrennte Ausrichtung und Playback-/Export-Parität nachweisen. |
| A19 | Fehlend/ungeprüft | Editierbare Warp-Marker und Qualitätsmodi nicht nachgewiesen. |

Test-IDs T01–T04 und TS01–TS03 bleiben offen, bis die jeweiligen Verfahren und Ergebnisse dokumentiert sind. Die Testregel verbietet Computer Use und Fokusübernahme; 60-Minuten-Tests erfordern einen gesonderten Auftrag.

## Lokaler Arbeitsstand (noch nicht abgenommen)

- A16: Ein Clip wird nicht mehr allein aufgrund einer Zahl im Dateinamen automatisch gedehnt; eine Projekt-BPM-Änderung verschiebt oder dehnt bestehende Audioclips nicht mehr. Explizite Anpassung ist als interne Methode vorhanden, aber noch nicht als vollständiger Dialog mit Undo und gespeicherten Tempo-Metadaten zugänglich.
- A12: Der WAV-Mixdown verwendet bei Master-VSTs die vollständige Effektkette in der eingestellten Reihenfolge. Zwei automatisierte Tests mit nichtkommutativer Test-Effektkette decken die Reihenfolge ab. In der bisherigen Wiedergabe werden aktive Master-VSTs weiterhin nicht unterstützt; sie werden nun ausdrücklich abgelehnt statt still ignoriert. Tests mit echten Plugins und Playback/Export-Vergleich stehen aus.
- Locked Restore und 411 Release-Tests liefen erfolgreich. Die Testanzahl allein ist kein Nachweis der fehlenden Funktionen oder der Windows-Hardwareabnahme.

## Bedienprüfung durch den Nutzer, 06.12.2026

- Cursor, Ton und Aussteuerungsanzeige wurden vom Nutzer als synchron bestätigt.
- Enter übernimmt eine BPM-Eingabe unmittelbar; dabei ändert sich das Raster,
  nicht die Audio-Originallänge (Nutzer bestätigt).
- Nacharbeit Organizer: „Entfernen“ in Mehrspur entfernt jetzt auch alle
  Platzierungen des gewählten Dokuments im Projekt. Andere Quellen und
  Spureinstellungen bleiben erhalten; leere Spuren bleiben als Spur erhalten.
  Die Originaldatei wird nicht gelöscht. 413 Regressionstests bestanden.
  Sichtprüfung dieser letzten Nacharbeit steht aus.
