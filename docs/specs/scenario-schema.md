문서 상태: 작성완료

# 시나리오 JSON 스키마 (v1)

작성: Claude / 근거: `ReplayScenarioLoader`·`FlightRotationPlan` 구현 (TKT-002/003/005 기준).
구현이 이 문서와 어긋나게 바뀌면 같은 변경에서 이 문서를 갱신한다 (갱신 주체: 스펙 변경이면 Claude, 구현 리팩터링 반영이면 Codex가 에스컬레이션으로 요청).

## 최상위

| 필드 | 타입 | 필수 | 설명 |
|---|---|---|---|
| `scenarioId` | string | ✓ | 시나리오 식별자 (로그 `SimulationStarted.scenario` 에 기록) |
| `runwayId` | string | ✓ | 활주로 ID. M0/M1은 1본만 지원 |
| `startTime` | string `"HH:mm"` | ✓ | 시뮬 시작 시각 |
| `endTime` | string `"HH:mm"` | ✓ | 시뮬 종료 시각 (이후 틱 진행 없음) |
| `rotations` | array | ✓ | 기체 로테이션(도착편+출발편 쌍) 목록 |

## rotations[] 항목

| 필드 | 타입 | 필수 | 설명 |
|---|---|---|---|
| `rotationId` | string | ✓ | 로테이션 식별자 (예: `ROT-001`) |
| `aircraftId` | string | ✓ | 기체 등록부호 (예: `HL7788`) |
| `arrivalFlightNumber` | string | ✓ | 도착 편명 |
| `departureFlightNumber` | string | ✓ | 출발 편명 (같은 기체) |
| `arrivalSlotTime` | string `"HH:mm"` | ✓ | 도착 활주로 슬롯 |
| `departureSlotTime` | string `"HH:mm"` \| null | — | 출발 슬롯. null/생략이면 미배정 → `ReadyForDeparture` 에서 `TaxiHold(NoDepartureSlot)` |
| `minimumTurnaroundMinutes` | int | ✓ | 최소 턴어라운드(분). 국내선 35 권장 |
| `plannedArrivalDelayMinutes` | int (기본 0) | — | 고정(결정적) 도착 지연 분 |
| `randomArrivalDelayMaxMinutes` | int (기본 0) | — | 시드 RNG 기반 도착 지연 상한(분). 0이면 랜덤 지연 없음 |
| `lateInboundTriggerTime` | string `"HH:mm"` \| null | — | 이 시뮬 시각에 late inbound 지연 주입 (`DelayInjected` 이벤트) |
| `lateInboundDelayMinutes` | int (기본 0) | — | late inbound 지연 분 |
| `lateInboundReason` | string (기본 `"LateInbound"`) | — | `DelayInjected.reason` 값 |

## 규칙

- 시각 문자열은 24시간 `"HH:mm"` (초 없음). replay.json 의 명령 시각만 `"HH:mm:ss"`.
- 필드명은 camelCase, 파서는 대소문자 무시(case-insensitive)지만 **데이터 파일은 camelCase 로 통일**한다.
- 숫자는 JSON number 로 쓴다 (문자열 금지).
- 시간 역전(도착 슬롯 > 출발 슬롯 등), 존재하지 않는 참조는 검증기가 명확한 에러로 거부해야 한다 (TKT-006 완료 조건 — 조용한 무시 금지).
- 파일 위치: `data/scenarios/*.json`. replay.json 의 `scenarioPath` 는 절대 경로 권장 (상대 경로는 실행 cwd 기준).

## 예시

```json
{
  "scenarioId": "gmp-day1",
  "runwayId": "RWY14R",
  "startTime": "06:00",
  "endTime": "23:00",
  "rotations": [
    {
      "rotationId": "ROT-001",
      "aircraftId": "HL8301",
      "arrivalFlightNumber": "KE1201",
      "departureFlightNumber": "KE1202",
      "arrivalSlotTime": "06:15",
      "departureSlotTime": "07:00",
      "minimumTurnaroundMinutes": 35,
      "randomArrivalDelayMaxMinutes": 10,
      "lateInboundTriggerTime": "06:05",
      "lateInboundDelayMinutes": 15,
      "lateInboundReason": "LateInbound"
    }
  ]
}
```
