# Phase 3D 기술 설계 — 저장·오프라인 정산 배지·3채널 오디오 (초안 v0.1)

> 상태: **초안(교차 검토 전)**. 2026-11-26 작성. 기준 계약은 `docs/PHASE3_TECH.md` 4.3절, 구조 변경 근거는 `docs/ai-log/assets/oop-analysis/oop_solid_analysis.md`(이하 "OOP 보고서"), 스모크 러너 근거는 `docs/ai-log/assets/test-review/test_review_and_godot_testing.md` 2부(이하 "테스트 보고서").
> 이 문서는 4.3절 계약을 바꾸지 않고 **구현 위치와 순서, 그리고 4.3절이 정하지 않은 부분**을 정한다. 4.3절과 다르게 정한 곳은 "4.3절과 다름"으로 표시한다.

## 0. 이미 있는 것과 없는 것

3A~3C에서 Core 쪽은 대부분 준비됐다. 3D는 주로 게임 계층 연결이다.

| 영역 | 있음 | 없음 |
|---|---|---|
| 스냅샷 | `SaveGameSnapshot`(`Snapshots.cs:123`, `SchemaVersion=1`), `SnapshotJson` 양방향 정화, `AudioSettingsSnapshot`(`Snapshots.cs:98`) | 파일 저장·복구 코드 전부 |
| 정산 | `GameSession.LoadAndSettle`(`GameSession.cs:100`), `EnterOffline`/`SettleOffline`, `SessionFrameGuard.ProcessFrame` 결과(`SettledOffline`, `Settlement`, `AutoClaimedOffline`, `SessionEndingRequested`) | 정산 배지 UI. 지금은 진단 로그와 자동 수령 토스트뿐(`Main.cs:245-258`) |
| 스토리 대화 대기 | 오프라인·재실행에도 같은 역에서 대기(`PHASE3B2_TECH.md` 15.3절), 정산 결과에 `StoryHoldStationName`/`StoryHoldEntryIds` | 배지에 대기 역 표시 |
| 종료 | `Quit()`(`Main.cs:437-447`), `DesktopListener.OnSessionEndingSync`(`DesktopListener.cs:45`, 연결 안 됨) | 종료 시 저장 |
| UI 설정 | `user://ui_settings.json` 따로 저장(`Main.MiniTab.cs:19-56`, tmp → Move) | 통합 세이브로 합치기 |
| 오디오 | 설정 스냅샷, `NarrativePresentation.PlayAlertSound`(`StoryModels.cs:204`, 쿨다운 반영 결과) | 버스·플레이어·음원 전부. `PlayAlertSound`를 읽는 곳 없음 |
| 이벤트 | `TrainSimulation`의 `StepElapsed`·`StationArrived`·`FuelStalled`·`SectionAdvanced`·`StateMutated`(`TrainSimulation.cs:137-141`) | `GameSession` 바깥용 이벤트(공개 event 없음) |
| 메뉴 | 트레이 메뉴, 일반·확장·외부 뷰 우클릭 메뉴(`Main.Input.cs:288-296`) | 최소화 뷰 우클릭(지금은 무시, `Main.MiniTab.cs:88-106`) |
| UI 방식 | 모든 화면이 `Main._Draw` 즉시 모드. Control은 `PopupMenu`·`StatusIndicator`뿐 | Control 장면 UI |

## 1. 오너 결정 (2026-11-26)

| # | 질문 | 결정 |
|---|---|---|
| D1 | 3D 작업 분할 | **3단계**: ① `TrainSimulation` 분해(동작 변경 없음) → ② 3D-1 저장·복구·정산 배지·이벤트 구독·스모크 러너 → ③ 3D-2 오디오. 단계마다 검증·병합 |
| D2 | 음원 | **임시 합성음 + 자리만**. Python으로 간단한 wav를 만들어 뼈대를 확인하고, BGM은 빈 자리. 나중에 파일만 바꿔 끼우게 이름·경로를 정해 둔다 |
| D3 | 볼륨 UI | 오너 원문: "지금 축소 뷰에서는 우클릭을 해도 메뉴가 안보이는데, 여기에 메뉴를 추가하자. 들어갈 기능 중에 게임 종료, 사운드 채널별 볼륨 설정 등이 있고. 일반 뷰와 확대 뷰에서의 사운드 설정은 슬라이드 패널로 구현해." → 최소화 뷰 우클릭 메뉴 신설(종료, 채널별 볼륨·음소거 등), 일반·확장 뷰는 슬라이더 패널(Control 장면) |
| 이전 | 3D 구조 변경(11-26, 코드 구조 분석 기록 154행) | 저장 분리(C1), 이벤트 구독 클래스(C2), `ZonePresentation`(C3), `TrainSimulation` 분해(C5), 3D 새 UI는 Control 장면 |
| 이전 | 스모크 러너(11-26) | 테스트 보고서 2부 추천안을 3D와 함께 |

