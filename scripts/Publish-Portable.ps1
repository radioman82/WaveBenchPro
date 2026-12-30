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
[xml]$props = Get-Content -LiteralPath (Join-Path $projectRoot "Directory.Build.props")
$version = @($props.Project.PropertyGroup.Version | Where-Object { $_ })[0]
$fileVersion = @($props.Project.PropertyGroup.FileVersion | Where-Object { $_ })[0]
if (-not $version) {
    [xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot "WaveBenchPro.csproj")
    $version = @($project.Project.PropertyGroup.Version | Where-Object { $_ })[0]
    $fileVersion = @($project.Project.PropertyGroup.FileVersion | Where-Object { $_ })[0]
}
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
& $Dotnet restore (Join-Path $projectRoot "WaveBenchPro.csproj") --locked-mode
if ($LASTEXITCODE -ne 0) { throw "Restore failed." }
& $Dotnet publish (Join-Path $projectRoot "WaveBenchPro.csproj") -c Release -r win-x64 --self-contained true --no-restore -p:BetaProfile=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:ContinuousIntegrationBuild=true "-p:OutputPath=$(Join-Path $OutputDirectory 'build')" -o $publish
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
$identity = (Get-Item -LiteralPath (Join-Path $publish "WaveBenchPro.exe")).VersionInfo
if ($identity.FileVersion -ne $fileVersion -or $identity.ProductVersion -ne "$version+$commit") {
    throw "Release identity mismatch in WaveBenchPro.exe: $($identity.FileVersion), $($identity.ProductVersion)"
}
# Compressed audio sidecar DLLs are included alongside the EXE; ASIO is enabled.
foreach ($codec in @("FLAC.dll", "ogg.dll", "opus.dll", "vorbis.dll", "vorbisenc.dll", "vorbisfile.dll", "sndfile.dll", "mpg123.dll", "out123.dll", "syn123.dll", "libmp3lame.dll", "libmp3lame.64.dll")) {
    if (-not (Test-Path -LiteralPath (Join-Path $publish $codec))) { throw "Missing expected codec sidecar DLL: $codec" }
}
foreach ($name in @("LICENSE", "README.md", "README.de.md", "CHANGELOG.md", "CONTRIBUTING.md", "SECURITY.md", "THIRD-PARTY-NOTICES.md", "global.json", "packages.lock.json")) {
    Copy-Item -LiteralPath (Join-Path $projectRoot $name) -Destination $publish
}
foreach ($name in @("docs", "licenses", "skills")) {
    $destination = Join-Path $publish $name
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    Copy-Item -Path (Join-Path (Join-Path $projectRoot $name) "*") -Destination $destination -Recurse -Force
}
$archiveDocs = Join-Path $publish "docs\archive"
if (Test-Path -LiteralPath $archiveDocs) { Remove-Item -LiteralPath $archiveDocs -Recurse -Force }
foreach ($matrixDoc in @("FUNCTION_MATRIX.md", "WORKFLOW_MATRIX.md", "STATE_MODEL.md", "TEST_MATRIX.md")) {
    $matrixPath = Join-Path $publish "docs\$matrixDoc"
    if (Test-Path -LiteralPath $matrixPath) { Remove-Item -LiteralPath $matrixPath -Force }
}
foreach ($internalDir in @("internal")) {
    $d = Join-Path $publish "docs\$internalDir"
    if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force }
}
foreach ($internalDoc in @("TODO.md", "Release-Checklist.md", "onboarding_verbesserungsbericht-de.md", "onboarding_verbesserungsbericht.md")) {
    $p = Join-Path $publish "docs\$internalDoc"
    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force }
}
# Verify all relative Markdown and HTML href links resolve inside the packaged directory (A1)
$packageMdFiles = @(Get-ChildItem -LiteralPath $publish -Filter "*.md" -File) + @(Get-ChildItem -LiteralPath (Join-Path $publish "docs") -Filter "*.md" -Recurse -File)
$brokenLinks = @()
foreach ($md in $packageMdFiles) {
    $dir = $md.DirectoryName
    $text = Get-Content -LiteralPath $md.FullName -Raw
    $targets = @()
    foreach ($m in [regex]::Matches($text, '\[[^\]]+\]\(([^)#]+?)(?:#[^)]*)?\)')) { $targets += $m.Groups[1].Value.Trim() }
    foreach ($m in [regex]::Matches($text, 'href="([^"#]+?)(?:#[^"]*)?"')) { $targets += $m.Groups[1].Value.Trim() }
    foreach ($target in ($targets | Select-Object -Unique)) {
        if (-not $target -or $target -match '^(https?://|mailto:|file://)') { continue }
        # Source/repo links refer to GitHub/source files, not the portable binary package.
        if ($md.Name -eq "Architecture.md" -and $target -eq "../WaveBenchPro.csproj") { continue }
        if ($md.Name -eq "CONTRIBUTING.md" -and $target -like ".github/*") { continue }
        $resolved = Join-Path $dir $target
        if (-not (Test-Path -LiteralPath $resolved)) {
            $relMd = [IO.Path]::GetRelativePath($publish, $md.FullName).Replace('\', '/')
            $brokenLinks += "${relMd}: $target"
        }
    }
}
if ($brokenLinks.Count -gt 0) {
    throw "Broken link in package: $($brokenLinks -join '; ')"
}
foreach ($file in (Get-ChildItem -LiteralPath $publish -File -Recurse)) {
    if ($file.Extension -in @(".wav", ".mp3", ".flac", ".ogg", ".opus", ".vst3")) {
        if ($file.FullName -eq (Join-Path $publish "docs\examples\silence.wav")) { continue }
        throw "Unexpected audio/plugin in package: $($file.Name)"
    }
}
# License & compliance pack-gate (A5.3)
$nativeDeps = Get-Content -LiteralPath (Join-Path $publish "docs\NativeDependencies.json") -Raw | ConvertFrom-Json
foreach ($dep in $nativeDeps) {
    $dllPath = Join-Path $publish $dep.file
    if (-not (Test-Path -LiteralPath $dllPath)) { throw "Missing native dependency in package: $($dep.file)" }
    $actualSha = Get-Sha256 $dllPath
    if ($actualSha -ne $dep.sha256) { throw "SHA-256 mismatch for $($dep.file): expected $($dep.sha256), got $actualSha" }
}
foreach ($requiredNotice in @("THIRD-PARTY-NOTICES.md", "docs\LicenseStatus.md", "licenses\SOURCE_OFFER.md", "licenses\SOURCES.json", "licenses\mpg123-COPYING.txt", "licenses\libsndfile-COPYING.txt", "licenses\LGPL-2.0.txt", "licenses\LGPL-2.1.txt")) {
    if (-not (Test-Path -LiteralPath (Join-Path $publish $requiredNotice))) { throw "Missing required license/notice file: $requiredNotice" }
}
$sourcesJson = Get-Content -LiteralPath (Join-Path $publish "licenses\SOURCES.json") -Raw | ConvertFrom-Json
foreach ($src in $sourcesJson.sources) {
    $srcPath = Join-Path $publish ($src.file -replace '/', '\')
    if (-not (Test-Path -LiteralPath $srcPath)) { throw "Missing bundled source archive: $($src.file)" }
    $actualSrcSha = Get-Sha256 $srcPath
    if ($actualSrcSha -ne $src.sha256) { throw "Source archive SHA-256 mismatch for $($src.file)" }
}
foreach ($checkFile in @("THIRD-PARTY-NOTICES.md", "docs\LicenseStatus.md", "licenses\SOURCE_OFFER.md", "licenses\SOURCES.json")) {
    $hit = Select-String -LiteralPath (Join-Path $publish $checkFile) -Pattern "pending|TODO|require review|not been recovered|preparation inventory"
    if ($hit) { throw "Unresolved phrasing in $($checkFile): $($hit.Line)" }
}
$unpinned = Select-String -LiteralPath (Join-Path $publish "licenses\SOURCES.json") -Pattern "/(master|main)/"
if ($unpinned) { throw "Unpinned branch URL in licenses/SOURCES.json: $($unpinned.Line)" }
$buildInfo = [ordered]@{
    version = $version
    source_tag = "v$version"
    source_commit = $commit
    source_tree = (& git -C $projectRoot rev-parse "HEAD^{tree}").Trim()
    profile = "WAV/MP3/FLAC/OGG/Opus; ASIO & WASAPI; single-EXE (--mcp); beta test build"
    runtime = "win-x64"
    sdk = (& $Dotnet --version).Trim()
    build_utc = [DateTime]::UtcNow.ToString("o")
    signed = $false
    release_status = $ReleaseStatus
    license = "MIT"
    third_party_notices_sha256 = Get-Sha256 (Join-Path $publish "THIRD-PARTY-NOTICES.md")
    source_offer_sha256 = Get-Sha256 (Join-Path $publish "licenses\SOURCE_OFFER.md")
    binaries = [ordered]@{
        "WaveBenchPro.exe" = Get-Sha256 (Join-Path $publish "WaveBenchPro.exe")
    }
}
$buildInfo | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $publish "BUILD.json") -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = Join-Path $OutputDirectory "WaveBenchPro-$version-win-x64.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($publishRoot, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
# Verify packaged ZIP contents (A5.4)
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $entryNames = @($zip.Entries | ForEach-Object { $_.FullName })
    foreach ($mustPrefix in @("WaveBenchPro-$version/licenses/", "WaveBenchPro-$version/licenses/sources/", "WaveBenchPro-$version/licenses/SOURCE_OFFER.md", "WaveBenchPro-$version/THIRD-PARTY-NOTICES.md", "WaveBenchPro-$version/BUILD.json", "WaveBenchPro-$version/docs/UserGuide-de.md", "WaveBenchPro-$version/docs/first_steps-de.md", "WaveBenchPro-$version/docs/AI_SETUP-de.md")) {
        if (-not ($entryNames | Where-Object { $_.StartsWith($mustPrefix) })) { throw "ZIP verification failed: missing $mustPrefix" }
    }
    if ($entryNames | Where-Object { $_ -like "*docs/archive/*" }) { throw "ZIP verification failed: docs/archive must not be included" }
    if ($entryNames | Where-Object { $_ -like "*docs/TODO.md" -or $_ -like "*docs/Release-Checklist.md" -or $_ -like "*onboarding_verbesserungsbericht*" }) {
        throw "ZIP verification failed: internal docs must not be included"
    }
    if ($entryNames | Where-Object { $_ -like "*docs/Bedienungsanleitung.md" -or $_ -like "*docs/erste_schritte.md" }) {
        throw "ZIP verification failed: legacy renamed German doc names must not be included"
    }
    $archEntry = $zip.Entries | Where-Object { $_.FullName -eq "WaveBenchPro-$version/docs/Architecture.md" } | Select-Object -First 1
    if ($archEntry) {
        $reader = New-Object IO.StreamReader($archEntry.Open())
        try {
            $archText = $reader.ReadToEnd()
            if ($archText -match "WellenEditor") { throw "ZIP verification failed: docs/Architecture.md must not reference WellenEditor" }
        }
        finally { $reader.Dispose() }
    }
}
finally {
    $zip.Dispose()
}
$digest = Get-Sha256 $archive
$archiveName = [IO.Path]::GetFileName($archive)
$sumLine = "$digest  $archiveName`n"
$utf8NoBom = [System.Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText((Join-Path $OutputDirectory "SHA256SUMS.txt"), $sumLine, $utf8NoBom)
[IO.File]::WriteAllText((Join-Path $OutputDirectory "$archiveName.sha256"), $sumLine, $utf8NoBom)
Write-Host "Package: $archive"
Write-Host "Checksum: $(Join-Path $OutputDirectory "$archiveName.sha256")"
Write-Host "Source commit: $commit"
Write-Host "SHA256: $digest"
