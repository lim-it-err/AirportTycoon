문서 상태: 작성완료

# REV-TKT-005-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 빌드/테스트/부팅 | `tools/smoke.ps1` | 통과 — 테스트 10/10, headless OK, exit 0 |
| (a) 지연→재배정→연쇄 해소 | `DelayInjectionAndReassignResolveRotationChain` 어서션 확인 | DelayInjected(deltaMin=number) → TurnAroundWarning → SlotReassigned → 새 슬롯 정시 출발까지 이벤트로 검증됨 |
| (b) Preview = 실제 일치 | `PreviewMatchesAppliedReassignResult` | 존재·통과 |
| (c) 지연 포함 결정성 | DeterminismSmokeTests 코드 확인 | M0Simulation + 랜덤/스케줄 지연 포함으로 보강, DelayInjected 포함 스트림 2회 비교 |
| REV-TKT-002-r1 이관 조건 | `OccupiedSlotReassignIsRejectedAndEmitsErrorEvent` | **반영 확인** — 이중 배정 거부 + ERROR 이벤트 테스트 존재 |
| DelayInjected 필드 | M0Simulation.cs:397 | flight/deltaMin(number)/reason 포함 |

## 지적 사항

- **[제안]** 스모크가 오프라인/네트워크 장애 시 NU1900(NuGet 취약성 감사 경고)이 `-warnaserror` 때문에 빌드 실패로 격상됨 — 이번 리뷰 중 실제 발생(일시적 네트워크 플레이크, 재시도로 해소). smoke.ps1 또는 csproj에 NU1900 NoWarn/감사 비활성화를 검토하면 게이트 신뢰성이 올라간다.
- **[프로세스 — 해소됨]** ReplayRunner 등 TKT-003 범위 구현물이 티켓 상태보다 먼저 존재했으나, 리뷰 작성 중 Codex가 TKT-003을 정식 need_review 로 올려 수명주기 불일치가 해소됨. 별도 조치 불필요.

블로커 0건 → finished.
