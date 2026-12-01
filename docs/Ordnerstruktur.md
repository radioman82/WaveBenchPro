# Repository layout

| Path | Purpose |
|---|---|
| Root C# / XAML | WPF application, sources, DSP, rendering and transport |
| Mcp | Integrated MCP server (`--mcp`) and 11 audio/project production tools |
| WaveBench.Mcp | Standalone MCP console wrapper project |
| NativeCodecs | Bundled 64-bit native codec DLLs (FLAC, MP3 LAME, Ogg Vorbis, Opus, libsndfile) |
| WellenEditor.csproj | Windows x64 application and package references |
| tests/WellenEditor.Tests | Automated audio/lifecycle regression tests |
| tests/WaveBench.Mcp.Tests | Automated MCP server unit tests |
| benchmarks/MixdownBench | Optional diagnostics; hardware modes play audio |
| docs / licenses | Public documentation, examples and third-party license texts |
| scripts | Portable release packaging and native codec build helpers |
| START_WaveBenchPro.cmd | Starts the developer Release output |
| build_img.cmd / build_img.ps1 | Older alternative publish helpers |
| .tooling | Optional local tools/SDK, ignored |
| bin / obj / artifacts / TestResults | Generated outputs, ignored |
| samples / local-audio | Private local material, ignored |

Sources remain at repository root. Build outputs can be regenerated when the app/build tools are stopped. Do not remove individual runtime DLLs from a package you intend to run.

Third-party VST3 plugins and private recordings are not part of the repository or release package (`NativeCodecs/` contains bundled open-source codec DLLs and `docs/examples/` contains a synthetic silent WAV example). Back up recordings and sources separately, and save multitrack arrangements as `.wbproj` project files.
