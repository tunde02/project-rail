# Phase 3B-2 기술 설계 — 확장 뷰 개편, 설명 UI, 업그레이드 전후 정보, 도감, 정차 연출, 강제 머무름, 테스트 단축

> Phase 3B(서사 UI·확장 뷰 4탭) 구현 이후 수집된 오너 플레이테스트 피드백 10건 전체를 반영하는 개편 설계다.
> - **1/2 범위 (1~9절)**: 피드백 1~7번 — 확장 뷰 5탭 개편, 우측 버튼 배치, 외부 주행 버그 수정, 게이지 뷰 숨김·창 높이 축소, 자원·구역 설명 UI, 업그레이드 전후 정보, 도감(Codex).
> - **2/2 범위 (10~12절 + 1·7·8·9절 통합)**: 피드백 8~10번 — 정차 연출(내부 거리 ↔ 정차 연출 분리), 이벤트 정류장 강제 머무름, 테스트 단축(`.\run.cmd story` / `--dev-story`를 Phase 3C에서 앞당김).
>
> 이 문서는 `docs/PHASE3_TECH.md` 4.1·4.2절을 보완·개정한다. 기획 수준 변경점은 `docs/GDD.md`와 `docs/HANDOFF.md`에 함께 반영했다.

---

## 1. 목표와 범위

### 1.1 오너 피드백 전체 목록 (10건)

| 번호 | 분류 | 요구 요약 | 담당 절 | 완료 조건 (Definition of Done) |
|---|---|---|---|---|
| **1** | 확장 뷰 탭 개편 | 기존 4탭(`구역 상세 \| 외부 주행 \| 일지 \| 승무원`)을 `구역 상세 \| 일지 \| 승무원 \| 자원 효율`로 개편(도감은 5번째 탭 추가, 3.1절) | 3절 | 확장 뷰 상단에 `구역 상세 \| 일지 \| 승무원 \| 자원 효율 \| 도감` 5탭이 렌더링되고 각 탭 전환·히트박스·읽지 않음 배지가 정상 동작 |
| **2** | 확장 뷰 상단 버튼 | 확장 뷰 우측 접기 버튼 왼쪽에 `머무르기`, `외부 뷰` 버튼 배치(`외부 주행` 탭을 버튼으로 승격) | 3절 | 접기(`∨`) 버튼 왼쪽에 `[머무르기]`, `[외부 뷰]` 버튼이 배치되고, 머무르기 상태 토글 및 외부 뷰 진입이 즉시 동작 |
| **3** | 외부 주행 버그 수정 | 확장 뷰에서 `외부 주행` 클릭 시 배경 패널 없이 탭 버튼들만 허공에 덩그러니 남는 버그 제거 | 2·3절 | 어느 경로(확장 뷰 `외부 뷰` 버튼·일반 바 `외부뷰` 버튼·트레이 메뉴)로 외부 뷰에 진입해도 확장 탭 바가 허공에 남지 않으며, 일반 뷰·확장 뷰로 안전하게 복귀 가능 |
| **4** | 게이지 뷰 숨김 & 높이 축소 | 확장 뷰가 열리면 하단 컴팩트 HUD(자원 게이지 뷰)를 숨겨 화면 점유 높이를 낮춤 | 3절 | 패널형 확장 뷰 열림 시 하단 컴팩트 HUD가 숨겨지고 창 높이가 기존 55% → 43%로 축소되며, 기본 바(`Docked`) 복귀 시 컴팩트 HUD가 정상 복원됨. 핵심 자원·알림 배지 정보 유실 없음 |
| **5** | 설명 UI | 새 `자원 효율` 탭의 각 자원과 `구역 상세` 탭의 각 구역에 대한 설명 UI(호버 툴팁 등) 추가 | 4절 | `자원 효율` 탭의 7종 자원·4그룹 키보드 게이지 및 `구역 상세` 탭의 4대 구역에 마우스 호버 시 화면 경계 안에서 깔끔하게 클램핑된 툴팁이 표시됨(드래그 중 자동 숨김) |
| **6** | 업그레이드 전후 정보 | 모든 업그레이드(시설 업그레이드·칸 증설)에 항상 Before/After 수치 정보 표시 | 5절 | `InteriorView`에서 칸 선택 시 시설 업그레이드와 칸 증설 모두 `현재값 → 다음값 (+증감)` 전후 수치가 상시 표시되고, Core `GetUpgradePreview`/`GetAddCarPreview` 단위 테스트 통과 |
| **7** | 도감 (Codex) | 재료·물건(회중시계 등)에 대한 소녀의 감상/일지를 모은 도감(페이지 + 그리드뷰, 클릭 시 아이콘 확대 + 감상 상세) 추가 | 6절 | 0구간 재료 4종 + 핵심 물건 5종이 `codex_ch0.json` 스키마로 로드·교차 검증되고, 페이지+그리드 탐색 및 항목 클릭 확대 상세 보기, 미확인 상태 저장 스냅샷 연동이 동작(감상문 텍스트는 `TODO(대본)`, 아이콘은 임시 프로시저럴 그래픽) |
| **8** | 정차 연출 | 정류장은 정차 연출 시작 거리(`BrakeStartX`)까지 일정 속도로 접근하고, 내부 도착 순간 승강장에 스윽 감속해 멈추는 연출 재생 | 10절 | 주행 중 `0.75→1.0` 구간에서 정류장이 `BrakeStartX`까지 선형 접근하고, 내부 도착(`TotalStops` 증가) 시 Core 정산 시점을 바꾸지 않은 채 `EaseOutCubic` 감속 정차 연출이 1×·고속 배속·오프라인/큰 `dt` 스냅에서 모두 자연스럽게 동작 |
| **9** | 이벤트 정류장 강제 머무름 | 대화(핵심 사연·정차 스토리 이벤트)가 발생하는 정류장은 사용자 머무르기 설정과 무관하게 강제로 머무르고, 대화 종료 후 사용자 설정에 따라 출발/유지 | 11절 | `AutoHoldOnEventStation = true`에서 핵심 사연·전조 역 도착 시 `StayingAtStation`(`IsEventHoldActive = true`) 진입, 대화 완료 후 `StayOnNextStation`에 따라 자동 출발 또는 머무름 유지. 부재(`IsAway`)·스냅샷 복원 데드락 0건, 기존 92개 테스트 무수정 통과 |
| **10** | 테스트 단축 | `.\run.cmd story`(40배속 + `--dev-story` + `--no-save`)와 디버그 점프 메뉴를 이번 단계로 앞당겨 빠른 반복 테스트 지원 | 12절 | `.\run.cmd story`로 40배속·초기 자원(3,000G/200톱니)·`[DEV]` 메뉴(배속 조절, 92% 직전 이동, 다음 역 도착, 다음 사연 점프, +1시간, 자원 지급, 연료 정지, 28정차 직전)가 개발 모드에서만 활성화되고 일반 실행엔 노출 0건 |

### 1.2 설계 범위 구분 및 제약

- **변경 계층**:
  - `src/DesktopRail.Core`: 업그레이드/칸 증설 프리뷰 API, 도감 카탈로그·로더·파생 해금 평가기, `StoryStateSnapshot.ViewedCodexIds`, 이벤트 정류장 강제 머무름(`IsEventHoldActive`, `AutoHoldOnEventStation`, `StationArrivalNarrativeResult`), 디버그 점프 헬퍼(`DebugJumpToNextStation`, `DebugJumpToNextStoryStop`, `DebugAdvanceElapsed`, `DebugTriggerFuelStall`, `DebugJumpToSectionClimaxReady`).
  - `game/`: 확장 뷰 5탭 크롬·창 높이·외부 뷰 전환 개편(`Main.cs`), `ResourceView`, `CodexView`, `CodexIconDrawer`, `HoverTooltip`, `UiGlossary`, `InteriorView`(구역 설명 + Before/After), `ExteriorView`(2단계 정차 연출), `run.cmd` `story` 프리셋 및 `[DEV]` 팝업 메뉴, `game/data/codex_ch0.json`, `game/data/ui_glossary.json`.
- **제약 사항**:
  - 기존 Phase 1~3A xUnit 테스트 **92개는 무수정 통과**를 유지한다.
  - 도감의 소녀 감상문은 `AGENTS.md` 대본 작성 규칙에 따라 `"TODO(대본)"`으로 비워 두고, 별도의 Gemini 대본 작업으로 채운다.
  - 도감 아이콘은 프로시저럴 임시 그림으로 구현하되, 추후 도트 스프라이트(`Texture2D`) 교체 지점을 분리해 둔다.
  - Core 정산 시점과 `tools/economy_sim.py` 공식은 변경하지 않는다(정차 연출은 프레젠테이션 레이어에 한정하고, 강제 머무름의 플레이타임 편차는 허용 오차 내임을 11.4절에 기록했다).

---

## 2. 현재 구조 분석

### 2.1 창 상태 · 뷰 모드 · 높이 구조

현재 UI 레이아웃은 `game/Main.cs` 단일 `Node2D`의 커스텀 `_Draw()` + 히트박스(`Rect2`) 구조로 동작한다.

| 구성 요소 | 파일:줄 | 현재 구현 요약 |
|---|---|---|
| 상태·뷰 열거형 | `game/Main.cs:25-28` | `DockState { Collapsed, Docked, Expanded }`, `ActiveView { NormalBar, ExteriorView, InteriorView, JournalView, CrewView }`. 패널형 판정 `IsPanelExpandedView`는 `InteriorView \| JournalView \| CrewView` 3종(`Main.cs:132`) |
| 창 높이 상수 | `game/Main.cs:32-36, 85-86` | `DockedHeightRatio = 0.18f`, `ExpandedHeightRatio = 0.55f`, `HudDp = (448, 108)`, `ExteriorHeightOptions = { 40, 45, 50, 55, 60 }` (기본 `_exteriorHeightPercent = 40`) |
| 레이아웃 계산 | `game/Main.cs:498-581` | `ApplyState(DockState)`에서 `Collapsed`가 아닌 모든 상태에 하단 `_hudRect`(448×108dp, 하단 여백 8dp)를 항상 배치(`Main.cs:538-545`). `Expanded`일 때는 `_hudRect` 위쪽 잔여 공간(`availableH = _hudRect.Position.Y - 10dp - 8dp`)에 `_expandedRect`(최대 폭 920dp)를 배치(`Main.cs:547-555`) |
| 클릭 투과 판정 | `game/Main.cs:747-809` | `ExteriorView`는 창 전체 클릭 수신(`766-770`), `IsPanelExpandedView && Expanded`는 `_hudRect \|\| _expandedRect \|\| overBadge`만 클릭 수신하고 바깥 여백은 투과(`771-775`) |
| 알림 배지 배치 | `game/Main.cs:620-677` | `UpdateBadgeLayout()`가 `_hudRect.End.X + 8dp`를 기준점으로 삼아 `🌙 밤사이 정산`, `▶ 새 장면`, `✉ 놓친 대사` 배지를 우측 1~3단으로 배치. 즉, **배지 좌표가 `_hudRect` 존재에 종속**되어 있음 |

### 2.2 확장 뷰 탭 · 게이지 뷰(컴팩트 HUD) · 각 탭 본문

- **상단 탭 바** (`Main.cs:558-566, 1126-1159`): `_expandedRect` 상단 `38dp` 영역에 88dp 폭 탭 4개(`구역 상세 | 외부 주행 | 일지 | 승무원`)와 우측 요약 문자열, 우측 끝 `22×22dp` 접기(`∨`) 버튼을 둔다. 모든 패널 뷰(`InteriorView.cs:162`, `JournalView.cs:76`, `CrewView.cs:46`)는 헤더 아래 `panelRect.Position.Y + 42dp`부터 본문을 시작하는 공통 규약을 따른다.
- **하단 게이지 뷰(컴팩트 HUD)** (`Main.cs:1220-1333`): `DrawCompactHud()`가 좌측 하단 `448×108dp` 박스 안에 ① 1줄 요약(`금화 | 톱니 | 연료% | 운행상태`), ② 4그룹 5막대×10세그먼트 키보드 버프 스펙트럼(`DrawGaugeBars`, `Main.cs:1270-1333`), ③ 우측 컨트롤 3개(확장/축소 손잡이 `_handleRect`, 머무르기 `_stayBtnRect`, 외부뷰 `_exteriorBtnRect`)를 그린다. 확장 뷰가 열려도 `_Draw()` `1091줄`에서 그대로 그려지므로, 확장 패널(위) + 간격(8dp) + 컴팩트 HUD(108dp) + 여백(18dp)을 모두 담기 위해 창 높이를 `55%`까지 끌어올려야 했다.
- **구역 상세 푸터** (`InteriorView.cs:158, 332-417`): 푸터 높이 `82dp`에 선택 칸의 **현재 수치 1줄**(`354-356`)과 액션 버튼 3개(`업그레이드`, `칸 증설`, `연료 +20 구매`)만 표시한다. `TrainSimulation.cs:421-463`에도 비용/가능 여부(`CanUpgrade`, `CanAddCar`)만 있고 다음 레벨/증설 후 수치를 계산하는 프리뷰 API가 없다.

