문서 상태: 작성완료

# REV-TKT-038-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-06 · 검증: 코드 리뷰 + 리뷰어 직접 테스트 실행

## 판정 근거

- **정책 구현 확인** (`M0Simulation.TryAutoAssignStand`/`EnterStandOverlapHold` 2403~2478행): 사전 배정 스탠드가 점유 중이면 `StandOverlapHoldActive` 홀드 진입 — 자동 재배정/밀어내기/겹쳐 세우기 없음. 홀드 중엔 자동 배정 경로 자체가 차단(2410행)되고, **수동 `ReassignStand`만이 해소** + `StandOverlapResolved` 기록. DESIGN.md §11-A 4번(사용자 확정 "assign할 때까지 대기") 그대로.
- 사전 배정이 없는 일반 게이트 부족은 기존 `TaxiHold(NoGateAvailable)` 자동 경로 유지 — 4번 규칙의 범위(예측 경고를 해소 못 한 '확정 겹침')에 부합하는 분리.
- 만족도: 홀드 = TaxiHold 상태로 기존 기내대기 페널티 축 재사용 (방치의 대가 성립). `StandOverlapMaterialized(WARN)` 1회 발화 가드(`...Emitted` 플래그) 확인.
- **리뷰어 직접 실행**: `--filter Tkt038` 3/3, 전체 103/103 통과 (결정성/replay 포함). codex 스모크 그린 별도.

## [중요 → TKT-042 이관] (비차단)

- `StandOverlapMaterialized`의 사용자 대면 토스트가 전용 문구 없이 일반 폴백("운항 경고")으로 표시됨 — 핵심 게임플레이 순간이므로 전용 2줄 한글 필요: **"⚠ {stand} 스탠드 겹침 발생 — {arrival} 게이트 대기로" / "{occupiedBy}가 아직 스탠드에 있습니다 — 트레이에서 빈 스탠드로 배정하세요"**. 문구 소유 티켓인 TKT-042에 추가.
