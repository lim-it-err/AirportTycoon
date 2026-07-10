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

## v1.1 확장 — 게이트/스탠드와 기종 (M2, TKT-010)

### 최상위 추가 필드

| 필드 | 타입 | 필수 | 설명 |
|---|---|---|---|
| `stands` | array | M2부터 ✓ | 스탠드 목록 |

`stands[]` 항목: `{ "standId": "G1", "type": "contact-single" | "contact-double" | "remote" }`

### rotations[] 추가 필드

| 필드 | 타입 | 필수 | 설명 |
|---|---|---|---|
| `aircraftType` | string | M2부터 ✓ | `data/aircraft-types.json` 의 typeId 참조 (예: `B738`) |

### data/aircraft-types.json (신규 데이터 파일)

```json
{ "types": [
  { "typeId": "B738", "sizeClass": "narrow", "seats": 189, "baseTurnaroundMinutes": 35 },
  { "typeId": "B772", "sizeClass": "wide",   "seats": 340, "baseTurnaroundMinutes": 60 }
] }
```

### 궁합 규칙 (v1.1 기준값 — 밸런싱 대상)

- `narrow`: 모든 스탠드 정상 속도. `wide`: `contact-double` 만 정상, `contact-single` 은 턴어라운드 +15분, `remote` 는 +10분(버스 고정 페널티 — 버스 함대 모델은 M3에서 대체).
- 검증기: 미존재 `standId`/`aircraftType` 참조, `stands` 중복 ID 는 명확한 에러로 거부.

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

## v1.3 확장 — 승객·버스 (M3, TKT-017/018)

### rotations[] 추가 필드

| 필드 | 타입 | 필수 | 설명 |
|---|---|---|---|
| `loadFactor` | number 0.0~1.0 (기본 0.85) | — | 탑승률. 승객 수 = round(기종 seats × loadFactor) |

### 최상위 추가 필드

| 필드 | 타입 | 필수 | 설명 |
|---|---|---|---|
| `busFleet` | object | M3부터 ✓ | `{ "count": 3, "roundTripMinutes": 8 }` — 공항 보유 버스 대수(=기사 수 상한)와 왕복 소요(분). 김포 3대 기준 |

- 검증기: loadFactor 범위 밖, busFleet.count < 1 은 명확한 에러.

## v1.4 확장 — 공중 대기 연료 (0.5.x, TKT-035)

### rotations[] 추가 필드

| 필드 | 타입 | 필수 | 설명 |
|---|---|---|---|
| `holdingBudgetMinutes` | number (기본 35) | — | 인바운드 편의 공중 대기 여유(분). 도착 재배정/시프트로 이 여유를 초과하면 스냅 거부("연료 부족"). 소진 임박 시 `FuelEmergencyWarning`, 초과 시 `FuelEmergencyDeclared`(다음 슬롯 강제 획득 + 평판 하락). 기종별 재량 설정 |

- 검증기: 1 미만은 명확한 에러. 이벤트 정의는 docs/logging-policy.md 참조.

## v1.5 확장 — 커퓨 (0.6, TKT-064)

### 최상위 추가 필드

| 필드 | 타입 | 필수 | 설명 |
|---|---|---|---|
| `curfewTime` | "HH:mm" (김포 기본 23:00, 생략 시 커퓨 없음 — 제주) | — | 커퓨 시각. 이후 출발 슬롯 배정은 거부(검사 8 "커퓨 초과"), 실행 시점 초과 출발은 `CurfewViolation`(ERROR) + 평판 대형 페널티 + 정산 사건 필수 포함 |

## v1.2 확장 — 공항 레이아웃 데이터 (M2, TKT-011 관제탑 뷰)

**주의: 레이아웃은 프레젠테이션 데이터다.** Core 시뮬 규칙에 영향을 주지 않으며(지상 이동은 연출), Game/GameRuntime 계층만 소비한다. 파일 위치: `data/airports/{airportId}-layout.json` (예: `gmp-layout.json`).

```json
{
  "airportId": "GMP",
  "viewport": { "width": 1920, "height": 1080 },
  "nodes": [
    { "nodeId": "RW14R-THR", "x": 200, "y": 300, "kind": "runwayEnd" },
    { "nodeId": "HP-B1",     "x": 400, "y": 380, "kind": "holdPoint" },
    { "nodeId": "TX-B2",     "x": 600, "y": 420, "kind": "taxi" },
    { "nodeId": "STAND-G1",  "x": 700, "y": 560, "kind": "stand" }
  ],
  "edges": [
    { "from": "RW14R-THR", "to": "HP-B1", "kind": "runway" },
    { "from": "HP-B1", "to": "TX-B2", "kind": "taxiway" }
  ],
  "runways": [
    { "runwayId": "RWY14R", "thresholdNode": "RW14R-THR", "exitNode": "HP-B1", "active": true },
    { "runwayId": "RWY14L", "thresholdNode": "RW14L-THR", "exitNode": "HP-C1", "active": false }
  ],
  "standNodes": { "G1": "STAND-G1" }
}
```

규칙:
- `standNodes` 의 키는 시나리오 v1.1 `stands[].standId` 와 일치해야 한다 (검증: 시나리오의 모든 standId가 레이아웃에 존재).
- `kind`: `runwayEnd` | `holdPoint` | `taxi` | `stand` | `busGate` — M3부터 `busGate` 노드(터미널 버스 승강장)와 `busRoad` 엣지(버스 전용 동선, 유도로와 시각 구분: 가는 회색 점선) 사용. 리모트 스탠드는 busRoad 경로로 busGate와 연결되어야 한다 (검증 대상).
- `active: false` 활주로는 딤 렌더링 + 비활성 라벨 (DES-003 §1 — 김포 14L).
- 좌표는 viewport 기준 논리 좌표. 검증기: 미존재 노드 참조/고아 스탠드/중복 nodeId 는 명확한 에러.
