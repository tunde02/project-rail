# Phase 3D ④ — 3D-1b Godot 스모크 러너

## 작업 범위
- 만든 것:
  - `game/Main.DevShot.cs`: `ISmokeScenario` 인터페이스 및 `--dev-smoke=<이름>` 러너로 일반화(기존 `--dev-shot=tuner|party` 하위 호환 유지). 4개 시나리오 구현:
    - `boot`: 3초 진행 후 대본·리스너 오류 없음, `DesktopListener` `keyboard target=ours` 단언
    - `window`: 마우스 미사용 상태에서 `Docked → Expanded → Collapsed → Docked` 전환마다 `WS_EX_LAYERED | TOOLWINDOW | NOACTIVATE`, `!APPWINDOW`, 창 Rect 일치 및 `SetClickThrough(true/false)`의 `WS_EX_TRANSPARENT` 비트 왕복 단언
    - `party`: `DevJumps.JumpToSectionClimaxReady` 후 `EmotionTunerPanel` 단계 `Ready → AwaitingScene → Completed` 전이 단언
    - `save-roundtrip`: 1회차 점프 후 저장 종료, 2회차 복원 후 정차·자원 일치 및 ~600초 1회 오프라인 정산·`OfflineReportBadge.Visible` 단언
  - `src/DesktopRail.Windows/WindowStyles.cs`: 확장 스타일 비트 조회용 `ExStyleSnapshot`·`ReadExStyle(hwnd)` 추가
  - `game/Main.Persistence.cs` · `game/Main.cs`: 시작 복원·정산 검증 상태 기록 및 스모크 중 강제 컷신 억제
  - `tests/DesktopRail.Core.Tests/GodotSmokeTests.cs`: `[Collection("GodotSmoke")]` + `[Trait("Category", "Godot")]` xUnit 래퍼 4종(`save-roundtrip`은 임시 `--save-dir`로 1회차 저장 뒤 `savedAtUtc`를 10분 전으로 수정해 2회차 실행)
  - `tools/run_checks.ps1`: `-Tier godot` 실행 시 게임 빌드(경고 0) 선행 추가
- 관련 커밋·브랜치: `phase-3d-4-smoke-runner`
- 관련 문서: `docs/PHASE3D_TECH.md` 5절, `docs/ai-log/assets/test-review/test_review_and_godot_testing.md` 2부

## 의도
- 3D-1a 저장·복구·Control 배지와 기존 오버레이 창 스타일·조율 파티 흐름을 외부 테스트 프레임워크(GdUnit4Net 등) 없이 실제 Godot 프로세스와 실제 HWND 경로에서 자동 검증하기 위해.
- 교차 검토 생략: `AGENTS.md` 60% 규칙 및 기존 `--dev-shot` 일반화 성격의 중간 요구치 단위.

## 방식
- 주 에이전트(Antigravity Gemini 4 Neon Medium)가 별도 브랜치 `phase-3d-4-smoke-runner`에서 직접 설계·구현·실기 스모크 검증.

## 지시문 — 원문
<details><summary>원문 펼치기</summary>

2026-11-28 00:32 KST (오너):
> 이번 작업은 브랜치를 따로 파서 진행해줘. 다음 단계로 넘어가자.

2026-11-28 01:02 KST (오너 — `KeyProbe --selftest` 사용자 PowerShell 직접 확인):
> dotnet run --project tools/KeyProbe -- --selftest
> selftest group1..4 = 0,0,0,2
> PASS

</details>

## 지시문 — 요지
- 새 브랜치에서 다음 단계인 Phase 3D 단위 ④(3D-1b Godot 스모크 러너)를 구현하고 검증.
- 에이전트 쉘에서 `KeyProbe --selftest`가 가상 키 입력 제약으로 `0,0,0,0`이 나와 `finish-unit` 절차에 따라 중단 보고 후, 오너가 직접 PowerShell에서 `PASS`를 확인해 검증을 마무리.

## 결과
- ① 데이터 검증(`Category=Data`): **9/9 PASS**
- ② 시뮬레이션(`Category!=Data&Category!=Godot`): **263/263 PASS** (단위 테스트 합계 272개)
- ③ 실제 실행 시나리오(`Category=Godot`): **4/4 PASS (12s)** (`boot`, `window`, `party`, `save-roundtrip`)
- 게임 빌드: 경고 0·오류 0
- 경제 시뮬레이터: `tools/economy_sim.expected.txt` 일치
- `KeyProbe --selftest`: 사용자 PowerShell에서 `selftest group1..4 = 0,0,0,2` **PASS** (에이전트 내장 쉘에서는 가상 키 `keybd_event`가 차단되어 `0,0,0,0` 발생)

## 사람의 판단
- 이번 작업은 별도 브랜치로 격리 진행하도록 지시("이번 작업은 브랜치를 따로 파서 진행해줘. 다음 단계로 넘어가자.").
- 에이전트 쉘 환경 제약으로 실패한 `KeyProbe --selftest`를 직접 로컬 PowerShell에서 실행해 정상 동작을 확인.

## 클라이언트 개발 관점 포인트
1. **실제 HWND·렌더러 기반 통합 검증**: 헤드리스가 아닌 실제 Windows 오버레이 창으로 실행해 Win32 확장 스타일(`WS_EX_LAYERED | TOOLWINDOW | NOACTIVATE | TRANSPARENT`)과 창 Rect 정합성을 자동 단언한다.
2. **시간 조작 기반 세이브 왕복 검증**: 임시 `--save-dir` 격리와 1·2회차 사이 `savedAtUtc` 10분 조작으로 실제 디스크 직렬화 → 앱 재실행 → 오프라인 정산 1회 보장 → Control 배지 표시까지 E2E로 잠근다.
3. **테스트 단계 분리**: 실제 창이 뜨는 테스트를 `[Trait("Category", "Godot")]`와 `[Collection("GodotSmoke")]`(직렬화)로 격리해 평상시 빠른 단위 테스트 흐름을 방해하지 않는다.
