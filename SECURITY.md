# Security Policy

## Supported Versions
Security and stability fixes are provided on the `main` branch for the current `0.7.x` beta series.

## Reporting a Vulnerability
Please report security issues or unsafe file/plugin-handling bugs via [GitHub Issues](https://github.com/radioman82/WaveBenchPro/issues) without including private audio files, credentials, or sensitive local paths.

## Notes on Third-Party Plugins & Binaries
- WaveBench Pro hosts third-party 64-bit VST3 plugins **in-process**; only load plugins from trusted sources.
- The MCP server runs strictly over local `stdio` and does not open any network listening sockets.
- Portable Windows executables are currently unsigned (`Authenticode: false`); verify downloads against the published `SHA256SUMS.txt` on [GitHub Releases](https://github.com/radioman82/WaveBenchPro/releases).
