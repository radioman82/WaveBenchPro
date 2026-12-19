# Task 012B — Bugfix & Feature: EditView-Aktivierung, Sample-Bearbeitung & Menü „Neue Audiodatei (Strg+N)“

**Status:** ✅ **Abgeschlossen** (2026-11-28)

---

## Anforderungen & Umsetzung

| Anforderung | Umsetzung | Status |
|-------------|-----------|--------|
| Menüpunkt „Neue Audiodatei“ (Strg+N) | `MainWindow.xaml`: `<MenuItem Header="Neue Audiodatei" InputGestureText="Strg+N" Click="NewDocument_Click"/>` | ✅ |
| `NewDocument_Click` in `MainWindow.xaml.cs` | Erstellt leeres Dokument, aktiviert es und wechselt zur EditView | ✅ |
| Tastenkombination Strg+N | Abgefangen in `MainWindow_PreviewKeyDown` | ✅ |
| `CreateEmpty` in `AudioDocument.cs` | Statische Methode mit Parametern `channels`, `sampleRate`, `sourcePath` | ✅ |
| Projekt-Samples in EditView bearbeiten | `ActivateLoadedProject` aktiviert erstes Dokument und ruft `RefreshDocumentTabs` auf | ✅ |
| EditView-Aktivierung beim Wechsel | `EditView_Click` aktiviert Dokument, falls `document == null` | ✅ |
| Doppelklick auf Sample in Dateiliste | `FileList_MouseDoubleClick` wechselt zur EditView und aktiviert das Sample | ✅ |
| Einfacher Klick auf Dateiliste | `FileList_PreviewMouseLeftButtonDown` aktiviert Dokument, falls nicht in Multitrack | ✅ |

---

## Änderungen

- `MainWindow.xaml`: Menüeintrag „Neue Audiodatei“ (Strg+N) hinzugefügt
- `MainWindow.xaml.cs`:
  - `NewDocument_Click` implementiert
  - `ActivateLoadedProject` aktiviert erstes Dokument nach Laden
  - `EditView_Click` aktiviert Dokument, falls leer
  - `FileList_MouseDoubleClick` implementiert
  - `FileList_PreviewMouseLeftButtonDown` aktiviert Dokument im EditView-Modus
  - `MainWindow_PreviewKeyDown` fängt Strg+N ab
- `AudioDocument.cs`: `CreateEmpty` statische Methode hinzugefügt

---

## Tests

- ✅ `dotnet build -c Release` erfolgreich (0 Fehler, 0 Warnungen)
- ✅ `dotnet test tests\WellenEditor.Tests\WellenEditor.Tests.csproj -c Release --no-restore` → 324/324 Tests grün
- ✅ Manuelle Überprüfung der EditView-Aktivierung und Menüführung

---

## Commit

- Commit-Message: `task_012b: Neue Audiodatei (Strg+N) und EditView-Aktivierung`
- Branch: `release/v0.4-candidate`
- Commit-Hash: `3f1ea99`

---

## Offene Punkte

- Keine

---

## Dokumentation

- Diese Datei.
