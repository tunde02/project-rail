# Phase 3B-2 기술 설계 — 확장 뷰 개편, 설명 UI, 업그레이드 전후 정보, 도감, 정차 연출, 강제 머무름, 테스트 단축 (v0.3.2)

> Phase 3B(서사 UI·확장 뷰 4탭) 구현 이후 수집된 오너 플레이테스트 피드백 10건 전체를 반영하는 개편 설계다.
> - **1/2 범위 (1~9절)**: 피드백 1~7번 — 확장 뷰 5탭 개편, 우측 버튼 배치, 외부 주행 버그 수정, 게이지 뷰 숨김·확장 창 높이(40~60% 통합), 자원·구역 설명 UI, 업그레이드 전후 정보, 도감(Codex).
> - **2/2 범위 (10~12절)**: 피드백 8~10번 — 정차 연출(선로 속도 동기화 2단계 감속), 이벤트 정류장 정차 연장·접힘 알림 UI, 테스트 단축(`.\run.cmd story` / `--dev-story`).
> - **개정 (v0.3.2)**: 타 계열 모델(Claude Opus) 교차 검토 지적 **19건(H1~H4, M1~M7, L1~L8)**과 오너 확정 결정 3건(대화 종료까지 정차 연장, 접힘 중 대화 대기+알림 UI, 확장 창 높이 40~60% 공용화)을 전량 반영해 확정했다(상세 처리 기록은 13절).
>
> - **오너 실기 피드백 반영**: 1차(14절, 높이 메뉴·정차 거리·휠클릭 반투명·툴팁 +2pt), 2차(15절, 대화 등급과 스토리 대화 직접 확인 대기, 전체 텍스트 +2pt, 정차 연출 8초).
>
> 이 문서는 `docs/PHASE3_TECH.md` 4.1·4.2절을 보완·개정한다. 기획 수준 변경점은 `docs/GDD.md`와 `docs/HANDOFF.md`에 함께 반영했다.

---

## 1. 목표와 범위

### 1.1 오너 피드백 전체 목록 (10건)

| 번호 | 분류 | 요구 요약 | 담당 절 | 완료 조건 (Definition of Done) |
|---|---|---|---|---|
| **1** | 확장 뷰 탭 개편 | 기존 4탭(`구역 상세 \| 외부 주행 \| 일지 \| 승무원`)을 `구역 상세 \| 일지 \| 승무원 \| 자원 효율`로 개편(도감은 5번째 탭 추가, 3.1절) | 3절 | 확장 뷰 상단에 `구역 상세 \| 일지 \| 승무원 \| 자원 효율 \| 도감` 5탭이 렌더링되고 각 탭 전환·히트박스·읽지 않음 배지가 정상 동작 |
| **2** | 확장 뷰 상단 버튼 | 확장 뷰 우측 접기 버튼 왼쪽에 `머무르기`, `외부 뷰` 버튼 배치(`외부 주행` 탭을 버튼으로 승격) | 3절 | 접기(`∨`) 버튼 왼쪽에 `[머무르기]`, `[외부 뷰]` 버튼이 배치되고, 머무르기 상태 토글 및 외부 뷰 진입이 즉시 동작 |
| **3** | 외부 주행 버그 수정 | 확장 뷰에서 `외부 주행` 클릭 시 배경 패널 없이 탭 버튼들만 허공에 덩그러니 남는 버그 제거 | 2·3절 | 어느 경로(확장 뷰 `외부 뷰` 버튼·일반 바 `외부뷰` 버튼·트레이 메뉴·**외부 뷰 우클릭 `HUD 숨기기` 토글**, M1)로 외부 뷰에 진입·전환해도 확장 탭 바가 허공에 남지 않으며, 우상단 호버 `[◀ 패널]`(L6)·우클릭 메뉴·휠클릭으로 안전하게 복귀 가능 |
| **4** | 게이지 뷰 숨김 & 확장 창 높이 공용화 | 확장 뷰가 열리면 하단 컴팩트 HUD(자원 게이지 뷰)를 숨겨 높이를 낮추고, 기존 40~60%(5% 단위) 높이 설정을 패널 탭과 외부 뷰 모두에 적용 | 3절 | 패널형 확장 뷰 열림 시 하단 컴팩트 HUD와 모든 버튼 히트박스(`_handleRect` 등, H4)가 숨겨져 유령 클릭 0건. 우클릭/트레이 `확장 창 높이`(40~60%, 기본 45%)가 패널 5탭과 외부 뷰에 공통 적용되며 40%에서도 레이아웃 깨짐 없음 |
| **5** | 설명 UI | 새 `자원 효율` 탭의 각 자원과 `구역 상세` 탭의 각 구역에 대한 설명 UI(호버 툴팁 등) 추가 | 4절 | `ui_glossary.json`(수치 자리표시자 `{fuelStepPct}` 등 `EconomyRules` 주입, M7)으로 7종 자원·4그룹 게이지·4대 구역 호버 툴팁이 화면 경계 안에 클램핑되어 표시됨(드래그 중 자동 숨김) |
| **6** | 업그레이드 전후 정보 | 모든 업그레이드(시설 업그레이드·칸 증설)에 항상 Before/After 수치 정보 표시 | 5절 | `InteriorView`에서 칸 선택 시 시설 업그레이드와 칸 증설 모두 기본치 전후 수치가 상시 표시(호버 시 주 지표에만 버프 반영 병기, L8)되고, Core `MetricId` 기반(L1) 프리뷰 단위 테스트 통과 |
| **7** | 도감 (Codex) | 재료·물건(회중시계 등)에 대한 소녀의 감상/일지를 모은 도감(페이지 + 그리드뷰, 클릭 시 아이콘 확대 + 감상 상세) 추가 | 6절 | 0구간 재료 4종 + 세계관/사연 물건 5종(오프닝 `태엽 소녀의 등 태엽` L4, 물건 등장 단계 해금 `storyStepReached` L5)이 `codex_ch0.json`으로 로드·교차 검증되고 페이지+그리드·확대 상세·미확인 저장 연동 동작(감상문 `"TODO(대본)"`, 임시 아이콘) |
| **8** | 정차 연출 | 정류장이 선로 스크롤과 같은 속도로 접근하다가 내부 도착 순간 승강장에 스윽 감속해 멈추는 연출 재생 | 10절 | 1×에서 지면 스크롤과 일치하는 속도(`v0`)로 `BrakeStartX = centerStationX + v0·T/3`까지 접근(M2)하고, 내부 도착 시 Core 정산 시점을 유지한 채 `EaseOutCubic` 감속 정차 연출이 1×·고속 배속·오프라인/큰 `dt` 스냅에서 미끄러짐 없이 동작 |
| **9** | 이벤트 정류장 정차 연장 & 접힘 알림 | 핵심 사연·정차 이벤트 역은 대화가 끝날 때까지 `DockedAtStation` 정차를 연장하고(자동 출발, H1), 창이 접혀 있으면 펼쳐서 확인할 때까지 대기하며 접힘 알림 UI 표시(H3 오너 결정) | 3.5·11절 | `AutoHoldOnEventStation = true`에서 `DwellRemainingSeconds <= 0 && !IsEventHoldActive` 조건으로 자동 출발, 접힘 미니 탭에 맥동·배지·`"대화 대기"` 알림 UI 표시, 잠금(`IsAway`)·오프라인 예외 준수, 3D 저장→복원 시 대기·알림 복구 및 데드락 0건(H2), 기존 92개 테스트 무수정 통과 |
| **10** | 테스트 단축 | `.\run.cmd story`(40배속 + `--dev-story` + `--no-save`)와 디버그 점프 메뉴를 이번 단계로 앞당겨 빠른 반복 테스트 지원 | 12절 | `.\run.cmd story`로 40배속·초기 자원(3,000G/200톱니)·`DesktopRail.Core.Dev.DevJumps`(L2)·클릭 가능한 `[DEV]` 메뉴(M3)가 개발 모드에서만 활성화되고 일반 실행엔 노출 0건 |

### 1.2 설계 범위 구분 및 제약

- **변경 계층**:
  - `src/DesktopRail.Core`: `MetricId` 기반 업그레이드/칸 증설 프리뷰 API, 도감 모델·로더·파생 해금(`storyStepReached` 포함), `StoryStateSnapshot.ViewedCodexIds` 및 `PendingStationHoldEntryIds`, `UiSettingsSnapshot.ExteriorHeightPercent` 기본값 45%(확장 창 높이 공용화), 이벤트 정류장 정차 연장(`IsEventHoldActive`, `AutoHoldOnEventStation`, `StationArrivalNarrativeResult`), `DesktopRail.Core.Dev.DevJumps` 디버그 점프 정적 유틸리티.
  - `game/`: 확장 뷰 5탭 크롬·헤더 요약 통합·40~60% 공용 높이·접힘 알림 UI·외부 뷰 전환/호버 복귀(`Main.cs`), `ResourceView`, `CodexView`, `CodexIconDrawer`, `HoverTooltip`, `UiGlossary`, `InteriorView`(구역 설명 + Before/After), `ExteriorView`(선로 동기화 2단계 정차 연출), `run.cmd` `story` 프리셋 및 `[DEV]` 팝업 메뉴, `game/data/codex_ch0.json`, `game/data/ui_glossary.json`.
- **제약 사항**:
  - 기존 Phase 1~3B xUnit 테스트 **92개는 무수정 통과**를 유지한다.
  - 도감의 소녀 감상문은 `AGENTS.md` 대본 작성 규칙에 따라 `"TODO(대본)"`으로 비워 두고, 별도의 Gemini 대본 작업으로 채운다.
  - 도감 아이콘은 프로시저럴 임시 그림으로 구현하되, 추후 도트 스프라이트(`Texture2D`) 교체 지점을 분리해 둔다.
  - Core 정산 시점과 `tools/economy_sim.py` 공식은 변경하지 않는다(H1 'B 변형' 채택으로 1배속 정상 플레이 경제 영향은 **0**).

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

### 3.2 확장 뷰 헤더 버튼 배치 및 헤더 중앙 요약 통합 (M6)

오너 확인 사항에 따라 확장 패널 우측 상단 접기(`∨`) 버튼의 **왼쪽에 `[머무르기]`와 `[외부 뷰]` 버튼**을 배치한다. 40% 확장 높이에서도 본문 가용 세로 공간을 확보하기 위해 별도 상태 스트립(24dp)을 두지 않고 **헤더 중앙 빈 공간(920dp 기준 약 310dp)에 핵심 자원·운행 요약을 통합**한다(M6 반영).

```text
┌─────────────────────────────────────────────────────────────────────────────────────────────────┐
│ [구역 상세] [일지(2)] [승무원(!1)] [자원 효율] [도감●]  1,240G│톱니85│연료78%│→종탑64%  [머무르기][외부 뷰][∨] │  ← 헤더 38dp
├─────────────────────────────────────────────────────────────────────────────────────────────────┤
│                                                                                                 │
│                                     활성 탭 본문 영역 (contentRect)                               │
│                                                                                                 │
└─────────────────────────────────────────────────────────────────────────────────────────────────┘
```

- **우측 상단 버튼 3종 동작**:
  - `[머무르기]` (`68×24dp`, `[외부 뷰]` 왼쪽): 상태별 라벨 및 동작은 11.3절(이벤트 정류장 정차 연장 연동)을 따른다.
  - `[외부 뷰]` (`62×24dp`, `[∨]` 왼쪽): 좌클릭 시 직전 패널 탭을 `_lastPanelView`에 저장하고 `SwitchToExteriorView(expanded: true, hideHud: true)`로 전환한다.
  - `[∨]` 접기 버튼 (`22×24dp`, 최우측): 좌클릭 시 `SwitchToNormalBar()`(기본 바 18% 복귀), 우클릭 시 `ApplyState(DockState.Collapsed)`(우측 하단 미니 탭으로 최소화). 확장 뷰에서 하단 HUD 손잡이가 숨겨지므로 우클릭 최소화 경로를 접기 버튼에 함께 둔다.
- **헤더 중앙 요약 표시 규칙 (M6)**:
  - 920dp 기준 탭 우측 끝과 `[머무르기]` 좌측 끝 사이 빈 공간(`infoMaxW`)에 핵심 자원 요약을 1줄로 출력한다:
    - `infoMaxW >= 240dp`: `1,240G | 톱니 85 | 연료 78% | → 종탑역 64%`
    - `140dp <= infoMaxW < 240dp`: `1,240G | 톱니 85 | 78%`
    - `infoMaxW < 140dp`: 생략(자원 상세는 `자원 효율` 탭에서 확인)
  - 별도 24dp 스트립 대신 헤더 중앙에 통합하는 이유: 세로 24dp를 절약해 사용자가 확장 창 높이를 최솟값인 `40%`로 설정해도 `InteriorView` 단면 뷰포트·`CodexView` 4×2 그리드가 충분히 넓게 유지된다.
- **`contentRect` 전달 규약 변경**: 기존 `InteriorView`/`JournalView`/`CrewView`가 각자 `panelRect.Position.Y + 42dp`를 하드코딩하던 방식을 정리하고, `Main.cs`가 헤더(`38dp`)와 상단 여백(`4dp`)을 제외한 **`_expandedContentRect`**(`panelRect.Position.Y + 42dp`부터 하단까지)를 계산해 5개 뷰 모두에 전달한다.

### 3.3 게이지 뷰(컴팩트 HUD) 숨김, 유령 클릭 차단(H4), 확장 창 높이 40~60% 공용화(오너 결정·M6)

- **게이지 뷰 숨김 및 유령 클릭 차단 규칙 (H4)**:
  - `IsPanelExpandedView && _state == DockState.Expanded && !_cutscene.IsActive` 상태에서는 하단 컴팩트 HUD를 렌더링하지 않고, **`_hudRect`뿐 아니라 `_handleRect`, `_stayBtnRect`, `_exteriorBtnRect`도 모두 `new Rect2()`로 초기화**한다.
  - `_UnhandledInput()` 6단계(`Main.cs:932`)의 `hudVisible` 판정을 **`_hudRect.Size.X > 1f`**로 통일한다. 이로써 패널 푸터 빈 곳을 클릭했을 때 숨겨진 `_stayBtnRect`/`_exteriorBtnRect`가 반응하는 유령 클릭을 원천 차단한다.
  - **`_hudRect` 좌표를 참조하는 모든 UI의 숨김 시 대체 기준점 명시 (H4)**:
    - **상태 토스트 / 대본 로드 오류 / 키보드 감지 오류 문구**(`Main.cs:1094-1109`): `_hudRect.Size.X > 1f`이면 기존 `_hudRect.Position + (4dp, -6dp)`, 숨김 상태이면 **`_expandedRect` 하단 우측 안쪽**(`_expandedRect.Position + (12dp, _expandedRect.Size.Y - 8dp)` 반투명 배너)에 표시해 창 밖 음수 좌표(`y = -6`) 유실을 막는다.
    - **비방해 말풍선**(`DialogueBubble.cs:110, 140-141`): 패널형 확장 뷰에서 `_hudRect`가 비어 있을 때는 `_expandedRect`를 기준으로 **패널 우측 빈 공간(`_expandedRect.End.X + 12dp` ~ `winSize.X - 16dp`) 하단 정렬**에 띄우고, 우측 여유 폭이 `200dp` 미만인 좁은 화면에서는 패널 하단 중앙 안쪽(반투명 배경)으로 폴백한다.
    - **알림 배지**(`UpdateBadgeLayout()`, `Main.cs:623`): `_hudRect.Size.X > 1f`(기본 바·컷신·HUD 켜진 외부 뷰)이면 기존대로 `_hudRect.End.X + 8dp`에 배치한다. 패널형 확장 뷰에서 `_hudRect`가 숨겨진 경우에는 **`_expandedRect.End.X + 8dp`, 하단 정렬(`_expandedRect.End.Y - bh`)**에 `🌙 밤사이 정산`, `▶ 새 장면` 배지를 배치한다(`✉ 놓친 대사`는 상단 `일지 (N)` 탭과 중복되므로 패널형 확장 뷰에서는 생략). 우측 공간이 `72dp` 미만이면 패널 우측 하단 안쪽 플로팅 배지로 폴백한다.
  - `UpdateHoverOpacityAndClickThrough()`: 패널형 확장 뷰에서 `_hudRect`가 비어 있으므로 클릭 수신 영역은 `_expandedRect || overBadge || overDevBtn`만으로 축소되고 바깥 여백은 모두 클릭 투과된다.

- **확장 창 높이 40~60% (5% 단위) 공용화 (오너 결정, D2 철회 · M6 반영)**:
  - 기존 코드의 `_exteriorHeightPercent`(`Main.cs:85-86, 509-512`)는 `ExteriorView`에만 적용되고 패널 탭은 `55%`로 고정되어 있었다. 오너 결정에 따라 **기존 40~60%(5% 단위) 설정을 패널형 5탭과 외부 주행 뷰 모두에 공통 적용**하고, 트레이·우클릭 메뉴 이름을 `외부 뷰 확장 높이` → **`확장 창 높이`**로 변경한다.
  - **기본값 & 세이브 호환**: 기존 저장값(`UiSettingsSnapshot.ExteriorHeightPercent`, JSON 키는 하위 호환을 위해 유지하되 주석·코드 명칭으로 공용 의미 명시)이 있으면 그대로 따르고, 저장값이 없는 새 세션의 기본값은 **`45%`**로 둔다(기존 `40` → `45`).
  - **강제 컷신 예외(D6 유지)**: `_cutscene.IsActive`일 때만 Phase 3B 검증 레이아웃 회귀를 피하기 위해 `55%` 고정을 유지한다(패널 40~60% 설정과 55% 사이의 일시적 높이 전환은 체험 확인 항목으로 기록, L7).
  - **최소 높이 상한 가드 및 40% 레이아웃 안전 조건 (M6)**:
    - 저해상도·고DPI(예: 720p 125%)에서 최소 높이가 기존 55% 높이를 넘어서는 역전을 막기 위해, 패널 확장 창 높이는 `int maxLegacyH = (int)(screenSize.Y * 0.55f); int targetH = (int)(screenSize.Y * expandedHeightPercent / 100f); int minFloor = Math.Min(maxLegacyH, Px(340)); int expandedH = Math.Min(usable.Size.Y, Math.Max(targetH, minFloor));`로 계산한다.
    - `40%` 높이(1080p 기준 `432px` → 패널 `414px`, 본문 `372px`)에서도 모든 5탭이 깨지지 않도록 ① 헤더 1단 통합(38dp, 별도 상태 스트립 제거), ② `InteriorView` 푸터 `96dp` 압축(단면 뷰포트 `268px` 확보), ③ `CodexView` 4×2 카드 높이의 가용 높이 비례 축소를 의무화한다.

| 상태 / 뷰 | 기존 창 높이 | 개편 후 창 높이 | 하단 게이지 뷰 | 비고 |
|---|---|---|---|---|
| `Collapsed` | 64×64dp | 64×64dp (유지) | 미니 3막대 + 알림 UI(3.5절) | 최소 점유 유지 |
| `Docked` (`NormalBar`) | 18% (`194px`) | 18% (`194px`, 유지) | 표시 (`448×108dp`) | 일상 방치·키보드 반응 유지 |
| `Expanded` (패널형 5탭) | 55% 고정 (`594px`) | **40~60% 사용자 설정 (기본 45%, `486px`)** | **숨김** (히트박스 전체 초기화) | 40%에서도 깨지지 않는 최소 조건 보장(M6) |
| `Expanded` (`ExteriorView`) | 40~60% (기본 40%) | **40~60% 사용자 설정 공용 (기본 45%)** | 기본 숨김(메뉴 토글 가능) | 패널 탭과 단일 설정 공유 |
| `Expanded` (강제 컷신 활성) | 55% 고정 | 55% 고정 (유지, D6) | 기존 유지 | Phase 3B 회귀 방지 |

