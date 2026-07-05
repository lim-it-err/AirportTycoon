문서 상태: 작성완료

# REV-TKT-015-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| Core 테스트 | dotnet test (Core.Tests 단독, Game 제외) | 38/38 통과 |
| 사전 배정 | `PlannedStandAssignmentsAreEmittedAtSessionStart`, `BoardSnapshotShowsPlannedStandBlocksBeforeOccupancyStarts` | 시작 시 전 로테이션 Planned 배정 + 보드 노출 ✓ |
| 점유 후 잠금 | `StartedStandCannotBeReassigned`, `BoardSnapshotMarksStartedStandBlocksAsLocked` | 거부 + 스냅샷 잠금 플래그 ✓ |
| 트레이 예외 | `TaxiHoldFlightCanStillBeAssignedToAnotherStand` | ✓ |
| 리플레이 | `PreArrivalStandReassignRemainsReplayDeterministic`, `LegacyReplayStillReproducesPostOccupancyStandReassign` | 결정성 + **기존 세션 리플레이 호환 유지** ✓ (기대 이상) |

## 검증 방법 특이사항

- 리뷰 시점에 전체 스모크는 **TKT-013 WIP**(SlotBoardControl.cs:864 CS0108 — 진행 중 코드)로 빌드 실패 상태 — TKT-015와 무관함을 에러 위치로 확인, Core 단독 게이트로 검증.
- **[이관] 잠금 아이콘 시각 확인 + 커밋**: TKT-013 리뷰 시 스크린샷에서 점유 블록 잠금 표시를 함께 확인하고, 트리 그린 확인 후 TKT-015 변경분을 함께 커밋한다 (커밋 규칙 그린 게이트 준수).

블로커 0건 → finished. **이 티켓으로 사용자 플레이테스트 피드백("내려온 비행기를 옮기면 안 됨")이 게임 규칙이 됨.**