### 2.3 버그 원인 분석: 확장 뷰에서 `외부 주행` 클릭 시 탭만 덩그러니 남는 현상

코드 추적 결과, **이중 진입 경로의 `hideHud` 불일치**와 **`DrawExpandedChrome`의 조건 누락**이 겹쳐 발생한 구조적 버그로 확인되었다.

1. **진입 경로별 `hideHud` 불일치**:
   - 하단 HUD `외부뷰` 버튼(`Main.cs:977`)과 트레이 메뉴(`Main.cs:1460`)는 `SwitchToExteriorView(expanded: true, hideHud: true)`를 호출한다.
   - 반면 확장 뷰 상단 `외부 주행` 탭(`Main.cs:914-918`)은 **`SwitchToExteriorView(expanded: true, hideHud: false)`**를 호출한다(`Main.cs:701-707`에서 `_view = ActiveView.ExteriorView`, `_hideHudInExterior = false`, `ApplyState(DockState.Expanded)` 실행).
2. **`ApplyState`에서 탭 히트박스 유지 + 창 높이 변경**:
   - `Main.cs:510-512`에서 `_view == ActiveView.ExteriorView`이므로 창 높이가 `55%`에서 `_exteriorHeightPercent`(기본 `40%`)로 줄어든다.
   - 그러나 `Main.cs:547-566`은 `_view`를 검사하지 않고 `state == DockState.Expanded`만 검사하므로, `_expandedRect`, `_expandedCloseRect`, 4개 탭 `Rect2`가 40% 창 상단에 그대로 계산·유지된다.
3. **`_Draw()` → `DrawExpandedChrome()` 분기 결함**:
   - `Main.cs:1064`: `_hideHudInExterior`가 `false`이므로 순수 풍경 early-return 분기를 건너뛴다.
   - `Main.cs:1078-1081`: `_state == DockState.Expanded`가 참이므로 `DrawExpandedChrome()`을 호출한다.
   - `Main.cs:1117-1124`: `IsPanelExpandedView`(`Main.cs:132`)가 `ExteriorView`일 때 **`false`**여서 **패널 배경(`UiStyle.PanelBg`)·테두리·구분선을 그리지 않는다**.
   - `Main.cs:1131-1134, 1154-1158`: 하지만 **4개 탭(`DrawTab`)과 접기 버튼(`_expandedCloseRect`)은 `IsPanelExpandedView` 가드 바깥에 있어 무조건 그려진다**.
   - `Main.cs:1160-1171`: `switch (_view)`에는 `ExteriorView` 분기가 없어 패널 본문도 그려지지 않는다.
4. **시각·입력 결과**: 배경 프레임 없는 4개의 탭 버튼과 접기 버튼만 외부 풍경 위 허공에 떠 있게 되며, `Main.cs:902`에서도 `!(_view == ActiveView.ExteriorView && _hideHudInExterior)`가 참이라 클릭 히트박스까지 허공에 살아 남는다.

> **근본 해결 방향**: `외부 주행`을 탭에서 제거해 상단 우측 `[외부 뷰]` 버튼으로 승격하고, **`DrawExpandedChrome` 및 확장 탭 히트박스는 오직 `IsPanelExpandedView == true`일 때만 계산·렌더링·입력 처리**하도록 구조적으로 분리한다(3.4절).

---

## 3. 확장 뷰 개편

### 3.1 탭 구성 및 `ActiveView` 개편

기존 4탭(`구역 상세 | 외부 주행 | 일지 | 승무원`)에서 `외부 주행`을 상단 우측 액션 버튼으로 분리하고, `자원 효율` 탭과 `도감` 탭을 추가해 **5탭 구조**로 개편한다.

```csharp
private enum ActiveView
{
    NormalBar,
    ExteriorView,
    InteriorView,   // 탭 1: 구역 상세
    JournalView,    // 탭 2: 일지
    CrewView,       // 탭 3: 승무원
    ResourceView,   // 탭 4: 자원 효율 (신규)
    CodexView,      // 탭 5: 도감 (신규)
}

private bool IsPanelExpandedView => _view is
    ActiveView.InteriorView or ActiveView.JournalView or ActiveView.CrewView
    or ActiveView.ResourceView or ActiveView.CodexView;
```

| 탭 순서 | 라벨 | 배지/강조 | 담당 뷰 클래스 | 역할 |
|---|---|---|---|---|
| 1 | `구역 상세` | — | `InteriorView` | 칸 단면 Pan/Zoom, 구역 설명 호버, 업그레이드·증설 전후 정보, 연료 구매 |
| 2 | `일지` | `일지 (N)` + 미확인 점 | `JournalView` | 놓친 대사·사연 진행·컷신 다시 보기 |
| 3 | `승무원` | `승무원 (!N)` + 미배치 점 | `CrewView` | 합류 승무원 관리·무료/유료 배치·구역 보너스 |
| 4 | `자원 효율` | 연료 정지 시 주황 점 | `ResourceView` (신규) | 4그룹 키보드 버프 스펙트럼 게이지(확장형) + 7종 자원 생산·소비·저장 현황 + 호버 설명 |
| 5 | `도감` | 미확인 도감 항목 있으면 점 | `CodexView` (신규) | 재료·물건에 대한 소녀의 감상/일지(페이지+그리드뷰 + 클릭 확대 상세) |

- **도감을 `일지` 하위 탭이 아니라 독립 5번째 탭으로 두는 이유**:
  1. `일지`는 시간순 대화·사연 로그(좌측 리스트 + 우측 대화 본문)이고, `도감`은 수집한 재료·물건을 넘겨 보는 책자(페이지 + 4×2 그리드 + 아이콘 확대 상세)로 탐색 패턴과 레이아웃이 완전히 다르다.
  2. 오너 피드백 원문에서도 *"도감 형식으로 보여주는 탭을 추가"*로 독립 탭을 기대하고 있다.
  3. 패널 최대 폭 `920dp` 기준 5개 탭(`80dp × 5 + 간격 4×5dp = 420dp`)과 우측 버튼 3개(`머무르기 68dp + 외부 뷰 62dp + 접기 22dp + 간격 = 164dp`)를 배치해도 중앙에 약 `310dp`의 여유가 남는다. 작은 해상도(패널 폭 `< 640dp`)에서는 탭 폭을 비례 축소하고 라벨을 축약(`구역`, `일지`, `승무원`, `자원`, `도감`)해 겹침을 막는다.

### 3.2 확장 뷰 헤더 버튼 배치 및 공통 상태 스트립

오너 확인 사항에 따라 확장 패널 우측 상단 접기(`∨`) 버튼의 **왼쪽에 `[머무르기]`와 `[외부 뷰]` 버튼**을 배치한다.

```text
┌─────────────────────────────────────────────────────────────────────────────────────────────────┐
│ [구역 상세] [일지(2)] [승무원(!1)] [자원 효율] [도감●]              [머무르기] [외부 뷰] [∨]  │  ← 헤더 38dp
├─────────────────────────────────────────────────────────────────────────────────────────────────┤
│ 금화 1,240G │ 톱니 85/720 │ 연료 78% │ 기억 조각 4 │ → 황동 종탑역 64% (0구간 12/28정차)        │  ← 공통 상태 스트립 24dp
├─────────────────────────────────────────────────────────────────────────────────────────────────┤
│                                                                                                 │
│                                     활성 탭 본문 영역 (contentRect)                               │
│                                                                                                 │
└─────────────────────────────────────────────────────────────────────────────────────────────────┘
```

- **우측 상단 버튼 3종 동작**:
  - `[머무르기]` (`68×24dp`, `[외부 뷰]` 왼쪽): `Sim.MotionState == StayingAtStation`이면 라벨 `출발`(황동 강조), `Sim.StayOnNextStation`이면 `머무름✓`(황동 강조), 그 외 `머무르기`. 좌클릭 시 `Sim.ToggleStay()` 호출. *(2/2에서 강제 머무름 규칙이 추가될 때 이 버튼의 잠금 상태·툴팁만 확장하면 되도록 단일 제어점으로 유지한다.)*
  - `[외부 뷰]` (`62×24dp`, `[∨]` 왼쪽): 좌클릭 시 직전 패널 탭을 `_lastPanelView`에 저장하고 `SwitchToExteriorView(expanded: true, hideHud: true)`로 전환한다.
  - `[∨]` 접기 버튼 (`22×24dp`, 최우측): 좌클릭 시 `SwitchToNormalBar()`(기본 바 18% 복귀), 우클릭 시 `ApplyState(DockState.Collapsed)`(우측 하단 미니 탭으로 최소화). 확장 뷰에서 하단 HUD 손잡이가 숨겨지므로 우클릭 최소화 경로를 접기 버튼에 함께 둔다.
- **공통 상태 스트립(`24dp`)을 패널 상단에 두는 이유**: 하단 컴팩트 HUD(게이지 뷰)를 숨겨도 사용자가 구역 상세·승무원·도감을 조작하는 동안 금화, 톱니, 연료 비율, 현재 운행 상태와 정차 진행도를 한눈에 확인해야 업그레이드/배치 판단이 가능하기 때문이다.
- **`contentRect` 전달 규약 변경**: 기존 `InteriorView`/`JournalView`/`CrewView`가 각자 `panelRect.Position.Y + 42dp`를 하드코딩하던 방식을 정리하고, `Main.cs`가 헤더+상태 스트립(`62dp`)을 제외한 **`_expandedContentRect`**를 계산해 5개 뷰 모두에 전달한다(이유: 헤더 높이 변경 시 모든 탭이 한 번에 정렬되고 매직 넘버 중복을 제거한다).

### 3.3 게이지 뷰(컴팩트 HUD) 숨김 및 창 높이 축소

- **게이지 뷰 숨김 규칙**:
  - `IsPanelExpandedView && _state == DockState.Expanded && !_cutscene.IsActive` 상태에서는 하단 컴팩트 HUD(`_hudRect`, `DrawCompactHud`)를 **렌더링하지 않고 히트박스도 비운다(`_hudRect = new Rect2()`)**.
  - `Docked`(기본 바, 18%) 상태에서는 기존과 동일하게 하단 컴팩트 HUD(4그룹 스펙트럼 게이지 + 요약 1줄 + 손잡이/머무름/외부뷰 버튼)를 표시한다(이유: 평소 작업 중 18% 바로 띄워 둘 때는 키보드 반응 게이지와 원클릭 컨트롤이 바로 보여야 하기 때문이다).
  - 컷신 오버레이(`_cutscene.IsActive`) 활성 시에는 Phase 3B에서 검증된 레이아웃 회귀를 피하기 위해 기존 `55%` 높이·컷신 카드 계약을 그대로 유지한다.

- **창 높이 변화 비교 (1920×1080, 100% DPI 기준)**:

| 상태 / 뷰 | 기존 창 높이 | 개편 후 창 높이 | 하단 게이지 뷰 | 패널 본문 가용 높이 | 변화 이유 |
|---|---|---|---|---|---|
| `Collapsed` | 64×64dp | 64×64dp (유지) | 미니 3막대 | — | 최소 점유 유지 |
| `Docked` (`NormalBar`) | 18% (`194px`) | 18% (`194px`, 유지) | 표시 (`448×108dp`) | — | 일상 방치·키보드 반응 피드백 유지 |
| `Expanded` (패널형 5탭) | **55%** (`594px`) | **43%** (`464px`, 최소 `360dp`) | **숨김** | `~446px` (기존 `~452px`와 동등) | 하단 HUD `124dp` 제거분만큼 창 높이를 낮춰 작업 공간 침범을 **130px(화면 12%p)** 축소 |
| `Expanded` (`ExteriorView`) | 40~60% 가변 (기본 40%) | 40~60% 가변 (유지) | 기본 숨김(메뉴 토글 가능) | — | 순수 풍경 감상 높이 사용자 설정 유지 |

