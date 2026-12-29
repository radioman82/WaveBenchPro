param(
    [string]$Python = "python",
    [string]$VenvPath = (Join-Path $env:LOCALAPPDATA "WaveBenchPro\AudioCritic\.venv"),
    [switch]$CpuOnly
)
$ErrorActionPreference = "Stop"

Write-Host "Creating isolated Audio-Critic venv at: $VenvPath"
$parent = Split-Path -Parent $VenvPath
if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }

if (-not (Test-Path -LiteralPath $VenvPath)) {
    & $Python -m venv $VenvPath
    if ($LASTEXITCODE -ne 0) { throw "Failed to create virtual environment." }
}

$venvPy = Join-Path $VenvPath "Scripts\python.exe"
& $venvPy -m pip install --upgrade pip

if ($CpuOnly) {
    & $venvPy -m pip install torch --index-url https://download.pytorch.org/whl/cpu
} else {
    Write-Host "Installing PyTorch (CUDA 12.8 wheel; falls back cleanly to CPU if needed)..."
    & $venvPy -m pip install torch --index-url https://download.pytorch.org/whl/cu128
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "CUDA wheel unavailable for this Python/OS; installing CPU wheel instead."
        & $venvPy -m pip install torch --index-url https://download.pytorch.org/whl/cpu
    }
}

& $venvPy -m pip install "transformers>=4.44" "soundfile>=0.12" "numpy>=1.26"
if ($LASTEXITCODE -ne 0) { throw "Failed to install CLAP worker dependencies." }

Write-Host "Done! Audio-Critic CLAP worker venv is ready."
Write-Host "Model 'laion/larger_clap_music_and_speech' will be downloaded automatically on first critique_audio call."
