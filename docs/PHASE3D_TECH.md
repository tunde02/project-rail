# Phase 3D 기술 설계 — 저장·오프라인 정산 배지·3채널 오디오 (v0.2)

> 상태: **교차 검토 반영본(확정 후보)**. v0.1은 2026-11-26 작성, v0.2는 2026-11-27 Gemini(`gemini-4-neon-medium`, 오너가 구글 앱에서 실행) 교차 검토 11건을 반영했다(9절).
> 기준 계약은 `docs/PHASE3_TECH.md` 4.3절, 구조 변경 근거는 `docs/ai-log/assets/oop-analysis/oop_solid_analysis.md`(이하 "OOP 보고서"), 스모크 러너 근거는 `docs/ai-log/assets/test-review/test_review_and_godot_testing.md` 2부(이하 "테스트 보고서"), 검토 원문은 `docs/ai-log/assets/phase-3d/phase3d_design_review.md`.
> 이 문서는 4.3절 계약의 목적을 바꾸지 않고 **구현 위치와 순서, 그리고 4.3절이 정하지 않은 부분**을 정한다. 4.3절과 다르게 정한 곳은 "4.3절과 다름"으로 표시한다.

## 0. 이미 있는 것과 없는 것

3A~3C에서 Core 쪽은 대부분 준비됐다. 3D는 주로 게임 계층 연결이다.

| 영역 | 있음 | 없음 |
|---|---|---|
| 스냅샷 | `SaveGameSnapshot`(`Snapshots.cs:123`, `SchemaVersion=1`), `SnapshotJson` 양방향 정화, `AudioSettingsSnapshot`(`Snapshots.cs:98`) | 파일 저장·복구 코드 전부 |
| 정산 | `GameSession.LoadAndSettle`(`GameSession.cs:100-128`), `EnterOffline`/`SettleOffline`, `SessionFrameGuard.ProcessFrame` 결과 `FrameStepOutcome`(`SessionFrameGuard.cs:17-22`: `SettledOffline`, `Settlement`, `AutoClaimedOffline`, `SessionEndingRequested`, `AppliedRealtimeDelta`) | 차고 진입 순간을 알리는 필드 |
| 정산 표시 | 즉시 모드 단축 배지 `_offlineBadgeRect`("🌙 밤사이 정산", 클릭하면 바로 수령, `Main.Draw.cs:435-441`, `Main.Input.cs:218-226`, 배치 `Main.Layout.cs:295-297`), 최소화 뷰 정적 알림 점(`Main.Draw.cs:101`, `:139`), 자동 수령 토스트(`Main.cs:254-258`) | 시간·연료·톱니·대기 역이 담긴 요약 배지 |
| 스토리 대화 대기 | 오프라인·재실행에도 같은 역에서 대기(`PHASE3B2_TECH.md` 15.3절), 정산 결과에 `StoryHoldStationName`/`StoryHoldEntryIds` | 배지에 대기 역 표시 |
| 종료 | `Quit()`(`Main.cs:437-447`), `DesktopListener.OnSessionEndingSync`(`DesktopListener.cs:45`, 연결 안 됨) | 종료 시 저장 |
| UI 설정 | `user://ui_settings.json` 따로 저장(`Main.MiniTab.cs:19-57`, tmp → Move) | 통합 세이브로 합치기 |
| 오디오 | 설정 스냅샷, `NarrativePresentation.PlayAlertSound`(`StoryModels.cs:204`, 쿨다운·부재 반영 결과, 말풍선과 컷신 채널 모두) | 버스·플레이어·음원 전부. `PlayAlertSound`를 읽는 곳 없음 |
| 이벤트 | `TrainSimulation`의 `StepElapsed`·`StationArrived`·`FuelStalled`·`SectionAdvanced`·`StateMutated`(`TrainSimulation.cs:137-141`) | `GameSession` 바깥용 이벤트(공개 event 없음) |
| 메뉴 | 트레이 메뉴, 일반·확장·외부 뷰 우클릭 메뉴(`Main.Input.cs:288-296`) | 최소화 뷰 우클릭(지금은 무시, `Main.MiniTab.cs:88-108`) |
| 클릭 투과 | 최소화 뷰(`Collapsed`)만 탭 영역 밖 클릭 투과, 일반 바·확장 뷰·컷신은 불투과(`Main.Layout.cs:436-445`) | Control 노드 드래그 예외(⑤ 사운드 패널) |
| UI 방식 | 모든 화면이 `Main._Draw` 즉시 모드, 배율은 `_scale = DPI / 96`으로 수동 계산(`Main.Layout.cs:33`). Control은 `PopupMenu`·`StatusIndicator`뿐 | Control 장면 UI |

## 1. 오너 결정

| # | 날짜 | 질문 | 결정 |
|---|---|---|---|
| D1 | 11-26 | 3D 작업 분할 | 3단계(분해 → 3D-1 → 3D-2). **D4로 대체** |
| D2 | 11-26 | 음원 | **임시 합성음 + 자리만**. Python으로 간단한 wav를 만들어 뼈대를 확인하고, BGM은 빈 자리. 나중에 파일만 바꿔 끼우게 이름·경로를 정해 둔다 |
| D3 | 11-26 | 볼륨 UI | 오너 원문: "지금 축소 뷰에서는 우클릭을 해도 메뉴가 안보이는데, 여기에 메뉴를 추가하자. 들어갈 기능 중에 게임 종료, 사운드 채널별 볼륨 설정 등이 있고. 일반 뷰와 확대 뷰에서의 사운드 설정은 슬라이드 패널로 구현해." → 최소화 뷰 우클릭 메뉴 신설(종료, 채널별 볼륨·음소거 등), 일반·확장 뷰는 슬라이더 패널(Control 장면) |
| D4 | 11-27 | 교차 검토 M5(3D-1 과적)를 받아 단계를 다시 나눌지 | **5단위로 세분**: ① `TrainSimulation` 분해 → ② `ZonePresentation` → ③ 3D-1a 저장·복구·정산 배지 → ④ 3D-1b 스모크 러너 → ⑤ 3D-2 오디오. 단위마다 검증·병합 |
| D5 | 11-27 | 밤사이(오프라인) 정산에 금화 포함 여부 | **B안(50% 정산, 최대 12시간)**. 오너 원문: "B안. 업그레이드나 이런 자원은 쉽게쉽게 하는 게 맞아. 자원관리 게임이 아닌데 플레이어가 답답함을 느끼면 안돼." |
| 이전 | 11-26 | 3D 구조 변경(코드 구조 분석 기록) | 저장 분리(C1), 이벤트 구독 클래스(C2), `ZonePresentation`(C3), `TrainSimulation` 분해(C5), 3D 새 UI는 Control 장면 |
| 이전 | 11-26 | 스모크 러너 | 테스트 보고서 2부 추천안을 3D와 함께 |