- **게이지 뷰 숨김 시 알림 배지 및 클릭 투과 처리**:
  - `UpdateBadgeLayout()`: `_hudRect.Size.X > 1f`(기본 바·컷신·HUD 켜진 외부 뷰)이면 기존대로 `_hudRect.End.X + 8dp` 우측에 배치한다. 반대로 패널형 확장 뷰에서 `_hudRect`가 숨겨진 경우에는 **`_expandedRect.End.X + 8dp`, 하단 정렬(`_expandedRect.End.Y - bh`)**에 `🌙 밤사이 정산`, `▶ 새 장면` 배지를 배치한다(`✉ 놓친 대사`는 상단 `일지 (N)` 탭과 중복되므로 패널형 확장 뷰에서는 생략하고 기본 바에서만 노출). 화면이 좁아 패널 오른쪽 공간이 `72dp` 미만이면 패널 우측 하단 바깥 대신 **상태 스트립 우측 안쪽**에 컴팩트 배지로 폴백한다.
  - `UpdateHoverOpacityAndClickThrough()`: 패널형 확장 뷰에서 `_hudRect`가 비어 있으므로 클릭 수신 영역은 자연스럽게 `_expandedRect || overBadge`만으로 축소되고, 패널 바깥과 하단 여백은 모두 클릭 투과된다.

### 3.4 외부 뷰 전환 및 복귀 상태 흐름

외부 주행 버그(2.3절)를 구조적으로 없애기 위해 다음 불변식을 도입한다.

1. **`DrawExpandedChrome` 및 확장 탭/헤더 입력 가드 강화**:
   - `ApplyState()`에서 `_expandedRect`, 5개 탭, `[머무르기]`, `[외부 뷰]`, `[∨]` 좌표는 **`state == DockState.Expanded && IsPanelExpandedView && !_cutscene.IsActive`**일 때만 계산하고, 그 외(`ExteriorView` 포함)에는 모두 빈 `Rect2()`로 초기화한다.
   - `_Draw()`의 `DrawExpandedChrome()` 호출과 `_UnhandledInput()`의 확장 헤더 클릭 처리도 동일하게 **`IsPanelExpandedView`**를 필수 전제로 둔다.
   - 결과적으로 `ExteriorView`에서는 `_hideHudInExterior`가 `true`든 `false`든 **확장 탭 바가 절대로 그려지거나 클릭되지 않는다**.
2. **외부 뷰 진입 경로 단일화**:
   - 확장 뷰 `[외부 뷰]` 버튼, 기본 바 `[외부뷰]` 버튼, 트레이 메뉴 `외부 주행 뷰` 모두 `SwitchToExteriorView(expanded: true, hideHud: true)`로 통일한다.
   - 사용자가 외부 뷰 우클릭 메뉴에서 `HUD 숨기기`를 해제(`_hideHudInExterior = false`)하면, 탭 바 없이 **좌측 하단 컴팩트 HUD + 알림 배지만** 깔끔하게 표시된다.
3. **우클릭 뷰 메뉴(`ViewMenuId`) 확장**:
   - 기존 `구역 상세 / 일지 / 승무원 열기` 항목에 **`자원 효율 열기`**, **`도감 열기`**, 그리고 **`이전 확장 탭으로 돌아가기`**(직전 `_lastPanelView` 복원)를 추가한다.

```mermaid
stateDiagram-v2
    [*] --> Docked_NormalBar : 앱 시작 (18%, 게이지 뷰 표시)

    state "Collapsed (64×64dp)" as Collapsed
    state "Docked / NormalBar (18%, 게이지 뷰 표시)" as Docked_NormalBar
    state "Expanded / Panel 5탭 (43%, 게이지 뷰 숨김)" as Expanded_Panel {
        [*] --> InteriorView : 구역 상세
        InteriorView --> JournalView : 일지 탭
        JournalView --> CrewView : 승무원 탭
        CrewView --> ResourceView : 자원 효율 탭
        ResourceView --> CodexView : 도감 탭
        CodexView --> InteriorView : 구역 상세 탭
    }
    state "Expanded / ExteriorView (40~60%, 탭 바 없음)" as Expanded_Exterior

    Docked_NormalBar --> Expanded_Panel : 손잡이 좌클릭 / 배지 클릭
    Expanded_Panel --> Docked_NormalBar : [∨] 좌클릭 / 휠클릭
    Expanded_Panel --> Collapsed : [∨] 우클릭
    Docked_NormalBar --> Collapsed : 손잡이 우클릭
    Collapsed --> Docked_NormalBar : 클릭

    Expanded_Panel --> Expanded_Exterior : 헤더 [외부 뷰] 클릭\n(_lastPanelView 저장, hideHud=true)
    Docked_NormalBar --> Expanded_Exterior : HUD [외부뷰] / 트레이 메뉴\n(hideHud=true)

    Expanded_Exterior --> Docked_NormalBar : 휠클릭 / 우클릭 [일반 뷰]
    Expanded_Exterior --> Expanded_Panel : 우클릭 [구역·일지·승무원·자원·도감 열기]
    Expanded_Exterior --> Collapsed : 우클릭 [접기]
```

---

## 4. 설명 UI (자원 · 구역)

### 4.1 공통 호버 툴팁 컴포넌트 (`game/HoverTooltip.cs`)

`ResourceView`와 `InteriorView`(및 향후 `CrewView`·`CodexView` 확장)가 같은 시각 톤과 경계 보정 규칙을 쓰도록 공통 툴팁 렌더러 `HoverTooltip`을 둔다.

- **호버 감지 방식 (`WS_EX_NOACTIVATE` 대응)**:
  - 비포커스 오버레이 창에서는 `InputEventMouseMotion`만으로 커서 진입/이탈을 완벽히 받기 어렵다. 따라서 `Main._Process()`의 기존 커서 폴링(`DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition()`, `Main.cs:749`)을 재사용해, 패널형 확장 뷰가 열려 있고 컷신이 비활성일 때 현재 활성 뷰의 `TryGetHoverTooltip(Vector2 localMouse, out TooltipContent content)`를 조회한다.
  - 동일 대상(`content.Key`) 위에 **`0.10초` 이상 머무를 때** 툴팁을 표시해 커서 스침 깜빡임을 방지하고, 패널 밖 이동·클릭·드래그(`_interior.IsDragging`) 시작 시 즉시 숨긴다.
- **렌더링·배치 규칙**:
  - `Main._Draw()` 최상단(패널 본문 위)에 그린다.
  - 기본 앵커는 커서 우측 하단(`cursor + (14dp, 16dp)`)이며, 툴팁 사각형이 창(`_winSize`) 우측 또는 하단을 벗어나면 커서 좌측 또는 상단으로 자동 반전·클램핑해 텍스트 잘림을 막는다.
  - 최대 폭 `280dp`, 배경 `UiStyle.PanelBg`(알파 `0.97`), 테두리 `UiStyle.BrassBright`(`1.5dp`), 줄바꿈은 `UiStyle.WrapText` 결과를 `content.Key` 기준으로 캐싱한다(프레임당 GC 할당 최소화).
  - 툴팁 블록 구성(최대 4단):
    1. **제목 + 짧은 태그** (예: `연료 (석탄)` · `소모 자원`)
    2. **핵심 설명** (1~2줄 요약)
    3. **획득·사용/키보드 연동** (예: `얻는 곳: 연료실 자동 생산, 역 구매 / 쓰는 곳: 기관실 주행 연소`)
    4. **현재 수치 1줄(선택, 런타임 결합)** (예: `현재 생산 1.15/분 · 소비 1.00/분 · 탱크 420/480`)

### 4.2 `자원 효율` 탭 (`game/ResourceView.cs`) 구성 및 자원 설명

`ResourceView`는 기존 컴팩트 HUD에서 숨겨진 4그룹 키보드 버프 게이지를 넓게 옮겨 보여 주고, GDD 4.4.2의 7종 자원 흐름과 효율을 한눈에 파악하게 한다.

- **상단 영역(높이 약 44%) — 4그룹 키보드 버프 스펙트럼**:
  - `연료실(왼손 자음)`, `기관실(오른손 모음)`, `여관(제어 키)`, `공방(숫자·특수)` 4개 카드를 가로 4열로 배치한다.
  - 각 카드에 확장된 5막대×10세그먼트 스펙트럼, 현재 배율(`×1.00 ~ ×1.50`), 버프 충전률(%), 매칭 구역의 실시간 분당 산출(예: `1.38/분` 또는 `속도 ×1.22`)을 표시한다.
  - 카드에 호버하면 해당 키보드 그룹의 **매칭 키 범위, 버프 효과(최대 +50% · 비방해 보너스 원칙), 세지 않는 키 안내**를 툴팁으로 띄운다.
- **하단 영역(높이 약 56%) — 7종 자원 카드 그리드 (4열 × 2행)**:

| 자원 ID | 표시명 | 카드 내 표시 정보 | 호버 툴팁 핵심 내용 (GDD 4.4.2 기준) |
|---|---|---|---|
| `res_fuel` | 연료 (석탄) | `탱크량 / 용량 (%)`, `생산 - 소비 / 분`, 초과 적립량 | 연료실 생산·역 구매 / 기관실 연소·초과분 역 판매 / 바닥 시 선로 위 정지 후 30분치 채워지면 자동 출발 |
| `res_steam` | 증기압 | 현재 속도 배율 `×N.NN`, 하중 배율 `×N.N` | 기관실이 연료를 태워 생성 / 주행 속도로 직결 / 비축 불가 실시간 수치 |
| `res_distance` | 주행 거리 | `현재 진행도 / 구간 거리 (%)`, 다음 역 이름 | 속도 × 시간으로 누적 / 역 도착 판정 / 구간·역마다 초기화 |
| `res_coins` | 금화 | 보유량 `N G`, 직전 역 정산액 | 여관 운임·정차 보너스·남는 연료 판매 / 업그레이드·칸 증설·승무원 배치·연료 구매 / 상한 없음 |
| `res_gears` | 톱니 | `보유량 / 창고 용량`, 분당 생산량 | 공방 자동 제작 / 업그레이드·칸 증설·감정 조율 장치 / 공방 창고 용량(24시간분)까지 저장 |
| `res_memory` | 기억 조각 | 보유 개수 `N개` | 승객 사연 해결·역 탐험 획득 / 감정 재료 조합·회상 요소 / 거래 불가·상한 없음 |
| `res_material` | 감정 재료 | 현재 구간 수집 `N / M종` | 핵심 사연 완료 보상 / 공방 감정 조율 장치에 투입해 감정 해금 / 거래 불가 |

*(8번째 슬롯에는 현재 구간 운행 효율 요약 — 예: `연료 수지(흑자/적자)`, `평균 역 간격(약 N분)` — 카드를 배치해 4×2 균형을 맞춘다.)*

### 4.3 `구역 상세` 탭 (`game/InteriorView.cs`) 구역 설명

- **호버 트리거 위치**:
  1. 각 칸 단면 제목 우측의 `[?]` 정보 배지(폭 `16dp`) 및 칸 제목 영역(`높이 24dp`). 칸 하단 본체는 드래그 Pan·클릭 선택 전용으로 유지해 조작 간섭을 없앤다.
  2. 하단 관리 푸터 좌측의 선택된 구역 헤더 라벨(`연료실 #1 Lv.3/13` 등).
- **4대 구역 설명 항목**:
  - `zone_fuel` (**연료실**): 분당 연료 자동 생산 + 탱크 보급, 그룹 1(왼손 자음) 버프, 레벨업 시 생산량 `+15%/Lv`(완만), 칸 증설 시 하중 `+20%` 및 탱크 용량 증가.
  - `zone_engine` (**기관실**): 연료를 태워 증기압·주행 속도 생성, 그룹 2(오른손 모음) 버프, 레벨업 시 속도 `+5%/Lv`(소비도 비례 증가), **1칸 고정**.
  - `zone_inn` (**여관/객차**): 역 도착 시 좌석×탑승률×거리×운임으로 금화 정산 및 사연 승객 동행, 그룹 3(제어 키, 구간 평균) 버프, 5레벨마다 `×1.5` 마일스톤.
  - `zone_workshop` (**공방**): 분당 톱니 자동 제작 및 창고(24시간분) 확장 + 감정 조율 장치 위치, 그룹 4(숫자·특수) 버프, 5레벨마다 `×1.5` 마일스톤.

### 4.4 설명 문구의 데이터 분리 결정

