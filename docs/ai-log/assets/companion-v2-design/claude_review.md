# 동반자 v2 설계서(`docs/COMPANION_V2_TECH.md` v0.1) 독립 교차 검토

- 검토일: 2026-12-09
- 검토자: Claude Opus 5.5 (Orca 워커, 읽기 전용 검토)
- 검토 대상: `.checks/review-packet-20261209-145132.md`(작업 트리: `AGENTS.md`, `docs/HANDOFF.md`, 새 파일 `docs/COMPANION_V2_TECH.md`)
- 방법: 설계서 서술을 현재 코드(검토 묶음 허용 파일 + 아래 "목록 밖에서 읽은 파일")와 줄 단위로 대조했다. 경제 수치는 `tools/economy_sim.py`를 스크래치패드에 복사해 `TANK_HOURS = 2` 판과 "`TANK_HOURS = 2` + 최소 정지 3분" 판을 만들어 원본 기준 출력과 비교했다(원본 파일은 고치지 않았다).
- 줄 번호: `docs/COMPANION_V2_TECH.md:N`은 작업 트리의 새 파일 기준이다.

## 요약

| 심각도 | 건수 | 번호 |
|---|---|---|
| 높음 | 5 | 1, 2, 3, 4, 5 |
| 중간 | 13 | 6 ~ 18 |
| 낮음 | 10 | 19 ~ 28 |
| **합계** | **28** | |

