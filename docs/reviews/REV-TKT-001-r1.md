문서 상태: 작성완료

# REV-TKT-001-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 빌드 | `tools/smoke.ps1` (dotnet build -warnaserror) | 통과, 경고 0 |
| 테스트 | dotnet test | 1/1 통과 |
| headless 부팅 | godot --headless --quit-after 5 | 통과, `AirportTycoon.Core 0.1.0.0` 출력, exit 0 |
| Core 순수성 | `DateTime.Now / new Random() / Guid.NewGuid / using Godot` grep | 검출 0건 |
| 결정성 테스트 실체 | DeterminismSmokeTests.cs 코드 확인 | 같은 시드 2회 실행 스트림 비교 — 실제 검증임 |
| 로그 형식 | logs/session-*/sim.jsonl 확인 | t/seq/type 구조 — logging-policy 형식 준수 |
| smoke fail-fast | 스크립트 확인 (Invoke-Step + throw) | 단계 실패 시 비정상 종료 — 1차 지적 반영됨 |

## 지적 사항

- **[중요 → TKT-002에서 반영]** sim.jsonl 의 숫자 페이로드가 문자열로 직렬화됨 (`"delayMin":"7"`, `"stepCount":"3"`). logging-policy 예시는 JSON number (`"delayMin":3`). 리플레이 비교·델타 계산 도구가 생기면 타입 불일치가 바로 문제가 된다. 실제 이벤트를 만드는 TKT-002에서 숫자는 number로 직렬화할 것 (TKT-002 구현 메모에 추가해둠).
- **[제안]** 결정성 테스트에 부정 케이스(다른 시드 → 다른 스트림) 1개 추가하면 테스트 자체의 오탐(항상 통과) 위험을 줄일 수 있음.

블로커 0건 → finished 처리. 위 [중요]는 TKT-002 범위로 이관.