AI가 정한 것(되돌리기 쉬움, 오너 확인 시 바꿈):
- **알림음 채널**(검토 M4): 컷신 채널도 말풍선과 같이 Core가 정한 `PlayAlertSound`를 그대로 따른다. 이유: Core가 이미 쿨다운·부재를 반영해 두 채널 모두 값을 계산하고(`StoryEngine.cs:769`, `:917-936`), 게임 쪽에서 채널별로 다르게 다루면 규칙이 두 곳으로 갈린다.

## 2. 단위 ① — `TrainSimulation` 분해 (동작 변경 없음)

3D가 스냅샷·오프라인 코드를 다시 읽기 전에 파일을 줄인다. 이유: 1143줄 파일을 워커가 매번 통째로 읽는다(AGENTS.md 800줄 규칙).

| 새 파일 | 옮길 것(현재 위치) | 비고 |
|---|---|---|
| `TrainPreviewCalculator.cs` | `GetUpgradePreview` 534-640, `GetAddCarPreview` 643-741 | 읽기 전용. `TrainSimulation`에는 같은 이름의 위임 메서드를 남긴다 |
| `TrainSnapshotMapper.cs` | `CaptureSnapshot` 949-990, `FromSnapshot` 991-1080 | 손상 값 보정 포함 |
| `CrewRoster.cs` | `AddCrew` 781, `TryAssignCrew` 803, `UnassignCrew` 834, `SuggestCrewSlot` 847-881 | 승무원 목록을 가진 클래스. `StateMutated` 발행은 `TrainSimulation` 위임 쪽에서 |

- 하중·탱크 공식 중복(미리보기 686-694 vs 원본 184-193)은 `LoadMultiplierFor(int nonEngineCars)` 같은 static 하나로 모은다.
- `MotionState =` 대입 14곳(272, 284, 292, 359, 364, 393, 430, 437, 456, 462, 479, 940, 개발용 1110·1116)을 `private void TransitionTo(TrainMotionState next)`로 모은다. ⑤에서 출발 기적을 붙일 자리다. 이 단위에서는 이벤트를 추가하지 않는다.
- **완료 기준**: 테스트 파일을 고치지 않고 `run_checks.ps1` 전부 PASS(234개), 경제 시뮬레이터 기준 출력 불변. `TrainSimulation.cs` 600줄 이하.
- 커밋: 이동 커밋과 공식 통합 커밋을 나눈다.
- **결과(11-27, Phase 3E ⓪로 진행, `cd58238`)**: 공식 통합은 Phase 3E 결정대로 하지 않았다. 표의 세 파일만으로는 734줄이라 `TrainTypes.cs`(`TrainCar`·결과 record·enum)와 `TrainSimulation.Offline.cs`(`partial`, `ApplyOffline`·`ClaimOfflineRewards`)를 더 떼어 584줄. 스냅샷은 표의 별도 클래스(`TrainSnapshotMapper`) 대신 `partial` 파일 `TrainSimulation.Snapshot.cs`로 두었다. 이유: 별도 클래스는 복원에 상태 setter 19개·필드 3개를 `internal`로 열어야 해서 Core 어디서나 코인·운행 상태를 바꿀 수 있게 되고 `TransitionTo` 단일 지점도 우회된다(오너 지적 뒤 보정). 원본 대비 접근성 변경은 미리보기 계산기가 쓰는 `SumZone`(`private` → `internal`) 하나. `TransitionTo` 14곳. 테스트 234개 무수정 PASS, 경제 기준 출력 동일.

## 3. 단위 ② — `ZonePresentation` (C3, 동작 변경 없음)

- OOP 보고서 C3 그대로: 구역 이름(`Name`, `ShortName`)·용어집 키(`GlossaryKey`)·강조색·차체·실내 팔레트를 `game/ZonePresentation.cs`(`ZoneLook`, `TrainSkin.TwilightDefault`, `TrainSkin.Active`)의 표 하나로 모은다. 실내 소품 그리기 switch는 옮기지 않는다.
- 3D-1에서 떼어 낸 이유(검토 M5): v0.1은 "배지 문구가 구역 이름을 쓴다"를 근거로 3D-1에 넣었지만, 배지에는 자원 이름과 역 이름만 들어간다. 저장 작업과 엮일 이유가 없어 작은 단위로 따로 한다.
- **이름 표기 통일은 오너 확인 항목**(현재 4곳에 3가지 표기). 구현 워커는 표기를 바꾸지 말고 현재 표기를 `Name`/`ShortName`으로 나눠 담는다. 통일안은 결과 보고에 표로 붙인다.
- 검증: `--dev-shot=tuner|party` 캡처 확인, `run_checks.ps1` PASS.
- **결과(11-27, 완료)**: `game/ZonePresentation.cs` 신설, `UiStyle.cs`·`Main.cs`·`Main.Draw.cs`·`ResourceView.cs`·`InteriorView.cs`·`InteriorView.Tooltip.cs`·`ExteriorView.cs` 7개 파일의 중복 구역 이름/색/팔레트를 `TrainSkin.Active` 단일 표로 통합. 오너 확인 결과 **A안 채택**(넓은 화면 `여관/객차` `Name` 통일, 좁은 일반 바 `여관` `ShortName` 유지) → `ResourceView`의 임시 공백 표기 제거 완료. `run_checks.ps1` 테스트·빌드 경고 0·경제 기준 일치 PASS, `--dev-shot=tuner|party` 캡처(`docs/ai-log/assets/phase-3d-2-zone-presentation/`) 정상 확인.

## 4. 단위 ③ — 3D-1a 저장·복구·정산 배지

### 4.1 저장 경계 (C1)

