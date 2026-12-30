# Sample Assembly — Building a Song from Categorized Samples

This skill explains how an AI assistant assembles a complete song from an inventoried sample library using MCP (`search_samples`, `sample_factory_batch`, `render_instrument_clip`, `evaluate_mix_quality`).

## Hard Limits (Non-Goals)

1. **No pitch-shifting / no transposition:** WaveBench Pro does not transpose rendered WAV samples. Never mix samples from incompatible keys indiscriminately.
2. **Key lock:** Stay in one fixed key per song (Sample Factory default: `C` or `Am`). Always filter `search_samples` by `key` and matching `min_bpm` / `max_bpm`.
3. **User-supplied MIDI hook:** Do not fabricate complex lead melodies from WAV snippets. When a hook is needed, import the user's MIDI file (`import_midi`) and render it with `render_instrument_clip` using a matching preset from `sample_factory_batch(action: "inventory")`.

## Role & Bar Matrix (Default 120 BPM, 2-Bar Loops)

| Bucket (`bucket`) | Intro (Bars 1–8) | Verse (Bars 9–24) | Chorus (Bars 25–40) | Outro (Bars 41–48) | Repeat |
|---|---|---|---|---|---|
| `Drums` | Optional (from bar 5) | Continuous | Continuous + layer | Thin out (to bar 44) | Every 2 bars |
| `Bass` | Off | Continuous | Continuous | Until bar 44 | Every 2 bars |
| `Pad` | Bars 1–8 (bed) | Quieter / optional | Continuous | Bars 41–48 (tail) | Every 2 bars |
| `Keys` | Off | Bars 9–24 | Continuous | Off | Every 2 bars |
| `Pluck` | Optional (bars 5–8) | Bars 17–24 (build) | Continuous | Off | Every 2 bars |
| `Lead` (or MIDI hook) | Off | Off (leave room for vocal/hook) | Continuous | Optional (bars 41–44) | Every 2 bars |

## 5-Step Workflow

1. **Check inventory & index:** Call `sample_factory_batch(action: "inventory")` to inspect available instruments and buckets.
2. **Select samples:** For each required bucket (`Drums`, `Bass`, `Pad`, `Keys`, `Pluck`), call `search_samples(directory: ..., bucket: ..., key: "C", min_bpm: 118, max_bpm: 122, limit: 5)`.
3. **Create tracks & place clips:** Create the project at the target BPM (`create_project`), add one track per role (`add_track`), and place clips following the bar matrix via `add_clip` / `load_library_sample`.
4. **Optional MIDI hook:** Render user MIDI onto the `Lead` track with `render_instrument_clip` (instrument + `program_name` / `preset_index`).
5. **Check the mix:** Run `evaluate_mix_quality` (and/or `critique_audio`) on the master mixdown.

## Corrective Loop When `evaluate_mix_quality` Reports Issues

When `evaluate_mix_quality` flags problems, apply one targeted correction:

1. **Condition: Muddy bass / low-end masking (`low_ratio` too high or bass/pad clash):**
   - **Action:** Swap the `Pad` or `Keys` sample for a brighter preset from the same bucket (`search_samples` with `register: "C4"`), or insert a high-pass filter on the `Pad` track.
2. **Condition: Clipping (`peak_dbfs > -0.3` or `clipping_samples > 0`):**
   - **Action:** Reduce the level of the loudest role (`Drums` or `Bass`) by 3–6 dB (`update_track`) and enable a limiter via `set_master_effects`.
3. **Condition: Thin chorus / low energy (`rms_dbfs < -24` or sparse density):**
   - **Action:** Layer an additional `Pluck` or `Keys` sample from `search_samples` during the chorus (bars 25–40) and bring in the lead/hook track.
