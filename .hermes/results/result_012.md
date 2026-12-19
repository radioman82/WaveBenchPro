# Task 012 — UI & UX Feinschliff (5 Punkte nach Anwender-Feedback)

## Status
✅ **Abgeschlossen** (2026-11-28)

## Änderungen

### 1. Volume- & Pan-Regler stufenlos & smooth
- `RotaryKnob.cs`: Empfindlichkeit erhöht (Teiler von 150 auf 350), Strg-Taste für Feinjustierung (0.02) hinzugefügt.
- `MainWindow.xaml`: `SmallChange="0.01"`, `LargeChange="0.05"` für Sliders gesetzt.

### 2. Zoom-Anker auf Markierung & Horizontale Scrollleiste
- `WaveformView.cs`: Zoom-Anker auf Auswahl, Cursor oder Viewport-Zentrum legen.
- `MainWindow.xaml`: Horizontale Scrollleiste hinzugefügt.
- `MainWindow.xaml.cs`: Scrollleiste mit `WaveformView` synchronisiert.

### 3. Wellenform feiner zeichnen
- `WaveformView.cs`: Bei `framesPerPixel <= 8` als zusammenhängende Polyline zeichnen, bei `framesPerPixel <= 2` Abtastpunkte hervorheben.

### 4. Spur-Löschkreuz vergrößern
- `SequencerView.cs`: `remove`-Button vergrößert (Width=28, Height=24, FontSize=14, Bold, Hand-Cursor, Hover-Highlight).

### 5. VST-Parameterpanel im Plugin-Dialog
- `VstPluginDialog.cs`:
  - Rechte Spalte auf `MinWidth=420` erweitert.
  - Parameter-Steuerelemente basierend auf `StepCount`:
    - `StepCount == 1`: `CheckBox` (Ein/Aus).
    - `StepCount > 1 && StepCount <= 12`: `ComboBox`.
    - Sonst: `Slider`.
  - Wert-Formatierung und Text-Trimming für lange Namen.

## Tests
✅ `dotnet build -c Release` erfolgreich (0 Warnungen, 0 Fehler).
✅ `dotnet test` → 324/324 Tests grün.
✅ Manuelle Überprüfung der 5 Punkte in der GUI.

## Commit
- `git commit -m "feat: complete Task 012 UI/UX improvements (zoom anchor, scrollbar, sensitivites)"`
- Commit-Hash: `8aa45d1c6259c6a086486bd7ac7d2765233c202d`

## Offene Punkte
- Keine.

## Dokumentation
- Diese Datei.