# Phase 3D 설계 교차 검토 보고서 (`docs/PHASE3D_TECH.md` 초안 v0.1)

- **작성일**: 2026-11-26
- **검토 대상**: `docs/PHASE3D_TECH.md` (초안 v0.1)
- **기준 브랜치**: `tunde02/handoff-3d`
- **성격**: 읽기 전용 교차 검토 결과(임시 전달용). 코드·설계 문서 수정 없음.
- **요약**: 높음 4건(`H1~H4`), 중간 6건(`M1~M6`), 낮음 1건(`L1`), 실측 필요 불확실 항목 2건.

## 한눈에 보기

| ID | 심각도 | 문서 위치 | 요약 |
|---|---|---|---|
| H1 | 높음 | 3.4절 | `LoadAndSettle` 호출 시 `autoHoldOnEventStation: true`·`codex` 누락 → 대기 역 표시 유실 + 빈 도감 |
| H2 | 높음 | 3.5절, 5절 | `OfflineSettled`를 `static` 팩토리 `LoadAndSettle` 끝에서 발행 불가(구독자 부재 모순) |
| H3 | 높음 | 3.3절 | OS 종료 핸드셰이크 2회 호출(`WM_QUERYENDSESSION`/`WM_ENDSESSION`), 취소 후 재진입, `CanAutoSave` 누락 |
| H4 | 높음 | 3.6절, 4.3절 | 클릭 투과·`NOACTIVATE` 창 위 Control(`CanvasLayer`) 도입 시 컷신 Z-order/입력 역전, `HSlider` 드래그 끊김, 수동 DPI 불일치 |
| M1 | 중간 | 0절, 3.6절 | 이미 구현된 즉시 모드 `_offlineBadgeRect`와 최소화 뷰 오프라인 점을 "없음"으로 기술(중복 표시 위험) |
| M2 | 중간 | 3.2절, 3.4절 | `LoadAndSettle` 직후 5초 디바운스 중 크래시 시 이중 정산 위험 + 차고 진입 즉시 저장 감지 경로 부재 |
| M3 | 중간 | 3.1절, 3.4절 | `FutureSchema`의 `CanAutoSave`·영구 배너 연결 누락 + `UiSettings` setter dirty 처리 시 기존 테스트 회귀 위험 |
| M4 | 중간 | 2절, 3.5절 | `NarrativeAlert` 컷신 채널 누락 + `TrainDeparted`의 개발 점프/연료 회복 전이 구분 누락 |
| M5 | 중간 | 1절, 3.7절, 6절 | 3D-1 워커 1개에 5개 독립 축 과적 + `ZonePresentation` 포함 근거(3.6절 내용과 불일치) |
| M6 | 중간 | 3.8절, 5절 | 테스트 계획 누락(종료 핸드셰이크, L11/UI 이전 엣지, 300초 경계, 오디오 0% dB/디바운스/부재, `save-roundtrip` 시각 조작) |
| L1 | 낮음 | 0절, 2절, 3.1절, 3.6절 | 줄 번호 오차 5건, 일반 바 호버 반투명 구버전 설명 잔재, 4.3절 대비 클래스명 변경 미표기 |

---

## 상세 지적

### H1. [높음] `LoadAndSettle` 호출 인자 누락으로 스토리 대기 역 표시 및 도감 유실
- **문서 위치**: `docs/PHASE3D_TECH.md` 3.4절 (`:105-106`)
- **근거**: `src/DesktopRail.Core/GameSession.cs:100-128`
- **문제**:
  - 3.4절 의사코드가 `GameSession.LoadAndSettle(snapshot, chapters, utcNow, autoClaimIfBelowReportThreshold: true)`만 전달한다.
  - `LoadAndSettle`의 기본값은 `codex = null`, `autoHoldOnEventStation = false`다.
  - 내부 120~125줄: `autoHoldOnEventStation == false`면 재수화가 실행되지 않아 `session.Simulation.IsEventHoldActive == false`가 되고, 124~125줄이 `settlement.StoryHoldStationName`과 `StoryHoldEntryIds`를 `null`로 지워 버린다.
  - 이후에 `_session.AutoHoldOnEventStation = true`를 켜더라도 이미 반환된 `settlement`에는 대기 역 정보가 유실되어 정산 배지에 대기 역이 표시되지 않으며, 도감도 `CodexCatalog.Empty`가 된다.