## 2. 단계 ① — `TrainSimulation` 분해 (동작 변경 없음)

3D-1이 스냅샷·오프라인 코드를 다시 읽기 전에 파일을 줄인다. 이유: 1143줄 파일을 워커가 매번 통째로 읽는다(AGENTS.md 800줄 규칙).

| 새 파일 | 옮길 것(현재 위치) | 비고 |
|---|---|---|
| `TrainPreviewCalculator.cs` | `GetUpgradePreview` 534-642, `GetAddCarPreview` 643-742 | 읽기 전용 static/내부 클래스. `TrainSimulation`에는 같은 이름의 위임 메서드를 남긴다 |
| `TrainSnapshotMapper.cs` | `CaptureSnapshot` 949-990, `FromSnapshot` 991-1080 | 손상 값 보정 포함 |
| `CrewRoster.cs` | `AddCrew` 781, `TryAssignCrew` 803, `UnassignCrew` 834, `SuggestCrewSlot` 847-885 | 승무원 목록을 가진 클래스. `StateMutated` 발행은 `TrainSimulation` 위임 쪽에서 |

- 하중·탱크 공식 중복(미리보기 686-694 vs 원본 184-193)은 `LoadMultiplierFor(int nonEngineCars)` 같은 static 하나로 모은다.
- `MotionState =` 대입 14곳(272, 284, 292, 359, 364, 393, 430, 437, 456, 462, 479, 940, 개발용 1110·1116)을 `private void TransitionTo(TrainMotionState next)`로 모은다. 3D-2에서 출발 기적·정차음을 붙일 자리다. 이 단계에서는 이벤트를 추가하지 않는다.
- **완료 기준**: 테스트 파일을 고치지 않고 234개 통과, `dotnet build` 경고 0, `python tools/economy_sim.py` 출력 불변(공식 이동 확인용). `TrainSimulation.cs` 600줄 이하.
- 커밋: 이동 커밋과 공식 통합 커밋을 나눈다(AGENTS.md "나누는 커밋은 동작 변경 없이 따로").

## 3. 단계 ② — 3D-1 저장·복구·정산 배지

### 3.1 저장 경계 (C1)

```text
Core
  ISaveStore                 ReadText(name) / WriteAtomic(name, text) / Quarantine(name, newName) / Exists(name)
  SaveRepository(store)      Load() → SaveLoadResult, Save(snapshot)
  SaveLoadResult             Kind: Fresh | Loaded | RecoveredFromBackup | Corrupt(격리 후 Fresh) | FutureSchema(ReadOnly)
  AutosavePolicy             ShouldSave(canAutoSave, isDirty, utcNow) / MarkSaved(utcNow)
game
  UserDirSaveStore : ISaveStore   System.IO, 기준 폴더 = ProjectSettings.GlobalizePath("user://") 또는 --save-dir
tests
  InMemorySaveStore : ISaveStore  (WriteAtomic 도중 실패 흉내 옵션 포함)
```

