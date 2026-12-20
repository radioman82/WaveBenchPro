# Build-NativeCodecs.ps1
#
# UNAUSGEFÜHRTE REFERENZ-VORLAGE (nicht Teil des Release-Builds)
# ===============================================================
# WaveBench Pro bezieht die nativen Codec-DLLs derzeit aus den per
# packages.lock.json gesperrten NuGet-Paketen org.sndfile.runtime.win-x64 (1.2.2)
# und NAudio.Lame (2.1.0). Siehe docs/NativeBuild.md und docs/NativeDependencies.json.
#
# Dieses Skript ist eine ungetestete CMake-Referenzskizze für einen späteren
# Eigenbau der Sidecar-DLLs aus den archivierten Upstream-Quellen in licenses/sources/.

param(
    [Parameter(Mandatory=$false)]
    [string]$Configuration = "Release",

    [Parameter(Mandatory=$false)]
    [string]$TargetArch = "x64",

    [Parameter(Mandatory=$false)]
    [switch]$DryRun = [switch]::Present
)

$ErrorActionPreference = "Stop"

Write-Host "=== Build-NativeCodecs.ps1 (Unausgeführte Referenz-Vorlage) ===" -ForegroundColor Cyan
Write-Host "Konfiguration: $Configuration  Architektur: $TargetArch"
Write-Host "Hinweis: Release-Builds verwenden die gelockten NuGet-Sidecar-DLLs (siehe docs/NativeBuild.md)."
Write-Host ""

function Test-CxxToolchain {
    $cmake = Get-Command "cmake.exe" -ErrorAction SilentlyContinue
    if (-not $cmake) {
        return @{ ok=$false; msg="cmake.exe nicht gefunden" }
    }
    $cc = Get-Command "cl.exe" -ErrorAction SilentlyContinue
    if (-not $cc) { $cc = Get-Command "gcc.exe" -ErrorAction SilentlyContinue }
    if (-not $cc) { $cc = Get-Command "g++.exe" -ErrorAction SilentlyContinue }
    if (-not $cc) {
        return @{ ok=$false; msg="Kein C++ Compiler (cl.exe/gcc.exe) gefunden" }
    }
    return @{ ok=$true; msg="Toolchain OK: $($cmake.Source), Compiler: $($cc.Source)" }
}

$tc = Test-CxxToolchain
if (-not $tc.ok) {
    Write-Host "Hinweis: $($tc.msg) — kein Eigenbau ausgeführt." -ForegroundColor Yellow
    Write-Host "Die ausgelieferten DLLs stammen aus NuGet (SHA-256-Inventar: docs/NativeDependencies.json)."
    exit 0
}

if ($DryRun) {
    Write-Host "DryRun abgeschlossen: keine DLLs gebaut."
    exit 0
}

Write-Host "Dieses Skript ist nur eine Referenz-Vorlage. Für den tatsächlichen Paketbau siehe scripts/Publish-Portable.ps1."
exit 0
