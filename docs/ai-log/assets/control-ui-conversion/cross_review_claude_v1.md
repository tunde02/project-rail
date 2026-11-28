# 교차 검토 보고서: Control UI 전수 전환(UI-03~UI-13) + 아트 2세트 연동

- 검토자: Claude Opus 5.5 (메인 세션) + 하위 에이전트 3개(Opus 5.5: 입력 격리 / 생명주기 / 레이아웃)
- 검토일: 2026-11-28
- 대상: `main`, 커밋 범위 `3d3cd3d..229a645`
- 방식: 읽기 전용(파일 수정·커밋·게임 실행 없음)
  - 심각도 중간 이상인 지적은 메인 세션이 코드를 열어 다시 확인했습니다.
  - 높이·겹침 수치는 코드로 계산했습니다. 글꼴 줄 높이는 글꼴 크기의 약 1.35배로 어림했으므로, 실기 확인이 필요합니다.
- 기준 문서: `AGENTS.md`, `docs/ART_AND_CONTROL_UI_PLAN.md` 4절, `docs/V1_V2_TECH.md` 3절

## 요약

| 영역 | 높음 | 중간 | 낮음 |
|---|---|---|---|
| 1. 입력 격리 | 2 | 4 | 4 |
| 2. 생명주기·구독 | 0 | 1 | 4 |
| 3. 레이아웃·DPI | 0 | 6 | 5 |
| 4. 도착 시퀀스 카메라 | 1 | 1 | 4 |

- 높음 3건: 1-1, 1-2, 4-1
- 실제 메모리 누수, 이중 해제, 중복 인스턴스, GetNode 경로 불일치는 없습니다.

## 1. 입력 격리 (비포커스·클릭 투과·우클릭·휠클릭)

| # | 심각도 | 위치 | 문제 | 제안 |
|---|---|---|---|---|
| 1-1 | **높음** | `game/ui/EmotionTunerCard.cs:325-330` | `if (e is InputEventMouseButton) AcceptEvent();`가 우클릭·휠클릭까지 삼킵니다. 예전 `HandleTunerInput`은 왼쪽 클릭과 휠만 소비했으므로 회귀입니다. 카드 위에서 뷰 메뉴와 4단계 순환이 동작하지 않습니다. | 왼쪽 클릭과 휠 업·다운만 소비합니다. 우클릭·휠클릭은 `ContextMenuRequested`/`MiddleClickRequested`로 넘깁니다. ActionButton에도 같은 전달을 붙입니다. |
| 1-2 | **높음** | `game/ui/CutsceneOverlay.tscn:14,19,23`, `game/ui/CutscenePanel.cs:382` | CardPanel과 무대 차단기 2개가 Stop인데 왼쪽 클릭만 처리하고, `MiddleClickRequested`가 없습니다. 예전에는 `Main.Input.cs:20`에서 화면 어디서든 휠클릭을 받았습니다. 지금은 카드와 무대 위에서 V1_V2_TECH 3.5의 "컷신 중 휠클릭 → Collapsed" 규칙이 동작하지 않습니다. | 카드·본문·차단기·버튼에 휠클릭 전달을 추가하고 `CycleViewByMiddleClick`에 연결합니다. |
| 1-3 | 중간 | `game/ui/CrewTab.cs:289-299`, `game/ui/CodexTab.cs:339-363` | 동적으로 만드는 카드가 Stop이고 왼쪽 클릭만 처리합니다. 목록과 그리드가 탭 면적 대부분이라 그 위에서 우클릭·휠클릭이 사라집니다. | 왼쪽 클릭이 아니면 `OnPassthroughGuiInput(e)`를 호출합니다. |
| 1-4 | 중간 | `game/ui/CodexTab.tscn:82-85`, `game/ui/CodexTab.cs:119` | DetailView가 Stop인데 전달 연결이 없습니다. 전달은 부모 BgPanel에만 붙어 있어서, 이벤트가 DetailView에서 멈춥니다. | DetailView를 Pass로 바꾸거나 전달을 연결합니다. |
| 1-5 | 낮음~중간 | `JournalTab.cs:96-118,423-445`, `CrewTab.cs:82-83,451`, `CodexTab.cs:127-135`, `InteriorPanel.cs:64` | 이 버튼들에는 전달 연결이 없습니다. CompactHud, HudOverlays, ExpandedShell, InteriorPanel 푸터는 연결되어 있어서, 장면마다 처리 방식이 다릅니다. ScrollContainer 안의 스크롤바도 같은 이유로 이벤트를 삼킬 것으로 봅니다(불확실). | 탭마다 "자식 Button에 전달을 일괄 연결하는" 헬퍼를 두고, 동적으로 만드는 버튼에도 적용합니다. |
| 1-6 | 중간(불확실) | `game/Main.Layout.cs:23-172` | `ApplyState`가 `UpdateControlUiLayout`을 부르지 않습니다. 그래서 Control의 Visible과 위치는 다음 `_Process`에서야 바뀝니다. 그 사이 새 창 크기에 옛 Control이 한 프레임 그려지거나, 같은 입력 묶음 안의 다음 클릭을 옛 Control이 먹을 수 있습니다. | `ApplyState` 끝에서 `UpdateControlUiLayout(0f)`를 호출합니다. |
| 1-7 | 낮음 | `game/Main.Persistence.cs:273,289`, `game/ui/CompactHud.cs:437-450` | 예전에는 컷신 중 우클릭 메뉴를 막았는데, 지금은 HUD와 배지 위 우클릭이 바로 `ShowViewContextMenu`로 갑니다. | 의도한 변경이 아니면 `ShowViewContextMenu`에 컷신 가드를 둡니다. |
| 1-8 | 낮음 | `game/Main.Input.cs:16-17,34-40` | 툴팁 숨김과 사운드 패널의 바깥 클릭 닫기가 `_UnhandledInput`에서만 일어납니다. Stop 노드를 클릭하면 사운드 패널이 열린 채 남습니다. | 공통 처리를 전달 핸들러나 `_Input`으로 옮깁니다. |
| 1-9 | 낮음 | `game/ui/CompactHud.cs:232-233`, `game/ui/ExpandedShell.cs:239-240` | 손잡이 22dp와 닫기 24dp가 예전 판정 영역 36dp(`HandleHitDp`)보다 좁습니다. `HandleHitDp` 상수는 이제 쓰이지 않습니다. | 판정 영역을 넓히거나 상수를 정리합니다. |
| 1-10 | 낮음(불확실) | `game/InteriorView.cs:96-107` | 단면을 드래그하다 커서가 조율 카드나 [뷰 리셋] 위를 지나면, 그 구간에서 팬이 멈출 수 있습니다. | 실기로 확인합니다. |