```text
Core
  ISaveStore                 ReadText(name) / WriteAtomic(name, text) / Quarantine(name, newName) / Exists(name)
  SaveRepository(store)      Load() → SaveLoadResult, Save(snapshot)
  SaveLoadResult             Kind: Fresh | Loaded | RecoveredFromBackup | Corrupt(격리 후 Fresh) | FutureSchema(ReadOnly)
  AutosavePolicy             ShouldSave(...) / MarkSaved(utcNow)          (4.2절)
  SessionEndCoordinator      OS 종료 핸드셰이크 상태(4.3절)
game
  UserDirSaveStore : ISaveStore   System.IO, 기준 폴더 = ProjectSettings.GlobalizePath("user://") 또는 --save-dir
tests
  InMemorySaveStore : ISaveStore  (WriteAtomic 도중 실패 흉내 옵션 포함)
```

- **4.3절과 다름**: 4.3절은 `game/SaveService.cs` 한 파일을 계획했다. 복구 정책을 xUnit으로 잡기 위해 Core의 `SaveRepository`와 게임의 `UserDirSaveStore`로 나눈다(OOP 보고서 C1).
- **파일**: `save.json`, `save.json.tmp`, `save.json.bak`, 격리 `save.corrupt.{yyyyMMddHHmmss}.json`(4.3절 그대로).
- **원자적 쓰기**(`UserDirSaveStore.WriteAtomic`): tmp에 쓰고 `FileStream.Flush(true)` → 대상이 있으면 `File.Replace(tmp, target, bak)`, 없으면 `File.Move(tmp, target)`. `File.Replace`는 대상이 없으면 예외라 분기가 필요하다. 메인 스레드 저장과 종료 폴백 저장이 겹치지 않게 lock으로 직렬화한다.
- **복구 정책**(`SaveRepository.Load`, L11):
  1. `save.json` 정상 → `Loaded`.
  2. `save.json` 없음 + `.bak` 있음 → `.bak` 읽기 → `RecoveredFromBackup`. `.tmp`만 남은 경우는 무시한다.
  3. `save.json` 파싱 실패(0바이트·공백·`SchemaVersion < 1`의 `InvalidDataException` 포함) → 격리 이름으로 옮기고 `.bak` 시도 → 둘 다 실패면 `Corrupt` → 새 게임.
  4. `SchemaVersion > 1`(`NotSupportedException`) → `FutureSchema`. **파일을 건드리지 않고** 읽기 전용 안전 모드. 이때 `Save()`는 아무것도 쓰지 않는다.
  5. 아무것도 없음 → `Fresh`.
- **읽기 전용 안전 모드 연결**(검토 M3): `Main`에 `_saveReadOnlyReason`을 두고 `CanAutoSave`(`Main.cs:206`), `HasPersistentError`(`Main.cs:176`), 배너 그리기 두 곳(`DrawStatusOrErrorBanner`, `DrawExpandedChrome`)에 연결한다. 지금은 `_storyLoadError`/`_listenerError`만 본다.
- **설정 변경과 dirty**(검토 M3): `GameSession`에 `UpdateUiSettings(UiSettingsSnapshot)`·`UpdateAudioSettings(AudioSettingsSnapshot)` 메서드를 추가해 그 안에서 `MarkDirty()`한다. 프로퍼티 setter에 넣지 않는다. 이유: 생성자(`GameSession.cs:29-30`)가 setter로 초기화하므로, setter에서 dirty를 세우면 생성·복원 직후부터 `IsDirty == true`가 되어 기존 테스트가 깨진다.
- **UI 설정 이전**(4.3절과 다름: 4.3절은 이 경우를 말하지 않는다): 통합 세이브의 `Ui`가 기준이다. `save.json`이 `Fresh`이고 `ui_settings.json`이 있으면 한 번 읽어 `Ui`로 옮긴다. `Loaded`·`RecoveredFromBackup`이면 `ui_settings.json`은 무시한다. 손상된 `ui_settings.json`은 경고만 내고 기본값을 쓴다. 이후 `ui_settings.json`은 읽지도 쓰지도 않고 **지우지 않는다**. 지금 `SaveUiSettings()`를 부르는 세 곳(`Main.Menus.cs:133`, `:219`, `Main.MiniTab.cs:150`)은 `UpdateUiSettings`로 바꾼다.

### 4.2 저장 시점

| 시점 | 방식 | 이유 |
|---|---|---|
| 정산 직후(`AppliedSeconds > 0`인 `LoadAndSettle`, 런타임 `SettleOffline`) | **즉시** | 정산으로 `OfflineSinceUtc`가 지워진 상태가 디스크에 늦게 남으면, 그 사이 강제 종료 시 재실행에서 이중 정산된다(검토 M2) |
| 차고 진입(잠금 60분 초과·절전·`SessionEnding`) | **즉시** | `OfflineSinceUtc`가 바로 남아야 유실이 없다. 감지는 `FrameStepOutcome`에 새로 추가하는 `EnteredGarage`로 한다(검토 M2, 지금은 이 필드가 없다) |
| 상태 변경(`IsDirty`) | 마지막 저장 뒤 5초 이상이면 그 프레임 `Advance` 뒤 저장 | 4.3절은 "dirty면 저장"이지만 `StateMutated`가 연속으로 오는 구간에서 매 프레임 쓰지 않게 한다. **4.3절과 다름** |
| 주기 | 60초 | 4.3절 그대로. dirty를 세우지 않는 연속 생산·주행 진행도 남긴다 |
| 종료(창 닫기, 트레이·최소화 뷰 메뉴 종료) | 즉시, `Quit()` 맨 앞 | 지금 `Quit()`에 저장이 없다 |
| OS 종료 | 4.3절 핸드셰이크 | 리스너 스레드에서 불린다 |

- 판정은 Core `AutosavePolicy.ShouldSave(canAutoSave, isDirty, forceImmediate, utcNow)`로 두고 xUnit으로 잠근다. `forceImmediate`는 위 "즉시" 행들이다. 프레임당 최대 1회.
- `Quit()`을 `Quit(int exitCode = 0, bool save = true)`로 나눈다(검토 M2). `_session is not null && CanAutoSave`일 때만 저장한다. 단일 인스턴스 조기 종료(`Main.Init.cs:27`, 세션 없음)와 스모크 실패 종료(`Quit(1)`), 캡처·측정 자동 종료(`Main.DevShot.cs:77`, `Main.Perf.cs:114`)는 `save: false`. 이 둘은 보통 `--no-save`로 돌지만(`run.cmd story`·`perf`) 인자에 기대지 않고 명시한다.
- `CanAutoSave == false`(`--no-save`, 대본 로드 실패, `FutureSchema`)면 어떤 경로로도 쓰지 않는다.
- 저장은 메인 스레드에서 동기로 한다. 세이브는 수 KB라 프레임 비용이 작다(구현 뒤 `--dev-perf`로 한 번 잰다).

