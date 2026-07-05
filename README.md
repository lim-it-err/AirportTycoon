# Airport Tycoon

관제사에서 "이착륙 지시"를 뺀 공항 운영 시뮬레이션. 슬롯 배정과 지연 대응이 핵심이다.
기획 전체는 [DESIGN.md](DESIGN.md) 참조.

## 협업 구조

- **Claude** — 기획/디자인/QA ([CLAUDE.md](CLAUDE.md))
- **Codex** — 구현 ([AGENTS.md](AGENTS.md))
- 프로세스: [docs/workflow.md](docs/workflow.md) · 티켓 보드: [docs/tickets/board.md](docs/tickets/board.md)
- Codex 첫 세션: [.agents/codex-kickoff.md](.agents/codex-kickoff.md) 프롬프트 사용

## 기술 스택

- Godot 4.x (.NET) + C# (.NET 8)
- 시뮬 코어(`src/AirportTycoon.Core`)는 Godot 무의존 순수 C# — `dotnet test` 로 검증
- 로깅/리플레이: [docs/logging-policy.md](docs/logging-policy.md)

## 현재 스캐폴드

- `AirportTycoon.sln`
- `src/AirportTycoon.Core` — 결정성 기반 인터페이스, 더미 시뮬레이터, JSONL 이벤트 싱크
- `src/AirportTycoon.Core.Tests` — 같은 시드에서 이벤트 스트림이 동일한지 검증하는 결정성 스모크 테스트
- `src/AirportTycoon.Game` — Godot 부팅용 최소 씬, Core 버전 출력, `logs/session-*/sim.jsonl` 기록

## 로컬 실행 준비

- .NET SDK: 8.0.422 (winget `Microsoft.DotNet.SDK.8`, 설치됨)
- Godot: 4.4.1 .NET(Mono) (winget `GodotEngine.GodotEngine.Mono --version 4.4.1`, 설치됨)
- 이 머신의 실제 경로 (2026-07-05 기준):

```powershell
$env:DOTNET_BIN = 'C:\Program Files\dotnet\dotnet.exe'
$env:GODOT_BIN = "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.4.1-stable_mono_win64\Godot_v4.4.1-stable_mono_win64_console.exe"
```

(`C:\Godot\Godot_v4.4.1-stable_mono_win64\` 에 동일 버전 백업 사본이 하나 더 있음)

## 빌드와 스모크

```powershell
.\tools\smoke.ps1   # build + test + headless 부팅 스모크
```

성공 시 Godot 부팅 과정에서 저장소 루트의 `logs/session-*/sim.jsonl` 에 시뮬 이벤트가 기록된다.

리플레이는 `logs/session-*/replay.json` 을 기준으로 재실행한다. `dotnet run --project tools/ReplayRunner -- <replay.json>` 을 실행하면 동일한 시드·시나리오·재배정 명령 로그로 헤드리스 재생을 수행하고, replay 폴더 아래 `replay-output/sim.jsonl` 을 다시 생성한다.

## Windows EXE 빌드

```powershell
.\tools\build-exe.ps1
```

- 산출물: `build/AirportTycoon-v<VERSION>/AirportTycoon.exe`
- 동봉 파일: `VERSION`, `data/` (시나리오·기종·공항 레이아웃)
- 실행 로그: 개발 실행은 저장소 루트 `logs/`, 배포 EXE는 Godot 사용자 데이터 경로 `user://logs/`
- 스크립트는 `dotnet publish` + Godot export + EXE 직접 부팅 스모크까지 한 번에 수행한다.