- **파일**: `save.json`, `save.json.tmp`, `save.json.bak`, 격리 `save.corrupt.{yyyyMMddHHmmss}.json`(4.3절 그대로).
- **원자적 쓰기**(`UserDirSaveStore.WriteAtomic`): tmp에 쓰고 `FileStream.Flush(true)` → 대상이 있으면 `File.Replace(tmp, target, bak)`, 없으면 `File.Move(tmp, target)`. `File.Replace`는 대상이 없으면 예외라 분기가 필요하다.
- **복구 정책**(`SaveRepository.Load`, L11 그대로):
  1. `save.json` 정상 → `Loaded`.
  2. `save.json` 없음 + `.bak` 있음 → `.bak` 읽기 → `RecoveredFromBackup`. `.tmp`만 남은 경우는 무시(내용을 믿지 않는다).
  3. `save.json` 파싱 실패 → 격리 이름으로 옮기고 `.bak` 시도 → 둘 다 실패면 `Corrupt` → 새 게임.
  4. `SchemaVersion > 1`(`NotSupportedException`) → `FutureSchema`. **파일을 건드리지 않고** 읽기 전용 안전 모드(자동 저장 끔) + 경고.
  5. 아무것도 없음 → `Fresh`.
- **UI 설정 통합**(4.3절과 다름: 4.3절은 이 경우를 말하지 않는다): 통합 세이브의 `Ui`가 기준이다. `save.json`이 `Fresh`이고 `ui_settings.json`이 있으면 한 번 읽어 `Ui`로 옮긴다. 이후 `ui_settings.json`은 읽지도 쓰지도 않고 **지우지 않는다**(되돌리기 쉽게). 지금 `SaveUiSettings()`를 부르는 세 곳(`Main.Menus.cs:133`, `:219`, `Main.MiniTab.cs:150`)은 `_session.MarkUiDirty()`로 바꿔 다음 자동 저장에 실리게 한다.

### 3.2 저장 시점

| 시점 | 방식 | 이유 |
|---|---|---|
| 상태 변경(`IsDirty`) | 마지막 저장 뒤 **5초 이상**이면 그 프레임 `Advance` 뒤 저장 | 4.3절은 "dirty면 저장"이지만 `StateMutated`가 연속으로 오는 구간(업그레이드 연타 등)에서 매 프레임 쓰지 않게 한다. 4.3절과 다름 |
| 주기 | 60초 | 4.3절 그대로. 버프·주행 진행처럼 dirty를 세우지 않는 변화도 남긴다 |
| 차고 진입(잠금 60분 초과·절전·`SessionEnding`) | 즉시 | `OfflineSinceUtc`가 바로 파일에 남아야 이중 정산·유실이 없다 |
| 종료(`Quit()`, 창 닫기, 트레이 종료, 최소화 뷰 메뉴 종료) | 즉시, `Quit()` 맨 앞 | 지금 `Quit()`에 저장이 없다 |
| OS 종료(`WM_QUERYENDSESSION`/`WM_ENDSESSION`) | 3.3절 핸드셰이크 | 리스너 스레드에서 불린다 |

- 판정은 Core `AutosavePolicy`(OOP 보고서 C10 일부)로 둬 xUnit으로 잠근다. 프레임당 최대 1회.
- `CanAutoSave == false`(`--no-save`, 대본 로드 실패, `FutureSchema`)면 어떤 경로로도 쓰지 않는다.
- 저장은 메인 스레드에서 동기로 한다. 세이브는 수 KB라 프레임 비용이 작다(구현 뒤 `--dev-perf`로 한 번 잰다).

### 3.3 OS 종료 핸드셰이크

`OnSessionEndingSync`는 리스너 전용 스레드의 WndProc에서 불린다(`DesktopListener.cs:51`, `:235-252`). Godot 객체와 `GameSession`을 이 스레드에서 만지면 안 된다.

1. 메인 스레드는 저장할 때마다 직렬화한 문자열을 `_lastSavedJson`(lock 보호)에 남긴다.
2. 콜백(리스너 스레드): `_sessionEndRequested.Set()` 후 최대 **2초** 동안 `_sessionEndSaved`를 기다린다.
3. 메인 스레드: 다음 프레임에 `SessionEnding` → 차고 진입 → 즉시 저장(3.2절) → `_sessionEndSaved.Set()`.
4. 2초 안에 신호가 없으면(메인 스레드가 멈춤) 콜백이 `_lastSavedJson`을 `ISaveStore.WriteAtomic`으로 직접 쓴다. 이 경우 `OfflineSinceUtc`가 없을 수 있지만 재실행 정산이 `SavedAtUtc` 기준이라(`LoadAndSettle`) 잃는 것은 마지막 저장 뒤 최대 60초뿐이다.
5. 쓰기는 `UserDirSaveStore` 안에서 lock으로 직렬화한다(메인 저장과 겹치지 않게).

