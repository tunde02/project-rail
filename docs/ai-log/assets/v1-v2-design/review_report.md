# 교차 검토 보고서: V1·V2 기술 설계 (`docs/V1_V2_TECH.md`)

- 검토자: Claude (claude-opus-5-5), 2026-11-28
- 대상: `docs/V1_V2_TECH.md` (작업 트리 미추적 파일, 브랜치 `main`, HEAD `c12e1a8`)
- 수행 제한 준수: 소스·테스트·설계 문서는 고치지 않았고 이 파일만 썼다. 게임 실행·빌드·테스트는 돌리지 않았다(정적 대조만).

---

## 1. 검토 범위와 대조한 파일

| 분류 | 파일 | 확인한 내용 |
|---|---|---|
| 설계 | `docs/V1_V2_TECH.md` 전체 | 1~7절 |
| 기준 문서 | `AGENTS.md`, `docs/PLAYTEST_1127_STUDY.md` 5.1·5.2·7·8절, `docs/VIEW_RENDER_STUDY.md` 4.4·17·18·19절, `docs/PHASE3D_TECH.md` 정산 배지·6.4절·스모크(5절) | 계약 문구 |
| Core | `MiniTabPlacement.cs`, `Snapshots.cs`(`UiSettingsSnapshot`, `SanitizeUi`), `ArrivalSequence.cs`(`CreateProfile`), `SkyLayout.cs`(`RailBaselineY`), `TrainSimulation.cs`(`OrderedCars`) | 시그니처·수식 |
| 게임 | `Main.cs`, `Main.Layout.cs`, `Main.MiniTab.cs`, `Main.Input.cs`, `Main.Draw.cs`, `Main.Menus.cs`, `Main.Persistence.cs`, `Main.Perf.cs`, `Main.DevShot.cs`, `ExteriorView.cs`, `DialogueBubble.cs`, `UiStyle.cs`, `MetricFormatter.cs` | 상태 분기·히트박스·좌표 |
| 테스트 | `MiniTabPlacementTests.cs`, `UiSettingsSnapshotTests.cs`, `GodotSmokeTests.cs` | 기존 단언 |

**요청서에 적힌 경로 중 없는 파일 2개**
- `game/Main.ControlUi.cs` 없음. `UpdateControlUiLayout`·`OfflineReportBadge`·`SoundPanel` 배치는 `game/Main.Persistence.cs:232-345`에 있다.
- `game/Smoke/WindowSmokeScenario.cs` 없음. `WindowSmokeScenario`는 `game/Main.DevShot.cs:244`의 중첩 클래스다.

설계 문서 5절 표도 같은 두 경로를 쓰므로 지적 1·8에 포함했다.

---

## 2. 지적 목록

요약: **높음 5 · 중간 10 · 낮음 7 (총 22건)**

### 2.1 높음

#### #1 [높음] V2만 넣어도 `-Tier godot` 스모크가 깨진다 — 설계는 "(선택)"으로 둠
- 위치: `game/Main.DevShot.cs:295-299`, 설계 `docs/V1_V2_TECH.md:231`, `:245`
- 근거: `WindowSmokeScenario` 3단계가 `if (_collapsedSize.X <= 0 || _collapsedSize.X != _collapsedSize.Y)` → `"expected square Collapsed tab"`으로 실패 처리한다. V2는 최소화 창을 `208×64dp`로 바꾼다.
- 문제: 설계 6절 4번 완료 기준 "`-Tier godot` 4/4 PASS"를 V2 단계에서 바로 못 지킨다. 5절 표의 파일 경로(`game/Smoke/WindowSmokeScenario.cs`)도 틀려 구현자가 수정 대상을 못 찾을 수 있다.
- 제안: 5절 표의 경로를 `game/Main.DevShot.cs`(`WindowSmokeScenario`)로 고치고 "(선택)"을 "필수"로 바꾼다. 단언은 "정사각형"이 아니라 `_collapsedSize == (Px(208), Px(64))`로 바꾼다. V1 단계에 `Medium` 단계를 추가한다(`Px(320)×Px(136)`, 클릭 투과 false, `_hudRect`·`_stayBtnRect`·`_handleRect`·`_exteriorReturnBtnRect`·`_dialogueBadgeRect`가 모두 크기 0인지 단언, Medium→Docked 복귀 크기가 처음 Docked와 같은지).

#### #2 [높음] `Medium`의 `_view`와 HUD 히트박스가 정의되지 않아 유령 클릭·유령 버튼이 생긴다
- 위치: `game/Main.Layout.cs:83-104`, `:147-150`, `game/Main.Input.cs:95-107`, `:235-272`, `game/Main.Draw.cs:48-60`
- 근거:
  - `ApplyState`는 `Collapsed`가 아니면 모두 `else` 분기로 간다. `_view == NormalBar`면 `showCompactHud = true`가 되어 `_hudRect = 476×114dp`를 `Y = max(4, 136-114-8)` 자리에 놓고 `_handleRect`·`_stayBtnRect`·`_exteriorBtnRect`를 만든다.
  - `_view == ExteriorView`이면(확장 외부 뷰 → 휠클릭 최소화 → 휠클릭 중간 뷰 경로에서 `_view`가 유지됨) `_exteriorReturnBtnRect`가 `(_winSize.X - 88dp, 10dp)`에 생기고, `Main.Input.cs:95-107`에서 우클릭이 미니 메뉴 대신 `_viewMenu`를 열며, `Main.Draw.cs:48-60`의 "순수 외부 뷰" 조기 반환 분기가 `Medium` 그리기보다 먼저 탈 수 있다.
