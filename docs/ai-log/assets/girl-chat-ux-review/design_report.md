# 설계 · 구현 보고서: 우클릭 메뉴 재정리 · 확대 뷰 좌측 배치 · 태엽 소녀 일상 대화

- 작성일: 2026-12-08
- 대상 커밋 범위: `42efadd..f2955c1` (`8beabe1`, `f2955c1`, 브랜치 `main`)
- 검토 묶음(diff 포함): `.checks/review-packet-girl-chat-ux.md`

---

## 1. 오너 요구사항 (원문)

1차 요청:
> - 우클릭 메뉴 버튼들의 순서를 연관된 것들끼리 모여 있도록 변경
> - 확대 뷰에서 패널 버튼을 좌측으로 옮기기
> - 평소에 태엽 소녀와 일상적인 대화를 할 수 있는 기능 추가

2차 실기 피드백:
> 대화는 잘 작동하는데, 감정을 얻은 상태에서 이전의 무표정한 대화가 나오는 게 자연스럽지 않아

---

## 2. 변경 요약 (사실 중심)

### 2.1 우클릭 메뉴 재정리 (`game/Main.Menus.cs`, `game/Main.cs`)
- `ViewMenuId.TalkToGirl = 200` 추가(기존 `ToNormal = 201` 직전).
- `_viewMenu` 항목을 6개 그룹 + 구분선으로 재배치:
  1. 상호작용: `태엽 소녀와 대화하기` (`TalkToGirl`)
  2. 뷰 모드 전환: `일반 뷰로 전환` · `창 크게 보기 (확장)` · `중간 뷰` · `최소화`
  3. 확장 패널 탭: `이전 확장 탭으로 돌아가기` · `구역 상세` · `일지` · `승무원 관리` · `자원 효율` · `도감`
  4. 운행 제어: `정류장 머무르기` · `즉시 출발`
  5. 표시 · 환경 설정: `확장 창 높이` · `HUD 숨기기 (순수 풍경)` · `소리 설정…`
  6. 종료: `게임 종료` (`_devStoryMode` 시 구분선 + `[DEV] 테스트 단축`)
- `UpdateMenus()`에서 `_bubble.IsOpen || _girlChat.Entries.Count == 0`일 때 `TalkToGirl` 비활성화.
- `_trayMenu`, `_miniMenu`에도 뷰 전환 그룹과 설정 그룹 사이에 구분선 추가.

### 2.2 확대 뷰 패널 버튼 좌측 이동 (`game/Main.Layout.cs`, `game/ui/HudOverlays.tscn`, `game/ui/HudOverlays.cs`)
- 외부 주행 뷰(`ActiveView.ExteriorView`, `!_cutscene.IsActive`) 상단 버튼 배치:
  - `_exteriorReturnBtnRect`: `Rect2(_winSize.X - Px(88), Px(10), Px(76), Px(24))` → `Rect2(Px(12), Px(10), Px(76), Px(24))`
  - `_exteriorTalkBtnRect`: `Rect2(_exteriorReturnBtnRect.End.X + Px(6), Px(10), Px(68), Px(24))` (`[💬 대화]`)
  - `_devBtnRect`: 외부 주행 뷰일 때 `Rect2(_winSize.X - devW - Px(14), Px(10), devW, devH)`로 분리.
- `HudOverlays.tscn`의 `ExteriorHintLabel` 문구: `"우클릭: 뷰 메뉴  |  좌상단 [◀ 패널]: 복귀"`.
- `[◀ 패널]`과 `[💬 대화]` 모두 기존 `_exteriorReturnAlpha`(커서 진입 시 페이드인) 공유.

### 2.3 태엽 소녀 일상 대화 시스템

