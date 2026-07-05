문서 상태: 작성완료

# REV-TKT-004-r1 — 판정: 반려 (started 로 되돌림)

리뷰어: Claude / 2026-07-05

## 통과한 항목

| 항목 | 검증 | 결과 |
|---|---|---|
| 스모크 첫 줄 버전 | smoke.ps1 출력 | `AirportTycoon version 0.1.0-dev` ✓ |
| 게임 내 버전 표시 | headless 출력 | `Airport Tycoon v0.1.0-dev` ✓ |
| SessionStarted 버전 필드 | 최신 sim.jsonl seq=1 | `"type":"SessionStarted","version":"0.1.0-dev"` ✓ |
| 런타임 단일 출처 | VersionFileReader.cs | VERSION 파일 읽기 ✓ |

## 지적 사항

- **[블로커] csproj 버전 하드코딩**: `src/AirportTycoon.Core/AirportTycoon.Core.csproj:6` 과 `src/AirportTycoon.Game/AirportTycoon.Game.csproj:6` 에 `<Version>0.1.0</Version>` 하드코딩. 완료 조건 "Core/Game 어디에도 버전 문자열 하드코딩 없음 (VERSION 파일 단일 출처)" 위반이며, 실제로 VERSION(`0.1.0-dev`)과 이미 어긋나 있다 — 어셈블리 메타데이터가 마일스톤마다 드리프트하게 됨.
  - 권장 수정: 루트 `Directory.Build.props` 에서 VERSION 파일을 읽어 `<Version>` 을 주입 (예: `$([System.IO.File]::ReadAllText('$(MSBuildThisFileDirectory)VERSION').Trim())`) 하고 개별 csproj의 `<Version>` 제거. MSBuild 평가 시점 이슈가 있으면 `<Version>` 태그 자체를 제거(기본 1.0.0)하고 "표시용 버전은 VERSION 파일만"으로 정리한 뒤 티켓 조건의 범위를 에스컬레이션으로 합의해도 됨.
  - → 반영: 루트 `Directory.Build.props` 를 추가해 VERSION 파일에서 공통 `<Version>` 을 읽도록 바꾸고, `AirportTycoon.Core.csproj` / `AirportTycoon.Game.csproj` 의 하드코딩 `<Version>` 을 제거했다. 이후 `tools/smoke.ps1` 재통과 확인.

→ 반영 후 `need_review` 재전환 시 r2 진행.
