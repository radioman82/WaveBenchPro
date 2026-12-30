# Contributing to WaveBench Pro

Thank you for your interest in contributing to WaveBench Pro!

## Reporting Issues
- Use the [Bug Report](https://github.com/radioman82/WaveBenchPro/blob/main/.github/ISSUE_TEMPLATE/bug_report.yml) or [Feature Request](https://github.com/radioman82/WaveBenchPro/blob/main/.github/ISSUE_TEMPLATE/feature_request.yml) template.
- Include the WaveBench Pro version, steps to reproduce, and (if applicable) `%LOCALAPPDATA%\WaveBenchPro\crash.log` without private file paths.

## Pull Requests & Branch Hygiene
1. Branch from `main` using short-lived branches (`feat/...`, `fix/...`, `refactor/...`) and merge via pull request; delete branches immediately after merge.
2. Keep WaveBench Pro focused as a lean audio editor and multitrack workstation—avoid bloated DAW complexity.
3. Run formatting and the non-hardware test suites before opening a PR:
   ```powershell
   dotnet restore WaveBenchPro.csproj --locked-mode
   dotnet format WaveBenchPro.csproj --verify-no-changes
   dotnet test tests/WaveBenchPro.Tests/WaveBenchPro.Tests.csproj --configuration Release --filter "Category!=Hardware"
   dotnet test tests/WaveBench.Mcp.Tests/WaveBench.Mcp.Tests.csproj --configuration Release
   ```
4. Update `README.md`, `README.de.md`, `docs/UserGuide.md`, `docs/UserGuide-de.md`, and `CHANGELOG.md` if menus or user-facing behavior change.

## Language Policy
- **Public API, UI, MCP, and primary docs:** Identifiers, public MCP tool/parameter descriptions (`Mcp/*.cs`), commit messages, pull requests, `CHANGELOG.md`, and primary `README.md` / `docs/*.md` files must be written in **English**. User-facing UI strings live in `Resources/Strings.resx` (German) and `Resources/Strings.en.resx` (English) with strict key parity enforced by `LocalizationTests`.
- **Internal comments & XML docstrings:** **English is preferred** for new code; existing **German** inline comments and internal docstrings are accepted and do not need to be translated solely for style (no churn without functional reason).
- **German documentation translations:** Maintained as `README.de.md` and `docs/*-de.md` (e.g., `docs/UserGuide-de.md`, `docs/first_steps-de.md`, `docs/AI_SETUP-de.md`).

## New Native Dependency

Any new native DLL or export format requires all four steps before merging:
1. Record the pinned upstream source URL, tag, and SHA-256 in `licenses/SOURCES.json` (and bundle the source tarball in `licenses/sources/` if LGPL/GPL).
2. Add the full third-party license text in `licenses/` and update `THIRD-PARTY-NOTICES.md` and `licenses/SOURCE_OFFER.md`.
3. Register the DLL size and SHA-256 in `docs/NativeDependencies.json` and `docs/NativeDependencyProvenance.json`.
4. Ensure `LicenseComplianceTests` passes without open-status markers (`pending`, `TODO`, `require review`).