- **결정**: 설명 정적 문구는 **`game/data/ui_glossary.json`**으로 분리하고, 로드 실패 시 C# 기본 테이블(`game/UiGlossary.cs`)로 안전 폴백한다.
- **데이터로 분리하는 이유**:
  1. 프로젝트에 이미 `game/data/story_ch0.json` 및 Export 필터 `data/*.json`(`PHASE3_TECH.md` 4.3절) 규약이 있어 추가 인프라 부담이 작다.
  2. GDD 4.4 수치·용어 조정이나 문구 다듬기, 향후 다국어 번역 확장 시 C# 재컴파일 없이 JSON만 수정하면 된다.
  3. 다만 `ui_glossary.json`은 세이브 진행도와 무관한 UI 보조 텍스트이므로, 로드 실패 시 `CanAutoSave = false` 안전 모드를 유발하지 않고 경고 로그와 함께 C# 기본 한국어 문구로 폴백한다.

```json
{
  "schemaVersion": 1,
  "entries": {
    "res_fuel": {
      "title": "연료 (석탄)",
      "tag": "소모 자원",
      "body": "기관실이 태워 열차를 달리는 동력원입니다. 바닥나면 선로 위에 잠시 멈추지만, 연료실이 30분치를 채우면 스스로 다시 출발합니다.",
      "meta": "획득: 연료실 자동 생산, 역 구매  |  사용: 주행 연소, 초과분 역 판매"
    },
    "zone_engine": {
      "title": "기관실",
      "tag": "키보드 그룹 2 (오른손 모음)",
      "body": "연료를 태워 증기압과 주행 속도를 높입니다. 속도가 빠를수록 연료 소비도 함께 늘어납니다.",
      "meta": "성장: 레벨당 속도 +5%  |  특징: 1칸 고정"
    }
  }
}
```

---

## 5. 업그레이드 전후 정보 (Before / After)

### 5.1 표시 대상 · 기준 수치 · UI 형식

플레이어가 비용 대비 효용과 부작용(기관실 연료 소비 증가, 칸 증설 하중 증가)을 누르기 전에 즉시 판단할 수 있도록, **시설 업그레이드**와 **칸 증설** 모두에 전후 수치를 항상 노출한다.

- **기준 수치 정책 — 기본치(`buff = 1.0`, 승무원 배율 포함) 우선**:
  - 상시 표시되는 Before/After는 키보드 버프를 제외한 **기본치(승무원 보너스 반영)** 기준으로 계산한다.
  - 이유: 키보드 버프(`×1.00 ~ ×1.50`)는 타이핑에 따라 매초 변동하므로 버튼 안 숫자가 계속 흔들리면 전후 비교 가독성이 떨어진다. 현재 키보드 버프가 활성 중(`> 1.01`)일 때는 버튼 호버 툴팁 하단에 `현재 버프 반영 시: Before → After`를 보조 줄로 함께 표시한다.
- **구역별 표시 지표 표**:

| 액션 | 구역 | 주 지표 (버튼 2행 상시 표시) | 부수 효과 (버튼 2행 축약 + 호버 툴팁 상세) |
|---|---|---|---|
| **시설 업그레이드** (`Lv.L → L+1`) | 연료실 | 구역 연료 생산 `A → B /분 (+Δ)` | 해당 칸 생산 배율 `×A → ×B` |
| **시설 업그레이드** (`Lv.L → L+1`) | 기관실 | 주행 속도 `×A → ×B (+Δ)` | 연료 소비 `A → B /분 (+Δ)`, 정지 재출발 기준 `A → B` |
| **시설 업그레이드** (`Lv.L → L+1`) | 여관/객차 | 이 칸 좌석 `A → B석 (+Δ)` *(5Lv 배수: `★ ×1.5`)* | 구역 총 좌석 `A → B석` |
| **시설 업그레이드** (`Lv.L → L+1`) | 공방 | 구역 톱니 생산 `A → B /분 (+Δ)` *(5Lv 배수: `★ ×1.5`)* | 공방 창고 용량 `A → B (+Δ)` |
| **칸 증설** (`N → N+1칸`) | 연료실 / 여관 / 공방 | 구역 주 산출(연료·총 좌석·톱니) `A → B (+Δ)` | **하중 배율 `×A → ×B (+0.2)`**, 연료 소비 `A → B /분`, 탱크 용량 `A → B`, (공방) 창고 용량 `A → B` |
| **칸 증설** | 기관실 | `기관실 1칸 고정` | — |

- **`InteriorView` 하단 푸터 레이아웃 변경**:
  - 기존 푸터 높이 `82dp` → **`104dp`**로 22dp 확대한다(3.3절에서 게이지 뷰를 숨겨 패널 내부 여유가 확보되므로 단면 뷰포트 가독성 손실이 거의 없다).
  - 각 액션 버튼(`높이 50dp`, 2줄 레이아웃):
    - **1행 (액션·레벨·비용)**: `업그레이드 Lv.4 → Lv.5 ★  (62G, 10톱니)` / `칸 증설 1 → 2칸  (2000G, 300톱니)`
    - **2행 (전후 수치, 상시 표시)**: `좌석 7.0 → 12.0석 (+5.0)` / `총 좌석 16.0 → 20.0석 · 하중 ×1.0 → ×1.2`
  - **특수 상태 표시**:
    - 구간 최대 레벨 도달: 1행 `구간 최대 레벨 (Lv.13/13)`, 2행 `다음 감정 해금 시 상한 확장`
    - 칸 증설 레벨 미달(`Lv < 10`): 1행 `칸 증설 (Lv.10 해금)`, 2행에 예상 변화(`예상 +4.0석 · 하중 +0.2`)를 흐린 색(`TextMuted`)으로 미리 보여 성장 동기를 제공한다.
  - 버튼 위에 마우스를 올리면 4.1절의 `HoverTooltip`으로 **모든 부수 효과(`SecondaryEffects`)**와 **현재 키보드 버프 반영 전후값**을 자세히 띄운다.

### 5.2 Core API 설계 (`TrainSimulation` 읽기 전용 프리뷰)

UI가 공식을 재구현해 `EconomyRules`/`TrainSimulation`과 어긋나는 것을 막기 위해, 전후 수치 계산을 `DesktopRail.Core`의 순수 조회 메서드로 제공한다.

```csharp
// src/DesktopRail.Core/UpgradePreview.cs (신규 DTO)
namespace DesktopRail.Core;

public readonly record struct MetricDelta(
    string MetricId,
    string Label,
    string Unit,
    double Before,
    double After)
{
    public double Delta => After - Before;
}

public sealed record UpgradePreview(
    ZoneType Zone,
    int CarIndex,
    int CurrentLevel,
    int NextLevel,
    int MaxLevel,
    bool IsAtMaxLevel,
    bool CanAfford,
    bool IsMilestoneLevel,
    double CoinCost,
    double GearCost,
    MetricDelta Primary,
    IReadOnlyList<MetricDelta> SecondaryEffects);

public sealed record AddCarPreview(
    ZoneType Zone,
    int CurrentCarCount,
    int NextCarCount,
    int MaxCars,
    bool IsEngineFixed,
    bool IsAtMaxCars,
    bool IsLevelUnlocked,
    bool CanAfford,
    double CoinCost,
    double GearCost,
    MetricDelta Primary,
    IReadOnlyList<MetricDelta> SecondaryEffects);
```

- **`TrainSimulation` 추가 메서드 시그니처**:
  - `public UpgradePreview GetUpgradePreview(ZoneType zone, int carIndex, double zoneBuff = 1.0)`
  - `public AddCarPreview GetAddCarPreview(ZoneType zone, double zoneBuff = 1.0, double engineBuff = 1.0)`
- **계산 무결성 보장 방식**:
  - `GetUpgradePreview`: 시뮬레이션 상태를 변경하지 않고 `EconomyRules.FacilityMultiplier(zone, car.Level)`과 `EconomyRules.FacilityMultiplier(zone, car.Level + 1)`의 차분 `(nextMult - curMult) * car.CrewMultiplier`를 현재 구역 합(`SumZone`)에 더해 `After`를 계산한다. `IsMilestoneLevel`은 `zone is ZoneType.Inn or ZoneType.Workshop && nextLevel % 5 == 0`으로 판정한다. `IsAtMaxLevel == true`일 때는 `NextLevel == CurrentLevel`, `Primary.Before == Primary.After`, 비용 `(0, 0)`으로 안전하게 반환한다.
  - `GetAddCarPreview`: 새 `Lv.1` 칸의 기여분(`FacilityMultiplier(zone, 1) * 1.0 = 1.0`)과 다음 하중 배율(`nextLoad = 1.0 + LoadPerExtraCar * Math.Max(0, nonEngine + 1 - 3)`)을 적용해 주 지표 + 하중 + 연료 소비 + 탱크 용량(+ 공방 창고) 변화를 한 번에 산출한다.
  - 잘못된 `carIndex`는 `ArgumentOutOfRangeException`, `NaN`/음수 `buff`는 `ArgumentOutOfRangeException`으로 방어한다(`Tick`의 L-10 규칙과 일관).

---

## 6. 도감 (Codex)

### 6.1 데이터 스키마 (`game/data/codex_ch0.json`) 및 해금 조건

소녀가 여행 중 마주친 재료와 물건에 대해 남겨 둔 관찰 기록·감상을 다장 확장 가능한 JSON 데이터로 분리한다(`story_ch0.json`과 동일한 `game/data/codex_ch{N}.json` 패턴).

```json
{
  "schemaVersion": 1,
  "chapterId": "ch0",
  "section": 0,
  "entries": [
    {
      "id": "codex_mat_joy_spark",
      "category": "material",
      "name": "태엽 불꽃",
      "subtitle": "감정 재료 · 0구간",
      "iconKey": "mat_joy_spark",
      "order": 1,
      "unlockCondition": {
        "type": "hasMaterial",
        "targetId": "mat_joy_spark"
      },
      "unlockHint": "황혼의 구름 고가선의 첫 번째 승객 사연을 마치면 기록됩니다.",
      "relatedStoryId": "ch0_story_1",
      "relatedPassenger": "베르너 (회중시계 수리공)",
      "summary": "TODO(대본)",
      "girlNote": "TODO(대본)"
    }
  ]
}
```

- **지원하는 해금 조건 타입 (`CodexUnlockConditionType`)**:
  - `hasMaterial`: `StoryEngine.CollectedMaterials.Contains(targetId)`
  - `completedStory`: `StoryEngine.CompletedStoryIds.Contains(targetId)`
  - `firedEvent`: `StoryEngine.FiredEventIds.Contains(targetId)`
  - `hasFlag`: `StoryEngine.Flags.Contains(targetId)`
  - `unlockedEmotion`: `StoryEngine.UnlockedEmotionIds.Contains(targetId)`
- **교차 검증 규칙 (`CodexLoader.Validate`)**:
  - 모든 `entry.id`의 전역 유일성, `category` 유효값(`material` | `artifact`), `unlockCondition.targetId`가 로드된 `StoryChapterData`의 실제 재료·사연·이벤트·플래그·감정 ID와 일치하는지 시작 시 및 xUnit 테스트에서 검증한다.
  - 이유: `story_ch0.json` ID가 바뀌었을 때 도감 항목이 영구 잠금되는 고아 버그를 테스트 단계에서 즉시 잡기 위함이다.

### 6.2 0구간 항목 목록 (총 9종: 재료 4 + 물건 5)

`game/data/story_ch0.json`에 등장하는 감정 재료 4종과 핵심 서사 물건 5종을 기준으로 구성한다. **소녀의 감상문(`girlNote`)과 항목 요약(`summary`)은 `AGENTS.md` 대본 작성 규칙에 따라 `"TODO(대본)"`으로 비워 두고 별도의 Gemini 대본 작업으로 채운다.**

