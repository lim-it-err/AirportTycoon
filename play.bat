@echo off
rem Airport Tycoon 실행 (개발 빌드 — 설치된 Godot 사용)
set "GODOT=%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.4.1-stable_mono_win64\Godot_v4.4.1-stable_mono_win64.exe"
if not exist "%GODOT%" (
    echo Godot 4.4.1 mono 를 찾을 수 없습니다: %GODOT%
    echo README.md 의 "로컬 실행 준비" 를 확인하세요.
    pause
    exit /b 1
)
start "" "%GODOT%" --path "%~dp0src\AirportTycoon.Game"