- **제안**:
  - 3.4절 호출식을 `GameSession.LoadAndSettle(snapshot, chapters, utcNow, autoClaimIfBelowReportThreshold: true, codex: codex, autoHoldOnEventStation: true)`로 명시한다.

### H2. [높음] `OfflineSettled`를 `static` 팩토리 `LoadAndSettle` 끝에서 발행하려는 구조 모순
- **문서 위치**: `docs/PHASE3D_TECH.md` 3.5절 (`:125`), 5절 (`:238`)
- **근거**: `src/DesktopRail.Core/GameSession.cs:100-128`
- **문제**:
  - `LoadAndSettle`은 `static` 메서드라 새 `GameSession`을 반환하기 전에는 외부 구독자(정산 배지, 테스트)가 `session.OfflineSettled`에 구독할 수 없다.
  - 또한 `LoadAndSettle` 내부에서 `SettleOffline()`(111줄) 이후 5분 미만 자동 수령(113~118줄)과 `StoryHold` 정리(124~125줄)가 일어나므로, `SettleOffline` 내부 발행 이벤트는 수신자가 없을 뿐더러 최종 정산 결과와도 다르다.
  - 3.4절(`:106`, 반환 결과를 배지에 직접 전달)과 3.5절(`:125`)·5절(`:238`)이 서로 모순된다.
- **제안**:
  - `OfflineSettled`는 런타임 `SettleOffline` 전용 이벤트로 정의한다.
  - 앱 시작 시 `LoadAndSettle` 결과는 반환값 `OfflineSettlement`를 배지에 직접 넘기는 단일 계약으로 정리하고, 5절 테스트 설명도 이에 맞춰 수정한다.

### H3. [높음] OS 종료 핸드셰이크의 2회 호출·취소 후 재진입·`CanAutoSave` 누락 및 메인 루프 블로킹
- **문서 위치**: `docs/PHASE3D_TECH.md` 3.3절 (`:87-97`)
- **근거**: `src/DesktopRail.Windows/DesktopListener.cs:41-45, 103-110, 240-252`, `game/Main.cs:206`, `src/DesktopRail.Windows/Native.cs:1-253`
- **문제**:
  1. 정상 Windows 종료 시 `OnSessionEndingSync`는 `WM_QUERYENDSESSION(isFinal: false)`과 `WM_ENDSESSION(isFinal: true)`에서 **총 2회** 호출된다. `_sessionEndSaved` 리셋 규칙이 없으면, 1회차 저장 뒤 다른 앱이 종료를 취소(`SessionEndingCancelled`)하고 나중에 재종료할 때 신호가 이미 켜져 있어 2회차 저장을 기다리지 않고 복귀한다. 반대로 1회차 저장 직후 `WM_ENDSESSION(true)`가 올 때 불필요하게 2초를 또 기다릴 수 있다.
  2. 2초 타임아웃 폴백(3.3절 4번)에서 `_lastSavedJson` 직접 쓰기 시 `CanAutoSave == false`(`--no-save`, 대본 실패, `FutureSchema`) 차단 및 첫 저장 전 `_lastSavedJson == null` 가드가 누락됐다.
  3. `DesktopListener.cs:43` 주석에는 `ShutdownBlockReasonCreate` 연결이 적혀 있으나 `Native.cs`에 선언이 없고 3.3절에서도 생략 여부를 명시하지 않았다.
  4. **불확실**: Windows 종료 브로드캐스트 중 Godot 4.7 메인 창도 `WM_QUERYENDSESSION`을 수신해 메인 스레드 메시지 루프가 멈추는지 여부는 실측 전까지 불확실하다. 멈추면 매 종료마다 2초 대기 후 폴백이 발동된다.
- **제안**:
  - 핸드셰이크를 테스트 가능한 순수 코디네이터로 분리한다: `isFinal == false` 진입 시 `_sessionEndSaved.Reset()` 후 대기, `SessionEndingCancelled` 수신 시 상태 초기화, 1회차 저장이 이미 완료된 상태의 `isFinal == true`는 즉시 반환.
  - `CanAutoSave == false`이면 콜백 미연결 또는 진입 즉시 반환.
  - `ShutdownBlockReasonCreate` 생략 이유(2초 단기 대기)를 문서에 남기고, 실기 로그오프 검증 항목에 Godot 메인 스레드 응답 여부를 포함한다.

