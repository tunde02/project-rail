# 작업: 동반자 v2 단위 ① 구현 — 세이브 v3 전체 선행 정의 · 간이 메모 · 선택지 대화 · 누적 통계 · 1차 스탬프 9종

저장소·브랜치: project-rail, 이 워크트리의 작업 브랜치(Orca가 만든 new-child 브랜치). **main 병합·push 금지**(메인 에이전트가 검증 뒤 병합한다). 하위 단계마다 검증된 지점까지 커밋해도 된다.

먼저 읽을 것:
- `AGENTS.md` 전체(특히 "프로토타입 & 빌드", "테스트 단계", 800줄 분할 규칙, 가상 키 F13만 사용)
- `docs/COMPANION_V2_TECH.md` — 1.2·1.3·1.4·1.5절, 5장 전체(5.1~5.4), 7장(7.1·7.2), 8장(8.1·8.2), 9장 단위 ① 행, 10장 중 단위 ① 해당 항목, 11장 #1·#2·#6·#7·#8·#9·#16·#17·#18·#25·#27
- 검토 원문(필요한 번호만): `docs/ai-log/assets/companion-v2-design/claude_review.md`
- 코드: `src/DesktopRail.Core/Snapshots.cs`, `src/DesktopRail.Core/Companion/CompanionModels.cs`, `src/DesktopRail.Core/GameSession.cs`, `src/DesktopRail.Core/Story/GirlChatCatalog.cs`·`GirlChatModels.cs`, `src/DesktopRail.Core/Companion/DailyStatsTracker.cs`·`FocusTimer.cs`, `src/DesktopRail.Windows/WindowStyles.cs`·`Native.cs`, `game/ui/DialogueBubblePanel.cs`·`DialogueBubble.tscn`, `game/ui/JournalTab.*`, `game/ui/FocusTimerChip.*`, `game/Main.ControlUi.cs`, `game/Main.DevShot.cs`(스모크 러너)

## 오너 요구(원문)
- 동반자 v2 방향 확정(2026-12-09): 설계서 `docs/COMPANION_V2_TECH.md` v0.2와 12장 결정 표(`D-V2-1`~`D-V2-3`)가 오너 합의본이다.
- 모델 보완(2026-12-09): *"현재 claude 토큰량이 많으니, 기본 모델을 opus medium에서 opus high로 변경. 나머지는 그대로 진행하면 돼."*
- 대사 규칙(2026-12-09): 대사·스크립트는 Gemini가 쓰고 확정 전 Claude 교차 검토를 거친다(`AGENTS.md`).

