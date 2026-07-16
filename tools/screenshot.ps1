param(
    [string]$OutputPath = "",
    [ValidateSet('board', 'tower')]
    [string]$View = "board",
    [int]$AdvanceMinutes = 0,
    [ValidateSet('', '1.5h', '3h', '6h')]
    [string]$BoardZoom = "",
    [string]$ScenarioPath = "",
    [string]$CollapsedStandGroups = "",
    [string]$DragFlight = "",
    [string]$DragSlot = "",
    [switch]$ClearDragBeforeCapture,
    [switch]$RotationShift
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
    $prefix = if ($View -eq 'tower') { 'tower' } else { 'board' }
    $OutputPath = Join-Path $repoRoot ("logs\{0}-capture-{1}.png" -f $prefix, (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
elseif (-not [System.IO.Path]::IsPathRooted($OutputPath)) {
    $OutputPath = Join-Path $repoRoot $OutputPath
}

if (-not [string]::IsNullOrWhiteSpace($ScenarioPath) -and -not [System.IO.Path]::IsPathRooted($ScenarioPath)) {
    $ScenarioPath = Join-Path $repoRoot $ScenarioPath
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
    if ($View -eq 'tower') {
        $env:AIRPORTTYCOON_CAPTURE_TOWER = $OutputPath
    }
    else {
        $env:AIRPORTTYCOON_CAPTURE_BOARD = $OutputPath
    }
    $env:AIRPORTTYCOON_CAPTURE_SIM_MINUTES = [Math]::Max(0, $AdvanceMinutes)
    $env:AIRPORTTYCOON_CAPTURE_EXIT = '1'
    if (-not [string]::IsNullOrWhiteSpace($BoardZoom)) {
        $env:AIRPORTTYCOON_CAPTURE_BOARD_ZOOM = $BoardZoom
    }
    if (-not [string]::IsNullOrWhiteSpace($ScenarioPath)) {
        $env:AIRPORTTYCOON_SCENARIO_PATH = $ScenarioPath
    }
    if (-not [string]::IsNullOrWhiteSpace($CollapsedStandGroups)) {
        $env:AIRPORTTYCOON_CAPTURE_COLLAPSED_STAND_GROUPS = $CollapsedStandGroups
    }
    if (-not [string]::IsNullOrWhiteSpace($DragFlight)) {
        $env:AIRPORTTYCOON_CAPTURE_DRAG_FLIGHT = $DragFlight
    }
    if (-not [string]::IsNullOrWhiteSpace($DragSlot)) {
        $env:AIRPORTTYCOON_CAPTURE_DRAG_SLOT = $DragSlot
    }
    if ($RotationShift) {
        $env:AIRPORTTYCOON_CAPTURE_DRAG_ROTATION = '1'
    }
    if ($ClearDragBeforeCapture) {
        $env:AIRPORTTYCOON_CAPTURE_CLEAR_DRAG = '1'
    }

    & $godotBin --path '.\src\AirportTycoon.Game' --quit-after 5
    if ($LASTEXITCODE -ne 0) {
        throw "Board capture run failed (exit code: $LASTEXITCODE)"
    }

    if (-not (Test-Path $OutputPath)) {
        throw "Board capture PNG was not created: $OutputPath"
    }

    Write-Output "$View screenshot saved: $OutputPath"
}
finally {
    Remove-Item Env:AIRPORTTYCOON_START_PAUSED -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_BOARD -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_TOWER -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_SIM_MINUTES -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_EXIT -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_BOARD_ZOOM -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_SCENARIO_PATH -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_COLLAPSED_STAND_GROUPS -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_DRAG_FLIGHT -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_DRAG_SLOT -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_DRAG_ROTATION -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_CLEAR_DRAG -ErrorAction SilentlyContinue
    Pop-Location
}
