param(
    [string]$Dotnet = "dotnet",
    [string]$OutputDirectory,
    [string]$ReleaseStatus = "beta"
)
$ErrorActionPreference = "Stop"
function Get-Sha256([string]$Path) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    $inputStream = [IO.File]::OpenRead($Path)
    try { return [BitConverter]::ToString($algorithm.ComputeHash($inputStream)).Replace("-", "").ToLowerInvariant() }
    finally { $inputStream.Dispose(); $algorithm.Dispose() }
}
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
[xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot "WellenEditor.csproj")
$version = @($project.Project.PropertyGroup.Version | Where-Object { $_ })[0]
if (-not $version) { throw "Application version is missing." }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $projectRoot "artifacts\$version" }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw "Use a fresh output directory: $OutputDirectory" }
$status = & git -C $projectRoot status --porcelain
if ($LASTEXITCODE -ne 0 -or $status) { throw "Commit source changes before packaging." }
$commit = (& git -C $projectRoot rev-parse HEAD).Trim()
$publishRoot = Join-Path $OutputDirectory "package"
$publish = Join-Path $publishRoot "WaveBenchPro-$version"
New-Item -ItemType Directory -Path $publish -Force | Out-Null
& $Dotnet restore (Join-Path $projectRoot "WellenEditor.csproj") --locked-mode
if ($LASTEXITCODE -ne 0) { throw "Restore failed." }
& $Dotnet publish (Join-Path $projectRoot "WellenEditor.csproj") -c Release -r win-x64 --self-contained true --no-restore -p:BetaProfile=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:ContinuousIntegrationBuild=true "-p:OutputPath=$(Join-Path $OutputDirectory 'build')" -o $publish
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
$mcpPublish = Join-Path $OutputDirectory "mcp-build"
& $Dotnet publish (Join-Path $projectRoot "WaveBench.Mcp\WaveBench.Mcp.csproj") -c Release -r win-x64 --self-contained true -p:BetaProfile=true -p:ContinuousIntegrationBuild=true -p:UseSharedCompilation=false -m:1 -nr:false -o $mcpPublish
if ($LASTEXITCODE -ne 0) { throw "MCP publish failed." }
Copy-Item -LiteralPath (Join-Path $mcpPublish "WaveBench.Mcp.exe") -Destination $publish
foreach ($binary in @("WaveBenchPro.exe", "WaveBench.Mcp.exe")) {
    $identity = (Get-Item -LiteralPath (Join-Path $publish $binary)).VersionInfo
    if ($identity.FileVersion -ne @($project.Project.PropertyGroup.FileVersion | Where-Object { $_ })[0] -or $identity.ProductVersion -ne "$version+$commit") {
        throw "Release identity mismatch in ${binary}: $($identity.FileVersion), $($identity.ProductVersion)"
    }
}
# Compressed audio sidecar DLLs are included alongside the EXE; ASIO remains disabled.
foreach ($codec in @("FLAC.dll", "ogg.dll", "opus.dll", "vorbis.dll", "vorbisenc.dll", "vorbisfile.dll", "sndfile.dll", "mpg123.dll", "out123.dll", "syn123.dll", "libmp3lame.dll", "libmp3lame.64.dll")) {
    if (-not (Test-Path -LiteralPath (Join-Path $publish $codec))) { throw "Missing expected codec sidecar DLL: $codec" }
}
foreach ($name in @("LICENSE", "README.md", "README.de.md", "CHANGELOG.md", "THIRD-PARTY-NOTICES.md", "global.json", "packages.lock.json")) {
    Copy-Item -LiteralPath (Join-Path $projectRoot $name) -Destination $publish
}
foreach ($name in @("docs", "licenses", "skills")) {
    $destination = Join-Path $publish $name
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    Copy-Item -Path (Join-Path (Join-Path $projectRoot $name) "*") -Destination $destination -Recurse -Force
}
$archiveDocs = Join-Path $publish "docs\archive"
if (Test-Path -LiteralPath $archiveDocs) { Remove-Item -LiteralPath $archiveDocs -Recurse -Force }
foreach ($file in (Get-ChildItem -LiteralPath $publish -File -Recurse)) {
    if ($file.Extension -in @(".wav", ".mp3", ".flac", ".ogg", ".opus", ".vst3")) {
        if ($file.FullName -eq (Join-Path $publish "docs\examples\silence.wav")) { continue }
        throw "Unexpected audio/plugin in package: $($file.Name)"
    }
}
$buildInfo = [ordered]@{
    version = $version
    source_tag = "v$version"
    source_commit = $commit
    source_tree = (& git -C $projectRoot rev-parse "HEAD^{tree}").Trim()
    profile = "WAV/MP3/FLAC/OGG/Opus import; ASIO disabled; beta test build"
    runtime = "win-x64"
    sdk = (& $Dotnet --version).Trim()
    build_utc = [DateTime]::UtcNow.ToString("o")
    signed = $false
    release_status = $ReleaseStatus
    binaries = [ordered]@{
        "WaveBenchPro.exe" = Get-Sha256 (Join-Path $publish "WaveBenchPro.exe")
        "WaveBench.Mcp.exe" = Get-Sha256 (Join-Path $publish "WaveBench.Mcp.exe")
    }
}
$buildInfo | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $publish "BUILD.json") -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = Join-Path $OutputDirectory "WaveBenchPro-$version-win-x64.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($publishRoot, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
$digest = Get-Sha256 $archive
"$digest  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath (Join-Path $OutputDirectory "SHA256SUMS.txt") -Encoding ASCII
Write-Host "Package: $archive"
Write-Host "Source commit: $commit"
Write-Host "SHA256: $digest"