### 4.3 OS 종료 핸드셰이크 (검토 H3 반영)

`OnSessionEndingSync`는 리스너 전용 스레드의 WndProc에서 불린다(`DesktopListener.cs:51`, `:235-252`). 정상 종료에서는 **두 번** 불린다: `WM_QUERYENDSESSION`(`isFinal=false`, 반환 1) → `WM_ENDSESSION(wParam≠0)`(`isFinal=true`, 반환 0). 다른 앱이 종료를 취소하면 `WM_ENDSESSION(wParam=0)` → `SessionEndingCancelled`만 오고 콜백은 불리지 않는다(`DesktopListener.cs:103-110`).

상태는 테스트할 수 있게 Core의 순수 클래스 `SessionEndCoordinator`가 가진다(시간·대기는 인자로 받는다).

| 들어오는 것 | 처리 |
|---|---|
| 콜백 `isFinal=false` | 이번 종료 회차를 새로 연다(`saved` 신호 Reset) → 메인 스레드에 저장 요청 → 최대 2초 대기 → 신호가 없으면 폴백 |
| 콜백 `isFinal=true` | 이번 회차에 이미 저장됐으면 **즉시 반환**. 아니면(`QUERYENDSESSION` 없이 온 경우 포함) 위와 같이 최대 2초 대기 → 폴백 |
| `SessionEndingCancelled`(메인 스레드) | 회차를 닫고 상태를 초기화한다. 다음 종료 시도는 새 회차 |
| 메인 스레드 | 다음 프레임에 `SessionEnding` → 차고 진입 → 즉시 저장(4.2절) → `saved` 신호 Set |
| 폴백 | `_lastSavedJson`(메인 스레드가 저장할 때마다 lock으로 남긴 직렬화 문자열)을 `ISaveStore.WriteAtomic`으로 쓴다. `_lastSavedJson == null`(아직 한 번도 저장 안 함)이면 쓰지 않는다 |

- `CanAutoSave == false`이면 콜백을 아예 연결하지 않는다.
- 폴백 저장에는 `OfflineSinceUtc`가 없을 수 있지만 재실행 정산이 `SavedAtUtc` 기준이라 잃는 것은 마지막 저장 뒤 최대 60초다.
- `ShutdownBlockReasonCreate`는 쓰지 않는다. 대기가 최대 2초라 종료를 막을 이유를 사용자에게 보일 필요가 없다고 판단했다. `DesktopListener.cs:43` 주석의 계획은 이 문서로 대체한다.
- 불확실(실측): ⑴ Windows가 응답을 기다리는 한도에 2초가 충분한지, ⑵ 종료 브로드캐스트 중 Godot 메인 창도 `WM_QUERYENDSESSION`을 받아 메인 스레드가 멈추는지. ⑵이면 매번 폴백이 돈다. 실기 로그오프 1회로 확인하고, 로그에 어느 경로로 저장됐는지 남긴다.

### 4.4 시작 순서 (검토 H1·H2 반영)

```text
_Ready
  대본·도감 로드 (실패 → CanAutoSave=false, 기존 배너)
  SaveRepository.Load()
    Loaded / RecoveredFromBackup →
        (session, settlement) = GameSession.LoadAndSettle(snapshot, chapters, utcNow,
                                    autoClaimIfBelowReportThreshold: true,
                                    codex: codex)
        settlement를 정산 배지에 직접 넘김. AppliedSeconds > 0이면 즉시 저장
    Fresh / Corrupt            → GameSession.CreateNew (Corrupt·Recovered는 토스트로 알림)
    FutureSchema               → CreateNew + _saveReadOnlyReason 설정(읽기 전용 + 영구 경고 배너)
  UI 설정 적용, 이벤트 구독, session.Start()
```

- `codex`를 **반드시** 넘긴다(Phase 3E ①에서 `autoHoldOnEventStation`은 제거됨).
- 시작 정산은 반환값으로만 배지에 전달한다. `LoadAndSettle`은 static이라 반환 전에는 구독자가 없다.
- `--dev-story`·`--dev-rich`의 자원 지급은 **새 게임에서만** 한다. `run.cmd story`는 `--no-save`라 지금과 같다.
- 새 개발 인자 `--save-dir=<경로>`: 저장 폴더를 바꾼다. 스모크 러너가 오너의 실제 세이브를 건드리지 않기 위해 필요하다.

### 4.5 정산 이벤트 (C2 중 3D-1a 몫)

- `GameSession.OfflineSettled(OfflineSettlement)`: **런타임 `SettleOffline` 전용**(검토 H2). 앱 시작 정산은 4.4절대로 반환값으로 처리한다.
- 정산 배지는 이 이벤트를 구독해 레이아웃을 갱신한다. 기존 L-B 토스트(이전 미수령 밤사이 정산이 새 짧은 정산에 의해 자동 수령된 안내)는 `Main.cs` 프레임 비교로 유지한다.
- 오디오용 이벤트(`StationArrived`, `TrainDeparted`, `FuelStalled`, `SectionAdvanced`, `EmotionUnlocked`, `NarrativeAlert`)는 ⑤로 옮겼다(검토 M5).
- 구독자는 `_ExitTree`에서 구독을 푼다.

### 4.6 정산 배지 (`OfflineReportBadge`, 첫 Control 장면)

