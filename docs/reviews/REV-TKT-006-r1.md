문서 상태: 작성완료

# REV-TKT-006-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 범위 내 테스트 | `dotnet test --filter ScenarioValidation|GmpDay1` | 4/4 통과 |
| 데이터 구성 | gmp-day1.json 파싱 분석 | 로테이션 20(40편), 06:00~23:00, RWY14R, LCC 셔틀류 12개, 21시 이후 출발 4편 — 조건 충족 |
| 검증기 | ScenarioValidationTests | 미존재 활주로/기체 참조/시간 역전 → 한국어 명시 에러 확인 (티켓 검증 기록 + 테스트 통과) |
| 스키마 일치 | 필드명 대조 | scenario-schema.md v1과 camelCase 필드 일치 |

참고: 전체 스모크는 현재 **TKT-007 진행 중 코드**(GameSimulationSessionTests의 SetSpeed 직렬화 대소문자 불일치)로 실패 상태다. TKT-006 범위와 무관하며 TKT-007 리뷰에서 다룬다.

## 지적 사항

- **[중요 → TKT-009 발행]** gmp-day1에 지연 소스가 전무하다 (`plannedArrivalDelayMinutes`/`randomArrivalDelayMaxMinutes`/`lateInbound*` 전부 0/미설정). 티켓 조건에 없었으므로 반려 사유는 아니지만(조건 누락은 티켓 작성자 책임), 이대로면 M1 재미 검증에서 "지연 대응" 루프가 발동하지 않는다. 지연 프로파일 튜닝을 TKT-009로 분리 발행.
- **[제안]** 40편/17시간은 전반적으로 널널한 밀도 — 김포=튜토리얼 포지션엔 적정하나, M1 플레이테스트에서 압박이 부족하면 TKT-009에서 편수 증대도 함께 검토.
- **[프로세스 노트]** 커밋 규칙(=finished 시 커밋)은 이번엔 보류: TKT-006 잔여 변경이 TKT-007 WIP와 같은 파일들에 얽혀 있어 선택 커밋이 빌드 원자성을 해친다. TKT-007 finished 시 함께 커밋한다.

블로커 0건 → finished.