| # | 항목 ID | 분류 | 표시명 | `iconKey` (임시 그림) | 해금 조건 (`type` : `targetId`) | 출처 / 비고 |
|---|---|---|---|---|---|---|
| 1 | `codex_art_bunker_key` | `artifact` | 고철 열차의 시동 열쇠 | `art_bunker_key` | `hasFlag` : `opening_done` | 오프닝 완료 직후 해금 — 게임 시작 직후 도감 탭을 열어도 빈 화면이 아닌 1개 항목을 바로 체험 가능 |
| 2 | `codex_mat_joy_spark` | `material` | 태엽 불꽃 | `mat_joy_spark` | `hasMaterial` : `mat_joy_spark` | 사연 1(베르너) 배웅 보상 |
| 3 | `codex_art_pocket_watch` | `artifact` | 베르너의 회중시계 | `art_pocket_watch` | `completedStory` : `ch0_story_1` | 사연 1 핵심 물건(오너 피드백 예시) |
| 4 | `codex_mat_joy_letter` | `material` | 봉인 왁스 조각 | `mat_joy_letter` | `hasMaterial` : `mat_joy_letter` | 사연 2(클라라) 배웅 보상 |
| 5 | `codex_art_mail_bundle` | `artifact` | 미배달 우편 꾸러미 | `art_mail_bundle` | `completedStory` : `ch0_story_2` | 사연 2 핵심 물건 |
| 6 | `codex_mat_joy_melody` | `material` | 오르골 빗살 | `mat_joy_melody` | `hasMaterial` : `mat_joy_melody` | 사연 3(미노) 배웅 보상 |
| 7 | `codex_art_music_box` | `artifact` | 미노의 작은 오르골 | `art_music_box` | `completedStory` : `ch0_story_3` | 사연 3 핵심 물건 |
| 8 | `codex_mat_joy_candle` | `material` | 밀랍 초 조각 | `mat_joy_candle` | `hasMaterial` : `mat_joy_candle` | 사연 4(마르타) 배웅 보상 |
| 9 | `codex_art_birthday_cake` | `artifact` | 마르타의 생일 케이크 | `art_birthday_cake` | `completedStory` : `ch0_story_4` | 사연 4 핵심 물건 |

- **9종으로 구성한 이유**: 4×2(8칸) 페이지 그리드에서 자연스럽게 2페이지(1페이지 8칸 + 2페이지 1칸)가 만들어져, 0구간 프로토타입 범위 안에서 페이지 전환 UX까지 실전 검증할 수 있다.

### 6.3 페이지 + 그리드 UI 및 상세 보기 (`game/CodexView.cs`)

```text
┌───────────────────────────────────────────────────────────────────────────────────────────────┐
│ 도감 수집 3 / 9    [전체 (9)] [재료 (4)] [물건 (5)]                    [◀ 이전]  1 / 2  [다음 ▶] │  ← 상단 컨트롤 바 (30dp)
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐                      │
│  │  [아이콘] ●  │  │  [아이콘]    │  │  [실루엣 ?]  │  │  [실루엣 ?]  │                      │
│  │ 시동 열쇠    │  │ 태엽 불꽃    │  │    ???       │  │    ???       │                      │
│  │ 물건 · 0구간 │  │ 재료 · 0구간 │  │ 사연 1 완료  │  │ 사연 2 완료  │                      │
│  └──────────────┘  └──────────────┘  └──────────────┘  └──────────────┘                      │
│  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐                      │
│  │  [실루엣 ?]  │  │  [실루엣 ?]  │  │  [실루엣 ?]  │  │  [실루엣 ?]  │                      │
│  │    ???       │  │    ???       │  │    ???       │  │    ???       │                      │
│  └──────────────┘  └──────────────┘  └──────────────┘  └──────────────┘                      │
└───────────────────────────────────────────────────────────────────────────────────────────────┘
```

- **그리드 & 페이지 전환**:
  - 상단 컨트롤 바: 수집률(`해금 / 전체`), 카테고리 필터 3종(`전체`, `재료`, `물건`), 페이지 이동 `[◀ 이전]  {page}/{totalPages}  [다음 ▶]`.
  - 본문 그리드: 한 페이지당 **4열 × 2행 = 8카드** 배치(패널 폭이 `560dp` 미만인 좁은 화면에서는 3열 × 2행 = 6카드로 반응형 축소). 마우스 휠 업/다운으로도 페이지 전환 지원.
  - 카드 상태:
    - **해금됨**: 임시 아이콘(`48×48dp`), 항목명, 분류 태그(`재료` / `물건`), 아직 열어 보지 않은 항목은 우측 상단 주황 점(`UiStyle.UnreadDot`).
    - **미해금(잠김)**: 어두운 실루엣 아이콘(`?`), 이름 `???`, 하단에 짧은 해금 힌트 1줄(`unlockHint`). 클릭 시 상세 보기는 열리지 않고 잠금 힌트를 강조 표시한다.
- **항목 클릭 시 상세 보기 (아이콘 확대 + 감상문)**:
  - 해금된 카드를 클릭하면 `CodexCatalog.MarkViewed(entry.Id)`를 호출해 미확인 점을 지우고, `contentRect` 전체 위에 **상세 보기 카드(인라인 오버레이)**를 표시한다.
  - 좌측(폭 38%): **아이콘 확대 프레임(`128×128dp` 이상, 그리드 대비 약 2.7× 확대)** + 분류/구간 배지 + 관련 승객/사연 태그.
  - 우측(폭 62%): 항목 제목, 요약(`summary`), 구분선, **"태엽 소녀의 기록"** 헤더 + 스크롤 가능한 감상문 본문(`girlNote`, 현재 `"TODO(대본)"` 플레이스홀더 문구 안내).
  - 하단 우측: `[◀ 이전 항목]`, `[다음 항목 ▶]`(해금된 항목 간 빠른 탐색), `[목록으로 (ESC / 닫기)]` 버튼. 닫으면 원래 보던 페이지·필터로 즉시 복귀한다.
- **임시 아이콘 구조 (`game/CodexIconDrawer.cs`)**:
  - `DrawIcon(CanvasItem canvas, Rect2 rect, string iconKey, bool locked, float scale)` 단일 진입점으로 분리한다.
  - 1차 구현은 `iconKey`별 스팀펑크 벡터 도형(황동 열쇠, 주황 불꽃 톱니, 회중시계 다이얼+바늘, 붉은 왁스 봉인, 묶인 편지, 황동 오르골 빗살, 작은 오르골 상자, 밀랍 초+불꽃, 촛불 얹은 작은 케이크)을 `CanvasItem`으로 직접 그린다.
  - 추후 도트 스프라이트 시트/아이콘 PNG가 완성되면 `CodexIconDrawer` 내부에서 `res://assets/icons/{iconKey}.png` 존재 시 `DrawTextureRect`로 교체하고 없을 때만 프로시저럴 폴백하도록 설계해 호출부(`CodexView`) 변경을 0으로 만든다.

### 6.4 저장 (Phase 3D) 연결

- **해금 상태는 파생 계산(Derived State)**:
  - 도감 항목의 해금 여부는 별도 `UnlockedCodexIds` 배열에 중복 저장하지 않고, **`CodexCatalog.IsUnlocked(entry, StoryEngine)`**가 `StoryEngine`의 기존 영속 상태(`CollectedMaterials`, `CompletedStoryIds`, `FiredEventIds`, `Flags`, `UnlockedEmotionIds`)로부터 매번 결정론적으로 계산한다.
  - 이유: 세이브 데이터 이중 관리에 따른 불일치(재료는 있는데 도감은 잠김 등)를 원천 차단하고, 추후 `codex_ch0.json`에 새 물건이 추가되어도 기존 세이브 파일 마이그레이션 없이 즉시 해금된다.
- **읽음(미확인 점 제거) 상태만 영속화**:
  - `StoryStateSnapshot` (`src/DesktopRail.Core/Snapshots.cs:76`)에 **`public List<string> ViewedCodexIds { get; init; } = new();`** 1개 필드만 추가한다.
  - `SnapshotJson.Sanitize`에서 공백 제거·중복 제거·정렬해 저장하고, 기존 세이브 JSON에 해당 키가 없으면 빈 리스트로 복원된다(`SchemaVersion = 1` 유지, 하위 호환 100% 보존).
  - 사용자가 도감 항목 상세를 열어 `MarkViewed(id)`가 호출되면 `StoryEngine`의 `StateMutated` 이벤트를 발생시켜 `GameSession.IsDirty = true`로 자동 저장 주기에 자연스럽게 편입된다.

---

## 7. Core API 변경 목록 및 xUnit 테스트 계획 (전체 범위)

### 7.1 Core API 변경 목록 (`src/DesktopRail.Core`)

기존 공개 시그니처와 동작은 모두 불변으로 유지해 기존 **92개 xUnit 테스트가 수정 없이 통과**하도록 보장한다.

| 파일 | 변경 구분 | 추가·변경 API 요약 |
|---|---|---|
| `src/DesktopRail.Core/UpgradePreview.cs` | 신규 | `MetricDelta(MetricId, Label, Unit, Before, After)` + `Delta`, `UpgradePreview`, `AddCarPreview` 불변 레코드 |
| `src/DesktopRail.Core/TrainSimulation.cs` | 확장 | `GetUpgradePreview(ZoneType, int, double = 1.0)`, `GetAddCarPreview(ZoneType, double = 1.0, double = 1.0)`<br>**(2/2)** `bool IsEventHoldActive`, `EnterEventHold()`, `ReleaseEventHold()`, `ToggleStay()`(홀드 중 예약만 토글), `DebugSetLegProgressRatio(double)` |
| `src/DesktopRail.Core/Codex/CodexModels.cs` | 신규 | `CodexCategory { Material, Artifact }`, `CodexUnlockConditionType { HasMaterial, CompletedStory, FiredEvent, HasFlag, UnlockedEmotion }`, `CodexUnlockCondition`, `CodexEntryDef`, `CodexChapterData` |
| `src/DesktopRail.Core/Codex/CodexLoader.cs` | 신규 | `LoadFromJson(string json)`, `Validate(IReadOnlyList<CodexChapterData>, IReadOnlyList<StoryChapterData>)` |
| `src/DesktopRail.Core/Codex/CodexCatalog.cs` | 신규 | `Entries`, `IsUnlocked(string id, StoryEngine story)`, `IsUnread(string id, StoryEngine story)`, `CountUnlocked(StoryEngine)`, `CountUnread(StoryEngine)`, `GetFiltered(CodexCategory? category)` |
| `src/DesktopRail.Core/Story/StoryEngine.cs` | 확장 | `IReadOnlySet<string> ViewedCodexIds`, `bool MarkCodexViewed(string entryId)`(신규 마킹 시 `StateMutated` 발행), 스냅샷 `ViewedCodexIds`<br>**(2/2)** `StationArrivalNarrativeResult` 반환(`OnStationArrived`), `TrackStationHoldEntries(...)` / `ClearStationHoldEntries()`, `event Action? StationHoldEntriesCleared`, `HasActiveStationHoldEntries` |
| `src/DesktopRail.Core/Snapshots.cs` | 확장 | `StoryStateSnapshot.ViewedCodexIds` (`List<string>`, 기본 빈 리스트, `SchemaVersion = 1` 유지), `SnapshotJson.Sanitize` 정규화 |
| `src/DesktopRail.Core/GameSession.cs` | 확장 | 선택적 `CodexCatalog? codex = null` + `public CodexCatalog Codex { get; }`<br>**(2/2)** `public bool AutoHoldOnEventStation { get; set; } = false;`(기본 `false`로 기존 헤드리스 테스트 보호), `SetAway(true)`/`EnterOffline()` 시 이벤트 홀드 자동 해제, 디버그 점프 헬퍼(`DebugJumpToNextStation`, `DebugJumpToNextStoryStop`, `DebugAdvanceElapsed`, `DebugTriggerFuelStall`, `DebugJumpToSectionClimaxReady`) |

### 7.2 xUnit 테스트 계획 (`tests/DesktopRail.Core.Tests`)