- **4.3절과 다름**: 4.3절의 `OfflineReportOverlay.cs` 대신 `game/ui/OfflineReportBadge.tscn` + `.cs`.
- 4.3절 오너 결정 4 그대로: `AppliedSeconds >= 300`이면 비모달 배지, 미만이면 자동 수령.
- 내용: "🌙 밤사이 정산 ({시간})" / "금화 +NG · 연료 +N · 톱니 +N" (D5 B안). `[받기]` 버튼 하나(Phase 3E ①에서 스토리 정차 대기가 제거되어 대기 역 문구는 제외).
- **기존 즉시 모드 배지를 대체한다**(검토 M1): `_offlineBadgeRect`와 그 그리기·입력·배치 코드(`Main.Draw.cs:435-441`, `Main.Input.cs:218-226`, `Main.Layout.cs:295-297`)를 지운다. 최소화 뷰 정적 알림 점은 그대로 둔다.
- 표시 위치: 일반·확장 뷰는 바 오른쪽 위. 외부 주행 뷰는 지금처럼 HUD를 숨기므로 배지도 숨기고(`Main.Layout.cs:227-236`), 일반·확장 뷰로 돌아오면 보인다. 최소화 뷰는 배지 없이 알림 점만.

**Control 도입 규칙**(검토 H4, ⑤의 사운드 패널도 같은 규칙):
1. **표시 조건**: Control들을 담은 `CanvasLayer`는 `!_cutscene.IsActive && _state != DockState.Collapsed`일 때만 보인다. Control은 즉시 모드 화면보다 위에 그려지고 입력도 먼저 받으므로, 강제 컷신 위에 떠서 클릭을 가로채지 않게 한다. `CollapseToMiniTab()`(`Main.MiniTab.cs:75`)과 컷신 시작 시 사운드 패널은 닫고 배지는 숨긴다.
2. **클릭 투과**: 일반 바는 이미 항상 불투과다. 투과 판정이 있는 확장 5탭·컷신 분기(`Main.Layout.cs:446-463`)에 `IReadOnlyList<Rect2> ExtraOpaqueRects`(보이는 Control 사각형)를 더하고, 확장 5탭의 `_interior.IsDragging` 예외에 `IsAnyControlDragging`을 더한다(슬라이더를 끌다 패널 밖으로 나가도 드래그가 끊기지 않게).
3. **밖 클릭 닫기**: 전체 화면 백드롭을 깔지 않는다(뒤 UI·휠클릭이 막힌다). `Main._UnhandledInput` 앞단에서 패널 밖 클릭을 감지해 닫는다.
4. **배율**: 프로젝트가 자동 뷰포트 스케일을 쓰지 않고 `_scale`을 직접 계산하므로, `_scale`이 바뀔 때(`ApplyState`) Control `Theme`의 글꼴 크기·최소 크기를 `UiStyle`의 배율 함수로 다시 계산한다. 고정 `.tres` 값만 쓰지 않는다.
5. **포커스**: 모든 Control은 `FocusMode = None`. 창은 `NOACTIVATE` + `no_focus`라 키보드 포커스를 쓰지 않는다.
6. **실측 먼저**(불확실): 포커스 없는 창에서 Godot 4.7 `Button`·`HSlider`가 포커스를 빼앗지 않고 클릭·드래그를 받는지 아직 모른다. 3D-1a 구현 첫 커밋은 이것을 확인하는 최소 배지(버튼 하나)로 하고, 결과를 이 문서에 남긴 뒤 나머지를 만든다. 안 되면 즉시 모드 배지를 확장하는 쪽으로 돌아가고 오너에게 알린다.

### 4.7 3D-1a 완료 기준

- 종료 → 재실행 시 열차·스토리·도감·승무원·UI 설정 복원(수동 확인 + ④에서 자동화).
- L11 경우와 엣지(5절) xUnit 통과(`InMemorySaveStore`). 실제 파일로 `File.Replace` 경로 1회 확인.
- 정산 중복·유실 0건: 정산 직후·차고 진입 즉시 저장을 xUnit으로 확인.
- 배지: 5분 이상이면 뜨고, 닫으면 수령, 5분 미만은 조용히 수령. 대화 대기 역 표시. 기존 즉시 모드 배지 없음.
- 4.6절 6번 실측 결과 기록. 로그오프 1회 실측(4.3절 불확실).
- `run_checks.ps1` PASS, 빌드 경고 0.
- **결과(11-27, 구현 완료 — 실기 실측 대기)**:
  - Core(`src/DesktopRail.Core/Persistence/`): `ISaveStore`, `SaveRepository`(L11 복구·격리·미래 스키마 보호·`ui_settings.json` 1회 이전), `AutosavePolicy`(5초 dirty 디바운스·60초 주기·즉시 저장), `SessionEndCoordinator`(WM_QUERYENDSESSION/WM_ENDSESSION/취소·2초 타임아웃 폴백). `GameSession`(`UpdateUiSettings`/`UpdateAudioSettings`, 런타임 전용 `OfflineSettled`), `SessionFrameGuard`(`EnteredGarage`).
  - 게임: `UserDirSaveStore`(lock 직렬화·`Flush(true)`·`File.Replace`/`File.Move`·`--save-dir`), `Main.Persistence.cs`, 첫 Control 장면 `game/ui/OfflineReportBadge.tscn`+`.cs`(`FocusMode=None`, 동적 `_scale` 테마, 기존 즉시 모드 `_offlineBadgeRect` 제거), `Quit(exitCode, save)`.
  - 테스트: `PersistenceTests` 16개 추가(총 265개 PASS, 빌드 경고 0).
  - **실기 확인 결과(11-27 오너)**: #1 종료→재실행 복원 **OK**, #2 포커스 없는(`NOACTIVATE`) 창에서 `OfflineReportBadge`의 `[받기]` 버튼 클릭 & 비포커스 유지 **OK**(4.6절 6번 통과 → 3D-2 사운드 슬라이더 패널도 같은 Control 구조로 확정). 이어서 오너 결정 D5(오프라인 금화 50% 정산) 반영 완료. 로그오프 1회 실측은 추후 확인.

## 5. 단위 ④ — 3D-1b Godot 스모크 러너

테스트 보고서 2부 추천안: 외부 프레임워크 없이 기존 `--dev-shot` 자동 진행을 일반화한다. 3D-1a가 끝난 뒤에 해서 저장 결과를 독립적으로 검증한다(검토 M5).

