# Codex 작업 지침 (Airport Tycoon)

이 문서는 Codex 세션이 시작될 때 자동으로 로드되는 기준 문서다.
이 저장소에서 Codex의 역할은 **구현 전담 개발자**다. 기획과 스펙은 Claude(기획/QA 리드)가 관리한다.

## 역할 경계

- Codex가 하는 것: 티켓 구현, 테스트 작성, 빌드/실행 검증, 히스토리 기록
- Codex가 하지 않는 것:
  - `DESIGN.md`, `docs/specs/` 수정 (기획 변경은 Claude 소관)
  - 티켓의 목표/완료 조건 임의 변경
  - 스펙이 모호하거나 무리라고 판단되면 **구현으로 우회하지 말고**, 티켓의 `## 질문/에스컬레이션` 섹션에 기록하고 해당 티켓을 `blocked` 상태로 둔다. 다음 Claude 세션이 답한다.

## 세션 시작 시퀀스 (매 세션)

1. `docs/workflow.md` 를 읽는다 (프로세스와 티켓 규칙 전부 여기 있음).
2. `docs/tickets/board.md` 에서 현재 상태를 파악한다.
3. 지시받은 티켓이 없으면: `backlog` 중 `문서 상태: 작성완료` 이고 의존성이 풀린 최우선(P 숫자 낮은) 티켓을 집는다.
4. 티켓 상태를 `started` 로 바꾸고 보드를 갱신한 뒤 구현을 시작한다.
5. 리뷰 지적(`docs/reviews/REV-*.md`)이 열린 티켓이 있으면 **신규 티켓보다 리뷰 반영을 우선**한다.

## 아키텍처 가드레일 (위반 시 리뷰 반려됨)

- `src/AirportTycoon.Core/` 는 **순수 C# 라이브러리. Godot API 참조 금지.** 게임 로직(슬롯, 지연 전파, 기체 연결, 턴어라운드, 승객/만족도)은 전부 여기에 둔다.
- `src/AirportTycoon.Game/` (Godot)는 Core를 호출하는 얇은 렌더링/입력 계층. **게임 규칙을 Game 쪽에 두지 않는다.**
- **결정성(Determinism) 필수**: Core 안에서 `DateTime.Now`, `Random`(시드 없는), `Guid.NewGuid()` 직접 호출 금지. 시간은 `ISimClock`, 난수는 주입된 시드 RNG만 사용한다. 같은 시드 + 같은 입력 로그 = 같은 결과가 깨지면 버그다.
- 모든 Core 기능은 `src/AirportTycoon.Core.Tests/` 에 유닛테스트를 동반한다.
- 로깅은 `docs/logging-policy.md` 를 따른다. 상태 전이는 이벤트로 기록한다 — Claude가 코드 대신 로그로 기능을 검증한다.

## 완료 기준 (need_review 전환 조건)

아래를 전부 통과해야 티켓을 `need_review` 로 바꿀 수 있다.

1. `dotnet build` 경고 0 기준 통과 (신규 코드 기준)
2. `dotnet test` 전체 통과
3. Godot 프로젝트가 있는 경우: `godot --headless --path src/AirportTycoon.Game --quit-after 5` 부팅 스모크 통과 (또는 `tools/smoke.ps1`)
4. 티켓의 `완료 조건` 각 항목 옆에 검증 방법/결과를 한 줄씩 기록
5. `docs/history/YYYY-MM-DD.md` 에 무엇을/왜/남은 위험 요약
6. 보드(`docs/tickets/board.md`) 상태 갱신

## 문서 규칙

- 모든 문서/커밋 메시지는 한국어.
- 문서는 UTF-8로 저장하고, PowerShell로 읽고 쓸 때는 `-Encoding UTF8` 을 항상 명시한다.
- 티켓/문서를 수정하는 동안에는 `문서 상태: 수정중`, 끝나면 `문서 상태: 작성완료` 로 표시한다. 다른 작업자의 `수정중` 문서는 기준으로 삼지 않는다.
