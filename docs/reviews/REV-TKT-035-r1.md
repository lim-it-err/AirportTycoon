문서 상태: 작성완료

# REV-TKT-035-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-06 · 검증: 캡처 검토(tkt-035-fuel-preview.png) + 리뷰어 직접 테스트

## 판정 근거

- **연료 프리뷰 UI**: 드래그 중 `공중 대기 +6m / 여유 29m`(그린 배지) + `후속 1편 · 총 +21m`(앰버) + 재배정 프리뷰 패널에 편별 델타·연료 병기 — DESIGN.md §11-H 표기 스펙 그대로.
- **검사 7(연료 거부)**: `ArrivalReassignBeyondHoldingBudgetIsRejected` / `ShiftRotationBeyondHoldingBudgetIsRejected` — 재배정·시프트 양 경로 커버.
- **Fuel Emergency**: 예고(WARN)→선언(강제 슬롯+평판 하락), **예고 단계 도착 당기기(ETA 하한 내) 회피** 테스트 존재 — "못 막는 비상 + 회피 여지" 설계 의도 충족. 정산 사건 포함(`DaySummaryIncludesFuelEmergencyIncident...`).
- **리뷰어 직접 실행**: `--filter Tkt035` 7/7, 전체 **113/113** 통과. logging-policy 이벤트 2종 등재 확인.
- **스키마 문서**: codex는 규약대로 문서를 건드리지 않음 — 리뷰어(스펙 소유)가 scenario-schema.md **v1.4**로 `holdingBudgetMinutes` 등재 완료.

## 메모

- codex 노트의 남은 위험(비상 선언 `forcedSlot`이 현재 배정 슬롯 기록 — "강제 획득으로 타 편 밀림" 체감): 고밀도 충돌 케이스는 TKT-039(CJU 분산) 이후 실플레이에서 자연 검증 예정. 비차단.