### H4. [높음] 클릭 투과·`NOACTIVATE`·즉시 모드 창 위에 Control 장면(`CanvasLayer`) 도입 시 충돌
- **문서 위치**: `docs/PHASE3D_TECH.md` 3.6절 (`:137-142`), 4.3절 (`:214-220`)
- **근거**: `game/Main.Input.cs:23-74`, `game/Main.Layout.cs:33, 446-463`, `game/Main.Draw.cs:64-90`, `game/Main.MiniTab.cs:75-85`, `game/project.godot:23`, `src/DesktopRail.Windows/WindowStyles.cs:17`
- **문제**:
  1. **Z-order 및 입력 우선순위 역전**: 기존 강제 컷신·말풍선·툴팁은 `Node2D._Draw` + `_UnhandledInput`이다. `CanvasLayer` 아래 Control은 그보다 위에 그려지고 `_GuiInput`이 먼저 실행되므로, 강제 컷신(`_cutscene.IsActive`) 위에 정산 배지나 사운드 패널이 떠서 클릭을 가로챌 수 있다.
  2. **`HSlider` 드래그 중 클릭 투과 끊김**: 확장 5탭에서 `UpdateHoverAndClickThrough`(`Main.Layout.cs:458`)는 커서가 `ExtraOpaqueRects` 밖으로 나가면 즉시 `WS_EX_TRANSPARENT`를 켠다. 슬라이더 드래그 중 커서가 패널을 벗어나면 드래그가 끊기고 뒤 앱으로 입력이 샌다(`_interior.IsDragging`과 동일한 예외 필요).
  3. **패널 밖 클릭 닫기 & 휠클릭 최소화 불일치**: `SoundPanel` 밖 클릭 닫기에 전체 백드롭을 깔면 뒤 UI·휠클릭이 막히고, 안 깔면 `Main._UnhandledInput` 연동이 필요하다. 또 `CollapseToMiniTab()`(`Main.MiniTab.cs:75`)에서 `SoundPanel` 닫기·`OfflineReportBadge` 숨김을 안 하면 64×64 창에 Control이 잘린 채 남는다.
  4. **수동 DPI 스케일 불일치**: `project.godot`은 자동 뷰포트 스케일을 쓰지 않고 `Main`이 `_scale = DPI / 96f`로 수동 계산한다. 고정 `rail_theme.tres`만 쓰면 125~175% 모니터에서 즉시 모드 UI와 글자·패널 크기가 어긋난다.
  5. **불확실**: `WS_EX_NOACTIVATE` + `window/size/no_focus=true` 창에서 Godot 4.7 `Control`(`Button`, `HSlider`)이 포커스를 빼앗지 않고 클릭·드래그를 정상 수신하는지는 최초 도입이므로 실측 전까지 불확실하다(`FocusMode = FocusModeEnum.None` 필수).
- **제안**:
  - `CanvasLayer` 표시 조건에 `!_cutscene.IsActive && _state != DockState.Collapsed`를 강제하고, `CollapseToMiniTab()`과 `OpenCutscene()`에서 `SoundPanel`을 닫는다.
  - `UpdateHoverAndClickThrough` 클릭 투과 예외에 `IsAnyControlDragging`(`SoundPanel.IsDragging`)을 추가한다.
  - `SoundPanel` 밖 클릭 닫기는 전체 백드롭 대신 `Main._UnhandledInput` 앞단에서 처리한다.
  - `ApplyState`에서 `_scale` 변경 시 Control `Theme` 폰트·최소 크기를 `UiStyle.FontPx(..., _scale)` 기준으로 갱신하고, `NOACTIVATE` + `HSlider` 실측을 완료 기준에 명시한다.

