문서 상태: 작성완료

# REV-TKT-011-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05 · 스크린샷: `logs/review-tkt011-tower-1310.png`, `logs/review-tkt011-tower-2152.png` (리뷰어 직접 캡처, -AdvanceMinutes 활용)

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 스모크 | tools/smoke.ps1 | 28/28, headless OK, exit 0 |
| 김포 도식 | 스크린샷 | RWY14R 활성 + **RWY14L 딤+"비활성" 라벨**, 유도로, 터미널 실루엣, G1~G3/R1 스탠드 (DES-003 §1) ✓ |
| 스탠드 표현 | 13:10 캡처 | G3 점유(OZ89xx), R1 리모트 점유 + **앰버 테두리 + +10m 페널티 배지** (DES-003 §4) ✓. 라벨 `⊫`/`🚌` 병기 ✓ |
| 커퓨 강조 | 22:00 캡처 | 커퓨 -01:00 앰버 강조 (DES-002 §1 규칙) ✓ |
| 뷰 토글/선택 공유 | HUD `[관제탑|보드]` 세그먼트 + 상세 패널 KE1201 유지 | ✓ |
| 카메라 | 하단 도움말 "우클릭 팬 · 휠 줌 · Tab 뷰 전환", 줌 1/2 | DES-003 §5 ✓ |
| 레이아웃 검증 | `LayoutLoaderRejectsScenarioStandWithoutMapping` | ✓ |
| 혼잡/대기 집계 | `TowerTrackerBuildsHoldQueueAndAmberCongestionFromTaxiHoldEvents`, `TowerTrackerMapsStandPenaltyAndOccupancyFromStandEvents` | 이벤트 기반 집계 로직 테스트 통과 (Game 자체 시뮬 금지 원칙 준수) |
| 스크린샷 도구 확장 | screenshot.ps1 -View tower -AdvanceMinutes | ✓ (이 리뷰에서 실사용) |

## 지적 사항

- **[제안]** 기체 아이콘이 원형 마커 스타일 — DES-003 §2는 ✈ 벡터 아이콘 지향. M2 폴리싱에서 교체 검토 (기능 무관).
- **[확인 한계 기록]** 유도로 대기 줄·혼잡 하이라이트의 "시각" 확인은 현 시나리오에서 대기 발생 시점 포착이 어려워 로직 테스트로 갈음. 드론 폐쇄/그라운드 스톱(M4) 이벤트 구현 시 자연스럽게 시각 검증됨 — 해당 티켓 리뷰에서 적체 스크린샷 필수로 요구할 것.

블로커 0건 → finished. **M2 잔여는 TKT-012뿐.**
