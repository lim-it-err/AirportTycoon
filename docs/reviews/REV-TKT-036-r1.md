문서 상태: 작성완료

# REV-TKT-036-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-06 · 검증: 리뷰어 직접 헤드리스 왕복 재현

## 판정 근거

- **리뷰어 직접 재현**: `AIRPORTTYCOON_NEXT_DAY_CYCLES=2` 헤드리스 Godot 실행 → exit 0, 크래시 없음 (정산→다음 날→새 세션→재정산 2회 왕복). crash.txt 신규 미생성.
- 수정 구조가 원인 2건을 모두 제거:
  1. **NRE**: [다음 날]이 `GetTree().ReloadCurrentScene()` 대신 씬 내부 세션 재시작으로 전환 — `_Ready`/`RebuildDetailPanelLayout` 재진입 경로 자체가 사라짐.
  2. **파일 잠금**: `DisposeCurrentSession()`이 `_session` null 처리 → 기존 세션 dispose → 새 로그 디렉터리로 새 세션 순서 보장 — sim.jsonl 재열기 IOException 해소.
- [다음 날] v1 동작 = 현재 시나리오 새 시드 재시작 + 상단 선택기 유지(다른 하루 선택 가능) — 티켓 정의 부합.
- 스모크 그린 (build -warnaserror / test 97/97 / headless).

## 메모

- crash.txt 3겹 그물의 첫 실전 성과 — 제보→스택→원인 특정까지 1분. 인프라 투자 회수 사례로 기록.
