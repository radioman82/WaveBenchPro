# External Musical Knowledge Base (Skills)

Versioned Markdown skills kept outside `WaveBenchPro.exe`. They are loaded selectively by genre (for example via the MCP tool `get_music_skill`) without hardcoding genres or instruments into application code.

Custom UTF-8 `.md` files can be added here. For a template and instructions on connecting compatible AI clients, see [AI / MCP Setup](../../docs/AI_SETUP.md).

## Genre Skills
- `italo-disco` ([italo-disco.md](italo-disco.md)) — Pilot genre Italo-Disco (116–128 BPM)
- `schlager-discofox` ([schlager-discofox.md](schlager-discofox.md)) — Schlager & Discofox (124–134 BPM)
- `synthwave` ([synthwave.md](synthwave.md)) — Synthwave / Outrun (84–118 BPM)
- `pop` ([pop.md](pop.md)) — Modern Pop (95–128 BPM)
- `house` ([house.md](house.md)) — House / Deep / Tech House (120–128 BPM)
- `techno` ([techno.md](techno.md)) — Techno (128–142 BPM)
- `hip-hop` ([hip-hop.md](hip-hop.md)) — Hip-Hop / Boom-Bap / Half-Time (78–98 BPM)

## Production, Mixing & QC Skills
- `sound-design-drums` ([sound-design-drums.md](sound-design-drums.md)) — FM, analog synthesis & drum design
- `arrangement-mixing` ([arrangement-mixing.md](arrangement-mixing.md)) — Arrangement, mixing & quality control
- `sample-assembly` ([sample-assembly.md](sample-assembly.md)) — Song assembly from categorized SampleFactory libraries & MIDI hooks

## Audio-Critic Feedback Loop (`critique_audio`)
When producing tracks with an MCP client (e.g. Hermes):
1. Export both the **isolated drum stem** (`render_mixdown(only_track_name="drums", ...)`) and the **master mix**.
2. Call `critique_audio` with `mode="drums_stem"` / `"master"`, `target_genre`, `target_bpm`, `required_tags`, and `forbidden_tags` (optional Stage-2 local CLAP runs automatically when `scripts/Setup-AudioCritic.ps1` has been executed).
3. If `pass` is `false`, apply the returned `suggested_actions` (swap drum kit/preset, remove off-style percussion, fix 4-on-the-floor placement) and re-render.
4. **Iteration cap:** Stop after at most **2–3 fix iterations** and present a concise status report if issues remain.