### 3.4 외부 뷰 전환 및 복귀 상태 흐름 (M1 · L6 반영)

외부 주행 버그(2.3절) 및 세 번째 진입 경로(M1: 외부 뷰 우클릭 `HUD 숨기기` 해제)를 구조적으로 없애기 위해 다음 불변식을 도입한다.

1. **`DrawExpandedChrome` 및 확장 탭/헤더 입력 가드 강화**:
   - `ApplyState()`에서 `_expandedRect`, 5개 탭, `[머무르기]`, `[외부 뷰]`, `[∨]` 좌표는 **`state == DockState.Expanded && IsPanelExpandedView && !_cutscene.IsActive`**일 때만 계산하고, 그 외(`ExteriorView` 포함)에는 모두 빈 `Rect2()`로 초기화한다.
   - `_Draw()`의 `DrawExpandedChrome()` 호출과 `_UnhandledInput()`의 확장 헤더 클릭 처리도 동일하게 **`IsPanelExpandedView`**를 필수 전제로 둔다.
   - `ViewMenuId.ToggleHud`(`Main.cs:1504-1506`) 처리 후 **반드시 `ApplyState(_state)`를 호출**해 배지·HUD·클릭 영역을 즉시 재계산한다(M1). 이로써 외부 뷰에서 `HUD 숨기기`를 꺼도 탭 바가 허공에 뜨지 않고 좌측 하단 컴팩트 HUD + 알림 배지만 깔끔하게 나타난다.
2. **외부 뷰 진입 경로 단일화**:
   - 확장 뷰 `[외부 뷰]` 버튼, 기본 바 `[외부뷰]` 버튼, 트레이 메뉴 `외부 주행 뷰` 모두 `SwitchToExteriorView(expanded: true, hideHud: true)`로 통일한다.
3. **우상단 호버 `[◀ 패널]` 복귀 버튼 추가 (L6) & 우클릭 뷰 메뉴 확장**:
   - `ExteriorView`에서 커서가 창 안에 들어오면 우측 상단(`winSize.X - 80dp, 10dp`, `68×22dp`)에 은은한 반투명 **`[◀ 패널]`** 버튼을 페이드인 표시한다(클릭 시 `_lastPanelView`가 있으면 해당 탭, 없으면 `InteriorView`로 즉시 복귀). 우클릭 메뉴를 모르는 사용자도 1클릭으로 패널로 돌아올 수 있다.
   - 우클릭 뷰 메뉴(`ViewMenuId`)에 **`자원 효율 열기`**, **`도감 열기`**, **`이전 확장 탭으로 돌아가기`**, 그리고 **`즉시 출발`**(`ViewMenuId.DepartNow`, M4)을 추가하고, 높이 서브메뉴 이름을 **`확장 창 높이`**로 변경한다.

```mermaid
stateDiagram-v2
    [*] --> Docked_NormalBar : 앱 시작 (18%, 게이지 뷰 표시)

    state "Collapsed (64×64dp + 알림 UI)" as Collapsed
    state "Docked / NormalBar (18%, 게이지 뷰 표시)" as Docked_NormalBar
    state "Expanded / Panel 5탭 (40~60% 공용·기본 45%, 게이지 뷰 숨김)" as Expanded_Panel {
        [*] --> InteriorView : 구역 상세
        InteriorView --> JournalView : 일지 탭
        JournalView --> CrewView : 승무원 탭
        CrewView --> ResourceView : 자원 효율 탭
        ResourceView --> CodexView : 도감 탭
        CodexView --> InteriorView : 구역 상세 탭
    }
    state "Expanded / ExteriorView (40~60% 공용, 탭 바 없음)" as Expanded_Exterior

    Docked_NormalBar --> Expanded_Panel : 손잡이 좌클릭 / 배지 클릭
    Expanded_Panel --> Docked_NormalBar : [∨] 좌클릭 / 우클릭 [일반 뷰]
    Expanded_Panel --> Collapsed : [∨] 우클릭
    Docked_NormalBar --> Collapsed : 손잡이 우클릭
    Collapsed --> Docked_NormalBar : 클릭 (대화 대기 시 말풍선 즉시 재생)

    Expanded_Panel --> Expanded_Exterior : 헤더 [외부 뷰] 클릭\n(_lastPanelView 저장, hideHud=true)
    Docked_NormalBar --> Expanded_Exterior : HUD [외부뷰] / 트레이 메뉴\n(hideHud=true)

    Expanded_Exterior --> Docked_NormalBar : 우클릭 [일반 뷰] / 트레이 [외부 주행 뷰] 해제
    Expanded_Exterior --> Expanded_Panel : 우상단 호버 [◀ 패널] / 우클릭 탭 열기
    Expanded_Exterior --> Collapsed : 우클릭 [접기]
```

### 3.5 접힘(`Collapsed`) 미니 탭 알림 UI (오너 결정 · H3)

> **2차 개정(15.2절)**: 알림 대상이 "이벤트 역 대기·컷신 대기"에서 "확인하지 않은 스토리 대화 전체 + 컷신 대기"로 넓어졌다. 라벨은 `대화 대기`(정류장 대기) / `새 대화` / `새 장면`이고, 탭을 누르면 펼치면서 바로 대화 말풍선이 열린다. 말풍선은 자동 재생되지 않는다. *(2026-11-27 변경: 탭을 눌러도 뷰만 바꾸고 대화는 열지 않는다. GDD 2절 최소화 뷰 행)*

오너 결정에 따라 **창을 접어 둔 상태(`Collapsed`)에서 이벤트 역에 도착하면 펼쳐서 대화를 확인할 때까지 열차가 대기**한다(11.1절). 사용자가 이를 "멈춘 버그"가 아니라 **"대화가 와서 기다리는 의도된 대기"**로 즉시 알아차릴 수 있도록 64×64dp 미니 탭에 전용 알림 UI를 둔다.

- **우선순위별 시각 표현 (`Main._Draw()` Collapsed 분기)**:
  1. **최우선 — 이벤트 역 대화 대기(`Sim.IsEventHoldActive`) 또는 컷신 대기(`Story.PendingCutsceneCount > 0`)**:
     - 미니 탭 테두리를 `UiStyle.Brass` ↔ `UiStyle.BrassBright` 사이로 완만하게 맥동(주기 `1.8초`, 알파 `0.65~1.0` — 눈부심 방지).
     - 우측 상단에 주황-황동 말풍선/알림 배지 원(`지름 18dp`) + 대기 건수 숫자(`N`, 9 초과 시 `9+`) 표시.
     - 미니 게이지 영역을 상단으로 `12dp` 축소하고 하단에 1줄 라벨 **`"대화 대기"`**(이벤트 역 대기 시) 또는 **`"새 장면"`**(컷신 대기 시)을 `UiStyle.BrassBright`(`8.5dp`)로 표시한다.
  2. **차순위 — 일반 미확인 대사 또는 밤사이 정산(열차는 정상 주행 중)**:
     - 기존 정적 우측 상단 알림 점(`UiStyle.AlertAmber`, 맥동 없음) + 건수 소형 배지만 표시해 "열차가 멈춰 기다리는 상태"와 시각적으로 명확히 구분한다.
- **비포커스 · 클릭 투과 · 저전력 성능 규칙**:
  - `WS_EX_NOACTIVATE`와 `clickThrough = !_hudRect.HasPoint(local)` 규칙을 100% 유지한다. 알림이 와도 포커스를 빼앗거나 창을 자동으로 펼치지 않는다.
  - **저전력 리드로우**: 접힘 상태의 평상시 절전 주기(`0.5초` = 2Hz, `Main.cs:383`)를 유지하되, **맥동 알림(`Sim.IsEventHoldActive || Story.PendingCutsceneCount > 0`)이 활성인 동안에만 `0.08초`(약 12Hz) 주기로 리드로우**해 상시 실행 CPU/GPU 부하를 최소화한다.
  - 사용자가 미니 탭을 클릭하면 `NormalBar`(18%)로 펼쳐지며, 대기 중이던 말풍선(`DialogueBubble`)이 즉시 재생되고 소비 완료 후 열차가 자동 출발한다.
  - **호버 안내**: 미니 탭 위에 마우스를 올리면(클릭 투과 해제 구간) 64×64 창 자체에 짧은 상태 라벨 강조(테두리 밝기 상승)를 주며, 클릭 한 번으로 즉시 확인할 수 있다. *(창 크기 자체가 64×64dp이므로 창 밖 툴팁은 띄우지 않는다.)*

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

| 자원 ID | 표시명 | 카드 내 표시 정보 | 호버 툴팁 핵심 내용 (GDD 4.4.2 기준, 수치는 `EconomyRules` 치환) |
|---|---|---|---|
| `res_fuel` | 연료 (석탄) | `탱크량 / 용량 (%)`, `생산 - 소비 / 분`, 초과 적립량 | 연료실 생산·역 구매 / 기관실 연소·초과분 역 판매 / 바닥 시 선로 위 정지 후 `{restartMinutes}분치` 채워지면 자동 출발 |
| `res_steam` | 증기압 | 현재 속도 배율 `×N.NN`, 하중 배율 `×N.N` | 기관실이 연료를 태워 생성 / 주행 속도로 직결 / 비축 불가 실시간 수치 |
| `res_distance` | 주행 거리 | `현재 진행도 / 구간 거리 (%)`, 다음 역 이름 | 속도 × 시간으로 누적 / 역 도착 판정 / 구간·역마다 초기화 |
| `res_coins` | 금화 | 보유량 `N G`, 직전 역 정산액 | 여관 운임·정차 보너스·남는 연료 판매 / 업그레이드·칸 증설·승무원 배치·연료 구매 / 상한 없음 |
| `res_gears` | 톱니 | `보유량 / 창고 용량`, 분당 생산량 | 공방 자동 제작 / 업그레이드·칸 증설·감정 조율 장치 / 공방 창고 용량(`{storeHours}시간분`)까지 저장 |
| `res_memory` | 기억 조각 | 보유 개수 `N개` | 승객 사연 해결·역 탐험 획득 / 감정 재료 조합·회상 요소 / 거래 불가·상한 없음 |
| `res_material` | 감정 재료 | 현재 구간 수집 `N / M종` | 핵심 사연 완료 보상 / 공방 감정 조율 장치에 투입해 감정 해금 / 거래 불가 |

*(8번째 슬롯에는 현재 구간 운행 효율 요약 — 예: `연료 수지(흑자/적자)`, `평균 역 간격(약 N분)` — 카드를 배치해 4×2 균형을 맞춘다.)*

### 4.3 `구역 상세` 탭 (`game/InteriorView.cs`) 구역 설명

- **호버 트리거 위치**:
  1. 각 칸 단면 제목 우측의 `[?]` 정보 배지(폭 `16dp`) 및 칸 제목 영역(`높이 24dp`). 칸 하단 본체는 드래그 Pan·클릭 선택 전용으로 유지해 조작 간섭을 없앤다.
  2. 하단 관리 푸터 좌측의 선택된 구역 헤더 라벨(`연료실 #1 Lv.3/13` 등).
- **4대 구역 설명 항목** *(수치는 모두 `EconomyRules` 상수에서 런타임 치환 — M7)*:
  - `zone_fuel` (**연료실**): 분당 연료 자동 생산 + 탱크 보급, 그룹 1(왼손 자음) 버프(최대 `+{maxBuffPct}%`), 레벨업 시 생산량 `+{fuelStepPct}%/Lv`(완만), 칸 증설 시 하중 `+{loadPerExtraCarPct}%` 및 탱크 용량 증가.
  - `zone_engine` (**기관실**): 연료를 태워 증기압·주행 속도 생성, 그룹 2(오른손 모음) 버프(최대 `+{maxBuffPct}%`), 레벨업 시 속도 `+{engineStepPct}%/Lv`(소비도 비례 증가), **1칸 고정**.
  - `zone_inn` (**여관/객차**): 역 도착 시 좌석×탑승률×거리×운임으로 금화 정산 및 사연 승객 동행, 그룹 3(제어 키, 구간 평균) 버프, 5레벨마다 `×{milestoneMult}` 마일스톤.
  - `zone_workshop` (**공방**): 분당 톱니 자동 제작 및 창고(`{storeHours}시간분`) 확장 + 감정 조율 장치 위치, 그룹 4(숫자·특수) 버프, 5레벨마다 `×{milestoneMult}` 마일스톤.

### 4.4 설명 문구의 데이터 분리 · 수치 치환 · 폴백 규칙 (D5 · M7 반영)

- **결정**: 정적 설명 문구는 **`game/data/ui_glossary.json`** 단일 원본으로 관리한다. **중복 C# 전체 폴백 테이블은 두지 않으며**(D5 확정), 대신 **xUnit 테스트로 필수 키·플레이스홀더 유효성을 빌드 단계에서 보증**하고, 런타임 파일 로드 실패 시 경고 로그와 함께 단문 폴백(`"설명을 불러오지 못했습니다."`)을 표시한다.
- **수치 하드코딩 금지 (M7 반영)**:
  - 경제 공식 상수가 JSON 문구에 하드코딩되면 밸런스 조정 시 문서·코드·JSON이 어긋나는 드리프트가 발생한다.
  - `ui_glossary.json` 문구 안의 공식 수치는 `{token}` 플레이스홀더로 표기하고, 로더(`game/UiGlossary.cs`)가 로드 시 `EconomyRules` 상수에서 1회 치환해 캐시한다.
  - 지원 토큰(전부 `EconomyRules` 기준): `{fuelStepPct}`(`15`), `{engineStepPct}`(`5`), `{milestoneMult}`(`1.5`), `{restartMinutes}`(`30`), `{storeHours}`(`24`), `{loadPerExtraCarPct}`(`20`), `{maxBuffPct}`(`50`).
  - 알 수 없는 `{...}` 토큰이 남아 있거나 필수 키(자원 7종 + 구역 4종 + 키보드 그룹 4종 = 15개)가 누락되면 xUnit 데이터 무결성 테스트가 즉시 실패한다.
- **안전 모드 비유발**: `ui_glossary.json`은 세이브 진행도와 무관한 UI 보조 텍스트이므로, 로드 실패 시 `CanAutoSave = false` 안전 모드를 유발하지 않고 경고 로그 + 단문 폴백만 표시한다.

```json
{
  "schemaVersion": 1,
  "entries": {
    "res_fuel": {
      "title": "연료 (석탄)",
      "tag": "소모 자원",
      "body": "기관실이 태워 열차를 달리는 동력원입니다. 바닥나면 선로 위에 잠시 멈추지만, 연료실이 {restartMinutes}분치를 채우면 스스로 다시 출발합니다.",
      "meta": "획득: 연료실 자동 생산, 역 구매  |  사용: 주행 연소, 초과분 역 판매"
    },
    "zone_engine": {
      "title": "기관실",
      "tag": "키보드 그룹 2 (오른손 모음)",
      "body": "연료를 태워 증기압과 주행 속도를 높입니다. 속도가 빠를수록 연료 소비도 함께 늘어납니다.",
      "meta": "성장: 레벨당 속도 +{engineStepPct}%  |  특징: 1칸 고정"
    }
  }
}
```

---

## 5. 업그레이드 전후 정보 (Before / After)

### 5.1 표시 대상 · 기준 수치 · UI 형식

플레이어가 비용 대비 효용과 부작용(기관실 연료 소비 증가, 칸 증설 하중 증가)을 누르기 전에 즉시 판단할 수 있도록, **시설 업그레이드**와 **칸 증설** 모두에 전후 수치를 항상 노출한다.

- **기준 수치 정책 — 기본치(`buff = 1.0`, 승무원 배율 포함) 우선 (L8 반영)**:
  - 상시 표시되는 Before/After는 키보드 버프를 제외한 **기본치(승무원 보너스 반영)** 기준으로 계산한다.
  - 이유: 키보드 버프(`×1.00 ~ ×1.50`)는 타이핑에 따라 매초 변동하므로 버튼 안 숫자가 계속 흔들리면 전후 비교 가독성이 떨어진다.
  - 현재 키보드 버프가 활성 중(`> 1.01`)일 때는 버튼 호버 툴팁 하단에 **`현재 버프 반영 시(주 지표): Before → After`**를 보조 줄로 함께 표시한다. 이때 **주 지표(`Primary`)에만 버프 반영 줄을 노출**하고 부수 효과(`SecondaryEffects`, 예: 기관실 연료 소비량·정지 재출발 기준 등)에는 버프를 섞지 않아 오해를 막는다(L8).
- **구역별 표시 지표 표**:

| 액션 | 구역 | 주 지표 (버튼 2행 상시 표시) | 부수 효과 (버튼 2행 축약 + 호버 툴팁 상세) |
|---|---|---|---|
| **시설 업그레이드** (`Lv.L → L+1`) | 연료실 | 구역 연료 생산 `A → B /분 (+Δ)` | 해당 칸 생산 배율 `×A → ×B` |
| **시설 업그레이드** (`Lv.L → L+1`) | 기관실 | 주행 속도 `×A → ×B (+Δ)` | 연료 소비 `A → B /분 (+Δ)`, 정지 재출발 기준 `A → B` |
| **시설 업그레이드** (`Lv.L → L+1`) | 여관/객차 | 이 칸 좌석 `A → B석 (+Δ)` *(5Lv 배수: `★ ×1.5`)* | 구역 총 좌석 `A → B석` |
| **시설 업그레이드** (`Lv.L → L+1`) | 공방 | 구역 톱니 생산 `A → B /분 (+Δ)` *(5Lv 배수: `★ ×1.5`)* | 공방 창고 용량 `A → B (+Δ)` |
| **칸 증설** (`N → N+1칸`) | 연료실 / 여관 / 공방 | 구역 주 산출(연료·총 좌석·톱니) `A → B (+Δ)` | **하중 배율 `×A → ×B (+0.2)`**, 연료 소비 `A → B /분`, 탱크 용량 `A → B`, (공방) 창고 용량 `A → B` |
| **칸 증설** | 기관실 | `기관실 1칸 고정` | — |

- **`InteriorView` 하단 푸터 레이아웃 변경 (M6 반영)**:
  - 기존 푸터 높이 `82dp` → **`96dp`**로 14dp만 확대한다(당초 `104dp`안에서 `8dp` 압축해 40% 최소 확장 창 높이에서도 단면 뷰포트 높이를 충분히 보존).
  - 각 액션 버튼(`높이 46dp`, 2줄 레이아웃):
    - **1행 (액션·레벨·비용)**: `업그레이드 Lv.4 → Lv.5 ★  (62G, 10톱니)` / `칸 증설 1 → 2칸  (2000G, 300톱니)`
    - **2행 (전후 수치, 상시 표시)**: `좌석 7.0 → 12.0석 (+5.0)` / `총 좌석 16.0 → 20.0석 · 하중 ×1.0 → ×1.2`
  - **특수 상태 표시**:
    - 구간 최대 레벨 도달: 1행 `구간 최대 레벨 (Lv.13/13)`, 2행 `다음 감정 해금 시 상한 확장`
    - 칸 증설 레벨 미달(`Lv < 10`): 1행 `칸 증설 (Lv.10 해금)`, 2행에 예상 변화(`예상 +4.0석 · 하중 +0.2`)를 흐린 색(`TextMuted`)으로 미리 보여 성장 동기를 제공한다.
  - 버튼 위에 마우스를 올리면 4.1절의 `HoverTooltip`으로 **모든 부수 효과(`SecondaryEffects`)**와 **현재 키보드 버프 반영 주 지표(`Primary`)**를 자세히 띄운다.

### 5.2 Core API 설계 (`TrainSimulation` 읽기 전용 프리뷰, L1 반영)

