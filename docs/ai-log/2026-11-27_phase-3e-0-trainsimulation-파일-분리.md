# Phase 3E ⓪ — `TrainSimulation` 파일 분리

## 작업 범위
- 만든 것: `src/DesktopRail.Core/TrainSimulation.cs` 1143줄 → 592줄. 새 파일 `TrainPreviewCalculator.cs`(213), `TrainSnapshotMapper.cs`(138), `CrewRoster.cs`(145), `TrainTypes.cs`(78), `TrainSimulation.Offline.cs`(69, `partial`). `MotionState` 대입 14곳을 `TransitionTo(next)`로 모음. 동작 변경 없음.
- 관련 커밋·브랜치: `cd58238`(코드 이동), 이 기록과 문서 갱신 커밋. 브랜치 `tunde02/split-train-simulation`.
- 관련 문서: `docs/PHASE3E_TECH.md` 2절 ⓪ 행, `docs/PHASE3D_TECH.md` 2절(단위 ① 설계와 결과), `docs/HANDOFF.md` 5절.

## 의도
- 다음 단위(① 사연 분리, ③ 선실 개수)의 작업자가 1143줄 파일을 통째로 읽지 않게 하려는 준비 작업이다(`AGENTS.md` 800줄 규칙).
- 설계 문서의 모델 배정(`PHASE3E_TECH.md` 6절)대로 기계적 이동은 Claude Sonnet 서브에이전트에 맡기고, 메인(Opus)은 지시서·검증·경계 보정만 했다. 완료 기준이 "테스트 무수정 PASS"로 기계적이라 다른 계열 교차 검토는 생략했다(같은 절의 규칙).

## 방식
1. 메인(Claude Opus 5.5, 데스크탑 앱)이 설계 문서에서 범위를 확인하고 브랜치를 만든 뒤 지시서를 썼다.
2. Sonnet 5.5 서브에이전트가 세 덩어리(미리보기·스냅샷·승무원) 분리와 `TransitionTo`를 하고 `run_checks.ps1`를 돌렸다. 결과 734줄로 600줄 기준 미달을 스스로 보고하고, 범위 밖이라 더 옮기지 않았다.
3. 메인이 diff를 원본과 대조했다: 승무원 위임의 `StateMutated` 발행 횟수(원본도 자동 배치 성공·실패 모두 1회), 미리보기·스냅샷 본문을 `sim.` 접두어를 지워 정규화한 비교(차이는 목록 접근 경로뿐).
4. 메인이 600줄 기준을 맞추려 타입 선언(`TrainCar`, 결과 record·enum)을 `TrainTypes.cs`로, 오프라인 정산을 `partial` 파일로 더 옮겼다. 이때 `sed` 줄 경계를 하나 잘못 잡아(요약 주석 1줄 삭제, `ClaimOfflineRewards` 끝 4줄 잘림) 명령 출력에서 바로 발견해 고치고, 원본과 diff로 다시 대조했다.
5. `run_checks.ps1` 전부 PASS 확인 뒤 코드 이동만 따로 커밋했다.

## 지시문 — 원문
오너:
> 다음으로 ⓪ 단위(TrainSimulation 파일 분리)를 시작

<details><summary>메인 → Sonnet 서브에이전트 지시서 원문 펼치기</summary>

