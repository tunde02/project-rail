# 교차 검토 보고서: Phase B 고정 크기 투명 창 계획서

- 검토 대상: `docs/PHASEB_FIXED_CANVAS_PLAN.md`
- 검토일: 2026-11-29
- 방식: 읽기 전용. 계획서의 주장을 실제 코드와 대조했다. 코드로 확인하지 못한 항목은 `불확실`로 표기했다.

## 요약

| 심각도 | 건수 |
|---|---|
| 높음 | 5 |
| 중간 | 7 |
| 낮음 | 4 |

가장 큰 문제 세 가지:
1. 애니메이션 중 `_winSize`(논리 크기)와 `_canvasOffsetY`(현재 노출 높이) 정의가 서로 맞지 않는다. 계획대로 하면 레일과 열차가 위아래로 미끄러진다. 계획서의 "열차·지면 고정" 연출이 성립하지 않는다(#1).
2. 클리핑이 2D 월드(`Main`)에만 걸린다. `CanvasLayer`의 Control UI는 클립되지 않아 애니메이션 중 투명 여백에 그대로 노출된다(#2).
3. `Main`의 `_Input`/`_UnhandledInput`가 받는 좌표는 뷰포트(OS 창) 좌표다. `CanvasLayer.Offset`도 `Main.Position`도 이 좌표를 바꾸지 않는다. 사운드 패널 바깥 클릭 판정과 구역 상세 Pan & Zoom이 어긋난다(#3·#4). 기본 설정(45%, 컷신 55%)에서도 Expanded에 약 10% 오프셋이 생기므로 Docked뿐 아니라 확장 뷰에서도 재현된다.

---

## 지적 목록

### 1. 좌표계 (점검 항목 1)

#### #1 [높음] 애니메이션 중 논리 크기·오프셋 정의 모순으로 레일이 흔들림
- **위치**: 계획서 1절 2항, 3절 "동작"
- **근거**: `src/DesktopRail.Core/SkyLayout.cs:62-63`(`RailBaselineY = windowHeight - RailOffsetDp*scale`, 하단 기준), `game/ExteriorView.cs:190-191`, `game/Main.Layout.cs:72`
- **문제**: 3절은 매 프레임 `_canvasOffsetY = osH - round(_currentVisibleH)`로 오프셋을 바꾼다. 그런데 `_winSize`(논리 크기)는 `ApplyState`에서 목표 상태 크기로 한 번만 정해진다(`Main.Layout.cs:72`). 레일은 논리 뷰 하단 기준(`h - 36dp`)에 있으므로 화면상 레일 Y는 `offset + logicalH - 36dp`가 된다.
  - Docked→Expanded: logicalH가 바로 목표값(큼)이 되고 offset은 아직 큰 값이다. 그래서 논리 뷰 하단이 OS 창 아래로 `targetH - currentH`만큼 밀려 나간다. HUD·레일·열차가 화면 밖에서 올라오고, "지면 고정, 하늘만 펼쳐짐"과 반대 그림이 된다.
  - Expanded→Docked: 반대로 작은 논리 뷰가 위쪽에 떠 있다가 내려온다.
  - `_winSize`도 매 프레임 `_currentVisibleH`로 바꾸면 레일은 고정되지만, `_hudRect`·`_expandedRect`·배지·컷신 레이아웃은 `ApplyState` 안에서만 계산된다(`Main.Layout.cs:98-173`). 결국 매 프레임 `ApplyState` 수준의 재배치가 필요해진다.
- **제안**: "위치 오프셋"과 "노출(클립) 높이"를 두 변수로 나눈다.
  - `Main.Position.Y = _controlLayer.Offset.Y = osH - logicalH(목표)`: 상태 전환 시 한 번만 바꾼다.
  - 외부 배경은 상태와 무관하게 **OS 캔버스 전체 높이**로 그린다(`_exterior.Draw(this, new Rect2(0, -offset, w, osH), ...)`). `RailBaselineY`가 하단 기준이므로 레일의 화면 위치는 어느 상태에서나 같다.
  - 애니메이션은 클립 rect의 위쪽 경계(`osH - currentVisibleH`)만 보간한다. 이렇게 하면 레일·열차가 1px도 움직이지 않고, 레이아웃 재계산도 상태 전환 때 한 번이면 된다.
  - Expanded→Docked에서는 패널 UI를 즉시 숨기고, 배경 클립만 줄어들게 한다.

#### #2 [높음] Control UI(`CanvasLayer`)는 `Main` 클립 대상이 아님
- **위치**: 계획서 1절 3항, 3절
- **근거**: `game/Main.ControlUi.cs:52-53`(`CanvasLayer`를 `Main`의 자식으로 추가), `game/Main.ControlUi.cs:240-246`
- **문제**: `CanvasLayer`는 별도 캔버스라서 부모 `Node2D`의 Transform과 클립을 상속하지 않는다. 확장 패널(`_expandedRect` 상단 `topPad=10px`), 탭 크롬, 컷신 카드, 말풍선은 애니메이션 시작 프레임부터 목표 레이아웃 전체 크기로 투명 여백에 그려진다. "하늘과 UI가 스르륵 펼쳐짐"은 2D 배경에만 적용된다.
  - 참고: `Main.Position`이 `CanvasLayer`에 이중 적용되지는 않는다. 같은 성질 때문에 두 곳에 각각 오프셋을 주는 계획 자체는 맞다.
- **제안**: (a) `_controlLayer` 바로 아래에 루트 `Control` 하나를 두고 `ClipContents=true`, `MouseFilter=Ignore`로 설정한 뒤 16개 장면을 그 아래로 옮긴다. 루트의 Position/Size를 노출 rect로 맞춘다. `MouseFilter=Ignore`가 빠지면 루트가 빈 영역 클릭을 먹어서 `_UnhandledInput`의 배경 우클릭 메뉴(`Main.Input.cs:61-64`)가 죽는다. 장면들의 앵커가 뷰포트 기준 full-rect라면 기준이 바뀐다. 이 부분은 `불확실`(tscn 미확인)이다.
  (b) 더 단순한 대안: 애니메이션 동안 패널형 Control만 알파 페이드하거나, 애니메이션이 끝난 뒤 표시한다.

#### #3 [높음] 사운드 패널 바깥 클릭 판정 좌표 불일치
- **위치**: 계획서 4절 `Main.Input.cs` 행(보정 대상에 미기재)
- **근거**: `game/Main.Input.cs:17`(`_soundPanel.GetGlobalRect().HasPoint(mb.Position)`)
- **문제**: `_Input`의 `mb.Position`은 뷰포트 좌표다. `Control.GetGlobalRect()`는 소속 `CanvasLayer` 기준 좌표라서 `Layer.Offset`이 빠져 있다. 오프셋이 있으면 비교값이 `offset`만큼 어긋난다. Docked(1080p 기준 offset ≈ 60%−18% ≈ 450px, 패널 높이보다 큼)에서는 **패널 안을 클릭해도 패널이 닫힌다**. 오프셋이 0인 지금은 드러나지 않는다.
- **제안**: `mb.Position - new Vector2(0, _canvasOffsetY)`로 보정하거나 `_soundPanel.GetGlobalMousePosition()`으로 비교한다.

#### #4 [높음] 구역 상세 Pan & Zoom 좌표 어긋남(기본 설정에서도 발생)
- **위치**: 계획서 4절 `Main.Input.cs` 행
- **근거**: `game/Main.Input.cs:46`(`_interior.HandleInput(e, _expandedContentRect, ...)`), `game/InteriorView.cs:57-74`(`_viewportRect.HasPoint(mb.Position)`, `ApplyZoom(..., mb.Position.X)`), `game/Main.Layout.cs:51-61`(컷신 55% 대 패널/외부 설정 기본 45%)
- **문제**: `Node2D`의 `_UnhandledInput` 이벤트 좌표는 `Main.Position`이 반영되지 않은 뷰포트 좌표다. `fixedCanvasH = max(expandedH, cutsceneH)`이므로 기본 설정에서 Expanded의 오프셋은 1080p 기준 약 108px이다. 휠 줌 판정, 드래그 시작, 구역 히트 판정(`InteriorView.cs:86`)이 그만큼 위로 어긋난다. 드래그 delta(`InteriorView.cs:104`)는 상대값이라 영향이 없다.
- **제안**: `_UnhandledInput` 첫 줄에서 `e = MakeInputLocal(e);`를 한 번 호출한다. `CanvasItem.MakeInputLocal`은 `Main`의 캔버스 Transform(Position 포함)을 역적용하므로 따로 `ToLogicalMouse` 함수를 만들 필요가 없다. `_Input`(#3)은 Control 좌표계라서 이 방법이 맞지 않으므로 따로 보정한다.

#### #5 [중간] `ApplyState`가 OS rect의 크기를 레이아웃에 직접 사용
- **위치**: 계획서 4절 `Main.Layout.cs` 행
- **근거**: `game/Main.Layout.cs:65-74`, `105`, `117`, `127`, `130`
- **문제**: `win`(OS 창 rect) 하나를 `ApplyWindowRect`에 넘기고, 같은 `win.Size`로 `_mediumRect`·`_hudRect`·`_expandedRect`를 계산한다. `_winSize`만 논리 크기로 바꾸고 이 줄들을 놓치면 HUD가 캔버스 하단 기준으로 계산되고 오프셋이 한 번 더 더해진다(**이중 적용**).
- **제안**: `logicalRect`와 `osRect`를 명시적으로 나누고, 레이아웃 줄은 전부 `logicalRect.Size`를 쓴다.

#### #6 [낮음] 그 밖에 OS 창 기준 마우스 계산
- **근거**: `game/Main.cs:303`(진단 로그 `mouseLocal`), `game/Main.DevShot.cs:370`, `game/Main.DevShot.cs:401`(`_winSize`와 실제 창 크기 비교)
- **문제/제안**: `Main.cs:303`은 로그 전용이지만 진단 시 혼동을 일으킨다. `osLocal`/`local`을 둘 다 출력하도록 같이 고친다. DevShot은 계획서에 이미 들어 있다.

#### 확인 결과(문제 없음)
- 툴팁 히트 판정: `InteriorPanel`/`ResourceTab`/`CompactHud`/`ExpandedShell`/`EmotionTunerCard`는 `GetGlobalRect()`(레이어 기준)와 `localMouse`를 비교한다(`game/ui/InteriorPanel.cs:324` 등). 계획서 2절 4항처럼 `local = osLocal - (0, offset)`로 넘기면 일관된다.
- Control 자체의 GUI 입력(버튼 클릭 등)은 Godot가 `CanvasLayer` Transform을 반영해 처리하므로 별도 보정이 필요 없다.
- `PopupMenu`: `embed_subwindows=false`(`game/project.godot:34`)이고 `ShowContextPopup`이 화면 좌표 `DisplayServer.MouseGetPosition()`을 쓴다(`game/Main.Menus.cs:215-218`). 바깥 클릭 판정도 화면 좌표다(`Main.Menus.cs:251-262`). 오프셋 영향이 없다.
- `HoverTooltipPanel.UpdateState(_tooltip, winVec, ...)`(`Main.ControlUi.cs:544`)가 논리 크기 안으로 클램프하는지는 `HoverTooltip.cs`를 읽지 않아 `불확실`하다.

### 2. 클리핑 (점검 항목 2)

#### #7 [높음] `y < 0`으로 그리는 요소가 실제로 있음(지금은 OS 창 경계가 대신 잘라 줌)
- **근거**:
  - `game/SkyLayerRenderer.cs:84-100`: 하늘 타일을 `skyTopY = railY + overlap - skyH`에서 그린다. `windowTop`보다 위일 때도 클램프 없이 `DrawTextureRect`한다(`skyTopY > windowTop`일 때만 빈칸을 채움).
  - `game/SkyLayerRenderer.cs:248`, `game/SkyLayerRenderer.cs:322`: 층별 스프라이트를 `railY - 고도dp - drawH` 위치에 그리고 상단 클램프가 없다.
  - `game/ExteriorView.cs:449-454`: 역 실루엣 시계탑·첨탑이 `baseY - 182dp`까지 올라간다. Docked 194px(1080p)에서 레일이 158px이므로 위로 넘친다.
  - `game/ExteriorView.cs:161`, `game/ExteriorView.cs:591`: 증기 입자가 위로 상승하고 상단 클램프가 없다.
  - 컷신 무대(`CelebrationStage`/`CutsceneOverlay.DrawStage`)는 읽지 않아 `불확실`하다.
- **문제**: fixed-canvas에서는 OS 창 경계라는 "공짜 클립"이 사라진다. Docked 상태에서 하늘 상층·실루엣·증기가 투명 여백에 그대로 드러난다.
- **제안(권장 순)**:
  1. **`Main`의 캔버스 아이템 자체에 클립**: `RenderingServer.CanvasItemSetCustomRect(GetCanvasItem(), true, revealRect)` + `RenderingServer.CanvasItemSetClip(GetCanvasItem(), true)`. 추가 렌더 타깃이 없고, 애니메이션 중 프레임당 호출 1번이며, 노드 구조를 바꾸지 않는다. Node2D 루트에서 자기 그리기 명령까지 클립되는지는 Godot 4.7에서 `불확실`이다. DevShot 캡처로 먼저 확인한다.
  2. 1이 안 되면, `Main`의 2D 그리기를 자식 `Control`(ClipContents) 하나의 `_Draw`로 옮긴다. `DrawFrame`의 `canvas` 인자만 바꾸면 되므로 변경 범위는 작다(`Main.Draw.cs:40`, `45`, `49-50`이 이미 `CanvasItem`을 인자로 받음).
  3. `SubViewport`: 캔버스 크기만큼 렌더 타깃(VRAM)이 하나 더 생긴다. 이번 측정의 비교 핵심이 VRAM이므로 측정을 오염시킨다. 비추천.
  4. `ExteriorView`·`SkyLayerRenderer` 내부 클리핑: 그리기 호출 수십 곳(`SkyLayerRenderer` 300줄 이상, 실루엣, 정류장, 증기, 컷신 무대)을 모두 고쳐야 해서 누락 위험이 크다. 비추천.
- **덧붙임**: #1 제안대로 배경을 캔버스 전체 높이로 그리면 위쪽 하늘은 "삐져나감"이 아니라 정상 콘텐츠가 된다. 이때 클립은 노출 높이를 정하는 유일한 수단이므로 1번 방식이 필수다.

### 3. 동적 클릭 통과 (점검 항목 3)

#### #8 [중간] 경계 진입·이탈 양방향 지연과 히스테리시스 방향
- **위치**: 계획서 2절 "알려진 트레이드오프"
- **근거**: `game/Main.cs:297`(`_Process`에서 매 프레임 폴링), `game/project.godot:17`(`low_processor_mode=true`)
- **문제**:
  - 진입: 최대 1프레임(≈33ms) 동안 첫 클릭이 뒤 창으로 간다(계획서에 기재됨).
  - **이탈(미기재)**: 보이는 영역에서 투명 여백으로 나간 직후 1프레임 동안은 클릭이 투명 창에 먹힌다. 사용자는 브라우저 클릭이 무시된 것으로 느낀다. 계획서의 "이탈 시 1프레임 유지" 히스테리시스는 이 구간을 오히려 늘린다.
  - Docked의 투명 여백은 화면의 약 40%로 넓다. 이 여백 아래쪽 띠(작업 중인 앱의 하단 스크롤바, 상태 표시줄 등)를 클릭하는 일이 잦아서 체감 빈도가 Collapsed(미니 탭 주변)보다 훨씬 높다.
  - `low_processor_mode`에서 백그라운드일 때 `_Process` 주기가 30fps보다 늘어지는지는 `불확실`하다.
- **제안**: 히스테리시스를 쓴다면 "이탈 즉시 투과, 진입은 경계 안쪽 N px 마진"처럼 **클릭을 먹는 쪽을 줄이는 방향**으로 설계한다. 다만 근본 해결은 #9다.

#### #9 [중간] 폴링 대신 창 영역(region) 기반 히트 테스트 대안
- **문제**: 폴링 토글은 지연을 원리적으로 없앨 수 없다.
- **제안**: Godot 내장 `DisplayServer.WindowSetMousePassthrough(polygon)`로 보이는 rect만 입력 영역으로 지정한다. 상태 전환 또는 애니메이션 종료 때만 설정하고, 애니메이션 중에는 큰 쪽 rect로 고정한다.
  - OS가 히트 테스트를 하므로 지연이 0이고 폴링이 필요 없다.
  - Windows 구현이 `SetWindowRgn` 기반이면 영역 밖 그리기도 OS가 잘라 주므로 #7의 클립을 겸할 수 있다. 다만 구현 방식, DWM 비용, 리전 변경 시 섬광 여부는 모두 `불확실`하다. 벤치(Track A)에 `fixed-canvas-rgn` 변형을 하나 더 넣어 측정하기를 권한다.
  - Collapsed로 갈 때는 리전을 해제(빈 배열)해야 기존 `WS_EX_TRANSPARENT` 토글과 충돌하지 않는다.
- `WM_NCHITTEST`→`HTTRANSPARENT`: Win32에서 같은 스레드 창으로만 넘어가므로 **다른 앱으로 클릭을 통과시키지 못한다**. 대안에서 제외한다.

#### #10 [낮음] 팝업 메뉴가 열려 있을 때 `clickThrough=false` 고정은 불필요
- **위치**: 계획서 2절 3항
- **근거**: `game/project.godot:34`(`embed_subwindows=false`), `game/Main.Menus.cs:247-255`
- **문제**: 팝업은 별도 네이티브 창이라 본 창의 투과 상태와 상관없다. 이 조건을 두면 메뉴가 열려 있는 동안 넓은 투명 여백이 클릭을 먹는다. 바깥 클릭으로 메뉴를 닫는 것은 `IsAnyMouseButtonDown` 폴링으로 이미 처리되므로 투과를 유지해도 된다.
- **제안**: 드래그 중 조건만 남긴다.

### 4. 고정 높이·상태 범위 (점검 항목 4)

#### #11 [중간] `fixedCanvasH`를 현재 분기의 `expandedH`로 구할 수 없음
- **근거**: `game/Main.Layout.cs:51-63`
- **문제**: `expandedH`는 현재 상태가 컷신인지(55%), 패널인지(`Px(340)` 하한), 외부 뷰인지(설정 %)에 따라 한 분기만 계산된다. 이 값으로 `max(expandedH, cutsceneH)`를 구하면 상태마다 캔버스 높이가 달라져 리사이즈가 다시 생긴다.
  - 예: 외부 뷰 40%, 패널 하한 340px(720p에서 47%)
- **제안**: 상태와 무관한 별도 함수로 `fixedCanvasH = min(usable.Y, max(55%, 설정%, Px(340)과 패널 하한, minDockedH))`를 계산한다. 설정 변경(40↔60%) 때도 리사이즈를 0회로 하려면 설정 최대값(60%)으로 고정하는 안도 비교한다. 대가는 투명 면적 증가다.

#### #12 [중간] Collapsed/Medium ↔ Docked 전환은 더 큰 창으로 리사이즈됨
- **근거**: `game/Main.Layout.cs:391-430`(휠클릭 4단계 순환 중 2단계가 Collapsed/Medium 경유)
- **문제**: 범위를 Docked↔Expanded로 한정한 것은 합리적이다. 다만 Collapsed(208×64)→Docked 전환의 목적지가 이제 18% 바가 아니라 최대 60% 캔버스다. 이 전환의 섬광 면적과 비용은 오히려 커질 수 있다. 휠 순환 4단계 중 2단계가 여기에 해당하므로 "섬광 0%"를 전체 순환 기준으로 보고하면 오해를 부른다.
- **제안**: 벤치 결과를 **전환 쌍별**(Docked↔Expanded / Compact↔Docked)로 나눠 보고한다. 범위 한정 자체에는 동의한다.

#### #13 [중간] 애니메이션 도중 재진입·레이아웃 변경
- **근거**: `game/Main.cs:273-274`(`ConsumeLayoutChanged` → 같은 상태로 `ApplyState`), `game/Main.cs:277`(`SyncForcedCutscene`이 Docked에서 강제 확장), `game/Main.cs:311-315`(`_devCycle`)
- **문제**: 작업표시줄·DPI 변경, 강제 컷신, 빠른 연속 토글로 160ms 안에 `ApplyState`가 다시 불릴 수 있다. `_animFromH`를 이전 상태의 높이로 잡으면 높이가 튀고, 같은 목표로 다시 불릴 때 애니메이션이 재시작된다.
- **제안**: `_animFromH = _currentVisibleH`(현재 표시값)로 잡고, `target`이 같으면 재시작하지 않는다. `ConsumeLayoutChanged` 경로에서는 `fixedCanvasH`를 다시 계산한다(캔버스가 같으면 `ApplyWindowRect`가 이미 no-op, `game/Main.Window.cs:63-67`).

#### #14 [중간] 다중 모니터/DPI
- **근거**: `game/Main.Layout.cs:35-38`(항상 `GetPrimaryScreen`, `_scale`은 `ApplyState`에서만 갱신), `game/Main.Window.cs:70-78`(가상 화면 원점 보정)
- **문제**: 투과 판정의 `osLocal = MouseGetPosition - WindowGetPosition`은 둘 다 Godot 좌표라 다중 모니터 음수 좌표에서도 차이값은 맞는다. 혼합 DPI(보조 모니터 150%)에서 `DisplayServer.MouseGetPosition`의 DPI 가상화 여부와, 계획서 5절 1항의 "DPI 125%/150% 단위 테스트"를 순수 함수로 검증할 수 있는지는 `불확실`하다. 스케일 처리가 Godot 내부에 있어서 순수 함수 테스트로는 잡히지 않는다.
- **제안**: 단위 테스트는 판정 로직만 맡기고, DPI는 owner-check 항목으로 옮긴다.

#### #15 [중간] 큰 최상위 투명 창이 다른 앱 성능에 주는 영향
- **근거**: `game/Main.cs:317-321`(Collapsed가 아니면 매 프레임 `QueueRedraw`), `game/project.godot:32,35,49`(이미 per-pixel 투명)
- **문제**: Docked Idle에서도 화면 60% 크기의 투명 백버퍼를 30fps로 지우고 합성한다. 계획서는 자기 프로세스의 `dwm` GPU·VRAM만 측정한다. 이 창 아래의 동영상·게임 창은 위에 겹친 투명 창 때문에 독립 플립/MPO를 잃고 합성 경로로 떨어질 수 있다. 실제로 그런지는 `불확실`(측정 필요)하다.
- **제안**: 벤치에 "뒤에 브라우저 동영상 재생" 조건을 하나 넣어 `dwm` 총 GPU를 본다. Docked Idle에서는 투명 여백이 바뀌지 않으므로, `_Draw` 비용과 별개로 프레임 페이싱을 낮추는 방안도 검토한다.

#### #16 [낮음] `--dev-anim=off`일 때의 의미
- **문제**: anim=off의 즉시 전환에서도 #1·#2의 "오프셋/클립 동시 갱신"이 같은 프레임에 반영돼야 한다. 한 프레임이라도 어긋나면 FlickerAnalysis가 이를 섬광으로 잡는데, 이것은 리사이즈 섬광이 아니라 구현 버그다.
- **제안**: `ApplyState` 안에서 `Position`·`Offset`·클립을 함께 갱신한 뒤 `QueueRedraw`한다. 캡처 프레임에서 레일 Y가 상태와 무관하게 같은지를 자동 단언에 추가한다(`RailBaselineY` 하단 고정이 근거).

---

## 계획서 핵심 결정에 대한 동의/반대 한 줄 요약

- OS 창 고정으로 Docked↔Expanded 리사이즈 제거: **동의**
- `Main.Position` + `_controlLayer.Offset` 두 곳 오프셋: **조건부 동의**. 이중 적용은 없지만 `_Input`/`_UnhandledInput`(#3·#4)과 `ApplyState`의 `win.Size`(#5) 보정이 필수다.
- 매 프레임 `offset = osH - currentVisibleH`로 애니메이션: **반대**. 오프셋은 고정하고 클립 높이만 보간해야 레일이 고정된다(#1).
- 클리핑을 2D 월드에만 적용: **반대**. Control UI 클립 또는 페이드가 필요하다(#2). 2D는 `CanvasItemSetClip`을 권장한다(#7).
- 30fps 폴링 `WS_EX_TRANSPARENT` 토글: **조건부 동의(1차 구현용)**. 히스테리시스는 이탈 쪽이 아니라 진입 쪽에 두고, 창 리전 대안(#9)을 함께 측정한다.
- Collapsed/Medium은 dwm-sync 유지: **동의**. 단, 결과는 전환 쌍별로 보고한다(#12).
- `fixedCanvasH = max(expandedH, cutsceneH)`: **조건부 동의**. 상태와 무관한 별도 계산으로 바꾼다(#11).

## 목록 밖에서 읽은 파일

Read로 연 파일(3개):
1. `game/Main.Window.cs`(전체): `ApplyWindowRect`의 같은 크기 no-op 확인
2. `game/Main.Menus.cs`(205-274줄): `PopupMenu` 좌표계 확인
3. `game/Main.cs`(230-339줄): `_Process` 프레임 순서·폴링·재그리기 확인

Grep으로 일부 줄만 확인한 파일(전체를 읽지 않음):
- `game/SkyLayerRenderer.cs`: y<0 그리기
- `game/InteriorView.cs`: `mb.Position` 사용
- `src/DesktopRail.Core/SkyLayout.cs`: `RailBaselineY` 정의
- `game/project.godot`: 투명·서브윈도·저전력 설정
- `game/ui/*.cs`: `GetGlobalRect` 사용처
- `game/CelebrationStage.cs`: 개수 집계만 하고 내용은 확인하지 않음 → `불확실`
