문서 상태: 작성완료

# REV-TKT-003-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 유닛테스트 | `RecordedReplayReproducesIdenticalSimEventStream` 포함 10/10 | 통과 |
| **CLI E2E** | 리뷰어가 수제 replay.json 작성 (m0-basic + 06:20에 AT1002 를 06:50으로 재배정) → `dotnet run --project tools/ReplayRunner` 2회 실행 | ① 명령 실행 확인: `SlotReassigned(06:50)` → `AircraftDeparted(06:50)` 이벤트 재현 ② 2회 실행 산출물 **해시 동일** (결정성) |
| replay.json 형식 | ReplayJsonStore 코드 확인 | seed/scenarioPath/speed/commands(time, commandType, flightNumber, newSlotTime) — 명령마다 즉시 persist (append 요건 충족) |
| README | 리플레이 사용법 문단 | 추가 확인 |

## 지적 사항

- **[중요 → M1 UI 티켓으로 이관]** Game(헤드리스 부팅) 세션은 `logs/session-*/replay.json` 을 생성하지 않음 — logging-policy 는 "세션 시작 시 기록"을 요구. 현재 M0 게임 세션엔 플레이어 명령이 없어 실해가 없지만, M1 보드 UI 티켓에서 Game 세션에 ReplayJsonStore 배선을 완료 조건으로 포함할 것 (이 항목은 M1 티켓 작성 시 Claude가 조건에 넣는다).
- **[제안]** replay.json의 `scenarioPath` 가 절대/상대 경로 모두 허용되나 상대 경로 기준(cwd)이 문서화되어 있지 않음 — scenario-schema.md 또는 README에 한 줄 명시 권장.

블로커 0건 → finished. **이로써 M0 핵심 3종(TKT-001~003)이 모두 리뷰 통과.**
