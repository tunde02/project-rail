# 동반자 v2 단위 ③ 구현 보고서

- 브랜치: `tunde02/companion-v2-unit3` (main 병합·push 하지 않음)
- 작업자: Claude Opus 5.5 워커 (Orca task `task_735c05dea3be`)
- 기준 문서: [`docs/COMPANION_V2_TECH.md`](../../../COMPANION_V2_TECH.md) 6장, 코디네이터 보충 지시(교차 검토 18회차 #1)
- 커밋(역할별): `9fc5224`(코어), `e083470`(UI·게임 배선), 이 보고서가 들어간 마지막 커밋(데이터·테스트·캡처)

## 1. 결과 한 줄

단편 승객 퀘스트 5유형(타자·집중·납품·이야기 듣기·기상 감상)을 엔진·카탈로그 검증·세션 연동으로 넣고, 우측 도킹 의뢰 팝업과 3뷰 배지(일반·확대 외부 버튼, 확장 셸 버튼, 중간 뷰 배지, 최소화 탭 표시), 이야기 말풍선 `[승객 의뢰]` 태그·완독 판정, `quest_1`/`quest_5` 스탬프를 열었다. `run_checks` 5줄 PASS, Godot 계층 6/6 PASS(경고 0), 캡처 6장(+확인용 2장).

## 2. 할 일별 결과

| # | 할 일 | 결과 |
|---|---|---|
| 1 | JSON 스키마 | `game/data/passenger_quests.json` 루트 `{schemaVersion:1, quests:[...]}`. 지정 필드 그대로, 문자열 열거형은 camelCase(정수 금지). `[초안]` 견본 13종: 타자 2·집중 2·납품 4(톱니 2·연료 2)·이야기 2·감상 3(가랑비·반딧불이·별똥별). |
| 2 | 납품 경제 부등식 | `PassengerQuestCatalog.Validate`: 납품 유형은 `CoinsMinutes == 0 && FuelRatio == 0`, 동종 보상 금지, `MaxRewardCoins < MinDeliverCoins`(역 가격 0.8~1.3배, `TankLv1 = 120`). 보충 지시대로 납품 연료 보상을 금지하고 견본을 `fixedCoins`로 바꿨다. 비납품 `FuelRatio`는 [0, 0.50]. |
| 3 | 시계·저장 보호 | 모든 타이머는 `_Process`의 `AppliedWallDeltaSeconds`(비배속, 부재·차고 0)로만 흐른다(`UpdateQuestsFrame`). 감상 의뢰는 최소화·중간 뷰에서 기한과 감상 누적을 함께 멈춘다. `AttachQuests` 전에는 스냅샷 원본(`OfferedQuests`/`ActiveQuests`/쿨다운)을 그대로 두고, `WithCompanionRuntimeState`가 런타임 상태로 덮어쓴다. |
| 4 | 이야기 완독 | [이야기 듣기] → 팝업 닫기 → `DialogueBubble.OpenCasual(storyLines + choices)`, `SourceId = "quest:{instanceId}"`. `DialogueBubblePanel`은 이 접두사면 헤더를 `[승객 의뢰]`로 쓴다. `OnDialogueBubbleAdvance`(대화 버튼 진행 분기 포함)에서 Advance 전에 퀘스트 이야기가 열려 있었고 직후 `!IsCasualOpen`일 때만 `CompleteListenStoryQuest`. Dismiss·뷰 전환·도킹 양보로 닫힌 것은 완료가 아니다. |
| 5 | 우측 도킹·파일 | `_dockStates` 4칸(sound, todo, quest, dialogue) 상호 배타. 로직 `game/Main.Quest.cs`, UI `game/ui/QuestPopupPanel.tscn/.cs`. `Main.Menus.cs`는 3줄 추가(786 → 789). |
| 6 | 3뷰 배지 | 해금 전: 스폰·수행·버튼·배지·메뉴 모두 끔. 일반 바·확대 외부: `[의뢰]`/`[의뢰 N ●]`(아이콘 `art_mail_bundle`, 이모지 없음)를 메모 버튼 왼쪽에. 확장 셸: 메모 왼쪽 `의뢰`/`의뢰 (N)`. 중간 뷰: `의뢰 N` 배지(FocusMode=None, 우클릭·휠클릭 패스스루, 클릭 → 일반 뷰 → 팝업). 최소화 탭: MouseFilter 그대로, `passiveCount`에 합산, 긴급 알림이 없으면 `의뢰 N`. 짧은 좌클릭 복귀 때 긴급 컷신·대화가 없고 알림이 있으면 팝업을 연다. |
| 7 | 스탬프·테스트 | `MilestoneCatalog.OpenFeatureGates`에 `GateQuest` 추가(12종 개방), `LifetimeStatsTracker.AddQuestCompleted`, `MilestoneTests` 12로 갱신, 테스트 csproj에 데이터 파일 링크. 신규 `PassengerQuestTests` 26건(Data 2건 포함). |
| 8 | 캡처 | `--dev-ui=quest-popup|quest-popup-expanded|quest-story`(`--no-save` 전용, 기쁨 해금 세션, 제안·진행·완료 가능·동종 대기 시드). 1080p·100%와 720p·125% 6장(9절), 직접 열어 확인. |

## 3. 지시서와 다르게 한 것과 이유

1. **여는 버튼 글자에 대괄호를 넣지 않았다**: `의뢰`/`의뢰 N ●`. 지시서의 `[의뢰]`는 버튼 표기로 읽었고, 옆의 메모 버튼(`메모`)과 모양을 맞췄다.
2. **확인용 개발 모드 2개와 캡처 2장을 더 만들었다**: `--dev-ui=quest-medium|quest-mini`. 중간 뷰 배지와 최소화 탭 `의뢰 N`은 6장 캡처에 나오지 않아 따로 확인했다(`quest-medium_1080p_100.png`, `quest-mini_1080p_100.png`). `quest-mini`는 긴급 알림이 있으면 `의뢰 N`이 가려지므로 대기 서사를 비우고 찍는다.
3. **`MediumOverlay.UpdateState`·`MiniTabPanel.UpdateState`에는 기본값 0인 인자를 덧붙였고, `ExpandedShell`은 `UpdateState` 대신 `SetQuestState`를 새로 뒀다.** 기존 호출부를 건드리지 않으려는 것이다.

## 4. 스스로 내린 결정과 이유

- **감상 의뢰의 선두는 (유형, 기상)별이다.** 다른 기상의 감상은 서로 막지 않는다. 타자·집중은 유형별 선두만 진행(A안).
- **동종 대기 중인 Active도 기한이 정상 차감된다**(만료될 수 있음, 명세 그대로). ReadyToComplete는 기한이 없다. → 10절 남은 의문.
- **집중 의뢰는 5분 이상이고 95% 실경과를 통과한 완료만 센다**(포모도로 보상과 같은 조건).
- **역 도착 스폰과 `CompleteQuest`는 차고 정산 중에 막는다.**
- **텍스트 상한**: 제목 16, 승객 이름 12, 설명·완료 문구·대사 58, 선택지 라벨 12자. 이모지 차단. `weatherKind`는 감상 전용, 이야기 필드는 이야기 전용, 납품 필드는 납품 전용으로 강제.
- **보상 톱니가 창고를 넘으면 `SurplusGears`로 보낸다**(역에서 판매).
- **카드 순서는 완료 가능 → 제안 → 진행 중.** 바로 눌러야 할 것을 위에 둔다.
- **낮은 팝업(최대 높이 < 220dp, 일반 바)에서는 카드를 접는다**: 설명 줄은 툴팁으로, 남은 시간·보상 줄과 버튼은 한 줄로. 1080p 일반 바에서 카드 두 장과 버튼이 보인다.
- **카드는 구조 키(인스턴스·상태·대기 여부·접힘)가 바뀔 때만 다시 만들고**, 진행 바·숫자·남은 시간은 제자리에서 갱신한다(타자마다 노드를 새로 만들지 않음).
- **열린 이야기의 인스턴스 id는 말풍선 `SourceId`에서 바로 읽는다**(`DialogueBubble.CasualSourceId`). 별도 필드를 두지 않아 오래된 값을 비울 일이 없다. 선택지 답으로 이어져도 `SourceId`가 유지된다.
- **우측 도킹 배치 계산을 `ComputeRightDockLayout`으로 뽑아** 메모·의뢰가 같은 영역·폭·높이 규칙을 쓴다.
- **보기 메뉴에 `승객 의뢰 열기/닫기 (N)` 항목**을 두고 해금 전에는 끈다. 중간·최소화 뷰에서 고르면 일반 뷰로 돌린 뒤 연다.
- **토스트**: 달성 시 `승객 의뢰 「제목」 달성 — [의뢰]에서 [완료]를 눌러 보상을 받으세요.`, 완료 시 `의뢰 「제목」 완료 (금화 +N · 톱니 +N). 완료 문구`. 효과음은 기존 `unlock`·`coin`·`page_turn`·`denied`만 쓴다.

## 5. 시도했다가 버린 방법

- 납품 연료 보상을 1레벨 탱크 기준으로 고정하는 특례 → 보충 지시(18회차 #1)로 `FuelRatio == 0` 강제로 바꾸고 특례를 지웠다.
- 타자마다 상태 목록을 다시 만들어 달성 여부를 비교 → 엔진의 `_justReady` 목록으로 바꿨다.
- 이야기 인스턴스 id를 `Main` 필드에 따로 들고 매 프레임 정리 → `SourceId` 파싱으로 대체.
- 카드 설명을 늘 보이기 → 일반 바에서 카드 한 장만 보여 접힘 배치를 넣었다.
- 진행 중 → 제안 순 정렬 → 캡처·실사용 모두 제안 카드가 스크롤 아래로 숨어 순서를 바꿨다.
- `--dev-screen` 없이 캡처 → 이 PC 모니터(3440폭) 배치로 찍혀 `--dev-screen=1920x1080@1`을 붙였다.

## 6. 경제 요약

| 항목 | 값 |
|---|---|
| 스폰 | 역 도착마다 30%, 쿨다운 15분, 제안 유지 20분, 제안 최대 3건 |
| 기한 | 수락 후 20~60분(모든 유형) |
| 납품 차익 방지 | 납품 보상 금화 상한 < 납품물 최저 판매가(역 0.8배). 견본 4종 모두 통과(Data 테스트). |
| 견본 보상 | 비납품: 금화 8~18분치(현재 구간 기본 분당 수입 × 분) 또는 연료 15~30%, 톱니 5~20. 납품: 고정 금화 2~40 + 톱니 0~8 |

경제 시뮬레이터(`economy_sim.py`)에는 퀘스트를 넣지 않았다. 기준 출력은 바뀌지 않았다(`run_checks` 경제 시뮬레이터 = 기준 출력).

## 7. 보고할 위험

| 위험 | 확인 결과 |
|---|---|
| 세이브 호환 | 스키마 v3 그대로, 단위 ① 때 만든 `OfferedQuests`/`ActiveQuests`/`QuestSpawnCooldownSec` 필드를 채운다. 왕복·Attach 전 원본 유지·잘못된 항목 정리 테스트 있음. |
| 배속 | 퀘스트 타이머는 배속이 곱해지지 않는 델타만 받는다(테스트: 부재·차고 정지). |
| 800줄 제한 | `Main.Menus.cs` 789줄(≤795), `PassengerQuestTests.cs` 629, `QuestPopupPanel.cs` 604, `Main.cs` 593. |
| 포커스 | 팝업·배지 버튼은 모두 FocusMode=None. 우클릭·휠클릭은 보기 메뉴·뷰 순환으로 넘긴다. |
| 720p·125% | 일반 바 팝업은 접힘 배치 + 스크롤. 캡처 9절. |

## 8. 검증 결과

- `.\tools\run_checks.ps1` 5줄 PASS — 로그 `.checks/checks-20261209-210248.log`
  - ① 데이터 19개, ② 시뮬레이션 518개, 게임 빌드 경고 0, KeyProbe `--selftest`, 경제 시뮬레이터 = 기준 출력
- `.\tools\run_checks.ps1 -Tier godot` 6/6 PASS, 경고 0 — 로그 `.checks/checks-20261209-210429.log`
- Core 테스트(Godot 분류 제외) 511 → 537건.
- 환경 메모: 이 워크트리에는 Godot import 캐시(`.godot/uid_cache.bin`)가 없어 처음 Godot 계층이 6건 모두 `ERROR: Resource file not found: res://`(uid로 등록된 `MCPRuntime` 자동 로드)로 실패했다. `--headless --import`로 캐시를 만든 뒤 통과했다. 이때 줄끝만 바뀐 기존 `.import` 85건은 되돌렸고, 새 스크립트의 `.cs.uid` 2개(`Main.Quest`, `QuestPopupPanel`)만 기존 관례대로 커밋했다. 단위 ③ 밖의 미추적 `.import`·`.cs.uid`는 커밋하지 않았다.

## 9. 캡처

`--dev-ui=<모드> --dev-screen=WxH@배율 --no-save --dev-capture=3`으로 사용자 입력 없이 찍었다.

| 화면 | 1080p 100% | 720p 125% |
|---|---|---|
| 의뢰 팝업(일반 바, 접힘 배치) | ![](quest-popup_1080p_100.png) | ![](quest-popup_720p_125.png) |
| 의뢰 팝업(확대 외부 뷰, `의뢰 2 ●` 버튼) | ![](quest-popup-expanded_1080p_100.png) | ![](quest-popup-expanded_720p_125.png) |
| 이야기 말풍선(`[승객 의뢰]` 태그) | ![](quest-story_1080p_100.png) | ![](quest-story_720p_125.png) |

확인용: 중간 뷰 `의뢰 2` 배지 ![](quest-medium_1080p_100.png), 최소화 탭 `의뢰 2` ![](quest-mini_1080p_100.png)

동종 대기 카드(`[초안] 뜨개질 마감` 집중 의뢰)는 시드에 있으나 목록 아래쪽이라 6장에는 보이지 않는다.

## 10. 남은 의문·불확실 항목

1. **남은 의문**: 동종 대기 중인 의뢰의 기한도 흐른다(명세 그대로). 앞선 의뢰가 오래 걸리면 뒤 의뢰는 시작도 못 하고 만료될 수 있다. 대기 중에는 기한을 멈출지 오너 판단.
2. **남은 의문**: 감상 의뢰는 최소화·중간 뷰에서만 멈춘다(명세). 확장 5탭 뷰처럼 바깥 풍경이 안 보이는 뷰에서도 감상이 쌓인다.
3. **불확실**: 실제 마우스 클릭으로 [수락]·[완료]·[납품 & 완료]·[이야기 듣기]·중간 뷰 배지·최소화 탭 클릭을 눌러 보지 않았다(사용자 마우스 조작 금지). 규칙은 Core 테스트로, 화면 배선은 빌드·캡처로만 확인했다.
4. **불확실**: 이야기 말풍선을 끝까지 넘겨 완료되는 경로는 게임 안에서 돌려 보지 않았다(Core의 `CompleteListenStoryQuest`는 테스트됨).
5. **불확실**: 접힌 카드의 설명 툴팁이 활성화하지 않는 오버레이 창에서 뜨는지.
6. **불확실**: 실제 720p·125% 모니터 표시(캡처는 흉내).
7. 견본 문구는 모두 `[초안]`이다. 정식 대사(Gemini 작성·Claude 교차 검토)로 바꿔야 한다.