#### Core 로직 (`src/DesktopRail.Core/Story/`)
- `GirlChatModels.cs`: `GirlChatEntry`, `GirlChatData`, `GirlChatContext(GirlMoodState, MotionState, Section, Flags, CrewIds, LocalHour)`.
- `GirlChatCatalog.cs`:
  - `LoadFromJson` / `LoadFromFile` / `Validate`: `schemaVersion == 1`, 중복 ID·빈 대사·비양수 가중치·미지원 `motionStates`/`timeBands` 토큰 차단.
  - `GetMatchingEntries(ctx)`: 구간(`MinSection`/`MaxSection`), `GirlStates`, `MotionStates`, `TimeBands`, `RequiredFlags`, `RequiredCrewIds` AND 필터링.
  - `PickNext(ctx, rng)`: 최근 `min(6, candidates.Count - 1)`개 ID 제외 후, 조건 구체성 보정 가중치(`Weight * (1 + specificity)`)로 무작위 선택.
  - `ToPresentation(entry, elapsedSeconds)`: `EntryId = "casual:{id}#{seq}"`, `Kind = NarrativeKind.Bubble`, `DisplayMode = Notification`, `PlayAlertSound = false`, `Presentation = DialoguePresentation.Ambient`.

#### 데이터 (`game/data/girl_chat.json`, 총 42종)
- 해금 전 (`girlStates: ["emotionless", "observing", "stirring"]` 또는 단일 상태): 25종
  - 공통 8 · `emotionless` 2 · `observing` 2 · `stirring` 2 · 운행 5 · 승무원(브람·클라라) 2 · 시간대 4 (소녀 대사 전부 `mood: "neutral"`).
- 「기쁨」 해금 후 (`girlStates: ["joy_unlocked"]`): 17종
  - 공통 6 · 운행 4 · 승무원(브람·클라라·마르타) 3 · 시간대 4 (소녀 대사 전부 `mood: "smile"`).

#### 게임 UI 및 상태 전이 (`game/`)
- `Main.Init.cs`: `TryReadResOrAdjacentJson("res://data/girl_chat.json", "girl_chat.json")` 로드, 실패 시 `GirlChatCatalog.Empty` 폴백.
- `DialogueBubble.cs`:
  - 스토리 열림(`_open`)과 일상 대화(`_casualEntry`)를 분리.
  - `Open(StoryEngine)` 호출 시 `_casualEntry = null`로 스토리 대화가 우선.
  - `OpenCasual(NarrativePresentation)`은 `_open`이 true이면 false 반환.
  - `Update()`: `!_open && _casualEntry != null`일 때 `canDisplay`면 표시, false(접기·중간뷰·컷신)면 숨기되 `_casualEntry` 유지.
  - `Advance()`: 일상 대화 마지막 줄 클릭 시 `AcknowledgeBubble` 호출 없이 `Close()`(스토리·일지·세이브 무부작용).
- `DialogueBubblePanel.cs`: `Presentation == Ambient && Kind == Bubble`일 때 헤더 태그를 `[일상 대화]`로 표시.
- 진입 경로 4곳 → `Main.OpenGirlCasualChat()`:
  1. 우클릭 메뉴 `태엽 소녀와 대화하기`
  2. 일반 뷰 `CompactHud.tscn` `ButtonCol/TalkButton` (`ButtonCol` 3버튼: `62×20dp`, separation `2dp`)
  3. 확장 패널 `ExpandedShell.tscn` `HeaderHBox/TalkButton` (`52×26dp`, `_devBtnRect` X를 `_expandedRect.End.X - Px(312)`로 조정)
  4. 확대 뷰 `HudOverlays.tscn` `ExteriorTalkButton` (`68×24dp`, `[◀ 패널]` 우측 `6dp`)
- `OpenGirlCasualChat()` 동작: 컷신/최소화/중간 뷰 또는 `_bubble.IsOpen`이면 무시; `_bubble.IsCasualOpen`이면 다음 줄 진행/닫기; 닫혀 있으면 새 일상 대화 열기.

---

## 3. 자동 검증 결과

- `.\tools\run_checks.ps1` (커밋 `8beabe1`):
  - ① 데이터 검증(`Category=Data`): 10/10 PASS
  - ② 시뮬레이션: 293/293 PASS (신규 `GirlChatCatalogTests` 5건 포함, 총 303건)
  - 게임 빌드: 경고 0, 오류 0
  - 경제 시뮬레이터: 기준 출력 일치
  - `KeyProbe --selftest`: 비포커스 백그라운드 실행 환경 제약으로 실패
- `.\tools\run_checks.ps1 -Tier data` (커밋 `f2955c1`): 10/10 PASS (`joy_unlocked` 매칭 대사 `smile` 전용 검증 포함)
- Godot 실기 스모크(`-Tier godot`): 미실행(불확실)
