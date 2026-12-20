# Sample Song Recipe — End-to-End Arrangement (Italo / Synthpop, 120 BPM, C Major)

This reproducible recipe demonstrates how to build a 16-bar arrangement from a Sample Factory 2.0 library plus a user-provided 2-bar MIDI hook (`docs/examples/hook_2bars_cmaj.mid`).

## 1. Prerequisites

1. Run **Tools → Preset Inventory…** (`sample_factory_batch` with `action: "inventory"`) so `preset_inventory.json` classifies available presets into `Bass`, `Pad`, `Keys`, `Lead`, `Pluck`, `Drums`.
2. Run **Tools → Sample Factory…** with:
   - Buckets: `Drums`, `Bass`, `Pad`, `Keys`, `Pluck`
   - Key: `C`, BPM: `120`, Bars: `2`, Max/Bucket: `10`
   - Output folder: e.g. `D:\Samples\Italo120_C`

## 2. Query Curated Samples via MCP (`search_samples`)

```json
{ "directory": "D:\\Samples\\Italo120_C", "bucket": "Drums", "min_bpm": 118, "max_bpm": 122, "limit": 5 }
{ "directory": "D:\\Samples\\Italo120_C", "bucket": "Bass",  "key": "C", "min_bpm": 118, "max_bpm": 122, "limit": 5 }
{ "directory": "D:\\Samples\\Italo120_C", "bucket": "Pad",   "key": "C", "register": "C4", "limit": 5 }
{ "directory": "D:\\Samples\\Italo120_C", "bucket": "Pluck", "key": "C", "limit": 5 }
```

## 3. Render the User MIDI Hook (`docs/examples/hook_2bars_cmaj.mid`)

The included 2-bar C-major MIDI template (`C5 -> E5 -> G5 -> E5 | F5 -> D5 -> B4 -> C5`, 120 BPM) can be imported into an instrument track or rendered directly with a `Lead` preset from the inventory using `render_instrument_clip`.

## 4. Assembly Layout (16 Bars @ 120 BPM, 1 bar = 2.0 s)

| Track | Role | Bars 1–4 (Intro) | Bars 5–8 (Build) | Bars 9–16 (Chorus) |
|---|---|---|---|---|
| Track 1 | `Drums` | — | Loop ×2 | Loop ×4 |
| Track 2 | `Bass` | — | Loop ×2 | Loop ×4 |
| Track 3 | `Pad` | Loop ×2 | Loop ×2 | Loop ×4 |
| Track 4 | `Pluck` | — | — | Loop ×4 |
| Track 5 | `Lead` (MIDI Hook) | — | — | Rendered 2-bar hook ×4 |

## 5. Quality Verification

Run `evaluate_mix_quality` on the master mixdown and apply the corrective rules in `skills/music/sample-assembly.md` if clipping (`peak_dbfs > -0.3`) or low-end masking is reported.