- 불확실: Windows가 `WM_QUERYENDSESSION` 응답을 기다리는 한도. 2초는 보수적으로 잡은 값이며 실측 전까지 바꿀 수 있다.

### 3.4 시작 순서

```text
_Ready
  대본·도감 로드 (실패 → CanAutoSave=false, 기존 배너)
  SaveRepository.Load()
    Loaded / RecoveredFromBackup → GameSession.LoadAndSettle(snapshot, chapters, utcNow, autoClaimIfBelowReportThreshold: true)
                                   → 정산 결과를 배지에 넘김(3.6절)
    Fresh / Corrupt            → GameSession.CreateNew (Corrupt·Recovered는 토스트로 알림)
    FutureSchema               → CreateNew + 읽기 전용 + 영구 경고 배너
  UI 설정 적용, 이벤트 구독(3.5절), session.Start()
```

- `--dev-story`·`--dev-rich`의 자원 지급은 **새 게임에서만** 한다(불러온 세이브에 매번 자원이 더해지지 않게). `run.cmd story`는 `--no-save`라 지금과 같다.
- 새 개발 인자 `--save-dir=<경로>`: 저장 폴더를 바꾼다. 스모크 러너가 오너의 실제 세이브를 건드리지 않기 위해 필요하다.

### 3.5 `GameSession` 바깥용 이벤트 (C2)

`Main`이 "이전 프레임 값과 비교"로 상태 변화를 감지하지 않게, `GameSession`이 이벤트를 다시 내보내고 배지·오디오가 구독한다.

| 이벤트 | 발행 위치 | 구독자 |
|---|---|---|
| `StationArrived(StationArrivalEventArgs)` | 내부 `OnStationArrived`(`GameSession.cs:301-311`) **끝**에서 | 오디오(도착 종) |
| `TrainDeparted` / `FuelStalled` | 단계 ①의 `TransitionTo`에서 `TrainSimulation`이 내는 이벤트를 전달 | 오디오(기적·정지음) |
| `SectionAdvanced(int)` | `TrainSimulation.SectionAdvanced` 전달 | 오디오, 배너 |
| `EmotionUnlocked(EmotionUnlockResult)` | `TryUnlockCurrentEmotion` 성공 시 | 오디오 |
| `OfflineSettled(OfflineSettlement)` | `SettleOffline`, `LoadAndSettle` 끝 | 정산 배지 |
| `NarrativeAlert` | 말풍선 대기열에 `PlayAlertSound == true`인 항목이 들어갈 때 | 오디오(알림음) |

- **순서 규칙**: 바깥용 이벤트는 `StoryEngine` 처리 뒤에 발행한다(H-1 계약, `GameSession.cs:186-187`). 큰 `dt` 한 프레임에 정차가 N번이면 이벤트도 N번이다. 둘 다 xUnit으로 잠근다.
- 불확실: `NarrativeAlert`를 `StoryEngine` 대기열 적재 지점(`StoryEngine.cs:862/870`, `917/926`, `985/993`)에서 낼지, `GameSession`이 대기열을 읽어 낼지는 구현 때 정한다. 조건은 "Core가 정한 `PlayAlertSound`를 그대로 쓴다"이다.
- 구독자는 `_ExitTree`에서 구독을 푼다. 세션을 다시 만드는 경로(지금은 없음)가 생겨도 이전 세션 이벤트가 남지 않게 한다.

### 3.6 정산 배지 (`OfflineReportBadge`, Control 장면)

