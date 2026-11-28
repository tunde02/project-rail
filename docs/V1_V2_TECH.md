# V1·V2 기술 설계 및 구현 계획 — 중간 뷰 + 최소화 뷰 정보 확장 (v0.2)

- 작성일: 2026-11-28 (v0.2: Claude 교차 검토 22건 반영)
- 상태: 교차 검토 반영 완료, 오너 결정 1건(중간 뷰 배경 짧은 좌클릭) 확정 후 즉시 구현
- 근거 문서: `docs/PLAYTEST_1127_STUDY.md` 5.1·5.2절, 8절 #11 / `docs/VIEW_RENDER_STUDY.md` 4.4·17~19절 / `docs/HANDOFF.md` 5절 1번
- 교차 검토 보고서: `docs/ai-log/assets/v1-v2-design/review_report.md` (Claude Opus 5.5, 22건)

---

## 1. 목표와 오너 원문

### V1 — 중간 뷰 + 휠클릭 4단계 순환
> 오너 원문(`PLAYTEST_1127_STUDY.md` 5.1절):
> - "일반 뷰와 최소화 뷰 사이의 뷰가 하나 더 있으면 좋겠음."
> - "휠클릭을 누르면 무조건 최소화 뷰로 가는 게 아닌, 일반 뷰 → 확대 뷰 → 최소화 뷰 → 중간 뷰 를 순환하는 구조"
> - "기차의 앞부분부터 일정 크기만큼 보임. 그 주변 어느정도만 보이는 중간 크기의 뷰"
> - "이 뷰에선 사연 알림이 기차 옆에 말풍선 모양을 띄워주는 방식을 사용하면 좋을 것 같음"

### V2 — 최소화 뷰 정보 확장
> 오너 원문(`PLAYTEST_1127_STUDY.md` 5.2절):
> - "최소화 뷰에서 보여주는 정보가 조금은 더 있어도 되지 않나 싶음. 다음 정류장까지 거리가 얼마나 남았는지, 자원 현황 정도까지는?"

- 검토 #11(`PLAYTEST_1127_STUDY.md`) 반영: 최소화 뷰 가로 확장 시 `MiniTabPlacement`의 정사각형 가정을 직사각형 `(width, height)`로 확장하고 `MiniTabPlacementTests`에 직사각형 케이스를 추가한다.

---

## 2. Core 계층 설계 (순수 C#, xUnit 검증 대상)

### 2.1 `MiniTabPlacement` 직사각형 확장 (`src/DesktopRail.Core/MiniTabPlacement.cs`)
V2 최소화 뷰(`208×64dp`)와 V1 중간 뷰(`320×136dp`)가 직사각형 드래그·다중 모니터 경계 클램핑·분리 모니터 복구를 공유한다.

- 직사각형 오버로드 추가:
  - `DefaultRect(IntRect primaryUsable, int width, int height)`
  - `Resolve(int? savedX, int? savedY, int width, int height, IReadOnlyList<IntRect> usableRects, IntRect primaryUsable)`
  - `width`/`height`는 `Math.Max(1, ...)` 보정.