- `Main.DevShot.cs`의 단계 switch를 `ISmokeScenario` 목록으로 바꾸고 `--dev-smoke=<이름>`으로 고른다. 실패하면 `Quit(1, save: false)`, 성공하면 `Quit(0)`.
- 시나리오(`AGENTS.md` "테스트 단계" ③):
  1. `boot`(스모크): 3초 진행, 예외·`ERROR` 로그 없음, 리스너 `keyboard target=ours`.
  2. `window`(스모크): 일반·확장·최소화 전환마다 확장 스타일 비트와 창 Rect 단언. 마우스는 쓰지 않는다.
  3. `party`(시나리오): 기존 `--dev-shot=party` 경로 + `EmotionTunerPanel` 단계 `Ready → AwaitingScene → Completed` 단언.
  4. `save-roundtrip`(시나리오): xUnit 래퍼가 임시 폴더로 `--save-dir`을 준다. 1회차: 28정차 점프 → 종료(저장). 래퍼가 `save.json`의 `savedAtUtc`를 10분 전으로 고친다(검토 M6). 2회차: 실행 → 정차 수·자원이 같고, 오프라인 정산이 약 600초로 한 번만 일어났는지(배지 표시 포함) 단언.
- xUnit 래퍼: `[Trait("Category", "Godot")]`. 기본 실행에서 빠지고 `run_checks.ps1 -Tier godot`로만 돈다. Godot 경로는 `run.cmd`와 같은 winget 탐색.
- F13 입력 스모크(보고서 4번)는 스캔코드 그룹 분류 확인이 먼저라 뺀다.
- **결과(11-28, 완료)**:
  - `game/Main.DevShot.cs`: `ISmokeScenario` 러너(`--dev-smoke=<이름>`)와 4개 시나리오(`boot`, `window`, `party`, `save-roundtrip`) 구현(기존 `--dev-shot=tuner|party` 유지, 실패 시 `Quit(1, save: false)`·타임아웃 25초 안전망). `src/DesktopRail.Windows/WindowStyles.cs`에 확장 스타일 비트 조회 `ReadExStyle` 추가, `Main.Persistence.cs`에 복원·정산 검증용 스냅샷 상태 기록, `Main.cs`에 시나리오 중 강제 컷신 억제.
  - `tests/DesktopRail.Core.Tests/GodotSmokeTests.cs`: `[Collection("GodotSmoke")]`(직렬 실행) + `[Trait("Category", "Godot")]` xUnit 래퍼 4종 구현(`save-roundtrip`은 임시 `--save-dir`로 1회차 저장 → `savedAtUtc` 10분 전 조작 → 2회차 복원·정산 1회·배지 표시 단언). `tools/run_checks.ps1`의 `-Tier godot`에 게임 빌드(경고 0) 선행 추가.
  - 검증: `.\tools\run_checks.ps1 -Tier godot` **4/4 PASS (12s)**, ① 데이터 9 + ② 시뮬레이션 263 = 272 PASS, 게임 빌드 경고 0, 경제 기준 일치 PASS, `KeyProbe --selftest` 사용자 PowerShell PASS(`0,0,0,2`).

## 6. 단위 ⑤ — 3D-2 3채널 오디오

### 6.1 이벤트 (C2 중 오디오 몫)

| 이벤트 | 발행 | 비고 |
|---|---|---|
| `StationArrived` | 내부 `OnStationArrived`(`GameSession.cs:301-311`) 끝 | 도착 종 |
| `TrainDeparted` | ①의 `TransitionTo`에서 `DockedAtStation`/`StayingAtStation` → `Running` **정상 출발만** | 연료 정지 회복(`StalledOutOfFuel → Running`, `TrainSimulation.cs:284`, `:940`)과 개발용 `EnsureRunningForDev`(`:1110`, `:1116`)는 내지 않는다(검토 M4) |
| `FuelStalled` | `TrainSimulation.FuelStalled` 전달 | 정지음 |
| `SectionAdvanced` | `TrainSimulation.SectionAdvanced` 전달 | |
| `EmotionUnlocked` | `TryUnlockCurrentEmotion` 성공 시 | 해금음 |
| `NarrativeAlert` | 말풍선·컷신 대기열에 `PlayAlertSound == true`인 항목이 들어갈 때 | 1절 "AI가 정한 것" |

- **순서 규칙**: 바깥용 이벤트는 `StoryEngine` 처리 뒤에 발행한다(H-1 계약, `GameSession.cs:186-187`). 큰 `dt` 한 프레임에 정차가 N번이면 이벤트도 N번이다. 둘 다 xUnit으로 잠근다.

### 6.2 버스와 플레이어

- `game/default_bus_layout.tres`: `Master` 아래 `ASMR`, `BGM`, `SFX`.
- `game/AudioController.cs`(Node, 6.1 구독자). 볼륨은 0..1 값을 `Mathf.LinearToDb`로 버스에 적용한다. **0이면 `LinearToDb`가 `-inf`이므로 음소거로 처리한다**(검토 M6). 음소거는 `AudioServer.SetBusMute`.
- 설정을 바꾸면 `GameSession.UpdateAudioSettings`로 dirty → 자동 저장.

| 채널 | 소리(임시) | 재생 규칙 |
|---|---|---|
| ASMR | `asmr_rail_loop.wav` | 주행 중 반복 재생, 정차·연료 정지·차고면 1초 페이드아웃 |
| BGM | `bgm_main.ogg` **빈 자리** | 파일이 없으면 조용히 건너뜀(경고 로그 1회) |
| SFX | `sfx_station_bell.wav`, `sfx_depart_whistle.wav`, `sfx_fuel_stall.wav`, `sfx_alert.wav`, `sfx_unlock.wav`, `sfx_ui_click.wav` | 이벤트당 1회. 같은 소리는 0.3초 안에 겹치지 않게 |

- 키 입력 클릭음(`KeyClickSfx`, 기본 꺼짐)은 설정 항목만 메뉴에 두고 소리는 `sfx_ui_click.wav`를 다시 쓴다.
- 부재(잠금) 중에는 Core가 `PlayAlertSound=false`를 준다. ASMR·BGM도 부재 중에는 멈추고 복귀하면 다시 재생한다.

### 6.3 임시 음원 생성

- `tools/gen_placeholder_audio.py`(표준 라이브러리 `wave`·`math`만): 사인파·감쇠·잡음으로 위 wav를 만든다. 44.1kHz 16bit mono, 각 2초 이하(루프는 4초).
- 파일은 `game/audio/`에 두고 `game/audio/README.md`에 "임시 합성음, 교체 시 같은 이름으로 덮어쓰기"를 적는다. 임시 음원은 바꿔 끼울 자리이고, 최종 음원은 오너가 고른다.

