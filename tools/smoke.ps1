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

function Invoke-Step {
    param(
        [string]$Name,
        [scriptblock]$Action
    )

    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "$Name 실패 (exit code: $LASTEXITCODE)"
    }
}

Push-Location $repoRoot
try {
    if (-not (Test-Path $godotBin)) {
        throw "Godot executable not found: $godotBin"
    }

    Write-Output "AirportTycoon version $version"
    Invoke-Step 'dotnet build' { & $dotnetBin build '.\AirportTycoon.sln' -warnaserror }
    Invoke-Step 'dotnet test' { & $dotnetBin test '.\AirportTycoon.sln' --no-build }
    Invoke-Step 'godot headless boot' { & $godotBin --headless --path '.\src\AirportTycoon.Game' --quit-after 5 }
}
finally {
    Pop-Location
}
