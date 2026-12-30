# WaveBench Pro — TODO List

## MultitrackView / UI
- [x] **Empty state in MultitrackView (`MainWindow.xaml`):** Shows **Open Project…** and **New Project…** directly (completed in `0.7.16`).

## Sample Factory *(tracked in GitHub Issues — status mirrors GitHub)*
- [x] **Done —** Targeted single-preset selection without full ProgramList scan → [Issue #9](https://github.com/radioman82/WaveBenchPro/issues/9)
- [x] **Done —** Octave/register dropdown (C1–C4) for drums & synth presets → [Issue #10](https://github.com/radioman82/WaveBenchPro/issues/10)
- [x] **Done —** Structure & UI cleanup (`SampleFactoryWindow` ≤ 500 lines/file, WPF decoupling, `SampleFactory.cs` and `VstJobRunner.cs` split into focused partials) → [Issue #11](https://github.com/radioman82/WaveBenchPro/issues/11)
- [x] **Done —** VST preset name lookup for plugins without `CurrentProgram` updates (e.g. Dexed/DX7) via generic state-chunk XML/JSON fallback + last-requested index tracking → [Issue #12](https://github.com/radioman82/WaveBenchPro/issues/12)