| 테스트 파일 | 테스트 케이스 | 검증 내용 |
|---|---|---|
| `UpgradePreviewTests.cs` | `UpgradePreview_AllFourZones_MatchesActualPostUpgradeValues` | 4개 구역 각각 `GetUpgradePreview`의 `After`가 실제 `TryUpgrade` 직후 `TrainSimulation` 측정값과 `1e-9` 이내 일치(공식 불일치 방지) |
| `UpgradePreviewTests.cs` | `UpgradePreview_InnAndWorkshop_FlagsMilestoneAtLevel5` | Lv.4→5 시 `IsMilestoneLevel == true` 및 `×1.5` 도약 수치 반영 확인 |
| `UpgradePreviewTests.cs` | `UpgradePreview_Engine_IncludesFuelBurnAndRestartThresholdDelta` | 기관실 업그레이드 시 `Primary`(속도) 외 `SecondaryEffects`에 연료 소비·재출발 기준 증가 포함 확인 |
| `UpgradePreviewTests.cs` | `UpgradePreview_Workshop_IncludesGearStorageCapacityDelta` | 공방 업그레이드 시 `SecondaryEffects`에 창고 용량(24h분) 증가 포함 확인 |
| `UpgradePreviewTests.cs` | `UpgradePreview_WithCrewAndBuff_AppliesBothCorrectly` | 승무원 배치 + `zoneBuff = 1.3` 인자 전달 시 기본치/버프 반영치 정확성 검증 |
| `UpgradePreviewTests.cs` | `UpgradePreview_AtMaxLevel_ReturnsZeroCostAndNoDelta` | 구간 최대 레벨 도달 시 `IsAtMaxLevel == true`, `Before == After`, 비용 `(0, 0)` 반환 |
| `UpgradePreviewTests.cs` | `UpgradePreview_DoesNotMutateSimulationState` | 프리뷰 호출 전후 `Coins`, `Gears`, `Level`, `ElapsedSeconds` 무변경 검증 |
| `UpgradePreviewTests.cs` | `UpgradePreview_InvalidCarIndexOrBuff_Throws` | 범위 밖 `carIndex`, `NaN`/음수 `buff`에 `ArgumentOutOfRangeException` 발생 |
| `UpgradePreviewTests.cs` | `AddCarPreview_NonEngine_MatchesActualPostAddCarAndLoadDelta` | 연료실·여관·공방 칸 증설 프리뷰의 주 산출·`LoadMultiplier(+0.2)`·`FuelBurnPerMin`·`TankCapacity`가 실제 `TryAddCar` 후 값과 일치 |
| `UpgradePreviewTests.cs` | `AddCarPreview_Engine_MarksEngineFixed` | 기관실에 대해 `IsEngineFixed == true`, `CanAfford == false` 반환 |
| `UpgradePreviewTests.cs` | `AddCarPreview_BeforeUnlockLevel_StillProvidesExpectedDeltas` | Lv.10 미만일 때 `IsLevelUnlocked == false`이지만 예상 증감(`Primary`, 하중)을 정상 계산해 UI 미리보기 지원 |
| `CodexTests.cs` | `CodexCh0Json_LoadsAndPassesCrossValidationWithStoryCh0` | 실제 `game/data/codex_ch0.json`과 `game/data/story_ch0.json` 교차 검증 통과, 항목 9종(재료 4 + 물건 5) 확인 |
| `CodexTests.cs` | `CodexLoader_UnknownTargetIdOrDuplicateId_FailsValidation` | 존재하지 않는 `targetId`·중복 `id`·잘못된 `category`에 검증 실패 확인 |
| `CodexTests.cs` | `CodexCatalog_DerivedUnlock_TracksOpeningAndAllFourStories` | 오프닝(`opening_done`) → 사연 1~4 순차 완료 시 0→1→3→5→7→9종으로 파생 해금이 정확히 증가 |
| `CodexTests.cs` | `CodexCatalog_MarkViewed_UpdatesUnreadCountAndSetsSessionDirty` | 해금 직후 `CountUnread` 증가 → `MarkCodexViewed` 호출 시 0 감소 + `GameSession.IsDirty == true`, 중복 호출 시 `false` |
| `CodexTests.cs` | `SnapshotJson_ViewedCodexIds_RoundTripsAndBackwardsCompatible` | `ViewedCodexIds` 저장/복원 라운드트립 및 `ViewedCodexIds` 키가 없는 구 `SchemaVersion=1` JSON 역직렬화 하위 호환 검증 |
| `EventStationHoldTests.cs` | `EventStation_EntersHoldAndAutoDepartsAfterDialogueConsumed` | `AutoHoldOnEventStation = true`에서 사연 역 도착 시 `StayingAtStation` + `IsEventHoldActive == true` 진입, `AcknowledgeBubble` 완료 시 `Running` 자동 출발 |
| `EventStationHoldTests.cs` | `EventStation_ToggleStayDuringDialogue_KeepsStayingAfterDialogueEnds` | 대화 중 `ToggleStay()` 호출 시 즉시 출발하지 않고 `StayOnNextStation = true`만 예약, 대화 종료 후에도 `StayingAtStation` 유지 |
| `EventStationHoldTests.cs` | `AmbientStation_DoesNotTriggerEventHold` | 일반 앰비언트 역 도착 시 `DockedAtStation`(60초) 유지, `IsEventHoldActive == false` 확인 |
| `EventStationHoldTests.cs` | `AwayOrOfflineOrSnapshotRestore_NeverDeadlocksEventHold` | `IsAway == true` 미발동, 홀드 중 `SetAway(true)`/`EnterOffline()` 해제, `FromSnapshot` 복원 시 `IsEventHoldActive == false` 초기화 검증 |
| `EventStationHoldTests.cs` | `EventHoldDisabledByDefault_PreservesHeadlessMultiStopAdvance` | 기본 `AutoHoldOnEventStation == false`에서 말풍선 미소비 상태의 다중 정차 진행이 기존과 동일하게 동작 |
| `DebugShortcutTests.cs` | `DebugJumpToNextStation_ArrivesCleanlyWithArrivalSettlement` | 주행·정차·정지 상태에서 `DebugJumpToNextStation` 호출 시 `TotalStops + 1`, 운임 정산·스토리 평가 정상 동작 |
| `DebugShortcutTests.cs` | `DebugJumpToNextStoryStop_SkipsAmbientAndHoldsAtStoryStation` | 일반 정차를 건너뛰어 다음 핵심 사연/전조 정차까지 진행 후 목표 역에서만 `IsEventHoldActive == true` 유지 |
| `DebugShortcutTests.cs` | `DebugTriggerFuelStall_FiresFirstStallTutorialCutscene` | `DebugTriggerFuelStall` 호출 시 `StalledOutOfFuel` 전환 및 `ch0_first_stall_tutorial` 강제 컷신 큐잉 확인 |
| `DebugShortcutTests.cs` | `DebugJumpToSectionClimaxReady_ReachesStop28WithAllMaterialsAndCodex` | 0구간 사연 4 완료(28정차) 도달 시 감정 재료 4/4·도감 9/9 해금·조율 가능 상태 확인 |

- **회귀 검증 기준**: 구현 완료 시 `dotnet test DesktopRail.slnx` 실행 결과 기존 92개 + 신규 25개(1/2 16개 + 2/2 9개) = **총 117개 테스트 전량 통과(경고 0·오류 0)** 및 `dotnet build game/DesktopRail.Game.csproj` 성공.

---

## 8. 구현 순서 (전체 범위)

Core 계약과 데이터 무결성을 먼저 테스트로 잠근 뒤, 테스트 단축 도구를 초기에 붙여 이후 UI 개편·도감·정차 연출·강제 머무름을 수십 초 단위로 빠르게 검증할 수 있게 순서를 배치한다.

| 단계 | 작업 내용 | 주요 파일 | 단계 검증 |
|---|---|---|---|
| **Step 1** | Core 업그레이드·칸 증설 프리뷰 API 구현 + 단위 테스트 | `UpgradePreview.cs`, `TrainSimulation.cs`, `UpgradePreviewTests.cs` | `dotnet test` (92 + 11 = 103개 통과) |
| **Step 2** | Core 도감 모델·로더·파생 해금 카탈로그 + `ViewedCodexIds` 스냅샷 + `game/data/codex_ch0.json`(감상문 `"TODO(대본)"`) + 교차 검증 테스트 | `Codex/*`, `StoryEngine.cs`, `Snapshots.cs`, `GameSession.cs`, `game/data/codex_ch0.json`, `CodexTests.cs` | `dotnet test` (총 108개 통과) |
| **Step 3** | Core 이벤트 정류장 강제 머무름(`IsEventHoldActive`, `AutoHoldOnEventStation`, `StationArrivalNarrativeResult`) + Core 디버그 점프 헬퍼 + 단위 테스트 | `TrainSimulation.cs`, `StoryEngine.cs`, `GameSession.cs`, `EventStationHoldTests.cs`, `DebugShortcutTests.cs` | `dotnet test` (총 117개 통과, 기존 92개 무수정) |
| **Step 4** | 테스트 단축(`run.cmd story`, `--dev-story`, `--dev-speed`, `--no-save`, `[DEV]` 팝업/우클릭 메뉴) 연결 | `run.cmd`, `Main.cs` | `dotnet build` + `.\run.cmd story`로 40×·92% 이동·다음 역·다음 사연·+1h·자원 지급·연료 정지 동작 확인 |
| **Step 5** | 확장 뷰 크롬 개편(5탭 + 우측 `[머무르기]`/`[외부 뷰]`/`[∨]`) + 외부 주행 버그 수정 + 게이지 뷰 숨김(43% 높이) + 공통 상태 스트립 + 알림 배지 재배치 + `AutoHoldOnEventStation = true` 연동 | `Main.cs`, `InteriorView.cs`, `JournalView.cs`, `CrewView.cs` | `dotnet build` + `.\run.cmd story`로 외부 뷰 탭 잔류 0건, 높이 축소, 이벤트 역 강제 머무름·버튼 연동 확인 |
| **Step 6** | 공통 호버 툴팁(`HoverTooltip`) + 설명 데이터(`ui_glossary.json`, `UiGlossary.cs`) + `자원 효율` 탭(`ResourceView`) + `InteriorView` 구역 설명 호버 및 Before/After 푸터 적용 | `HoverTooltip.cs`, `UiGlossary.cs`, `game/data/ui_glossary.json`, `ResourceView.cs`, `InteriorView.cs`, `Main.cs` | `dotnet build` + `.\run.cmd story`로 4구역 Before/After·호버 툴팁 경계 클램핑 확인 |
| **Step 7** | `도감` 탭(`CodexView`) + 임시 프로시저럴 아이콘(`CodexIconDrawer`) + `ExteriorView` 2단계 정차 연출(`BrakeStartX` 선형 접근 → 도착 시 `EaseOutCubic` 감속 + 말풍선 호흡) 구현 | `CodexView.cs`, `CodexIconDrawer.cs`, `ExteriorView.cs`, `Main.cs` | `dotnet test` + `dotnet build` + `.\run.cmd story`로 도감 9종 해금·확대 상세 및 `1×`/`40×` 정차 연출 확인 |
| **Step 8** | 별도 Gemini 대본 작업으로 `codex_ch0.json`의 `"TODO(대본)"` 감상문·요약 채우기 *(Step 3~7 구현과 독립 병렬 가능)* | `game/data/codex_ch0.json` | `CodexTests` 재실행 + 오너 톤 검수 |

---

## 9. 열린 결정

구현 착수 전 오너 확인 또는 교차 검토에서 최종 확정할 설계 선택지다. 각 항목에 권장안과 이유를 병기한다.

