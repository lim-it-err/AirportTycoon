문서 상태: 작성완료

# REV-TKT-043-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-06 · 검증: 코드 리뷰 + 리뷰어 직접 테스트 실행

## 판정 근거

- **수정 구조 확인** (`M0Simulation.ApplyDeepEvaluation` 1983~1994행): 전 편 플래그 리셋 제거. `RefreshPredictedTurnaroundWarning` 호출을 ① 슬롯이 실제 변경된 편(도착편명·**출발편명 양쪽** 매칭 — 출발만 민 경우도 커버) ② 예측 도착 지연 값이 변한 편으로 한정. 무관 편의 `TurnaroundWarningEmitted`는 불변 — 사용자 증상("막차 밀었는데 다른 애들이 난리")의 경로 자체가 사라짐.
- **해소 처리** (`RefreshPredictedTurnaroundWarning` 2016~2026행): 조건 해소 시 플래그만 false로 내리고 재발화 없음 — 티켓 조건 그대로. 해소 알림은 TKT-041 (a)안에서.
- **리뷰어 직접 실행**: `dotnet test --filter Tkt043` 3/3, 전체 스위트 **100/100 통과**. codex 스모크 그린 별도 확인.
- 결정성: 발화 억제는 이벤트 생략일 뿐 상태 계산 무영향 — replay 테스트 포함 전체 그린으로 확인.

## 메모

- codex 노트대로 스탠드 페널티 변경은 현재 deep 평가 입력에 없음 — TKT-041 경고 센터 작업 시 이 헬퍼 경로 재검증 조건을 그쪽 티켓 리뷰에서 확인 예정.