### 문제없음으로 확인한 것
- FocusMode는 tscn(`focus_mode = 0`)과 코드(`FocusModeEnum.None`) 양쪽 모두 None입니다. `GrabFocus` 호출도 없습니다. 창 설정은 `project.godot`의 `no_focus=true`입니다.
- 장식용 Label, TextureRect, 컨테이너와 장면 루트 12개는 Ignore입니다.
- `UpdateControlUiLayout`은 Collapsed·Medium에서 12개 장면을 모두 `Visible=false`로 둡니다. 컷신 중에는 셸, 탭, 조율 카드, 말풍선, 툴팁을 숨깁니다.
- 클릭 투과는 창 전체 `WS_EX_TRANSPARENT` 하나로만 켜고 끕니다(Collapsed 전용). 그래서 새 Control의 영역과 어긋날 여지가 없습니다.

## 2. 생명주기·구독 누수

| # | 심각도 | 위치 | 문제 | 제안 |
|---|---|---|---|---|
| 2-1 | 중간 | `game/ui/CompactHud.cs:331,357-358` 외 12개 장면의 `UpdateState` | 값이 같아도 매 프레임 `AddThemeColorOverride`/`AddThemeStyleboxOverride`를 다시 호출합니다. 테마 변경 통지가 매 프레임 레이아웃과 텍스트 셰이핑을 무효화할 가능성이 있습니다. 엔진 동작은 소스 기준이고 실측하지 않아 불확실입니다. | 마지막에 적용한 값을 필드에 두고 바뀔 때만 적용합니다. 고친 뒤 `--dev-perf`로 전후를 비교합니다. |
| 2-2 | 낮음 | 2-1과 같은 줄들 | `"font_color"` 같은 문자열이 호출마다 `StringName`으로 바뀌며 할당됩니다. | `static readonly StringName` 상수를 둡니다(예: UiStyle). |
| 2-3 | 낮음 | `CompactHud.cs:166,214-280`, `HudOverlays.cs:135-167`, `DialogueBubblePanel.cs:71-100`, `CutscenePanel.cs:119-256` | 배율이 바뀔 때 이전 StyleBox를 Dispose하지 않습니다. 나머지 8개 장면과 방식이 다릅니다. 누수는 아닙니다. | `_x?.Dispose(); _x = new ...` 패턴으로 맞춥니다. |
| 2-4 | 낮음 | `game/Main.Persistence.cs:378,425` | 람다 구독 2건에 대응하는 `-=`가 없습니다. 발행자가 Main의 자식이라 실제 누수는 없습니다. | 메서드로 바꾸고 `-=`를 추가합니다. |
| 2-5 | 낮음(잠재) | 12개 장면의 `_ExitTree` | 정리는 `_ExitTree`에서, 구독은 `_Ready`에서 합니다. 노드를 트리에서 뺐다가 다시 붙이면 버튼 연결이 사라집니다. 지금은 그런 경로가 없습니다. | 붙였다 떼는 구조로 바꿀 때 `_EnterTree`/`_ExitTree` 쌍으로 맞춥니다. |

