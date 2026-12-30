# Release Checklist

1. **Version, Documentation & Consistency Sync**
   - Bump `<Version>`, `<AssemblyVersion>`, and `<FileVersion>` in `Directory.Build.props` and `<assemblyIdentity version="...">` in `app.manifest` together.
   - Move `CHANGELOG.md` `## Unreleased` entries into the new version heading with release date.
   - Confirm `README.md` / `README.de.md` package sizes match the newly built ZIP (both compressed and unpacked in MiB and decimal MB).
   - Ensure `git status` is clean and GitHub Actions CI is green on the release commit.
2. **Automated Tests & Compliance Gate**
   - `dotnet restore WaveBenchPro.sln --locked-mode`
   - `dotnet format whitespace WaveBenchPro.csproj --verify-no-changes --no-restore`
   - `dotnet test tests/WaveBenchPro.Tests/WaveBenchPro.Tests.csproj --configuration Release --filter "Category!=Hardware"` (includes `LicenseComplianceTests`, `DocConsistencyTests`, `LocalizationTests`, `ErrorHandlingTests`, `ViewModelArchitectureTests`)
   - `dotnet test tests/WaveBench.Mcp.Tests/WaveBench.Mcp.Tests.csproj --configuration Release`
3. **Packaging, Checksums & Link Gate**
   - `pwsh -File scripts/Publish-Portable.ps1` (verifies DLL SHA-256s, `licenses/sources/`, `licenses/SOURCE_OFFER.md`, `THIRD-PARTY-NOTICES.md`, `BUILD.json`, zero broken relative Markdown/HTML links, zero excluded internal docs, and emits both `SHA256SUMS.txt` and `WaveBenchPro-<version>-win-x64.zip.sha256` with LF endings).
   - Confirm release upload includes the ZIP, `SHA256SUMS.txt`, and `WaveBenchPro-<version>-win-x64.zip.sha256`.
   - Spot-check extracted `WaveBenchPro.exe` in a clean folder: **Help → About & Diagnostics → License Notices** displays embedded MIT/LGPL notice without crashing, and **Tools → AI / MCP Server** shows the live registered tool count.
4. **Sample Factory & Inventory Spot-Check**
   - Run **Tools → Sample Factory…** against at least one real VST3 instrument with `ProgramLists` and one without (`unsupported`), verifying preset catalog scanning, preview, and batch rendering (`preset_index.json` / `sample_manifest.json` / `rejected.json`).
5. **Hardware Audio Acceptance**
   - Complete [HardwareValidationProtocol.md](HardwareValidationProtocol.md) for WASAPI (Shared/Exclusive), ASIO playback/monitoring, device loss, recording abort, and live VST3 plugin behavior.
