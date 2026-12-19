# Task 012B — Bugfix & Feature: EditView-Aktivierung, Sample-Bearbeitung & Menü „Neue Audiodatei (Strg+N)“

**Assigned to:** Hermes  
**Assigned by:** Antigravity  
**Priority:** P0 (Kritische Usability-Erweiterung)  
**Status:** pending  
**Erstellt:** 2026-11-28  
**Basis-Branch:** `release/v0.4-candidate` in `D:\develop\WellenEditor`  
**Dotnet SDK Pfad:** `D:\develop\WellenEditor\.tooling\dotnet\dotnet.exe` (Das SDK 9.0.321 liegt hier und ist auch über `DOTNET_ROOT` gesetzt).

---

## Fehler & Anwender-Feedback

1. **Gesperrt in Multitrack View:** Nach dem Laden eines Mehrspurprojekts mit mehreren Spuren kann der Anwender nicht zur Edit View wechseln, um die angezeigten Samples zu bearbeiten. Die Edit View bleibt leer („Hier erscheint die Wellenform“), die Tabs oben sind leer, und Klicks links bewirken nichts.
2. **Fehlender Menüpunkt „Neu“:** Im Menü *Datei* gibt es zwar „Neues Mehrspurprojekt“, aber **überhaupt kein „Neue Audiodatei“** (bzw. neuer leerer Tab im Editor), um eine frische Wellenform zu bearbeiten oder aufzunehmen.

---

## Technische Anforderungen

### 1. Menüpunkt „Neue Audiodatei“ (Strg+N)
* **`MainWindow.xaml` (Zeile 324, Menü *Datei*):**
  - Vor „Neues Mehrspurprojekt“ (oder direkt als oberster Eintrag):
    ```xaml
    <MenuItem Header="Neue Audiodatei" InputGestureText="Strg+N" Click="NewDocument_Click"/>
    ```
* **`MainWindow.xaml.cs`:**
  - Methode `NewDocument_Click`:
    ```csharp
    private void NewDocument_Click(object sender, RoutedEventArgs e)
    {
        var name = $"Unbenannt {nextUntitledNumber++}.wav";
        var newDoc = AudioDocument.FromSamples(Array.Empty<float>(), 2, 44100, name);
        openDocuments.Add(newDoc);
        ActivateDocument(newDoc);
        EditView_Click(this, new RoutedEventArgs());
        HintText.Content = $"Neues Dokument '{name}' erstellt.";
    }
    ```
  - Tastenkombination in `MainWindow_PreviewKeyDown`: `Strg+N` abfangen und `NewDocument_Click` ausführen.

### 2. Projekt-Samples in EditView bearbeiten & aktivieren
* **`MainWindow.xaml.cs`:**
  - **`ActivateLoadedProject`:**
    - Nach dem Hinzufügen der `loaded.Documents`: Wenn `loaded.Documents.Count > 0`, aktiviere sofort das erste Dokument:
      ```csharp
      ActivateDocument(loaded.Documents[0]);
      ```
    - `RefreshDocumentTabs()` aufrufen, damit die Reiterleiste im Editor gefüllt ist.
  - **`EditView_Click`:**
    - Wenn `document == null && openDocuments.Count > 0`:
      ```csharp
      var targetIndex = Math.Clamp(FileList.SelectedIndex >= 0 ? FileList.SelectedIndex : 0, 0, openDocuments.Count - 1);
      ActivateDocument(openDocuments[targetIndex]);
      ```
  - **`FileList` Doppelklick & Klick-Aktivierung:**
    - Im XAML an `FileList` einfügen: `MouseDoubleClick="FileList_MouseDoubleClick"`.
    - Im C#:
      ```csharp
      private void FileList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
      {
          var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
          var index = item is null ? -1 : FileList.ItemContainerGenerator.IndexFromContainer(item);
          if (index >= 0 && index < openDocuments.Count)
          {
              ActivateDocument(openDocuments[index]);
              EditView_Click(this, new RoutedEventArgs());
          }
      }
      ```
    - Auch einfacher Klick auf `FileList` im EditView-Modus muss `ActivateDocument` zuverlässig aufrufen, selbst wenn `FileList.SelectedIndex` bereits auf diesem Index stand.

---

## Akzeptanzkriterien & Tests

1. `Datei -> Neue Audiodatei` (Strg+N) erstellt ein leeres Dokument im Editor und schaltet zur Edit View um.
2. Nach dem Laden eines Mehrspurprojekts mit Samples kann der Anwender sofort zur Edit View wechseln und sieht das erste Sample in der Wellenform bereit zur Bearbeitung.
3. Doppelklick auf ein Sample in der linken Dateiliste wechselt von überall direkt zur Edit View und aktiviert dieses Sample.
4. `dotnet test tests\WellenEditor.Tests\WellenEditor.Tests.csproj -c Release --no-restore` → alle 324 Tests grün.
5. Git Commit auf `release/v0.4-candidate`.
6. Ergebnisbericht in `.hermes\results\result_012b.md`.
7. `.hermes\status.json` auf `state: review` setzen.
