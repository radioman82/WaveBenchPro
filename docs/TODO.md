# WaveBench Pro — Backlog Status

No open backlog items are currently tracked in this file. Future bugs, enhancements, and feature requests are tracked in [GitHub Issues](https://github.com/radioman82/WaveBenchPro/issues).

## Completed Items (Archived Reference)

### MultitrackView / UI
- [x] **Empty state in MultitrackView (`MainWindow.xaml`):** Shows **Open Project…** and **New Project…** directly (completed in `0.7.16`).

### Sample Factory
- [x] Targeted single-preset selection without full ProgramList scan → [Issue #9](https://github.com/radioman82/WaveBenchPro/issues/9)
- [x] Octave/register dropdown (C1–C4) for drums & synth presets → [Issue #10](https://github.com/radioman82/WaveBenchPro/issues/10)
- [x] Structure & UI cleanup (`SampleFactoryWindow` ≤ 500 lines/file, WPF decoupling, `SampleFactory.cs` and `VstJobRunner.cs` split into focused partials) → [Issue #11](https://github.com/radioman82/WaveBenchPro/issues/11)
- [x] VST preset name lookup for plugins without `CurrentProgram` updates via generic state-chunk XML/JSON fallback + last-requested index tracking → [Issue #12](https://github.com/radioman82/WaveBenchPro/issues/12)
