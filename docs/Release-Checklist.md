# Release Checklist

1. **Automated Tests & Compliance Gate**
   - `dotnet restore WellenEditor.csproj --locked-mode`
   - `dotnet test tests/WellenEditor.Tests/WellenEditor.Tests.csproj --configuration Release --filter "Category!=Hardware"` (includes `LicenseComplianceTests`, `PresetInventoryTests`, `SampleFactoryPhase1Tests`, `SampleSearchTests`)
   - `dotnet test tests/WaveBench.Mcp.Tests/WaveBench.Mcp.Tests.csproj --configuration Release`
2. **Packaging & License Verification**
   - `pwsh -File scripts/Publish-Portable.ps1` (verifies DLL SHA-256s, `licenses/sources/`, `licenses/SOURCE_OFFER.md`, `THIRD-PARTY-NOTICES.md`, `BUILD.json`, and LF `SHA256SUMS.txt`)
   - Spot-check standalone `WaveBenchPro.exe` in an empty folder: **Help → About & Diagnostics → License Notices** displays embedded MIT/LGPL notice without crashing.
3. **Sample Factory & Inventory Spot-Check (Inventar-Stichprobe)**
   - Run **Tools → Preset Inventory…** against at least one real VST3 instrument with `ProgramLists` and one without (`unsupported`), verifying `preset_inventory.json` and JSON export.
   - Run **Tools → Sample Factory…** with preview, render a small batch, and verify `sample_manifest.json`, `sample_index.json`, and `rejected.json` (if any candidates fail `SampleGate`).
4. **Hardware Audio Acceptance**
   - Verify WASAPI and ASIO playback/recording on target Windows audio hardware.
