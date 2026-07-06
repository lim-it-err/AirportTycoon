문서 상태: 작성완료

# 로깅 정책

목적: **Claude가 게임을 눈으로 보지 않고도 로그만으로 기능을 검증**할 수 있어야 한다.
로그는 디버깅 수단이자 QA 리뷰의 1차 증거물이다.

## 구조

- Core 는 로깅 프레임워크에 직접 의존하지 않는다. `ISimEventSink` 인터페이스로 이벤트를 내보내고, 구현체(파일 기록, 콘솔, 테스트용 인메모리)는 바깥에서 주입한다.
- 출력 위치: `logs/session-{yyyyMMdd-HHmmss}/`
  - `sim.jsonl` — 시뮬레이션 이벤트 (JSONL, 1줄 = 1이벤트)
  - `game.log` — Godot 쪽 일반 로그 (부팅, 씬, 입력, 에러)
  - `crash.txt` — 미처리 예외 시 스택 + 마지막 시뮬 이벤트 200줄
- `logs/` 는 gitignore 대상.

## sim.jsonl 이벤트 형식

```json
{"t":"06:32:00","seq":1042,"type":"SlotAssigned","flight":"KE1201","runway":"RWY07","slot":"06:35"}
{"t":"06:35:10","seq":1043,"type":"AircraftLanded","flight":"KE1201","runway":"RWY07","delayMin":3}
{"t":"06:36:00","seq":1044,"type":"TaxiHold","flight":"KE1201","reason":"NoGateAvailable","at":"TWY-B2"}
{"t":"06:00:00","seq":4,"type":"StandAssigned","arrivalFlight":"KE1201","departureFlight":"KE1202","stand":"G3","standType":"contact-double","mode":"Planned","penaltyMin":0}
{"t":"06:36:00","seq":1045,"type":"StandAssigned","arrivalFlight":"KE1201","departureFlight":"KE1202","stand":"G3","standType":"contact-double","mode":"Automatic","penaltyMin":0}
{"t":"06:40:00","seq":1051,"type":"StandReassignRejected","flight":"KE1202","stand":"G3","reason":"AlreadyOccupied"}
{"t":"07:12:00","seq":1101,"type":"StandReleased","arrivalFlight":"KE1201","departureFlight":"KE1202","stand":"G3","standType":"contact-double","penaltyMin":0}
```

규칙:

