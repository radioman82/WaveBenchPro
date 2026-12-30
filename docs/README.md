# Documentation Index

Overview of all documentation files in `docs/`. User guides marked `-de` are German translations.

## Getting Started & User Guides
- [first_steps.md](first_steps.md) / [first_steps-de.md](first_steps-de.md) — Quick start from download to first mix export
- [UserGuide.md](UserGuide.md) / [UserGuide-de.md](UserGuide-de.md) — Full workspace, SampleFactory, MCP, menu, and shortcut reference
- [SampleFactory.md](SampleFactory.md) — Experimental Style Libraries, Key-Map Kits, MIDI-track rendering, and known limits
- [SampleLibrary.md](SampleLibrary.md) — Shared sample library settings, schema, safety rules, and Sample Factory 2.0 index
- [SampleSongRecipe.md](SampleSongRecipe.md) — End-to-end sample arrangement recipe (Italo / Synthpop)
- [AudioHardware.md](AudioHardware.md) — WASAPI Shared/Exclusive, ASIO, buffers, and device notifications
- [ClipWorkflow.md](ClipWorkflow.md) — Clip editing, working copies, non-destructive trim, and recovery

## AI / MCP Integration
- [AI_SETUP.md](AI_SETUP.md) / [AI_SETUP-de.md](AI_SETUP-de.md) — Configuring MCP clients (`WaveBenchPro.exe --mcp`, headless vs. `--show-ui`)
- [McpTools.md](McpTools.md) — Reference for all 42 MCP JSON-RPC tools over `stdio`

## Architecture & Engineering
- [Architecture.md](Architecture.md) — Core application design, rendering, hardware backends, MVVM, `Vendors/`, `WinSqlite`, and `AudioCritic`
- [ProjectFormat.md](ProjectFormat.md) — `.wbproj` file format specification
- [ConcurrencyAudit.md](ConcurrencyAudit.md) — Threading, ownership, lease cleanup, and shutdown review
- [ErrorHandling.md](ErrorHandling.md) — Structured diagnostics and empty-`catch` guard policy
- [Localization.md](Localization.md) — `.resx` conventions, semantic keys, and `LocalizationTests` guards
- [VstPluginThreadDesign.md](VstPluginThreadDesign.md) — Strict VST3 plugin thread access design
- [Vst3ThreadVerification.md](Vst3ThreadVerification.md) — Source verification of NAudio.Vst3 3.4.0 thread assumptions
- [HardwareValidationProtocol.md](HardwareValidationProtocol.md) — Repeatable manual checklist for WASAPI/ASIO, device loss, recording abort, and live plugin hangs

## Releases, Compliance & Native Codecs
- [ExportFormats.md](ExportFormats.md) — WAV, MP3, FLAC, OGG Vorbis, and Opus export details
- [LicenseStatus.md](LicenseStatus.md) — Third-party license and redistribution status
- [NativeBuild.md](NativeBuild.md) — Native codec provenance and build notes
- [NativeDependencies.json](NativeDependencies.json) — Bundled native DLL inventory and SHA-256 hashes
- [NativeDependencyProvenance.json](NativeDependencyProvenance.json) — Upstream source provenance for bundled DLLs

## Assets
- [images/README.md](images/README.md) — Screenshot and branding asset list
- [media/CREDITS.md](media/CREDITS.md) — Media credits and trademark disclaimer

> **Repository-only docs (excluded from portable release ZIPs):**
> The following engineering/process files live in the GitHub repository only and are stripped by `scripts/Publish-Portable.ps1` during packaging (the 3 matrix/model files are marked as historical pre-MVVM snapshots):
> [FUNCTION_MATRIX.md](https://github.com/radioman82/WaveBenchPro/blob/main/docs/FUNCTION_MATRIX.md) ·
> [WORKFLOW_MATRIX.md](https://github.com/radioman82/WaveBenchPro/blob/main/docs/WORKFLOW_MATRIX.md) ·
> [STATE_MODEL.md](https://github.com/radioman82/WaveBenchPro/blob/main/docs/STATE_MODEL.md) ·
> [TEST_MATRIX.md](https://github.com/radioman82/WaveBenchPro/blob/main/docs/TEST_MATRIX.md) ·
> [Release-Checklist.md](https://github.com/radioman82/WaveBenchPro/blob/main/docs/Release-Checklist.md) ·
> [TODO.md](https://github.com/radioman82/WaveBenchPro/blob/main/docs/TODO.md)