## rail이 덧붙인 조건(이유)
1. **대사 본문은 쓰지 않는다.** `girl_chat.json`의 선택지 대화와 `milestones.json`의 에피소드 대사는 구조·검증이 돌아가는 최소 견본만 넣고, 각 대사 `text` 앞에 `[초안]`을 붙인다(선택지 대화 견본 2개: `{task}` 사용 1개 + 비메모 1개, 마일스톤 9종은 id·조건·`featureGate`·제목은 확정값, 에피소드 대사는 `[초안]` 1~2줄). 이유: 대사는 Gemini 담당이고, 실제 본문은 이 작업 뒤 Gemini가 쓰고 Claude가 교차 검토한다. `[초안]` 표시는 나중에 빠짐없이 교체됐는지 grep으로 확인하기 위해서다.
2. **연료 이관은 버전 조건 없이 "복원 시 `FuelTank > TankCapacity`이면 초과분을 `SurplusFuel`로 옮김"으로 구현한다.** 설계서 8.2절 3항은 `SchemaVersion <= 2`일 때만 이관한다고 썼지만, 단위 ①에서 v3로 올리고 탱크 축소(8h→2h)는 단위 ②에서 하므로, 단위 ① 빌드로 저장한 v3 세이브를 단위 ② 빌드가 읽을 때 버전 조건이면 이관이 빠져 연료가 잘린다. 단위 ①에서는 `TankHours`를 바꾸지 않는다(그대로 8h라 이관은 사실상 발동하지 않음). 기존 복원이 초과분을 이미 어떻게 처리하는지 먼저 확인하고, 다르게 바꿨으면 보고한다.
3. **`StallReason`·`WeatherKind?` 등 8.1절의 v3 필드는 전부 타입과 저장·복원·정규화까지만 정의하고 동작은 붙이지 않는다**(조율기·최소 정차·게임 내 시간 흐름·퀘스트·ASMR 5채널은 단위 ②~④). 기존 열거형에 새 멤버를 추가하지 않는다(1.4절 1항). 이유: 단위 사이 세이브 왕복에서 필드가 버려지지 않게 하되(1.4절 3항) 이번 범위를 넘는 동작 변경을 막기 위해서다.
4. **`Main.ControlUi.cs`(지금 881줄)에는 기능을 더하지 않는다.** 메모·선택지 연결은 `Main.Todo.cs` 등 새 partial에 두고, 꼭 `ControlUi`를 고쳐야 하면 먼저 동작 변경 없는 분할 커밋을 따로 만든다. `Main.Menus.cs`(784줄)·`Main.DevShot.cs`(779줄)도 800줄을 넘기게 되면 같은 방식으로 나눈다. 이유: `AGENTS.md` 800줄 규칙.
5. **우측 도킹 슬롯 배타(6.4절)는 이번에 있는 팝업(`SoundPanel`, `TodoPopupPanel`, `DialogueBubblePanel`)만 대상으로 구현하되, 단위 ③의 `QuestPopupPanel`을 끼울 수 있는 형태로 둔다.** 이유: 메모 팝업이 생기면서 겹침이 지금 바로 생긴다.
6. **자동 시험은 사용자 마우스·키보드를 건드리지 않는다.** `todo-input` 스모크는 입력 모드 진입/이탈을 코드로 호출해 ① 포그라운드 전환·복귀 ② `WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_LAYERED` 유지 ③ 클릭 투과 정책 불변만 검증한다. 한글 IME 마지막 음절 확정은 자동 검증하지 않고 오너 실기 항목으로 넘긴다. 이유: `AGENTS.md`·`HANDOFF.md` 3절(가상 키는 F13만, 마우스 시험은 허락 없이 하지 않음).
7. **Godot 4.7 API 유무(`LineEdit.ApplyIme()`, `LineEdit.EditingToggled` 등)는 추측하지 말고 확인한다**(Godot MCP `class-info` 또는 빌드). 없으면 설계서의 Win32 `ImmNotifyIME` 경로를 쓰고 보고서에 어느 쪽인지 적는다.

## 할 일 (설계서 9장 단위 ① 행 순서)
1. 세이브 스키마 v3: 8.1절 필드 전체 선행 정의, `CurrentSchemaVersion = 3`, `JsonDocument` 선버전 검사(`> 3`이면 `NotSupportedException`), `SanitizeCompanion` `c with { ... }` 전환 + 8.2절 정규화 상한, `SkyTimeMode` `"real_time"`→`"game_cycle"` 매핑 정의(실제 흐름은 단위 ②), 연료 초과분 이관(위 조건 2), 리플렉션 기반 전 공개 속성 왕복 테스트, v1 픽스처 유지, v1/v2→v3 및 v4 `FutureSchema` 테스트.
2. `KoreanParticle`(5.3절, 약어 규칙 포함) + `KoreanParticleTests`.
3. `TodoMemoStore`(5.1절: 5개·28자·제어문자 제거·`WasEverCompleted`) + `TodoMemoTests`, `TodoPopupPanel.tscn/.cs`(Control 장면, `ArtAssets.LoadUiTheme()`, 컬러 이모지 금지), `FocusTimerChip` 옆 `[메모]` 버튼·`ExpandedShell` 헤더·우클릭 메뉴 진입.
4. Win32 포그라운드·IME(5.2절): `_prevForeground` 저장/복원, `IsWindowInCurrentProcess`, 버튼 `FocusMode=None`, `ContextMenuEnabled=false`, 입력 중 단축키 가드, 이탈 4조건, `--dev-smoke=todo-input` 스모크(`Category=Godot` xUnit 래퍼 포함).
5. 선택지 대화(5.4절): `GirlChatChoice`·`Choices`·`RequiresTodoTask`·`AllowAsPrompt`, `Validate` 확장, 일반 풀 분리, `boundTaskId` 재검증·재바인딩, `DialogueBubblePanel` 선택지 행(마지막 줄 본문 클릭 진행 차단, 좁은 높이에서 우측 세로 열 폴백), 도트 아이콘 + 알림 점 배지.
6. 누적 통계(7.1절): `LifetimeStatsSnapshot`, `GameSession` 단일 증가 지점(이번 범위에서 생기는 것: 타자·집중 횟수/분·메모 완료; 퀘스트·조율 카운터는 필드만), 정차·거리는 `TrainSimulation` 파생(`TotalDistanceUnits`가 없으면 추가), `ResourceTab` 누적 기록 + `ScrollContainer`.
7. 마일스톤 1차 9종(7.2절 `core`): `MilestoneCatalog`·`milestones.json`(14종 `featureGate` 구조는 정의하되 ②~④ 게이트는 미개방 처리), v2→v3 첫 전환 시 이미 충족한 것은 알림 없이 일괄 부여, `JournalTab` `[승차권 스탬프 (N/14)]` 뷰 + 미확인 배지 합산, `MilestoneTests`·데이터 검증 테스트.
8. 기술 문서 갱신: `docs/COMPANION_V2_TECH.md`에 "단위 ① 구현 결과" 절을 추가해 설계와 다르게 한 점·API 확인 결과·남은 실기 항목을 적는다(설계 본문은 고치지 말고 다르게 한 곳만 표시).