### 6.4 볼륨 UI (D3)

**최소화 뷰 우클릭 메뉴**(신설, `PopupMenu`): 지금은 최소화 뷰에서 우클릭이 무시된다(`Main.MiniTab.cs:88-108`). 미니 탭 위 우클릭을 받아 아래 메뉴를 연다.

```text
펼치기
외부 주행 뷰로 펼치기
소리 ▸  환경음 ▸ [✓]음소거 / 0% 25% 50% 75% 100%
        배경음 ▸ (같음)
        효과음 ▸ (같음)
        [ ] 키 입력 클릭음
항상 위
──────
종료
```

- 드래그(4dp 초과 이동)와 우클릭은 겹치지 않는다. 우클릭은 드래그 판정을 거치지 않는다.
- 트레이 메뉴에도 같은 "소리" 하위 메뉴를 붙인다. 메뉴 생성 코드는 하나로 만들어 두 곳에 쓴다.

**일반·확장 뷰 슬라이더 패널**(`game/ui/SoundPanel.tscn`, Control 장면, 4.6절 규칙 적용):
- 여는 곳: 일반·확장·외부 뷰 우클릭 메뉴의 "소리 설정…".
- 모양: 채널 3줄(이름 · 음소거 토글 · `HSlider` 0~100 · 값). 닫기 버튼. 패널 밖 클릭으로도 닫힌다(4.6절 3번).
- 등장: 창 오른쪽 끝에서 0.2초 미끄러져 들어온다.
- **일반 바 높이**: 일반 바에서는 채널 3개를 **가로 한 줄**로, 확장 뷰에서는 세로 3줄로 놓는다. 배율 100·125·150%에서 한 줄이 들어가는지 구현 때 확인하고, 안 들어가면 화면을 오너에게 보인다.
- 슬라이더 값은 끌 때 바로 버스에 반영하고, 놓을 때 `UpdateAudioSettings`.

### 6.5 3D-2 완료 기준

- 세 채널이 각자 볼륨·음소거되고 재실행 뒤 유지된다.
- 도착 종·출발 기적·연료 정지음·알림·해금음이 이벤트마다 1회 난다(0.3초 겹침 방지). 연료 회복과 개발 점프에서는 기적이 나지 않는다.
- BGM 파일이 없어도 오류 없이 동작한다.
- 최소화 뷰 우클릭 메뉴에서 종료·소리 설정이 된다. 슬라이더 패널이 뜨고, 패널 위 클릭과 드래그가 뒤 앱으로 새지 않는다.
- 사람 확인(`owner-check`): 소리 크기 균형, 패널 모양.
- **결과(11-28, 완료)**:
  - Core: `src/DesktopRail.Core/Audio/AudioLogic.cs`(`AudioChannel`·`AudioMath`·`SfxCooldownTracker`·`AmbientPlaybackPolicy`), `TrainSimulation.TrainDeparted`(정상 출발만 발행, 연료 회복·`EnsureRunningForDev` 제외), `StoryEngine.NarrativeAlertRaised`(말풍선·컷신 `PlayAlertSound==true`, 복원 시 억제), `GameSession` 6종 공개 이벤트(`StoryEngine` 처리 뒤 발행, H-1 계약). `DevJumps.SetLegProgressRatio`/`JumpToNextStation`의 불필요한 `DepartNow()` 제거로 개발 점프 기적 억제 확인.
  - 음원·버스: `tools/gen_placeholder_audio.py`로 7개 임시 WAV(`game/audio/*.wav`, 44.1kHz 16bit mono) 생성 + `game/audio/README.md`, `game/default_bus_layout.tres`(`Master` 아래 `ASMR`/`BGM`/`SFX`) + `project.godot` 등록. `bgm_main.ogg` 빈 자리(없으면 경고 1회 후 무시).
  - 게임·UI: `game/AudioController.cs`(무-import CLI 실행용 PCM WAV 폴백 포함, ASMR 1초 페이드아웃, SFX 0.3초 쿨다운 풀, 키 입력 클릭음), 최소화 뷰 우클릭 메뉴(`_miniMenu`, 드래그와 비충돌) 및 트레이 공용 "소리" 하위 메뉴(`Main.Menus.cs`), Control 슬라이더 패널 `game/ui/SoundPanel.tscn`+`.cs`(일반 바 가로 한 줄 / 확장 뷰 세로 3줄, 0.2초 슬라이드인, `FocusMode=None`, 밖 클릭 닫기, 드래그 중 버스 즉시 반영·놓을 때 저장).
  - 검증: `AudioTests` 8개 추가 → ① 데이터 9 + ② 시뮬레이션 271 = **280개 PASS**, 게임 빌드 경고 0, ③ Godot 스모크 **4/4 PASS(12s)**, 경제 시뮬레이터 기준 일치 PASS. 사람 확인(`owner-check`) 대기.

## 7. 테스트 계획 (신규)

| 대상 | 테스트 | 단위 |
|---|---|---|
| 분해 | 기존 234개 무수정 통과 | ① |
| `SaveRepository` | 정상 / `.bak`만 / `.tmp`만 / 손상 → 격리+`.bak` / `save.json`과 `.bak` 둘 다 손상 → `Corrupt` / 0바이트·공백 / `SchemaVersion < 1` / 미래 스키마 → 파일 불변·`Save()` 미기록 / 쓰기 도중 실패 → 이전 파일 유지 | ③ |
| `AutosavePolicy` | dirty 5초 디바운스, 60초 주기, `forceImmediate` 즉시, `canAutoSave=false`면 항상 false, 프레임당 1회 | ③ |
| 정산 저장 | `LoadAndSettle` 정산(`AppliedSeconds > 0`) 직후 즉시 저장, 차고 진입(`EnteredGarage`) 즉시 저장, 그 스냅샷으로 재실행해도 1회 정산 | ③ |
| 정산 배지 경계 | 299.9초 자동 수령 / 300.0초 배지, 대화 대기 중 재실행 시 `StoryHoldStationName` 전달(`codex`·`autoHoldOnEventStation` 인자 포함) | ③ |
| `SessionEndCoordinator` | `QUERY → END` 2회 호출에서 저장 1회·두 번째 즉시 반환, 취소 후 재종료 시 새 회차, 2초 타임아웃 폴백, `_lastSavedJson == null`이면 폴백 미기록 | ③ |
| UI 설정 이전 | `Fresh` + `ui_settings.json` → 1회 이전, `Loaded`면 무시, 손상 파일 → 기본값, 이전 뒤 원본 유지 | ③ |
| 설정 dirty | 생성·복원 직후 `IsDirty == false`, `UpdateUiSettings`/`UpdateAudioSettings` 뒤 true | ③ |
| `OfflineSettled` | 런타임 `SettleOffline`에서만 1회 | ③ |
| 스모크·시나리오(Category=Godot) | boot, window, party, save-roundtrip | ④ |
| 오디오 이벤트 | 발행 순서(Story 처리 뒤), 큰 `dt` 정차 N번 → N회, `TrainDeparted`는 정상 출발만 | ⑤ |
| 오디오 설정 | 볼륨 0 → 음소거(무한대 dB 없음), 메뉴 단계 값 ↔ 스냅샷 정규화(0..1), SFX 0.3초 겹침 방지, 부재 중 ASMR·BGM 정지·복귀 재개 | ⑤ |