- **기존 64×64 저장 좌표의 모니터 튐 방지 (검토 #7)**:
  - `savedX, savedY`가 어느 모니터 `usableRect` 안에 점으로 포함(`r.X <= x < r.Right && r.Y <= y < r.Bottom`)되어 있으면, 그 모니터를 우선 선택해 `(width, height)`로 `ClampInside`한다.
  - 어느 모니터에도 포함되지 않는 좌표(분리된 모니터·화면 밖)일 때만 기존 `OverlapArea` → `DistanceSquared` 순으로 가장 가까운 모니터를 고른다.
  - 효과: 왼쪽 보조 모니터 오른쪽 끝(`x = -64`)에 붙여 둔 64×64 미니 탭이 208폭으로 커져도 기본 모니터(`x = 0`)로 튀지 않고 같은 왼쪽 모니터 안(`x = -208`)에 머문다.
- **오용 방지 (검토 #8)**:
  - Core의 정사각형 오버로드(`int size`)는 기존 단위 테스트 호환용으로만 두고, 게임 계층 `ResolveMiniTabRect(int size, ...)`는 `ResolveCompactWindowRect(Vector2I size, ...)`로 시그니처를 교체해 폭만 넘기는 실수가 컴파일되지 않게 한다.

### 2.2 휠클릭 4단계 순환 결정 함수 (`src/DesktopRail.Core/ViewCycle.cs` 신설, 검토 #21)
단순 `Next()`를 넘어 컷신·드래그·확대 대상 복원 규칙을 순수 결정 함수로 올려 단위 테스트로 고정한다.

```csharp
namespace DesktopRail.Core;

public enum ViewCycleStage { Normal, Expanded, Collapsed, Medium }
public enum ExpandedViewTarget { Panel, Exterior }

public readonly record struct ViewCycleDecision(
    bool Ignore,                  // 드래그 중이면 true (순환 무시)
    bool CancelPendingPress,      // 단순 누름 중 휠클릭이면 누름 취소
    ViewCycleStage TargetStage,
    ExpandedViewTarget? TargetExpanded, // TargetStage == Expanded일 때만 의미
    bool CloseCutsceneWithoutComplete);

public static class ViewCycle
{
    public static ViewCycleStage Next(ViewCycleStage current) => current switch
    {
        ViewCycleStage.Normal    => ViewCycleStage.Expanded,
        ViewCycleStage.Expanded  => ViewCycleStage.Collapsed,
        ViewCycleStage.Collapsed => ViewCycleStage.Medium,
        ViewCycleStage.Medium    => ViewCycleStage.Normal,
        _                        => ViewCycleStage.Normal,
    };

    public static ViewCycleDecision ResolveMiddleClick(
        ViewCycleStage current,
        ExpandedViewTarget lastExpanded,
        bool isDraggingCompact,
        bool isCompactPressed,
        bool isCutsceneActive)
    {
        if (isDraggingCompact)
            return new(Ignore: true, CancelPendingPress: false, current, null, false);

        var next = Next(current);
        return new(
            Ignore: false,
            CancelPendingPress: isCompactPressed,
            TargetStage: next,
            TargetExpanded: next == ViewCycleStage.Expanded ? lastExpanded : null,
            CloseCutsceneWithoutComplete: isCutsceneActive && next is ViewCycleStage.Collapsed or ViewCycleStage.Medium);
    }
}
```

### 2.3 `UiSettingsSnapshot` 위치 저장 확장 (`src/DesktopRail.Core/Snapshots.cs`, 검토 #16)
```csharp
public sealed record UiSettingsSnapshot(
    int ExteriorHeightPercent = 45,
    bool AlwaysOnTop = true,
    int? CollapsedTabX = null,
    int? CollapsedTabY = null,
    int? MediumViewX = null,
    int? MediumViewY = null);
```
- `SchemaVersion = 1` 유지(구 세이브 역직렬화 시 `null` 기본값으로 100% 하위 호환).
- `SnapshotJson.SanitizeUi`에 `MediumViewX`/`MediumViewY`도 `CollapsedTabX`/`Y`와 동일한 쌍 정화 규칙(한쪽만 있으면 둘 다 `null`)을 추가한다.
- 테스트는 기존 `tests/DesktopRail.Core.Tests/UiSettingsSnapshotTests.cs`에 왕복·한쪽 누락 정화·구 세이브 `null` 3건을 추가한다.

---

## 3. V1 중간 뷰 상세 설계 (`game/`)

### 3.1 창 상태(`DockState`), 치수, 히트박스 격리 (검토 #2, #15)
- `private enum DockState { Collapsed, Medium, Docked, Expanded }`
- **기본 크기**: `MediumSizeDp = new Vector2I(480, 184)` (2026-11-28 오너 실기 피드백 A-2로 가로 `480dp` 확대 → 이후 아트 3세트 `station_twilight.png` 높이 `166dp` 및 교차 검토 4-2 반영으로 세로를 `184dp`로 상향해 정류장 상단 역명판이 잘리지 않게 확보).
- **다중 모니터 DPI 제약 (검토 #15)**: `docs/VIEW_RENDER_STUDY.md` 4.4절과 동일하게 Godot의 시스템 DPI 인식 한계로 `_scale`은 기본 모니터 기준이며, 배율이 다른 보조 모니터로 옮기면 Windows 스케일링으로 흐려질 수 있다(실기 확인 항목에 기록).
- **기본 위치**: `MiniTabPlacement.DefaultRect(usable, w, h)` — 기본 모니터 사용 영역 오른쪽 아래 모서리(최소화 뷰와 독립 좌표 저장).
- **클릭 투과**: 창 전체가 불투명 프레임이므로 `clickThrough = false`.
- **히트박스 완전 격리 (검토 #2)**:
  - `ApplyState`에 `Collapsed`와 동급의 `Medium` 전용 분기를 두고 `_hudRect`, `_handleRect`, `_stayBtnRect`, `_exteriorBtnRect`, `_exteriorReturnBtnRect`, `_devBtnRect`, `_expandedRect` 등 모든 일반/확장/외부 뷰 히트박스를 빈 `Rect2()`로 초기화한다.
  - 중간 뷰의 드래그·호버 판정은 `_hudRect`를 재사용하지 않고 전용 `_mediumRect = new Rect2(0, 0, win.Size.X, win.Size.Y)`를 사용한다(`_cutscene.UpdateLayout`이 `_hudRect`를 참조하기 때문).
  - `_UnhandledInput`과 `DrawFrame` 맨 앞에서 `Medium`을 `Collapsed`와 같이 먼저 분기해 `return`함으로써 `_view` 값(`NormalBar`/`ExteriorView`/패널)과 무관하게 유령 클릭·유령 버튼·잘못된 우클릭 메뉴가 절대 실행되지 않게 한다.
- **열린 말풍선 숨김 (검토 #3)**:
  - `Main.cs:298`과 `Main.Layout.cs:340`의 `canShowBubble`을 `_state is not (DockState.Collapsed or DockState.Medium) && !_cutscene.IsActive`로 변경한다. 일반 뷰에서 대화를 반쯤 읽다 중간 뷰로 넘어와도 보이지 않는 `DialogueBubble.HitRect`가 클릭을 먹지 않는다.
- **`_controlLayer`·사운드 패널·오프라인 배지 (검토 #13)**:
  - `game/Main.Persistence.cs:265`(`ToggleSoundPanel`)와 `:307`(`UpdateControlUiLayout`)의 가드를 `_state is not (DockState.Collapsed or DockState.Medium)`로 확장해 중간 뷰에서는 `_controlLayer`(오프라인 배지 + 사운드 패널)를 통째로 숨긴다.
  - 대신 중간 뷰 우상단에 `Main.Draw.cs`의 `passiveCount`(일반 미확인 대사 + 밤사이 정산) 정적 앰버 점을 표시해 정산 대기를 알 수 있게 한다.

### 3.2 `ExteriorView` 기관차 앞부분 프레이밍 (`game/ExteriorView.cs`, 검토 #18, #20)
- `Draw(CanvasItem canvas, Rect2 viewport, TrainSimulation sim, BuffSet buffs, double now, float scale, bool focusLocomotive = false)`:
  - `focusLocomotive == true`일 때 기관차(편성 맨 오른쪽 끝)의 앞머리가 `viewport.Position.X + viewport.Size.X * 0.72f`에 오도록 `startX = frontAnchorX - totalW`로 배치(왼쪽 뒤 칸은 창 경계에서 자연스럽게 클리핑).
- **증기 파티클·`TrainBounds` 초기화 (검토 #20)**:
  - `ExteriorView.ClearSteamPuffs()`를 추가하고, 내부에서 `_puffs.Clear()`와 함께 `TrainBounds = new Rect2()`를 비운다(전환 직후 첫 프레임 `Update`에서 이전 창 좌표로 증기가 1개 스폰되거나 말풍선 히트박스가 이전 좌표로 잡히는 것을 차단).
  - `ApplyState`에서 `wasCollapsed || wasMedium != isMedium`일 때 `_exterior.ClearSteamPuffs()` + `_exterior.SnapToCurrentState(Sim, _scale, new Vector2(_winSize.X, _winSize.Y))`를 호출한다.
- **도착 연출 정합 (2026-11-28 오너 실기 피드백 + 교차 검토 4-1·4-6 반영)**:
  - `ExteriorView`는 항상 전체 뷰 기준 폭(`_fullViewportWidthPx`)으로 `ArrivalSequence.CreateProfile`을 생성한다.
  - 중간 뷰(`focusLocomotive == true`)에서는 별도 프로파일을 만들지 않고, 일반 뷰 세계를 기관차 앞머리(`0.72w`) 기준으로 평행 이동하는 `ComputeLocomotiveCameraShiftX` 카메라 오프셋으로 잘라 보여 준다. 이로써 중간 뷰 ↔ 일반 뷰 전환 시 정류장 위치와 도착 연출 진행도가 스냅 없이 연속된다.
  - 1프레임 다중 정차 스냅(`deltaStops > 1 || < 0`) 시에도 `profileWidth`를 그대로 전달한다(교차 검토 4-1). 작업 영역 폭이 도착 연출 도중 바뀌는 드문 경우(교차 검토 4-5)는 수용한다.
- **60Hz 갱신 의도 (검토 #18)**:
  - `Medium`은 열차 주행을 감상하는 창이므로 60Hz 갱신(`_exterior.Update` + `QueueRedraw`)을 유지한다. 구현 뒤 `--dev-perf`로 일반 바 대비 `_Draw` CPU 비용을 확인한다.

### 3.3 기차 옆 말풍선 사연 알림 (`game/Main.Draw.cs`, `Main.Input.cs`, 검토 #6, #12, #20)
- **표시 조건**: `Medium` 상태에서 `Story.PendingStoryDialogueCount > 0 || PendingNotificationCutsceneCount() > 0 || Story.CountPendingCutscenes(CutsceneDisplayMode.Forced) > 0`이고 `_exterior.TrainBounds.Size.X > 1f`일 때.
- **위치와 크기 (검토 #12 반영 — 굴뚝 증기 가림 제거)**:
  - 크기 단일화: **`48 × 28 dp`** + 왼쪽 아래 기관차 앞머리를 향하는 삼각형 꼬리(`6dp`).
  - 배치: 굴뚝 위가 아니라 **기관차 앞쪽 28% 여백**(`x = Mathf.Clamp(_exterior.TrainBounds.End.X + Px(6), Px(8), _winSize.X - Px(48) - Px(6))`, `y = Mathf.Clamp(_exterior.TrainBounds.Position.Y + Px(4), Px(10), _winSize.Y - Px(28) - Px(8))`). 우상단 맥동 카운트 배지(반지름 `8dp`)가 위 황동 테두리(`2dp`)와 겹치지 않도록 상단 최소 여백 `10dp` 확보.
  - 히트박스: `_mediumBubbleAlertRect` (매 `ApplyState` 및 알림 없을 때 빈 `Rect2()`로 초기화).
- **클릭 동작 (검토 #6 반영)**:
  - **강제 컷신 또는 알림 컷신 대기** (스토리 대화가 없거나 강제 컷신이 최우선일 때): `SwitchToNormalBar()`를 거치지 않고 바로 `OpenCutscene(...)`을 호출 → `_preCutsceneState`에 `(Medium, ...)`가 저장되어 컷신이 끝나면 `FinishCutsceneSession`이 중간 뷰(`MediumViewX/Y`)로 자동 복귀한다!
  - **스토리 대화 대기**: 말풍선 대사 상자는 일반 뷰에서만 그려지므로 `SwitchToNormalBar()` + `OpenStoryDialogue()`로 연다.

### 3.4 중간 뷰 입력·메뉴·강제 컷신 정책 (검토 #5, #9, #17)
- **좌클릭 드래그**: `Main.MiniTab.cs`를 `Collapsed`·`Medium` 공용(`IsCompactDraggableState`)으로 일반화. 드래그 완료 시 상태에 따라 `CollapsedTabX/Y` 또는 `MediumViewX/Y` 저장.
- **배경 짧은 좌클릭**: **오너 결정 카드 대기** — (A) 일반 뷰 복귀 vs (B) 무시(드래그·휠클릭·우클릭만 허용, 실수 펼침 방지).
- **우클릭 메뉴 & 트레이 (검토 #17)**:
  - `_miniMenu`를 `Collapsed`·`Medium` 공용으로 쓰고, `UpdateMenus()`에서 현재 상태에 맞춰 동적 라벨 갱신:
    - 공통: `"일반 뷰로"`, `"확대 뷰로"`, (현재 `Collapsed`면 `"중간 뷰로"`, 현재 `Medium`이면 `"최소화 뷰로"`), 사운드 하위 메뉴, 항상 위, 종료.
  - 뷰 메뉴(`_viewMenu`): `"최소화 (휠클릭)"` → `"최소화"`로 변경하고 `"중간 뷰"` 항목 추가.
  - 트레이 `ToggleOpen`: `Collapsed` 또는 `Medium`이면 일반 뷰로 복귀("열기"), `Docked`/`Expanded`면 최소화("접기").
- **강제 컷신(`SyncForcedCutscene`)**: `_state is DockState.Collapsed or DockState.Medium`일 때 자동 확장 억제, 기차 옆 말풍선(`!`)으로 알린다.

### 3.5 휠클릭 4단계 순환 계약표 (검토 #4, #5, #9, #14)
- **확대 대상 기억 (검토 #4, #14)**:
  - `_lastExpandedTarget` (`ExpandedViewTarget.Panel` 기본값) + `_lastExteriorHideHud` (`true` 기본값)를 세션 한정 필드로 관리.
  - 갱신 지점: `SwitchToExteriorView(expanded: true, hideHud)` → `(Exterior, hideHud)`, `SwitchToPanelView(...)` → `(Panel, 유지)`, 외부 뷰 `ToggleHud` 메뉴 → `_lastExteriorHideHud` 동기화. `OpenCutscene`의 `ApplyState(Expanded)`에서는 갱신하지 않는다.
- **현재 상태 × 조건 → 휠클릭 결과표 (검토 #5)**:

| 시작 상태 | 조건 | 휠클릭 결과 | 비고 |
|---|---|---|---|
| `Docked` | 평상 | `Expanded` (`_lastExpandedTarget` + `_lastExteriorHideHud` 복원) | 사운드 패널은 열려 있으면 유지·재배치 |
| `Expanded` | 평상 | `Collapsed` (사운드 패널·툴팁 닫기) | |
| `Expanded` | 알림/강제 컷신 재생 중 | `Collapsed`, 컷신 `CloseWithoutComplete`, `_preCutsceneState = null` | 강제 컷신은 `Normal` 진입 시 `SyncForcedCutscene`으로 재개(실질 3단계 순환) |
| `Collapsed` | 평상 | `Medium` | 좌클릭은 기존대로 일반 뷰 복귀 유지 |
| `Collapsed`/`Medium` | 드래그 중(`_miniTabDragging`) | **무시** (드래그 유지) | 검토 #9 |
| `Collapsed`/`Medium` | 단순 누름(`_miniTabPressed && !_miniTabDragging`) | 누름 취소 후 다음 단계 순환 | 클릭으로 오판되지 않음 |
| `Medium` | 평상 | `Docked` + `SyncForcedCutscene()` | 강제 컷신 대기 중이면 즉시 컷신 표시 |

- 기준 문서 개정(검토 #5): 구현 시 `docs/VIEW_RENDER_STUDY.md` 18절과 `Main.cs:19`, `Main.MiniTab.cs:11-14` 주석을 4단계 순환 계약으로 함께 갱신한다.

---

## 4. V2 최소화 뷰 정보 확장 상세 설계 (`game/Main.Draw.cs`, 검토 #10, #11)

### 4.1 치수와 2분할 레이아웃 (`208 × 64 dp`)
- `CollapsedSizeDp = new Vector2I(208, 64)` (`_hudRect = new Rect2(0, 0, collapsedW, collapsedH)`).
- **2분할 구조 (검토 #11)**: `DrawCollapsedMiniTab`을 `leftRect(0~60dp)`와 `rightRect(66~202dp)`로 분리하고, 긴급 알림 분기의 조기 `return`을 제거해 **대화/컷신 대기 중에도 우측 진행 막대·자원 현황이 계속 보이게** 한다.
  - **좌측 (`0 ~ 60 dp`)**: 4구역 컴팩트 스펙트럼 막대(`leftRect` 기준 폭). 긴급 알림 시 하단에 `"새 대화"` / `"새 장면"` 라벨 표시.
  - **구분선 (`x = 60 dp`)**: 1dp 황동 세로선(알파 0.35).
  - **우측 (`66 ~ 202 dp`, 폭 `136 dp`)**:
    - **상단 행 (진행 막대 + 상태)**:
      - 진행 막대(`height = 6dp`) + 상태/퍼센트(`Running` → `"{pct}%"`, `DockedAtStation` → `"정차"`, `StayingAtStation` → `"머무름"`, `StalledOutOfFuel` → `"연료 부족"`).
      - 우상단 알림 배지(긴급 반지름 `9dp` / 정적 반지름 `6.5dp`)와 겹치지 않도록 우측 상단 폭에서 `badgeReserve = hasAnyBadge ? Px(20) : Px(2)` 제외.
    - **하단 행 (자원 현황 3종, 검토 #10)**:
      - 유니코드 기호(`⚙`, `⛽`)를 쓰지 않고 기존 컴팩트 HUD 표기(`G`·`톱니`·`연료`)로 통일.
      - 숫자 압축 포맷 함수 `UiStyle.FormatCompactNumber(double)`(또는 Core `MetricFormatter`에 추가해 xUnit 검증) 도입: `0~999`는 정수(`428`), `1,000~9,999`는 `1.2천`, `10,000+`는 `1.2만`.
      - 표기 예: `"{gold}G  {gears}톱니  {fuel}%"` (연료는 라벨 `"연료"`를 생략하거나 공간 부족 시 `연료` 대신 연료 구역 강조색/경고색으로 `82%` 표시해 136dp 폭 안에 여유 있게 수납; `DrawString`에 `maxWidth` 지정).
      - 연료 20% 미만 또는 `StalledOutOfFuel` 시 연료 텍스트를 `AlertAmber` / 붉은색으로 강조.
- **절전 리드로우**: 기존 유지(평상시 2Hz / 버프 활성 60Hz / 긴급 알림 맥동 12Hz).

---

## 5. 수정 대상 파일 목록 (검토 #1, #3, #5, #13, #16, #19 반영)

| 파일 | 변경 내용 |
|---|---|
| `src/DesktopRail.Core/MiniTabPlacement.cs` | 직사각형 `(width, height)` 오버로드 + 점 포함 모니터 우선 선택(#7) |
| `src/DesktopRail.Core/ViewCycle.cs` | 신규: `ViewCycleStage`, `ExpandedViewTarget`, `ViewCycleDecision`, `ViewCycle.ResolveMiddleClick`(#21) |
| `src/DesktopRail.Core/Snapshots.cs` | `UiSettingsSnapshot.MediumViewX/Y` 추가 + `SanitizeUi` 쌍 정화(#16) |
| `game/UiStyle.cs` (또는 Core `MetricFormatter.cs`) | 짧은 숫자 포맷(`FormatCompactNumber`, 1.2천/1.2만) 추가(#10) |
| `game/Main.cs` | `DockState.Medium`, `CollapsedSizeDp(208, 64)`, `MediumSizeDp(320, 136)`, `_mediumRect`, `_mediumBubbleAlertRect`, `_lastExpandedTarget`, `_lastExteriorHideHud`, `canShowBubble`(#3), `SyncForcedCutscene` 억제 확장 |
| `game/Main.Layout.cs` | `ApplyState` `Medium` 전용 분기·히트박스 격리(#2), `SwitchToMediumView`, `CycleViewByMiddleClick`, `UpdateBadgeLayout`, `UpdateHoverAndClickThrough`, `OpenStoryDialogue` `canDisplay`(#3) |
| `game/Main.MiniTab.cs` | `ResolveCompactWindowRect(Vector2I)`(#8), `Collapsed`·`Medium` 공용 드래그·클릭·우클릭 처리, 머리말 주석 갱신(#5) |
| `game/Main.Input.cs` | 휠클릭 4단계 순환(`ViewCycle.ResolveMiddleClick`), `Medium` 맨 앞 분기(#2), 드래그 중 휠클릭 규칙(#9) |
| `game/Main.Draw.cs` | V2 `DrawCollapsedMiniTab` 2분할·조기 return 제거(#10, #11), V1 `DrawMediumView`(맨 앞 분기 #2, 앞쪽 여백 말풍선 #12, 정적 알림 점 #13) |
| `game/Main.Menus.cs` | 트레이 `ToggleOpen`(#17), 뷰 메뉴 라벨 `"최소화"` + `"중간 뷰"`(#5, #17), 미니 메뉴 동적 항목 |
| `game/Main.Persistence.cs` | `UpdateControlUiLayout`·`ToggleSoundPanel` `Medium` 가드(#13) |
| `game/ExteriorView.cs` | `Draw(..., bool focusLocomotive = false)`, `ClearSteamPuffs()`(`TrainBounds` 함께 초기화 #20) |
| `game/Main.DevShot.cs` | **필수(#1)**: `WindowSmokeScenario` `Collapsed` 직사각형 `(208, 64)` 단언 갱신 + `Medium` 단계(크기·투과·유령 히트박스 0·복귀 크기) 추가. (선택 #19: `--dev-shot=medium|collapsed`) |
| `docs/VIEW_RENDER_STUDY.md` | 18절 휠클릭 4단계 순환 계약 개정(#5), 17절 중간 뷰 정류장 정렬 예외 명시 |
| `tests/DesktopRail.Core.Tests/MiniTabPlacementTests.cs` | 직사각형 `(208, 64)`·`(320, 136)` + 64→208 확장 시 보조 모니터 튐 방지 테스트(#7) |
| `tests/DesktopRail.Core.Tests/ViewCycleTests.cs` | 신규: `ViewCycle.ResolveMiddleClick` 전 케이스 테스트(#21) |
| `tests/DesktopRail.Core.Tests/UiSettingsSnapshotTests.cs` | `MediumViewX/Y` 왕복·한쪽 누락 정화·구 세이브 `null` 테스트 3개(#16) |

---

## 6. 완료 기준

1. `.\tools\run_checks.ps1` 5항목 PASS: 단위 테스트 285개(현 실측, `checks-20261128-020350.log`) + 신규 테스트 전부 통과, 게임 빌드 경고 0, KeyProbe PASS, 경제 시뮬레이터 = 기준 출력.
2. `.\tools\run_checks.ps1 -Tier godot` 4/4 PASS (`WindowSmokeScenario`의 V2 직사각형 + V1 `Medium` 유령 히트박스 0 단언 포함).
3. 실기 확인(`owner-check`): 휠클릭 4단계 순환, 중간 뷰 크기·기관차 구도·앞쪽 여백 말풍선 클릭(컷신 종료 후 중간 뷰 복귀)·드래그 저장·보조 모니터 DPI, 최소화 뷰 208×64 고액 자원(`+5,000G/+500톱니` 여러 번) 잘림 없음, `--dev-perf` 중간 뷰 CPU 비교.

---

## 7. 오너 결정

| 날짜 | 항목 | 오너 답(원문) | 정리 |
|---|---|---|---|
| 2026-11-28 | D-V1-1 중간 뷰 배경 짧은 좌클릭 | `"A"` → 정정: `"아니, 권장이 첫 번째에 있길래 당연히 A인줄 알고 그걸로 하라고 했는데, 왜 B A 순서로 말해준거야. 나도 무시하도록 하고 싶었어."` | **무시(권장안, B)** 확정. 말풍선 알림 외 기차·배경 영역의 짧은 좌클릭은 아무 동작도 하지 않는다(드래그·휠클릭·우클릭만 허용). 말풍선 알림 클릭은 컷신이면 바로 열어 종료 후 중간 뷰 복귀, 스토리 대화면 일반 뷰로 펼쳐 열기 |

---

## 8. Claude 교차 검토 반영표 (2026-11-28, 22건 → 반영 21 · 오너 결정 1)

| # | 심각도 | 지적 요지 | 처리 | 이유·위치 |
|---|---|---|---|---|
| 1 | 높음 | `WindowSmokeScenario` 정사각형 단언이 V2에서 즉시 깨짐 + 파일 경로 오류 | **반영** | 5절 표를 `game/Main.DevShot.cs` 필수로 수정, `(208,64)` 단언 + `Medium` 검증 단계 추가 |
| 2 | 높음 | `Medium`에서 `_view`·HUD 히트박스 미격리로 유령 클릭·유령 버튼 발생 | **반영** | 3.1절: `ApplyState` `Medium` 전용 분기(`_mediumRect` 분리, HUD/외부 히트박스 비움) + 입력·그리기 맨 앞 분기 |
| 3 | 높음 | 열려 있던 `DialogueBubble`이 중간 뷰에서 보이지 않는 채 클릭을 먹음 | **반영** | 3.1절: `canShowBubble`/`canDisplay`에 `Medium` 제외(`Main.cs:298`, `Main.Layout.cs:340`) |
| 4 | 높음 | `Normal → Expanded` 복원 시 `_hideHudInExterior`가 항상 `false`로 소실 | **반영** | 3.5절: `_lastExpandedTarget` + `_lastExteriorHideHud` 분리 저장 |
| 5 | 높음 | 휠클릭 계약 변경이 `VIEW_RENDER_STUDY` 18절·주석·메뉴에 누락 + 결과표 부재 | **반영** | 3.5절 결과표 추가, 5절에 18절·주석·메뉴 라벨 개정 포함 |
| 6 | 중간 | 말풍선으로 연 컷신이 끝난 뒤 일반 뷰로 돌아감 | **반영** | 3.3절: 컷신은 `SwitchToNormalBar()` 없이 열어 `Medium` 자동 복귀 |
| 7 | 중간 | 기존 64×64 저장 좌표가 208폭으로 커질 때 보조 모니터에서 기본 모니터로 튈 수 있음 | **반영** | 2.1절: `savedX/Y` 점 포함 모니터 우선 선택 후 `(width, height)` 클램프 + 테스트 |
| 8 | 중간 | 정사각형 오버로드 유지가 `ResolveMiniTabRect(_winSize.X)` 오용을 숨김 | **반영** | 2.1절: 게임 계층 `ResolveCompactWindowRect(Vector2I)`로 시그니처 교체 |
| 9 | 중간 | 드래그 중 휠클릭 규칙 모순 + 위치 저장 누락 | **반영** | 2.2·3.5절: 드래그 중 휠클릭 무시, 단순 누름이면 누름 취소 후 순환 |
| 10 | 중간 | V2 하단 자원 줄 136dp 넘침 위험 + `FormatCompact`/`CoinGold` 부재 + 기호 모순 | **반영** | 4.1절: 기호 제거(`G`·`톱니`·`%`), `FormatCompactNumber`(천/만) 신설, `maxWidth` 적용 |
| 11 | 중간 | `DrawCollapsedMiniTab` 전체 폭 계산·긴급 분기 조기 `return`으로 우측 정보 누락/겹침 | **반영** | 4.1절: `leftRect(0~60dp)`/`rightRect(66~202dp)` 분리 + 조기 `return` 제거 |
| 12 | 중간 | 중간 뷰 말풍선 알림이 굴뚝·증기 경로(`End.X - 18`)를 정확히 가림 + 크기 불일치 | **반영** | 3.3절: 기관차 앞쪽 여백(`End.X + 6`) 배치, `48×28dp` 단일화 |
| 13 | 중간 | `Main.Persistence.cs` `_controlLayer`·사운드 패널 처리 누락(파일명 오류 포함) | **반영** | 3.1·5절: `Main.Persistence.cs` `canShowLayer`/`ToggleSoundPanel` `Medium` 제외 + 정적 알림 점 |
| 14 | 중간 | `_lastExpandedWasExterior` 갱신 지점·저장 여부 미정의 | **반영** | 3.5절: `ExpandedViewTarget` 세션 한정, `OpenCutscene` 제외 명시 |
| 15 | 중간 | 보조 모니터 배율 차이 흐림(`VIEW_RENDER_STUDY` 4.4절) 미표시 | **반영** | 3.1절에 제약 명시 + 실기 확인 항목 추가 |
| 16 | 낮음 | `SanitizeUi` 쌍 정화 누락 + 테스트 파일명(`UiSettingsSnapshotTests`) 오류 | **반영** | 2.3·5절: `SanitizeUi` 쌍 정화 + `UiSettingsSnapshotTests` 3건 추가 |
| 17 | 낮음 | 트레이 "열기/접기"·뷰 메뉴 라벨 불일치 | **반영** | 3.4절: `Medium`은 "열기" 취급, 라벨 `"최소화"`/`"일반 뷰로"` 통일 |
| 18 | 낮음 | 중간 뷰 60Hz 갱신 비용 미명시 | **반영** | 3.2·6절: 60Hz 의도 명시 + `--dev-perf` 비교 측정 추가 |
| 19 | 낮음 | `--dev-cycle`/`--dev-window-cycle`/`--dev-shot` 누락 | **반영** | 5절 표에 선택 항목 명시 |
| 20 | 낮음 | 상태 전환 첫 프레임 `TrainBounds` 이전 좌표 잔존 | **반영** | 3.2·3.3절: `ClearSteamPuffs()`에서 `TrainBounds` 초기화 + 크기 > 1 가드 |
| 21 | 낮음 | `ViewCycle.Next()` 단독 분리는 테스트 가치 낮음 | **반영** | 2.2절: `ViewCycle.ResolveMiddleClick(...)` 결정 함수로 확장해 계약표 검증 |
| 22 | 낮음 | 완료 기준 테스트 수 실측값 미기재 | **반영** | 6절: 현 실측 285개(`checks-20261128-020350.log`) 기준 명시 |
| (7절 #1) | 결정 | 중간 뷰 배경 짧은 좌클릭(일반 뷰 복귀 vs 무시) | **오너 결정** | AI끼리 의견 갈림 → 결정 카드(D-V1-1)로 오너 확인 |