- `t` 는 **시뮬 시간**(실시간 아님), `seq` 는 단조 증가 시퀀스.
- 모든 상태 전이는 이벤트다: 슬롯 배정/변경, 착륙/이륙, 유도로 대기 시작/해제, 게이트 점유/해제, 턴어라운드 단계, 지연 이벤트 발생, 승객 단계 변화, 버스 출발, 만족도 변동.
- 대기(TaxiHold)에는 반드시 `reason` 을 넣는다 — "왜 안 움직이는가"는 UI와 QA 양쪽의 핵심 질문.
- 게이트/스탠드 기능은 `StandAssigned` / `StandReleased` / `StandAssignmentRejected` / `StandReassignRejected` 를 사용한다.
- `StandAssigned` 는 `mode` 필드로 맥락을 남긴다. 현재 값은 `Planned`(세션 시작 시 사전 배정), `Automatic`(실제 점유 시작 시 자동 적용), `ManualPreference`(점유 시작 전 플레이어가 계획 변경), `Manual`(점유 중이 아닌 상태에서 플레이어가 즉시 재배정) 이다.
- 궁합 페널티가 있으면 관련 이벤트에 `penaltyMin` 을 기록한다. 플레이어의 점유 후 재배정 시도는 버그가 아니라 정상 거부이므로 `StandReassignRejected reason=AlreadyOccupied` 로 남기고 `ERROR` 로 승격하지 않는다.
- 버스 함대 이벤트는 `BusDispatched` / `BusReturned` / `BusQueueChanged` 를 사용한다. 리모트 하기 큐는 `TaxiHold reason=BusQueue`, 리모트 탑승 큐는 `BoardingHold reason=BusQueue` 로 남기고 `queuePosition` 을 포함한다.
- `BusDispatched` / `BusReturned` 최소 필드: `rotationId`, `flight`, `stand`, `phase`, `tripIndex`, `activeBuses`, `queuedTrips`.
- `BusQueueChanged` 최소 필드: `fleetCount`, `activeBuses`, `availableBuses`, `queuedTrips`.
- 승객 단계 변화는 `PassengerPhaseChanged` 를 사용한다. `phase` 값은 `onboard-arrival` → `deplaning` → `turnaround` → `boarding` → `departed` 순서를 따른다.
- 만족도 변화는 `SatisfactionChanged` 를 사용한다. 최소 필드: `score`, `delayMin`, `delayPenalty`, `onboardWaitMin`, `onboardWaitPenalty`, `remotePenalty`, `passengers`, `standType`.
- 만회 운항은 `RecoveryFlightTime` 을 사용한다. 최소 필드: `flight`, `aircraft`, `previousFlight`, `profile`, `savedMin`, `originalDelayMin`, `delayMin`.
- 인바운드 운항 상태 변화는 `InboundStatusChanged` 를 사용한다. 최소 필드: `flight`, `aircraft`, `status`(`scheduled`/`en-route`/`landed`/`cancelled`), `eta`, `delayMin`.
- 공중 대기 연료 임박/비상은 `FuelEmergencyWarning`(WARN) / `FuelEmergencyDeclared`(ERROR)를 사용한다. 최소 필드: `flight`, `aircraft`, `holdingMin`, `budgetMin`, `remainingMin`; 비상 선언은 `reputationDelta`, `forcedSlot`을 추가한다.
- 활주로 혼란 이벤트는 `CapacityForecast` / `RunwayCapacityChanged` / `RunwayClosed` / `AirborneHolding` / `DivertedAway` / `TaxiHold reason=RunwayClosed` / `RunwayReopened` / `GroundStop` / `GroundStopDelayApplied` / `GroundStopReleased` / `RecoveryWave` 를 사용한다. `DivertedAway` 는 `loss`, `RecoveryWave` 는 `affectedFlights` 를 포함해 복구 큐 입력으로 쓴다.
- 복구 큐 이벤트는 `RecoveryQueueConfirmed` / `RecoveryQueueRejected` 를 사용한다. 확정 이벤트는 `flights`(순서 CSV), `assignedCount`, `firstSlot`, `lastSlot`, `affectedFlights` 를 포함한다. (`PriorityDepartureGranted` 는 TKT-040에서 드래그 재정렬로 대체되어 폐기 — 2026-07-06)
- 경고 해소 이벤트(TKT-041): 경고 센터의 자동 제거는 Core 해소 이벤트만 근거로 한다 — `TurnAroundWarningCleared`(준비 여유 회복), `StandOverlapResolved`(겹침 해소, TKT-038 재사용). WARN 발생 이벤트와 같은 식별 필드(편명/기체)를 포함해 발생↔해소 짝이 로그만으로 추적돼야 한다.
- 장기 홀드 재경고(TKT-049): `GateHoldReminder`(WARN) — 게이트 대기 홀드 30분 경과마다 1회, `flight`/`holdStartedAt`/경과 분 포함.
- 이벤트 타입/필드를 추가·변경하면 이 문서의 목록도 같은 변경에서 갱신한다.

## 결정성과 리플레이

- Core 는 `ISimClock` + 시드 RNG만 사용한다 (`DateTime.Now`, 시드 없는 `Random` 금지).
- 세션 시작 시 `logs/.../replay.json` 에 시드 + 시나리오 + 플레이어 입력 로그를 기록한다.
- 플레이어 입력 로그에는 슬롯 재배정(`ReassignSlot`)뿐 아니라 스탠드 재배정(`ReassignStand`)도 포함된다.
- `dotnet run --project tools/ReplayRunner -- <replay.json>` 으로 같은 하루를 헤드리스 재실행 → 같은 `sim.jsonl` 이 나와야 한다 (결정성 테스트가 이를 검증).
- 버그 신고 = replay.json 첨부. 재현 논쟁이 없어진다.

## 레벨 가이드

| 레벨 | 용도 |
|---|---|
| ERROR | 불변식 위반 (슬롯 이중 배정, 음수 승객 등) — 발생 즉시 버그 |
| WARN | 게임적으로 나쁜 상황 (커퓨 위반 임박, 30분+ 대기) |
| INFO | 위의 상태 전이 이벤트 전부 |
| DEBUG | 경로 탐색, 스코어 계산 상세 — 기본 꺼짐 |
