# 작업: 동반자 v2 단위 ③ 구현 (단편 승객 퀘스트 팝업 · 5유형 · A안 동종 선두 누적 · 3뷰 배지 · `quest_1`/`quest_5` 스탬프)

저장소·브랜치: `project-rail`, 현재 부여된 child worktree 브랜치(Orca가 만든 `new-child` 브랜치)에서 작업한다. **`main` 병합 및 `git push` 금지.** (메인 에이전트가 검증·정식 대사 교체 뒤 병합한다.)

먼저 읽을 것:
- `AGENTS.md` 전체(특히 "프로토타입 & 빌드", "테스트 단계", 800줄 분할 규칙, 가상 키 `F13`만 사용 및 사용자 마우스 조작 금지)
- `docs/COMPANION_V2_TECH.md` — 1.2·1.4·1.5·6·7.2·8·9·10·11·12절
- Core 코드:
  - `src/DesktopRail.Core/Companion/CompanionModels.cs`
  - `src/DesktopRail.Core/SnapshotJson.Companion.cs`
  - `src/DesktopRail.Core/Companion/RightDockArbiter.cs`
  - `src/DesktopRail.Core/Companion/MilestoneCatalog.cs`
  - `src/DesktopRail.Core/Companion/LifetimeStatsTracker.cs`
  - `src/DesktopRail.Core/EconomyRules.cs`
  - `src/DesktopRail.Core/GameSession.cs`, `GameSession.Companion.cs`, `GameSession.WeatherTuner.cs`
  - `src/DesktopRail.Core/TrainSimulation.WeatherTuner.cs`, `TrainSimulation.cs`
- Game 코드·장면·테스트:
  - `game/Main.cs`, `Main.Init.cs`, `Main.Todo.cs`, `Main.ChatPrompt.cs`, `Main.ControlUi.cs`, `Main.ControlUiLayout.cs`, `Main.Narrative.cs`, `Main.Menus.cs`, `Main.MiniTab.cs`, `Main.DevCompanion.cs`
  - `game/DialogueBubble.cs`, `game/ui/DialogueBubblePanel.cs`
  - `game/ui/TodoPopupPanel.cs`
  - `game/ui/ExpandedShell.tscn`, `game/ui/ExpandedShell.cs`
  - `game/ui/MediumOverlay.tscn`, `game/ui/MediumOverlay.cs`
  - `game/ui/MiniTabPanel.cs`, `game/ui/MiniTabPanel.tscn`(있다면 확인)
  - `tests/DesktopRail.Core.Tests/DesktopRail.Core.Tests.csproj`, `tests/DesktopRail.Core.Tests/MilestoneTests.cs`

## 오너 요구(원문)
- `D-V2-1` (`docs/COMPANION_V2_TECH.md` 12절): `"- 결정 카드 1 / - A안"` (수락한 `Active` 퀘스트 목록 무제한 + 스크롤, 같은 `QuestKind` 진행 카운트는 선두 1건 순차 누적).
- 모델 보완(2026-12-09): `"현재 claude 토큰량이 많으니, 기본 모델을 opus medium에서 opus high로 변경. 나머지는 그대로 진행하면 돼."`

## rail이 덧붙인 조건(이유)
1. **JSON 스키마 정확 고정 (`game/data/passenger_quests.json`)**:
   - 정식 대사는 Gemini 작성 + Claude 교차 검토 18회차 뒤 메인이 교체하므로, 아래 스키마와 **100% 동일한 필드명·camelCase 열거형·구조**를 구현하고 `game/data/passenger_quests.json`에는 `[초안]` 접두사를 붙인 5유형 커버 견본 10종 이상(유형별 최소 2종, 기본 3기상 `lightRain`/`fireflies`/`meteorShower` 포함)을 넣어 데이터·기능·캡처를 끝낸다.
   - JSON 형식: 루트 `{ "schemaVersion": 1, "quests": [ ... ] }`. 각 항목:
     `id`, `kind` (`"keystrokes"|"focusSession"|"deliverResource"|"listenStory"|"witnessWeather"`), `title`, `passengerName`, `portraitKey`(null 가능), `description`, `target`(int >= 1), `maxDurationMinutes`(int 20..60), `minSection`(int >= 0), `weatherKind`(null 또는 `"lightRain"|"fireflies"|"meteorShower"`), `deliverResource` (`"none"|"gears"|"fuel"`), `deliverAmount`(double), `reward` (`{ "coinsMinutes": double, "fixedCoins": double, "fuelRatio": double, "gears": double }`), `storyLines`(null 또는 `DialogueLine[]`), `storyChoices`(null 또는 `GirlChatChoice[]`, `suggestedAction: null`), `completionNote`(string).
   - 이유: `AGENTS.md` 대사 담당 규칙을 지키고, 병합 후 메인이 정식 JSON만 교체해도 즉시 통과하게 하기 위함이다.

