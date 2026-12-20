# Sample Assembly — Songbau aus kategorisierten Samples

Dieser Skill beschreibt, wie ein KI-Assistent über MCP (`search_samples`, `sample_factory_batch`, `render_instrument_clip`, `evaluate_mix_quality`) aus einer inventarisierten Sample-Bibliothek einen vollständigen Song zusammenstellt.

## Harte Grenzen (Nicht-Ziele)

1. **Kein Pitch-Shifting / kein Transponieren:** WaveBench Pro transponiert keine gerenderten WAV-Samples. Mische niemals Samples verschiedener Tonarten unkontrolliert.
2. **Tonart-Lock:** Bleibe pro Song in einer festen Tonart (Standard der Sample Factory: `C` oder `Am`). Filtere `search_samples` immer mit `key` und passendem `min_bpm` / `max_bpm`.
3. **Hook vom Nutzer per MIDI:** Erfinde keine komplexe Lead-Melodie als WAV-Schnipsel. Wenn ein Hook benötigt wird, importiere die vom Nutzer gelieferte MIDI-Vorlage (`import_midi`) und rendere sie mit `render_instrument_clip` auf ein geeignetes Preset aus `sample_factory_batch(action: "inventory")`.

## Rollen- & Takt-Matrix (Standard 120 BPM, 2-Takt-Loops)

| Eimer (`bucket`) | Intro (Takt 1–8) | Strophe (Takt 9–24) | Refrain (Takt 25–40) | Outro (Takt 41–48) | Wiederholung |
|---|---|---|---|---|---|
| `Drums` | Optional (ab Takt 5) | Durchgehend | Durchgehend + Layer | Ausdünnen (bis Takt 44) | Alle 2 Takte |
| `Bass` | Aus | Durchgehend | Durchgehend | Bis Takt 44 | Alle 2 Takte |
| `Pad` | Takt 1–8 (Fläche) | Leiser / optional | Durchgehend | Takt 41–48 (Ausklang) | Alle 2 Takte |
| `Keys` | Aus | Takt 9–24 | Durchgehend | Aus | Alle 2 Takte |
| `Pluck` | Optional (Takt 5–8) | Takt 17–24 (Steigerung) | Durchgehend | Aus | Alle 2 Takte |
| `Lead` (oder MIDI-Hook) | Aus | Aus (Platz für Gesang/Hook) | Durchgehend | Optional (Takt 41–44) | Alle 2 Takte |

## Ablauf in 5 Schritten

1. **Inventar & Index prüfen:** `sample_factory_batch(action: "inventory")` aufrufen, um verfügbare Instrumente und Eimer zu sehen.
2. **Samples selektieren:** Pro benötigtem Eimer (`Drums`, `Bass`, `Pad`, `Keys`, `Pluck`) mit `search_samples(directory: ..., bucket: ..., key: "C", min_bpm: 118, max_bpm: 122, limit: 5)` passende Kandidaten abrufen.
3. **Spuren anlegen & Clips platzieren:** Projekt mit Ziel-BPM anlegen (`create_project`), pro Rolle eine Spur anlegen (`add_track`), Clips gemäß Takt-Matrix per `import_audio_clip` / `load_library_sample` platzieren.
4. **Optionaler MIDI-Hook:** Nutzer-MIDI mit `render_instrument_clip` (Instrument + `program_name` / `preset_index`) in die `Lead`-Spur rendern.
5. **Mix prüfen:** `evaluate_mix_quality` auf dem Master-Mixdown ausführen.

## Korrekturschleife bei schlechtem `evaluate_mix_quality`

Wenn `evaluate_mix_quality` Mängel meldet, wende gezielt eine der drei Korrekturen an:

1. **Bedingung: Mulmiger Bass / Low-End-Maskierung (`low_ratio` zu hoch oder Kollision Bass/Pad):**
   - **Maßnahme:** `Pad`- oder `Keys`-Sample durch ein helleres Preset aus demselben Eimer ersetzen (`search_samples` mit `register: "C4"`) oder auf der `Pad`-Spur einen Hochpass-Effekt über die Effektkette setzen.
2. **Bedingung: Übersteuerung (`peak_dbfs > -0.3` oder `clipping_samples > 0`):**
   - **Maßnahme:** Spur-Pegel der lautesten Rolle (`Drums` oder `Bass`) um 3–6 dB absenken (`update_track`) und über `set_master_effects` einen Limiter aktivieren.
3. **Bedingung: Refrain wirkt leer / zu geringer Dynamikunterschied (`rms_dbfs < -24` oder geringe Dichte):**
   - **Maßnahme:** Im Refrain (Takt 25–40) zusätzlich ein `Pluck`- oder `Keys`-Sample aus `search_samples` zuschalten und die Lead-/Hook-Spur aktivieren.
