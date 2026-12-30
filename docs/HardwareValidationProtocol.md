# Hardware & Live-Plugin Validation Protocol

This repeatable manual checklist covers failure modes that automated CI tests (without physical audio interfaces or third-party VST3 binaries) cannot verify. Run it before tagging a public release.

## Environment Header

- **WaveBench Pro version / commit:** `___________________`
- **Windows build:** `___________________`
- **Audio interface / driver version:** `___________________`
- **Sample rate / buffer size:** `_________ Hz / _______ samples`
- **Date / tester:** `___________________`

## Scenarios

| # | Scenario | Steps | Expected Result | Status | Notes |
|---|---|---|---|---|---|
| 1 | **WASAPI Shared & Exclusive playback** | Open a multitrack project with ≥ 4 tracks; play 15 minutes in Shared mode, then repeat in Exclusive mode (matching format). | Stable audible playback; no crash; underrun counter stays low/reported cleanly; Exclusive validates format without silent fallback. | `[ ] Pass` / `[ ] Fail` | |
| 2 | **ASIO playback & monitoring** | Select an ASIO driver; toggle input monitoring during playback and idle. | Playback starts cleanly; monitoring behaves as configured; switching devices retires the previous driver cleanly. | `[ ] Pass` / `[ ] Fail` | |
| 3 | **Device loss during playback/recording** | Unplug USB audio interface (or disable endpoint) while playing and again while recording. | Stream stops safely without hanging; app prompts for explicit device reselection; partial recording is preserved. | `[ ] Pass` / `[ ] Fail` | |
| 4 | **Recording cancel & finalization** | Start audio recording, press Cancel or close window during finalization. | Partial/canceled WAV handled safely; window close waits for finalization or warns clearly without hanging or corrupting project files. | `[ ] Pass` / `[ ] Fail` | |
| 5 | **Live VST3 plugin error / hang** | Load a third-party instrument in-process, trigger playback/editor open/close, and run a failing/timeout isolated job (scan/audition). | Isolated jobs time out cleanly without crashing the host; in-process failures surface a readable error and keep the session recoverable. | `[ ] Pass` / `[ ] Fail` | |

## Scope Note

Automated unit, parser, localization, error-handling, and MCP transaction tests run on every push via GitHub Actions CI ([TEST_MATRIX.md](https://github.com/radioman82/WaveBenchPro/blob/main/docs/TEST_MATRIX.md)). Passing this checklist establishes compatibility only for the tested system and driver combination.
