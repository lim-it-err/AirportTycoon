문서 상태: 작성완료

# REV-TKT-027-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05 · 캡처: logs/review-tkt027-before/after.png

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 스모크 | tools/smoke.ps1 | 그린 (61/61) |
| 검사 1·2 (양측 슬롯 점유) | `ShiftRotationRejectsIfEitherDestinationSlotIsOccupied` | both-or-nothing ✓ |
| 검사 3 (스탠드 겹침) | `ShiftRotationRejectsIfShiftedStandWindowOverlapsSameStand` | ✓ |
| 검사 4 (시간 하한 max(now, ETA)) | `ShiftRotationRejectsArrivalBeforeCurrentTimeOrEta` + **`ArrivalSlotReassignRejectsSlotBeforeCurrentTimeOrEta`** | 시프트·개별 드래그 양쪽 적용 ✓ (도착 앞당김 금지 규칙 이행) |
| 검사 5 (커퓨) | M0Simulation.cs:870/935 거부 경로 코드 확인 | ✓ |
| 검사 6 (점유 후 잠금) | HasStandOccupancyStarted 거부(:909) + IsLocked | ✓ |
| 리플레이/결정성 | 전용 테스트 2종 | ✓ |
| 전후 캡처 | ROT-SHIFT 시나리오 before/after | 시프트로 겹침 해소 동작 확인 ✓ |

## 지적 사항
- 없음. 유효성 6종이 전부 테스트/코드로 추적 가능.

블로커 0건 → finished.