- 문제: 설계 3.1·3.4는 "`ApplyState` `Medium` 분기"만 적고, 그 분기에서 어떤 히트박스를 비우는지, `_view`를 무엇으로 두는지 정하지 않았다. 그대로 두면 중간 뷰 왼쪽 아래 클릭이 보이지 않는 `[머무르기]`(`Sim.ToggleStay()`)나 손잡이(`SwitchToLastPanelView()`)를 누른다. 5절 표의 "짧은 좌클릭 = 일반 뷰"도 이 분기들보다 뒤에 있으면 실행되지 않는다.
- 제안:
  1. `ApplyState`에 `Collapsed`와 같은 수준의 `Medium` 전용 분기를 두고 `_hudRect = _handleRect = _stayBtnRect = _exteriorBtnRect = _exteriorReturnBtnRect = _devBtnRect = new Rect2()`로 비운다. 드래그·호버 판정용 영역은 `_hudRect`를 재사용하지 말고 `_mediumRect`(창 전체)를 따로 둔다(`_cutscene.UpdateLayout`이 `_hudRect`를 참조하므로).
  2. `_UnhandledInput`에서 `Collapsed`처럼 `Medium`도 맨 앞에서 `HandleCompactInput(e)`로 보내고 `return`한다. 그러면 사운드 패널·`[DEV]`·말풍선·외부 뷰·패널·배지·HUD 분기를 모두 건너뛴다.
  3. `DrawFrame`도 `Collapsed`와 같이 맨 앞에서 `Medium`을 분기해 `DrawMediumView` 후 `return`한다.
  4. `_view`는 그대로 두되(확대 복원용), `Medium`에서는 `_view`를 읽는 분기가 실행되지 않음을 위 1~3으로 보장한다. 이 불변식을 스모크(#1)에서 단언한다.

#### #3 [높음] 열려 있던 스토리 말풍선이 중간 뷰에서 보이지 않는 채로 클릭을 먹는다
- 위치: `game/Main.cs:298-299`, `game/DialogueBubble.cs:48-80`, `:87-90`, `game/Main.Input.cs:86-92`
- 근거: `canShowBubble = _state != DockState.Collapsed && !_cutscene.IsActive`이므로 `Medium`에서도 `true`다. 이때 `DialogueBubble.Update`는 `_current`를 유지하고 `HitRect`를 지우지 않는다(`Hide()`는 `canDisplay == false`일 때만). `HitRect`는 `Draw`에서만 갱신된다. 설계 3.3은 중간 뷰에서 긴 대사 상자를 그리지 않는다고 했으므로 `_bubble.Draw`가 불리지 않고, 일반 뷰에서 마지막으로 그린 `HitRect`(1920px 창 좌표)가 남는다. `Main.Input.cs:86-92`의 1B 분기가 그 영역 클릭을 `_bubble.HandleClick`으로 처리한다.
- 문제: 일반 뷰에서 대화를 반쯤 읽다 휠클릭으로 확대→최소화→중간 뷰로 오면, 중간 뷰의 해당 좌표(320×136 안에 들어오는 경우) 클릭이 보이지 않는 대사를 넘기고 마지막 줄이면 `AcknowledgeBubble`까지 해 사연 단계를 확인 처리한다(PHASE3E S1 "읽어야 다음 단계" 규칙 훼손).
- 제안: `canShowBubble`을 `_state is not (DockState.Collapsed or DockState.Medium) && !_cutscene.IsActive`로 바꾼다(`Main.cs:298`, `Main.Layout.cs:340` `OpenStoryDialogue`의 `canDisplay`도 같게). #2-2처럼 `Medium` 입력을 맨 앞에서 끊으면 이중 방어가 된다. 5절 표에 `DialogueBubble`/`Main.cs:298`을 추가한다.

#### #4 [높음] 확대 단계 복원 시 `_hideHudInExterior`는 항상 `false`라 외부 뷰가 HUD를 켠 채 열린다
- 위치: 설계 `docs/V1_V2_TECH.md:172`, `game/Main.Layout.cs:355-361`
- 근거: 설계는 `Normal → Expanded`에서 `SwitchToExteriorView(expanded: true, hideHud: _hideHudInExterior)`를 부른다. 그런데 `Normal` 단계에 오려면 `SwitchToNormalBar()`를 거치고, 이 함수가 `_hideHudInExterior = false`로 지운다(`Main.Layout.cs:359`). 다른 모든 외부 뷰 진입 경로는 `hideHud: true`다(`Main.Input.cs:168`, `:247`, `Main.Menus.cs:281`, `:453`, `:505`).
- 문제: 휠클릭 순환으로 들어간 외부 주행 뷰만 컴팩트 HUD가 켜진 "외부 뷰 + HUD" 상태가 되어, 오너가 쓰던 순수 풍경 뷰가 복원되지 않는다.
- 제안: `_lastExpandedWasExterior`와 함께 `_lastExteriorHideHud`를 따로 저장한다. 갱신 지점은 `SwitchToExteriorView(expanded: true, …)`와 `SwitchToPanelView`(그리고 외부 뷰에서 `ToggleHud` 메뉴)로 한정하고, `OpenCutscene`의 `ApplyState(Expanded)`에서는 갱신하지 않는다고 명시한다(컷신이 "확대 뷰"로 기억되면 다음 순환에서 `_view == NormalBar`인 빈 확대 창이 된다).

#### #5 [높음] 휠클릭 계약 변경이 기준 문서(`VIEW_RENDER_STUDY` 18절)에 반영되지 않았고, 순환 중 상태별 결과표가 없다
- 위치: `docs/VIEW_RENDER_STUDY.md:636-656`(18절 "새 동작"), `game/Main.MiniTab.cs:11`, `game/Main.cs:19`, `game/Main.Menus.cs:98`, 설계 5절 표
- 근거: 18절은 "최소화 뷰를 뺀 모든 상태에서 창이 받은 휠클릭은 곧바로 최소화 뷰로", 메뉴 라벨은 `"최소화 (휠클릭)"`이다. 설계는 이를 4단계 순환으로 바꾸지만 5절·6절 어디에도 `VIEW_RENDER_STUDY` 18절 개정, 머리말 주석(`Main.cs:19`, `Main.MiniTab.cs:11-14`) 갱신, 메뉴 라벨 변경이 없다.
- 문제: AGENTS 규칙상 기준 문서가 계약이다. 계약이 그대로면 이후 작업자가 "휠클릭=최소화"를 기준으로 회귀를 판정한다. 또 컷신·강제 컷신·사운드 패널·팝업 열림 중 휠클릭 결과가 3.5절 서술로 흩어져 있어 교착 여부를 한눈에 검증할 수 없다.
- 제안: 설계에 "현재 상태 × 조건 → 결과" 표를 추가하고 18절을 개정 대상으로 넣는다. 정적 추적 결과 아래와 같으며 교착(빠져나올 수 없는 상태)은 없었다. 단 강제 컷신 대기 중에는 `Normal`이 사실상 건너뛰어진다.

| 시작 상태 | 조건 | 휠클릭 결과 | 비고 |
|---|---|---|---|
| Docked | 평상 | 마지막 확대 뷰 | #4 HUD 플래그 |
| Expanded | 알림 컷신 재생 중(`_preCutsceneState`=Docked) | Collapsed, 컷신 `CloseWithoutComplete`, `_preCutsceneState=null` | 기존과 동일 |
| Expanded | 강제 컷신 재생 중 | Collapsed → (Medium) → Normal 진입 프레임에 `SyncForcedCutscene`(`Main.cs:286` 매 프레임)이 다시 Expanded로 연다 | 실질 3단계 순환. 열린 판단 3 참고 |
| Collapsed | 드래그 중(`_miniTabPressed`) | 설계 3.5의 (1) "드래그 중 아닐 때"와 (4) "드래그 종료 후 순환"이 서로 다름 | #9 |
| Medium | 강제 컷신 대기 | Normal + 즉시 강제 컷신 Expanded | 말풍선 알림 클릭과 같은 결과 |
| 아무 상태 | 팝업 메뉴 열림 | `UpdateActivePopupDismiss`가 버튼 눌림으로 메뉴를 닫고, 같은 프레임 휠클릭도 순환 | 문제 없음(낮음, 메뉴 항목이 이전 상태 기준이었다는 점만) |
| 아무 상태 | 사운드 패널 열림 | `CollapseToMiniTab`/`SwitchToMediumView`가 `CloseImmediate` | Docked→Expanded 단계는 패널을 닫지 않음(패널은 `compact = _state == Docked`로 재배치돼 유지) |

### 2.2 중간

#### #6 [중간] 컷신을 말풍선 알림으로 열면 끝난 뒤 중간 뷰가 아니라 일반 뷰로 돌아간다
- 위치: 설계 `docs/V1_V2_TECH.md:144-146`, `game/Main.cs:353-363`, `:377-383`
- 근거: 설계는 말풍선 클릭 시 `SwitchToNormalBar()` 후 컷신을 연다. `OpenCutscene`은 `_preCutsceneState`가 비어 있을 때 현재 상태(이미 `Docked`)를 저장하고, `FinishCutsceneSession`은 그 상태로 복귀한다.
- 문제: 중간 뷰에서 알림을 보고 장면을 본 사용자는 일반 뷰(화면 폭 18% 바)에 남는다. 중간 뷰로 돌아가려면 휠클릭 3번(일반→확대→최소화→중간)이 필요하다. 작업 중 작은 창을 띄워 두려는 중간 뷰 목적과 어긋난다.
- 제안: 컷신(강제·알림)은 `SwitchToNormalBar()` 없이 바로 `OpenCutscene`을 불러 `_preCutsceneState = (Medium, …)`가 저장되게 한다(컷신은 어차피 55% `Expanded`로 연다). 스토리 대화(말풍선은 일반 뷰에서만 그려짐)만 일반 뷰로 펼치고, 마지막 줄을 닫을 때 중간 뷰로 돌아갈지는 열린 판단으로 추가한다. 이때 `FinishCutsceneSession`의 `ApplyState(prev.State)`가 `Medium`을 받으면 `MediumViewX/Y`로 위치를 해석하는지 확인 항목에 넣는다.

#### #7 [중간] 기존 64×64 저장 좌표가 208폭으로 커지면 다른 모니터로 튈 수 있다
- 위치: `src/DesktopRail.Core/MiniTabPlacement.cs:37-58`, 설계 2.1절
- 근거: `Resolve`는 저장 좌표를 창 왼쪽 위로 보고 "가장 많이 겹치는 모니터" 안으로 민다. 예: 왼쪽 모니터 사용 영역 `Right = 0`, 저장 위치 `x = -64`(왼쪽 모니터 오른쪽 끝에 붙인 미니 탭). 폭 208이면 사각형이 `[-64, 144)`가 되어 오른쪽 모니터와 144×64, 왼쪽과 64×64 겹친다 → 오른쪽(기본) 모니터 `x = 0`으로 옮겨진다.
- 문제: 설계 2.3절은 "화면 밖 좌표는 `Resolve`가 안전하게 끌어온다"로 끝냈지만, 화면 안이던 위치가 다른 모니터로 바뀌는 경우는 다루지 않았다. 오른쪽 끝에 붙여 둔 단일 모니터 사용자도 탭이 왼쪽으로 144dp 밀린다(이건 허용 가능).
- 제안: (a) 저장 좌표를 "오른쪽 아래 기준"(앵커)으로 해석하는 이관을 한 번 하거나, (b) 크기가 바뀐 첫 해석에서는 원래 64×64 사각형으로 모니터를 고른 뒤 그 모니터 안으로 `ClampInside`한다(모니터 선택과 클램프 크기를 분리). `MiniTabPlacementTests`에 위 경계 사례를 추가한다.

#### #8 [중간] 정사각형 오버로드 유지가 기존 잘못된 호출을 컴파일되게 남긴다
- 위치: `game/Main.MiniTab.cs:25`, `:103`, `game/Main.Layout.cs:37`, `:60`, 설계 2.1절 `:48-51`
- 근거: 드래그 중 위치 해석이 `ResolveMiniTabRect(_winSize.X, …)`로 폭 하나만 넘긴다. 정사각형 오버로드를 남기면 V2(208×64) 이후에도 그대로 컴파일되어 `208×208`로 클램프된다 → 아래쪽 144px 구간으로 끌어 내릴 수 없다.
- 문제: 설계 3.4가 `Resolve(..., _winSize.X, _winSize.Y, ...)`를 말하지만 "호환용 정사각형 오버로드 유지"가 이 실수를 숨긴다.
- 제안: Core의 정사각형 오버로드는 테스트 호환용으로만 두더라도, 게임 계층 `ResolveMiniTabRect(int size, …)`는 `(Vector2I size, …)`로 바꿔 옛 시그니처를 없앤다. 또는 Core 정사각형 오버로드를 지우고 기존 테스트 6개를 `(64, 64)`로 옮긴다(테스트 수정 비용이 작다).

#### #9 [중간] 드래그 중 휠클릭 규칙이 설계 안에서 서로 다르고, 위치 저장이 누락된다
- 위치: 설계 `docs/V1_V2_TECH.md:165`, `:176`, `game/Main.MiniTab.cs:113-122`
- 근거: 3.5절 1번은 "드래그 중이 아닐 때" 공통 처리, 4번은 "`_miniTabPressed`면 드래그 종료(`_miniTabPressed = _miniTabDragging = false`) 후 순환". 4번은 `FinishMiniTabPress`를 거치지 않아 `UiSettings` 저장도 건너뛴다.
- 문제: 드래그로 옮기던 위치가 버려지고(다음 진입 시 이전 위치), 구현자마다 다르게 해석한다.
- 제안: 하나로 정한다. 권장: 드래그 중(`_miniTabDragging`) 휠클릭은 무시한다. 단순 누름(`_miniTabPressed && !_miniTabDragging`)이면 누름을 취소(클릭으로 처리하지 않음)하고 순환한다. 둘 다 아니면 순환. 드래그를 끝내야 한다면 `FinishMiniTabPress(click: false)`를 불러 위치를 저장한다.

#### #10 [중간] V2 하단 자원 줄은 136dp에 들어가지 않을 가능성이 크고, 포맷 함수·색 상수가 없다
- 위치: 설계 `docs/V1_V2_TECH.md:189`, `:205-209`, `game/UiStyle.cs:16-40`, `game/MetricFormatter.cs`, `game/Main.Draw.cs:449`
- 근거:
  - 설계가 쓰는 `FormatCompact`, `UiStyle.CoinGold`는 코드에 없다(`MetricFormatter.FormatCompactChange(MetricDelta)`는 있으나 다른 용도). 기존 표기는 `"{Coins:0}G  |  톱니 {Gears:0}  |  연료 {Tank%:0}%"`(`Main.Draw.cs:449`)이다.
  - 미니 탭 글자 크기는 `UiStyle.FontPx(8.5f, _scale, 7)` = 100% 11px, 125% 13px, 150% 16px. 영역은 136dp = 136/170/204px로 비례하므로 DPI별 차이보다 **내용 길이**가 문제다.
  - 추정(실측 아님, 숫자 0.55em·한글 1em·공백 0.3em 가정): `"12,345G  1,234톱니  연료 100%"`는 100%에서 약 150px로 136px를 넘는다. `FontPx` 최소값(9px) 때문에 정수 반올림이 다른 125%에서도 비슷하다.
- 문제: 4.1 도식·하단 행 서술은 `⚙`·`⛽`를 쓰고, 같은 절 참고 문단은 이를 피하라고 한다(문서 내부 모순). 넘칠 때의 규칙(줄임·생략)이 없다.
- 제안: (1) 기호 대신 기존 표기 `G`·`톱니`·`연료`로 확정한다. (2) 4자리 이상은 `1.2천`/`1.2만` 같은 짧은 표기를 `UiStyle`(또는 `MetricFormatter`)에 새로 만들고 테스트한다. (3) 연료는 상단 진행 막대 옆으로 옮기거나 `연료` 라벨을 빼고 색으로 구분해 하단은 금화·톱니 두 항목으로 줄인다. (4) `DrawString`에 `maxWidth`를 주고 넘치면 오른쪽 항목부터 생략한다. (5) 실기 확인에 "자원 최대치(개발 메뉴 +5,000G/+500톱니 여러 번)에서 잘림 없음"을 넣는다.

#### #11 [중간] 기존 미니 탭 그리기가 `_hudRect` 전체 폭 기준이라 왼쪽 60dp 분할이 저절로 되지 않는다
- 위치: `game/Main.Draw.cs:115`, `:117-119`, `:121-129`, `:135`
- 근거: 긴급 알림 분기의 스펙트럼 폭 `_hudRect.Size.X - pad*2`, `"새 대화"` 라벨의 가운데 정렬 폭 `_hudRect.Size.X - Px(4)`, 일반 분기 스펙트럼 폭 `_hudRect.Size.X - basePad*2`가 모두 창 전체 폭을 쓴다. 긴급 분기는 `:129`에서 `return`한다.
- 문제: 설계 4.1은 "기존 4구역 컴팩트 스펙트럼(기존과 동일)"이라고만 적어, 그대로 두면 스펙트럼과 `"새 대화"`가 208dp 전체로 퍼져 오른쪽 정보와 겹친다. 긴급 분기의 조기 `return` 때문에 오른쪽 정보가 대화 대기 중에는 그려지지 않는다(대화 대기 중에 진행·자원이 사라짐).
- 제안: `DrawCollapsedMiniTab`을 `leftRect(0~60dp)`·`rightRect(66~202dp)` 두 사각형을 받는 구조로 바꾸고, 모든 폭 계산을 `leftRect` 기준으로 한다. 긴급/일반 분기 뒤 공통으로 `DrawCollapsedInfo(rightRect)`를 부르게 조기 `return`을 없앤다. 배지 중심(`_hudRect.End.X - Px(10)`)은 창 오른쪽 위 그대로 둔다.

#### #12 [중간] 중간 뷰 말풍선 알림이 굴뚝·증기를 정확히 가린다
- 위치: 설계 `docs/V1_V2_TECH.md:137`, `game/ExteriorView.cs:242`
- 근거: 말풍선 중심 X = `TrainBounds.End.X - Px(18)`, 굴뚝 스폰 X = `TrainBounds.End.X - 18f * scale`. 같은 값이다. 높이는 `RailBaselineY(136dp) = 100dp`, `TrainBounds.Y ≈ 100 - 8.4 - 34 - 16 = 41.6dp`, 말풍선 하단 `≈ 45.6dp`, 상단 `≈ 11.6dp`(52×28 + 꼬리 6)라 굴뚝 바로 위 증기 기둥 경로와 겹친다.
- 문제: 중간 뷰의 주 볼거리인 기관차 증기가 알림이 떠 있는 동안 가려진다. 3.1절(`~44×32dp`)과 3.3절(`~52×28dp`)의 말풍선 크기도 서로 다르다.
- 제안: "기차 옆"이라는 원문대로 기관차 앞쪽 28% 여백(앞머리 `0.72w`~창 오른쪽, 약 90dp)에 두고 꼬리를 왼쪽 아래(헤드라이트/운전석)로 향하게 한다. 예: 왼쪽 X = `TrainBounds.End.X + Px(6)`, 오른쪽 끝 클램프 `_winSize.X - Px(6)`. 크기는 한 값으로 정한다. 맥동 배지(반지름 9dp)가 위 황동 테두리(2dp)와 겹치지 않는지 확인 항목에 넣는다.

#### #13 [중간] 중간 뷰에서 사운드 패널·`_controlLayer` 처리가 빠졌다
- 위치: `game/Main.Persistence.cs:263-271`, `:303-345`, 설계 3.4절(`:159-160`)
- 근거: `ToggleSoundPanel`은 `Collapsed`만 막는다. `UpdateControlUiLayout`의 `canShowLayer = !_cutscene.IsActive && _state != DockState.Collapsed`라 `Medium`에서 레이어가 보이고, 사운드 패널 배치는 `compact = _state == DockState.Docked`라 `Medium`은 세로 3줄(확장 뷰용) 배치가 된다. 136dp 높이에 들어가지 않는다.
- 문제: 설계는 `Main.ControlUi.cs`(없는 파일)에서 배지만 숨긴다고 적었다. #2를 지키지 않아 `_viewMenu`가 열리면 "소리 설정…"으로 패널이 잘린 채 열린다.
- 제안: 위치를 `Main.Persistence.cs:303`으로 고치고, `canShowLayer`를 `_state is not (Collapsed or Medium)`로 바꿔 배지·사운드 패널을 한 번에 처리한다. `ToggleSoundPanel` 가드도 같게. 배지를 숨기는 대신 최소화 뷰처럼 정적 알림 점(밤사이 정산 포함 건수)을 중간 뷰 오른쪽 위에 두어 정산 대기를 알 수 있게 한다(`Main.Draw.cs:137-148`의 `passiveCount` 재사용).

#### #14 [중간] `_lastExpandedWasExterior` 대신 쓸 수 있는 상태·갱신 지점이 정의되지 않았다
- 위치: 설계 `docs/V1_V2_TECH.md:172`, `game/Main.Layout.cs:363-395`
- 근거: 패널 쪽은 이미 `_lastPanelView`가 있다. 외부 뷰 여부만 새로 필요하다. 설계는 초기값(`InteriorView`)만 적고 언제 바꾸는지 적지 않았다.
- 문제: #4와 같은 부작용(컷신으로 들어간 Expanded가 기억됨) 위험. 또 이 값은 재실행 후 유지되지 않는데, 저장 여부도 정해지지 않았다.
- 제안: `ExpandedTarget { Panel, Exterior }` + `_lastExteriorHideHud`를 두고 `SwitchToExteriorView(expanded:true)`·`SwitchToPanelView`에서만 갱신한다고 명시한다. 저장은 하지 않는다(세션 한정)고 적는다.

#### #15 [중간] 다중 모니터 DPI: 중간 뷰는 기본 모니터 배율로 그려져 다른 배율 모니터에서 흐려진다 — 표시되지 않은 계약
- 위치: `game/Main.Layout.cs:30-33`, `docs/VIEW_RENDER_STUDY.md:200-203`(4.4절)
- 근거: `_scale = ScreenGetDpi(GetPrimaryScreen()) / 96f`. 4.4절은 "Godot DPI 인식이 시스템 수준이라 다른 배율 모니터에서는 Windows가 창을 늘려 흐려진다. 기본 모니터 고정이면 당장 문제는 아니지만, 모니터 선택 기능을 넣을 때 같이 다뤄야 한다"고 적었다.
- 문제: 최소화 뷰(게이지)는 흐림이 덜 보였지만, 중간 뷰는 도트 아트 풍경·열차를 그리는 첫 "다른 모니터로 옮길 수 있는 장면 창"이다. 설계의 "125% 기준 400×170px"도 기본 모니터 기준이라는 전제가 빠져 있다.
- 제안: 설계에 4.4절 제약을 명시하고(보조 모니터 배율이 다르면 흐림 허용, 실기 확인 항목에 보조 모니터 125%/100% 혼합 1건), 장기 과제로 HANDOFF에 남긴다. 단기 대안: 중간 뷰를 다른 배율 모니터에 놓았을 때 그 모니터 DPI로 `_scale`을 다시 계산하는 것은 Godot 시스템 DPI 인식에서는 효과가 없으므로 넣지 않는다(불확실 — 실측 필요).

### 2.3 낮음

#### #16 [낮음] `UiSettingsSnapshot` 정화(`SanitizeUi`)에 새 좌표 쌍 처리가 빠졌고, 테스트 파일이 다르다
- 위치: `src/DesktopRail.Core/Snapshots.cs:228-234`, `:371`, `tests/DesktopRail.Core.Tests/UiSettingsSnapshotTests.cs:60-72`, 설계 `:98`, `:234`
- 근거: 기존 `SanitizeUi`는 `CollapsedTabX/Y` 중 한쪽만 있으면 둘 다 `null`로 만든다(설정 파일·통합 세이브 양쪽 `:211`, `:220`, `:371`에서 호출). 설계는 "`int?`라 NaN이 없어 정화 불필요"라고만 했다. 기존 왕복·정화 테스트는 `SaveSnapshotTests`가 아니라 `UiSettingsSnapshotTests`에 있다.
- 제안: `MediumViewX/Y`에도 같은 쌍 규칙을 넣고, 테스트는 `UiSettingsSnapshotTests`에 "왕복", "한쪽만 있으면 null", "옛 세이브(키 없음) → null" 3개를 추가한다.

#### #17 [낮음] 트레이 "열기/접기"·뷰 메뉴 라벨이 4단계와 맞지 않는다
- 위치: `game/Main.Menus.cs:434-449`, `:98`
- 근거: `ToggleOpen`은 `Collapsed`면 일반 뷰, 아니면 `ApplyState(Collapsed)`. `Medium`에서 "열기/접기"는 최소화로 간다. 뷰 메뉴 항목은 `"최소화 (휠클릭)"`.
- 제안: `Medium`은 "열기"(일반 뷰)로 취급하고, 라벨을 `"최소화"`로 바꾼다. 미니 메뉴의 "펼치기"도 상태에 따라 "일반 뷰로"로 통일(설계 3.4의 동적 라벨과 함께).

#### #18 [낮음] 중간 뷰는 60Hz 전체 리드로우 + 외부 뷰 갱신 경로를 탄다 — 설계에 명시 없음
- 위치: `game/Main.cs:291-292`, `:326-330`, 설계 `:210-212`
- 근거: `_state != Collapsed`면 매 프레임 `QueueRedraw()`와 `_exterior.Update`. 설계 4.1의 절전 정책 서술은 최소화 뷰만 다룬다.
- 문제: 중간 뷰는 "작업 중 띄워 두는 창"이라 상시 비용이 일반 바와 같다(창 면적이 작아 GPU는 줄지만 CPU `_Draw`·하늘 6층 명령 수는 그대로일 수 있음).
- 제안: 의도(60Hz 유지)를 명시하고, 검증에 `--dev-perf` 중간 뷰 60초 측정(일반 바와 `_Draw` CPU 비교)을 추가한다. `Main.Perf.cs:82` `PerfStateLabel`은 `_state` 문자열이라 자동으로 `Medium`이 찍힌다.

#### #19 [낮음] 개발·측정 순환에 `Medium`이 없다
- 위치: `game/Main.cs:320-324`(`--dev-cycle`), `game/Main.Perf.cs:146-163`(`--dev-window-cycle`), `:169`(`ArmProbe`)
- 근거: 두 순환 모두 Docked/Expanded/Collapsed(또는 외부·패널)만 돈다. `_ => DockState.Docked` 기본값 덕분에 깨지지는 않는다.
- 제안: 5절 표에 "선택" 항목으로 추가. 특히 `--dev-window-cycle` 깜빡임 측정에 1920px ↔ 320px 폭 전환을 넣으면 #20의 잔상 확인이 자동화된다. `--dev-shot=medium`/`collapsed` 캡처가 있으면 owner-check 확인표에 바로 쓸 수 있다.

#### #20 [낮음] `TrainBounds`는 그리기 뒤에 갱신되므로 상태 전환 첫 프레임은 이전 창 좌표다
- 위치: `game/ExteriorView.cs:238-242`, `:562`, 설계 3.2절 2번
- 근거: `Update`(굴뚝 스폰, 말풍선 위치 계산의 입력)가 `Draw`보다 먼저 돈다. `ApplyState` 직후 첫 `_Process`에서 `TrainBounds`는 이전 창(예: 1920px 중앙 배치) 값이다.
- 문제: `ClearSteamPuffs()`를 해도 전환 직후 한 번 스폰되는 증기 하나가 엉뚱한 X(중간 뷰 창 밖, 반대 전환이면 일반 바 왼쪽)에 생길 수 있다. 말풍선 히트박스도 한 프레임 이전 좌표다(클램프로 창 안에는 들어옴).
- 제안: `ClearSteamPuffs()`에서 `TrainBounds = new Rect2()`도 함께 비운다(스폰 조건 `TrainBounds.Size.X > 1f`가 한 프레임 스폰을 막음). 말풍선 히트박스는 `TrainBounds.Size.X > 1f`일 때만 만든다. 설계의 줄 번호 `ExteriorView.cs:535`는 `DrawTrain`(`:519`) 안의 가운데 배치 줄이다(오류 아님, 참고).

#### #21 [낮음] `ViewCycle` Core 분리는 테스트 가치가 낮다
- 위치: 설계 2.2절
- 근거: `Next()`는 4줄 `switch`이고, 실제 판단(마지막 확대 뷰, 강제 컷신 대기, 컷신 재생 중, 드래그 중)은 전부 게임 계층에 남는다.
- 제안: Core에 둘 거라면 `ViewCycle.Resolve(current, lastExpanded, forcedPending, dragging) → (targetStage, targetExpanded, closeCutscene)` 같은 결정 함수로 넓혀 #5 표를 테스트로 고정한다. 아니면 Core 파일 없이 게임 계층 `switch`로 두고 스모크로 검증한다.

#### #22 [낮음] 완료 기준의 테스트 수 "285 → ~295"는 확인하지 못했다
- 위치: 설계 `docs/V1_V2_TECH.md:244`
- 근거: `tests/DesktopRail.Core.Tests/*.cs`의 `[Fact]`/`[Theory]` 특성은 226개다(Theory 행 수는 미집계). HANDOFF 마지막 기록은 272개(3D-1a), 이후 C4·C6 정리에서 늘었을 수 있다.
- 제안: 구현 직전에 `dotnet test` 실측값으로 바꾼다. → **불확실**

---

## 3. 확인하지 못한 항목 (불확실)

| 항목 | 이유 |
|---|---|
| `ThemeDB.FallbackFont`에서 `⚙`(U+2699)·`⛽`(U+26FD) 렌더링 | 게임을 실행하지 않았다. `project.godot`에 글꼴 설정이 없어 Godot 기본 글꼴 + 시스템 대체 글꼴로 그려질 것으로 보이며(한글이 그렇게 보임), 기존 코드는 이미 `★`·`⚠`·`◀`·`▶`·`✕`를 쓴다(`Main.Draw.cs:159`, `:176`, `DialogueBubble.cs:194`). 다만 `⛽`은 컬러 이모지 글꼴로 대체될 수 있어 톤이 다를 수 있다. 결론: 기호를 쓰지 않는 것을 권장(#10)하므로 판단에 영향 없음 |
| 208×64 자원 줄 실제 픽셀 폭 | 글리프 폭을 실측하지 않은 추정치다(#10). `font.GetStringSize`로 실측 필요 |
| 보조 모니터(다른 배율)에서 중간 뷰 흐림 정도 | 실기 필요(#15) |
| 테스트 개수 285 | #22 |
| 중간 뷰 `_Draw` CPU 비용 | `--dev-perf` 실측 필요(#18) |
| `ArrivalPreview` 예고 요소(이정표 판 이름 등)가 320dp 폭에서 잘리는지 | `ArrivalPreview.Items` 위치 계산은 선로 거리 기반이라 폭과 무관하게 오른쪽 밖에서 들어오는 것은 확인했으나, 이정표 판 글자 폭이 창보다 넓어지는 경우는 그려 보지 않았다 |

---

## 4. 열린 판단·주요 설계 결정에 대한 의견

### 4.1 7절 열린 판단 5건

| # | 항목 | 의견 | 한 줄 이유·대안 |
|---|---|---|---|
| 1 | 중간 뷰 배경 짧은 좌클릭 | **반대(A안) → B안 권장** | 중간 뷰는 320×136으로 최소화 뷰보다 커서 옆을 클릭하다 잘못 눌러 1920px 바로 펼쳐질 확률이 높고, 주 동작이 드래그라 4dp 문턱 미만 누름이 자주 생긴다. 일반 뷰 복귀는 휠클릭·우클릭 메뉴로 충분하다. 오너 멘탈 모델("최소화처럼 좌클릭=일반")과 갈리므로 오너 확인 카드 후보 |
| 2 | 확대 단계에서 마지막 확장 뷰 복원 | **동의(조건부)** | 원문 해석(PLAYTEST 5.1 "마지막으로 쓴 확장 뷰")과 같다. 단 `_hideHudInExterior` 소실(#4)과 컷신 제외(#14)를 고쳐야 한다 |
| 3 | 강제 컷신 중 휠클릭 | **동의(기존 유지)** | 막으면 첫 실행 오프닝 중 작업 창을 치울 방법이 사라진다. 보류해도 `Normal` 진입 즉시 다시 열려 건너뛸 수 없으므로 튜토리얼 보장은 유지된다. 실질 3단계 순환이 된다는 점을 문서에 적는다(#5 표) |
| 4 | 중간 뷰 도착 연출 정렬 | **동의(보정 불필요)** | `CreateProfile`의 `CenterX`는 정류장 **왼쪽 끝**이고 `0.5w - 0.5·sw`라 폭 320/320이면 `0`, 정류장이 창 전체를 덮어 열차가 늘 승강장 위에 선다. 진입 길이 `336dp`가 기준 감속 거리(`68×0.4×8/3 ≈ 72.5dp`)보다 길어 "좁은 화면" 분기도 타지 않는다. 다만 VIEW_RENDER 17절 "정차 시 열차 가운데=정류장 가운데"는 중간 뷰에서 성립하지 않으므로 예외로 적는다 |
| 5 | 최소화 뷰 자원 표기 문자 | **동의(기호 미사용)** | 기존 표기(`G`·`톱니`·`연료`)로 통일하고, 4.1 도식·하단 행 서술의 `⚙`·`⛽`를 지워 문서 모순을 없앤다(#10) |

### 4.2 주요 설계 결정

| 결정 | 의견 | 한 줄 이유·대안 |
|---|---|---|
| `MiniTabPlacement` 직사각형 오버로드 | 동의(수정) | 필요하다. 단 정사각형 오버로드 유지가 잘못된 호출을 숨기므로 게임 계층 시그니처는 바꾼다(#8). 모니터 선택·클램프 크기 분리(#7) |
| `ViewCycle` Core 신설 | 대안 | `Next()`만으로는 검증 가치가 낮다. 결정 함수로 넓히거나 게임 계층에 둔다(#21) |
| `UiSettingsSnapshot.MediumViewX/Y` 독립 저장 | 동의(보완) | 스키마 버전 유지·`int?` 하위 호환은 맞다. `SanitizeUi` 쌍 규칙과 `UiSettingsSnapshotTests` 추가(#16) |
| 중간·최소화 위치 독립 | 동의 | 최소화(208×64)와 중간(320×136)은 크기가 달라 같은 좌표를 공유하면 한쪽이 늘 밀린다. 대안(오른쪽 아래 앵커 공유)은 실기 피드백 뒤 결정 |
| `DockState.Medium` 4번째 상태 | 동의(보완) | `ActiveView`가 아니라 `DockState`에 두는 것이 창 크기·투과·드래그와 맞다. 단 `ApplyState`/입력/그리기 맨 앞 분기와 히트박스 초기화가 필수(#2) |
| `ExteriorView.Draw(focusLocomotive)` 앞머리 `0.72w` 정렬 | 동의 | 편성 순서가 `Workshop → Inn → Fuel → Engine`(`TrainSimulation.cs:94`)이라 기관차가 오른쪽 끝이 맞고, 최소 편성(304dp)도 왼쪽이 잘린다. 굴뚝 스폰식 재사용도 맞다 |
| 증기 파티클 정리 `ClearSteamPuffs` | 동의(보완) | `TrainBounds`도 함께 비운다(#20) |
| 기차 옆 말풍선 알림 | 동의(배치 대안) | 원문 의도와 맞다. 굴뚝 위가 아니라 기관차 앞쪽 여백에 둔다(#12) |
| 말풍선 클릭 → 일반 뷰로 펼쳐 열기 | 대안 | 컷신은 일반 뷰를 거치지 않고 열어 끝나면 중간 뷰로 돌아오게 한다(#6) |
| 중간 뷰 클릭 투과 없음 | 동의 | 창 전체가 불투명 풍경이라 기존 규칙(일반 바·확장 불투과)과 같다 |
| 중간 뷰 `SyncForcedCutscene` 억제 | 동의 | 최소화 뷰와 같은 "작업 방해 금지" 규칙. 말풍선 `!`로 알리는 것으로 충분 |
| 중간 뷰 오프라인 배지 숨김 | 동의(보완) | `_controlLayer` 통째로 숨기고 정적 알림 점으로 대체(#13) |
| 최소화 뷰 208×64 2분할 | 동의(보완) | PLAYTEST 5.2 "약 200×64" 범위 안. 그리기 폭 기준 분리(#11)와 자원 줄 압축(#10) 필요 |
| 스모크 "(선택)" | 반대 | 기존 단언이 깨지므로 필수(#1) |
| 기준 문서 개정 누락 | 반대 | `VIEW_RENDER_STUDY` 18절·머리말 주석·메뉴 라벨 개정을 5절 표에 넣는다(#5) |