추가로, `ResourceTab.cs:204`와 `EmotionTunerCard.cs:169-180`은 tscn 노드가 없으면 NRE가 날 수 있습니다. 지금 tscn에는 노드가 모두 있어서 실제로는 발생하지 않습니다.

### 문제없음으로 확인한 것
- UI 장면이 Sim·Story·Session의 C# event를 구독하는 곳이 없습니다. 장면 안의 람다 구독은 모두 자식 노드의 Godot 시그널이라, 노드가 해제될 때 같이 정리됩니다.
- JournalTab, CrewTab, CodexTab의 동적 목록은 `RemoveChild` 다음 `QueueFree`로 비웁니다. 재구성은 상태 시그니처가 바뀔 때만 일어납니다.
- `SetupControlUi`는 `_Ready`에서 한 번만 불리고, 장면을 한 번씩만 Instantiate합니다. 상태가 바뀔 때는 Visible만 바꿉니다.
- 12개 장면의 `GetNode` 경로를 tscn과 대조했고 불일치는 0건입니다.

## 3. 레이아웃·DPI

기준은 720p 125%(`_scale=1.25`)입니다. 이때 창 높이는 Docked 163px, 확장 패널 396px, 외부 뷰(45%) 324px입니다.

| # | 심각도 | 위치 | 문제 | 제안 |
|---|---|---|---|---|
| 3-1 | 중간 | `game/ui/HoverTooltipPanel.cs:184-187` | 툴팁이 창보다 높으면 Clamp가 `y=margin`에서 멈추고 상자는 창 밖으로 이어집니다. 구조는 코드로 확인했습니다. 예: [머무르기] 툴팁은 약 210px인데 쓸 수 있는 높이가 148px이라 약 60px가 잘립니다(어림값). | 넘치면 Meta·Live를 숨기거나 본문 줄 수를 제한합니다. |
| 3-2 | 중간 | `game/ui/EmotionTunerCard.cs:302-305` | `cardH = min(…, vp.H-12s)`가 최소 크기보다 작으면 Godot이 최소 크기로 다시 키웁니다. 카드 최소 높이 약 182 > 상한 160이라 FooterPanel을 약 7px 가립니다. 또 카드 윗변이 [뷰 리셋] 버튼을 덮어 버튼이 눌리지 않습니다. | 축약 모드를 두거나, 카드 윗변을 리셋 버튼 아래로 제한합니다. |
| 3-3 | 중간(불확실) | `game/ui/DialogueBubblePanel.cs:217,238,242` | `bubbleH`는 초상화 크기로만 정합니다. 긴 대사(`story_ch0.json` 중 57~71자 4건)는 3줄이 되어 아래로 0~3px 넘칠 수 있습니다. | `GetCombinedMinimumSize().Y`로 높이를 다시 잡고 위치를 다시 Clamp합니다. |
| 3-4 | 중간 | `game/Main.Layout.cs:225-233` ↔ `DialogueBubblePanel.cs:235-238` | Docked에서 말풍선(x 635~)이 [▶ 새 장면]과 일지 배지(x 630~, y 118~153)를 덮어, 배지가 보이지도 눌리지도 않습니다. 1080p에서는 겹치지 않습니다. | 말풍선이 보이면 시작 x를 배지 뒤로 밀거나 배지 줄을 옮깁니다. |
| 3-5 | 중간 | `game/Main.Persistence.cs:904-905,451` | 오프라인 정산 배지와 말풍선이 오른쪽 위에서 겹칩니다(1080p와 720p 모두). 배지가 위에 그려져서, 겹친 곳을 누르면 대사가 넘어가지 않고 정산이 수령됩니다. 회귀인지는 불확실합니다. | 말풍선이 보이는 동안 배지를 옮기거나, 말풍선 위쪽 한계를 배지 아래로 둡니다. |
| 3-6 | 중간 | `game/Main.Persistence.cs:954`, `game/Main.Layout.cs:43` | HUD 위 여백이 10.5px뿐이라 상태 배너(27.5px)가 HUD 윗줄을 덮습니다. 클릭은 통과하고 화면에서만 가립니다. `minDockedH`가 배너 자리를 계산에 넣지 않았습니다. | `minDockedH`에 배너 높이를 더하거나 배너를 HUD 오른쪽으로 옮깁니다. |
| 3-7 | 낮음 | `game/CelebrationStage.cs:67,86` | 무대 여유가 150dp보다 작으면 2D 깃발 장식이 카드 Control 아래에 깔려 보이지 않습니다. | 장식을 카드 바깥으로 옮기거나 CutscenePanel 안에서 그립니다. |
| 3-8 | 낮음(불확실) | `game/CutsceneOverlay.cs:88` | 컷신 카드 최소 높이 약 221 > `panelH` 211입니다. HUD와의 여유가 4px뿐이고, 카드가 커지면 무대 차단기 높이와 어긋납니다. | 높이가 모자라면 초상화를 줄입니다. |
| 3-9 | 낮음(불확실) | `game/ui/HoverTooltipPanel.cs:164-172` | autowrap Label은 폭이 정해진 뒤에야 높이가 확정되므로, 첫 표시 프레임에 높이를 잘못 재어 뒤집기·Clamp를 틀리게 판정할 수 있습니다. | Label 폭을 먼저 넣고 재거나, 첫 프레임에는 투명하게 숨깁니다. |
| 3-10 | 낮음(불확실) | `game/ui/HoverTooltipPanel.cs:170` | 제목·태그 줄에 줄바꿈과 clip이 없어, `maxBoxW`를 넘으면 오른쪽이 잘립니다. | `clip_text`를 주거나 폭을 다시 잽니다. |
| 3-11 | 낮음(불확실) | `game/Main.Layout.cs:35` | `_scale`은 `ApplyState`에서만 다시 계산하고, `WM_DPICHANGED` 처리가 없습니다. 배율만 바꿨을 때 다시 배치되는지 확인하지 못했습니다. | 실기로 확인하고, 필요하면 DPI를 주기적으로 비교합니다. |