| 번호 | 결정 항목 | 선택지 | 권장안 및 이유 |
|---|---|---|---|
| **D1** | 도감의 탭 배치 위치 | A. 독립 5번째 탭 (`구역 상세 \| 일지 \| 승무원 \| 자원 효율 \| 도감`)<br>B. `일지` 탭 내부 하위 탭(`대사 기록 \| 도감`) | **권장: A (독립 5번째 탭)** — 이유: 일지(시간순 리스트+대화 본문)와 도감(페이지+그리드+아이콘 확대)은 탐색 패턴이 다르고, 오너 원문에도 "도감 형식으로 보여주는 탭을 추가"로 명시되어 있으며, 920dp 헤더에 5탭+우측 3버튼이 겹침 없이 수용된다. |
| **D2** | 게이지 뷰 숨김 시 패널 확장 창 높이 비율 | A. `43%` (최소 `360dp`)<br>B. `40%` (최소 `340dp`)<br>C. `45%` (최소 `380dp`) | **권장: A (`43%`, 최소 `360dp`)** — 이유: 1080p 기준 기존 패널 가용 높이(`~452px`)를 거의 그대로(`~446px`) 보존하면서, 숨겨진 하단 게이지 뷰 높이(`~130px`, 화면 12%p)만큼만 깔끔하게 줄어든다. |
| **D3** | 업그레이드 Before/After의 키보드 버프 반영 기준 | A. 상시 표시는 기본치(`buff = 1.0`, 승무원 포함) + 호버 툴팁에 버프 반영치 병기<br>B. 상시 표시에 현재 키보드 버프를 직접 반영 | **권장: A (기본치 상시 표시 + 호버 시 버프 반영 병기)** — 이유: 키보드 버프(`×1.00~×1.50`)는 타이핑에 따라 매초 변동하므로 버튼 안 수치가 계속 출렁이면 전후 비교가 어려워진다. |
| **D4** | 0구간 도감 오프닝 항목(`고철 열차의 시동 열쇠`) 포함 여부 | A. 포함 (총 9종: 재료 4 + 물건 5)<br>B. 미포함 (총 8종: 재료 4 + 사연 물건 4) | **권장: A (포함, 총 9종)** — 이유: 첫 사연 완료(4정차) 이전에도 오프닝 직후 도감 탭을 열면 빈 화면이 아닌 1개 항목을 바로 눌러 아이콘 확대·상세 보기를 체험할 수 있고, 4×2(8칸) 그리드에서 2페이지 전환 UX도 0구간만으로 즉시 검증된다. |
| **D5** | 자원·구역 설명 문구 저장 방식 | A. `game/data/ui_glossary.json` 분리 + C# 기본 폴백<br>B. `game/UiDescriptions.cs` C# 상수 하드코딩 | **권장: A (JSON 분리 + C# 폴백)** — 이유: 이미 `game/data/*.json` 파이프라인과 Export 포함 규칙이 확립되어 있어 재컴파일 없이 문구 튜닝·다국어 확장이 가능하고, C# 폴백으로 로드 실패 시에도 세이브 안전 모드를 건드리지 않는다. |
| **D6** | 컷신 재생 중 하단 게이지 뷰 유지 여부 | A. 컷신은 기존 55% 레이아웃 그대로 유지(패널형 5탭만 숨김)<br>B. 컷신 재생 중에도 게이지 뷰 숨김 | **권장: A (컷신 기존 유지)** — 이유: 컷신 오버레이는 Phase 3B 교차 검토까지 마친 레이아웃이므로 개편의 회귀 위험을 최소화한다. |
| **D7** | 정차 연출 승강장 가시화 구간 및 말풍선 호흡 지연 | A. `0.75→1.0` 선형 접근 + 내부 도착 시 `2.8초` 감속(배속 축소) + 말풍선 `u >= 0.75` 지연<br>B. `0.85→1.0` 선형 접근 + 말풍선 즉시 표시 | **권장: A (`0.75→1.0` + 말풍선 `u >= 0.75` 지연)** — 이유: 승강장이 너무 오래 화면에 떠 있지 않으면서도 일정 속도로 다가오는 예고감을 주고, 열차가 완전히 멈춰 설 즈음 대화가 시작돼 몰입감이 자연스럽다. |
| **D8** | 이벤트 강제 머무름 대화 종료 후 출발 시점 | A. `StayOnNextStation == false`면 대화 종료 즉시 `Running` 출발<br>B. 기본 정차 `DwellSeconds(60s)` 잔여분을 채운 뒤 출발 | **권장: A (대화 종료 즉시 출발)** — 이유: 대화가 끝났는데 빈 화면으로 40~50초를 더 기다리면 지루하게 느껴지며, 0구간 전체 플레이타임 편차는 -3.2%로 허용 오차 내다. |
| **D9** | 이벤트 강제 머무름 중 강제 출발 경로 | A. `[머무르기]` 버튼은 대화 후 머무름 예약만 토글, 우클릭 메뉴 `즉시 출발`을 비상 경로로 유지<br>B. `[머무르기]` 버튼 클릭 시 대화 무시하고 즉시 출발 | **권장: A (`[머무르기]`는 예약 토글 + 우클릭 비상 출발)** — 이유: 대화 중 머무름 예약 의도로 버튼을 눌렀을 때 대화가 끊기는 오조작을 막으면서도 원할 때 떠날 수단을 보존한다. |
| **D10** | `.\run.cmd story` 초기 자원 지급량 | A. `3,000G / 200톱니` (`PHASE3_TECH.md` 4.2절 기준) + `[DEV]` `+5,000G/+500톱니` 버튼<br>B. `fast`와 동일하게 처음부터 `50,000G / 5,000톱니` | **권장: A (`3,000G / 200톱니` + 디버그 지급 버튼)** — 이유: 초반 업그레이드·승무원 배치·감정 조율(120톱니) 체감을 해치지 않으면서도 다량 자원이 필요할 때 1클릭으로 즉시 보충할 수 있다. |

---

## 10. 정차 연출 (피드백 8번)

### 10.1 현재 동작의 한계 (`game/ExteriorView.cs`)

현재 `ExteriorView`는 `sim.LegProgressRatio >= 0.60`부터 `SmoothOut`으로 정류장을 `viewport.End.X + 40dp → centerStationX`까지 끌어당기고(`ExteriorView.cs:257-264`), `LegProgressRatio > 0.90`에서 속도를 미리 줄이다가(`ExteriorView.cs:71-75`) `ArriveAtStation()` 순간 `centerStationX`에 멈춘다.

- 1× 정상 속도(1역 ≈ 15분)에서는 60%~100% 구간이 **약 6분(360초)**에 달해 승강장이 화면 우측에 뜬 채 아주 느리게 기어오며, 반대로 20×·40× 고속 배속에서는 감속 구간이 너무 짧아 정류장이 중앙에 갑자기 달라붙어 보인다.
- 오너 피드백 방향: **멀리 있는 정류장은 "정차 연출 시작 거리"까지 일정한 속도로 가까워지다가, 내부 거리가 도착한 시점에(화면상 아직 먼 위치에서) 기차가 승강장에 스윽 감속해 멈추는 연출을 보여주기식으로 재생한다.**

### 10.2 내부 거리 ↔ 화면 표시 거리 2단계 매핑

Core 시뮬레이션과 시각 프레젠테이션을 명확히 분리한다.

```text
[주행 중: 0.0 <= LegProgressRatio < 1.0]
  ├── 0.00 ~ 0.75 : 승강장은 화면 밖(원거리), 선로 우측 이정표/진행 표시가 일정 속도로 감소
  └── 0.75 ~ 1.00 : 승강장이 화면 우측 끝(viewport.End.X + 20dp) → 정차 연출 시작 위치(BrakeStartX)까지
                    선형(일정 속도, t = (ratio - 0.75) / 0.25)으로 접근
                    ※ LegProgressRatio == 1.0 도달 순간에도 승강장은 아직 열차 앞쪽 BrakeStartX에 위치

[내부 도착 순간: TotalStops 증가 (ArriveAtStation 발생)]
  └── ExteriorView 시각 상태 = BrakingToStop 진입 (고정 실시간 연출)
        • 정류장 위치: 직전 표시 X(기본 BrakeStartX) → centerStationX 로 EaseOutCubic 스윽 감속 안착
        • 열차·배경·바퀴·증기: _speedFactor 1.0 → 0.0 동기 감속
        • 완료 후: DockedAtStation / StayingAtStation 동안 centerStationX에 완전 정지
```

- **정차 연출 시작 위치 (`BrakeStartX`)**:
  - `BrakeStartX = MathF.Min(viewport.End.X - 72f * scale, centerStationX + 280f * scale)` (단, 좁은 창에서도 최소 `centerStationX + 120f * scale` 확보).
  - 주행 중 `0.75 <= LegProgressRatio < 1.0` 구간에서는 감속 없이(`_speedFactor = 1.0` 유지) 선형 보간으로 일정하게 가까워지므로, 도착 직전에 기차가 먼저 굼떠지는 위화감이 사라지고 내부 도착 순간부터 스윽 멈추는 감속이 또렷하게 드러난다.
- **연출 재생 시간 (`EffectiveBrakeDurationSec`)**:
  - **1× 정상 속도**: 실시간 **`2.8초`** (`visualDt` 기준, Core 배속과 분리).
  - **고속 배속 (`speedScale > 1`)**: 40× 배속에서는 일반 정차 `DwellSeconds = 60s`가 실시간 `1.5초` 만에 끝나므로, 일반 정차 역에서는 연출이 정차 시간 안에 끝나도록 `Math.Clamp((float)(EconomyRules.DwellSeconds / speedScale) * 0.60f, 0.35f, 2.8f)`로 자동 비례 축소한다(20× → `1.8초`, 40× → `0.9초`). 단, **강제 머무름·사용자 머무름(`StayingAtStation`) 역**은 정차가 즉시 끝나지 않으므로 고속 배속에서도 최소 **`1.4초`**를 보장해 감속 연출이 잘리지 않게 한다.
  - 곡선: `u = clamp(brakeElapsed / effectiveBrakeSec, 0, 1)`, `eased = 1 - (1 - u)^3` (`EaseOutCubic`). `_speedFactor = (1 - u)^2`로 선로 스크롤·바퀴 회전·증기 분출이 정류장 안착과 정확히 같은 프레임에 0에 수렴한다.

### 10.3 Core 시간 · 말풍선 · 엣지 케이스 처리

- **Core 정산 시점 불변 원칙**:
  - `TrainSimulation.ArriveAtStation()`의 운임·초과연료 정산, `SectionStops++`, `DwellRemainingSeconds = 60s` 시작, `StoryEngine.OnStationArrived()` 호출 시점은 **일절 지연하거나 바꾸지 않는다**.
  - 이유: `tools/economy_sim.py`와 GDD 4.4.11 표, 기존 92개 xUnit 테스트의 수학적 동치성을 그대로 유지하고, 창이 접힘(`Collapsed`)·오프라인·헤드리스 상태여도 경제 진행이 시각 연출에 종속되지 않게 하기 위함이다.
- **말풍선 시작 타이밍 조율 (`Main.cs` / `DialogueBubble`)**:
  - 역 도착 직후 생성된 말풍선은 `ExteriorView.IsBrakingToStop`이 `u < 0.75`인 초반 감속 동안만 표시를 잠시 보류하고(`canShowBubble` 조건), 열차가 승강장에 거의 안착한 `u >= 0.75`부터 떠오르게 한다(접힘 중에는 기존대로 보류). 이유: 기차가 역에 스윽 멈추면서 대화가 시작되는 자연스러운 호흡을 만들기 위함이며, `StoryEngine`의 비파괴 큐 구조상 대사 유실은 0건이다.
- **엣지 케이스 규칙**:
  - **오프라인 복귀 / 세이브 로드 / 큰 `dt`로 1프레임에 2역 이상 통과 (`deltaStops > 1`)**: 누적 연출을 재생하지 않고 현재 Core 상태(`Docked`/`Staying`이면 `centerStationX` 즉시 정지, `Running`이면 주행 중 위치)로 즉시 스냅한다.
  - **접힘(`Collapsed`) → 펼침 전환**: 접혀 있는 동안 지난 도착은 연출하지 않고 현재 상태로 스냅한다.
  - **연료 부족 정지(`StalledOutOfFuel`)**: 역 도착이 아니므로 정차 연출을 트리거하지 않고 기존 관성 감속(`_speedFactor → 0`)으로 선로 위에 정지한다.
  - **디버그 점프(`다음 역 즉시 도착`)**: `deltaStops == 1`이므로 `BrakeStartX → centerStationX` 스윽 정차 연출이 정상 재생되어, 개발 중에도 정차 연출을 1클릭으로 즉시 검증할 수 있다.


---

## 11. 이벤트 정류장 강제 머무름 (피드백 9번)

### 11.1 판단 기준: 어떤 정류장이 "대화가 있는 정류장"인가

`StoryEngine.OnStationArrived()`(`StoryEngine.cs:270-288`)는 정류장 도착 시 ① 핵심 승객 사연(`PassengerStory`), ② 정차 트리거 스토리 이벤트(`OnStationArrival` — 전조·승무원 합류·컷신), ③ 일반 앰비언트 대사(`Ambient`) 세 갈래를 평가한다.

- **강제 머무름 대상**: **① 핵심 승객 사연 단계가 진행되었거나 ② 정차 스토리 이벤트(`OnStationArrival`)가 1건 이상 발동한 정류장**으로 한정한다.
- **제외 대상**:
  - **일반 앰비언트(`Ambient`) 정차**: 모든 일반 정차마다 발동하므로 여기까지 강제 머무름을 걸면 방치 자동 순환(GDD 4.2)이 무너진다.
  - **부재 모드(`Story.IsAway == true`, 화면 잠금 등)**: 부재 중에는 말풍선을 소비하지 않고 일지에만 기록하므로(`StoryEngine.cs:633, 705`), 이때 강제 머무름을 걸면 사용자가 돌아올 때까지 열차가 영구 정지한다. 따라서 `!Story.IsAway`일 때만 강제 머무름을 발동하며, 강제 머무름 도중 `SetAway(true)` 또는 `EnterOffline()`이 호출되면 강제 머무름을 즉시 해제해 방치 진행을 막지 않는다.
- **`GameSession.AutoHoldOnEventStation` 명시적 활성화 (기존 92개 테스트 보호)**:
  - 기존 xUnit 테스트(`SaveSnapshotTests`, `StoryEngineTests`)는 말풍선 소비 없이 `GameSession.Advance(큰 dt)`로 여러 역을 일괄 통과시킨다.
  - 따라서 `GameSession.AutoHoldOnEventStation`의 기본값은 `false`(헤드리스/배치 시뮬레이션 안전)로 두고, 말풍선·컷신 소비 UI가 연결된 `game/Main.cs` 세션 초기화에서 **`_session.AutoHoldOnEventStation = true`**를 명시적으로 켠다.
  - 이유: 대화를 실제로 표시·소비해 홀드를 풀어 줄 UI 소비자가 있을 때만 강제 머무름이 의미를 가지므로, 코어 단독 실행에서의 데드락을 구조적으로 막는다.