```text
저장소: C:\Users\JSH\Documents\Workspace\project-rail (Godot 4.7 + C#, 브랜치 tunde02/split-train-simulation 이미 체크아웃됨). 보고는 한국어로.

## 할 일 — 동작 변경 없는 리팩터링
`src/DesktopRail.Core/TrainSimulation.cs`(1143줄)를 역할별 파일로 나눠 600줄 이하로 만든다. 설계 근거는 `docs/PHASE3D_TECH.md` 2절과 `docs/PHASE3E_TECH.md` 2절 ⓪ 행. 줄 번호는 현재 파일 기준.

1. `TrainPreviewCalculator.cs`: `GetUpgradePreview`(534-640), `GetAddCarPreview`(643-741)의 본문을 옮긴다. 읽기 전용 계산. `TrainSimulation`에는 같은 시그니처의 public 위임 메서드를 남긴다.
2. `TrainSnapshotMapper.cs`: `CaptureSnapshot`(949-990), `FromSnapshot`(991-1080, 손상 값 보정 포함)을 옮긴다. `TrainSimulation.CaptureSnapshot()`·`static TrainSimulation.FromSnapshot(...)`은 위임으로 남긴다.
3. `CrewRoster.cs`: 승무원 목록(`_crew`)을 가진 클래스. `AddCrew`(781), `TryAssignCrew`(803), `UnassignCrew`(834), `SuggestCrewSlot`(847-881) 로직을 옮긴다. `StateMutated` 이벤트 발행은 `TrainSimulation`의 위임 메서드 쪽에 남긴다(지금 발행하는 조건·순서 그대로). `Crew`, `SettledStoryCrewCount` 등 공개 API는 `TrainSimulation`에 그대로 둔다.
4. `MotionState =` 대입(272, 284, 292, 359, 364, 393, 430, 437, 456, 462, 479, 940, 개발용 1110·1116)을 `private void TransitionTo(TrainMotionState next)` 호출로 바꾼다. 지금은 대입만 하고 이벤트는 추가하지 않는다(나중에 출발 기적을 붙일 자리). 스냅샷 객체 초기화자 안의 `MotionState = ...`는 대상 아님.

## 하지 말 것
- 하중·탱크 공식 통합(`LoadMultiplierFor` 등) 금지 — 중복된 공식은 그대로 둔다.
- 동작·수치·공개 API 시그니처 변경 금지. 테스트 파일(`tests/`)과 `game/` 수정 금지. 다른 리팩터링(이름 바꾸기, 정리) 금지.
- 접근성 확대는 필요한 최소한만(예: 매퍼가 쓰는 setter를 `internal`로, 또는 `internal` 복원 메서드). `private` → `public` 금지. Core에는 InternalsVisibleTo가 없다.
- git commit 금지(메인 에이전트가 검증 후 커밋).

## 스타일
주변 코드처럼(같은 namespace, file-scoped 여부, 주석 밀도·한국어 주석 유지). 옮긴 메서드에 붙어 있던 주석은 같이 옮긴다. 새 클래스는 `internal`(`sealed`/`static` 적절히)로.

## 검증(직접 실행)
- `dotnet test` (솔루션 `DesktopRail.slnx`) 또는 PowerShell에서 `.\tools\run_checks.ps1` — 테스트 234개 무수정 통과, 게임 빌드 경고 0, 경제 시뮬레이터 기준 출력 동일이 완료 기준. run_checks는 결과를 `.checks/`에 남긴다.
- `TrainSimulation.cs` 줄 수 600 이하 확인.

## 보고
새 파일별 줄 수, 접근성을 바꾼 멤버 목록과 이유, TransitionTo로 바꾼 곳 개수, run_checks 각 줄 결과(PASS/FAIL 원문), 판단이 애매했던 점. 확인 못 한 것은 '불확실'로 쓴다.
```

</details>

## 지시문 — 요지
- 설계 문서가 정한 세 덩어리를 새 파일로 옮기고 원래 클래스에는 같은 이름의 위임만 남긴다.
- 상태 전환 대입 14곳을 한 메서드로 모은다(이벤트는 3D-2에서).
- 공식 통합·이름 바꾸기·테스트 수정은 하지 않는다. 접근성은 `internal`까지만.
- 완료 기준은 테스트 234개 무수정 통과와 600줄 이하.

## 결과
- `TrainSimulation.cs` 1143 → 592줄(서브에이전트 734줄 + 메인 추가 이동 142줄).
- `run_checks.ps1` 전부 PASS: 데이터 9 + 시뮬레이션 225 = 234개(테스트 무수정), 게임 빌드 경고 0, KeyProbe `--selftest`, 경제 시뮬레이터 = 기준 출력.
- 접근성 변경: 상태 setter 19개·필드 3개(`_cars`, 여관 버프 누적 2개)·`SumZone`을 `private` → `internal`(매퍼·계산기용, Core 어셈블리 안만). `public`으로 올린 것은 없다.
- 서브에이전트 사용량: 약 11만 토큰, 도구 호출 10회, 약 2분.
- 교차 검토: 생략(설계 문서 6절 규칙, 동작 변경 없음·테스트로 기계적 확인).

## 사람의 판단
- 이번 단위에서 오너가 새로 정한 것은 없다. 범위(공식 통합 제외)는 Phase 3E 설계 v0.2에서 이미 정해졌다.
- 600줄 기준을 맞추려 설계표에 없던 두 파일(`TrainTypes.cs`, `TrainSimulation.Offline.cs`)을 더 만든 것은 메인의 판단이다. 이유: 설계표의 세 덩어리만으로는 734줄이라 완료 기준을 못 채웠고, 남은 후보 중 순수 이동만으로 줄일 수 있는 것이 이 둘이었다(되돌리기 쉬운 결정이라 묻지 않음).

## 클라이언트 개발 관점 포인트
1. **아키텍처**: 큰 시뮬레이션 클래스를 "상태 소유자 + 읽기 전용 계산기 + 직렬화 매퍼 + 하위 목록 관리자"로 나누면서 공개 API는 위임으로 유지해 호출부(게임 계층·테스트)를 건드리지 않았다.
2. **이벤트 지점 준비**: 상태 전환을 `TransitionTo` 한 곳으로 모아 다음 단계(출발 기적 사운드)가 정상 출발만 골라 훅을 걸 수 있게 했다.
3. **검증 방식**: 테스트 통과만 믿지 않고, 옮긴 본문을 원본과 정규화 diff로 대조해 "이동 외 변경 없음"을 확인했다. 메인 자신의 줄 경계 실수도 이 대조로 다시 확인했다.