## 이번 작업의 위험
- **세이브 손상 격리**: 역직렬화 순서·열거형 처리를 잘못 바꾸면 기존 v2 세이브가 `Corrupt`로 격리된다. v2 실제 형태의 JSON 픽스처로 로드 성공을 반드시 시험한다.
- **`c with` 전환 누락**: `SanitizeCompanion` 외에 `Sanitize` 계열에서 새 객체를 필드 나열로 만드는 곳이 남아 있으면 같은 사고가 난다. 리플렉션 왕복 테스트가 `CompanionStateSnapshot`뿐 아니라 `TrainStateSnapshot`·`AudioSettingsSnapshot` 새 필드도 덮는지 확인한다.
- **포그라운드 복귀 실패**: `SetForegroundWindow`가 실패하거나 이전 창이 사라졌을 때 우리 창이 포그라운드에 남아 사용자 타자를 먹는 상황. 이탈 4조건과 `IsWindow && IsWindowVisible` 검사를 빠뜨리지 않는다.
- **키 감지 회귀**: 입력 모드 중에도 Raw Input 타자 카운트(게이지)가 어떻게 동작해야 하는지 결정하고(메모 입력 글자가 게이지에 들어가는지), 고른 쪽과 이유를 보고한다.
- **일반 풀에 `{task}` 노출**: 기본 `[대화]` 무작위 풀·자율 미니 잡담(`AmbientChatterScheduler`)이 선택지/메모 항목을 집지 않는지 시험한다.
- **일반 바 높이**: 720p·125%에서 메모 팝업·선택지 말풍선이 잘리지 않는지 `--dev-capture`/`--dev-shot`으로 캡처해 확인한다.

## 완료 기준
- `.\tools\run_checks.ps1` 5줄 모두 PASS(데이터·시뮬레이션 테스트 수는 기존 14 + 344에서 늘어난 수를 보고, 게임 빌드 경고 0, KeyProbe, 경제 시뮬레이터 기준 출력 불변 — 이번 단위는 경제 수치를 바꾸지 않는다).
- `.\tools\run_checks.ps1 -Tier godot` 기존 5종 + `todo-input` = 6/6 PASS.
- 캡처: 일반 바·확장 뷰의 메모 팝업, 선택지 말풍선, `JournalTab` 스탬프 뷰, `ResourceTab` 누적 기록. 가능하면 720p·1080p × 100%·125%.
- `grep -rn "\[초안\]" game/data/girl_chat.json game/data/milestones.json` 결과 목록을 보고서에 붙인다.

## 보고 형식
상세 보고서는 `docs/ai-log/assets/companion-v2-unit1/report.md`에 쓰고(스크린샷도 같은 폴더), 답으로는 아래만 짧게 돌려준다.
- 결과 한 줄과 커밋 SHA
- 지시서와 다르게 한 것과 이유 (없으면 "없음")
- 스스로 내린 결정과 이유
- 시도했다 버린 방법
- 남은 의문·막힌 것
- 확인 못 한 항목은 '불확실'
- 검증 결과 요약(통과·실패 수)과 로그 경로, 상세 보고서 경로