## 8. 위임 계획

모델은 `AGENTS.md` 표를 따른다. 이 세션(Claude 데스크탑 앱)에서 바로 맡길 수 있는 것은 Claude 열이고, Gemini 몫은 지시문을 오너가 구글 앱에서 돌린다.

| 단위 | 맡을 곳 | 이유 |
|---|---|---|
| ① 분해 | Sonnet급 워커 | 기계적 이동, 테스트가 지켜 줌 |
| ② `ZonePresentation` | Sonnet급 워커 | 작고 캡처 비교로 확인 |
| ③ 3D-1a | Opus급 워커 | 스레드·저장 순서·첫 Control 실측이 얽혀 틀리기 쉬움 |
| ④ 3D-1b | Sonnet급 워커 | 기존 `--dev-shot` 경로 일반화 |
| ⑤ 3D-2 | Sonnet급 워커(볼륨 UI는 Control 규칙 재사용) | |
| 구현 교차 검토 | 구현과 다른 계열(③은 필수, 나머지는 크기에 따라) | `AGENTS.md` |

## 9. 교차 검토 반영표 (Gemini, 2026-11-26 보고, 2026-11-27 반영)

모든 지적을 코드로 확인했다. 틀린 지적은 없었다.

| # | 심각도 | 지적 요지 | 처리 | 위치 |
|---|---|---|---|---|
| H1 | 높음 | 시작 시 `LoadAndSettle`에 `codex`·`autoHoldOnEventStation` 누락 → 도감 비고 대기 역 정보 지워짐 | 반영. `GameSession.cs:123-125`에서 확인 | 4.4절 |
| H2 | 높음 | static `LoadAndSettle` 끝에서 `OfflineSettled` 발행 불가 | 반영. 이벤트는 런타임 전용, 시작 정산은 반환값 | 4.4·4.5절 |
| H3 | 높음 | OS 종료 콜백 2회 호출·취소 후 재진입·`CanAutoSave`·첫 저장 전 가드 누락, `ShutdownBlockReasonCreate` 미정 | 반영. `SessionEndCoordinator` 상태표, 미사용 이유 기록, 메인 스레드 정지 여부는 실측 | 4.3절 |
| H4 | 높음 | Control 도입 시 컷신 위 입력 가로채기, 슬라이더 드래그 중 투과, 밖 클릭 닫기, 수동 배율, 포커스 | 반영. Control 도입 규칙 6개, 포커스는 첫 커밋에서 실측 | 4.6절 |
| M1 | 중간 | 즉시 모드 정산 배지가 이미 있는데 "없음"으로 씀, 중복 표시 위험, 외부 뷰 정책 누락 | 반영. 0절 정정, 기존 배지 제거, 외부 뷰는 숨김 | 0·4.6절 |
| M2 | 중간 | 정산 직후 5초 디바운스 중 강제 종료 시 이중 정산, 차고 진입 감지 경로 없음, `Quit` 경로 구분 | 반영. 정산 직후·차고 진입 즉시 저장, `EnteredGarage` 필드, `Quit(exitCode, save)` | 4.2절 |
| M3 | 중간 | `FutureSchema`의 `CanAutoSave`·배너 연결 누락, setter에서 dirty 시 테스트 회귀 | 반영. `_saveReadOnlyReason` 연결 지점, `Update*Settings` 메서드 | 4.1절 |
| M4 | 중간 | 컷신 채널 알림음 미정, 출발 기적이 연료 회복·개발 점프에서도 울림 | 반영. 정상 출발만 기적, 알림음은 Core 값 그대로(1절 AI 결정) | 1·6.1절 |
| M5 | 중간 | 3D-1에 다섯 갈래 과적, `ZonePresentation` 포함 근거 틀림 | 오너 결정 D4로 5단위 세분 | 1·3·5절 |
| M6 | 중간 | 테스트 계획 누락(종료 핸드셰이크, 복구 엣지, UI 이전, 300초 경계, 오디오 0%·겹침·부재, 왕복 시각 조작) | 반영 | 5·7절 |
| L1 | 낮음 | 줄 번호 오차 5건, 일반 바 투과 설명이 옛 버전, 4.3절 대비 이름 변경 미표기 | 반영 | 0·2·4.1·4.6절 |

## 10. 열린 질문

| # | 질문 | 권장안 |
|---|---|---|
| Q1 | 구역 이름 표기 통일안(3절) | ② 워커가 현재 표기를 담은 뒤 통일안 표를 오너에게 보임 |
| Q2 | 일반 바 슬라이더 패널이 한 줄로 안 들어갈 때 | 패널을 띄우는 동안만 확장 높이로 전환. 구현 뒤 화면을 보고 정함 |
| Q3 | 종료 대기 2초와 Godot 메인 스레드 응답(4.3절) | 실기 로그오프 1회로 확인 |
| Q4 | 포커스 없는 창의 Control 입력(4.6절 6번) | ③ 첫 커밋에서 실측, 안 되면 즉시 모드로 |
| Q5 | 저장 dirty 디바운스 5초 | 5초. `--dev-perf`로 저장 비용을 잰 뒤 조정 |
