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
    $useCuda = $false
} else {
    $nvidiaSmi = Get-Command "nvidia-smi" -ErrorAction SilentlyContinue
    $gpuDetected = $false
    if ($nvidiaSmi) {
        try {
            $out = & $nvidiaSmi.Source --query-gpu=name --format=csv,noheader 2>$null
            if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace(($out -join ""))) {
                $gpuDetected = $true
                Write-Host "Detected NVIDIA GPU: $(($out | Select-Object -First 1).Trim())"
            }
        } catch {
            $gpuDetected = $false
        }
    }
    $useCuda = $gpuDetected
    if (-not $useCuda) {
        Write-Host "No NVIDIA GPU detected — installing lightweight CPU PyTorch wheel."
    }
}

if (-not $useCuda) {
    & $venvPy -m pip install torch --index-url https://download.pytorch.org/whl/cpu
} else {
    Write-Host "Installing PyTorch (CUDA 12.8 wheel; falls back cleanly to CPU if needed)..."
    & $venvPy -m pip install torch --index-url https://download.pytorch.org/whl/cu128
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "CUDA wheel unavailable for this Python/OS; installing CPU wheel instead."
        & $venvPy -m pip install torch --index-url https://download.pytorch.org/whl/cpu
    }
}

& $venvPy -m pip install "open_clip_torch>=4.2.1" "soundfile>=0.12" "numpy>=1.26" "scipy>=1.11"
if ($LASTEXITCODE -ne 0) { throw "Failed to install CLAP2-M worker dependencies." }

Write-Host "Done! Audio-Critic CLAP2-M worker venv is ready."
Write-Host "Default model: 'laion/clap2-medium-audioxl-s1B' (Apache-2.0, 32 kHz mono, 16 kHz Nyquist)."
Write-Host "Only OSI-permissive Python packages were installed (open_clip_torch MIT, soundfile BSD, numpy/scipy BSD)."
Write-Host "The model weights download automatically from Hugging Face Hub on first critique_audio call."