DEV 모드 한정으로, 720p에서는 DEV 버튼이 말풍선 아래에 가려집니다(`Main.Layout.cs:156-159`, 낮음).

### 문제없음으로 확인한 것
- CompactHud: 최소 높이 약 110px < 142.5px입니다.
- ExpandedShell: 헤더 버튼 폭 합 약 750px < 1145px입니다.
- InteriorPanel 푸터: 영역 안에 들어갑니다.
- 음수 크기가 되는 경로는 없습니다.
- Z-order: 2D(레이어 0)는 항상 Control(`Layer=10`) 아래입니다. 형제 순서는 HUD < 탭 < 튜너 < HudOverlays < 말풍선 < 컷신 < 오프라인 배지 < 사운드 < 툴팁입니다.
- 모든 장면이 배율 변화를 감지해 `ApplyScale`을 다시 적용합니다.

## 4. 도착 시퀀스 카메라 (`game/ExteriorView.cs`)

| # | 심각도 | 위치 | 문제 | 제안 |
|---|---|---|---|---|
| 4-1 | **높음** | `game/ExteriorView.cs:130` | 여러 역을 한 번에 지날 때(`deltaStops > 1 \|\| < 0`)의 스냅이 `SnapToCurrentState(sim, scale, viewportSize)`로 `referenceWidth`를 빠뜨립니다. 중간 뷰에서는 `_referenceWidth`와 `_profile`이 480dp 창 폭으로 바뀌고, `_arrival` 진행도도 좁은 프로파일 기준으로 맞춰집니다. 다음 프레임 `Update`가 전체 폭으로 되돌리므로 정류장 위치가 튀고, 정차 위치와 남은 시간도 어긋납니다. 오프라인 복귀나 `fast` 20배속에서 일어납니다. | `SnapToCurrentState(sim, scale, viewportSize, profileWidth)`로 넘깁니다. |
| 4-2 | 중간 | `game/ExteriorView.cs:486`(`sh` 82→104), `game/Main.cs:102` | 역명판 꼭대기가 레일 36 + 104 + 22 = **162dp**로, 중간 뷰 높이 160dp를 넘습니다. 창 높이는 82dp 기준으로 정한 값입니다(V1_V2_TECH 3.1). Docked 720p 125%(130dp)에서는 지붕과 역명판이 더 많이 잘립니다(예전 140dp → 지금 162dp). | 중간 뷰 높이를 162dp 이상으로 늘리거나 `sh`를 조정하고, 문서 수치를 갱신합니다. |
| 4-3 | 낮음 | `game/ExteriorView.cs:290` | 역 실루엣은 `cameraShiftX*0.25`로 시차 적용되어, 중간 뷰에서 승강장과 따로 놉니다. 1080p 100%에서는 정차 중 실루엣이 x≈607로 창(480) 밖에 있고, 720p 125%에서는 승강장 오른쪽에 떨어져 보입니다. | 실기로 보고 실루엣의 시차를 끄거나 줄일지 정합니다. |
| 4-4 | 낮음 | `game/ExteriorView.cs:306-326` ↔ `:580-587` | `ComputeLocomotiveCameraShiftX`가 열차 폭 계산을 중복하고, 일반 뷰의 `startX` Clamp를 반영하지 않습니다. 편성이 `refW-24`보다 길어지면 일반·중간 뷰 사이에서 정류장이 어긋납니다. 지금 편성(4칸 약 555dp)에서는 일어나지 않습니다. | 폭 계산을 함수 하나로 합치고 Clamp까지 같이 씁니다. |
| 4-5 | 낮음 | `game/Main.Layout.cs:70` | `_fullViewportWidthPx`는 `ApplyState`에서만 갱신됩니다. 도착 연출 중 작업 영역이 바뀌면(작업 표시줄 변경 등) 프로파일이 바뀌어 정류장이 튀고, 퇴장 정류장 x도 옛 기준으로 남습니다. 기준이 늘 기본 모니터라 창을 다른 모니터로 옮기는 것은 영향이 없습니다. | 드문 경우라 받아들일지 정합니다. 받아들이면 문서에 적습니다. |
| 4-6 | 낮음(문서) | `docs/V1_V2_TECH.md` 3.2 "도착 연출 정합" | 문서는 아직 "중간 뷰 `CenterX=0`, 정류장이 창 전체를 덮음"이라고 되어 있습니다. 지금 구현은 전체 폭 기준의 카메라 오프셋입니다. | 문서를 갱신합니다. |