- 4.3절 오너 결정 4 그대로: `AppliedSeconds >= 300`이면 비모달 배지, 미만이거나 배지를 닫으면 자동 수령.
- 내용: "밤사이 정산 {시간}" / 연료 +N, 톱니 +N / (있으면) "{역 이름}에서 대화를 기다리는 중". [받기] 버튼 하나. 닫기 = 받기.
- 표시 위치: 일반·확장 뷰는 바 오른쪽 위에 붙인다. 최소화 뷰는 배지를 띄우지 않고 미니 탭에 점을 표시한다(기존 '대화 대기' 알림과 같은 방식). 펼치면 배지가 나온다.
- **Control 장면 도입 조건**(첫 Control UI라 같이 정한다):
  - `game/ui/OfflineReportBadge.tscn` + `.cs`. `Main`의 자식 `CanvasLayer` 아래 둔다.
  - 클릭 투과: 창은 영역 밖을 뒤 앱으로 넘긴다. 배지가 보이는 동안 배지 사각형을 "불투과 영역"에 더해야 한다. 지금 판정 함수(일반 바 호버·패널 영역)에 `IReadOnlyList<Rect2> ExtraOpaqueRects`를 받는 자리를 만든다. 슬라이더 패널(4.3절)도 같은 자리를 쓴다.
  - 글꼴·색은 `UiStyle`에서 읽는 `Theme` 하나(`game/ui/rail_theme.tres`)로 만든다. 즉시 모드 화면과 글자 크기(+2pt 반영)를 맞춘다.
  - 포커스: 창이 포커스를 받지 않는 설정(`NOACTIVATE`)이라 버튼은 마우스 클릭만 받는다. 키보드 포커스는 쓰지 않는다.
- 기존 L-B 토스트(이전 정산 자동 수령 안내, `Main.cs:255-258`)는 `OfflineSettled` 구독으로 옮기고 `hadReportableOffline`/`prevPendingOfflineSec` 비교 코드를 지운다.

### 3.7 `ZonePresentation` (C3)

- OOP 보고서 C3 그대로: 구역 이름(`Name`, `ShortName`)·강조색·차체·실내 팔레트를 `game/ZonePresentation.cs`의 표 하나로 모은다. 실내 소품 그리기 switch는 옮기지 않는다.
- 배지 문구(연료실·공방 이름)가 이 표를 쓰므로 3D-1에 넣는다.
- **이름 표기 통일은 오너 확인 항목**(현재 4곳에 3가지 표기). 구현 워커는 표기를 바꾸지 말고 현재 표기를 `Name`/`ShortName`으로 나눠 담는다. 통일안은 결과 보고에 표로 붙인다.
- 검증: `--dev-shot=tuner|party` 캡처를 바꾸기 전후로 비교(픽셀이 같아야 함).

### 3.8 Godot 스모크 러너

테스트 보고서 2부 추천안: 외부 프레임워크 없이 기존 `--dev-shot` 자동 진행을 일반화한다.

- `Main.DevShot.cs`의 단계 switch를 `ISmokeScenario` 목록으로 바꾸고 `--dev-smoke=<이름>`으로 고른다. 실패하면 `GetTree().Quit(1)`, 성공하면 `Quit(0)`.
- 시나리오(3D-1 범위):
  1. `boot`: 3초 진행, 예외·`ERROR` 로그 없음, 리스너 `keyboard target=ours`.
  2. `window`: 일반·확장·최소화 전환마다 확장 스타일 비트와 창 Rect 단언. 마우스는 쓰지 않는다.
  3. `party`: 기존 `--dev-shot=party` 경로 + `EmotionTunerPanel` 단계 `Ready → AwaitingScene → Completed` 단언.
  4. `save-roundtrip`(3D 추가): `--save-dir=<임시>`로 실행 → 28정차 점프 → 종료(저장) → 다시 실행 → 정차 수·자원·`OfflineSinceUtc` 정산이 맞는지 단언.
- xUnit 래퍼: `tests/DesktopRail.Godot.SmokeTests`(새 프로젝트) 또는 기존 프로젝트에 `[Trait("Category","Godot")]`. 기본 `dotnet test`에서 빼고 `dotnet test --filter Category=Godot`로만 돈다(실제 창이 떠서 작업을 방해하므로). Godot 경로는 `run.cmd`와 같은 winget 탐색.
- F13 입력 스모크(보고서 4번)는 스캔코드 그룹 분류 확인이 먼저라 3D-1에서는 뺀다.

### 3.9 3D-1 완료 기준