UI가 공식을 재구현해 `EconomyRules`/`TrainSimulation`과 어긋나는 것을 막기 위해, 전후 수치 계산을 `DesktopRail.Core`의 순수 조회 메서드로 제공한다. **Core에는 한국어 UI 문자열(`Label`, `Unit`)을 넣지 않고 `MetricId` enum과 원시 수치(`Before`, `After`)만 반환**하며(L1), 표시명·단위 포맷팅은 `game/` 계층(`MetricFormatter`)이 담당한다.

```csharp
// src/DesktopRail.Core/UpgradePreview.cs (신규 DTO)
namespace DesktopRail.Core;

public enum MetricId
{
    FuelProductionPerMin,
    CarProductionMultiplier,
    TrainSpeedMultiplier,
    FuelBurnPerMin,
    RestartFuelThreshold,
    CarSeats,
    TotalSeats,
    GearProductionPerMin,
    GearStorageCapacity,
    LoadMultiplier,
    FuelTankCapacity,
}

public readonly record struct MetricDelta(
    MetricId Id,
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

### 6.1 데이터 스키마 (`game/data/codex_ch0.json`) 및 해금 조건 (L5 반영)

소녀가 여행 중 마주친 재료와 물건에 대해 남겨 둔 관찰 기록·감상을 다장 확장 가능한 JSON 데이터로 분리한다(`story_ch0.json`과 동일한 `game/data/codex_ch{N}.json` 패턴).

```json
{
  "schemaVersion": 1,
  "chapterId": "ch0",
  "section": 0,
  "entries": [
    {
      "id": "codex_art_pocket_watch",
      "category": "artifact",
      "name": "베르너의 회중시계",
      "subtitle": "물건 · 0구간",
      "iconKey": "art_pocket_watch",
      "order": 2,
      "unlockCondition": {
        "type": "storyStepReached",
        "targetId": "ch0_story_1",
        "stepIndex": 2
      },
      "unlockHint": "첫 번째 승객 베르너가 회중시계 이야기를 꺼내면 기록됩니다.",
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
  - **`storyStepReached` (L5 추가)**: `StoryEngine.HasReachedStoryStep(targetId, stepIndex)` — `stepIndex`는 `story_ch0.json`의 1-based `stepIndex`이며, 해당 사연이 완료(`CompletedStoryIds`)되었거나 진행 중인 사연 단계가 `stepIndex` 이상에 도달했을 때 `true`를 반환한다.
    - 이유: 물건(`artifact`)과 감정 재료(`material`)가 모두 사연 완료(step 4) 시점에 동시에 2개씩 해금되면 도감의 발견 리듬이 뭉개진다. `storyStepReached`를 도입하면 소녀가 대사 중 그 물건을 처음 마주한 정차에 도감에 먼저 기록되고, 사연을 마치고 배웅할 때 감정 재료가 해금되는 자연스러운 2박자 해금 경험을 줄 수 있다.
  - `firedEvent`: `StoryEngine.FiredEventIds.Contains(targetId)`
  - `hasFlag`: `StoryEngine.Flags.Contains(targetId)`
  - `unlockedEmotion`: `StoryEngine.UnlockedEmotionIds.Contains(targetId)`
- **교차 검증 규칙 (`CodexLoader.Validate`)**:
  - 모든 `entry.id`의 전역 유일성, `category` 유효값(`material` | `artifact`), `unlockCondition.targetId`가 로드된 `StoryChapterData`의 실제 재료·사연·이벤트·플래그·감정 ID와 일치하는지 시작 시 및 xUnit 테스트에서 검증한다.
  - `storyStepReached`인 경우 `stepIndex >= 1`이고 해당 `PassengerStoryDef.Steps`에 존재하는 `stepIndex`인지까지 함께 검증한다.
  - 이유: `story_ch0.json` ID나 단계 번호가 바뀌었을 때 도감 항목이 영구 잠금되는 고아 버그를 테스트 단계에서 즉시 잡기 위함이다.

### 6.2 0구간 항목 목록 (총 9종: 재료 4 + 물건 5, L4 · L5 반영)

`game/data/story_ch0.json`에 실제로 등장하는 감정 재료 4종과 핵심 서사 물건 5종을 기준으로 구성한다. **소녀의 감상문(`girlNote`)과 항목 요약(`summary`) 및 1번 항목의 최종 명칭 검수는 `AGENTS.md` 대본 작성 규칙에 따라 `"TODO(대본)"`으로 비워 두고 별도의 Gemini 대본 작업으로 채운다.**

| # | 항목 ID | 분류 | 표시명 | `iconKey` (임시 그림) | 해금 조건 (`type` : `targetId` / `stepIndex`) | 출처 / 비고 |
|---|---|---|---|---|---|---|
| 1 | `codex_art_girl_clockwork` | `artifact` | 태엽 소녀의 등 태엽 *(가칭, 대본 검수)* | `art_girl_clockwork` | `hasFlag` : `opening_done` | **(L4 반영)** 기존 `고철 열차의 시동 열쇠`는 `story_ch0.json`에 미등장하므로 오프닝("태엽으로 움직이는 소녀")·사연 3("누나 등에 있는 건 내 오르골 태엽이랑…")에 직접 등장하는 상징 물건으로 교체. 오프닝 완료 직후 1개 항목을 바로 체험 가능 |
| 2 | `codex_art_pocket_watch` | `artifact` | 베르너의 회중시계 | `art_pocket_watch` | `storyStepReached` : `ch0_story_1` / `stepIndex: 2` | **(L5)** 사연 1(베르너) 회중시계 첫 언급 시점 해금 |
| 3 | `codex_mat_joy_spark` | `material` | 태엽 불꽃 | `mat_joy_spark` | `hasMaterial` : `mat_joy_spark` | 사연 1(베르너) step 4 배웅 보상 |
| 4 | `codex_art_mail_bundle` | `artifact` | 미배달 우편 꾸러미 | `art_mail_bundle` | `storyStepReached` : `ch0_story_2` / `stepIndex: 1` | **(L5)** 사연 2(클라라) 우편물 첫 등장 시점 해금 |
| 5 | `codex_mat_joy_letter` | `material` | 봉인 왁스 조각 | `mat_joy_letter` | `hasMaterial` : `mat_joy_letter` | 사연 2(클라라) step 4 배웅 보상 |
| 6 | `codex_art_music_box` | `artifact` | 미노의 작은 오르골 | `art_music_box` | `storyStepReached` : `ch0_story_3` / `stepIndex: 1` | **(L5)** 사연 3(미노) 오르골 첫 등장 시점 해금 |
| 7 | `codex_mat_joy_melody` | `material` | 오르골 빗살 | `mat_joy_melody` | `hasMaterial` : `mat_joy_melody` | 사연 3(미노) step 4 배웅 보상 |
| 8 | `codex_art_birthday_cake` | `artifact` | 마르타의 생일 케이크 | `art_birthday_cake` | `storyStepReached` : `ch0_story_4` / `stepIndex: 1` | **(L5)** 사연 4(마르타) 케이크 첫 등장 시점 해금 |
| 9 | `codex_mat_joy_candle` | `material` | 밀랍 초 조각 | `mat_joy_candle` | `hasMaterial` : `mat_joy_candle` | 사연 4(마르타) step 4 배웅 보상 |

- **9종으로 구성한 이유**: 4×2(8칸) 페이지 그리드에서 자연스럽게 2페이지(1페이지 8칸 + 2페이지 1칸)가 만들어져, 0구간 프로토타입 범위 안에서 페이지 전환 UX까지 실전 검증할 수 있다.

### 6.3 페이지 + 그리드 UI 및 상세 보기 (`game/CodexView.cs`)

```text
┌───────────────────────────────────────────────────────────────────────────────────────────────┐
│ 도감 수집 3 / 9    [전체 (9)] [재료 (4)] [물건 (5)]                    [◀ 이전]  1 / 2  [다음 ▶] │  ← 상단 컨트롤 바 (30dp)
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐                      │
│  │  [아이콘] ●  │  │  [아이콘]    │  │  [실루엣 ?]  │  │  [실루엣 ?]  │                      │
│  │ 소녀의 등태엽 │  │ 회중시계     │  │    ???       │  │    ???       │                      │
│  │ 물건 · 0구간 │  │ 물건 · 0구간 │  │ 사연 1 완료  │  │ 사연 2 진행  │                      │
│  └──────────────┘  └──────────────┘  └──────────────┘  └──────────────┘                      │
│  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐                      │
│  │  [실루엣 ?]  │  │  [실루엣 ?]  │  │  [실루엣 ?]  │  │  [실루엣 ?]  │                      │
│  │    ???       │  │    ???       │  │    ???       │  │    ???       │                      │
│  └──────────────┘  └──────────────┘  └──────────────┘  └──────────────┘                      │
└───────────────────────────────────────────────────────────────────────────────────────────────┘
```

- **그리드 & 페이지 전환 (40~60% 가변 높이 대응)**:
  - 상단 컨트롤 바(`30dp`): 수집률(`해금 / 전체`), 카테고리 필터 3종(`전체`, `재료`, `물건`), 페이지 이동 `[◀ 이전]  {page}/{totalPages}  [다음 ▶]`.
  - 본문 그리드: 한 페이지당 **4열 × 2행 = 8카드** 배치(패널 폭이 `560dp` 미만인 좁은 화면에서는 3열 × 2행 = 6카드로 반응형 축소).
  - **40% 확장 높이 반응형 축소**: 카드 높이는 `contentRect` 가용 높이에서 상단 컨트롤 바·패딩을 뺀 뒤 2행 균등 분할하며, 아이콘 크기를 `MathF.Clamp(cardHeight * 0.42f, 36f, 48f)`로 비례 조정해 40% 최소 확장 창에서도 2행 8카드가 클리핑 없이 온전히 표시된다. 마우스 휠 업/다운으로도 페이지 전환 지원.
  - 카드 상태:
    - **해금됨**: 임시 아이콘(`36~48dp`), 항목명, 분류 태그(`재료` / `물건`), 아직 열어 보지 않은 항목은 우측 상단 주황 점(`UiStyle.UnreadDot`).
    - **미해금(잠김)**: 어두운 실루엣 아이콘(`?`), 이름 `???`, 하단에 짧은 해금 힌트 1줄(`unlockHint`). 클릭 시 상세 보기는 열리지 않고 잠금 힌트를 강조 표시한다.
- **항목 클릭 시 상세 보기 (아이콘 확대 + 감상문)**:
  - 해금된 카드를 클릭하면 `CodexCatalog.MarkViewed(entry.Id)`를 호출해 미확인 점을 지우고, `contentRect` 전체 위에 **상세 보기 카드(인라인 오버레이)**를 표시한다.
  - 좌측(폭 38%): **아이콘 확대 프레임(`112~140dp` 반응형, 그리드 대비 약 2.7× 확대)** + 분류/구간 배지 + 관련 승객/사연 태그.
  - 우측(폭 62%): 항목 제목, 요약(`summary`), 구분선, **"태엽 소녀의 기록"** 헤더 + 스크롤 가능한 감상문 본문(`girlNote`, 현재 `"TODO(대본)"` 플레이스홀더 문구 안내).
  - 하단 우측: `[◀ 이전 항목]`, `[다음 항목 ▶]`(해금된 항목 간 빠른 탐색), `[목록으로 (ESC / 닫기)]` 버튼. 닫으면 원래 보던 페이지·필터로 즉시 복귀한다.
- **임시 아이콘 구조 (`game/CodexIconDrawer.cs`)**:
  - `DrawIcon(CanvasItem canvas, Rect2 rect, string iconKey, bool locked, float scale)` 단일 진입점으로 분리한다.
  - 1차 구현은 `iconKey`별 스팀펑크 벡터 도형(황동 등 태엽 키, 주황 불꽃 톱니, 회중시계 다이얼+바늘, 붉은 왁스 봉인, 묶인 편지, 황동 오르골 빗살, 작은 오르골 상자, 밀랍 초+불꽃, 촛불 얹은 작은 케이크)을 `CanvasItem`으로 직접 그린다.
  - 추후 도트 스프라이트 시트/아이콘 PNG가 완성되면 `CodexIconDrawer` 내부에서 `res://assets/icons/{iconKey}.png` 존재 시 `DrawTextureRect`로 교체하고 없을 때만 프로시저럴 폴백하도록 설계해 호출부(`CodexView`) 변경을 0으로 만든다.

### 6.4 저장 (Phase 3D) 연결

- **해금 상태는 파생 계산(Derived State)**:
  - 도감 항목의 해금 여부는 별도 `UnlockedCodexIds` 배열에 중복 저장하지 않고, **`CodexCatalog.IsUnlocked(entry, StoryEngine)`**가 `StoryEngine`의 기존 영속 상태(`CollectedMaterials`, `CompletedStoryIds`, `ActiveStories` 진행 단계, `FiredEventIds`, `Flags`, `UnlockedEmotionIds`)로부터 매번 결정론적으로 계산한다.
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
| `src/DesktopRail.Core/UpgradePreview.cs` | 신규 | **(L1)** `MetricId` enum, `MetricDelta(MetricId Id, double Before, double After)` + `Delta`(한국어 문자열 제외), `UpgradePreview`, `AddCarPreview` 불변 레코드 |
| `src/DesktopRail.Core/TrainSimulation.cs` | 확장 | `GetUpgradePreview(ZoneType, int, double = 1.0)`, `GetAddCarPreview(ZoneType, double = 1.0, double = 1.0)`<br>**(H1·M4)** `bool IsEventHoldActive`, `EnterEventHold()`(`DockedAtStation` 유지), `ReleaseEventHold()`(`!IsEventHoldActive` 시 no-op, `DwellRemainingSeconds <= 0`이면 자동 출발/머무름 전환), `ToggleStay()`(홀드 중 예약만 토글), `AdvanceSection()`(홀드 해제 포함), `internal SetLegProgressRatioForDev(double)` |
| `src/DesktopRail.Core/Codex/CodexModels.cs` | 신규 | `CodexCategory { Material, Artifact }`, `CodexUnlockConditionType { HasMaterial, CompletedStory, StoryStepReached, FiredEvent, HasFlag, UnlockedEmotion }`**(L5)**, `CodexUnlockCondition` (`StepIndex` 포함), `CodexEntryDef`, `CodexChapterData` |
| `src/DesktopRail.Core/Codex/CodexLoader.cs` | 신규 | `LoadFromJson(string json)`, `Validate(IReadOnlyList<CodexChapterData>, IReadOnlyList<StoryChapterData>)` (`storyStepReached` 단계 유효성 검증 포함) |
| `src/DesktopRail.Core/Codex/CodexCatalog.cs` | 신규 | `Entries`, `IsUnlocked(string id, StoryEngine story)`, `IsUnread(string id, StoryEngine story)`, `CountUnlocked(StoryEngine)`, `CountUnread(StoryEngine)`, `GetFiltered(CodexCategory? category)` |
| `src/DesktopRail.Core/GlossaryTokens.cs` | 신규 | **(M7·D5)** `EconomyRules` 상수 기반 플레이스홀더 치환(`Format(string template)`) 및 미지 토큰 검증(`ValidateTemplate(string)`) 순수 헬퍼 |
| `src/DesktopRail.Core/Story/StoryEngine.cs` | 확장 | `IReadOnlySet<string> ViewedCodexIds`, `bool MarkCodexViewed(string entryId)`(신규 마킹 시 `StateMutated` 발행), **`bool HasReachedStoryStep(string storyId, int stepIndex)`(L5)**<br>**(H2·H3·M5)** `StationArrivalNarrativeResult` 반환(`OnStationArrived`, `Notification` 컷신 제외), `TrackStationHoldEntries(...)` / `ClearStationHoldEntries()`, `RehydrateStationHoldFromJournal(IReadOnlyList<string> entryIds)`, `event Action? StationHoldEntriesCleared`, `HasActiveStationHoldEntries` |
| `src/DesktopRail.Core/Snapshots.cs` | 확장 | `StoryStateSnapshot.ViewedCodexIds` (`List<string>`), **`StoryStateSnapshot.PendingStationHoldEntryIds` (`List<string>`, H2·H3)**, **`UiSettingsSnapshot.ExteriorHeightPercent` 기본값 `45`(40~60% 클램프, 기존 저장값 보존)** — 모두 `SchemaVersion = 1` 유지, `SnapshotJson.Sanitize` 정규화 |
| `src/DesktopRail.Core/GameSession.cs` | 확장 | 선택적 `CodexCatalog? codex = null` + `public CodexCatalog Codex { get; }`<br>**(H1·H2·H3·M4)** `public bool AutoHoldOnEventStation { get; set; } = false;`, **`public void DepartNow()`**(스토리 홀드 추적 + 시뮬레이션 출발 원자 처리), `SetAway(true)`/`EnterOffline()` 시 이벤트 홀드 해제, `RestoreSnapshot`/`FromSnapshot` 시 `DockedAtStation` + 미확인 일지 존재 조건부 홀드 재수화 |
| `src/DesktopRail.Core/Dev/DevJumps.cs` | 신규 | **(L2)** `GameSession` 공개 표면에서 분리된 정적 디버그 헬퍼: `SetLegProgressRatio`, `JumpToNextStation`, `JumpToNextStoryStop`, `AdvanceElapsed`(임시 홀드 우회·복원), `TriggerFuelStall`, `JumpToSectionClimaxReady` |

### 7.2 xUnit 테스트 계획 (`tests/DesktopRail.Core.Tests`)

| 테스트 파일 | 테스트 케이스 | 검증 내용 |
|---|---|---|
| `UpgradePreviewTests.cs` (11개) | `UpgradePreview_AllFourZones_MatchesActualPostUpgradeValues` | 4개 구역 각각 `GetUpgradePreview`의 `After`가 실제 `TryUpgrade` 직후 `TrainSimulation` 측정값과 `1e-9` 이내 일치(공식 불일치 방지, `MetricId` 검증) |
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
| `CodexTests.cs` (6개) | `CodexCh0Json_LoadsAndPassesCrossValidationWithStoryCh0` | 실제 `game/data/codex_ch0.json`과 `game/data/story_ch0.json` 교차 검증 통과, 항목 9종(재료 4 + 물건 5, 1번 `codex_art_girl_clockwork`) 확인 |
| `CodexTests.cs` | `CodexLoader_UnknownTargetIdOrInvalidStepOrDuplicateId_FailsValidation` | 존재하지 않는 `targetId`·유효 범위 밖 `stepIndex`·중복 `id`·잘못된 `category`에 검증 실패 확인 |
| `CodexTests.cs` | `CodexCatalog_StoryStepReached_UnlocksArtifactsBeforeStoryCompletion` | **(L5)** 사연 1 step 2에서 `베르너의 회중시계` 먼저 해금 → step 4 완료 시 `태엽 불꽃` 해금 등 2박자 파생 해금 검증 |
| `CodexTests.cs` | `CodexCatalog_DerivedUnlock_TracksOpeningAndAllFourStories` | 오프닝(`opening_done`) → 사연 1~4 순차 완료 시 0→1→…→9종으로 파생 해금이 정확히 증가 |
| `CodexTests.cs` | `CodexCatalog_MarkViewed_UpdatesUnreadCountAndSetsSessionDirty` | 해금 직후 `CountUnread` 증가 → `MarkCodexViewed` 호출 시 0 감소 + `GameSession.IsDirty == true`, 중복 호출 시 `false` |
| `CodexTests.cs` | `SnapshotJson_ViewedCodexIds_RoundTripsAndBackwardsCompatible` | `ViewedCodexIds` 저장/복원 라운드트립 및 구 `SchemaVersion=1` JSON 역직렬화 하위 호환 검증 |
| `EventStationHoldTests.cs` (9개) | `EventStation_ExtendsDwellUntilDialogueConsumed_ThenAutoDeparts` | **(H1)** 사연 역 도착 시 `DockedAtStation` 유지 + `IsEventHoldActive == true`, 대화가 60초 전 끝나면 60초 채우고 출발, 60초 이후 끝나면 완료 즉시 `Running` 자동 출발 |
| `EventStationHoldTests.cs` | `EventStation_ToggleStayDuringDialogue_KeepsStayingAfterDialogueEnds` | 대화 중 `ToggleStay()` 호출 시 즉시 출발하지 않고 `StayOnNextStation = true`만 예약, 대화·정차 종료 후 `StayingAtStation` 유지 |
| `EventStationHoldTests.cs` | `AmbientStation_DoesNotTriggerEventHold` | 일반 앰비언트 역 도착 시 `DockedAtStation`(60초) 유지, `IsEventHoldActive == false` 확인 |
| `EventStationHoldTests.cs` | `NotificationCutscene_DoesNotTriggerEventHold` | **(M5)** `displayMode == notification` 컷신은 이벤트 홀드 추적에서 제외됨을 검증 |
| `EventStationHoldTests.cs` | `DepartNowAndAdvanceSection_ClearHoldAndTracking_ReleaseNoOpWhenInactive` | **(M4)** `GameSession.DepartNow()`·`AdvanceSection()` 시 홀드+스토리 추적 원자 정리, `!IsEventHoldActive`에서 `ReleaseEventHold()` no-op 검증 |
| `EventStationHoldTests.cs` | `AwayOrOffline_BypassAndReleaseEventHold` | `IsAway == true` 미발동, 홀드 중 `SetAway(true)`/`EnterOffline()` 해제 검증 |
| `EventStationHoldTests.cs` | `SnapshotRestore_WithUnreadPendingHoldAtDockedStation_RehydratesAndHoldsSafely` | **(H2·H3)** 접힘 대기 중 저장→복원 시 `DockedAtStation` + 미확인 일지 재수화 → 대화 확인 후 자동 출발 검증 |
| `EventStationHoldTests.cs` | `SnapshotRestore_WhenAlreadyReadOrNotDocked_NeverDeadlocksEventHold` | **(H2)** 이미 읽은 항목·구 세이브·주행 중 복원 시 `IsEventHoldActive == false`로 영구 정지 0건 보장 |
| `EventStationHoldTests.cs` | `EventHoldDisabledByDefault_PreservesHeadlessMultiStopAdvance` | 기본 `AutoHoldOnEventStation == false`에서 말풍선 미소비 상태의 다중 정차 진행이 기존과 동일하게 동작 |
| `DebugShortcutTests.cs` (5개) | `DevJumps_JumpToNextStation_ArrivesCleanlyWithArrivalSettlement` | 주행·정차·정지 상태에서 `DevJumps.JumpToNextStation` 호출 시 `TotalStops + 1`, 운임 정산·스토리 평가 정상 동작 |
| `DebugShortcutTests.cs` | `DevJumps_JumpToNextStoryStop_SkipsAmbientAndHoldsAtStoryStation` | 일반 정차를 건너뛰어 다음 핵심 사연/전조 정차까지 진행 후 목표 역에서만 `IsEventHoldActive == true` 유지 |
| `DebugShortcutTests.cs` | `DevJumps_AdvanceElapsed_BypassesIntermediateEventHoldsAndRestoresSetting` | **(L2)** `AutoHoldOnEventStation == true` 상태에서 `DevJumps.AdvanceElapsed(3600)` 호출 시 중간 이벤트 역에서 멈추지 않고 완주 후 설정 복원 |
| `DebugShortcutTests.cs` | `DevJumps_TriggerFuelStall_FiresFirstStallTutorialCutscene` | `DevJumps.TriggerFuelStall` 호출 시 `StalledOutOfFuel` 전환 및 `ch0_first_stall_tutorial` 강제 컷신 큐잉 확인 |
| `DebugShortcutTests.cs` | `DevJumps_JumpToSectionClimaxReady_ReachesStop28WithAllMaterialsAndCodex` | 0구간 사연 4 완료(28정차) 도달 시 감정 재료 4/4·도감 9/9 해금·조율 가능 상태 확인 |
| `GlossaryDataTests.cs` (2개) | `UiGlossaryJson_ContainsAllRequiredKeysAndValidPlaceholders` | **(M7·D5)** `game/data/ui_glossary.json` 필수 15개 키 존재 및 모든 `{token}`이 `EconomyRules` 값으로 오류 없이 치환됨 검증 |
| `GlossaryDataTests.cs` | `GlossaryTokens_UnknownPlaceholder_FailsValidation` | **(M7)** 오타·미등록 `{...}` 토큰이 검증에서 즉시 실패함 확인 |

- **회귀 검증 기준**: 구현 완료 시 `dotnet test DesktopRail.slnx` 실행 결과 기존 92개 + 신규 33개(`UpgradePreview` 11 + `Codex` 6 + `EventStationHold` 9 + `DebugShortcut` 5 + `GlossaryData` 2) = **총 125개 테스트 전량 통과(경고 0·오류 0)** 및 `dotnet build game/DesktopRail.Game.csproj` 성공.

---

## 8. 구현 순서 (전체 범위)

Core 계약과 데이터 무결성을 먼저 테스트로 잠근 뒤, 테스트 단축 도구를 초기에 붙여 이후 UI 개편·접힘 알림·도감·정차 연출·강제 머무름을 수십 초 단위로 빠르게 검증할 수 있게 순서를 배치한다.

| 단계 | 작업 내용 | 주요 파일 | 단계 검증 |
|---|---|---|---|
| **Step 1** | Core 업그레이드·칸 증설 프리뷰 API(`MetricId` enum 기반, L1) 구현 + 단위 테스트 | `UpgradePreview.cs`, `TrainSimulation.cs`, `UpgradePreviewTests.cs` | `dotnet test` (92 + 11 = **103개** 통과) |
| **Step 2** | Core 도감 모델(`storyStepReached` 포함, L5)·로더·파생 해금 카탈로그 + `ViewedCodexIds` 스냅샷 + `game/data/codex_ch0.json`(`codex_art_girl_clockwork`, L4, 감상문 `"TODO(대본)"`) + 교차 검증 테스트 | `Codex/*`, `StoryEngine.cs`, `Snapshots.cs`, `GameSession.cs`, `game/data/codex_ch0.json`, `CodexTests.cs` | `dotnet test` (103 + 6 = **109개** 통과) |
| **Step 3** | Core 이벤트 정류장 강제 머무름('B 변형' `DockedAtStation` 유지, `PendingStationHoldEntryIds` 재수화, `Notification` 컷신 제외, `GameSession.DepartNow`/`AdvanceSection` 정리 — H1·H2·H3·M4·M5) + `DesktopRail.Core.Dev.DevJumps`(L2) + `UiSettingsSnapshot` 기본 45% + 단위 테스트 | `TrainSimulation.cs`, `StoryEngine.cs`, `Snapshots.cs`, `GameSession.cs`, `Dev/DevJumps.cs`, `EventStationHoldTests.cs`, `DebugShortcutTests.cs` | `dotnet test` (109 + 14 = **123개** 통과, 기존 92개 무수정) |
| **Step 4** | 테스트 단축(`run.cmd story`, `--dev-story`, `--dev-speed`, `--no-save`, `[DEV]` 버튼 클릭 투과 화이트리스트 `overDevBtn` 등록 — M3, 팝업/우클릭 메뉴) 연결 | `run.cmd`, `Main.cs` | `dotnet build` + `.\run.cmd story`로 40×·92% 이동·다음 역·다음 사연·+1h·자원 지급·연료 정지 동작 확인 |
| **Step 5** | 확장 뷰 크롬 개편(5탭 + 헤더 중앙 상태 요약 + 우측 `[머무르기]`/`[외부 뷰]`/`[∨]`, 24dp 스트립 통합 — M6) + 외부 주행 탭 잔류 3경로 수정(`ToggleHud` `ApplyState` 포함 — M1) + `ExteriorView` 호버 `[◀ 패널]` 버튼(L6) + 우클릭 `ViewMenuId.DepartNow`(M4) + 게이지 뷰 숨김(유령 클릭 방지·앵커 폴백 — H4) + `확장 창 높이` 40~60%(기본 45%, 최소 높이 55% 상한) 통합 + 접힘 미니 탭 알림 UI(3.5절, H3) + `AutoHoldOnEventStation = true` 연동 | `Main.cs`, `ExteriorView.cs`, `InteriorView.cs`, `JournalView.cs`, `CrewView.cs` | `dotnet build` + `.\run.cmd story`로 외부 뷰 탭 잔류 0건, 40/45/60% 높이 전환, 접힘 대기 맥동 알림·펼침 출발, **L7 플레이테스트(40~45% 패널 ↔ 55% 강제 컷신 전환 감각)** 확인 |
| **Step 6** | 공통 호버 툴팁(`HoverTooltip`) + `GlossaryTokens`(Core) + 설명 데이터(`game/data/ui_glossary.json` 플레이스홀더 치환, 단문 폴백 — M7·D5) + `GlossaryDataTests` + `자원 효율` 탭(`ResourceView`) + `InteriorView` 구역 설명 호버 및 `96dp` Before/After 푸터(M6, `Primary` 버프 한정 — L8) 적용 | `GlossaryTokens.cs`, `GlossaryDataTests.cs`, `HoverTooltip.cs`, `UiGlossary.cs`, `MetricFormatter.cs`, `game/data/ui_glossary.json`, `ResourceView.cs`, `InteriorView.cs`, `Main.cs` | `dotnet test` (**총 125개** 통과) + `dotnet build` + `.\run.cmd story`로 4구역 Before/After·호버 툴팁 경계 클램핑 확인 |
| **Step 7** | `도감` 탭(`CodexView`, 40% 반응형 카드 축소) + 임시 프로시저럴 아이콘(`CodexIconDrawer`) + `ExteriorView` 선로 속도 결속 2단계 정차 연출(1× `pixelsPerDistUnit`/`D_brake = v0·T/3`, 고속 감속 레일 동기화 — M2) 구현 | `CodexView.cs`, `CodexIconDrawer.cs`, `ExteriorView.cs`, `Main.cs` | `dotnet test` (125개) + `dotnet build` + `.\run.cmd story`로 도감 9종 2박자 해금·확대 상세 및 `1×`/`40×` 정차 연출 슬립 0건 확인 |
| **Step 8** | 별도 Gemini 대본 작업으로 `codex_ch0.json`의 `"TODO(대본)"` 감상문·요약 및 1번 항목 명칭 검수 채우기 *(Step 3~7 구현과 독립 병렬 가능)* | `game/data/codex_ch0.json` | `CodexTests` 재실행 + 오너 톤 검수 |

---

## 9. 확정 결정 (D1~D10)

교차 검토(19건)와 오너 결정을 모두 반영해 구현 전 설계 선택지 10건을 다음과 같이 최종 확정한다.

| 번호 | 결정 항목 | 확정 내용 | 근거 (오너 결정 / 검토 항목) |
|---|---|---|---|
| **D1** | 도감의 탭 배치 위치 | **독립 5번째 탭** (`구역 상세 \| 일지 \| 승무원 \| 자원 효율 \| 도감`) | 초기 권장안 유지(검토 이견 없음) — 일지(시간순)와 도감(페이지 그리드)의 탐색 패턴 분리, 920dp 헤더에 겹침 없이 수용 |
| **D2** | 게이지 뷰 숨김 시 확장 창 높이 비율 | **기존 `40~60%` 5% 단위 설정(`확장 창 높이`)을 패널 5탭과 외부 주행 뷰가 공용**, 기본값 **`45%`**(기존 사용자 저장값 유지), 최소 높이 `min(340dp, 55% 높이)`, `43%` 고정안 철회 | **오너 결정 + M6** — 기존 설정을 재사용해 메뉴 단순화 및 사용자 선호 반영, 40% 최소 높이 안전성 확보(24dp 스트립 헤더 통합·푸터 96dp) |
| **D3** | 업그레이드 Before/After의 키보드 버프 반영 기준 | 상시 표시는 기본치(`buff = 1.0`, 승무원 포함), 호버 툴팁 하단에 **주 지표(`Primary`) 한정**으로 현재 버프 반영 전후값 병기 | 초기 권장안 + **L8** — 부수 효과(기관실 연료 소비 등)에 버프가 섞여 생기는 오해 방지 |
| **D4** | 0구간 도감 오프닝 항목 구성 | 오프닝 직후 해금되는 1번 물건을 **`태엽 소녀의 등 태엽`(`codex_art_girl_clockwork`, 가칭·대본 검수)**으로 교체해 총 **9종**(재료 4 + 물건 5) 유지, 사연 물건 4종은 **`storyStepReached`**로 첫 등장 단계에 분리 해금 | 초기 권장안 + **L4 · L5** — `story_ch0.json` 실등장 물건 기준 일치, 사연 진행 중 2박자 발견 리듬 확보 |
| **D5** | 자원·구역 설명 문구 저장 및 폴백 방식 | **`game/data/ui_glossary.json` 단일 원본** + `EconomyRules` 플레이스홀더 치환 + xUnit 키/토큰 검증 + 런타임 실패 시 단문 폴백(`"설명을 불러오지 못했습니다."`, 중복 C# 전체 테이블 제거) | 검토 지적 **M7** + **D5 확정** — 수치 드리프트와 이중 유지보수 제거, 세이브 안전 모드 비유발 유지 |
| **D6** | 컷신 재생 중 하단 게이지 뷰 유지 여부 | **강제 컷신(`Forced`)은 기존 55% 레이아웃 그대로 유지**(패널형 5탭만 게이지 뷰 숨김). 패널(40~45%) ↔ 컷신(55%) 전환 시 높이 점프감은 **Step 5 플레이테스트 확인 항목**으로 남김 | 초기 권장안 + **L7** — 검증 완료된 Phase 3B 컷신 레이아웃 회귀 위험 최소화 |
| **D7** | 정차 연출 접근·감속 방식 및 말풍선 호흡 | **1×는 선로 스크롤 속도(`v0`)에 완전 결속(`pixelsPerDistUnit`, `D_brake = v0·T/3`)**, 고속 배속(`> 1×`)은 `0.75→1.0` 예고 접근 + 감속 중 레일 속도 `(3·D/T_fast)(1-u)^2` 동기화, 말풍선 `u >= 0.75` 지연(접힘 복귀 시 즉시 스냅·즉시 표시) | 검토 지적 **M2** — 승강장이 선로 위에서 미끄러지거나 급가속하는 현상 제거 |
| **D8** | 이벤트 강제 머무름 동작 및 창 접힘 대응 | **'B 변형'(`DockedAtStation` 유지, `DwellRemainingSeconds <= 0 && !IsEventHoldActive` 시 자동 출발)** + **창 접힘(`Collapsed`) 시 펼쳐 확인할 때까지 대기하며 3.5절 미니 탭 알림 UI 표시** + `PendingStationHoldEntryIds` 조건부 재수화로 재실행 무데드락 보장(`IsAway`/오프라인 예외 유지, `Notification` 컷신 제외) | **오너 결정(D8·H3) + H1 · H2 · M5** — 1× 경제 편차 `0%`, 대화 미확인 유실 0건, 영구 정지 0건 동시 달성 |
| **D9** | 이벤트 강제 머무름 중 강제 출발 경로 | `[머무르기]` 버튼은 대화 후 머무름 예약만 토글, 우클릭 메뉴에 **`ViewMenuId.DepartNow`(`즉시 출발`)**를 신규 추가해 `GameSession.DepartNow()`(홀드+스토리 추적 원자 정리)로 비상 출발 | 초기 권장안 + **M4** — 대화 오조작 방지 + 실제 구현 가능한 비상 탈출구 확보 |
| **D10** | `.\run.cmd story` 초기 자원 지급량 및 디버그 API 위치 | 초기 `3,000G / 200톱니` + `[DEV]` `+5,000G/+500톱니` 지급 버튼, 모든 디버그 점프 헬퍼는 **`DesktopRail.Core.Dev.DevJumps`** 정적 클래스로 분리, `[DEV]` 버튼 클릭 투과 화이트리스트 등록 | 초기 권장안 + **M3 · L2** — 초반 경제 체감 보존 + 프로덕션 Core API 표면 오염 차단 |

---

## 10. 정차 연출 (피드백 8번)

> **2026-11-26 대체됨**: 이 절의 2단계 매핑(1× 원거리 접근 + 내부 도착 뒤 8초 감속, 고배속 내부 거리 75~100% 선형 접근)은 `docs/VIEW_RENDER_STUDY.md` 17절 "정류장 도착 시퀀스"로 바뀌었다. 감속 8초 상수와 선로 무슬립 원칙은 시퀀스 안에 그대로 남았다. 아래는 기록으로 둔다.

### 10.1 현재 동작의 한계 (`game/ExteriorView.cs`)

현재 `ExteriorView`는 `sim.LegProgressRatio >= 0.60`부터 `SmoothOut`으로 정류장을 `viewport.End.X + 40dp → centerStationX`까지 끌어당기고(`ExteriorView.cs:257-264`), `LegProgressRatio > 0.90`에서 속도를 미리 줄이다가(`ExteriorView.cs:71-75`) `ArriveAtStation()` 순간 `centerStationX`에 멈춘다.

- 1× 정상 속도(1역 ≈ 15분)에서는 60%~100% 구간이 **약 6분(360초)**에 달해 승강장이 화면 우측에 뜬 채 아주 느리게 기어오며, 반대로 20×·40× 고속 배속에서는 감속 구간이 너무 짧아 정류장이 중앙에 갑자기 달라붙어 보인다.
- 오너 피드백 방향: **멀리 있는 정류장은 "정차 연출 시작 거리"까지 일정한 속도로 가까워지다가, 내부 거리가 도착한 시점에(화면상 아직 먼 위치에서) 기차가 승강장에 스윽 감속해 멈추는 연출을 보여주기식으로 재생한다.**

### 10.2 내부 거리 ↔ 화면 표시 거리 2단계 매핑 (M2 · D7 반영)

Core 시뮬레이션과 시각 프레젠테이션을 명확히 분리하되, **승강장이 선로(침목) 위에서 미끄러지지 않도록 지면 스크롤 속도(`v0 = 68 * CurrentSpeedMultiplier * scale` px/s)와 물리적으로 동기화**한다(M2 반영).

```text
[1× 정상 속도 (speedScale <= 1): 선로 좌표계 완전 결속]
  • 감속 거리 D_brake = v0 * T_brake / 3   (T_brake = StationApproachMath.DefaultBrakeDurationSeconds = 5.6s, 기존 2.8s 대비 2배 확대 — 14.2절 참조, EaseOutCubic 초기 속도가 정확히 v0와 일치)
  • 화면 클램프: D_eff = min(D_brake, max(120 * scale, viewport.End.X - 72 * scale - centerStationX))
                 T_eff = 3 * D_eff / max(v0, 1)   (클램프 시에도 초기 속도 v0 연속성 유지)
  • BrakeStartX = centerStationX + D_eff
  • 주행 중 승강장 위치:
      pixelsPerDistUnit = 68 * (EconomyRules.BaseStopMinutes * 60) * scale
      stationX = BrakeStartX + (1.0 - LegProgressRatio) * pixelsPerDistUnit
      ※ stationX <= viewport.End.X + 120 * scale 일 때만 그린다 (약 도착 4~6초 전 화면 우측에서 자연 진입)
      ※ LegProgressRatio == 1.0 도달 순간 stationX == BrakeStartX (레일 침목과 100% 동일 속도로 접근)

[고속 배속 (speedScale > 1, 20×·40× 테스트 모드): 가시 예고 + 감속 레일 동기화]
  • 주행 중(0.75 <= LegProgressRatio < 1.0): 화면 우측 끝(viewport.End.X + 20dp) → BrakeStartX 선형 접근
  • 감속 시간 T_fast: 일반 정차 = clamp((DwellSeconds / speedScale) * 0.60, 0.35, T_eff)
                      강제 머무름(IsEventHoldActive) 또는 StayOnNextStation = max(T_fast, min(T_eff, 2.0))
  • 감속 구간 선로 스크롤 속도: v_brake(u) = (3 * D_eff / T_fast) * (1 - u)^2 로 승강장과 지면 동기화

[내부 도착 순간: TotalStops 증가 (ArriveAtStation 발생)]
  └── ExteriorView 시각 상태 = BrakingToStop 진입 (고정 실시간 연출)
        • 정류장 위치: x(u) = BrakeStartX - D_eff * (1 - (1 - u)^3)   (EaseOutCubic 스윽 안착)
        • 선로·바퀴·증기: 1×는 v0 * (1 - u)^2, 고속은 (3 * D_eff / T_fast) * (1 - u)^2 로 정확히 같은 프레임에 0 수렴
        • 완료 후: DockedAtStation / StayingAtStation 동안 centerStationX에 완전 정지
```

- **선로 속도 결속(M2)을 채택한 이유**:
  - 단순히 `LegProgressRatio 0.75→1.0`을 화면 폭에 매핑하면 1× 기준 225초 동안 승강장이 초당 ~2px로 기어가다가 도착 순간 초당 수백 px로 급가속해 레일 위를 미끄러지는 위화감이 생긴다.
  - `pixelsPerDistUnit = 68 * BaseStopMinutes * 60 * scale`과 `D_brake = v0 * T_brake / 3` 공식을 쓰면 1× 주행 중 승강장이 화면 우측 밖에서 **침목과 정확히 같은 속도 `v0`**로 등장해 `BrakeStartX`까지 들어온 뒤, 도착 순간 가속도 점프 없이 `v0 → 0`으로 부드럽게 멈춰 선다(`C¹` 속도 연속).
  - 반대로 40× 같은 고속 배속에서는 1역이 수십 초 안에 지나가므로 `0.75→1.0` 선형 예고 구간을 유지하되, 감속 중 지면 스크롤을 `(3 * D_eff / T_fast) * (1 - u)^2`로 승강장에 맞춰 슬립을 없앤다.
- **구현 메모 (H-1 정정)**: `TrainSimulation.CurrentLegDistance`의 단위는 분(minute)이 아니라 `EconomyRules.BaseStopMinutes`(15분) 기준 비율(첫 역 `FirstStopDistance = 0.67` ≈ 10.05분, 0구간 일반 역 `1.0` = 15분, 1구간 `1.25` = 18.75분)이다. 순수 수학 헬퍼 `StationApproachMath.PixelsPerLeg(currentLegDistance, scale)`에서 `68 * currentLegDistance * EconomyRules.BaseStopMinutes * 60 * scale`을 계산하도록 분리해 첫 역과 모든 구간에서 `d(stationX)/dt == -v0` 무슬립 연속성을 수치 미분 테스트(`StationApproachMathTests`)로 검증했다.

### 10.3 Core 시간 · 말풍선 · 엣지 케이스 처리

- **Core 정산 시점 불변 원칙**:
  - `TrainSimulation.ArriveAtStation()`의 운임·초과연료 정산, `SectionStops++`, `DwellRemainingSeconds = 60s` 시작, `StoryEngine.OnStationArrived()` 호출 시점은 **일절 지연하거나 바꾸지 않는다**.
  - 이유: `tools/economy_sim.py`와 GDD 4.4.11 표, 기존 92개 xUnit 테스트의 수학적 동치성을 그대로 유지하고, 창이 접힘(`Collapsed`)·오프라인·헤드리스 상태여도 경제 진행이 시각 연출에 종속되지 않게 하기 위함이다.
- **말풍선 시작 타이밍 조율 (`Main.cs` / `DialogueBubble`)** — *2차 개정(15.2절)으로 폐지: 말풍선은 사용자가 알림을 눌러 연 뒤에만 보이므로 감속 중 보류(`ShouldDelayBubble`)를 쓰지 않는다.*
  - 창이 펼쳐져 있고 역 도착 직후 `ExteriorView.IsBrakingToStop`이 재생 중일 때는 `u < 0.75`인 초반 감속 동안만 말풍선 표시를 잠시 보류하고(`canShowBubble` 조건), 열차가 승강장에 거의 안착한 `u >= 0.75`부터 떠오르게 한다.
  - 창이 접혀(`Collapsed`) 있던 중 도착해 이벤트 역 대기(`IsEventHoldActive == true`) 상태가 된 경우, 사용자가 미니 탭을 클릭해 창을 펼치면 감속 연출 없이 `centerStationX`로 즉시 스냅하고 대기 중이던 말풍선을 지체 없이 바로 표시한다(3.5절·11.2절 연동).
- **엣지 케이스 규칙**:
  - **오프라인 복귀 / 세이브 로드 / 큰 `dt`로 1프레임에 2역 이상 통과 (`deltaStops > 1`)**: 누적 연출을 재생하지 않고 현재 Core 상태(`Docked`/`Staying`이면 `centerStationX` 즉시 정지, `Running`이면 주행 중 위치)로 즉시 스냅한다.
  - **접힘(`Collapsed`) → 펼침 전환**: 접혀 있는 동안 지난 도착은 연출하지 않고 현재 상태로 스냅한다.
  - **연료 부족 정지(`StalledOutOfFuel`)**: 역 도착이 아니므로 정차 연출을 트리거하지 않고 기존 관성 감속(`_speedFactor → 0`)으로 선로 위에 정지한다.
  - **디버그 점프(`다음 역 직전 92%` / `다음 역 즉시 도착`)**: `다음 역 즉시 도착`은 `deltaStops == 1`이므로 `BrakeStartX → centerStationX` 스윽 정차 연출이 정상 재생되어, 개발 중에도 정차 연출을 1클릭으로 즉시 검증할 수 있다.


---

## 11. 이벤트 정류장 강제 머무름 (피드백 9번, H1 · H2 · H3 · M4 · M5 · L3 반영)

> **2차 개정(15절)**: 여기서 "말풍선 소비"는 "사용자가 마지막 줄까지 클릭해 닫음(또는 일지에서 직접 읽음)"을 뜻한다. 창이 펼쳐져 있어도 자동으로 넘어가 출발하지 않는다. 홀드 대상은 스토리 대화만이며(일상 대화 제외, 15.1절), 부재(잠금)·오프라인·큰 dt에서도 스토리 대화 역에 도착하면 멈추고, 부재·오프라인 진입이 홀드를 풀지 않는다(15.3절, 오너 지적으로 수정 — 11.1절의 "부재·오프라인은 즉시 해제" 규칙과 11.4절의 "경제 시뮬레이터 수정 불필요" 결론은 철회).

### 11.1 판단 기준: 어떤 정류장이 "대화가 있는 정류장"인가 (M5 · H3 반영)

`StoryEngine.OnStationArrived()`(`StoryEngine.cs:270-288`)는 정류장 도착 시 ① 핵심 승객 사연(`PassengerStory`), ② 정차 트리거 스토리 이벤트(`OnStationArrival` — 전조·승무원 합류·컷신), ③ 일반 앰비언트 대사(`Ambient`) 세 갈래를 평가한다.

- **강제 머무름 대상 (M5 반영)**:
  - **① 핵심 승객 사연 단계의 말풍선(`PassengerStory`)**, 또는 **② 정차 스토리 이벤트(`OnStationArrival`) 중 말풍선(`kind != cutscene`) 또는 강제 컷신(`displayMode == forced`)**이 1건 이상 발생한 정류장으로 한정한다.
  - **`Notification` 모드 컷신(`displayMode == notification`)은 추적 대상에서 제외한다(M5)**: 알림 배지만 띄우고 사용자가 원할 때 열어 보는 비강제 컷신까지 홀드에 묶이면, 알림을 누르기 전까지 열차가 무한 대기하는 부작용이 생기기 때문이다.
- **제외 대상 및 접힘(`Collapsed`) 동작**:
  - **일반 앰비언트(`Ambient`) 정차**: 모든 일반 정차마다 발동하므로 여기까지 강제 머무름을 걸면 방치 자동 순환(GDD 4.2)이 무너진다.
  - **접힘 상태(`Collapsed`, 오너 결정 — H3 변경)**: **창이 접혀 있는 상태에서 이벤트 역에 도착하면 대화를 자동으로 건너뛰지 않고 열차가 역에 머문 채 대기한다.** 사용자가 알림을 인지할 수 있도록 3.5절의 **접힘 미니 탭 알림 UI**(테두리 맥동 + 대기 배지 + `"대화 대기"` 라벨)를 표시하며, 사용자가 창을 펼쳐 대화를 확인하면 자동으로 출발한다.
  - **부재 모드(`Story.IsAway == true`, 화면 잠금 등) · 오프라인(`EnterOffline()`)**: 사용자가 자리를 비운 부재·오프라인 구간은 말풍선을 소비하지 않고 일지에만 기록하므로(`StoryEngine.cs:633, 705`), 기존대로 `!Story.IsAway`일 때만 강제 머무름을 발동하고 홀드 중 `SetAway(true)` 또는 `EnterOffline()`이 호출되면 즉시 해제해 장시간 방치 진행을 막지 않는다.
- **`GameSession.AutoHoldOnEventStation` 명시적 활성화 (기존 92개 테스트 보호)**:
  - 기존 xUnit 테스트(`SaveSnapshotTests`, `StoryEngineTests`)는 말풍선 소비 없이 `GameSession.Advance(큰 dt)`로 여러 역을 일괄 통과시킨다.
  - 따라서 `GameSession.AutoHoldOnEventStation`의 기본값은 `false`(헤드리스/배치 시뮬레이션 안전)로 두고, 말풍선·컷신 소비 UI가 연결된 `game/Main.cs` 세션 초기화에서 **`_session.AutoHoldOnEventStation = true`**를 명시적으로 켠다.

### 11.2 상태 분리 및 생명주기 흐름 — 정차 연장 'B 변형' (H1 · H2 · H3 반영)

오너 결정(**"대화가 끝날 때까지 정차를 늘림(자동 출발)"**)과 교차 검토(H1·H2)를 반영해, **`StayingAtStation` 상태를 빌려 쓰지 않고 `DockedAtStation` 상태의 정차 만료 조건을 확장하는 'B 변형'**을 채택한다.

- **핵심 동작 규칙 (H1 반영)**:
  - 이벤트 역 도착 시 `TrainSimulation.MotionState`는 **`DockedAtStation`을 그대로 유지**하고 `IsEventHoldActive = true` 플래그만 켠다(`StayOnNextStation` 값 보존).
  - 정차 중 `DwellRemainingSeconds`(기본 60초)는 평소대로 카운트다운되어 `0`에서 멈춘다.
  - **`DockedAtStation` 자동 출발 조건**: `DwellRemainingSeconds <= 0 && !IsEventHoldActive`.
    - `StayOnNextStation == true`면 기존과 동일하게 `StayingAtStation`으로 전환(사용자 머무르기 예약 존중).
    - `StayOnNextStation == false`면 `Running`으로 자동 출발한다.
  - **결과**:
    - 1× 정상 속도에서 대화가 12초 만에 끝나면 `IsEventHoldActive`가 `false`가 되어도 남은 48초 기본 정차를 채운 뒤 출발하므로 **1× 경제 시뮬레이터와 정차 시간 차이가 정확히 0**이다.
    - 40× 고속 배속이거나 대화가 60초를 넘거나 창이 접혀 사용자가 나중에 확인하는 경우에는 `DwellRemainingSeconds == 0`에 도달한 채 대기하다가, 대화가 끝나는 순간(`ReleaseEventHold()`) 즉시 `Running`으로 자동 출발한다.

```mermaid
sequenceDiagram
    participant Sim as TrainSimulation
    participant GS as GameSession
    participant Story as StoryEngine
    participant UI as DialogueBubble / Cutscene / MiniTab

    Sim->>GS: StationArrived(arrival)
    GS->>Story: OnStationArrived(sim, arrival)
    Story-->>GS: StationArrivalNarrativeResult(HasBlockingDialogue, EntryIds)
    alt AutoHoldOnEventStation && HasBlockingDialogue && !IsAway
        GS->>Sim: EnterEventHold()
        Note right of Sim: MotionState = DockedAtStation 유지<br/>IsEventHoldActive = true<br/>(DwellRemainingSeconds 60s 정상 카운트)
        Story->>Story: TrackStationHoldEntries(EntryIds)
        Note right of UI: 접힘 상태면 3.5절 미니 탭 알림(맥동+배지)<br/>펼침 상태면 말풍선/강제 컷신 재생
    end
    loop 말풍선 / 강제 컷신 소비 (Notification 컷신 제외)
        UI->>Story: AcknowledgeBubble(entryId) / CompleteCutscene(sourceId)
    end
    Story-->>GS: StationHoldEntriesCleared (추적 항목 0건)
    GS->>Sim: ReleaseEventHold()
    alt !IsEventHoldActive
        Note right of Sim: No-op (이미 해제됨 — M4)
    else StayOnNextStation == true && DwellRemainingSeconds <= 0
        Note right of Sim: MotionState = StayingAtStation (사용자 예약 존중)
    else DwellRemainingSeconds <= 0
        Note right of Sim: IsEventHoldActive = false<br/>MotionState = Running (즉시 자동 출발)
    else DwellRemainingSeconds > 0
        Note right of Sim: IsEventHoldActive = false<br/>남은 DwellRemainingSeconds 소진 후 자동 출발
    end
```

- **세이브/로드(Phase 3D) 안전 규칙 — 접힘 대기 보존 + 영구 정지(데드락) 원천 차단 (H2 · H3 반영)**:
  - `DockedAtStation`을 유지하므로 `MotionState`가 잘못된 `StayingAtStation`으로 저장되는 문제(H2)가 구조적으로 사라진다.
  - 창이 접힌 채 대화를 아직 확인하지 않고 앱을 종료·재실행한 경우에도 알림을 잃지 않으면서 데드락을 막기 위해, `StoryStateSnapshot`에 **`public List<string> PendingStationHoldEntryIds { get; init; } = new();`**(`SchemaVersion = 1` 유지, 기본 빈 리스트)를 저장한다.
  - `GameSession.RestoreSnapshot` / `FromSnapshot` 복원 규칙:
    1. `Sim.MotionState == DockedAtStation` **AND** `AutoHoldOnEventStation == true` **AND** `PendingStationHoldEntryIds` 중 `Story.Journal`에 여전히 **미확인(unread) 상태로 존재하는 항목이 1건 이상**일 때만, 해당 미확인 `Journal` 항목을 `_bubbleQueue`로 재수화(re-hydrate)하고 `TrackStationHoldEntries` + `Sim.EnterEventHold()`를 재무장한다.
    2. 위 조건 중 하나라도 거짓이면(이미 읽었거나, 주행 중이거나, 구 세이브이거나, `Journal`에서 항목을 찾을 수 없으면) `IsEventHoldActive = false`로 초기화하고 홀드를 걸지 않는다.
  - 이로써 **접힘 상태에서 종료→재실행해도 미확인 이벤트 대화를 놓치지 않으면서(H3), 소비할 말풍선이 없는 영구 정지(H2)는 100% 불가능**해진다(전용 xUnit 테스트로 보증).

### 11.3 확장 뷰 `[머무르기]` 버튼 · 비상 출발 · 구간 전환 연동 (M4 반영)

3.2절에서 확정한 확장 뷰 헤더 `[머무르기]` 버튼 및 기본 바 `머무름` 버튼이 `IsEventHoldActive` 상태에서도 일관되게 동작하도록 규칙을 정의한다.

| `IsEventHoldActive` | `StayOnNextStation` | 버튼 라벨 | 클릭 시 `ToggleStay()` 동작 |
|---|---|---|---|
| `false` | `false` | `머무르기` (정차/주행) | `StayOnNextStation = true` (정차 중이면 정차 만료 시 `StayingAtStation` 유지) |
| `false` | `true` | `머무름✓` (주행) / `출발` (정차) | `StayOnNextStation = false` (정차 중이면 즉시 `Running` 출발) |
| `true` (대화 진행 중) | `false` | `대화 중` (하늘+황동 강조) | **출발시키지 않고** `StayOnNextStation = true` 예약만 토글(대화 끝나도 계속 머무름) |
| `true` (대화 진행 중) | `true` | `대화·머무름✓` | **출발시키지 않고** `StayOnNextStation = false` 해제(대화+기본 정차 끝나면 자동 출발) |

- 버튼에 마우스를 올리면 `HoverTooltip`(4.1절)으로 `"이벤트 대화 중에는 자동으로 역에 머무릅니다. 클릭하면 대화 종료 후 계속 머무를지 예약할 수 있습니다."`를 안내한다.
- **비상 출발 및 상태 정리 규칙 (M4 반영)**:
  - 우클릭 메뉴에 **`ViewMenuId.DepartNow`**(`즉시 출발`, 정차/홀드 중 활성)를 신규 추가한다(3.4절 연동).
  - UI의 비상 출발은 `TrainSimulation.DepartNow()`를 직접 부르지 않고 **`GameSession.DepartNow()`**를 호출해 `Story.ClearStationHoldEntries()`와 `Sim.DepartNow()`(`IsEventHoldActive = false`, `StayOnNextStation = false`, `MotionState = Running`)를 원자적으로 함께 정리한다.
  - **`TrainSimulation.ReleaseEventHold()`**는 `!IsEventHoldActive`이면 즉시 no-op 반환해, 이미 출발·전환된 뒤에 늦게 들어온 해제 신호가 상태를 덮어쓰지 않게 한다.
  - **`TrainSimulation.AdvanceSection()`** 및 `GameSession`의 구간 전환 경로에서도 `IsEventHoldActive = false`와 `Story.ClearStationHoldEntries()`를 반드시 호출한다.

### 11.4 경제 시뮬레이터(`tools/economy_sim.py`) 가정에 미치는 영향 (H1 · L3 반영)

`python tools/economy_sim.py` 실측 기준(GDD 4.4.11 표와 동일) 0구간(기쁨, 목표 **`7h`**, 28정차, 4×4, 톱니 120) 달성 시간은 다음과 같다.

- **방치 · 최저가 구매**: `6.5h` / **평균 · 최저가 구매 (보정 기준)**: `5.7h` / **적극 · 최저가 구매**: `4.5h`
- `tools/economy_sim.py:49`는 매 정차마다 `DWELL_MIN = 1`(60초)을 가정한다(0구간 28정차 = 정차 총 28분).
- **'B 변형'(`DockedAtStation` 유지 + `DwellRemainingSeconds <= 0 && !IsEventHoldActive`) 적용 결과**:
  - 1× 정상 속도에서 이벤트 역 대화(1~3줄 ≈ `6~18초`)는 기본 정차 `60초` 안에 끝나므로 정차 시간이 단축되지 않는다. 따라서 **1× 정상 플레이 기준 경제 시뮬레이터와의 정차 시간 편차는 정확히 `0`(0%)**이다.
  - 창이 접혀 있거나 사용자가 대화를 오래 읽을 때만 해당 역 정차가 60초 이상으로 연장되며, 정차 중에도 연료실·공방은 계속 생산한다.
- **결론**: `tools/economy_sim.py`와 GDD 4.4.11 표를 수정할 필요가 전혀 없다.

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

### 12.2 디버그 UI 진입점 (비포커스 창 · 클릭 투과 호환, M3 반영)

- **마우스 클릭 기반 메뉴를 기본 진입점으로 채택한 이유**: DesktopRail은 `WS_EX_NOACTIVATE` 비포커스 오버레이 창이므로, 키보드 단축키는 창 포커스가 없을 때 동작하지 않고 전역 후킹에 묶으면 다른 앱 단축키와 충돌한다.
- **UI 배치 및 클릭 투과 처리 (`--dev-story` 활성 시에만 표시, M3 반영)**:
  1. **`[DEV 40×]` 미니 버튼 (`_devBtnRect`, `58×20dp`)**:
     - **기본 바 (`NormalBar`)**: HUD 우측 상단(또는 HUD 내부 우측 상단 모서리)에 배치하되, `_hudRect` 밖에 걸치는 경우 `Main._Process()`의 클릭 투과 판정에 **`overDevBtn = _devStoryMode && _devBtnRect.HasPoint(local)`를 반드시 포함**해(`overAny = overHud || overPanel || overBubble || overBadge || overDevBtn`) 클릭이 뒤쪽 창으로 새지 않게 보장한다(M3).
     - **패널형 확장 뷰**: 24dp 상태 스트립이 헤더에 통합되었으므로(3.2절), 헤더 우측 `[∨]` 접기 버튼 왼쪽 또는 `contentRect` 우측 상단 모서리(`_panelRect` 내부)에 배치해 클릭 투과와 겹침을 동시에 피한다.
     - **외부 주행 뷰 (`ExteriorView`)**: 우측 상단 `[◀ 패널]` 호버 버튼(3.4절) 왼쪽에 인접 배치하거나 우클릭 메뉴를 사용한다.
     - 클릭 시 `PopupMenu`(`_devMenu`)를 띄운다.
  2. **우클릭 메뉴 하단 `[DEV] 테스트 단축` 서브메뉴**: 순수 풍경 모드·기본 바·확장 뷰 어디서든 우클릭만으로 배속 전환·다음 역 점프를 바로 실행할 수 있다.

### 12.3 디버그 점프 액션 목록 (`DesktopRail.Core.Dev.DevJumps`, L2 반영)

`GameSession`의 공개 프로덕션 API 표면을 디버그 메서드로 오염시키지 않기 위해, 모든 디버그 점프 헬퍼를 별도 네임스페이스의 정적 클래스 **`DesktopRail.Core.Dev.DevJumps`** (`src/DesktopRail.Core/Dev/DevJumps.cs`)로 분리한다(L2). `TrainSimulation.SetLegProgressRatioForDev(double)` 같은 내부 조정 메서드는 `internal`로 제한해 `DevJumps` 외 프로덕션 코드에서 직접 호출할 수 없게 한다.

| 메뉴 항목 | 동작 및 호출 API | 주요 테스트 용도 |
|---|---|---|
| **배속 변경** (`1× / 5× / 20× / 40× / 100×`) | `_simSpeedScale` 실시간 변경 | 40~100×로 빠르게 이동 후 `1×`로 내려 정차 연출·강제 머무름 육안 확인 |
| **다음 역 직전으로 이동 (92%)** | `DevJumps.SetLegProgressRatio(session, 0.92)` | 승강장 접근 → `BrakeStartX` → 스윽 정차 연출 전체 시퀀스 즉시 확인 |
| **다음 역 즉시 도착** | `DevJumps.JumpToNextStation(session)` | 현재 정차·강제 머무름·정지 해소 후 다음 역에 1회 도착 처리(운임·사연·정차 연출 정상 발동) |
| **다음 사연/이벤트 정류장으로 점프** | `DevJumps.JumpToNextStoryStop(session)` | 일반 앰비언트 역을 건너뛰어 다음 핵심 사연 단계나 전조 이벤트 정차까지 순차 진행(도감·일지·강제 머무름 집중 검증) |
| **+1시간 경과 (첫 승무원 등)** | `DevJumps.AdvanceElapsed(session, 3600.0)` | 누적 시간 이벤트(`ch0_first_crew`, 3600초) 즉시 검증 |
| **자원 지급 (+5,000G / +500톱니)** | `session.Sim.GrantResources(5000, 500)` | 업그레이드·칸 증설 Before/After 및 승무원 유료 배치 즉시 검증 |
| **연료 부족 정지 유발** | `DevJumps.TriggerFuelStall(session)` | `FuelTank = 0` + 1초 틱으로 `StalledOutOfFuel` 및 첫 정지 튜토리얼 컷신 즉시 검증 |
| **0구간 사연 4 완료 직전 점프 (27→28정차)** | `DevJumps.JumpToSectionClimaxReady(session)` | 0구간 사연 4개·재료 4종·도감 9종 전체 해금 및 Phase 3C 감정 조율 직전 상태 즉시 검증 |

- **디버그 점프의 안전 규칙 (L2 반영)**:
  - `DevJumps.JumpToNextStation`과 `DevJumps.JumpToNextStoryStop`은 `TrainSimulation` 내부 숫자를 임의로 덮어쓰는 대신, **실제 `ArriveAtStation()` / `GameSession.Advance()` 경로를 정식으로 밟아** 운임 정산·사연 진행·전조 이벤트·도감 해금·일지 기록이 실플레이와 100% 동일한 불변식을 유지하도록 구현한다.
  - **`DevJumps.AdvanceElapsed(session, seconds)`의 이벤트 홀드 상호작용 (L2)**: `+1시간 경과` 루프 도중 중간 이벤트 역에 걸려 시간이 멈추지 않도록, 진입 시 현재 `session.AutoHoldOnEventStation` 값을 저장해 일시적으로 `false`로 전환하고 기존 홀드(`session.DepartNow()` 또는 `ClearStationHoldEntries`)를 정리한 뒤 시간 전진 루프를 완료하고, `finally` 블록에서 원래 `AutoHoldOnEventStation` 값을 복원한다.
  - `DevJumps.JumpToNextStoryStop`·`DevJumps.JumpToSectionClimaxReady`도 동일하게 중간 역 건너뛰기 동안에는 `AutoHoldOnEventStation`을 일시 우회하되, **목표 이벤트 역 도착 직전 1회에만 원래 설정을 복원해 강제 머무름을 정상 발동**시켜 점프 직후 목표 정류장의 대화를 바로 볼 수 있게 한다.

---

## 13. 교차 검토 반영 기록 (2026-11-25, Claude Opus)

Phase 3B-2 설계 초안(v0.3.1, 1~12절)에 대해 Claude Opus 교차 검토에서 제기된 총 **19건**(심각 4 · 중간 7 · 경미 8)과 오너 결정 3건을 모두 확인해 반영했다.

| 번호 | 심각도 | 지적 요지 | 처리 | 반영 요약 |
|---|---|---|---|---|
| **H1** | 높음 | D8 A안(대화 종료 즉시 출발)이 1× 정차를 60초→6~18초로 단축하고 D8 B안과 충돌 | **반영** | 오너 결정 + 'B 변형' 채택: `DockedAtStation`을 유지하고 `DwellRemainingSeconds <= 0 && !IsEventHoldActive` 조건으로 자동 출발해 1× 경제 편차 `0%` 달성(11.2·11.4절). |
| **H2** | 높음 | `StayingAtStation`을 빌려 쓰면 저장/복원 시 말풍선 없이 영구 정지(데드락) 발생 | **반영** | `DockedAtStation` 유지로 잘못된 `StayingAtStation` 저장을 원천 제거하고, `PendingStationHoldEntryIds`는 미확인 `Journal` 존재 시에만 조건부 재수화(11.2절·`EventStationHoldTests`). |
| **H3** | 높음 | 창 접힘(`Collapsed`) 상태에서 말풍선 미소비로 열차가 무한 대기할 위험 | **오너 결정으로 변경** | 오너 결정에 따라 **접힘 중에도 펼쳐 확인할 때까지 역에서 대기**하되, 사용자가 알아차릴 수 있는 **3.5절 접힘 미니 탭 알림 UI**(테두리 맥동·배지·`"대화 대기"` 라벨·저전력 12Hz)와 3D 재수화를 추가(`IsAway`/오프라인 예외 유지). |
| **H4** | 높음 | 패널형 확장 뷰에서 게이지 뷰 숨김 시 `_handleRect`/`_stayBtnRect`/`_exteriorBtnRect` 유령 클릭 및 `_hudRect` 의존 앵커(토스트·말풍선·배지) 깨짐 | **반영** | 숨김 시 `_hudRect` 및 3개 내부 버튼 rect를 `Rect2.Zero`로 초기화하고 `hudVisible = _hudRect.Size.X > 1f` 기준으로 클릭·배치·토스트/말풍선/배지 폴백 앵커를 명시(3.3절). |
| **M1** | 중간 | `ViewMenuId.ToggleHud`(`Main.cs:1504`)가 `ApplyState`를 호출하지 않아 외부 뷰 탭 잔류 제3경로 존재 | **반영** | 1.1절·3.4절·Step 5에 `ToggleHud`의 `ApplyState(_state)` 호출 보강을 3번째 버그 경로로 명시. |
| **M2** | 중간 | `0.75→1.0` 비율 매핑이 1× 지면 스크롤 속도(`68·speed·scale`)와 불일치해 승강장이 미끄러짐 | **반영** | 1×는 `pixelsPerDistUnit`·`D_brake = v0·T/3`로 선로 좌표계에 완전 결속(`C¹` 속도 연속), 고속 배속은 감속 중 레일 속도를 `(3·D/T_fast)(1-u)^2`로 동기화(10.2절). |
| **M3** | 중간 | 기본 바에서 `_hudRect` 바깥에 둔 `[DEV]` 버튼이 클릭 투과되어 눌리지 않는 문제 | **반영** | `overDevBtn = _devStoryMode && _devBtnRect.HasPoint(local)`을 클릭 투과 화이트리스트에 등록하고 확장 뷰에서는 `_panelRect` 내부에 배치(12.2절). |
| **M4** | 중간 | 우클릭 `ViewMenuId.DepartNow` 미존재, `DepartNow`/`AdvanceSection` 시 `StoryEngine` 추적 잔류, `ReleaseEventHold` 비활성 시 안전 가드 누락 | **반영** | `ViewMenuId.DepartNow` 신규 추가(3.4절), `GameSession.DepartNow()`·`AdvanceSection()` 원자 정리 및 `!IsEventHoldActive` 시 `ReleaseEventHold()` no-op 규칙 명시(11.3·7.1절). |
| **M5** | 중간 | `Notification` 모드 컷신(`displayMode == notification`)까지 이벤트 홀드 추적에 포함되면 비강제 알림이 열차를 막음 | **반영** | 이벤트 홀드 추적 대상을 말풍선 및 `Forced` 컷신으로 한정하고 `Notification` 컷신은 제외(11.1절·`EventStationHoldTests`). |
| **M6** | 중간 | 43% 높이에 24dp 스트립+104dp 푸터를 넣으면 단면 뷰포트가 좁아지고 720p/125%에서 최소 360dp가 55%를 초과 | **오너 결정으로 변경** | 오너 결정에 따라 43%안을 철회하고 **기존 `40~60%`(기본 `45%`) 설정을 패널·외부 뷰 공용**으로 통합, 24dp 스트립을 헤더 중앙에 병합(3.2절), 최소 높이에 `55%` 상한 적용(3.3절), 푸터를 `96dp`로 압축(5.1절). |
| **M7** | 중간 | `ui_glossary.json` 문구에 `+15%/Lv` 등 경제 상수가 하드코딩되어 밸런스 수정 시 드리프트 위험 | **반영** | `{fuelStepPct}` 등 7종 플레이스홀더로 치환(`GlossaryTokens.cs`), 중복 C# 전체 테이블 제거(D5) + xUnit 키/토큰 검증(`GlossaryDataTests.cs`) + 단문 폴백 적용(4.3·4.4절). |
| **L1** | 경미 | Core `MetricDelta`에 한국어 `Label`/`Unit` 문자열이 포함되어 Core 순수성 훼손 | **반영** | `MetricId` enum으로 교체하고 한국어 라벨·단위 포맷팅을 `game/MetricFormatter.cs`로 분리(5.2·7.1절). |
| **L2** | 경미 | 디버그 점프 메서드가 `GameSession` 공개 API를 오염시키고 `AdvanceElapsed(3600)`의 홀드 상호작용 미명시 | **반영** | `DesktopRail.Core.Dev.DevJumps` 정적 클래스로 분리하고 `AdvanceElapsed`의 임시 `AutoHoldOnEventStation` 우회·`finally` 복원 규칙 명시(12.3·7.1절). |
| **L3** | 경미 | 11.4절에 `economy_sim.py` 실제 출력과 다른 추정 수치(`목표 6.7h`, `-13분/-3.2%`) 기재 | **반영** | `python tools/economy_sim.py` 실측값(기쁨 목표 `7h`, 평균·최저가 `5.7h`, 방치 `6.5h`, 적극 `4.5h`)으로 정정하고 'B 변형'의 1× 정차 편차 `0%` 명시(11.4절). |
| **L4** | 경미 | 0구간 도감 1번 `고철 열차의 시동 열쇠`가 `story_ch0.json`에 미등장 | **반영** | `story_ch0.json`에 직접 등장하는 `태엽 소녀의 등 태엽`(`codex_art_girl_clockwork`, 가칭·대본 검수)으로 교체(6.2절). |
| **L5** | 경미 | 사연 물건 4종이 감정 재료와 같은 `completedStory` 시점에 동시 해금되어 발견 리듬 저하 | **반영** | `storyStepReached` 해금 조건과 `StoryEngine.HasReachedStoryStep`을 추가해 각 물건 첫 등장 `stepIndex`(사연 1 step 2, 사연 2~4 step 1)에 먼저 해금되도록 분리(6.1·6.2절). |
| **L6** | 경미 | 외부 주행 뷰에서 패널로 돌아오는 경로가 우클릭 메뉴뿐이라 발견성 부족 | **반영** | `ExteriorView` 우측 상단에 마우스 호버 시 나타나는 반투명 `[◀ 패널]` 복귀 버튼 추가(3.4절). |
| **L7** | 경미 | 패널(40~45%)과 강제 컷신(55%) 전환 시 창 높이 변동(점프감) 우려 | **반영** | 강제 컷신 55% 유지(D6)를 확정하되 Step 5 플레이테스트 확인 항목으로 기록(8·9절). |
| **L8** | 경미 | 업그레이드 호버 툴팁의 버프 반영 줄이 부수 효과(기관실 연료 소비 등)에 섞이면 오해 유발 | **반영** | 버프 반영 보조 줄을 주 지표(`Primary`)에만 한정해 표시하도록 명시(5.1·9절). |

### 13.2 구현 교차 검토 반영 기록 (2026-11-25, Claude Opus)

Step 1~8 구현 커밋(`429b2f5`, `a0c2c9d`, `3763b60`)에 대한 Claude Opus 독립 구현 교차 검토 지적 **10건**(높음 1 · 중간 2 · 낮음 7)과 추가 권장 테스트 **8건**을 검토해 반영했다.

| 번호 | 심각도 | 지적 요지 | 처리 | 반영 요약 / 미반영 사유 |
|---|---|---|---|---|
| **H-1** | 높음 | 1× 정차 접근 공식에서 `CurrentLegDistance`를 분(minute) 단위로 오해해 `EconomyRules.BaseStopMinutes`(15분) 곱셈이 누락되어 승강장이 레일보다 15배 느리게 기어오다 도착 순간 급가속 | **반영** | 순수 수학 헬퍼 `src/DesktopRail.Core/StationApproachMath.cs`를 분리해 `PixelsPerLeg = 68 * currentLegDistance * EconomyRules.BaseStopMinutes * 60 * scale` 및 `ComputeBrakingStationX`/`ComputeBrakingSpeedPx`를 `ExteriorView.cs`에 적용, 10.2절 구현 메모 정정, `StationApproachMathTests` 수치 미분 테스트 추가. |
| **M-1** | 중간 | `run.cmd`의 `shift`가 `%0`까지 밀어 저장소 루트가 아닌 폴더에서 `story`/`fast`/`rich` 실행 시 `%~dp0`가 현재 폴더로 바뀌는 회귀 | **반영** | `run.cmd` 시작 직후 `set "ROOT=%~dp0"`로 경로를 고정하고 모든 `shift`를 `shift /1`로 교체, 마지막 실행 줄을 `"%ROOT%game"`으로 변경. 저장소 밖 폴더(`docs/`)에서 기본/`story`/`fast`/`rich`/`story --dev-speed=100` 호출 시 `--path "...\phase-3b2\game"` 및 인자 전개 실측 검증 완료. |
| **M-2** | 중간 | 패널 뷰(`_hudRect == Zero`)에서 지속 오류(`_storyLoadError`, `_listenerError`)가 패널 하단 배너로 폴백되어 구역 상세 96dp 푸터·도감 2행 카드를 상시 가림 | **반영** | `Main.cs`에서 `HasPersistentError`가 참이면 탭 바 바로 아래 20dp 전용 경고 스트립을 배치하고 `_expandedContentRect` 시작 Y를 `Px(42)→Px(62)`로 내려 본문 겹침 0px 달성. 일시 토스트는 헤더 중앙 요약 슬롯에 우선 표시하고, 좁은 창 폴백도 하단이 아닌 본문 상단 경계로 이동. |
| **L-1** | 낮음 | 작은 화면(1280×720·125%)에서 패널 오른쪽 여유가 부족할 때 말풍선·배지 안쪽 폴백이 하단 구역 상세 푸터를 가릴 가능성 | **미반영 (실기 확인 항목 유지)** | 안쪽 폴백을 헤더 아래로 옮기면 도감 상단 컨트롤 바·구역 상세 단면 뷰포트 상단을 가리는 트레이드오프가 있으며, 1080p·1440p 기준에서는 패널 오른쪽 여유가 충분함. 보고서 제안대로 오너 실기 확인 항목(5절 #3)으로 두고 필요 시 좌표 조정. |
| **L-2** | 낮음 | 우클릭 `창 크게 보기`(`ViewMenuId.ToggleSize`)가 패널 뷰에서 해제 시 작은 외부 뷰로 가고, 기본 바에서 켤 때 `hideHud`가 다른 외부 뷰 진입 경로와 불일치 | **반영** | `Main.cs` `OnViewMenu(ToggleSize)`에서 패널·확장 외부 뷰 해제 시 `SwitchToNormalBar()`, 기본 바에서 켤 때는 `SwitchToExteriorView(expanded: true, hideHud: true)`로 통일. |
| **L-3** | 낮음 | `--dev-speed` CLI 옵션이 `--dev-story`/`--dev-fast` 없이 단독 전달돼도 배속이 변경됨 | **반영** | `Main.cs` `_Ready()`에서 `TryParseDevSpeed` 호출을 `(_devStoryMode || devFastMode)` 조건 안으로 제한. |
| **L-4** | 낮음 | 시작 시 `CodexLoader.Validate`가 호출되지 않고, `new CodexCatalog(codexChapters)`가 `try/catch` 밖에 있어 중복 ID 시 시작 실패 위험 | **반영** | `Main.cs` `InitializeSession`에서 `CodexLoader.Validate(codexChapters, chapters)` 결과를 `GD.PushWarning`으로 기록하고 `new CodexCatalog(codexChapters)`를 `try/catch`로 감싸 예외 시 `CodexCatalog.Empty`로 안전 폴백. |
| **L-5** | 낮음 | 실행 중 `EnterOffline`은 홀드를 해제하는 반면 앱 종료 후 `LoadAndSettle` 복원은 오프라인 정산 후에도 미확인 일지 조건부 재수화를 수행하는 정책 차이 | **미반영 (현행 정책 유지·문서화)** | `ApplyOffline`은 자원 정산만 수행하고 `DockedAtStation` 위치를 이동시키지 않으므로, 앱 종료 후 재실행 시 미확인 대화를 놓치지 않도록 H2/H3 재수화를 유지하는 기존 계약(`EventStationHoldTests`)을 보존함. `GameSession.LoadAndSettle` XML 주석에 의도를 명시하고 테스트 #7로 동작을 고정했으며, Phase 3D 저장 연결 시 오너 최종 확인 항목으로 기록(`docs/HANDOFF.md`). |
| **L-6** | 낮음 | 패널 열림 동안 `InteriorView`가 매 프레임 `GetUpgradePreview`/`GetAddCarPreview`를 호출하고 `HoverTooltip`이 `LiveLine` 변경 시 본문·메타까지 재줄바꿈 | **반영** | `HoverTooltip.cs`에서 정적 `Body`/`Meta` 캐시와 동적 `LiveLine` 캐시를 분리. `InteriorView.cs`에 상태 키 기반 `GetCachedUpgradePreview`/`GetCachedAddCarPreview`를 도입해 변화 없는 프레임의 컬렉션 재할당 제거. |
| **L-7** | 낮음 | ① `StoryEngine.HasReachedStoryStep` 조회가 `GetOrCreateProgress`로 빈 장 항목 생성, ② 좁은 창 `[DEV]` 폴백이 도감 `[다음 ▶]`과 겹칠 수 있음, ③ `docs/HANDOFF.md`의 Phase 3B-2 상태 미갱신 | **반영** | ① `StoryEngine.HasReachedStoryStep`을 `_chapterProgress.TryGetValue` 무부작용 조회로 변경, ② `Main.cs` 패널 확장 헤더에서 `_devStoryMode` 시 `[DEV]` 폭을 먼저 확보해 항상 헤더 내부 배치, ③ `docs/HANDOFF.md`를 구현·대본·교차 검토 완료(xUnit 135개, 오너 실기 확인 대기) 상태로 갱신. |

#### 추가 권장 테스트 8건 처리 결과 (총 xUnit 125 → **135개**, 기존 125개 무수정)

| # | 검토 권장 항목 | 처리 | 파일 / 검증 방법 |
|---|---|---|---|
| 1 | 1× 승강장 접근 속도 = 레일 속도 수치 미분 검증(첫 역·0/1구간) | **추가 (4케이스)** | `tests/DesktopRail.Core.Tests/StationApproachMathTests.cs` (`Approach1x_StationVelocityMatchesRailScrollSpeed_AcrossFirstStopAndSections` 3 `[InlineData]` + `BrakingToStop_VelocityMatchesDerivativeOfPosition_AndIsContinuousAtArrival`) |
| 2 | 강제(`Forced`) 컷신 정차 이벤트 홀드 발동·`CompleteCutscene` 해제 | **추가** | `tests/DesktopRail.Core.Tests/EventStationHoldTests.cs` (`ForcedCutsceneOnStationArrival_HoldsUntilCompleteCutscene_ThenAutoDeparts`) |
| 3 | `MarkJournalRead` / `MarkAllJournalRead` 경로 홀드 해제·자동 출발 | **추가** | `tests/DesktopRail.Core.Tests/EventStationHoldTests.cs` (`EventStationHold_MarkJournalReadAndMarkAllJournalRead_ReleaseHoldAndAutoDepart`) |
| 4 | 도착 시 `StayOnNextStation == true` 유지 및 홀드 중 예약 해제 후 출발 | **추가** | `tests/DesktopRail.Core.Tests/EventStationHoldTests.cs` (`EventStation_ArrivingWithStayPreReserved_KeepsStayOrAutoDepartsWhenUnreservedDuringHold`) |
| 5 | `DepartNow()` 직후 이전 역 말풍선 늦은 확인이 다음 홀드를 해제하지 않음 | **추가** | `tests/DesktopRail.Core.Tests/EventStationHoldTests.cs` (`LateAcknowledgeAfterDepartNow_DoesNotReleaseNextEventStationHold`) |
| 6 | 큰 `dt` 1회(`Advance(3600)`)가 첫 이벤트 역에서 멈추고 `TotalStops == 1` | **추가** | `tests/DesktopRail.Core.Tests/EventStationHoldTests.cs` (`LargeSingleAdvance_WithAutoHoldEnabled_StopsAtFirstEventStation`) |
| 7 | `LoadAndSettle` 재수화 vs 실행 중 `EnterOffline` 정책 고정(L-5) | **추가** | `tests/DesktopRail.Core.Tests/EventStationHoldTests.cs` (`LoadAndSettle_AfterLongOffline_RetainsRehydrationPolicyWhileRuntimeEnterOfflineReleasesHold`) |
| 8 | `run.cmd` 저장소 밖 폴더 실행 확인 | **실측 검증 (xUnit 제외)** | 배치 스크립트 경로 해석 항목으로 xUnit 대상이 아님. 저장소 하위 폴더(`docs/`)에서 임시 mock 실행 파일로 원본 `run.cmd`의 기본/`story`/`fast`/`rich`/`story --dev-speed=100` 호출 시 `--path "...\phase-3b2\game"` 및 인자 전개 정상 확인. |

---

## 14. 오너 실기 피드백 1차 반영 (2026-11-25)

실기 플레이테스트에서 보고된 4개 항목을 수정·검증했다.

### 14.1 확장 창 높이 메뉴 비활성화 버그 수정 (`game/Main.cs`)

- **근본 원인**:
  - `SetupMenus()`에서 `_viewMenu.AddSubmenuNodeItem("확장 창 높이", _viewHeightMenu)` 호출 시 `id` 인자를 생략해 Godot 4 `PopupMenu` 기본값 `-1`이 전달되었다.
  - Godot 4 `PopupMenu`는 `id == -1`이면 현재 `ItemCount`(항목 인덱스)를 ID로 자동 부여한다. `"확장 창 높이"`가 **index 10**에 추가되면서 **자동 ID `10`**을 차지했다.
  - 그런데 `ViewMenuId.DepartNow`의 정수 값도 **`10`**(index 12)이었다. 매번 메뉴 갱신 시 `UpdateMenus()`의 `_viewMenu.SetItemDisabled(_viewMenu.GetItemIndex((int)ViewMenuId.DepartNow), !canDepartNow)`가 항목을 위에서부터 검색해 `즉시 출발`(index 12) 대신 **index 10(`확장 창 높이`)를 먼저 찾아 주행 중(`canDepartNow == false`)마다 비활성화**했다.
  - 같은 구조로 `AddSeparator()`(자동 ID 2, 8 등) 역시 0부터 시작하는 `ViewMenuId` enum(`ToInterior = 2`, `ToggleSize = 8`)과 충돌하고 있었다.
- **수정**:
  - `TrayMenuId`(`101+`), `ViewMenuId`(`201+`), `DevMenuId`(`301+`)로 ID 대역을 분리해 자동 ID(`0..20`)와 충돌 가능성을 원천 차단했다.
  - 모든 `AddSubmenuNodeItem` 호출에 명시적 ID(`TrayMenuId.HeightSubmenu`, `ViewMenuId.HeightSubmenu`, `ViewMenuId.DevSubmenu`)를 지정했다.
  - 일반 뷰(불투명)·확장 패널 5탭·외부 주행 뷰 어디서든 우클릭 뷰 메뉴와 트레이 메뉴에서 `확장 창 높이`(40~60%)를 항상 선택할 수 있다(우클릭 뷰 메뉴의 `--dev-story` 제한도 제거).

### 14.2 정차 연출 시작 거리 약 2배 확대 및 단일 조정 상수화 (`StationApproachMath.cs`, `ExteriorView.cs`)

- **단일 상수 위치와 값**:
  - **`src/DesktopRail.Core/StationApproachMath.cs`** — `public const double DefaultBrakeDurationSeconds = 5.6;` (기존 `2.8`초의 정확히 2배).
  - 감속 시작 거리는 레일 무슬립(`C¹` 속도 연속) 공식 `D_brake = v0 * DefaultBrakeDurationSeconds / 3`으로 자동 연동되어, 1× 기본 속도 기준 **약 63.5dp → 약 127dp**로 2배 확대된다.
  - 오너가 추후 시작 거리를 미세 조정할 때는 `DefaultBrakeDurationSeconds` 상수 하나만 바꾸면 1× 접근·감속 거리(`D_brake`)와 고속 배속 시작 거리·감속 상한이 함께 동기화된다.
- **순수 헬퍼 분리 (`StationApproachMath.ComputeBrakeMetrics`)**:
  - 좁은 창에서 `D_brake`가 뷰포트 우측 여백으로 클램프되더라도 `T_eff = 3 * D_eff / v0`로 유효 감속 시간을 자동 보정해, 클램프 여부와 무관하게 도착 순간 초기 속도 `v0` 연속성과 무슬립 원칙을 보장한다(`StationBrakeMetricsTests`로 검증).
  - 고속 배속 이벤트 역·머무름 정차의 최소 감속 시간도 `1.4s → min(T_eff, 2.0s)`로 완만하게 상향했다.

### 14.3 일반 뷰 호버 반투명 제거 및 휠클릭 반투명(클릭 통과) 토글 (`Snapshots.cs`, `Native.cs`, `DesktopListener.cs`, `Main.cs`)

> **2026-11-26 대체됨**: 반투명·클릭 통과 토글, `UiSettingsSnapshot.NormalBarPassThrough`, 마우스 Raw Input(휠클릭 감지)을 모두 제거했다. 휠클릭은 이제 "최소화 뷰로" 동작이다. `docs/VIEW_RENDER_STUDY.md` 18절을 본다. 아래는 기록으로 둔다.

- **동작 변경 요약**:
  - 일반 뷰(`NormalBar`)에서 마우스 호버 시 자동으로 반투명화되던 로직을 제거해 **깜빡임을 해소**했다.
  - **기본값은 불투명(1.0) + 클릭 막음**(`UiSettingsSnapshot.NormalBarPassThrough = false`)이며, 마지막 선택은 `UiSettingsSnapshot.NormalBarPassThrough`에 저장되어 세이브/로드 왕복을 유지한다(필드 없는 구 세이브 JSON은 `false`로 하위 호환).
  - **휠클릭(중간 버튼)**은 더 이상 확장 뷰 진입/복귀 단축키가 아니라, 일반 뷰 창 영역 위에서 **반투명(0.40 · 클릭 통과) ↔ 불투명(1.0 · 클릭 막음)**을 전환하는 전용 토글이다. 전환 시 배경 필이 있는 짧은 상태 토스트(2.8초)를 표시한다.
  - 확장 뷰 진입은 버튼(컴팩트 HUD 손잡이·`외부뷰` 버튼) 및 메뉴로만 수행하며, 외부 뷰 복귀는 우상단 `[◀ 패널]` 버튼·우클릭 메뉴·트레이 메뉴로 통일했다. 메뉴 라벨·외부 뷰 힌트·GDD(`docs/GDD.md`)의 구 휠클릭 안내도 일괄 정정했다.
- **클릭 통과(`WS_EX_TRANSPARENT`) 중 휠클릭 감지 방식과 채택 이유**:
  - **방식**: 기존 `DesktopListener`(`src/DesktopRail.Windows/DesktopListener.cs`)의 전용 숨김 메시지 창에 **Raw Input 마우스(`UsagePage = 0x01, Usage = 0x02, RIDEV_INPUTSINK`)**를 키보드와 함께 등록했다. `WM_INPUT`에서 `RIM_TYPEMOUSE` + `RI_MOUSE_MIDDLE_BUTTON_DOWN`을 수신하면 `GetCursorPos` 화면 좌표를 `ConcurrentQueue<MiddleClickPoint>`에 적재하고, `Main._Process()`가 매 프레임 꺼내어 **일반 뷰 창 영역 안에서의 휠클릭만** 토글한다.
  - **채택 이유**:
    1. 이미 검증된 `DesktopListener` 숨김 창·스레드·1초 주기 등록 감시(`EnsureRegistrations`)를 재사용하므로 전역 저수준 마우스 훅(`WH_MOUSE_LL`) 없이 구현된다. `WH_MOUSE_LL`은 모든 마우스 이동마다 동기 콜백을 발생시켜 입력 지연·`LowLevelHooksTimeout` 자동 해제·백신/안티치트 오탐 위험이 크다(`PHASE1_TECH.md` 3절과 동일 원칙).
    2. `WS_EX_NOACTIVATE` + `WS_EX_TRANSPARENT` 확장 스타일과 충돌이 0건이며 다른 앱의 포커스를 절대 빼앗지 않는다.
    3. `GetCursorPos` 창 영역 필터로 브라우저 탭 닫기 등 창 바깥에서의 휠클릭에는 반응하지 않는다.
    4. 불투명 상태 중복 토글을 막기 위해 `_listener != null`일 때는 Raw Input을 단일 경로로 사용하고, `_UnhandledInput` 휠클릭은 리스너 초기화 실패 시(`_listener is null`) 폴백으로만 동작한다.
  - **알려진 트레이드오프 및 안전망**: Raw Input은 OS 입력을 소비(차단)하지 않으므로, 반투명(클릭 통과) 상태에서 창 위를 휠클릭할 때 아래쪽 창에도 휠클릭이 함께 전달될 수 있다. 이를 보완하고 트랙패드 사용자도 전환할 수 있도록 트레이 메뉴와 우클릭 뷰 메뉴에 **`반투명 · 클릭 통과 (휠클릭)`** 체크 항목을 함께 제공한다.
- **반투명 상태에서의 알림 배지·대화 대기 알림·호버 툴팁 보장**:
  - `NormalBar` 반투명 모드(`_normalBarPassThrough == true`)에서는 `targetOpacity = 0.40f`로 고정(호버 변화 없음)하고 `clickThrough = !(overBadge || overDevBtn)`로 설정한다. 따라서 `🌙 밤사이 정산`, `▶ 새 장면`, `✉ 놓친 대사` 배지 클릭은 반투명 상태에서도 즉시 동작한다.
  - 이벤트 역 도착 시 강제 컷신(`Forced`)은 `_cutscene.IsActive` 분기가 우선해 즉시 불투명(1.0)으로 전환되며, 비강제 컷신(`Notification`)은 `▶ 새 장면` 배지, 말풍선 대화(`IsEventHoldActive`)는 말풍선·HUD `[대화 중]` 표시가 그대로 동작한다.
  - 반투명(클릭 통과) 상태에서 아래 창 작업 중 호버 툴팁이 튀어나와 방해하지 않도록 `UpdateHoverTooltip`에 `_clickThrough` 가드를 추가했다.

### 14.4 호버 툴팁 글자 크기 +2pt (`game/HoverTooltip.cs`)

- 전 폰트 크기를 +2pt 상향했다: 제목 `11 → 13dp`, 태그 `9 → 11dp`, 본문 `9.5 → 11.5dp`, 메타·런타임 수치 `8.8 → 10.8dp` (최소 픽셀 하한도 11/10/10/10으로 상향).
- 커진 글씨의 줄바꿈 균형을 맞추기 위해 툴팁 최대 너비를 `280 → 320dp`, 최소 너비를 `130 → 160dp`, 패딩을 `10/8 → 12/9dp`로 조정하고, 제목 폭 계산 시 우측 태그 폭을 차감해 겹침을 방지했다.

### 14.5 검증 결과

- 신규 테스트 3개 파일(9개 테스트 케이스) 추가 — 기존 테스트 파일 무수정:
  - `tests/DesktopRail.Core.Tests/StationBrakeMetricsTests.cs` (단일 상수 `5.6s`·2배 거리·비클램프/클램프 `C¹` 속도 연속성 5케이스)
  - `tests/DesktopRail.Core.Tests/UiSettingsSnapshotTests.cs` (`NormalBarPassThrough` 기본 `false`·`GameSession`/JSON 왕복·구 세이브 JSON 하위 호환 3케이스)
  - `tests/DesktopRail.Core.Tests/DesktopListenerRegistrationTests.cs` (Win32 `DesktopListener` 키보드·마우스 Raw Input `RIDEV_INPUTSINK` 동시 등록 실측 1케이스)
- `dotnet test DesktopRail.slnx`: **144개 전체 통과** (실패 0, 건너뜀 0).
- `dotnet build game/DesktopRail.Game.csproj --no-incremental`: **경고 0, 오류 0**.

---

## 15. 오너 실기 피드백 2차 반영 (2026-11-25)

### 15.0 오너 피드백 원문과 판단

> - 확장 창 크기 설정은 잘 적용돼
> - 반투명, 불투명전환도 의도한대로 잘 동작해
> - 설명 텍스트 뿐만 아니라, 전체 텍스트를 2pt씩 키우라는 뜻이었어
> - 정류장 연출은 좀 더 늘려줘. 한 8초까지 돼도 괜찮을 것 같아
>
> 그리고 지금 사연 대화가 나와도 따로 무시하고 자동으로 정류장을 출발하는 것 같은데, 이게 우리가 의도한 거였나?아니면 대화가 한 마디씩이라 건너뛰는 건가? 내 의도는 정류장에서 사연(대화 스크립트 2개 이상)을 가진 사람이 인카운터하면 대화아림을 보여주고, 직접 대화를 확인하기 전까지 정류장에 멈춰 있기를 원했거든. 중요한 스토리 전달 수단이기 때문이야. 반면에, 소녀가 전체 스토리에 영향을 끼치지 않는 일상적인 대화는 따로 알림을 주지는 않고 창을 키웠을 때 대화 로그로만 남아있게끔 하면 좋겠어.

- **원인**: 기존 설계(11.2절)는 "정차 타이머 끝 AND 대화 소비 완료 시 출발"이었다. 그런데 창이 펼쳐져 있으면 말풍선이 6초마다 자동으로 넘어가며 '소비'되어, 사용자가 보지 않아도 출발했다. 접힌 상태에서만 사용자 확인을 기다렸다. 대사가 한 줄이라서 건너뛴 것이 아니다.
- **바꾼 의도**: 창 상태와 관계없이 **사용자가 직접 확인할 때까지** 기다린다. "소비"의 정의를 "말풍선 표시 시간 경과"에서 "사용자가 마지막 줄까지 클릭으로 넘겨 닫음(또는 일지에서 직접 읽음)"으로 바꿨다. Core의 정차 연장 구조('B 변형', `IsEventHoldActive`)는 그대로 두고, 무엇을 확인으로 볼지만 바꿨다.

### 15.1 대화 등급: 스토리 대화 / 일상 대화 (`StoryModels.cs`)

- `DialoguePresentation { Story, Ambient }`를 추가하고, `StoryEventDef`·`PassengerStoryDef`·`AmbientPoolDef`에 선택 필드 `presentation`(`"story"` | `"ambient"`)을 두었다. 생략하면 `DialoguePresentationRules.DefaultFor(kind)`로 정한다. **앰비언트만 일상 대화이고 나머지(사연·전조·대화·컷신·튜토리얼)는 스토리 대화**다.
  - 줄 수가 아니라 데이터로 나눈 이유: 오너가 말한 "대화 스크립트 2개 이상"은 사연 대화를 가리키는 예시다. 실제 0구간 사연 단계는 1~2줄이고 전조도 2~3줄이라 줄 수 기준이면 스토리 대사가 일상 대화로 빠진다. 대본 작성자가 등급을 명시할 수 있어야 1~2줄짜리 결정적 대사도 보호할 수 있다.
  - 컷신·튜토리얼에는 `presentation: "ambient"`를 허용하지 않는다(`StoryScriptLoader.Validate` 오류). 화면 표시 규칙(`displayMode`)이 따로 있는 채널이기 때문이다.
  - `story_ch0.json`은 고치지 않았다. 종류 기본값만으로 아래 분류가 나온다(대본 수정은 AGENTS.md 규칙상 Gemini 몫이라 데이터 파일은 건드리지 않았다).

| 0구간 항목 | 종류(kind) · 트리거 | 줄 수 | 등급 | 정류장 확인 대기 |
|---|---|---|---|---|
| `ch0_opening` | cutscene · forced · 게임 시작 | 4 | 스토리 | 해당 없음(정류장 밖, 강제 컷신) |
| `ch0_first_crew` | bubble · 1시간 경과 | 2 | 스토리 | 아니오(정류장 밖) — 알림만, 확인 전까지 알림 유지 |
| `ch0_first_stall_tutorial` | tutorial · forced · 연료 정지 | 3 | 스토리 | 해당 없음(정류장 밖, 강제 컷신) |
| `ch0_foreshadow_1` | foreshadow · 정차 | 2 | 스토리 | 예 |
| `ch0_foreshadow_2` | foreshadow · 정차 | 3 | 스토리 | 예 |
| `ch0_joy_climax` | cutscene · notification · 감정 해금 | 8 | 스토리 | 아니오(`Notification` 컷신, M5 유지) |
| `ch0_story_1`~`4` 각 단계(총 16단계) | passengerStory · 정차 | 1~2 | 스토리 | 예 |
| `ch0_ambient_stations`(9), `ch0_ambient_general`(9) | ambient · 일반 정차 | 각 1 | 일상 | 아니오(일지에만 읽음으로 기록) |

### 15.2 스토리 대화 확인 흐름 (`StoryEngine.cs`, `DialogueBubble.cs`, `Main.cs`)

```text
[정류장 도착] StoryEngine.OnStationArrived
  ├─ 스토리 대화 → 일지(미확인) 기록 + 말풍선 대기열 등록 + 정차 연장 추적(IsEventHoldActive)
  └─ 일상 대화   → 일지(읽음) 기록만. 대기열·알림·정차 연장 없음
[알림] 대기열 > 0 이고 말풍선이 닫혀 있으면
  ├─ 일반 뷰/확장 패널: HUD·패널 옆 첫 번째 배지 `💬 대화 대기`(정차 중) / `💬 새 대화` (+건수), 맥동 테두리
  ├─ 외부 주행 뷰(HUD 숨김): 우측 하단 같은 배지
  └─ 접힌 탭: 테두리 맥동 + 건수 배지 + `대화 대기`/`새 대화` 라벨, 12Hz 리드로우
[확인] 알림 클릭(접힌 탭 클릭 포함) → DialogueBubble.Open
  ├─ 말풍선 클릭: 다음 줄 (우측 하단 "클릭: 다음 ▶")
  └─ 마지막 줄에서 클릭: "클릭: 닫기 ✕" → AcknowledgeBubble = 일지 읽음 + 추적 해소
        → 대기열에 다른 대화가 있으면 이어서 열고, 없으면 닫는다
[출발] 추적 0건 → ReleaseEventHold → 기본 정차(60초)가 끝났으면 즉시, 아니면 남은 정차 후 자동 출발
```

- **자동 넘김 제거**: `DialogueBubble`은 시간으로 줄을 넘기지 않는다. 줄마다 0.22초 페이드인만 있고 페이드아웃은 없다. 컷신·접힘 중에는 숨기되 열림 상태와 현재 줄은 유지한다.
- **일지에서 읽어도 확인**: `MarkJournalRead`는 그 대화를 대기열에서 빼고 추적을 해소한다. `모두 읽음`은 대기열 전체를 비운다(사용자가 명시적으로 고른 확인).
- **놓친 대사 배지 중복 제거**: 대화 알림으로 이미 알리는 항목은 `✉ 놓친 대사` 집계에서 뺀다.
- **반투명 + 클릭 통과 중에도 동작**: `IsOverNotificationBadge`에 대화 알림 배지와 열린 말풍선 영역(`DialogueBubble.HitRect`)을 넣었다. 일반 뷰 반투명 모드의 `clickThrough = !(overBadge || overDevBtn)` 규칙에 따라 이 두 영역 위에서만 클릭을 받고 나머지는 계속 아래 창으로 통과한다.
- **정차 감속 중 말풍선 보류(`ShouldDelayBubble`) 제거**: 말풍선이 사용자가 연 뒤에만 보이므로 안착 호흡을 맞출 필요가 없어졌다. 알림 배지는 도착 즉시 뜬다.
- **강제 컷신이 먼저**: 강제 컷신(`Forced`)이 재생 중이면 알림 클릭을 받지 않고, 컷신이 끝난 뒤 알림이 그대로 남는다. 비강제 컷신이 열려 있을 때 알림을 누르면 컷신을 닫고 대화를 연다.
- **정류장 밖 스토리 대화**(`ch0_first_crew` 등): 알림을 띄우고 확인 전까지 알림이 남지만, 열차는 주행 중이라 정차 연장과는 무관하다.

### 15.3 잠금(부재)·오프라인·큰 dt 규칙 (오너 지적으로 수정)

> **오너 지적으로 수정(2026-11-25)**: 처음 반영본은 "부재·오프라인은 방치 순환을 막지 않는다"(11.1절·L-5)를 유지해, 잠금 중 도착하면 정차를 늘리지 않고 지나치고, 확인 대기 중 잠금·차고 진입 시 정차 연장을 풀었다. 오너가 이것이 "직접 대화를 확인하기 전까지 정류장에 멈춰 있기"라는 의도와 모순된다고 지적했고, 지시문의 "오프라인 정산이 막히지 않게"라는 조건도 rail이 잘못 붙인 것이라 철회되었다. 아래가 수정된 규칙이다.

**원칙: 어떤 경로로 도착하든 스토리 대화 역에 도착하면 그 역에서 멈추고, 사용자가 확인하면 출발한다.**

| 상황 | 정차 연장 | 주행·생산 | 스토리 대화 |
|---|---|---|---|
| 잠금 중(`IsAway`, 60분 이하 실시간 진행) 도착 | **건다**(`GameSession.OnStationArrived`의 `!IsAway` 조건 제거) | 남은 시간은 `DockedAtStation`으로 흘러 역 수·구간 진행은 늘지 않음. 정차 중 생산(연료실·공방)은 기존대로 계속 | 무음으로 대기열(알림 쿨다운 비소비), 복귀 뒤 알림 |
| 멈춘 프레임 보정 등 큰 dt 한 번(`Advance(큰 dt)`) | 1초 스텝 안에서 첫 스토리 역 도착 즉시 건다(기존 동작, 11.2절 #6) | 위와 같음 | 대기열·알림 |
| 확인 대기 중 잠금 시작(`SetAway(true)`) | **유지**(해제 코드 제거) | 위와 같음 | 대기열·알림 유지 |
| 확인 대기 중 차고 정차(`EnterOffline`: 앱 종료·절전·60분 넘는 잠금) → 복귀(`SettleOffline`) | **유지**(해제 코드 제거) | 차고 정차는 원래 열차를 움직이지 않는다(4.4.8). 생산 정산(`ApplyOffline`)은 대화와 무관하게 끝까지 수행 | 대기열·알림 유지 |
| 확인 대기 중 앱 종료 → 재실행(`LoadAndSettle`) | `DockedAtStation` + 미확인이면 다시 건다(H2·H3, 부재 조건 제거) | 정산 먼저, 홀드 재무장은 그 뒤 | 대기열·알림 복원 |
| 일상 대화 | 걸지 않음 | 기본 정차만 | 일지(읽음)만 |

- **오프라인 중 "도착"**: 차고 정차 중에는 열차가 움직이지 않으므로(`ApplyOffline`은 생산만 하는 해석적 정산) 오프라인 시간 안에서 새로 역에 도착하는 일은 없다. 잠금이 60분을 넘으면 60분까지는 실시간(IsAway) 진행이라 그 안에서 도착하면 멈추고, 그 뒤 초과분은 차고 정산이 된다. 이 경로는 `FrameGuardLock_...` 테스트로 잠갔다.
- **오프라인 정산 보고**: `OfflineSettlement`에 `StoryHoldStationName`·`StoryHoldEntryIds`·`IsHeldForStoryDialogue`를 추가했다. 정산 시점에 열차가 `DockedAtStation`이고 스토리 대화 확인 대기 중이면 "스토리 대화 때문에 OO역에서 대기 중"을 알 수 있다. `LoadAndSettle`에서는 홀드 재수화가 실제로 일어난 경우에만 남긴다(이미 읽음·주행 중이면 지움). UI 표시는 Phase 3D 저장 연결 때 밤사이 정산 배지에 붙인다.
- **의도된 대기인 이유(데드락 아님)**: 대기는 항상 확인할 대화가 대기열에 있는 동안에만 유지된다. 홀드를 붙잡는 추적 ID는 일지에 미확인으로 남은 항목만 재수화되므로(11.2절 H2) 확인할 대화 없이 멈추는 일은 없고, 사용자가 확인(말풍선 닫기·일지 읽기·모두 읽음)하거나 `즉시 출발`·구간 전환으로 정리하면 즉시 풀린다.
- `AutoHoldOnEventStation == false`(헤드리스·배치 테스트 기본값)는 그대로라, 대기열이 쌓여도 정차를 늘리지 않는다.

### 15.4 저장·복원 (`Snapshots.cs`)

- `StoryStateSnapshot.PendingStoryDialogueIds`(큐 순서 유지, 기본 빈 리스트 — `SchemaVersion` 유지, 구 세이브 하위 호환)를 추가했다. 이전에는 말풍선 대기열을 저장하지 않아, 잠금 중 쌓인 대화나 정류장 밖 대화 알림이 재실행 후 사라질 수 있었다.
- 복원 시 일지에 **미확인으로 남은 항목만** 대기열로 되살린다. 읽음·고아 ID·컷신 채널은 버린다. 정차 연장 재수화(`PendingStationHoldEntryIds`, 11.2절)와 같은 항목이 겹쳐도 대기열에는 한 번만 들어간다.

### 15.5 전체 텍스트 +2pt (`UiStyle.cs` 외 게임 UI 전체)

- **단일 정의**: `UiStyle.FontBoostDp = 2f`와 `UiStyle.FontPx(baseDp, scale, minPx)`를 추가했다. `FontPx`는 기존 기준 크기에 2dp를 더하고 최소 픽셀도 2 올린다. Main은 `Fs(baseDp)`(= `FontPx(baseDp, _scale)`)로 감쌌다. 앞으로 전체 글자 크기는 `FontBoostDp` 하나로 조정한다.
- **대상**: HUD 상단 요약·게이지 라벨, 접힌 탭 라벨·배지, 확장 패널 탭·헤더 요약·헤더 버튼, 알림 배지(대화·새 장면·놓친 대사·밤사이 정산), 상태 토스트·오류 스트립, 외부 뷰 힌트·`◀ 패널`·역명판, `[DEV]` 버튼, 구역 상세, 일지, 승무원, 자원 효율, 도감, 말풍선, 컷신, `UiStyle.DrawButton`을 쓰는 모든 버튼, 트레이·우클릭·하위 메뉴(`PopupMenu` 테마 글꼴 +2px).
- **제외**: 호버 툴팁(`HoverTooltip.cs`)은 1차(14.4절)에서 이미 +2pt를 반영했으므로 `FontPx`를 쓰지 않는다(이중 가산 방지). 도감 잠금 아이콘의 `?` 글리프는 아이콘 크기 비례 그림이라 제외했다.
- **레이아웃 보정(40% 창 높이 기준 산술 점검)**:
  - 컴팩트 HUD `448×108 → 476×114dp`, 게이지 라벨 줄 `15 → 17dp`. HUD 버튼 `58×22 → 62×23dp`.
  - 확장 패널 헤더 `24 → 26dp`, 본문 시작 `42 → 46dp`(오류 스트립 있을 때 `62 → 66dp`), 헤더 버튼 `[머무르기] 68 → 82dp`·`[외부 뷰] 62 → 70dp`. 버튼·탭·배지 글자는 높이와 무관하게 세로 가운데 정렬(`CenteredBaseline`)로 바꿨다.
  - 일지: 목록 행 `34 → 40dp`, 상세 헤더 `38 → 44dp`, 대사 줄 간격 `17 → 20dp`, 필터 버튼 높이 `20 → 22dp`.
  - 승무원: 카드 `54 → 62dp`, 상세 카드 `74 → 86dp`, 칸 행 `28 → 31dp`, 구역 머리 `20 → 23dp`.
  - 자원 효율: 섹션 머리 `18 → 20dp`, 키 카드 2행·스펙트럼 시작 위치 하향. 도감: 수집률 폭 `104 → 122dp`, 카드 이름 위치·아이콘 여백 조정. 구역 상세: 하단 관리 바 `96 → 104dp`.
  - 컷신 카드 최대 높이 `248 → 270dp`, 본문 줄 간격 `20 → 23dp`. 말풍선은 줄 높이를 글자 크기 비례로 바꾸고 본문 최대 3줄 + 클릭 안내 줄을 넣었다.
  - 1080p 40% 창(약 432px)에서 패널 본문은 약 368px이다. 도감 카드 약 155px, 자원 카드 약 85px, 컷신 카드 270px로 모두 들어간다. **실제 화면 확인은 하지 않았다**(오너 확인 목록에 넣음).

### 15.6 정차 연출 8초 (`StationApproachMath.cs`)

- `DefaultBrakeDurationSeconds = 5.6 → 8.0`. 1× 감속 거리 `D_brake = v0 × T / 3`은 약 127dp → 181dp가 된다. 좁은 창에서는 기존 클램프(`T_eff = 3 × D_eff / v0`)로 화면 안에 맞춰지고 초기 속도 연속성은 유지된다.
- 정차 타이머(60초)·정산 시점은 바뀌지 않는다(10.3절 원칙). 감속 8초는 기본 정차 60초 안의 연출이다.

### 15.7 경제 시뮬레이터 영향 (오너 지적으로 수정)

- 방치 플레이어는 첫 스토리 역에서 멈추므로 `tools/economy_sim.py`에 확인 대기를 넣었다. 경제 공식·상수는 바꾸지 않았다.
  - `is_story_stop(stop, L)`: 구간 안 사연 구간(1~L, 2L+1~3L, …)과 전조 역(2L, 4L, 구간당 `FORESHADOW_PER_SECTION = 2`)을 스토리 대화 역으로 본다. 0구간에서는 28정차 중 1~4, 8, 9~12, 16, 17~20, 25~28의 18역으로 실제 대본(사연 시작 1·9·17·25정차, 전조 8·16정차)과 같다.
  - `IDLE_CONFIRM_MIN = 30`(`--idle-confirm=N`으로 변경): 방치 사용자는 스토리 역 도착 뒤 30분(실행 시간)이 지나서 확인한다고 가정하고, 그 역 정차를 `max(1분, 30분)`으로 늘린다. 꺼 둔 시간은 원래 열차가 움직이지 않으므로 실행 시간으로만 센다. 평균·적극 사용자와 가상 입력 패턴은 화면을 보고 있어 기본 정차 안에 확인한다고 본다.
  - 끈 상태(`--idle-confirm=0`)로 먼저 돌려 기존 출력과 표가 같음을 확인한 뒤 켰다(AGENTS.md 시뮬레이터 규칙).
- 실제로 돌린 출력(방치 사용자, 최저가 / 효율 구매):

| 감정 | 변경 전(대기 없음) | 변경 후(확인 30분 뒤) |
|---|---|---|
| 기쁨 | 6.5 / 6.5h | **14.4 / 14.4h** |
| 호기심 | 21.4 / 20.9h | 46.3 / 46.0h |
| 즐거움 | 36.7 / 36.2h | 81.8 / 80.4h |
| 슬픔 | 58.8 / 57.8h | 130.8 / 128.2h |
| 분노 | 79.2 / 77.7h | 175.0 / 171.8h |
| 두려움 | 109.0 / 106.6h | 236.1 / 230.8h |
| 사랑 | 136.2 / 132.6h | 291.1 / 283.8h |

- 확인 지연별(방치·최저가) 「기쁨」 도달: 0분 6.5h, 10분 8.9h, 30분 14.4h, 60분 22.7h, 120분 39.4h(60분부터 「사랑」, 120분부터 「분노」 이후는 400시간 안에 못 닿음). 평균 역 간격은 14.0분 → 31.6분이 된다.
- 평균·적극 사용자, 가상 입력 패턴, 보정 기준(평균·최저가, 「기쁨」 5.7h)은 바뀌지 않았다. GDD 4.4.11 표의 방치 열과 설명을 기본 출력에 맞춰 고쳤다.
- **열린 질문(오너 판단)**: 방치 사용자가 실제로 몇 분 만에 확인하는지(30분은 가정값)와, 확인을 미루면 진행이 평균의 약 2.5배 느려지는 폭을 받아들일지. 경제 수치를 바꾸지 않는다는 지시에 따라 보정은 하지 않았고 플레이테스트로 정한다.

### 15.8 테스트

- 신규 `tests/DesktopRail.Core.Tests/DialoguePresentationTests.cs` 10개:
  - 0구간 분류(사연·전조는 스토리, 앰비언트 풀은 일상, 1줄짜리 사연 포함), 로더 검증·`presentation` JSON 파싱
  - 스토리 대화는 30분이 지나도 확인 전까지 출발하지 않고, 확인하면 일지 읽음 + 즉시 출발
  - 일지에서 직접 읽으면 확인으로 처리되어 출발
  - 일상 대화는 일지에 읽음으로만 남고 대기열·놓친 대사·정차 시간을 늘리지 않음
  - 명시 `presentation: ambient` 정차 이벤트는 홀드 없음, `presentation: story` 앰비언트 풀은 홀드
  - (오너 지적으로 수정) 잠금 중 도착: 그 역에서 멈추고 50분 동안 역 수·구간 진행 0, 톱니 생산은 계속, 복귀 뒤 알림 확인 → 출발
  - (오너 지적으로 수정) 프레임 가드 잠금: 59분 멈춤 보정 중 도착 → 3시간 뒤 잠금 해제 시 초과분 오프라인 정산 + 보고에 대기 역·대화 ID → 30프레임 더 돌려도 같은 역 대기(의도된 대기) → 확인 뒤 출발·주행 재개
  - (오너 지적으로 수정) 확인 대기 중 오프라인: 3시간 생산 정산 완료, 홀드 유지, 보고에 대기 역, 복귀 뒤 같은 역 대기 → 확인 뒤 출발, 대기 아닐 때는 보고에 대기 정보 없음
  - (오너 지적으로 수정) 저장 → JSON → `LoadAndSettle`(2시간 뒤): 잠금 중 도착 대기가 홀드+알림+보고로 복원(중복 없음) → 확인 뒤 출발, 주행 중 알림 복원, 읽음·고아 ID는 버림
- **고친 기존 테스트 4개**:
  - `StoryEngineTests.AwayMode_LogsToJournalOnlyWithoutConsumingAlertCooldownWithin600sWindow`: 부재 중 `PendingBubbleCount == 0`을 단정하던 부분을 "무음으로 1건 쌓임"으로 바꾸고, 복귀 뒤 그 대화를 확인한 다음 기존 쿨다운 단정을 이어 가게 했다. 이유: 15.3절에서 부재 중 스토리 대화를 대기열에 쌓도록 의도를 바꿨다. 쿨다운 비소비 단정은 그대로 유지된다.
  - (오너 지적으로 수정) `EventStationHoldTests.AwayOrOffline_BypassAndReleaseEventHold` → `AwayOrOffline_KeepEventHoldUntilUserConfirms`: 부재 중 도착 홀드 미발동·부재/오프라인 진입 시 해제를 단정하던 것을, 홀드 발동·유지로 바꿨다. 이유: 15.3절 규칙 수정.
  - (오너 지적으로 수정) `EventStationHoldTests.LoadAndSettle_AfterLongOffline_RetainsRehydrationPolicyWhileRuntimeEnterOfflineReleasesHold` → `LoadAndSettle_AfterLongOffline_AndRuntimeOffline_BothKeepHoldAndReportStation`: 실행 중 오프라인 진입 시 홀드 해제를 단정하던 후반부를 홀드 유지 + 정산 보고의 대기 역 단정으로 바꿨다. 이유: 같음.
  - `StationBrakeMetricsTests.DefaultBrakeDuration_IsDoubledFromLegacy...` → `DefaultBrakeDuration_IsEightSecondsAndScalesBrakeDistanceProportionally`: 상수 기대값 `5.6 → 8.0`, 2.8초 대비 비율 `2 → 8/2.8`. 이유: 15.6절 상수 변경.
- 결과: `dotnet test DesktopRail.slnx` **154개 전체 통과**(144 → 153 → 오너 지적 수정 후 154), `dotnet build game/DesktopRail.Game.csproj --no-incremental` **경고 0, 오류 0**, `python tools/economy_sim.py` 정상 실행(방치 열만 바뀜, 15.7절).