### M1. [중간] 이미 구현된 즉시 모드 정산 배지(`_offlineBadgeRect`)와 최소화 뷰 오프라인 점을 "없음"으로 기술
- **문서 위치**: `docs/PHASE3D_TECH.md` 0절 (`:13`), 3.6절 (`:132-142`)
- **근거**: `game/Main.cs:164`, `game/Main.Layout.cs:227-236, 296-297`, `game/Main.Draw.cs:101, 139-148, 435-441`, `game/Main.Input.cs:218-226`
- **문제**:
  - 0절 표는 정산 배지 UI가 아예 없다고 서술했으나, 실제로는 즉시 모드 배지 `_offlineBadgeRect`("🌙 밤사이 정산", 클릭 즉시 수령)와 최소화 뷰의 `hasOffline` 정적 알림 점이 이미 구현돼 있다.
  - 3.6절에 새 Control `OfflineReportBadge` 추가 시 기존 `_offlineBadgeRect` 제거/교체 명시가 없어 배지가 2개 중복 표시될 위험이 있다.
  - 외부 주행 뷰(HUD 숨김, `Main.Layout.cs:227-236`)에서의 배지 표시 여부도 빠져 있다.
- **제안**:
  - 0절을 "요약·대기 역이 담긴 상세 배지 없음(즉시 모드 단축 버튼만 존재)"으로 정정하고, 3.6절에 기존 `_offlineBadgeRect` 제거 및 외부 주행 뷰(HUD 숨김) 표시 정책을 명시한다.

### M2. [중간] `LoadAndSettle` 직후 5초 디바운스 중 크래시 시 이중 정산 위험 + 차고 진입 감지 경로 부재
- **문서 위치**: `docs/PHASE3D_TECH.md` 3.2절 (`:75-83`), 3.4절 (`:105`)
- **근거**: `src/DesktopRail.Core/SessionFrameGuard.cs:17-22, 100-165`, `src/DesktopRail.Core/GameSession.cs:110-118`
- **문제**:
  1. `LoadAndSettle`이 정산을 마쳐 `OfflineSinceUtc = null`로 만든 뒤 5초 디바운스 안에 강제 종료되면 디스크에는 이전 `OfflineSinceUtc`/`SavedAtUtc`가 남아 재실행 시 이중 정산된다.
  2. 3.2절은 "차고 진입 즉시 저장"이라 했으나, `FrameStepOutcome`(`SessionFrameGuard.cs:17-22`)에 `EnteredGarage` 필드가 없어 `Main`이 잠금 60분 초과·절전 진입 순간을 바로 감지할 경로가 없다.
  3. `Quit()`은 `Main.DevShot.cs:77`, `Main.Perf.cs:114`에서도 쓰이며 스모크 실패 종료(`Quit(1)`)·단일 인스턴스 조기 종료(`_session == null`)와 저장 여부 구분이 빠져 있다.
- **제안**:
  - `LoadAndSettle`에서 `AppliedSeconds > 0` 정산 직후(및 런타임 `SettleOffline` 직후)에는 디바운스를 생략하고 즉시 저장한다.
  - `FrameStepOutcome`에 `bool EnteredGarage`를 추가하거나 `AutosavePolicy`에 `forceImmediate` 플래그를 둔다.
  - `Quit(int exitCode = 0, bool save = true)`로 분리하고 `_session is not null && CanAutoSave` 가드를 둔다.

### M3. [중간] `FutureSchema` 읽기 전용 모드의 `CanAutoSave`·배너 연결 누락 및 `UiSettings` dirty 처리 회귀 위험
- **문서 위치**: `docs/PHASE3D_TECH.md` 3.1절 (`:69-71`), 3.2절 (`:84`), 3.4절 (`:108`)
- **근거**: `game/Main.cs:176, 206`, `game/Main.Draw.cs:165-186, 242-250`, `src/DesktopRail.Core/GameSession.cs:29-30, 164-165`
- **문제**:
  1. 현재 `Main.CanAutoSave`(`:206`)와 `HasPersistentError`(`:176`)는 `_storyLoadError`/`_listenerError`만 본다. `FutureSchema` 시 `_saveReadOnlyReason`을 `CanAutoSave`·`HasPersistentError`·배너 그리기 두 곳(`DrawStatusOrErrorBanner`, `DrawExpandedChrome`)에 연결해야 한다는 파급이 누락됐다.
  2. 3.1절의 `_session.MarkUiDirty()`는 현재 `GameSession`에 없다. 만약 이를 `UiSettings`/`AudioSettings` 프로퍼티 setter에 `MarkDirty()`로 구현하면 `GameSession` 생성자(`:29-30`)가 setter를 호출해 생성/복원 직후 `IsDirty == true`가 되어 기존 `SaveSnapshotTests`가 깨진다.