- 종료 → 재실행 시 열차·스토리·도감·승무원·UI 설정 복원. 스모크 `save-roundtrip` 통과.
- L11 다섯 경우 xUnit 통과(`InMemorySaveStore`). 실제 파일로 `File.Replace` 경로 1회 확인(스모크 또는 수동).
- 벽시계·잠금 60분·절전 정산 중복·유실 0건: 기존 `SessionFrameGuardTests`에 "차고 진입 즉시 저장된 스냅샷으로 재실행해도 한 번만 정산" 테스트 추가.
- 배지: 5분 이상 정산에서 뜨고, 닫으면 수령, 5분 미만은 조용히 수령. 대화 대기 역 표시.
- 기존 테스트 234개 + 신규 통과, 빌드 경고 0.

## 4. 단계 ③ — 3D-2 3채널 오디오

### 4.1 버스와 플레이어

- `game/default_bus_layout.tres`: `Master` 아래 `ASMR`, `BGM`, `SFX`.
- `game/AudioController.cs`(Node, C2 구독자): 3.5절 이벤트를 구독해 재생. 볼륨은 `AudioSettingsSnapshot`의 0..1 값을 `Mathf.LinearToDb`로 버스에 적용, 음소거는 `AudioServer.SetBusMute`.
- 설정을 바꾸면 `GameSession.AudioSettings`를 고치고 dirty → 자동 저장.

| 채널 | 소리(임시) | 재생 규칙 |
|---|---|---|
| ASMR | `asmr_rail_loop.wav`(레일 덜컹 반복) | 주행 중 반복 재생, 정차·연료 정지·차고면 1초 페이드아웃 |
| BGM | `bgm_main.ogg` **빈 자리** | 파일이 없으면 조용히 건너뜀(경고 로그 1회) |
| SFX | `sfx_station_bell.wav`, `sfx_depart_whistle.wav`, `sfx_alert.wav`, `sfx_unlock.wav`, `sfx_ui_click.wav` | 이벤트당 1회. 같은 소리는 0.3초 안에 겹치지 않게 |

- 키 입력 클릭음(`KeyClickSfx`, 기본 꺼짐)은 GDD 6.2의 선택 옵션이다. 3D-2에서는 설정 항목만 메뉴에 두고 소리는 `sfx_ui_click.wav`를 다시 쓴다.
- 부재(잠금) 중에는 Core가 `PlayAlertSound=false`를 준다. ASMR·BGM도 잠금 중에는 멈춘다(듣는 사람이 없다).

### 4.2 임시 음원 생성

- `tools/gen_placeholder_audio.py`(표준 라이브러리 `wave`·`math`만): 사인파·감쇠·잡음으로 위 wav를 만든다. 44.1kHz 16bit mono, 각 2초 이하(루프는 4초).
- 파일은 `game/audio/`에 두고 `game/audio/README.md`에 "임시 합성음, 교체 시 같은 이름으로 덮어쓰기"를 적는다. 이것은 AGENTS.md "기존 이미지 덮어쓰지 않기"의 예외가 아니다: 임시 음원은 바꿔 끼울 자리이고, 최종 음원을 정할 때 오너가 고른다.
- 오디오 생성은 이미지 규칙(Antigravity 담당)과 무관하다. 코드로 만드는 임시 파일이다.

### 4.3 볼륨 UI (D3)

**최소화 뷰 우클릭 메뉴**(신설, `PopupMenu`): 최소화 뷰에서 우클릭하면 지금은 무시된다(`Main.MiniTab.cs:88-106`). 미니 탭 위 우클릭을 받아 아래 메뉴를 연다.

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
- 트레이 메뉴에도 같은 "소리" 하위 메뉴를 붙인다(4.3절 계약). 메뉴 생성 코드는 하나로 만들어 두 곳에 쓴다.

