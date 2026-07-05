문서 상태: 작성완료

# REV-TKT-021-r1 — 판정: 통과 (finished) — **M3 마감**

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 스모크 | tools/smoke.ps1 | 그린, exit 0 |
| 프로파일 | `ScenarioLoaderParsesRecoveryProfileAndAppliesLccDefault` | recoveryProfile 파싱 + LCC(7C/LJ/TW/BX) aggressive 기본 ✓ |
| 발동 | `AggressiveRecoveryReducesNextArrivalDelayAfterLargeDepartureDelay` | 대지연 후 다음 레그 단축 ✓ |
| 미발동 | `RecoveryDoesNotApplyForNoneProfileOrSmallDepartureDelay` | none/소지연 부정 케이스 ✓ |
| 결정성 | `RecoveryFlightTimeRemainsDeterministic` | 시드 기반 ✓ |

블로커 0건 → finished. **M3 티켓 11장(017~021, 026~031) 전체 마감 → 0.4.0 확정.**
0.4.0 = 사용자 플레이테스트 피드백 전 항목 반영판: 사전 배정·잠금 / 로테이션 시프트(검사 6종) / 심층 캐스케이드 프리뷰 / 10분 간격 밀도 + 무겹침 보드 / 정산·평판 / 패널·토스트·Tab / LCC 만회.