- **제안**:
  - `GameSession`에 `UpdateUiSettings(...)` / `UpdateAudioSettings(...)` 메서드를 추가해 내부에서 `MarkDirty()`를 호출하고(생성자 초기화와 분리), `Main`의 `_saveReadOnlyReason` 연결 지점을 3.4절에 명시한다.

### M4. [중간] `NarrativeAlert`의 컷신 채널 누락 및 `TrainDeparted` 전이 조건 미정의
- **문서 위치**: `docs/PHASE3D_TECH.md` 2절 (`:43`), 3.5절 (`:122-129`)
- **근거**: `src/DesktopRail.Core/Story/StoryEngine.cs:917-941`, `src/DesktopRail.Core/TrainSimulation.cs:284, 940, 1110, 1116`
- **문제**:
  1. 3.5절은 `NarrativeAlert`를 말풍선 대기열만 언급했으나, `StoryEngine.FireEvent`(`:917-936`)는 컷신·튜토리얼(`EnqueueCutscene`)에도 `PlayAlertSound`를 계산한다. 컷신 채널 알림음 포함 여부가 불명확하다.
  2. `TransitionTo`에 `TrainDeparted`를 일괄 연결하면 `StalledOutOfFuel → Running`(284, 940줄)과 개발용 `EnsureRunningForDev()`(1110, 1116줄)에서도 기적음이 울린다.
- **제안**:
  - `TrainDeparted`는 `DockedAtStation`/`StayingAtStation → Running` 정상 출발에만 발행(`EnsureRunningForDev` 제외)하도록 명시하고, `NarrativeAlert`의 컷신 채널 포함 여부를 결정해 적는다.

### M5. [중간] 3D-1 범위 과대(5개 축을 워커 1개에 할당) 및 `ZonePresentation` 포함 근거 불일치
- **문서 위치**: `docs/PHASE3D_TECH.md` 1절 (`:26`), 3.7절 (`:144-149`), 6절 (`:249`)
- **근거**: `docs/PHASE3D_TECH.md:135, 147, 249`
- **문제**:
  - 3D-1 워커 1개에 ① 저장·복구·OS 종료 핸드셰이크, ② `GameSession` 이벤트 6종, ③ 첫 Control 장면(`OfflineReportBadge` + `rail_theme.tres` + `ExtraOpaqueRects`), ④ `ZonePresentation` 6개 파일 리팩터링, ⑤ Godot 스모크 러너 + xUnit 래퍼 신설까지 5개 독립 축이 몰려 있다.
  - 3.7절은 "배지 문구(연료실·공방 이름)가 이 표를 쓰므로 3D-1에 넣는다"고 했으나, 3.6절 배지 내용(`:135`)에는 구역 이름이 없고 자원 이름("연료 +N, 톱니 +N")과 역 이름만 있다.
  - 3.5절 이벤트 6종 중 5종은 3D-2(오디오) 전용이다.
- **제안**:
  - `ZonePresentation`(C3)은 단계 ① 직후(또는 병렬) 별도 소규모 워커로 분리한다.
  - 오디오 전용 이벤트(`TrainDeparted`, `NarrativeAlert`, `EmotionUnlocked` 등)는 3D-2로 옮긴다.
  - Godot 스모크 러너는 3D-1a(저장·배지) 완료 뒤 3D-1b로 분리해 독립 검증 역할을 하게 한다.

