# WaveBench Pro — TODO-Liste

## MultitrackView / UI
- [ ] **Leerer Zustand in der MultitrackView (`MainWindow.xaml`):** Neben `Projekt öffnen` (`Open Project`), `Spur hinzufügen` (`Add Track`) und `Datei hinzufügen` (`Add File`) auch einen Button **`Neues Projekt`** (`New Project`) ergänzen.

## Sample Factory
- [ ] **Gezielte Preset-Auswahl statt automatischem Komplett-Scan:** Wenn ein Nutzer gezielt nur ein einzelnes `.vstpreset` oder einen einzelnen Klang rendern möchte, soll das auswählbar sein, ohne dass automatisch alle internen `ProgramList`-Einträge des VSTi mitgerendert werden.
- [ ] **Oktav-/Register-Auswahl für Drums & Synth-Presets:** In der Sample Factory ein Oktav-Dropdown (`C1 / MIDI 24`, `C2 / MIDI 36`, `C3 / MIDI 48`, `C4 / MIDI 60`) ergänzen, damit Synth-Drum-Presets (z. B. Jun-6 V) je nach Patch-Stimmung passend angespielt werden können.
- [ ] **Struktur- & UI-Bereinigung:** `SampleFactoryWindow.cs`, `SampleFactory.cs`, `SampleRoleMatrix.cs` und `VstJobRunner.cs` weiter entflechten und übersichtlicher gliedern.
- [ ] **VST-Preset-Name bei Plugins mit internem Browser (z. B. Dexed/DX7):** Prüfen, ob der aktive Patch-Name bei Plugins, die `CurrentProgram` nicht aktualisieren, optional aus dem State gelesen werden kann.
