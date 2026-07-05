$ErrorActionPreference = 'Stop'
$OutputEncoding = [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$dotnetBin = if ($env:DOTNET_BIN) { $env:DOTNET_BIN } else { 'dotnet' }
$godotBin = if ($env:GODOT_BIN) {
    $env:GODOT_BIN
}
else {
    Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.4.1-stable_mono_win64\Godot_v4.4.1-stable_mono_win64_console.exe'
}

$version = (Get-Content -Path (Join-Path $repoRoot 'VERSION') -Encoding UTF8 | Select-Object -First 1).Trim()
$buildRoot = Join-Path $repoRoot 'build'
$outputRoot = Join-Path $buildRoot ("AirportTycoon-v{0}" -f $version)
$publishRoot = Join-Path $buildRoot ("publish-v{0}" -f $version)
$projectRoot = Join-Path $repoRoot 'src\\AirportTycoon.Game'
$exportStageRoot = Join-Path $projectRoot 'build-export'
$exportStageExePath = Join-Path $exportStageRoot 'AirportTycoon.exe'
$exePath = Join-Path $outputRoot 'AirportTycoon.exe'
$capturePath = Join-Path $outputRoot 'boot-check.png'
$userLogsRoot = Join-Path $env:APPDATA 'Godot\app_userdata\AirportTycoon\logs'

function Invoke-Step {
    param(
        [string]$Name,
        [scriptblock]$Action
    )

    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "$Name failed (exit code: $LASTEXITCODE)"
    }
}

function Copy-RequiredFiles {
    param(
        [string]$DestinationRoot
    )

    New-Item -ItemType Directory -Force -Path $DestinationRoot | Out-Null
    Copy-Item -Path (Join-Path $repoRoot 'VERSION') -Destination (Join-Path $DestinationRoot 'VERSION') -Force

    $dataSource = Join-Path $repoRoot 'data'
    $dataDestination = Join-Path $DestinationRoot 'data'
    if (Test-Path $dataDestination) {
        Remove-Item -LiteralPath $dataDestination -Recurse -Force
    }

    Copy-Item -Path $dataSource -Destination $dataDestination -Recurse -Force
}

function Copy-DirectoryContents {
    param(
        [string]$SourceRoot,
        [string]$DestinationRoot
    )

    Get-ChildItem -Path $SourceRoot -Force | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $DestinationRoot $_.Name) -Recurse -Force
    }
}

Push-Location $repoRoot
try {
    if (-not (Test-Path $godotBin)) {
        throw "Godot executable not found: $godotBin"
    }

    if (Test-Path $outputRoot) {
        Remove-Item -LiteralPath $outputRoot -Recurse -Force
    }

    if (Test-Path $publishRoot) {
        Remove-Item -LiteralPath $publishRoot -Recurse -Force
    }

    if (Test-Path $exportStageRoot) {
        Remove-Item -LiteralPath $exportStageRoot -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
    New-Item -ItemType Directory -Force -Path $exportStageRoot | Out-Null

    Invoke-Step 'dotnet publish' {
        & $dotnetBin publish '.\src\AirportTycoon.Game\AirportTycoon.Game.csproj' -c Release -o $publishRoot
    }

    Invoke-Step 'godot export' {
        & $godotBin --headless --path '.\src\AirportTycoon.Game' --export-release 'Windows Desktop' $exportStageExePath
    }

    Copy-DirectoryContents -SourceRoot $exportStageRoot -DestinationRoot $outputRoot
    Copy-DirectoryContents -SourceRoot $publishRoot -DestinationRoot $outputRoot
    Copy-RequiredFiles -DestinationRoot $outputRoot

    $existingSessionDirectories = @()
    if (Test-Path $userLogsRoot) {
        $existingSessionDirectories = Get-ChildItem -Path $userLogsRoot -Directory | Select-Object -ExpandProperty FullName
    }

    $env:AIRPORTTYCOON_CAPTURE_BOARD = $capturePath
    $env:AIRPORTTYCOON_CAPTURE_EXIT = '1'
    $env:AIRPORTTYCOON_START_PAUSED = '1'
    $process = Start-Process -FilePath $exePath -PassThru
    $null = $process.WaitForExit(30000)
    if (-not $process.HasExited) {
        try {
            $process | Stop-Process -Force
        }
        catch {
        }

        throw "Export smoke timed out after 30 seconds."
    }

    if ($process.ExitCode -ne 0) {
        throw "Export smoke failed (exit code: $($process.ExitCode))"
    }

    if (-not (Test-Path $capturePath)) {
        throw "Export smoke capture was not created: $capturePath"
    }

    $newSession = Get-ChildItem -Path $userLogsRoot -Directory |
        Where-Object { $_.FullName -notin $existingSessionDirectories } |
        Sort-Object LastWriteTimeUtc -Descending |
        Select-Object -First 1

    if ($null -eq $newSession) {
        throw "No new user logs session directory was created: $userLogsRoot"
    }

    $simLogPath = Join-Path $newSession.FullName 'sim.jsonl'
    if (-not (Test-Path $simLogPath)) {
        throw "sim.jsonl was not created after export smoke: $simLogPath"
    }

    Write-Output "build output: $outputRoot"
    Write-Output "smoke log: $simLogPath"

}
finally {
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_BOARD -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_CAPTURE_EXIT -ErrorAction SilentlyContinue
    Remove-Item Env:AIRPORTTYCOON_START_PAUSED -ErrorAction SilentlyContinue
    Pop-Location
}