2. **`DeliverResource` 경제 안전 부등식 (`Category=Data` 검증)**:
   - `DeliverResource`는 `Reward.CoinsMinutes == 0` 강제(후반 구간 금화 인플레 역전 차단), 동종 보상 금지(`Gears` 납품 시 `Reward.Gears == 0`, `Fuel` 납품 시 `Reward.FuelRatio == 0`).
   - 1레벨 탱크 기준 `double tankLv1 = EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours;` (`120.0`)로:
     - `minDeliverCoins`: `Gears`면 `DeliverAmount * EconomyRules.GearSellBasePrice * 0.8`, `Fuel`이면 `DeliverAmount * tankLv1 * EconomyRules.FuelSellPrice`
     - `maxRewardCoins`: `Reward.FixedCoins + Reward.FuelRatio * tankLv1 * EconomyRules.FuelBuyBasePrice * 1.3 + Reward.Gears * EconomyRules.GearSellBasePrice * 1.3`
     - `PassengerQuestCatalog.Validate()`에서 **`maxRewardCoins < minDeliverCoins`** 를 반드시 검증한다.
   - 이유: 모든 역 시세 배율(0.8~1.3×)과 후반 구간 진행도에서도 납품 퀘스트 차익거래가 원천 불가능해야 하기 때문이다.

