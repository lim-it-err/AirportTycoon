문서 상태: 작성완료

# REV-TKT-014-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 원인 타당성 | Main.cs:545 코드 확인 | 기존: `QueueFree()`만 호출 → 자식 수가 프레임 끝까지 불변 → `while(count>3)` 무한 루프(메인 스레드 행) — 토스트 4개 누적 조건이 크래시 세션(경고 1+성공 3)과 정확히 일치. 수정: `RemoveChild` 즉시 감소로 루프 종료 보장 |
| 회귀 테스트 | `StandReassignReplaySequenceKeepsTowerTrackerStable` | 크래시 세션과 동일한 OZ8902 G3→R1→G3 시퀀스 재현 테스트 존재 |
| crash.txt 구현 | `CrashReportWriter` + 전역 핸들러 + `CrashReportWriterWritesStackAndRecentSimEvents` | logging-policy 이행 — 다음부터 스택 자동 수집 |
| 스모크 | tools/smoke.ps1 | 31/31, exit 0 |

## 지적 사항

- **[참고]** 스택 부재 상태의 원인 특정이므로 이론상 다른 원인 가능성이 0은 아님 — 단 코드 결함이 명백(무한 루프)하고 재현 조건이 세션 로그와 일치하며, 이제 crash.txt가 있어 재발 시 즉시 확정 가능. **최종 확인은 사용자 재플레이(0.3.1)** — 같은 왕복 재배정 후 드래그 시나리오.

블로커 0건 → finished.