### 문제없음으로 확인한 것
- Docked·Expanded는 `BottomStrip` 폭이 `usable.Size.X`(= 기준 폭)와 같아서 카메라 오프셋 0과 맞습니다.
- 중간 뷰 ↔ 일반 뷰 전환은 같은 기준 폭을 쓰므로 스냅 없이 이어집니다.
- 퇴장 정류장의 제거 판정은 세계 좌표 기준이고 화면 밖에서 일어나 튀지 않습니다.
- 전조등 빛(115dp)과 말풍선 알림(48dp)은 중간 뷰 오른쪽 28% 여백(134dp) 안에 들어갑니다.

## 전체 구조 의견
- **유지**: 장면 13개를 한 번만 만들고 Visible만 토글하는 구조, CanvasLayer 하나에 형제 순서로 Z를 관리하는 방식, 장식 노드 Ignore 규칙. 모두 맞게 되어 있습니다.
- **유지**: 카메라를 "일반 뷰 세계를 잘라 보는 오프셋"으로 통합한 방식. 4-1 한 줄만 고치면 전환이 이어집니다.
- **수정**: Stop 노드가 우클릭·휠클릭을 넘기는 방식이 장면마다 다릅니다(1-1~1-5). 기반 클래스나 공용 헬퍼 하나로 강제하는 편이 회귀를 막습니다.
- **수정**: `UpdateState`의 매 프레임 테마 재적용(2-1)과, 낮은 창에서 최소 크기가 Clamp를 이기는 배치들(3-1, 3-2)은 "바뀔 때만 적용"과 "넘치면 축약" 규칙으로 정리할 것을 권합니다.
- **실기 확인 필요**: 720p 125%에서 3-1~3-6, 4-2, 4-3. ART_AND_CONTROL_UI_PLAN 4.2 DoD 4번 기준에 해당합니다.

## 권장 처리 순서
1. 4-1(한 줄 수정)
2. 1-1, 1-2 → 1-4, 1-3 → 1-5 일괄 정리
3. 3-2, 3-4, 3-5
4. 4-2(중간 뷰 높이)
5. 2-1(성능 실측 후 결정)
6. 나머지 낮음 항목
