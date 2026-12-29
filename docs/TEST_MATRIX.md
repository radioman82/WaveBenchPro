# Test Matrix — WaveBench Pro

| Area | Automated Verification | Test Project | Command / Filter |
|---|---|---|---|
| **Editor Core, DSP, Clips, Projects, Recovery, Localization, Commands** | xUnit unit & integration tests (excluding hardware probes) | `tests/WaveBenchPro.Tests` | `dotnet test tests/WaveBenchPro.Tests/WaveBenchPro.Tests.csproj --configuration Release --filter "Category!=Hardware"` |
| **MCP Server (42 tools, stdio JSON-RPC, installers, sample library, style libraries, audio critic)** | xUnit MCP server tests | `tests/WaveBench.Mcp.Tests` | `dotnet test tests/WaveBench.Mcp.Tests/WaveBench.Mcp.Tests.csproj --configuration Release` |
| **Documentation & Links** | Relative Markdown link check | CI (`ci.yml`) | PowerShell check across `README.md`, `README.de.md`, `CHANGELOG.md`, `CONTRIBUTING.md`, `SECURITY.md`, `THIRD-PARTY-NOTICES.md`, `docs/**/*.md`, `skills/**/*.md` |
| **Portable Release Packaging** | Single-file self-contained `win-x64` publish + `BUILD.json` + `SHA256SUMS.txt` | `scripts/Publish-Portable.ps1` | `pwsh -File scripts/Publish-Portable.ps1 -ReleaseStatus beta` |
| **Manual GUI Acceptance** | Live ASIO/WASAPI audio hardware, VST3 native UI editors, DPI/theme visual inspection | `WaveBenchPro.exe` | Interactive run on Windows 10/11 — see [HardwareValidationProtocol.md](HardwareValidationProtocol.md) |
