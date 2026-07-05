param(
    [string]$OutputPath = ""
)

$ErrorActionPreference = 'Stop'
$OutputEncoding = [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$godotBin = if ($env:GODOT_BIN) {
    $env:GODOT_BIN
}
else {
    Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.4.1-stable_mono_win64\Godot_v4.4.1-stable_mono_win64_console.exe'
}

if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $repoRoot ("logs\board-capture-{0}.png" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
elseif (-not [System.IO.Path]::IsPathRooted($OutputPath)) {
    $OutputPath = Join-Path $repoRoot $OutputPath
}

$outputDirectory = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($outputDirectory)) {
    New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
}

if (-not (Test-Path $godotBin)) {
    throw "Godot executable not found: $godotBin"
}

Push-Location $repoRoot
try {
    $env:AIRPORTTYCOON_START_PAUSED = '1'
    $env:AIRPORTTYCOON_CAPTURE_BOARD = $OutputPath
    $env:AIRPORTTYCOON_CAPTURE_EXIT = '1'

    & $godotBin --path '.\src\AirportTycoon.Game' --quit-after 5
    if ($LASTEXITCODE -ne 0) {
        throw "Board capture run failed (exit code: $LASTEXITCODE)"
    }

    if (-not (Test-Path $OutputPath)) {
        throw "Board capture PNG was not created: $OutputPath"
    }

    Write-Output "Board screenshot saved: $OutputPath"
}
finally {
    Remove-Item Env:AIRPORTTYCOON_START_PAUSED -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_BOARD -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_EXIT -ErrorAction SilentlyContinue
    Pop-Location
}
