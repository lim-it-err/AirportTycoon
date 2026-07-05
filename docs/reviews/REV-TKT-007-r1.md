문서 상태: 작성완료

# REV-TKT-007-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 스모크 | tools/smoke.ps1 | 통과 — 테스트 15/15 (직전 회차의 SetSpeed 직렬화 실패 해소 확인), headless OK |
| replay.json 배선 | headless 세션 로그 확인 | `logs/session-*/replay.json` 생성 — seed/scenarioPath(gmp-day1)/speed/metadata(version, scene) 기록 |
| **세션 재현 E2E** | 실제 게임 세션의 replay.json 을 ReplayRunner 로 재생, 원본 sim.jsonl(45줄)과 대조 | **원본이 재생 출력(124줄)의 완전한 접두** — 차이는 스모크 5초 조기 종료분뿐. 배속 변경 포함 재현은 `GameSessionReplayReproducesIdenticalSimEventStreamAcrossSpeedChanges` 테스트로 커버 |
| HUD/키맵 | Main.cs 코드 확인 | 배속 버튼 4종 + Space/1/2/3 단축키, 일시정지 토글 구현 |
| 토스트 | Main.cs:320 | WARN/ERROR 레벨 필터 → UI 토스트, ERROR 색 구분 |
| 아키텍처 | 프로젝트 참조 + Godot grep | **계층 우수**: Core(순수) ← Interop ← GameRuntime(Godot 무의존, 테스트 가능) ← Game(Godot). GameRuntime에 Godot 참조 0건 — 실시간 루프 로직이 테스트 가능 계층에 있음 |

## 지적 사항

- 없음. 특기: `AIRPORTTYCOON_START_PAUSED` 환경변수와 보드 캡처 경로 등 TKT-008 검증 편의 장치를 선제 구현함 — 리뷰/스크린샷 자동화에 활용 예정.

블로커 0건 → finished. 보류됐던 TKT-006 커밋을 이번 커밋에 포함 (트리 그린 확인됨).
