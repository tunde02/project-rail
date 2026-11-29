# Phase B 설계 계획서: 고정 크기 투명 창 + 동적 클릭 통과 + 스르륵 애니메이션 (v2)

> 작성일: 2026-11-29 (v1 초안 → 교차 검토 16건 지적 전수 반영)  
> 검토 보고서: `docs/ai-log/assets/phaseb-fixed-canvas-review/review_report.md`  
> 상위 문서: `docs/RESIZE_BENCH_PLAN.md` (Phase B)

---

## 1. 핵심 구조: "위치 오프셋"과 "노출(클립) 높이"의 분리

교차 검토(#1, #2, #7)를 반영해, **위치 오프셋**과 **노출 클립 높이**를 명확히 분리한다.

### 1-1. OS 창 크기 고정 (`_osWinSize`) — 상태 무관 계산 (#11)
- `Docked` / `Expanded` 상태 동안 OS 창은 화면 하단에 붙은 **고정 높이 `fixedCanvasH`**를 유지한다.
- 현재 분기의 `expandedH`에 의존하지 않고, 상태와 무관한 별도 함수 `ComputeFixedCanvasHeight(...)`로 계산한다:
  $$\text{fixedCanvasH} = \min\big(\text{usable.Y},\ \max(\text{cutscene 55\%},\ \text{설정\%},\ \text{패널 하한 } \text{Px}(340),\ \text{minDockedH})\big)$$
- 사용자가 확장 높이 설정(40~60%)을 바꾸거나 해상도·작업표시줄이 바뀔 때만 `ApplyWindowRect`가 실제 리사이즈를 수행하며, 평소 `Docked ↔ Expanded` 전환에서는 OS 리사이즈가 **0회**다.
- `Collapsed`(208×64)와 `Medium`(480×196)은 자유 드래그 소형 창이므로 기존 `dwm-sync`로 전환한다. *(결과 보고 시 `Docked ↔ Expanded`와 `Compact ↔ Docked`를 구분해 오해를 방지 — #12)*

### 1-2. 논리 뷰(`_winSize`)와 위치 오프셋(`_canvasOffsetY`) (#1, #5)
- `ApplyState`에서 **`logicalRect`**(보이는 목표 뷰 크기)와 **`osRect`**(실제 OS 창 크기)를 명시적으로 분리한다.
- 모든 기존 UI 레이아웃 계산(`_hudRect`, `_expandedRect`, `_mediumRect`, 배지, 컷신 등)은 반드시 `logicalRect.Size`(`_winSize`)만 사용한다(이중 오프셋 원천 차단).
- 위치 오프셋은 **상태 전환 시 1회만** 목표 논리 높이 기준으로 계산한다:
  $$\text{canvasOffsetY} = \text{osWinSize.Y} - \text{logicalRect.Size.Y}$$
  - `Main.Position = new Vector2(0, _canvasOffsetY)`
  - `_controlLayer.Offset = new Vector2(0, _canvasOffsetY)`

### 1-3. 2D 월드 렌더링 및 클리핑 (#1, #7)
- `ExteriorView.Draw`는 상태와 무관하게 **OS 캔버스 전체 높이** `new Rect2(0, -_canvasOffsetY, _osWinSize.X, _osWinSize.Y)`로 그린다. `RailBaselineY`가 하단 기준(`h - 36dp`)이므로 **레일·열차·지면의 화면 위치는 어떤 상태 전환·애니메이션 중에도 1px도 움직이지 않는다.**
- 위쪽 투명 여백(`y < osWinSize.Y - currentVisibleH`)으로 하늘 타일·역 실루엣·증기 입자가 새지 않도록 2D 클리핑을 적용한다:
  - **1순위**: `RenderingServer.CanvasItemSetCustomRect(GetCanvasItem(), true, revealRect)` + `RenderingServer.CanvasItemSetClip(GetCanvasItem(), true)` (노드 구조 변경 없음, 프레임당 호출 1회).
  - **2순위 (폴백)**: Godot 4.7에서 `Node2D` 자기 그리기 클립이 적용되지 않으면, 2D 그리기를 자식 `Control` (`ClipContents = true`, `MouseFilter = Ignore`) 하나의 `_Draw`로 위임한다(`DrawFrame`이 이미 `CanvasItem`을 인자로 받아 변경 범위가 작음).
  - *(`SubViewport`는 추가 VRAM이 생겨 비교 측정을 오염시키므로 사용하지 않는다.)*

### 1-4. Control UI(`CanvasLayer`) 전환 처리 (#2)
- `CanvasLayer`는 부모 `Node2D`의 클립을 상속하지 않으므로, 애니메이션 중 패널형 Control이 투명 여백에 튀어나오는 것을 막아야 한다.
- **단순·무위험 해법**: 16개 `.tscn`의 앵커를 건드리지 않고, 애니메이션 진행(`0 → 1`) 동안:
  - **Docked → Expanded**: 확장 패널·컷신 오버레이 등 확장 전용 Control의 알파(`Modulate.A`)를 스르륵 페이드인(또는 클립 높이가 목표에 근접한 구간에서 페이드인).
  - **Expanded → Docked**: 확장 전용 Control을 즉시 숨기고, 배경 클립만 부드럽게 내려오게 한다.

---

## 2. 입력 좌표계 보정 (#3, #4, #6)

`Main.Position`과 `_controlLayer.Offset`은 `_Input` / `_UnhandledInput`이 받는 뷰포트(OS 창) 좌표를 바꾸지 않는다. 아래 3곳을 명시적으로 보정한다.

1. **`Main.Input.cs` `_Input` (사운드 패널 바깥 클릭, #3)**:
   - `_soundPanel.GetGlobalRect()`는 `CanvasLayer` 기준 좌표이므로 `mb.Position - new Vector2(0, _canvasOffsetY)`와 비교한다.
2. **`Main.Input.cs` `_UnhandledInput` (구역 상세 Pan & Zoom 등, #4)**:
   - 메서드 첫 줄에서 `e = MakeInputLocal(e);`를 1회 호출해 `Main.Position`을 자동 역적용한다.
3. **진단 로그 및 DevShot (#6)**:
   - `Main.cs:303` 진단 로그에 `osLocal`/`local`을 함께 출력.
   - `Main.DevShot.cs:391-403`은 `DisplayServer.WindowGetSize()`를 `_osWinSize`와 비교하도록 수정.

*(확인 완료: `PopupMenu`는 `embed_subwindows=false`로 화면 좌표를 쓰므로 영향 없음. Control 버튼 클릭은 Godot가 `CanvasLayer` Transform을 자동 반영. 툴팁은 `local = osLocal - (0, _canvasOffsetY)`로 일관됨.)*

---

## 3. 동적 클릭 통과 (`WS_EX_TRANSPARENT` 토글) (#8, #9, #10)

- `UpdateHoverAndClickThrough` (매 프레임):
  - `Vector2 osLocal = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();`
  - `Rect2 visibleRect = new(0, _osWinSize.Y - _currentVisibleH, _osWinSize.X, _currentVisibleH);`
  - **판정 규칙 (Core 순수 함수로 분리)**:
    - `Collapsed`: `!overHudRect && !_miniTabPressed`
    - `Docked` / `Expanded` (`fixed-canvas`): 드래그 중(`_interior.IsDragging || _soundPanel?.IsDragging`)이면 `false`, 그 외에는 **`!visibleRect.HasPoint(osLocal)`**. *(팝업 메뉴 열림 조건은 불필요하므로 제외 — #10)*
  - **방향성 원칙 (#8)**: 뒤 창 클릭이 먹히는 현상(이탈 지연)이 가장 거슬리므로 **이탈 시 지연 없이 즉시 투과**한다.
  - **후속 대안 유보 (#9)**: 1차 구현은 폴링 방식으로 완성해 3종 측정을 마친 뒤, 실사용에서 33ms 진입 지연이 체감되면 `WindowSetMousePassthrough(polygon)` 기반 변형을 추가 비교한다.

---

## 4. 스르륵 높이 전환 애니메이션 (#13, #16)

- **상태 변수**: `_currentVisibleH`, `_targetVisibleH`, `_animFromH`, `_animElapsed`, `_animDuration = 0.16f` (Ease-Out Cubic).
- **재진입 안전성 (#13)**:
  - 전환 도중 `ApplyState`가 다시 불리면 `_animFromH = _currentVisibleH`(현재 표시 높이)에서 이어서 보간한다.
  - `_targetVisibleH`가 기존과 같으면 애니메이션을 재시작하지 않는다.
- **측정 분리 (`--dev-anim=off|on`, #16)**:
  - 기본값 `on`. `bench_resize.ps1` Track A(`flicker`)에서는 `--dev-anim=off`를 전달한다.
  - `--dev-anim=off`일 때는 `ApplyState` 안에서 `Position` · `Offset` · 클립 사각형을 **같은 프레임에 동시 갱신**한 뒤 `QueueRedraw()`한다.

---

## 5. 검증 및 3종 비교 계획 (#14, #15)

1. **단위 테스트 (`tests/DesktopRail.Core.Tests/`)**:
   - 동적 클릭 통과 판정 순수 함수(투명 여백, 경계 1px, 드래그 유지, 다중 모니터 음수 좌표).
   - 높이 보간 함수(`anim=off` 즉시 스냅, `anim=on` 단조 보간, 도중 재진입 시 연속성).
2. **수동 체감 확인 (`owner-check`)**:
   - 일반 바 위쪽 투명 여백 뒤 앱 클릭·드래그 정상 동작, 경계선 클릭 반응성.
   - 사운드 패널 내부/외부 클릭, 구역 상세 Pan & Zoom, 우클릭 메뉴 위치, 스르륵 애니메이션 중 레일 고정 여부.
   - DPI 125%/150% 환경 확인(#14).
3. **3종 정량 비교 (`tools/bench_resize.ps1 -Modes default,dwm-sync,fixed-canvas`)**:
   - 핵심 확인: `fixed-canvas`의 `Docked ↔ Expanded` 섬광 `0%` 달성 여부와, 일반 바 Idle 시 `dwm GPU 3D`·`Dedicated VRAM` 상승 폭 확인.
   - *(보조 확인 #15: 최종 채택 전 "뒤에 브라우저 영상 재생" 상태에서 `dwm` 부하 체감 확인.)*

---

## 6. 교차 검토 지적 반영표 (`review_report.md` 기준)

| # | 심각도 | 지적 요지 | 처리 | 이유·반영 위치 |
|---|---|---|---|---|
| 1 | 높음 | 매 프레임 offset 변경 시 레일·열차가 위아래로 미끄러짐 | **반영** | 위치 오프셋(`osH - logicalH`)과 노출 클립 높이(`currentVisibleH`) 분리, 배경은 OS 전체 높이로 그림(1-2절, 1-3절) |
| 2 | 높음 | `CanvasLayer`는 `Main` 클립 대상 아님 | **반영** | 확장 전용 Control 페이드인 / 축소 시 즉시 숨김으로 16개 `.tscn` 앵커 영향 없이 해결(1-4절) |
| 3 | 높음 | 사운드 패널 바깥 클릭 좌표 불일치 | **반영** | `Main.Input.cs` `_Input`에서 `_canvasOffsetY` 보정(2절 1항) |
| 4 | 높음 | 구역 상세 Pan & Zoom 좌표 어긋남 | **반영** | `_UnhandledInput` 첫 줄에 `MakeInputLocal(e)` 추가(2절 2항) |
| 5 | 중간 | `ApplyState`가 `win.Size`를 레이아웃에 직접 사용해 이중 오프셋 위험 | **반영** | `logicalRect`와 `osRect` 명시적 분리(1-2절) |
| 6 | 낮음 | 진단 로그·DevShot의 `_winSize` 기준 불일치 | **반영** | 진단 로그 `osLocal`/`local` 병기, DevShot `_osWinSize` 비교(2절 3항) |
| 7 | 높음 | `y < 0` 그리기 요소 실제 존재 | **반영** | `CanvasItemSetCustomRect`+`CanvasItemSetClip` 1순위, 자식 `Control` 클립 래퍼 2순위(1-3절) |
| 8 | 중간 | 이탈 지연(클릭 먹힘) 및 히스테리시스 방향 오류 | **반영** | 이탈 즉시 투과 원칙으로 변경(3절) |
| 9 | 중간 | `WindowSetMousePassthrough(polygon)` 대안 검토 | **유보** | 1차 구현은 폴링으로 단순화해 3종 측정 후, 진입 33ms 지연 체감 시 후속 변형으로 비교(3절) |
| 10 | 낮음 | 팝업 메뉴 열림 시 `clickThrough=false` 불필요 | **반영** | 드래그 중 조건만 유지(3절) |
| 11 | 중간 | `fixedCanvasH`를 분기별 `expandedH`로 구하면 리사이즈 재발 | **반영** | 상태 무관 `ComputeFixedCanvasHeight` 별도 함수로 계산(1-1절) |
| 12 | 중간 | `Collapsed`/`Medium ↔ Docked` 전환 리사이즈 커짐 | **반영** | 결과 보고 시 `Docked ↔ Expanded`와 `Compact ↔ Docked` 구분 명시(1-1절) |
| 13 | 중간 | 애니메이션 도중 재진입 시 높이 튐·재시작 | **반영** | `_animFromH = _currentVisibleH`, 동일 목표 시 재시작 금지(4절) |
| 14 | 중간 | DPI 테스트는 순수 함수 단위 테스트로 검증 불가 | **반영** | DPI 확인을 `owner-check`로 이동(5절) |
| 15 | 중간 | 큰 투명 창이 뒤 동영상/앱 MPO에 주는 영향 | **반영** | 최종 채택 전 뒤 영상 재생 보조 확인 항목 추가(5절) |
| 16 | 낮음 | `anim=off` 시 오프셋·클립 같은 프레임 갱신 필수 | **반영** | `ApplyState` 내 동시 갱신 후 `QueueRedraw`(4절) |