가장 먼저 고쳐야 할 것:
1. **v3에서 새 열거형 값(`NarrativeKind.Milestone`/`Sighting`)을 일지에 넣으면 v2 실행 파일은 세이브를 "읽기 전용"이 아니라 "손상"으로 보고 격리한다**(#1). 설계서 1.4절이 기대는 보호가 이 경로에서는 작동하지 않는다.
2. **고정 캔버스 일반 바에서 입력 중 클릭 투과를 끄면, 창 위쪽의 보이지 않는 영역이 바깥 클릭을 삼킨다.** 포그라운드도 바뀌지 않아 4중 복귀 안전망이 하나도 걸리지 않는다(#2).
3. **포모도로 보상은 세션 중 프리셋을 바꾸거나 시계를 앞당기거나 1분 세션을 돌리면 부풀릴 수 있다**(#3).
4. **과부하 예열이 `Running`에서만 정의되어 있다.** 예열 중 역에 도착하거나 머무르기를 켜면 날씨가 영영 안 열리거나, 다시 출발하자마자 또 멈춘다(#4).
5. **구현 단위 ③이 그림이 ④에 있는 기상 모듈 3종을 판다.** ①의 마일스톤도 ②·③·④의 기능을 미리 참조한다(#5).

---

## 지적 목록

### 1. [높음] v3 신규 열거형 값 때문에 v2 실행 파일이 세이브를 "손상"으로 격리함 (1.4절의 읽기 전용 보호 무력화)
- **위치**: 1.4절(`docs/COMPANION_V2_TECH.md:37-39`), 7.2절 `NarrativeKind.Milestone`(`:337`), 3.4절 `NarrativeKind.Ambient 또는 Sighting`(`:185`), 8.2절 2항 "미정의 열거형 강등"(`:374`)
- **근거**: `src/DesktopRail.Core/Snapshots.cs:188`(전체 역직렬화를 먼저 함) → `:198`(그 **다음에** `SchemaVersion > Current` 검사), `Snapshots.cs:169`(`JsonStringEnumConverter`), `src/DesktopRail.Core/Story/StoryModels.cs:4-12`(v2의 `NarrativeKind`에 `Milestone` 없음), `src/DesktopRail.Core/Persistence/SaveRepository.cs:149-156`(`NotSupportedException`만 FutureSchema, 나머지는 Corrupt), `SaveRepository.cs:51-55`(Corrupt면 원본을 `save.corrupt.*.json`으로 격리)
- **문제**: v2 실행 파일은 v3 세이브를 `SaveGameSnapshot`(v2 형)으로 먼저 역직렬화한다. `Story.Journal[].Kind`에 `"milestone"` 같은 v2가 모르는 문자열 열거형 값이 있으면 `JsonStringEnumConverter`가 `JsonException`을 던진다. 그러면 버전 검사까지 가지 못하고 `InvalidDataException`(Corrupt)이 된다. 결과는 읽기 전용 안전 모드가 아니라 원본 격리 → `.bak` 시도(같은 v3라 역시 실패) → 새 게임이다. 8.2절의 "미정의 `StallReason`/`WeatherKind`는 `None`/`null`로 강등"도 정수 값에만 맞는다. 문자열 열거형에 모르는 이름이 오면 Sanitize까지 가기 전에 예외가 난다.
- **제안**:
  1. 마일스톤 에피소드와 첫 목격 스크립트는 `Story.Journal`에 새 `NarrativeKind`로 넣지 않는다. `CompanionStateSnapshot` 안의 별도 목록(예: `MilestoneEpisodes`)에 두거나, 기존 `Ambient` 값을 쓰고 출처는 문자열 태그로 구분한다. v2가 아는 형식 안에서는 새 열거형 값을 0개로 유지하는 것을 계약으로 적는다.
  2. v3부터는 `Deserialize`에서 `JsonDocument`로 `schemaVersion`만 먼저 읽는다. 미래 버전이면 전체 역직렬화 전에 `NotSupportedException`을 던져 v4 이후를 보호한다.
  3. 테스트: "v3 JSON(새 열거형 포함)을 v2 형으로 읽으면 Corrupt가 아니라 FutureSchema" 회귀 테스트. 이미 배포된 v2 바이너리는 고칠 수 없으므로 1이 필수다.

### 2. [높음] 고정 캔버스 일반 바에서 입력 중 클릭 투과를 강제로 끄면 보이지 않는 영역이 바깥 클릭을 삼킴
- **위치**: 5.2절 2항 "`allowActivate == true`이면 … `clickThrough`를 `false`로 강제 유지"(`docs/COMPANION_V2_TECH.md:228-229`), 5.2절 3항 복귀 조건(`:230-236`)
- **근거**: `game/Main.Layout.cs:76-83`(고정 캔버스에서 OS 창은 확대 높이, 일반 바는 그 아래 18%), `Main.Layout.cs:550-561`(`FixedCanvasPolicy.ShouldPassClickThrough`가 드러난 높이 위의 커서를 투과시킴), `Main.Layout.cs:567`
- **문제**: 일반 바(Docked)에서 간이 메모를 입력하는 동안 투과를 끈다고 하자. 그러면 OS 창의 위쪽 투명 영역(확대 높이 − 일반 바 높이)이 클릭을 받는다. 사용자가 그 위의 편집기를 클릭해도 클릭은 오버레이가 먹는다. 포그라운드도 그대로 오버레이라 5.2절 3-3항(`GetForegroundWindow() != NativeHandle()`)이 걸리지 않는다. `FocusExited`도 나지 않는다. 사용자는 편집기로 돌아갔다고 생각하지만, 타이핑은 계속 메모로 들어간다.
- **제안**: 입력 중에도 `ShouldPassClickThrough` 결과를 그대로 쓴다. 드러난 영역 밖 클릭은 뒤 창으로 가서 포그라운드가 바뀌고, 그것으로 복귀 조건이 걸린다. `allowActivate`가 바꿀 것은 "검사 마스크" 하나뿐이고(#8 대안을 쓰면 그것도 필요 없다), 투과 판정은 건드리지 않는다. 고정 캔버스 일반 바에서 위쪽 빈 영역을 클릭하는 경우를 owner-check 항목에 넣는다.

### 3. [높음] 포모도로 보상이 세션 중 프리셋 변경·시계 앞당김·1분 세션으로 부풀려짐
- **위치**: 4.1절(`docs/COMPANION_V2_TECH.md:193-205`), 특히 `GrantFocusCompletionReward(FocusTimer.WorkMinutes)`와 `Math.Max(10.0, …)`(`:196`), 설계 이유 1의 "중단 시 보상 0"(`:202`)
- **근거**: `src/DesktopRail.Core/Companion/FocusTimer.cs:11-12`(`MinMinutes = 1`, `MaxMinutes = 180`), `FocusTimer.cs:23-27`(`ConfigurePresets`가 진행 중 세션의 `WorkMinutes`를 바로 바꿈. 마감 시각은 그대로), `FocusTimer.cs:118-125`(벽시계 `utcNow >= _endsAtUtc`면 완료), `src/DesktopRail.Core/GameSession.cs:181-187`(`UpdateCompanionSettings` → `ConfigurePresets`), `GameSession.cs:267-277`
- **문제**:
  1. 25분 세션 도중 프리셋을 50분(또는 세이브상 최대 180분)으로 바꾸면, 25분 뒤 완료될 때 `WorkMinutes`가 50/180이다. 그래서 보상 배율이 2배/7.2배가 된다(금화 108분치, 연료 180% → 탱크 가득). 같은 값이 `DailyStats.RecordFocusCompleted`와 누적 `TotalFocusMinutes`에도 들어간다.
  2. 시스템 시계를 25분 앞당기면 그 자리에서 완료된다. 퀘스트는 시계 면역을 이유로 틱 차감을 골랐는데(6.2절), 보상이 붙는 포모도로는 벽시계 그대로다.
  3. `MinMinutes = 1`인데 금화 하한이 `Max(10, …)`이다. 0구간 1레벨 기준 분당 수입은 약 1.82G다(`TrainSimulation.cs:154-161` 공식: (4×0.75×1.0×2.8 + 2.5) ÷ 6분). 1분 세션이면 10G, 즉 약 5.5분치를 받는다. 설계서가 스스로 `MinMinutes=1`을 언급하지만 막지는 않는다.
- **제안**: `StartFocus` 때 세션 길이를 `SessionWorkMinutes`로 고정하고 보상·통계에는 그 값만 쓴다. 보상은 프리셋 25·50분에만 주고 하한 `Max(10, …)`은 없앤다(또는 25분 미만은 보상 0). 완료 판정과 별도로, `SessionFrameGuard` 프레임 델타(상한 5초)로 "실제로 흐른 집중 초"를 쌓는다. 이 값이 세션 길이의 95% 이상일 때만 보상한다(시계 앞당김 차단).

### 4. [높음] 과부하 예열이 `Running`에서만 정의되어 역 도착·머무르기·정지 이후 동작이 비어 있음
- **위치**: 2.3절 3항(`docs/COMPANION_V2_TECH.md:109-118`), 특히 "`Running` 상태의 `StepSingle`에서 …"(`:112`), "약 60~90초 내 … 정차"(`:114`), "먼저 도달한 시점"(`:116`)
- **근거**: `src/DesktopRail.Core/TrainSimulation.cs:223-236`(Docked/Staying에서는 소비 없음), `:244-258`(Running에서만 `need` 판정), `:280-281`(같은 스텝에서 역 도착 판정)
- **문제**:
  1. 예열 90초 동안 역에 도착하면 `DockedAtStation`이 되어 과부하 소비가 멈춘다. 후반 구간은 한 구간이 약 6분(5.4 × 5 ÷ 4.6)이라 4번 중 1번꼴로 생긴다. 남은 초를 어느 상태에서 깎는지 정해져 있지 않다. `Running`에서만 깎으면, 머무르기(`StayOnNextStation`)를 켠 사용자는 날씨가 **영영 열리지 않는다**. 탱크도 20% 이하에 묶인다.
  2. 정지 순간 `OverloadRemainingSeconds`를 0으로 만드는 규칙이 없다. 남은 초가 있으면 3분 뒤 다시 출발하자마자 과부하가 다시 붙어 곧바로 두 번째 정지가 난다(`CurrentStallReason = WeatherTuner`가 또 붙음).
  3. 실제 정지 시각: 가득 찬 탱크(잔여 20%)에서는 t = 0.2×120 ÷ (0.25×120/90 + 속도/60) ≈ 58~72초다(속도 1~4.6). **잔여가 0에 가까우면(탱크 80~81%에서 가동) 첫 1초 스텝에서 바로 정지한다.** 설계서의 "누르자마자 0%로 끊어지지 않고"(`:109`)와 "60~90초"는 경계 사례에서 맞지 않는다.
- **제안**: 예열 초는 운행 상태와 무관하게 시뮬레이션 시간으로 깎는다. 날씨 발동 조건은 "정지 또는 90초 경과 또는 역 도착" 중 먼저 오는 것으로 하고, 발동하는 순간 `OverloadRemainingSeconds = 0`으로 정리한다. 가동 조건에 "다음 역까지 남은 주행 시간 ≥ 90초"를 넣거나, 역 도착을 정차 연출로 인정한다. 더 단순한 대안도 있다. 연료 공식으로 정지를 유도하지 말고, 가동 직후 일정 시간(예: 60초) 뒤에 `StallReason.WeatherTuner`로 **명시적으로 정지 상태에 넣는다**. 생산량·속도에 따른 경계 사례가 사라진다. 테스트: 정확히 80%에서 가동, 예열 중 역 도착, 머무르기 예약, 정지 뒤 재출발 시 재정지 없음.

### 5. [높음] 구현 단위 ①→④ 순서에서 선행 의존성이 뒤집힘
- **위치**: 9장 표(`docs/COMPANION_V2_TECH.md:388-391`), 7.2절 이정표(`:329-334`), 6.3절(`:291-300`), 2.3절 모듈 표(`:90-99`)
- **근거**: `src/DesktopRail.Core/Companion/WeatherDirector.cs:4-10`(현재 `WeatherKind`는 3종). 새 기상 그림 `frost_snow_tile.js`·`steam_mist_band.js`·`sunshower_tile.js`는 단위 ④에 있다(`:391`).
- **문제**:
  - 단위 ③이 `FrostSnow`·`GoldenSteamMist`·`SunshowerSparkle` 모듈(해금 80·100·120톱니)을 파는데 그림은 ④에서 들어온다. ③만 병합된 빌드에서는 톱니와 탱크 80%를 내고도 하늘에 아무것도 안 나온다.
  - 단위 ②의 `WitnessWeather`("은빛 서리눈 감상")는 ③의 조율기와 ④의 서리눈이 있어야 의미가 있다.
  - 단위 ①의 마일스톤 `quest_1/5`(②), `weather_1`·`TotalWeatherTunings`(③), `postcards_all`(④에서 엽서 수가 4→9로 늘어남)이 아직 없는 기능을 참조한다. 특히 `postcards_all`은 ①~③ 동안 기존 4종을 다 모은 사용자에게 먼저 찍힌다. ④에서 엽서가 늘어도 "전체 수집" 스탬프는 남는다.
  - 단위 ②의 연료 비례 납품·보상(`TankCapacity × 0.2~0.4`, "연료 30% 건네주기")은 ③에서 탱크가 1/4로 줄면 실제 양이 4배 달라진다. ②에서 맞춘 균형이 ③에서 깨진다.
- **제안**:
  - (a) ③은 기존 3종 모듈(`LightRain`/`Fireflies`/`MeteorShower`)만 열고, 새 3종 모듈은 ④로 옮긴다. 또는 새 기상 그림 3종을 ③으로 당긴다.
  - (b) 마일스톤은 데이터에 `requiresFeature`를 두고, 그 기능이 들어온 단위에서 켠다. `postcards_all`은 "그 시점 카탈로그 전체"가 아니라 고정 ID 집합으로 정의하거나, ④ 이후에만 연다.
  - (c) ②의 연료 비례 수치는 ③ 이후 값을 기준으로 정하거나 ②를 ③ 뒤로 미룬다.
  - 대안 순서: ① 메모·대화·통계(마일스톤은 집중·타자·메모만) → ③ 조율기(기존 3종)·ASMR·포모도로 → ② 퀘스트 → ④ 그림·변종·남은 마일스톤.

### 6. [중간] 스키마 v3를 단위 ①에서 올리고 ②·③·④에서 필드를 덧붙이면 중간 빌드 사이 무손실 보호가 깨짐
- **위치**: 1.4절(`docs/COMPANION_V2_TECH.md:37-39`), 9장(`:388`) "스키마 v3 기반"은 ①, 8.1절의 퀘스트·정지·ASMR 필드는 ②·③
- **근거**: `Snapshots.cs:198`(버전 같으면 모르는 속성은 조용히 버림. STJ 기본값), `Snapshots.cs:381-389`(Sanitize 뒤 다시 저장)
- **문제**: ① 빌드(v3)와 ③ 빌드(v3)가 같은 버전 번호를 쓴다. 그래서 ③ 빌드로 만든 세이브(퀘스트·`UnlockedWeatherModules`·ASMR 볼륨)를 ① 빌드로 열면, 모르는 필드를 버린 채 자동 저장한다. 작업 트리를 오가며 실행하는 이 프로젝트 방식(워크트리·`run.cmd`)에서는 실제로 일어날 수 있다.
- **제안**: (a) 8.1절의 v3 필드 **전체**를 단위 ①에서 스냅샷 형식·Sanitize·왕복 테스트까지 먼저 넣고, 동작은 뒤 단위에서 붙인다. 또는 (b) 필드를 추가하는 단위마다 버전을 올린다(v3, v4, v5). (a)를 권한다.

### 7. [중간] `SanitizeCompanion`이 새 객체를 필드 나열로 만들기 때문에, v3 필드를 하나라도 빠뜨리면 매 저장·설정 변경마다 초기화됨
- **위치**: 8.2절(`docs/COMPANION_V2_TECH.md:372-378`)
- **근거**: `src/DesktopRail.Core/Snapshots.cs:429-439`(`new CompanionStateSnapshot { … }`로 다시 만듦. `c with { … }`가 아님), `GameSession.cs:30`·`:184`(생성·설정 변경마다 `SanitizeCompanion`), `GameSession.cs:388-393`(저장은 `CompanionSettings with`)
- **문제**: 지금 구조에서는 `CompanionStateSnapshot`에 필드를 추가하고 `SanitizeCompanion`에 한 줄을 빠뜨리면 그 필드가 매번 기본값으로 돌아간다. 오르골 볼륨 하나만 바꿔도 `LifetimeStats`·`TodoItems`·`ActiveQuests`가 0이 된다. 설계서는 정규화 규칙만 나열하고 이 함정은 적지 않았다.
- **제안**: `SanitizeCompanion`을 `c with { … }` 형태로 바꿔 모르는 필드가 기본 보존되게 한다. 그리고 "모든 공개 속성이 Serialize→Deserialize→Sanitize 왕복 뒤 같은 값"을 리플렉션으로 검사하는 테스트를 추가한다(새 필드를 넣을 때 자동으로 잡힌다).

### 8. [중간] `WS_EX_NOACTIVATE` 해제는 필요 없음. 스타일은 그대로 두고 포그라운드만 바꾸는 편이 안전함
- **위치**: 1.3절(`docs/COMPANION_V2_TECH.md:35`), 5.2절 1·2항(`:225-229`)
- **근거**: `src/DesktopRail.Windows/WindowStyles.cs:36-53`(복원 마스크), `game/Main.Layout.cs:214`(`ApplyState`가 **모든** 뷰 전환마다 `ApplyOverlayStyle` 호출. 5.2절 3-4항의 복귀 조건에 없는 Docked↔Expanded·탭 전환 포함), `WindowStyles.cs:60-72`(`ReleaseForeground`는 Z 순서상 아래 창을 고르는 휴리스틱)
- **문제**:
  1. Win32에서 `WS_EX_NOACTIVATE`는 "클릭으로 활성화되지 않음"이다. `SetForegroundWindow`/`SetActiveWindow`로 활성화하는 것은 막지 않는다(MSDN의 WS_EX_NOACTIVATE 설명: "To activate the window, use the SetActiveWindow or SetForegroundWindow function"). 이미 활성인 창에 NOACTIVATE를 다시 붙여도 비활성화되지 않는다. 그래서 스타일 해제·`SWP_FRAMECHANGED`·`SetClickThrough` 시그니처 변경은 위험만 늘린다. 플래그가 꼬여 해제 상태가 남으면 그 뒤 모든 클릭이 포커스를 뺏는다(복구 실패 시 안전하지 않음).
  2. `ReleaseForeground`는 "직전 포그라운드 창"이 아니라 Z 순서 아래의 일반 창을 고른다. 다른 항상 위 앱이 있으면 엉뚱한 창으로 포커스가 갈 수 있다.
- **제안**: `EnterTextInputMode`에서 `GetForegroundWindow()`를 `_prevForeground`로 저장하고, 스타일은 건드리지 않은 채 `SetForegroundWindow(hwnd)`만 부른다. `Exit`에서는 `_prevForeground`가 아직 유효하고(`IsWindow`·보임) 지금 포그라운드가 우리 창일 때만 그 창으로 돌린다. 아니면 `ReleaseForeground`로 폴백한다. 이러면 `SetClickThrough`·`ApplyOverlayStyle`·`WindowSmokeScenario`의 NOACTIVATE 검사와 충돌할 일이 사라진다. 활성화 실패(포그라운드 잠금)는 다음 프레임 감지로 바로 Exit되므로 무해하다.

### 9. [중간] 한글 IME·Godot 포커스 세부 함정: 조합 중 문자 유실, 별도 OS 팝업 창, 입력 중 단축키
- **위치**: 5.2절 3항(`docs/COMPANION_V2_TECH.md:230-236`)
- **근거**: `game/project.godot:34`(`window/subwindows/embed_subwindows=false`: Godot 팝업·컨텍스트 메뉴·툴팁이 별도 OS 창), `WindowStyles.cs:130-135`(이미 있는 `IsWindowInCurrentProcess`), `game/ui/DialogueBubblePanel.cs:264-268`(이 앱은 우클릭을 자체 컨텍스트 메뉴로 씀)
- **문제**:
  1. 3-3항 "`FocusExited` 1프레임 유예 후 확인"으로는 조합 중 음절을 지키지 못할 수 있다. Godot `LineEdit`는 포커스를 잃을 때 IME를 끄고 조합 문자열을 버리는 쪽으로 구현되어 있다(아래 불확실 1). `[추가]` 버튼이 기본 `FocusMode=All`이면, 클릭 순간 `LineEdit` 포커스가 빠져 마지막 음절이 사라진 뒤에 `Pressed`가 온다.
  2. `GetForegroundWindow() != NativeHandle()`은 `LineEdit` 우클릭 메뉴처럼 같은 프로세스의 별도 팝업 창이 포그라운드를 잡아도 Exit시킨다.
  3. 지금까지 이 창은 키보드 포커스를 받은 적이 없다. 그래서 `Main`의 `_Input`/`_UnhandledInput` 키 처리(Esc, 개발 단축키 등)가 메모 타이핑 중에 처음 실행될 수 있다.
- **제안**:
  - `[추가]`·체크박스·`[×]`는 `FocusMode=None`으로 둔다. 텍스트를 읽기 전에 조합 확정을 강제한다: Godot 4.4+의 `LineEdit.ApplyIme()`가 있으면 그것, 없으면 `ImmGetContext`→`ImmNotifyIME(NI_COMPOSITIONSTR, CPS_COMPLETE)`→`ImmReleaseContext`.
  - Enter/Exit 판정은 `FocusEntered/Exited`보다 Godot 4.4+의 `LineEdit` 편집 상태 신호(`EditingToggled`)가 더 맞다(API 유무는 불확실 1).
  - 포그라운드 검사는 `IsWindowInCurrentProcess(fg)`로 바꾸고, `LineEdit.ContextMenuEnabled = false`로 둔다.
  - 입력 모드 중에는 `Main`의 키 단축키를 `_isTextInputFocused`로 막는다.

### 10. [중간] 퀘스트 `Active` 무제한이면 겹치는 목표가 한 번에 끝나 보상이 배수로 나가고, 납품 퀘스트는 순이익이 됨
- **위치**: 6.1절 "동시 진행 개수 무제한"(`docs/COMPANION_V2_TECH.md:273`), 6.3절 표·보상(`:291-300`)
- **근거**: 진행 판정이 같은 사건(키 카운트·집중 완료·기상 활성)에 묶여 있다(`:291-295`). 기상 조율 1회는 `WitnessWeather`를 모두 만족시킨다.
- **문제**: 같은 종류의 `Keystrokes` 3건을 받고 600타를 치면 3건이 동시에 끝난다. 포모도로 1회도 포모도로 자체 보상에 `FocusSession` N건 보상을 더한다. `DeliverResource` "톱니 20개 건네주기"의 보상 톱니가 10~30이면 순이익(+10)이 날 수 있다. 상한이 없으니 세이브의 `ActiveQuests`도 접속 시간에 비례해 늘어난다(기한은 잠금·차고 중 멈춤).
- **제안**: 종류(`QuestKind`)별 동시 진행은 1건, 전체 `Active`는 5건 같은 상한을 둔다(스크롤 UI는 그대로 써도 된다). 납품 퀘스트는 납품한 자원과 같은 자원으로 보상하지 않거나 "보상 가치 < 납품 가치"를 데이터 테스트로 잠근다. 모든 퀘스트 유형에 유한한 `MaxDuration`을 강제한다(`ListenStory`·`DeliverResource` 포함).

### 11. [중간] 해금 전 포모도로 금화 보상이 0구간 페이싱 계약과 충돌하는데 표시가 없음
- **위치**: 1.1절 1항 "직접 영향을 주지 않는다"(`docs/COMPANION_V2_TECH.md:13`), 1.2절 표 "포모도로 … 완료 보상 허용(해금 전)"(`:25`), 12장 3항 "0구간 기준선 불변"
- **근거**: `docs/COMPANION_CONTENT_TECH.md` 1장 1항 "경제·스토리 무침해", 1.2절 표 자체의 "35톱니 병목 보호" 근거(`:29-30`). 0구간 1레벨 분당 수입은 약 1.82G다(#3 계산). 금화로 공방 레벨을 올리면 톱니 생산이 빨라진다(`EconomyRules.cs:148`, `TrainSimulation.cs:150-151`).
- **문제**: 시뮬레이터가 포모도로 0회 기준이라 기준 출력은 바뀌지 않는다. 하지만 집중 25분마다 15분치 금화(+60%)를 받는 실제 사용자는 공방 업그레이드가 빨라져 35톱니 병목과 「기쁨」 1.6h 목표를 앞당긴다. 1.1절의 "직접 영향 없음"은 "기준선 출력 불변"이라는 뜻이고, 실제 페이싱에 영향이 없다는 뜻이 아니다.
- **제안**: 금화·연료 보상은 `CompanionGate.IsUnlocked` 뒤에만 주고, 해금 전에는 대사·통계만 남긴다(퀘스트·조율기와 같은 경계). 해금 전에도 주려면, 시뮬레이터에 "25분 집중을 시간당 1~2회" 시나리오를 넣어 기쁨 도달 시간 변화를 결정 카드로 올린다.

### 12. [중간] 조율기 정지가 일반 연료 부족 정지 이벤트(`FuelStalled`·`StallCount`·`onFuelStall` 스토리)를 그대로 탐
- **위치**: 2.3절 3항 "`StalledOutOfFuel`, `CurrentStallReason = WeatherTuner`"(`docs/COMPANION_V2_TECH.md:114`), 토스트만 구분(`:117`)
- **근거**: `TrainSimulation.cs:247-251`·`:270-274`(정지 시 `StallCount++`, `FuelStalled` 발행), `GameSession.cs:415-419` → `src/DesktopRail.Core/Story/StoryEngine.cs:360-370`(`onFuelStall` 이벤트 후보), `game/data/story_ch0.json:174-183`(`ch0_first_stall_tutorial`, `minStallCount: 1`), `game/AudioController.cs:208`(`fuel_stall` 효과음), GDD 4.4.5 "첫 정지 튜토리얼"
- **문제**: 「기쁨」 해금 직후, 구간 전환 전(0구간)에 조율기를 처음 쓰면 과학자의 "연료가 바닥났다, 연료실을 올려라" 튜토리얼이 뜰 수 있다. 이 앱은 초반에 연료가 부족하지 않으므로(GDD 4.4.5) 대부분 사용자의 "첫 정지"가 조율기 정지가 된다. 앞으로 다른 장에 넣을 `onFuelStall` 이벤트와 `StallCount` 통계에도 조율기 정지가 섞인다.
- **제안**: `FuelStalled`에 사유를 넘기거나(`Action<int, StallReason>`), 조율기 정지는 `StallCount`·`FuelStalled`에서 빼고 별도 `WeatherTunerStalled` 이벤트를 낸다. 스토리 `onFuelStall` 트리거는 `OutOfFuel`만 받는다. 효과음도 조율기용("냉각 증기")으로 나눈다.

### 13. [중간] 조율로 연 날씨(30분)가 저장되지 않고, `ForceWeather` 시그니처·전환 보간이 설계 서술과 다름
- **위치**: 2.3절 "`WeatherDirector.ForceWeather(kind, 1800.0, isTunedByPlayer: true)` … (4초 보간)"(`docs/COMPANION_V2_TECH.md:116`), "예열 중 차고/종료 예외 … 연료 환불 없음"(`:118`), 3.3절 `isWeatherTunedByPlayer`(`:178`)
- **근거**: `src/DesktopRail.Core/Companion/WeatherDirector.cs:38-49`(`isTunedByPlayer` 인자 없음. 활성 기상에서 강제 전환하면 `Intensity`를 0으로 돌리지 않아 4초 보간 없이 바로 바뀜), `WeatherDirector.cs:25-26`(상태가 스냅샷에 없음), `TrainSimulation`은 Core 시뮬레이션이라 `WeatherDirector`(게임 쪽 소유)를 모름
- **문제**:
  1. 사용자는 톱니 10 + 탱크 80%를 냈는데, 30분 안에 앱을 다시 켜면 날씨가 사라진다.
  2. 예열 90초 안에 차고에 들어가거나 종료하면 비용만 내고 날씨는 없다.
  3. 기존 가랑비가 켜진 상태에서 서리눈을 조율하면 보간 없이 컷 전환된다.
  4. `TrainSimulation` 이벤트가 `WeatherDirector`까지 가는 경로(GameSession 재발행 → Main)가 정의되지 않았다.
- **제안**: `CompanionStateSnapshot`에 `TunedWeatherKind`·`TunedWeatherRemainingSec`를 저장하고 복원한다. 예열 중 차고·종료 때는 날씨를 바로 발동시키는 쪽(비용과 결과 일치)을 권한다. `ForceWeather`에 `isTunedByPlayer`와 `IsTunedByPlayer` 속성을 추가하고, 기상끼리 전환할 때는 짧게 Clear를 거쳐 보간한다. 이벤트 경로는 `GameSession.WeatherTunerTriggered`로 명시한다.

### 14. [중간] 최소 정지 3분이 오프라인 수령·개발 점프 경로에서 우회되고, 고칠 기존 테스트가 다른 파일에 있음
- **위치**: 2.2절 오프라인 정산(`docs/COMPANION_V2_TECH.md:82-83`), 기존 테스트 영향(`:84`)
- **근거**: `src/DesktopRail.Core/TrainSimulation.Offline.cs:63-69`(`ClaimOfflineRewards`가 연료만 보고 바로 `Running`), `Offline.cs:11-12`(`elapsed ≤ 0`이면 앞에서 반환), `TrainSimulation.cs:630-644`(`EnsureRunningForDev`가 바로 전환), `GameSession.cs:100-111`(앱 시작 때 5분 미만 자동 수령), `tests/DesktopRail.Core.Tests/AudioTests.cs:150-156`(정지 → 탱크 가득 → **1초 뒤 Running** 단언), `tests/DesktopRail.Core.Tests/DebugShortcutTests.cs:42`·`:100`, `tests/DesktopRail.Core.Tests/TrainSimulationPhase3Tests.cs:196-202`(오프라인 수령으로 재출발)
- **문제**:
  1. `ClaimOfflineRewards`의 재출발 분기에 최소 정지 검사가 없다. 정지 30초 뒤 잠깐 차고에 들어갔다 나와 수령하면 바로 출발한다.
  2. "`ClaimOfflineRewards` 및 `ApplyOffline`에서 `+= applied`"라고 적어서, 두 곳에서 모두 더하면 같은 시간을 두 번 더한다(수령 쪽에는 `applied` 인자가 없다).
  3. 재출발하는 모든 경로(`StepSingle`·수령·개발 점프)에서 `StallElapsedSeconds`·`CurrentStallReason`·`OverloadRemainingSeconds`를 초기화한다는 규칙이 없다.
  4. 설계서는 `TrainSimulationTests`만 짐작하지만, 실제로 깨지는 것은 `AudioTests`의 `TrainDeparted` 미발행 테스트다(1초 뒤 Running 단언). `TrainSimulationTests.OutOfFuel_StallsAndRestartsAtTenMinutesReserve`(`TrainSimulationTests.cs:67-88`)는 12분이라 영향이 없다.
- **제안**: 오프라인 가산은 `ApplyOffline` 한 곳에서만 하고(`elapsed ≤ 0` 조기 반환 **뒤**가 아니라 적용량 계산 뒤), `ClaimOfflineRewards` 재출발에도 `StallElapsedSeconds ≥ MinStallSeconds`를 요구한다. 재출발은 `RestartFromStall()` 하나로 모아 상태 초기화를 한 곳에서 한다. 영향 테스트 목록에 `AudioTests.cs:150-156`, `DebugShortcutTests.cs:42·100`, `TrainSimulationPhase3Tests.cs:196-202`를 적는다.

### 15. [중간] 밤 전용 변종 3종은 기본 시간 모드(고정 황혼)에서 영원히 수집할 수 없음
- **위치**: 3.2절 표(`docs/COMPANION_V2_TECH.md:160-166`), 3.4절 단서(`:182`), 7.2절 `postcards_all`(`:334`)
- **근거**: `src/DesktopRail.Core/Companion/AtmosphereDirector.cs:46-60`(`FixedTwilight`면 `Phase = Twilight` 고정), `src/DesktopRail.Core/Companion/CompanionModels.cs:22`(기본값 `fixed_twilight`)
- **문제**: `clocktower_fireworks_ether`·`express_pass_midnight`·`ether_aurora`가 `Night` 전용이라, 실시간 하늘 모드를 켜고 실제 22:00~05:59에 플레이해야만 나온다. 기본값 사용자에게는 단서 문구(예: "별밤…")만 보이고 조건을 맞출 방법이 없다. `postcards_all`은 밤에 쓰지 않는 사용자에게 사실상 닫혀 있다.
- **제안**: 고정 황혼 모드에서도 `Night` 조건을 만족할 수 있게 한다(예: `MeteorShower`·`Fireflies` 조율 중에는 실효 시간대를 `Night`로 본다). 또는 단서에 "실시간 하늘 모드에서 밤에" 조건을 밝힌다. 이 결정은 오너 결정 카드감이다.

### 16. [중간] 선택지 대화: 일반 바 높이에서 선택지 줄이 넘치고, 본문 클릭으로 선택지를 건너뛰며, 선택지 항목이 일반 대화 풀에 섞임
- **위치**: 5.4절(`docs/COMPANION_V2_TECH.md:252-265`)
- **근거**: `game/ui/DialogueBubblePanel.cs:168-170`·`:222-226`(패널 최대 높이 = 창 높이 − 24dp, 초상화 68~104dp), `DialogueBubblePanel.cs:255-263`(패널 아무 데나 왼쪽 클릭하면 `AdvanceRequested` → 마지막 줄에서 닫힘), `game/Main.Layout.cs:47-48`(720p 125%의 일반 바 높이 = max(129.6, (108+16)×1.25 = 155)px), `src/DesktopRail.Core/Story/GirlChatCatalog.cs:176-226`(`GetMatchingEntries`에 새 필드 필터 없음)
- **문제**:
  1. 720p 125%에서 패널 최대 높이는 약 125px다. 머리말·본문 2~3줄·힌트·선택지 줄(약 25px)을 합치면 넘쳐서 선택지가 잘린다.
  2. 선택지가 떠 있을 때 본문을 클릭하면 마지막 줄 규칙으로 대화가 닫힌다.
  3. `Choices`/`RequiresTodoTask` 항목을 기존 `[대화]` `PickNext` 풀에서 빼는 규칙이 없다. 그래서 일반 대화에 `{task}`가 날것으로 나오거나 선택지 대화가 섞인다.
  4. `AllowBeforeJoy`는 5.4절 모델 확장 목록(`:256-257`)에 없는 새 필드다.
  5. 예약할 때 묶어 둔 메모(`boundTaskId`)가 열기 전에 지워지거나 완료되면 낡은 텍스트가 나온다.
  6. 1.5절은 컬러 이모지를 금지하는데 5.4절 버튼·배지 표기는 `💬`를 쓴다(`:262-263`).
- **제안**: 선택지가 있으면 힌트 줄을 선택지 버튼 줄로 바꾸고, 본문 클릭 진행을 막는다. 일반 바에서 높이가 모자라면 선택지는 오른쪽 세로 열로 둔다. `GetMatchingEntries`에 `includePrompts` 인자를 추가하고, 기본 풀에서 `Choices.Count > 0 || RequiresTodoTask`를 뺀다. 열 때 `boundTaskId`를 다시 확인해 없으면 다시 고른다. 표기는 도트 아이콘으로 통일한다. `--dev-capture`로 720p·1080p × 100%·125% 일반 바 캡처를 완료 조건에 넣는다.

### 17. [중간] UI 레이아웃: 오른쪽 도킹 패널 4~5종의 상호 배타 규칙이 일부만 있고, 확대·확장 뷰 높이 계산이 빠짐
- **위치**: 2.3절 4항(`docs/COMPANION_V2_TECH.md:119-121`), 2.4절 레이아웃(`:136-138`), 5.1절(`:216-218`), 6.4절(`:302-312`)
- **근거**: `game/ui/SoundPanel.cs:307-316`(일반 바는 세로 가운데, 확장 뷰는 y = 44dp, 높이 = 최소 크기), `SoundPanel.cs:146-149`(「기쁨」 해금 뒤 오르골 줄이 일반 바에서도 3번째 줄로 붙음. "기존 2줄"이 아님), `game/ui/DialogueBubblePanel.cs:243-248`(오른쪽 아래 도킹), `game/Main.Layout.cs:165-171`(확장 패널 폭 = min(창 − 여백, 920dp). 1280 폭에서는 오른쪽 여백 없음), `Main.Layout.cs:611`(툴팁 제외 목록은 `_tunerCard`뿐), `game/ui/EmotionTunerCard.cs:302-317`(오른쪽 아래, 최대 120dp)
- **문제**:
  - 일반 바에는 소리 패널(오른쪽 가운데), 말풍선(오른쪽 아래), 퀘스트 팝업(오른쪽 위), 메모 팝업(위치 미정), 배지 줄이 같은 오른쪽 띠를 나눠 쓴다. 배타 규칙은 퀘스트↔말풍선(일반 뷰), 퀘스트↔소리(확대 뷰) 둘뿐이다.
  - 확장 패널 뷰에서 퀘스트 팝업을 "오른쪽 위 310dp"에 두면 `ExpandedShell` 머리말(탭·머무르기·닫기)을 덮어 클릭을 막는다.
  - 확장 뷰 소리 패널은 기존 3채널 + 키 클릭 + 오르골 + 새 5채널이면 약 10줄 × 26dp에 머리말이 붙는다. 720p 45% 창(약 324px)에서 y = 44dp부터 그리면 아래가 잘린다. 스크롤 대책은 일반 바에만 적혀 있다.
  - `WeatherTunerCard`를 내부 단면 위에 겹쳐 놓으면 단면 드래그·줌과 툴팁 제외(`Main.Layout.cs:611`)에도 넣어야 하는데 빠져 있다.
  - 6.4절의 일반 바 높이 "194dp@1080p / 130dp@720p"는 px 값이다. 2.4절의 "114~194dp"와도 서로 다르다(125%에서 1080p는 약 155dp).
- **제안**: "오른쪽 도킹 슬롯 하나 = 열린 팝업 하나" 규칙을 한 곳(`Main.ControlUi`)에서 강제한다. 새로 열면 이전 것을 닫고 배지만 남긴다. 확장 패널 뷰에서는 팝업을 `_expandedContentRect` 안 오른쪽에 붙인다. 소리 패널은 확장 뷰에서도 `ScrollContainer` + 최대 높이 = 창 − 54dp를 쓴다. `WeatherTunerCard`는 따로 붙이지 말고 기존 `EmotionTunerCard` 안의 `[감정 조율 | 기상 조율]` 탭으로 합치는 것을 기본으로 한다(좁은 화면 예외 처리와 단면 가림이 같이 풀린다). 높이 수치는 px/dp를 구분해 하나로 맞춘다.

### 18. [중간] 누적 통계·마일스톤: 출처 중복, v2→v3 초기값, 증가 지점 미정, 완료 토글로 농사 가능
- **위치**: 7.1절(`docs/COMPANION_V2_TECH.md:316-326`), 7.2절(`:328-341`)
- **근거**: `TrainSimulation.cs:38`(`TotalStops`가 이미 평생 누적), `GameSession.cs:403-410`(일일 통계를 쌓는 지점), `GameSession.cs:260-264`·`:267-277`
- **문제**:
  - `LifetimeStats.TotalStops`는 시뮬레이션 `TotalStops`와 출처가 둘이다. v2 세이브는 0부터 시작해 둘이 어긋난다.
  - 증가 지점을 정하지 않아, 일일 롤오버 때 합산하는 구현과 실시간 증가 구현이 섞이면 이중으로 센다.
  - 메모 완료 체크를 껐다 켜면 `TotalTodosCompleted`·`todo_10`을 쌓을 수 있다.
  - 7.2절 "이정표 후보 (12종)"은 실제 목록 14개(집중 4 + 타자 3 + 메모 2 + 의뢰 2 + 기상 1 + 엽서 2) 및 UI `N/14`와 다르다.
  - v3로 처음 열 때 기존 진행도로 여러 마일스톤이 한꺼번에 찍혀 에피소드가 몰릴 수 있다.
- **제안**: 정차·거리는 `Simulation.TotalStops` 등 기존 값에서 파생한다. 나머지는 `GameSession`의 기존 단일 진입점(`RecordDailyKeystrokes`, `UpdateFocusTimer`, `OnStationArrived`)에서 실시간으로만 증가시킨다. 메모 항목에 `WasEverCompleted`를 두어 처음 완료할 때만 센다. 마이그레이션 때 처음 달성된 마일스톤은 에피소드 없이 스탬프만 찍는다(또는 1개씩 순차 알림). 개수는 14로 고친다.

### 19. [낮음] 2.1절 표의 최대 속도 배율과 "40% 미만" 안전 조건 서술이 부정확함
- **위치**: 2.1절 표(`docs/COMPANION_V2_TECH.md:55-63`), 안전 조건(`:65`)
- **근거**: `EconomyRules.cs:75-76`(칸당 사연 2 + 일반 1), `EconomyRules.cs:185-186`(승무원 배율 = 1 + (0.2×2 + 0.05×1) ÷ 1 = **1.45**. 표는 1.4), `TrainSimulation.cs:137`·`:170`
- **문제**: 기관실 최대 승무원 배율은 1.45다. 6구간 재출발 비율은 38.5%가 아니라 약 39.9%다(2.2 × 1.5 × 1.45 = 4.785 → 243.1 / 609.6). 또 "데드락 불가"의 실제 조건은 40%가 아니다. 재출발량 ≤ 탱크 용량, 즉 `RestartMinutes × 속도 ≤ TankHours × 60` ⇔ **속도 배율 < 12**다(하중은 양쪽에서 약분된다). 40%는 데드락과 무관한 여유치다.
- **제안**: 배율을 1.45로 고치고, 불변식을 `SpeedMultiplier < TankHours × 60 / RestartMinutes`로 적는다. `WeatherTunerAndStallTests`에서 이 식을 구간별 최대 스펙으로 검사한다.

### 20. [낮음] 1.1절 시뮬레이터 변동 수치 일부가 실측과 다름
- **위치**: 1.1절 2항(`docs/COMPANION_V2_TECH.md:16-17`)
- **근거**: 스크래치패드 실측(아래 부록). 원본 기준 출력은 `tools/economy_sim.expected.txt`와 같다(줄 끝 문자만 다름).
- **문제**: "미세 변동(≤ 0.1)"이라고 했지만, 방치·효율 "남은 금화(수입 시간분)"은 즐거움 `66.0 → 66.3`(+0.3)이다. "확인 지연 10분 … 예: `16.1h → 16.0h`"는 틀렸다. 10분 행의 호기심 16.1h는 그대로이고, 즐거움~사랑이 각 −0.1h다. 30분 행의 기쁨 `6.8h → 6.7h`가 빠졌다. 결론(보정표·핵심 목표 불변)은 맞다.
- **제안**: 수치를 실측대로 고치고 "남은 금화 ≤ 0.3"으로 적는다.

### 21. [낮음] 시뮬레이터에 최소 정지와 조율기·포모도로·퀘스트 사용 시나리오가 없음
- **위치**: 1.1절(`docs/COMPANION_V2_TECH.md:18`), 2.2절
- **근거**: `tools/economy_sim.py:553-557`(정지·재출발을 모델링함), `src/DesktopRail.Core/EconomyRules.cs:36-38` 주석("수치가 바뀌면 economy_sim.py … 함께")
- **문제**: 실측해 보니 최소 정지 3분을 넣어도 지금 전략들(기본·`--stress` 연료 미룸 포함)은 정지가 0번이라 출력이 같다. 그래서 `run_checks`는 통과하지만, 시뮬레이터가 정지 규칙과 동반자 보상을 전혀 보지 못한다. 조율기 1회 비용(탱크 80% = 96 × 하중 연료, 탱크가 다시 찰 때까지 남는 연료 판매 수입 손실, 정지 시간)이나, 효율 빌드(생산/소비 ≈ 1.2)에서 탱크 80%로 다시 차는 데 걸리는 약 480 ÷ 속도 분(0구간 약 8h)도 측정되지 않았다.
- **제안**: `MIN_STALL_MIN = 3`을 시뮬레이터에 같이 넣고(출력 불변 확인), `--companion` 같은 선택 시나리오로 조율기 하루 N회·포모도로 시간당 1회·퀘스트 평균 수락을 돌린다. 그 결과로 "조율기 재가동 주기"를 문서에 적는다. 오너가 체감할 핵심 수치다.

### 22. [낮음] 탱크 축소로 구 세이브 연료가 최대 75% 사라지는데 "손실 없이"라고 서술함
- **위치**: 2.1절(`docs/COMPANION_V2_TECH.md:66`)
- **근거**: `src/DesktopRail.Core/TrainSimulation.Snapshot.cs:138`(복원 시 조용히 클램프)
- **문제**: 8h 탱크에 480 × 하중이 차 있던 세이브는 120 × 하중으로 잘린다. "감액분은 별도 손실 없이"는 사실과 반대다.
- **제안**: v2→v3로 처음 열 때(버전으로 판별) 넘치는 연료를 `SurplusFuel`로 옮겨 다음 역에서 팔리게 한다(시뮬레이터 규칙과 같은 처리). 또는 "손실 허용"으로 서술을 고친다.

### 23. [낮음] 조율기 모듈 톱니 비용이 1차 설계의 "톱니 경쟁 회피" 원칙과 달라졌는데 표시하지 않았고, 초반 창고 상한보다 비싼 모듈이 있음
- **위치**: 2.3절 표·설계 이유(`docs/COMPANION_V2_TECH.md:90-100`)
- **근거**: `docs/COMPANION_CONTENT_TECH.md` 1장 1항(오르골을 "감정 조율 재화(톱니)와 경쟁하지 않도록 금화 전용"으로 정한 검토 #3), `TrainSimulation.cs:163`(창고 = 버프 없는 생산 × 180분. 1레벨 1선실이면 50.4)
- **문제**: 오너 합의(12장 1항)로 톱니를 쓰기로 한 것은 맞지만, 이전 계약과 어긋난다는 점을 적지 않았다. 해금 합계 420톱니 + 회당 10은 1구간 감정 조율(1,770)과 경쟁한다. 공방이 낮은 레벨이면 창고 상한(약 50~150)보다 비싼 80·100·120 모듈은 살 수 없다(넘친 톱니는 자동 판매된다).
- **제안**: 2.3절에 "1차 원칙 예외(오너 결정 2026-12-09)"를 적는다. 모듈 가격은 `GearStorageCapacity` 이하가 되도록 구간·창고에 연동하거나, 해금 비용 일부를 금화로 바꾼다.

### 24. [낮음] 희귀 풍경 쿨다운 단축 식을 매 프레임 적용하면 300초로 몰림
- **위치**: 3.3절(`docs/COMPANION_V2_TECH.md:177-179`)
- **근거**: `src/DesktopRail.Core/Companion/RareSightingDirector.cs:104-105`(`Update`가 매 프레임 호출됨)
- **문제**: `_cooldownSec = Math.Min(_cooldownSec, RollRange(rng, 300, 720))`를 조율 날씨가 켜져 있는 동안 매 프레임 돌리면, 매번 새로 굴린 값의 최솟값이 되어 몇 초 만에 약 300초로 수렴한다. "5~12분" 분포가 사라진다. `Update` 인자도 이미 14개라 3개를 더하면 읽기 어렵다.
- **제안**: 조율 날씨가 시작되는 순간(가장자리) 한 번만 굴린다. 인자는 `SightingContext` 레코드 하나로 묶는다. 테스트: 조율 시작 1회만 단축하고, 단축된 값은 300~720 범위에 균등하게 분포하는지.

### 25. [낮음] 한글 조사: 영문 약어 규칙이 실제 읽기와 반대
- **위치**: 5.3절 4항(`docs/COMPANION_V2_TECH.md:249`)
- **근거**: 메모는 짧은 약어가 많다(설계서 스스로 "약어가 대부분").
- **문제**: 대문자 약어는 글자 이름으로 읽는다. `PPT`(피피티), `API`(에이피아이), `SQL`(에스큐엘), `PR`(피알). 받침 규칙대로 하면 받침이 있는 글자는 L(엘)·M(엠)·N(엔)·R(알)뿐이고, 그중 ㄹ받침은 L·R이다. 설계서 규칙은 `p,t,s,…`를 받침으로 봐서 "PPT을", "PR으로"가 된다. 소문자 단어에서 `r`(예: docker → 도커)도 대개 받침이 없다.
- **제안**: 끝이 대문자 연속이면 글자 이름 표, 소문자면 지금 근사를 쓰되 `r`은 받침 없음으로 바꾼다. `KoreanParticleTests`에 `PPT를`, `PR로`, `SQL로`, `API를`, `docker를`, `HTML을`(엘 → ㄹ: `HTML로`)을 넣는다.

### 26. [낮음] 5채널 ASMR 서술이 현재 오디오 구조와 일부 다름
- **위치**: 2.4절(`docs/COMPANION_V2_TECH.md:123-138`)
- **근거**: `game/AudioController.cs:277`(주행음은 고정 경로가 아니라 바이옴 `theme.AsmrWavPath`를 쓰고, 실패 시 폴백), `AudioController.cs:124-139`(빗소리 레이어), `src/DesktopRail.Core/Snapshots.cs:108-116`(`AudioSettingsSnapshot`은 위치 기반 레코드), `game/ui/SoundPanel.cs:121-126`(채널 줄은 `AudioChannel` 3종 열거형 기반)
- **문제**: `rail` 채널 경로 표가 실제와 다르다. `rain = Max(기상 × 0.65, 수동)`이면 기상 빗소리를 끌 방법이 마스터 음소거뿐이다. 볼륨 0인 3개 루프 플레이어를 계속 재생할지 정하지 않았다. `AudioChannel`/`AudioMath`를 넓혀야 한다는 점(`AudioTests` 영향)이 빠졌다. 기존 "환경음" 마스터 슬라이더를 유지하는지도 명시하지 않았다.
- **제안**: 마스터(환경음 버스) + 하위 5채널 구조를 명시한다. 하위 볼륨이 0이면 해당 플레이어를 `Stop`한다. `rain`은 "수동 볼륨 × (기상 강도 또는 수동 켬)"처럼 끌 수 있는 식으로 바꾼다. 경로는 바이옴 테마 경로라고 쓴다.

### 27. [낮음] 문서 표기·심볼 불일치
- **위치**: 2.4절·3.1절·5.2절의 `file:///C:/Users/…` 절대 경로 링크(`docs/COMPANION_V2_TECH.md:137`·`:145`·`:223`), 8.2절 6항·10장 `SaveRepositoryTests`(`:378`·`:406`), 8.2절 "`SchemaVersion == 2` 하드코딩 단언", 4.1절 `RefillFuelClamped`
- **근거**: `tests/DesktopRail.Core.Tests/`에 `SaveRepositoryTests` 클래스가 없다(`PersistenceTests.cs:10`, `SaveSnapshotTests.cs:6`). 버전 단언은 상수를 참조한다(`CompanionUnit1Tests.cs:100`의 `SaveGameSnapshot.CurrentSchemaVersion`, `SaveSnapshotTests.cs:225`의 99). `RefillFuelClamped`는 아직 없다(신설이라 문제는 아님).
- **문제**: 다른 PC·저장소 사본에서는 링크가 깨진다. 없는 테스트 이름을 지시서가 그대로 넘겨받는다. "하드코딩 단언 갱신"은 할 일이 없다.
- **제안**: 상대 링크(`../game/ui/SoundPanel.cs`)로 바꾸고, 테스트 이름을 `SaveSnapshotTests`/`PersistenceTests`로 고친다. "v2 하드코딩 단언 없음, v1 고정 픽스처(`SaveSnapshotTests.cs:86`)는 그대로 유효"로 적는다.

### 28. [낮음] 퀘스트 시계·스냅샷 세부와 빠진 스모크 테스트
- **위치**: 6.2절(`docs/COMPANION_V2_TECH.md:276-286`), 6.3절 `WitnessWeather`(`:295`), 5.2절 4항 "스모크 영향 없음"(`:237`), 10장(`:395-414`)
- **근거**: `WeatherDirector.cs:78-79`(최소화·중간 뷰에서는 기상 타이머 정지), 8.1절 `QuestInstanceSnapshot` 필드 미정의
- **문제**: `Offered` "20분 후 자동 소멸"을 벽시계로 셀지 틱으로 셀지, 저장할지가 없다. 최소화 중에는 기상이 멈추는데 `WitnessWeather` 기한은 흐른다. 5.2절은 "스모크 영향 없음"으로 끝나서 새 Win32 경로를 자동으로 지키는 장치가 없다.
- **제안**: `QuestInstanceSnapshot { InstanceId, QuestId, Kind, State, Current, Target, RemainingSeconds, OfferRemainingSeconds }`를 명세한다. `WitnessWeather` 기한은 최소화 중에도 멈추게 한다. `--dev-start-view` 계열에 `todo-input` 스모크를 추가해 입력 모드 진입·이탈 뒤 NOACTIVATE 유지와 포그라운드 반환을 단언한다(#8 대안을 쓰면 간단하다).

---

## 부록: 시뮬레이터 실측 (스크래치패드 복사본, 원본 미수정)

- 원본 `python tools/economy_sim.py` 출력 = `tools/economy_sim.expected.txt`(줄 끝 문자 차이만 있음).
- `TANK_HOURS = 2` 판과 원본의 차이(기본·`--stress` 동일):
  - 방치·최저가 기쁨 `6.8h → 6.7h`, 평균·최저가 기쁨 남은 금화 `0.0 → 0.1`
  - 방치·효율 기쁨 남은 금화 `17.7 → 17.6`, 즐거움 `66.0 → 66.3`, 슬픔 `120.3 → 120.4`, 분노 `152.2 → 152.3`, 사랑 `232.8 → 232.9`, 두려움 도달 `204.2h → 204.1h`
  - 확인 지연 10분 행: 즐거움 `33.6 → 33.5`, 슬픔 `57.2 → 57.1`, 분노 `88.9 → 88.8`, 두려움 `113.5 → 113.4`, 사랑 `141.7 → 141.6` (호기심 16.1h는 그대로)
  - 확인 지연 30분 행: 기쁨 `6.8h → 6.7h`
- `TANK_HOURS = 2` + 최소 정지 3분 판: `TANK_HOURS = 2` 판과 **출력 완전 동일**(기본·`--stress` 모두). 모든 전략에서 연료 부족 정지가 0번이다.

---

## 설계서 주요 결정별 한 줄 평

| 결정 | 평 |
|---|---|
| `TankHours 8 → 2` | **동의(조건부)** — 기준 출력 변화는 미미함(실측). 다만 조율기 재가동 주기(효율 빌드 0구간 약 8h)와 구 세이브 연료 처리를 같이 정해야 한다(#21·#22). |
| 모든 연료 정지에 최소 3분(`MinStallSeconds`) | **동의** — 단 수령·개발 점프 경로까지 한 함수로 모아야 한다(#14). |
| 조율기 80% 즉시 + 90초 과부하 연소로 "자연 정차" 유도 | **반대(대안 제시)** — 연료 공식으로 정지를 유도하면 역 도착·머무르기·80% 경계에서 깨진다. 일정 시간 뒤 명시적 `WeatherTuner` 정지 상태로 바꾸는 편이 단순하다(#4). |
| 조율기 모듈을 톱니로 해금·정비 | **동의(조건부)** — 오너 결정이므로 유지하되, 1차 "톱니 경쟁 회피" 원칙의 예외임을 적고 창고 상한과 연동한다(#23). |
| 조율 정지에 별도 토스트만 다르게 | **반대** — 이벤트·스토리·통계까지 사유를 나눠야 한다(#12). |
| 5채널 ASMR 상시 믹서 | **동의** — 마스터/하위 구조와 확장 뷰 높이만 보완한다(#17·#26). |
| 신규 `pixelfx` 4종 + 팔레트 변종 4종 | **동의** — 기존 파이프라인 재사용이 싸다. 다만 기상 3종 그림은 조율기와 같은 단위로 묶는다(#5). |
| 복합 조건 85% 우선 + 조율 중 쿨다운 단축 | **동의(조건부)** — 고정 황혼 모드의 밤 조건과 쿨다운 1회 굴림을 고친다(#15·#24). |
| 포모도로 완료 보상(금화 15분치 + 탱크 25%) | **동의(해금 후 한정)** — 해금 전 지급과 `WorkMinutes`·하한·벽시계 판정에는 반대한다(#3·#11). |
| 간이 메모 + 입력 중 임시 포커스 | **기능 동의, 방식 반대** — NOACTIVATE를 해제하지 말고 스타일을 유지한 채 포그라운드만 바꾼다. 고정 캔버스 투과는 그대로 둔다(#2·#8·#9). |
| `{task}` 한글 조사 자동 처리 | **동의** — 영문 약어 규칙만 고친다(#25). |
| 선택지 대화 + 조용한 배지 | **동의** — 일반 바 높이·클릭 진행·후보 풀 분리를 보완한다(#16). |
| 퀘스트 동시 진행 무제한 | **반대** — 같은 목표가 겹쳐 보상이 배수가 된다. 종류별 1건 또는 전체 상한을 둔다(#10). |
| 퀘스트 기한을 틱 차감 + 잠금·차고 정지 | **동의** — 시계 역행에 강하다. 포모도로 보상에도 같은 원칙을 쓴다(#3). |
| `LifetimeStats` 별도 누적 | **동의(조건부)** — 정차·거리는 시뮬레이션 값에서 파생하고 증가 지점을 하나로 한다(#18). |
| 마일스톤 에피소드를 `Story.Journal` + `NarrativeKind.Milestone`으로 저장 | **반대** — v2 읽기 전용 보호를 깬다. 별도 저장소로 둔다(#1). |
| 스키마 v3 한 번 올리고 4단위에 걸쳐 필드 추가 | **반대** — v3 필드 전체를 단위 ①에서 먼저 정의한다(#6). |
| 구현 순서 ①→②→③→④ | **반대(순서 조정)** — ①→③(기존 3종 모듈)→②→④ 또는 의존 기능을 단위 경계에 맞춰 옮긴다(#5). |
| 대사·스크립트 Gemini 작성 + Claude 교차 검토(`AGENTS.md`·`HANDOFF.md` 변경) | **동의** — 데이터 무결성 테스트로 잠그는 절차와 잘 맞는다. |
| Claude 워커 기본 모델을 Opus 5.5 high로(`AGENTS.md` 변경) | **동의** — 오너 결정 원문과 60% 하향 규칙이 함께 적혀 있어 되돌리기 쉽다. |

## 불확실(확인하지 못한 항목)

1. **Godot 4.7 `LineEdit`의 IME 처리**: 포커스를 잃을 때 조합 문자열을 버리는지 확정하는지, `ApplyIme()`·`HasImeText()`·`EditingToggled` 같은 API가 이 버전에 있는지는 엔진 소스·문서로 확인하지 못했다(기억에 근거한 추정). 한글 IME로 "마지막 음절 + Enter / + [추가] 클릭 / + 바깥 클릭" 실기 확인이 필요하다.
2. **`SetForegroundWindow` 성공 조건**: 클릭 직후 호출은 "마지막 입력을 받은 프로세스" 조건을 만족할 가능성이 높다. 하지만 `CallDeferred`로 늦게 부르는 경로와 포그라운드 잠금 시간 설정에서 실패하는지는 실기로만 확인할 수 있다.
3. **`embed_subwindows=false`에서 Godot 팝업(우클릭 메뉴·툴팁)이 포그라운드를 가져가는지**: 설정값만 확인했고 동작은 확인하지 못했다.
4. **`Main.Input.cs`의 `_Input` 키 처리 목록**과 **전역 키보드 훅의 스레드 모델**: 파일을 읽지 않아 입력 중 단축키 오발동 범위와 퀘스트 키 진행의 스레드 안전성을 확정하지 못했다.
5. **`FixedCanvasPolicy.ShouldPassClickThrough` 내부 식**: 인자(마우스 Y, 드러난 높이)로 "드러난 영역 밖이면 투과"라고 추정했다. #2는 이 추정에 기댄다.
6. **`InteriorView.ViewportRect`의 실제 크기**(720p·125%): 읽지 않아 `580dp` 기준이 적절한지와 왼쪽 아래 공간에 다른 UI가 있는지 확인하지 못했다.
7. **`TankHours = 2`가 다른 Core 테스트에 주는 영향**: `StalledOutOfFuel`·`TankCapacity` 검색 결과만 봤다. 시간 경과가 긴 세션 테스트(강화된 기관실로 수 시간 진행 등)가 4배 빨리 정지해 깨지는지는 실행해 보지 않았다. 단위 ③ 착수 전에 상수만 바꾼 상태로 전체 테스트를 한 번 돌려 볼 것을 권한다.
8. **1구간 이후 장(`story_ch1+`)에 `onFuelStall` 이벤트가 있는지**: `story_ch0.json`만 확인했다(#12의 영향 범위).
9. **「기쁨」 해금 직후 구간 전환 시점**: `CompanionGate.IsUnlocked`가 참이면서 `Section == 0`인 구간이 얼마나 긴지(#12에서 튜토리얼이 오발동하는 창)를 `StoryEngine`·`EmotionTunerPanel`로 확인하지 못했다.
10. **Windows "비활성 창 스크롤" 설정이 꺼진 PC에서 NOACTIVATE 창의 `ScrollContainer` 휠 동작**: 확인하지 못했다(일반 바 스크롤 대책에 영향).
11. **`ExpandedShell`·`HudOverlays` 머리말 여유 공간**: 장면 파일을 읽지 않아 퀘스트·메모 배지를 추가할 자리가 720p에서 충분한지 확인하지 못했다.

## 검토 묶음 목록 밖에서 읽은 파일

> 지시 상한은 "최대 5개"였지만, 기존 테스트 충돌을 확인하느라 **상한을 넘겼다**(일부 줄만 읽은 파일 포함 9개). 아래에 모두 적는다.

통째로 또는 일부 줄을 읽은 파일:
1. `src/DesktopRail.Core/TrainSimulation.Offline.cs` (전체, 74줄)
2. `src/DesktopRail.Core/TrainSimulation.Snapshot.cs` (전체, 141줄)
3. `src/DesktopRail.Core/Companion/FocusTimer.cs` (전체, 130줄)
4. `tools/economy_sim.py` (검색 + 516~570줄. 스크래치패드 복사본으로 실행)
5. `src/DesktopRail.Core/Persistence/SaveRepository.cs` (36~95줄, 140~160줄)
6. `tests/DesktopRail.Core.Tests/TrainSimulationTests.cs` (60~95줄)
7. `tests/DesktopRail.Core.Tests/AudioTests.cs` (140~160줄)
8. `tests/DesktopRail.Core.Tests/TrainSimulationPhase3Tests.cs` (185~205줄)
9. `tests/DesktopRail.Core.Tests/SaveSnapshotTests.cs` (220~232줄)

검색(grep)으로 해당 줄만 확인한 파일:
- `src/DesktopRail.Core/Companion/AtmosphereDirector.cs`, `CompanionModels.cs`, `MusicBoxCatalog.cs`, `PostcardCatalog.cs`, `FocusTimer.cs`
- `src/DesktopRail.Core/Story/StoryEngine.cs`(360~372줄), `src/DesktopRail.Core/Story/StoryModels.cs`(4~16줄)
- `game/data/story_ch0.json`(첫 정지 튜토리얼 정의), `game/project.godot`(34줄)
- `tests/DesktopRail.Core.Tests/*.cs`(`StalledOutOfFuel`·`SchemaVersion`·`TankCapacity` 검색), `CompanionUnit1Tests.cs:100`, `DebugShortcutTests.cs`(42·100줄 단언 위치)
- 심볼 존재 확인용 전체 검색: `TryPeekBubble`, `OnFocusTimerCompleted`, `HudOverlays` 배지 3종, `DailyReportPanel`, `IsTunerCardVisible`, `ViewportRect`, `WindowSmokeScenario`, `medium-start`·`save-roundtrip`, `RefillFuelClamped`(없음), `IsCasualOpen`