### 11.2 상태 분리 및 생명주기 흐름

사용자 머무르기 예약(`StayOnNextStation`)과 이벤트 강제 머무름(`IsEventHoldActive`)을 분리해, 대화가 끝났을 때 **사용자가 원래 원했던 머무르기 설정을 정확히 복원**한다.

```mermaid
sequenceDiagram
    participant Sim as TrainSimulation
    participant GS as GameSession
    participant Story as StoryEngine
    participant UI as DialogueBubble / Cutscene

    Sim->>GS: StationArrived(arrival)
    GS->>Story: OnStationArrived(sim, arrival)
    Story-->>GS: StationArrivalNarrativeResult(HasNarrativeDialogue, EntryIds)
    alt AutoHoldOnEventStation && HasNarrativeDialogue && !IsAway
        GS->>Sim: EnterEventHold()
        Note right of Sim: MotionState = StayingAtStation<br/>IsEventHoldActive = true<br/>(StayOnNextStation 값 보존)
        Story->>Story: TrackStationHoldEntries(EntryIds)
    end
    loop 말풍선 / 컷신 재생
        UI->>Story: AcknowledgeBubble(entryId) / CompleteCutscene(sourceId)
    end
    Story-->>GS: StationHoldEntriesCleared (추적 항목 0건)
    GS->>Sim: ReleaseEventHold()
    alt StayOnNextStation == true
        Note right of Sim: IsEventHoldActive = false<br/>StayingAtStation 유지 (사용자 예약 존중)
    else StayOnNextStation == false
        Note right of Sim: IsEventHoldActive = false<br/>MotionState = Running (자동 출발)
    end
```

- **세이브/로드(Phase 3D) 안전 규칙**:
  - 말풍선 큐는 비영속이고 일지에만 저장되므로(`PHASE3_TECH.md` 3.2절), 앱이 강제 머무름 중 종료·재실행되면 `FromSnapshot` 복원 시 `IsEventHoldActive = false`로 초기화하고 `StayOnNextStation`만 복원한다. 이로써 재실행 후 소비할 말풍선 없이 열차가 영구 정지하는 데드락을 차단한다.

### 11.3 확장 뷰 `[머무르기]` 버튼(1/2 설계)과의 연동

3.2절에서 확정한 확장 뷰 헤더 `[머무르기]` 버튼 및 기본 바 `머무름` 버튼이 `IsEventHoldActive` 상태에서도 일관되게 동작하도록 규칙을 정의한다.

| `IsEventHoldActive` | `StayOnNextStation` | 버튼 라벨 | 클릭 시 `ToggleStay()` 동작 |
|---|---|---|---|
| `false` | `false` | `머무르기` (정차/주행) | `StayOnNextStation = true` (정차 중이면 `StayingAtStation` 유지) |
| `false` | `true` | `머무름✓` (주행) / `출발` (정차) | `StayOnNextStation = false` (정차 중이면 즉시 `Running` 출발) |
| `true` (대화 진행 중) | `false` | `대화 중` (하늘+황동 강조) | **출발시키지 않고** `StayOnNextStation = true` 예약만 토글(대화 끝나도 계속 머무름) |
| `true` (대화 진행 중) | `true` | `대화·머무름✓` | **출발시키지 않고** `StayOnNextStation = false` 해제(대화 끝나면 자동 출발) |

- 버튼에 마우스를 올리면 `HoverTooltip`(4.1절)으로 `"이벤트 대화 중에는 자동으로 역에 머무릅니다. 클릭하면 대화 종료 후 계속 머무를지 예약할 수 있습니다."`를 안내한다.
- 대화를 도중에 넘기고 즉시 출발하고 싶은 경우를 위해 `TrainSimulation.DepartNow()`(우클릭 메뉴 또는 디버그 점프)는 `IsEventHoldActive`와 `StayOnNextStation`을 모두 해제하고 즉시 출발하는 비상 탈출구 역할을 유지한다.

### 11.4 경제 시뮬레이터(`tools/economy_sim.py`) 가정에 미치는 영향

- `tools/economy_sim.py:49`는 매 정차마다 `DWELL_MIN = 1`(60초)을 가정한다(0구간 28정차 = 정차 총 28분).
- 0구간 강제 머무름 대상은 핵심 사연 16회 + 전조 2회 = 최대 18회이며, 말풍선 표시 시간(`DialogueBubble.DefaultDurationSec = 6초/줄`) 기준 1~3줄 = **`6~18초`**가 걸린다.
- 대화 종료 시 **즉시 출발**하면 이벤트 역 정차 시간이 기존 60초보다 평균 약 45초 짧아져 0구간 전체 플레이타임(목표 6.7시간) 기준 약 **-13분(-3.2%)** 차이가 나고, 반대로 창이 접혀 있거나 사용자가 대화 후 머무르기를 켜 두면 정차가 길어진다. 정차 중에도 연료실·공방은 계속 생산하므로 연료·톱니 생산량 오차는 1% 미만이다.
- **결론**: 현재 수직 슬라이스 단계에서는 `tools/economy_sim.py`와 GDD 4.4.11 표를 고치지 않아도 허용 오차 내다(대화가 끝난 뒤 즉시 출발 vs 최소 `DwellSeconds` 잔여분 대기는 9절 D8에서 선택지로 남긴다).

---

## 12. 테스트 단축 (`.\run.cmd story` / `--dev-story`, 피드백 10번)

Phase 3C 예정이었던 `.\run.cmd story`(`docs/PHASE3_TECH.md` 4.2절)를 이번 Phase 3B-2로 앞당겨, 정차 연출·강제 머무름·도감 해금·승무원 합류·업그레이드 전후 정보를 수십 초~수 분 안에 반복 검증할 수 있게 한다.

### 12.1 실행 프리셋 및 CLI 옵션 (`run.cmd` · `Main.cs`)

| 명령 | 전달 CLI 인자 | 기본 배속 | 초기 자원 지급 | 디버그 점프 UI | 세이브 격리 | 용도 |
|---|---|---|---|---|---|---|
| `.\run.cmd` | `--dev-strokes --dev-diag` | `1×` | 없음 (`0G, 0톱니`) | 꺼짐 | 일반 | 실사용과 동일한 1배속 진단 |
| `.\run.cmd rich` | `--dev-strokes --dev-diag --dev-rich` | `1×` | `50,000G, 5,000톱니` | 꺼짐 | 일반 | 1배속 업그레이드·증설·배치 UI 검증 |
| `.\run.cmd fast` | `--dev-strokes --dev-diag --dev-fast --dev-rich` | `20×` | `50,000G, 5,000톱니` | 꺼짐 *(단, `.\run.cmd fast --dev-story`로 병용 가능)* | 일반 | 기존 20배속 고속 주행 호환 유지 |
| **`.\run.cmd story`** (신규) | **`--dev-strokes --dev-diag --dev-story --no-save`** | **`40×`** | **`3,000G, 200톱니`** | **켜짐** | **메모리 전용 (`--no-save`)** | 서사·정차 연출·강제 머무름·도감·감정 조율 빠른 체험 |

- **추가 CLI 옵션**:
  - `--dev-speed=<N>` (`1` ~ `200` 범위 클램핑): `fast`나 `story` 뒤에 `.\run.cmd story --dev-speed=100`처럼 임의 배속을 덮어쓸 수 있다(`--dev-speed`가 `--dev-fast`/`--dev-story` 기본값보다 우선).
  - `--no-save`: Phase 3D 세이브 도입 시 실제 `user://save.json`을 읽고 쓰지 않도록 격리하는 플래그(`Main.CanAutoSave`에 `!_noSaveMode` 조건 예약).
- **개발 모드 전용 가드**:
  - 디버그 점프 메뉴·버튼·Core 디버그 헬퍼 호출 경로는 **오직 `--dev-story` CLI 인자가 전달되었을 때만 활성화**된다.
  - 일반 실행(인자 없음, 배포본)에서는 디버그 UI 요소 자체가 레이아웃·렌더링·입력 처리에서 완전히 제외된다.

### 12.2 디버그 UI 진입점 (비포커스 창 호환)

- **마우스 클릭 기반 메뉴를 기본 진입점으로 채택한 이유**: DesktopRail은 `WS_EX_NOACTIVATE` 비포커스 오버레이 창이므로, 키보드 단축키는 창 포커스가 없을 때 동작하지 않고 전역 후킹에 묶으면 다른 앱 단축키와 충돌한다.
- **UI 배치 (`--dev-story` 활성 시에만 표시)**:
  1. **우측 상단 / 확장 뷰 헤더 `[DEV 40×]` 미니 버튼**: 기본 바에서는 HUD 상단 우측 바깥, 확장 뷰에서는 상태 스트립 우측 끝에 작은 황동-자주색 미니 버튼(`58×20dp`)을 두고 클릭 시 `PopupMenu`(`_devMenu`)를 띄운다.
  2. **외부 뷰 우클릭 메뉴 하단 `[DEV] 테스트 단축` 서브메뉴**: 순수 풍경 모드에서도 우클릭만으로 배속 전환·다음 역 점프를 바로 실행할 수 있다.

### 12.3 디버그 점프 액션 목록

| 메뉴 항목 | 동작 및 호출 API | 주요 테스트 용도 |
|---|---|---|
| **배속 변경** (`1× / 5× / 20× / 40× / 100×`) | `_simSpeedScale` 실시간 변경 | 40~100×로 빠르게 이동 후 `1×`로 내려 정차 연출·강제 머무름 육안 확인 |
| **다음 역 직전으로 이동 (92%)** | `Sim.DebugSetLegProgressRatio(0.92)` | 승강장 선형 접근(`0.75→1.0`) → `BrakeStartX` → 스윽 정차 연출 전체 시퀀스 즉시 확인 |
| **다음 역 즉시 도착** | `GameSession.DebugJumpToNextStation()` | 현재 정차·강제 머무름·정지 해소 후 다음 역에 1회 도착 처리(운임·사연·정차 연출 정상 발동) |
| **다음 사연/이벤트 정류장으로 점프** | `GameSession.DebugJumpToNextStoryStop()` | 일반 앰비언트 역을 건너뛰어 다음 핵심 사연 단계나 전조 이벤트 정차까지 순차 진행(도감·일지·강제 머무름 집중 검증) |
| **+1시간 경과 (첫 승무원 등)** | `GameSession.DebugAdvanceElapsed(3600.0)` | 누적 시간 이벤트(`ch0_first_crew`, 3600초) 즉시 검증 |
| **자원 지급 (+5,000G / +500톱니)** | `Sim.GrantResources(5000, 500)` | 업그레이드·칸 증설 Before/After 및 승무원 유료 배치 즉시 검증 |
| **연료 부족 정지 유발** | `GameSession.DebugTriggerFuelStall()` | `FuelTank = 0` + 1초 틱으로 `StalledOutOfFuel` 및 첫 정지 튜토리얼 컷신 즉시 검증 |
| **0구간 사연 4 완료 직전 점프 (27→28정차)** | `GameSession.DebugJumpToSectionClimaxReady()` | 0구간 사연 4개·재료 4종·도감 9종 전체 해금 및 Phase 3C 감정 조율 직전 상태 즉시 검증 |

- **디버그 점프의 안전 규칙**:
  - `DebugJumpToNextStation()`과 `DebugJumpToNextStoryStop()`은 `TrainSimulation` 내부 숫자를 임의로 덮어쓰는 대신, **실제 `ArriveAtStation()` / `GameSession.Advance()` 경로를 정식으로 밟아** 운임 정산·사연 진행·전조 이벤트·도감 해금·일지 기록이 실플레이와 100% 동일한 불변식을 유지하도록 구현한다.
  - 단, `DebugJumpToNextStoryStop()`·`DebugJumpToSectionClimaxReady()`처럼 여러 역을 건너뛰는 루프 도중에는 일시적으로 `AutoHoldOnEventStation`을 우회(또는 이전 역 말풍선을 소비)하되 **목표 이벤트 역에 도착한 마지막 1회만 강제 머무름을 정상 발동**시켜, 점프 직후 목표 정류장의 대화를 바로 볼 수 있게 한다.