3. **비배속 델타·일시정지·스냅샷 왕복 보호**:
   - 모든 퀘스트 타이머(`OfferRemainingSeconds`, `RemainingSeconds`, `QuestSpawnCooldownSec`, `WitnessWeather` 감상 누적)는 **`FrameStepOutcome.AppliedWallDeltaSeconds`** (비배속 0..5초, `IsAway || IsInGarage`면 0)를 사용한다.
   - `WitnessWeather`는 `Collapsed`/`Medium` 뷰에서 기한 타이머(`RemainingSeconds`)와 감상 누적을 **함께 일시정지**한다(6.2절 #28).
   - `GameSession.AttachQuests`가 불리기 전에는 `CaptureSnapshot()`이 `CompanionSettings.OfferedQuests`/`ActiveQuests`/`QuestSpawnCooldownSec` 원본을 그대로 유지해 기존 `SaveSchemaV3Tests` 왕복 테스트를 깨지 않는다. `UpdateCompanionSettings`가 진행 중 퀘스트 상태를 오래된 스냅샷 값으로 덮어쓰지 않도록 `WithCompanionRuntimeState`에서 런타임 퀘스트 상태를 덮어쓴다.
   - 이유: `--dev-fast`·`--dev-story` 배속 시 퀘스트 시간 왜곡을 막고, 기존 스키마 v3 왕복 테스트와의 호환성을 지키기 위함이다.

4. **`ListenStory` 완독 판정 및 `DialogueBubble` 연동**:
   - 팝업에서 `[이야기 듣기]`를 누르면 `QuestPopupPanel`을 닫고 `DialogueBubble.OpenCasual`로 `StoryLines` + `StoryChoices`(2~3개, `SuggestedAction == null`)를 연다. `Presentation`의 `SourceId`는 `"quest:{instanceId}"` 규약을 쓴다.
   - `DialogueBubblePanel`에서 `SourceId.StartsWith("quest:", StringComparison.Ordinal)`이면 헤더 태그를 `[승객 의뢰]`로 표시한다.
   - `OnDialogueBubbleAdvance`(및 `OpenGirlCasualChat`의 대화 진행 분기)에서 `Advance()` 호출 전에 `_activeQuestStoryInstanceId`가 열려 있었고, `Advance()` 호출 직후 `!_bubble.IsCasualOpen`이 된 경우에만 `CompleteListenStoryQuest`를 호출한다(`Dismiss()`·뷰 전환 등 강제 닫힘 시 오완료 차단).
   - 이유: 이야기를 끝까지 읽고 선택지까지 고른 경우에만 완료 처리해 도중 닫기 오완료를 막기 위함이다.

5. **우측 도킹 슬롯 4종 배타 & 800줄 파일 상한 준수**:
   - `Main.Todo.cs`의 `_dockStates` 배열 크기를 `4`로 늘려 `sound`, `todo`, `quest`, `dialogue` 4종 상호 배타를 적용한다.
   - 신규 게임 로직은 **`game/Main.Quest.cs`**, 신규 UI는 **`game/ui/QuestPopupPanel.tscn` / `.cs`**에 둔다.
   - **`game/Main.Menus.cs`는 현재 786줄이므로 메뉴 항목 추가와 분기 합계 4줄 이내만 추가해 800줄 미만(≤795줄)을 엄수**한다. 필요한 헬퍼는 `Main.Quest.cs`에 둔다.
   - 이유: `AGENTS.md` 800줄 분할 규칙 위반 및 우측 도킹 팝업 겹침을 막기 위함이다.

6. **3뷰 알림 배지 & 클릭 투과 불변**:
   - 해금 전(`!IsCompanionUnlocked`): 퀘스트 스폰·수행·버튼·배지 모두 비활성/숨김(1.2절).
   - 일반 바 / 확대 외부 뷰: `QuestPopupPanel`의 `OpenButton`(`[의뢰]` / `[의뢰 N ●]`, `art_mail_bundle` 도트 아이콘, 컬러 이모지 금지)을 `TodoPopupPanel.OpenButton` 왼쪽 옆에 배치.
   - 확대 5탭 헤더(`ExpandedShell.tscn/.cs`): `MemoButton` 왼쪽 옆 `QuestButton`(`의뢰` / `의뢰 (N)`).
   - 중간 뷰(`MediumOverlay.tscn/.cs`): `questAlertCount > 0`일 때 소형 `QuestBadgeButton`(`의뢰 N`, `FocusMode=None`, 우클릭/휠클릭 패스스루) 표시 → 클릭 시 `SwitchToNormalBar()` + `OpenQuestPanel()`.
   - 최소화 뷰(`MiniTabPanel.cs`·`Main.MiniTab.cs`): `MouseFilter=Ignore` 계약(드래그·클릭 투과)을 유지한 채 `passiveCount`에 합산하고, 긴급 알림이 없을 때 `AlertLabel`에 `"의뢰 N"` 표시 + `Main.MiniTab.cs`에서 짧은 좌클릭으로 일반 뷰 복귀 시 긴급 컷신·대화 없이 `questAlertCount > 0`이면 `OpenQuestPanel()`을 열도록 연결한다.
   - 이유: 최소화·중간 뷰 클릭 투과·드래그 계약을 깨뜨리지 않으면서 3뷰 모두에서 새 의뢰·완료 대기를 알리기 위함이다.

7. **스탬프 개방 및 기존 테스트 갱신**:
   - `MilestoneCatalog.OpenFeatureGates`에 `GateQuest` 추가(`core` 9 + `weather` 1 + `quest` 2 = 12종 개방), `LifetimeStatsTracker.AddQuestCompleted()` 추가.
   - `tests/DesktopRail.Core.Tests/MilestoneTests.cs:59` 단언을 `12`로 갱신하고 `DesktopRail.Core.Tests.csproj`에 `game/data/passenger_quests.json`을 `CopyToOutputDirectory="PreserveNewest"`로 등록한다.
   - 이유: `quest_1`/`quest_5` 마일스톤을 개방하고 `Category=Data` 테스트가 실 데이터 파일을 읽게 하기 위함이다.

8. **시각 캡처**:
   - `game/Main.DevCompanion.cs`에 `--dev-ui=quest-popup`, `--dev-ui=quest-popup-expanded`, `--dev-ui=quest-story`를 추가(`--no-save` 전용, 「기쁨」 해금 + Offered/Active/ReadyToComplete/동종 대기 퀘스트 시드)한다.
   - 1080p·100% 및 `--dev-screen=1280x720@1.25`로 6장을 `docs/ai-log/assets/companion-v2-unit3/`에 캡처하고 직접 이미지 파일을 열어 겹침·잘림·헤더 침범 없음을 확인한다(가상 키 `F13` 외·마우스 조작 금지).
   - 이유: 720p·125% 낮은 일반 바와 확장 헤더 아래 배치, 선택지 열 충돌 여부를 눈으로 확인하기 위함이다.

## 할 일
### A. Core (`src/DesktopRail.Core`)
- `Companion/QuestModels.cs`: `QuestKind` (`Keystrokes`, `FocusSession`, `DeliverResource`, `ListenStory`, `WitnessWeather`), `DeliverResourceKind` (`None`, `Gears`, `Fuel`), `QuestState` (`Offered`, `Active`, `ReadyToComplete`, `Completed`), `QuestRewardDef`, `PassengerQuestDef`, `PassengerQuestData`, `QuestViewItem` (순서·`IsQueuedBehindSameKind`·`RemainingSec` 등), `QuestCompletionRewardResult`.
- `Companion/PassengerQuestCatalog.cs`: JSON 로드·검증(`DeliverResource` 동종 금지 & `maxRewardCoins < minDeliverCoins`, `WitnessWeather` `weatherKind`·`target>=1`, `ListenStory` `storyLines` 3~5줄·`storyChoices` 2~3개·`suggestedAction==null`·58자 상한·이모지 차단, `maxDurationMinutes` 20..60).
- `Companion/PassengerQuestEngine.cs`:
  - `Restore(offered, active, cooldownSec, catalog)` / `CaptureOffered()` / `CaptureActive()` / `CooldownRemainingSeconds`.
  - `OnStationArrived(int currentSection, bool companionUnlocked, Random rng)`: 쿨다운 0 이하 & `Offered.Count < 3`일 때 30% 확률 스폰(해금 전 미스폰) + 쿨다운 900초(15분) 설정.
  - `Tick(double wallDeltaSec, bool isCompactOrMinimized, WeatherKind activeWeather, out int newlyReadyCount)`: `IsAway || IsInGarage`면 호출부에서 `wallDeltaSec=0`으로 멈춤; `Offered` `OfferRemainingSeconds` 차감/만료; `Active`는 `WitnessWeather`일 때 `isCompactOrMinimized`면 기한·감상 모두 일시정지, 그 외 정상 차감/만료; `WitnessWeather`는 지정 기상이 활성일 때 실초 누적(`_witnessAccum` 소수점 누적 후 정수 `Current` 반영 → 1.0초 미만 프레임 누적 유실 방지) 후 `Target` 도달 시 `ReadyToComplete`.
  - `RecordKeystrokes(int count)` & `RecordFocusCompleted()`: 각각 해당 `QuestKind`의 `Active` 목록 **선두 1건(가장 먼저 수락한 1건)**만 누적, 도달 시 `ReadyToComplete`.
  - `TryAccept(string instanceId)` (`Active` 무제한), `TryDecline(string instanceId)`, `TryAbandon(string instanceId)`, `TryCompleteListenStory(string instanceId)`, `TryComplete(string instanceId, Func<QuestKind, PassengerQuestDef, bool> deliverHandler, out ...)`.
- `TrainSimulation.WeatherTuner.cs` (또는 `TrainSimulation.cs`): 퀘스트 보상/납품용 `AddGears(double)`, `TrySpendGears(double)`, `TrySpendFuel(double)`(`TankCapacity` 비율 아닌 실수량 차감, `FuelTank` 음수 방지, `StateMutated` 발행).
- `Companion/LifetimeStatsTracker.cs`: `internal void AddQuestCompleted() => TotalQuestsCompleted++;`.
- `Companion/MilestoneCatalog.cs`: `OpenFeatureGates`에 `GateQuest` 추가.
- `GameSession.Quest.cs` + `GameSession.cs`: `AttachQuests(catalog, utcNow)`, `OfferedQuests`, `ActiveQuests`, `QuestSpawnCooldownSec`, `QuestAlertCount`(Offered + ReadyToComplete), `QuestsChanged` / `QuestCompleted` 이벤트, `AcceptQuest`, `DeclineQuest`, `AbandonQuest`, `CompleteQuest`(즉시 지급: `CoinsMinutes * BaseCoinIncomePerMin() + FixedCoins`, `RefillFuelClamped(FuelRatio * TankCapacity)`, `AddGears(Gears)`, `Lifetime.AddQuestCompleted()`, `CheckMilestones(utcNow)`), `CompleteListenStoryQuest(instanceId)`(완독 시 `ReadyToComplete` 전환), `UpdateQuests(wallDeltaSeconds, isCompactOrMinimized, activeWeather)`, `RecordDailyKeystrokes`/`UpdateFocusTimer`/`OnStationArrived` 연동.

### B. 데이터 & 프로젝트
- `game/data/passenger_quests.json`: 스키마에 맞춘 `[초안]` 5유형 커버 견본 10종+.
- `tests/DesktopRail.Core.Tests/DesktopRail.Core.Tests.csproj`: `game/data/passenger_quests.json` 등록.

### C. UI · 게임 (`game/`)
- `game/ui/QuestPopupPanel.tscn` / `.cs`: `TodoPopupPanel`과 같은 Control 아키텍처 + 우측 도킹 + `art_mail_bundle` 아이콘 + 제안 목록(`Offered`: `[수락]`/`[거절]`, 대기 남은 분) + 진행 목록(`Active`/`ReadyToComplete`: 진행 바·남은 분·동종 대기 시 `"대기 중 (앞선 동일 의뢰 완료 후 진행)"` 안내·`[납품 & 완료]`/`[이야기 듣기]`/`[완료]`/`[포기]`) + 무페널티 안내 + `ScrollContainer` 높이 클램프(`winSize.Y - 12dp`, `_expandedContentRect` 안쪽, `TodoPopupPanel` 좌측 `OpenButton`).
- `game/Main.Quest.cs`: `InitQuests`, `SetupQuestUi`, `TeardownQuestUi`, `UpdateQuestUi`, `OpenQuestPanel`, `CloseQuestPanel`, `TryStartQuestStory`, `CompleteActiveQuestStoryIfFinished`, `RefreshQuestControls`.
- `game/Main.Todo.cs`: `_dockStates` 4슬롯(`sound`, `todo`, `quest`, `dialogue`) 상호 배타 + `OpenButton` X좌표 여유 계산.
- `game/Main.cs`, `Main.Init.cs`, `Main.ControlUi.cs`, `Main.ControlUiLayout.cs`, `Main.Narrative.cs`, `Main.Menus.cs`(4줄 이내!), `Main.MiniTab.cs`, `DialogueBubblePanel.cs`: 배선.
- `game/ui/ExpandedShell.tscn/.cs`, `game/ui/MediumOverlay.tscn/.cs`, `game/ui/MiniTabPanel.cs`: 3뷰 알림 배지·클릭 연결(클릭 투과·포커스 없음 유지).

### D. 단위 테스트 (`tests/DesktopRail.Core.Tests`)
- `PassengerQuestTests.cs` (`[Trait("Category", "Data")]` 데이터 검증 + 시뮬레이션 전 케이스) + `MilestoneTests.cs:59` (`12`) 갱신.

### E. 캡처 & 보고
- `game/Main.DevCompanion.cs` 3모드 추가 + 1080p·720p × 125% 캡처 6장(`docs/ai-log/assets/companion-v2-unit3/`) 확인 + 보고서 `docs/ai-log/assets/companion-v2-unit3/report.md`.

## 이번 작업의 위험(작업마다 새로 쓴다)
- `Main.Menus.cs`(786줄)에 15줄 이상 넣으면 800줄 상한을 넘는다(반드시 4줄 이내로 막고 헬퍼는 `Main.Quest.cs`에 둔다).
- `AttachQuests` 호출 전에 런타임 퀘스트가 스냅샷을 덮어쓰면 `SaveSchemaV3Tests` 왕복 테스트가 깨진다.
- `WitnessWeather`가 `Collapsed`/`Medium`에서 타이머/감상 누적을 멈추지 않거나 소수 초를 버리면 단위 테스트·설계(#28)와 어긋난다.
- `DeliverResource`에서 `TankCapacity`에 구간 배율을 곱해 비교하면 후반 구간에서 차익거래가 생기거나 `CoinsMinutes > 0`을 실수로 허용할 수 있다.
- `DialogueBubblePanel`에서 `[승객 의뢰]` 말풍선을 중간에 `Dismiss()`할 때 완료로 오인하면 안 된다.
- `MiniTabPanel`·`MediumOverlay` 배지 추가 시 `MouseFilter`나 `FocusMode`를 잘못 두면 클릭 투과·드래그·`WS_EX_NOACTIVATE`가 깨진다.

## 완료 기준(검증 명령과 기대 결과)
- `.\tools\run_checks.ps1` → 5줄 모두 `PASS` (`Category=Data` 신규 포함 전량 PASS, `Category!=Data&Category!=Godot` 전량 PASS, 게임 빌드 경고 0, KeyProbe `PASS`, 경제 시뮬레이터 = 기준 출력).
- `.\tools\run_checks.ps1 -Tier godot` → Godot 스모크 `6/6 PASS`, 경고 0.
- 캡처 6장(`quest-popup_*`, `quest-popup-expanded_*`, `quest-story_*` × `1080p_100` / `720p_125`) 직접 열어 시각 이상 없음 확인.
- 작업 브랜치에 역할별(예: 코어 / UI·게임 / 테스트·데이터·보고서) 커밋(`main` 병합·push 금지).

## 보고 형식
상세 보고서는 `docs/ai-log/assets/companion-v2-unit3/report.md`에 쓰고(스크린샷도 같은 폴더), 답으로는 아래만 짧게 돌려준다.
- 결과 한 줄과 커밋 SHA
- 지시서와 다르게 한 것과 이유 (없으면 "없음")
- 스스로 내린 결정과 이유
- 시도했다 버린 방법
- 남은 의문·막힌 것
- 확인 못 한 항목은 '불확실'
- 검증 결과 요약(통과·실패 수)과 로그 경로, 상세 보고서 경로

Placement: this machine (local), the user named it.
