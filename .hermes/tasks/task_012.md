# Task 012 — UI & UX Feinschliff (5 Punkte nach Anwender-Feedback)

**Assigned to:** Hermes  
**Assigned by:** Antigravity  
**Priority:** P1 (Wichtiges Anwender-Feedback zur Bedienung)  
**Status:** pending  
**Erstellt:** 2026-11-28  
**Basis-Branch:** `release/v0.4-candidate` in `D:\develop\WellenEditor`  

---

## Übersicht & Anwender-Feedback

Im Praxistest sind 5 konkrete Punkte an der Oberfläche und Bedienung aufgefallen, die in diesem Task gelöst werden:

1. **Volume- & Pan-Regler Auflösung („nicht smooth genug“)**
2. **Zoom-Anker auf Auswahl + Horizontale Scrollleiste für die Wellenform**
3. **Wellenform-Darstellung feiner & geglättet statt grober 1px-Balken**
4. **Spur-Löschkreuz in der Mehrspur-Ansicht vergrößern**
5. **VST-Parameterpanel: Keine Text-Abschneidung, passende Steuerelemente (Toggles/Dropdowns)**

---

## Detaillierte Anforderungen & Lösungswege

### 1. Volume- und Pan-Regler stufenlos & smooth
* **Problem:** In Maximierter / Vollbildansicht lassen sich Lautstärke und Pan nur sprunghaft verstellen.
* **Dateien:** `RotaryKnob.cs`, `MainWindow.xaml`
* **Lösung:**
  - `RotaryKnob.cs`: Die Maus-Empfindlichkeit `(dragOrigin.Y - p.Y + p.X - dragOrigin.X) / 150` ist zu grob (150 px überstreicht den gesamten Bereich). Erhöhe den Teiler auf z.B. `350` bis `400` für seidenweiche Kontrolle. Unterstützung für Shift/Strg als Feinjustierung (`fine = 0.1` bzw. `0.02`).
  - `MainWindow.xaml` (Zeilen 423–424, Sliders in der Track-Liste): `SmallChange="0.01"`, `LargeChange="0.05"` setzen, kein hartes Springen.

### 2. Zoom-Anker auf Markierung & Horizontale Scrollleiste
* **Problem:** Wenn ein Stück eines Samples markiert ist und horizontal gezoomt wird, wandert die Markierung aus dem Sichtfeld, weil starr um die Mitte des Viewports gezoomt wird (`WaveformView.cs:339`). Außerdem fehlt eine Scrollleiste unten zum Navigieren bei hohem Zoom.
* **Dateien:** `WaveformView.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`
* **Lösung:**
  - **Zoom-Anker:** In `WaveformView.cs:Zoom(factor)` den Anker bevorzugt auf das Zentrum der aktuellen Auswahl (bzw. Cursor-Position) legen, falls vorhanden:
    ```csharp
    var anchor = GetSelection() is { } sel
        ? (sel.StartSample + sel.EndSample) / 2
        : (selectionStart ?? (viewportStart + viewportFrames / 2));
    ```
    Dadurch bleibt der markierte Bereich beim Hinein- und Herauszoomen immer stabil im Blick.
  - **Horizontale Scrollleiste:** Unter der `WaveformView` in `MainWindow.xaml` eine horizontale `ScrollBar` (oder `WaveformScrollBar`) anbinden. Wenn `viewportFrames < FrameCount`, spiegelt die ScrollBar `viewportStart`, `viewportFrames` und `FrameCount` wider und erlaubt das bequeme Hin- und Herschieben per Maus.

### 3. Wellenform feiner zeichnen
* **Problem:** Bei Zoom werden getrennte, grobe 1px-Vertikalbalken gezeichnet (`WaveformView.cs:406-439`).
* **Dateien:** `WaveformView.cs`
* **Lösung:**
  - Wenn `framesPerPixel <= 8` (Detailansicht), die Wellenform nicht als isolierte 1px-Senkrechten zeichnen, sondern als verbundene Polyline / Pfad (oben und unten) mit Anti-Aliasing (`RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified)`). Bei extremem Zoom (`framesPerPixel <= 2`) zusätzlich die Abtastpunkte (Samples) als kleine dezente Punkte hervorheben.

### 4. Spur-Löschkreuz vergrößern
* **Problem:** Das "×" zum Löschen einer Spur im Multitrack-Spurkopf ist sehr klein (`Width = 20`, Default-Höhe) und schwer zu treffen.
* **Datei:** `SequencerView.cs` (Zeile 136)
* **Lösung:**
  - `remove`-Button vergrößern: z.B. `Width = 28`, `Height = 24`, `FontSize = 14`, `FontWeight = FontWeights.Bold`, `Cursor = Cursors.Hand`.
  - Bei MouseOver deutlicher Highlight-Zustand (z.B. Hintergrund dunkles Rot `#44AA3333`, Text kräftiges Hellrot).

### 5. VST-Parameterpanel im Plugin-Dialog
* **Problem:** Im rechten Bereich von `VstPluginDialog.cs` werden Parameter-Beschreibungen und Werte am rechten Rand abgeschnitten (feste Spaltenbreite 340 px). Zudem sind alle Parameter Schieberegler, auch wenn es sich um Schalter oder diskrete Optionen handelt.
* **Datei:** `VstPluginDialog.cs`
* **Lösung:**
  - **Breite & Layout:** Rechte Spalte vergrößern (z.B. `MinWidth = 420`, Default `460`), `GridSplitter` aktiv nutzen, Labels und Werte erhalten ausreichend Platz (`TextTrimming = CharacterEllipsis` + `ToolTip = param.Title` bei langen Namen).
  - **Sinnvolle Steuerelemente:**
    - Wenn ein Parameter ein 2-Stufen-Schalter ist (`param.StepCount == 1` oder Boolean/Bypass/On/Off): Verwende eine saubere `CheckBox` oder `ToggleButton` ("Ein" / "Aus") statt eines Sliders.
    - Wenn ein Parameter diskrete Stufen hat (`param.StepCount > 1 && param.StepCount <= 12`): Verwende eine `ComboBox` oder Step-Buttons mit den Anzeigetexten.
    - Kontinuierliche Werte: Bleiben Slider mit präziser Wertanzeige daneben.

---

## Akzeptanzkriterien & Tests

1. `dotnet build -c Release` kompiliert ohne Warnungen/Fehler.
2. `dotnet test tests\WellenEditor.Tests\WellenEditor.Tests.csproj -c Release --no-restore` → alle 324 Tests bleiben grün.
3. Manuelle Überprüfbarkeit der 5 Punkte in der GUI.
4. Git Commit auf `release/v0.4-candidate`.
5. Ergebnisbericht in `.hermes\results\result_012.md`.
6. `.hermes\status.json` auf `state: review` setzen.
