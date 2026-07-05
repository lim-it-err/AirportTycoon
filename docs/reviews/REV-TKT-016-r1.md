문서 상태: 작성완료

# REV-TKT-016-r1 — 판정: 통과 (finished)

리뷰어: Claude / 2026-07-05

## 직접 검증 내역

| 항목 | 방법 | 결과 |
|---|---|---|
| 원커맨드 빌드 | 리뷰어가 `tools/build-exe.ps1` 직접 실행 | 성공 — `build/AirportTycoon-v{VERSION}/` 산출 (exe 93MB + pck + .NET 어셈블리 + VERSION + data 동봉) |
| 배포 부팅 | 스크립트 내장 export 스모크 + boot-check.png 확인 | 보드 정상 렌더 (사전 배정 게이트 계획 포함), `user://logs/session-*/sim.jsonl` 생성 — 로그 위치 분기 ✓ |
| 경로 이중화 | 개발 스모크(저장소 logs/) + 배포 스모크(user://) 모두 통과 | ✓ |
| README | Windows EXE 빌드 섹션 | ✓ |
| export_presets.cfg | 커밋 포함 확인 | ✓ |

## 지적 사항

- **[중요 — 문서화로 해소]** Godot의 내장 dotnet publish는 `DOTNET_BIN` 이 아니라 **PATH의 dotnet** 을 요구 — 리뷰어 첫 실행이 "SDK not found"로 실패, `$env:PATH` 앞에 `C:\Program Files\dotnet` 추가 후 성공. build-exe.ps1이 PATH에 dotnet 디렉토리를 자동 주입하도록 후속 보강 권장 (0.4.x 사소 항목 — 별도 티켓 없이 다음 손질 때).

블로커 0건 → finished. **0.3.1 패치 트랙(TKT-014/015/013/016) 전체 마감.**
