# Contributing to WaveBench Pro

Thank you for your interest in contributing to WaveBench Pro!

## Reporting Issues
- Use the [Bug Report](.github/ISSUE_TEMPLATE/bug_report.yml) or [Feature Request](.github/ISSUE_TEMPLATE/feature_request.yml) template.
- Include the WaveBench Pro version, steps to reproduce, and (if applicable) `%LOCALAPPDATA%\WaveBenchPro\crash.log` without private file paths.

## Pull Requests
1. Keep WaveBench Pro focused as a lean audio editor and multitrack workstation—avoid bloated DAW complexity.
2. Run the non-hardware test suites before opening a PR:
   ```powershell
   dotnet restore WellenEditor.csproj --locked-mode
   dotnet test tests/WellenEditor.Tests/WellenEditor.Tests.csproj --configuration Release --filter "Category!=Hardware"
   dotnet test tests/WaveBench.Mcp.Tests/WaveBench.Mcp.Tests.csproj --configuration Release
   ```
3. Update `README.md`, `README.de.md`, `docs/UserGuide.md`, `docs/Bedienungsanleitung.md`, and `CHANGELOG.md` if menus or user-facing behavior change.
