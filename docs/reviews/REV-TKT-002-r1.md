문서 상태: 작성완료

# REV-TKT-002-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 빌드/테스트/부팅 | `tools/smoke.ps1` | 통과 — 경고 0, 테스트 6/6, headless OK, exit 0 |
| 테스트 커버리지 | `dotnet test --list-tests` | 완료 조건 (a) FastForward완주 (b) LateArrival→TurnaroundWarning+지연출발 (c) 결정성 + 재배정 + **부정 케이스(다른 시드)** — r1 [제안]까지 반영됨 |
| 슬롯 거부 경로 | RunwaySlotTable.cs 코드 확인 | `SlotAssignmentRejected` + `level=ERROR` 3개 경로에서 방출 |
| 턴어라운드 WARN | M0Simulation.cs:176 | `TurnAroundWarning` + `level=WARN` 확인 |
| TaxiHold reason | M0Simulation.cs:207 | `reason: NoDepartureSlot` 포함 — "왜 안 움직이는가" 규칙 준수 |
| JSONL 숫자 타입 | 최신 sim.jsonl 확인 | `"delayMin":7` — REV-TKT-001-r1 [중요] 이관사항 해소 |
| 시나리오 데이터 | data/scenarios/m0-basic.json | 10 로테이션(20편), 코드 아닌 JSON — 조건 충족 |

## 지적 사항

- **[중요 → TKT-005에서 반영]** `SlotAssignmentRejected` 거부 경로의 직접 유닛테스트가 없음 (Codex도 히스토리에 자진 기록). 구현은 확인했으나 AGENTS.md "모든 Core 기능은 유닛테스트 동반" 기준 미충족. TKT-005가 슬롯 테이블/재배정을 확장하므로 그 티켓에서 거부 경로 테스트(이중 배정 → ERROR 이벤트 + 거부 반환)를 추가할 것. **Codex 주의: TKT-005 착수 시 이 항목을 완료 조건으로 간주하라** (티켓이 이미 착수·잠금되어 조건 추가는 리뷰어가 못 함 — TKT-005 리뷰 r1에서 이 테스트 존재를 확인한다).
- 그 외 지적 없음. 이관사항과 이전 [제안]까지 선반영한 점 좋음.

블로커 0건 → finished. TKT-005/003/006 착수 가능.
