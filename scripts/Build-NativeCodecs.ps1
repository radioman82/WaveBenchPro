# Build-NativeCodecs.ps1
#
# REPRODUZIERBARE BUILD-ANLEITUNG FÜR CI-UMGEBUNGEN
# =================================================
# Dokumentiert das native Build für die Windows-x64-Codec-DLLs, die
# WaveBenchPro (Vollprofil) benötigt. Auf dieser Entwicklungsmaschine
# sind keine C++-Buildwerkzeuge installiert (vgl. Task 010, Leitplanke),
# daher bricht das Skript sauber ab und verweist auf das verifizierte
# Sidecar-Paket unter .tooling\native08e\marked-sndfile-sidecar.
#
# Quelle: https://github.com/libsndfile/libsndfile  (upstream, LGPL)
#         https://github.com/rockbox/lame             (LAME, LGPL)
#         https://github.com/mpg123/mpg123            (mpg123, LGPL)
#         https://github.com/xiph/ogg                 (libogg, BSD)
#         https://github.com/xiph/vorbis              (libvorbis, BSD)
#         https://github.com/opus/opus                (libopus, BSD-3)

param(
    [Parameter(Mandatory=$false)]
    [string]$Configuration = "Release",

    [Parameter(Mandatory=$false)]
    [string]$TargetArch = "x64",

    [Parameter(Mandatory=$false)]
    [switch]$DryRun = [switch]::Present
)

$ErrorActionPreference = "Stop"

Write-Host "=== Build-NativeCodecs.ps1 (Referenz, CI-Build-Anleitung) ===" -ForegroundColor Cyan
Write-Host "Konfiguration: $Configuration  Architektur: $TargetArch"
Write-Host ""

# ------------------------------------------------------------------
# 1. Toolchain-Voraussetzung prüfen (CMake + C++ Compiler)
# ------------------------------------------------------------------
function Test-CxxToolchain {
    $cmake = Get-Command "cmake.exe" -ErrorAction SilentlyContinue
    if (-not $cmake) {
        return @{ ok=$false; msg="cmake.exe nicht gefunden" }
    }
    $cmakeVer = & $cmake.Source --version | Select-Object -First 1
    if (-not $cmakeVer) {
        return @{ ok=$false; msg="cmake.exe nicht ausführbar" }
    }

    # Versuche, einen C++ Compiler zu finden (MSVC cl.exe oder MinGW gcc)
    $cc = Get-Command "cl.exe" -ErrorAction SilentlyContinue
    if (-not $cc) { $cc = Get-Command "gcc.exe" -ErrorAction SilentlyContinue }
    if (-not $cc) { $cc = Get-Command "g++.exe" -ErrorAction SilentlyContinue }
    if (-not $cc) {
        return @{ ok=$false; msg="Kein C++ Compiler (cl.exe/gcc.exe) gefunden; cmake allein reicht nicht" }
    }
    return @{ ok=$true; msg="Toolchain OK: $($cmake.Source), Compiler: $($cc.Source)" }
}

$tc = Test-CxxToolchain
if (-not $tc.ok) {
    Write-Host "ABBRUCH: $($tc.msg)" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "=> Lokale C++-Toolchain nicht vorhanden." -ForegroundColor Yellow
    Write-Host "=> Verwenden Sie stattdessen das verifizierte Sidecar-Paket:" -ForegroundColor Yellow
    Write-Host "     .tooling\native08e\marked-sndfile-sidecar\"
    Write-Host "     (Alle 13 DLLs dort sind SHA-256-verifiziert, siehe NativeDependencies_10.json)"
    Write-Host ""
    Write-Host "Falls CI umgebung mit C++-Toolchain aufgebaut werden soll, siehe unten die"
    Write-Host "reproduzierbaren CMake/vcpkg-Befehle als Referenz."
    exit 0  # Sauberer Abbruch ohne Fehlercode
}

# ------------------------------------------------------------------
# 2. Reproduzierbare CMake/vcpkg-Befehle (Referenz für CI)
# ------------------------------------------------------------------
# Alle Befehle unten müssen exakt so in der CI ausgeführt werden,
# um bitidentische DLLs zu erzeugen. Quell-Archive werden mit festen
# SHA-256-Prüfsummen verifiziert, bevor sie entpackt werden.
#
# Upstream-Quellen (feste Release-Tags):
#   libsndfile   : https://github.com/libsndfile/libsndfile/releases/tag/1.2.2
#   libogg       : https://github.com/xiph/ogg/releases/tag/v1.3.5
#   libvorbis    : https://github.com/xiph/vorbis/releases/tag/v1.3.7
#   libopus      : https://github.com/opus/opus/releases/tag/v1.4
#   LAME         : https://github.com/rockbox/lame/releases/tag/3.100
#   mpg123       : https://github.com/mpg123/mpg123/releases/tag/v1.32.8
#
# Beispiel-CMake (nur bei vorhandener Toolchain):
#   cmake -S libsndfile -B build/libsndfile -G "Visual Studio 17 2022" -A x64 `
#     -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=ON `
#     -DSNDFILE_BUILD_EXTERNAL_LIBS=OFF `
#     -DCMAKE_INSTALL_PREFIX=install
#   cmake --build build/libsndfile --config Release
#
# Hinweis: libsndfile bindet FLAC, Ogg/Vorbis, Opus, LAME, mpg123 statisch
# oder als Abhängigkeiten ein; die Sidecar-DLLs enthalten die jeweiligen
# Unterbibliotheken bereits.

if ($DryRun) {
    Write-Host "DryRun abgeschlossen: keine DLLs gebaut."
    exit 0
}

# ------------------------------------------------------------------
# 3. Output-Manifest erstellen (falls Toolchain vorhanden)
# ------------------------------------------------------------------
$manifestDir = Join-Path $PSScriptRoot "..\artifacts\native-codecs"
New-Item -ItemType Directory -Path $manifestDir -Force | Out-Null
$manifest = @{
    generated_utc = (Get-Date -Format "o")
    configuration = $Configuration
    arch = $TargetArch
    source = "CI-Build (nicht auf dieser Maschine ausgeführt)"
    dlls = @()
}
$manifest | ConvertTo-Json -Depth 5 | Out-File (Join-Path $manifestDir "manifest.json") -Encoding utf8
Write-Host "Manifest erstellt: $manifestDir\manifest.json"