### M6. [중간] 테스트 계획(5절) 및 `save-roundtrip` 시나리오의 핵심 검증 누락
- **문서 위치**: `docs/PHASE3D_TECH.md` 3.8절 (`:160`), 5절 (`:230-241`)
- **근거**: `src/DesktopRail.Core/Snapshots.cs:167-188`, `docs/PHASE3D_TECH.md:184-187`
- **문제**: 아래 케이스들이 5절에 빠져 있다.
  1. **OS 종료 핸드셰이크**: `WM_QUERYENDSESSION` → `WM_ENDSESSION` 2회 호출, `SessionEndingCancelled` 후 재종료, 2초 타임아웃 폴백, `CanAutoSave == false` 차단.
  2. **복구(L11) 엣지**: `save.json`과 `.bak` 둘 다 손상, 0바이트/공백 파일, `SchemaVersion < 1`(`InvalidDataException`), `FutureSchema` 시 `Save()` 미기록.
  3. **UI 설정 이전**: `save.json`이 이미 `Loaded`일 때 `ui_settings.json` 무시, 손상된 `ui_settings.json` 안전 폴백, 이전 후 원본 파일 유지.
  4. **정산 배지 경계**: `299.9초`(자동 수령) vs `300.0초`(배지 표시), 스토리 대기 중 재실행 시 `StoryHoldStationName` 전달, 정산 직후 즉시 저장 확인.
  5. **오디오(3D-2)**: 볼륨 `0.0`의 `LinearToDb(0) == -inf` 처리, SFX 0.3초 겹침 방지, `IsAway == true` 시 ASMR·BGM 중지 및 복귀 재개.
  6. **`save-roundtrip` 시각 조작**: 2회차 실행에서 `OfflineSinceUtc` 정산을 검증하려면 1회차 종료 뒤 xUnit 래퍼가 `save.json`의 `savedAtUtc`/`offlineSinceUtc`를 과거(예: 10분 전)로 수정한 뒤 2회차를 띄우는 절차가 필요하다.
- **제안**: 위 6개 묶음을 5절 표와 3.8절에 추가한다.

### L1. [낮음] 문서 줄 번호 오차, 구버전 설명 잔재, 4.3절 이름 변경 미표기
- **문서 위치**: `docs/PHASE3D_TECH.md` 0절 (`:16-19`), 2절 (`:38-40`), 3.1절 (`:53-61`), 3.6절 (`:139`)
- **근거**: `game/Main.MiniTab.cs:19-57, 88-108`, `src/DesktopRail.Core/TrainSimulation.cs:534-640, 643-741, 847-881`, `game/Main.Layout.cs:422-463`, `docs/PHASE3_TECH.md:31`
- **문제**:
  - 줄 번호 오차: `Main.MiniTab.cs:19-56` → `19-57`, `88-106` → `88-108`; `TrainSimulation.cs` `GetUpgradePreview 534-642` → `534-640`, `GetAddCarPreview 643-742` → `643-741`, `SuggestCrewSlot 847-885` → `847-881`(`883-885`는 `ApplyOffline` 주석).
  - 3.6절(`:139`) "지금 판정 함수(일반 바 호버·패널 영역)"는 일반 바 반투명 제거(2026-11-26) 이전 설명이다. 현재 일반 바는 항상 `clickThrough = false`이고 불투과 영역 판정은 확장 5탭·컷신·최소화 뷰에서만 쓴다.
  - 4.3절의 `SaveService.cs`·`OfflineReportOverlay.cs`를 `SaveRepository`/`UserDirSaveStore`·`OfflineReportBadge.tscn`으로 바꾼 점에 머리말 규칙대로 "4.3절과 다름" 표기가 빠져 있다.
- **제안**: 줄 번호와 클릭 투과 설명을 현행 코드에 맞게 정정하고, 3.1절·3.6절에 4.3절 대비 클래스명 변경을 표기한다.

---

## 불확실 항목 (실측 필요)

1. **Windows `WM_QUERYENDSESSION` 중 Godot 4.7 메인 루프 응답 여부** (`H3`): Godot 메인 창이 자체적으로 `WM_QUERYENDSESSION`을 받아 메인 스레드가 멈추는지 실기 로그오프로 확인 필요.
2. **`WS_EX_NOACTIVATE` + `window/size/no_focus=true` 창에서 Godot 4.7 Control(`Button`, `HSlider`) 입력/포커스 동작** (`H4`): 클릭·드래그 시 포커스를 빼앗지 않고 정상 작동하는지 실측 필요.

---

## 최종 의견

- **동의하는 결정**: `TrainSimulation` 분해를 먼저 끝낸 뒤 `ISaveStore`+`SaveRepository`와 `AutosavePolicy`를 Core에 두고 xUnit으로 L11 복구·저장 타이밍을 잠그며, 외부 프레임워크 대신 기존 `--dev-shot`을 스모크 러너로 일반화하는 방향에 동의한다.
- **반대하는 결정**: 저장·배지(첫 Control UI)·오디오용 이벤트·`ZonePresentation`·스모크 러너 5개 축을 3D-1 워커 1개에 한꺼번에 묶고, `LoadAndSettle` 정산 직후 즉시 저장 없이 5초 디바운스에만 맡기는 구성에는 반대한다.