**일반·확장 뷰 슬라이더 패널**(`game/ui/SoundPanel.tscn`, Control 장면):
- 여는 곳: 일반·확장·외부 뷰 우클릭 메뉴의 "소리 설정…" 항목.
- 모양: 채널 3줄(이름 · 음소거 토글 · `HSlider` 0~100 · 값). 닫기 버튼. 패널 밖을 클릭해도 닫힌다.
- 등장: 창 오른쪽 끝에서 0.2초 미끄러져 들어온다.
- **일반 바 높이 문제**: 일반 바는 패널을 세로로 놓기에 낮다. 일반 바에서는 채널 3개를 **가로 한 줄**로 놓고, 확장 뷰에서는 세로 3줄로 놓는다. 일반 바 실제 높이(배율 100·125·150%)에서 한 줄이 들어가는지 구현 때 확인하고, 안 들어가면 오너에게 보인다(시각 요소는 오너 피드백 규칙).
- 클릭 투과: 3.6절 `ExtraOpaqueRects`에 패널 사각형을 더한다.
- 슬라이더 값은 끌 때 바로 버스에 반영하고, 놓을 때 dirty를 세운다.

### 4.4 3D-2 완료 기준

- 세 채널이 각자 볼륨·음소거되고 재실행 뒤 유지된다.
- 도착 종·출발 기적·알림·해금음이 이벤트마다 1회 난다(큰 `dt`에서 정차 N번 → N번, 단 0.3초 겹침 방지).
- BGM 파일이 없어도 오류 없이 동작한다.
- 최소화 뷰 우클릭 메뉴에서 종료·소리 설정이 된다. 일반·확장 뷰 슬라이더 패널이 뜨고, 패널 위 클릭이 뒤 앱으로 새지 않는다.
- 사람 확인: 소리 크기 균형, 패널 모양(오너).

## 5. 테스트 계획 (신규)

| 대상 | 테스트 | 단계 |
|---|---|---|
| 분해 | 기존 234개 무수정 통과 | ① |
| `SaveRepository` | 정상 / `.bak`만 / `.tmp`만 / 손상 → 격리+`.bak` / 미래 스키마 → 파일 불변·읽기 전용 / 쓰기 도중 실패 → 이전 파일 유지 | ② |
| `AutosavePolicy` | dirty 5초 디바운스, 60초 주기, `canAutoSave=false`면 항상 false, 프레임당 1회 | ② |
| UI 설정 이전 | `ui_settings.json`만 있을 때 1회 이전, 이후 무시 | ② |
| 이벤트 | 발행 순서(Story 처리 뒤), 큰 `dt` 정차 N번 → N회, `OfflineSettled`가 `LoadAndSettle`에서도 1회 | ② |
| 정산 재실행 | 차고 진입 즉시 저장한 스냅샷으로 재실행해도 1회 정산 | ② |
| 스모크(Category=Godot) | boot, window, party, save-roundtrip | ② |
| 오디오 설정 | 볼륨 단계 메뉴 값 ↔ 스냅샷 정규화(0..1) | ③ |

## 6. 위임 계획

| 일 | 맡을 곳 | 이유 |
|---|---|---|
| 이 설계 교차 검토 | Gemini `gemini-4-neon-medium`(Antigravity, Herdr 패널) | AGENTS.md: 설계는 다른 계열 동급 검토 뒤 확정 |
| ① 분해 | 하위 모델 워커 1개 | 기계적 이동, 테스트가 지켜 줌 |
| ② 3D-1 | 워커 1개(C# 기능 추가, `gemini-4-neon-medium` 우선) | 단계마다 새 워커(AGENTS.md) |
| ② 구현 교차 검토 | 구현과 다른 계열 | 규칙 |
| ③ 3D-2 | 새 워커 1개 | 같음 |

## 7. 열린 질문

| # | 질문 | 권장안 |
|---|---|---|
| Q1 | 구역 이름 표기 통일안(3.7절) | 워커가 현재 표기를 담은 뒤 통일안 표를 오너에게 보임 |
| Q2 | 일반 바 슬라이더 패널이 한 줄로 안 들어갈 때 | 패널을 띄우는 동안만 확장 높이로 전환. 구현 뒤 화면을 보고 정함 |
| Q3 | `WM_QUERYENDSESSION` 대기 2초가 충분한지 | 실측 전까지 2초. 실기 로그오프 1회로 확인 |
| Q4 | 저장 dirty 디바운스 5초 | 5초. `--dev-perf`로 저장 비용을 잰 뒤 조정 |
