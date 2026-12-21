# 장기 방치 동반자 콘텐츠 v2 기술 설계서 (`COMPANION_V2_TECH`)

- 작성일: 2026-12-09 (v0.2 확정 — Claude Opus 5.5 high 교차 검토 16회차 28건 반영 + 오너 결정 `D-V2-1`~`D-V2-3` 확정)
- 선행 문서: [COMPANION_CONTENT_TECH.md](COMPANION_CONTENT_TECH.md) (1차 5종 + `pixelfx` 리디자인 + 순수 레이아웃 개편)
- 근거: `/grill-me` 오너 합의, [claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) (16회차 28건), 오너 결정 `D-V2-1`~`D-V2-3` (2026-12-09)
- 대상 범위: **기상 조율기 & 5채널 ASMR 믹서 · 게임 내 하루 90분 주기 · 신규 `pixelfx` 4종 & 복합 조건부 변종 · 포모도로 5분 단위 점진 보상 · 간이 메모(To-Do) & 선택지 대화 · 단편 승객 퀘스트 · 누적 통계 & 승차권 스탬프/마일스톤**

---

## 1. 설계 전제 · 불변 계약 · 해금 게이트 · 프로세스

### 1.1 경제 영향 실측과 시뮬레이터 기준선
1. **포모도로 완료 보상 (`D-V2-2`) · 퀘스트 보상**: [tools/economy_sim.py](../tools/economy_sim.py) 기본 실행은 포모도로 0회 · 퀘스트 0회 · 기상 조율기 0회 기준선이므로 기본 표 출력 수치에는 직접 영향을 주지 않는다. 다만 `D-V2-2` 결정에 따라 포모도로 보상은 0구간(해금 전)부터 지급하므로, 실제 플레이어가 0구간부터 25분 집중을 자주 완료하면 공방/기관실 업그레이드와 「기쁨」 해금이 기본 기준(~1.6시간)보다 앞당겨진다(오너가 의도한 보너스로 수용).
2. **연료 탱크 용량 축소(`EconomyRules.TankHours`: `8.0 → 2.0`) 실측 결과**:
   - `tools/economy_sim.py` 스크래치 복사본으로 `TANK_HOURS = 2` 및 "`TANK_HOURS = 2` + 최소 정지 3분(`MIN_STALL_MIN = 3`)"을 실측 비교한 결과, **7구간 보정표(핵심 사연 수·구간 정차 수·역당 방문·감정 조율 장치 톱니)와 평균·최저가 핵심 목표(기쁨 `1.6h`, 호기심 `10.0h`, 즐거움 `19.9h`)는 원본과 동일**하다.
   - 잉여 연료가 더 일찍 넘쳐 역에서 자동 판매되므로 다음 미세 변동(남은 금화 ≤ 0.3)이 발생한다(기본·`--stress` 동일):
     - 방치·최저가 기쁨 도달 `6.8h → 6.7h`, 평균·최저가 기쁨 남은 금화 `0.0 → 0.1`
     - 방치·효율: 기쁨 남은 금화 `17.7 → 17.6`, 즐거움 `66.0 → 66.3`(+0.3), 슬픔 `120.3 → 120.4`, 분노 `152.2 → 152.3`, 사랑 `232.8 → 232.9`, 두려움 도달 `204.2h → 204.1h`
     - 확인 지연 10분 행: 즐거움 `33.6h → 33.5h`, 슬픔 `57.2h → 57.1h`, 분노 `88.9h → 88.8h`, 두려움 `113.5h → 113.4h`, 사랑 `141.7h → 141.6h` (`호기심 16.1h`는 불변)
     - 확인 지연 30분 행: 기쁨 `6.8h → 6.7h`
   - 기본·`--stress` 전략 모두 연료 부족 정지가 0회여서 `MIN_STALL_MIN = 3` 추가 후에도 출력은 `TANK_HOURS = 2`와 완전 동일하다.
   - **결정**: 단위 ② 구현 시 [EconomyRules.cs](../src/DesktopRail.Core/EconomyRules.cs) (`TankHours = 2.0`, `MinStallSeconds = 180.0`)와 [tools/economy_sim.py](../tools/economy_sim.py) (`TANK_HOURS = 2`, `MIN_STALL_MIN = 3`, 선택 시나리오 `--companion` — 조율기 하루 N회·포모도로 시간당 1회·퀘스트 수락 시 조율기 재가동 주기 및 효율 빌드 0구간 약 8h 실측 포함), [GDD.md](GDD.md)(4.4.5·4.4.11), [tools/economy_sim.expected.txt](../tools/economy_sim.expected.txt)(`.\tools\run_checks.ps1 -UpdateEconomyBaseline`)를 함께 갱신하는 이유: 코드·시뮬레이터·기준 출력 불일치를 막고 조율기 재가동 체감 주기를 수치로 확인하기 위해서다.

### 1.2 단일 해금 게이트(`CompanionGate.IsUnlocked`) 경계
`CompanionGate.IsUnlocked(Story)`(id = `"joy"`) 기준으로 개방 범위를 나눈다.

| 기능 축 | 해금 전 (`!IsUnlocked`) | 해금 후 (`IsUnlocked`) | 이유 |
|---|---|---|---|
| 포모도로 타이머 & 5분 점진 보상 (`D-V2-2`) | **허용** (0구간 무감정 대사) | **허용** (감정 해금 대사) | 오너 결정 `D-V2-2`: 처음부터 5분 단위 점진 보상 지급, 대사 톤만 0구간과 맞춤 |
| 5채널 설비 ASMR 믹서 | **허용** (연료 소비 0) | **허용** (연료 소비 0) | 작업용 백그라운드 유틸리티 가치 제공 |
| 간이 메모(To-Do) | **허용** | **허용** | 일상 생산성 메모 도구, 연동 대화는 `girlStates` 필터로 0구간 호환 |
| 누적 통계 & 1차 스탬프 | **카운트·표시 허용** | **전체 허용** | 처음 실행부터 타자·집중·정차 기록이 누락되지 않아야 함 |
| 게임 내 하루 90분 주기 (`D-V2-3`) | **고정 황혼** (`0구간 분위기 보존`) | **자동 개방** (우클릭 토글 가능) | 0구간 "황혼의 구름 고가선" 첫인상을 보존한 뒤 해금 후 90분 주야 순환 개방 |
| 기상 조율기(`WeatherTuner`) | **숨김 / 잠금 안내** | **개방** (1회 톱니 해금 + 연료 가동) | 0구간 조율 톱니(35) 및 첫 연료 정지 튜토리얼(`story_ch0.json`) 맥락 보호 |
| 단편 승객 퀘스트 팝업 | **비활성** | **개방** | 0구간 핵심 사연(클라라·테오·마르타) 리듬과 구분 |
| 선택지 배지·수수께끼 변종·단서 | 기본 대화만 | **전체 개방** | `WeatherDirector`·`RareSightingDirector`가 `IsUnlocked` 이후에만 작동 |

### 1.3 비침습(`WS_EX_NOACTIVATE`) & 임시 포그라운드 전환 규약
- **스타일·투과 불변**: 오버레이 창은 어떤 상태에서도 `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED`를 해제하지 않으며, 고정 캔버스(`fixed-canvas`)의 위쪽 투명 여백 클릭 투과(`FixedCanvasPolicy.ShouldPassClickThrough`)도 입력 중에 끄지 않는 이유: Win32 `WS_EX_NOACTIVATE`는 클릭 활성화만 막을 뿐 `SetForegroundWindow` 호출을 막지 않으며, 일반 바에서 투과를 끄면 위쪽 보이지 않는 영역이 바깥 클릭을 삼켜 포커스 복귀가 깨지기 때문이다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #2·#8).
- **포그라운드 전환**: `TodoPopupPanel`의 입력 `LineEdit`를 클릭한 동안에만 이전 포그라운드 창 핸들(`_prevForeground`)을 저장한 뒤 `SetForegroundWindow(hwnd)`를 호출하고, 입력 확정/취소/외부 클릭 시 `_prevForeground`로 즉시 되돌린다(상세 5.2절).

### 1.4 세이브 하위 호환(`SaveGameSnapshot.CurrentSchemaVersion = 3`)
1. **v2 기존 타입의 열거형 동결 계약**: [StoryModels.cs](../src/DesktopRail.Core/Story/StoryModels.cs)의 `NarrativeKind` 등 v2 실행 파일이 직접 역직렬화하는 기존 열거형에는 **새 멤버를 절대 추가하지 않는다**. 이유: v2 바이너리의 `SnapshotJson.Deserialize`([Snapshots.cs](../src/DesktopRail.Core/Snapshots.cs#L188-L198))는 전체 역직렬화를 먼저 수행한 뒤 `SchemaVersion`을 검사하므로, `JsonStringEnumConverter`가 모르는 문자열 enum 값을 만나면 `NotSupportedException`(`FutureSchema`) 대신 `InvalidDataException`(`Corrupt`)을 던져 [SaveRepository.cs](../src/DesktopRail.Core/Persistence/SaveRepository.cs#L51-L55)가 원본을 손상 격리하기 때문이다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #1).
   - 마일스톤 에피소드 및 첫 목격 관찰 스크립트 해금 기록은 `CompanionStateSnapshot` 전용 목록 또는 기존 `NarrativeKind.Ambient` + 출처 문자열 태그로 저장한다.
2. **v3 선버전 검사(`JsonDocument`)**: v3의 `SnapshotJson.Deserialize`는 전체 역직렬화 전에 `JsonDocument`로 최상위 `schemaVersion`만 먼저 읽어 `> CurrentSchemaVersion`이면 즉시 `NotSupportedException`을 던져 v4 이후 세이브도 확실히 읽기 전용 보호한다.
3. **v3 스냅샷 일괄 선행 정의**: 단위 ①에서 8.1절의 v3 필드 전체, `SanitizeCompanion`(`c with { ... }` 패턴), 리플렉션 왕복 테스트를 한 번에 정의하는 이유: 단위 ①~④ 빌드 사이 오갈 때 필드가 조용히 버려지거나 초기화되는 사고를 막기 위해서다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #6·#7).

### 1.5 Control UI · 파일 분할 · 대사 제작/교차 검토 규약
- **신규 UI**: 모두 `game/ui/*.tscn` + `ArtAssets.LoadUiTheme()`(`Galmuri11`) + 도트 아이콘 텍스처로 작성(컬러 이모지 금지)하며 `ExpandedShell` 최상위 5탭(`구역 상세 | 일지 | 승무원 | 자원 효율 | 도감`)을 유지한다.
- **800줄 분할 규약**: `Main.Layout.cs`, `Main.ControlUi.cs`, `Main.Input.cs` 등 기존 파일 비대화를 막기 위해 신규 기능은 `Main.Todo.cs`, `Main.Quest.cs`, `Main.WeatherTuner.cs`로 분리하고 순수 로직은 `src/DesktopRail.Core/Companion/`과 `src/DesktopRail.Core/Story/`에 둔다.
- **대사·스크립트 작성 및 검토 절차([AGENTS.md](../AGENTS.md))**: 선택지 일상 대화(`girl_chat.json`), 마일스톤 에피소드(`milestones.json`), 단편 승객 퀘스트(`passenger_quests.json`), 희귀 풍경 관찰 스크립트(`sighting_scripts.json`)는 **Gemini(Antigravity)**가 작성하고 확정 전 **Claude Opus High** 교차 검토(말의 앞뒤 흐름·모순·화자 말투·트리거 정합성)를 거친 뒤 `Category=Data` 테스트로 검증한다.

---

## 2. 기상 조율기 · 5채널 ASMR 믹서 · 게임 내 90분 하루 주기

### 2.1 연료 탱크 용량 축소(`TankHours: 8.0 → 2.0`) 및 안전 마진
주행 중 기상 조율기 가동 시 탱크 대부분을 소모해 자연스럽게 정차 이벤트와 날씨 전환이 맞물리도록 `EconomyRules.TankHours`를 **`2.0`**으로 축소한다.

최대 승무원 배율 **`1.45`**(`1 + (0.2×2 + 0.05×1) / 1`, [EconomyRules.cs](../src/DesktopRail.Core/EconomyRules.cs#L75-L76), [EconomyRules.cs#L185-L186](../src/DesktopRail.Core/EconomyRules.cs#L185-L186)) 및 각 구간 최대 기관실·선실·×1.5 풀버프 기준 `RestartMinutes = 10.0` 안전 마진 검증표는 아래와 같다:

| 구간 | 최대 기관실 / 최대 선실(구역당) | 최대 하중 배율 | 최대 속도 배율 (`×1.5×1.45`) | `TankCapacity` (2h) | 10분 재출발 요구량 | 탱크 대비 비율 |
|---|---|---|---|---|---|---|
| 0 (기쁨) | Lv.7 / 5선실 | `1.48` | `×2.83` (`1.30×1.5×1.45`) | `177.6` | `41.9` | `23.6%` |
| 1 (호기심) | Lv.10 / 10선실 | `2.08` | `×3.15` (`1.45×1.5×1.45`) | `249.6` | `65.6` | `26.3%` |
| 2 (즐거움) | Lv.13 / 15선실 | `2.68` | `×3.48` (`1.60×1.5×1.45`) | `321.6` | `93.3` | `29.0%` |
| 3 (슬픔) | Lv.16 / 20선실 | `3.28` | `×3.81` (`1.75×1.5×1.45`) | `393.6` | `124.8` | `31.7%` |
| 4 (분노) | Lv.19 / 25선실 | `3.88` | `×4.13` (`1.90×1.5×1.45`) | `465.6` | `160.3` | `34.4%` |
| 5 (두려움) | Lv.22 / 30선실 | `4.48` | `×4.46` (`2.05×1.5×1.45`) | `537.6` | `199.8` | `37.2%` |
| 6 (사랑) | Lv.25 / 35선실 | `5.08` | `×4.79` (`2.20×1.5×1.45`) | `609.6` | `243.1` | `39.9%` |

- **데드락 불가 불변식**: `RestartMinutes × SpeedMultiplier < TankHours × 60`, 즉 **`SpeedMultiplier < 12.0`** (`LoadMultiplier`는 양쪽에서 약분). 전 구간 최대 속도(`×4.79`)가 상한 `12.0`보다 크게 낮아 영구 정지 데드락은 불가능하다.
- **v2→v3 구 세이브 연료 이관**: `SchemaVersion <= 2` 스냅샷을 처음 읽을 때 구 `8h` 탱크 보유량 중 새 `2h` `TankCapacity`를 넘는 초과분(`FuelTank - TankCapacity`)은 버리지 않고 `SurplusFuel`에 더해 다음 역에서 자동 판매 처리한다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #22).

### 2.2 연료 정지(`StalledOutOfFuel`) 최소 정차 시간 3분 보장
- **상수 추가([EconomyRules.cs](../src/DesktopRail.Core/EconomyRules.cs))**: `public const double MinStallSeconds = 180.0;` (3분).
- **상태 추적**:
  - `public enum StallReason { None = 0, OutOfFuel = 1, WeatherTuner = 2 }`
  - `TrainSimulation`: `StallElapsedSeconds` (`double`), `CurrentStallReason` (`StallReason`).
- **재출발 판정 및 단일 진입점 (`RestartFromStall()`)**:
  - `StalledOutOfFuel` 매 1초 스텝: `StallElapsedSeconds += dtSeconds`.
  - 재출발 조건: `StallElapsedSeconds + 1e-9 >= EconomyRules.MinStallSeconds && FuelTank + producedFuel + 1e-9 >= restartNeed`.
  - **단일 재출발 메서드 `RestartFromStall(bool emitDeparted = false)`**: `StepSingle`, `ClaimOfflineRewards`, `EnsureRunningForDev` 모두 이 메서드를 통해 `Running`으로 복귀하며 `StallElapsedSeconds = 0.0`, `CurrentStallReason = StallReason.None`, `OverloadRemainingSeconds = 0.0`, `PendingTunedWeather = null`을 일괄 초기화한다.
- **오프라인 정산 ([TrainSimulation.Offline.cs](../src/DesktopRail.Core/TrainSimulation.Offline.cs))**:
  - 오프라인 경과 가산은 `ApplyOffline` 한 곳에서만(`applied > 0.0` 계산 후 `MotionState == TrainMotionState.StalledOutOfFuel`이면 `StallElapsedSeconds += applied`) 수행한다.
  - `ClaimOfflineRewards`의 재출발 분기([TrainSimulation.Offline.cs#L65](../src/DesktopRail.Core/TrainSimulation.Offline.cs#L65))에서도 `StallElapsedSeconds + 1e-9 >= EconomyRules.MinStallSeconds`를 함께 검사해 잠깐 차고 진입으로 3분 최소 정차가 우회되는 것을 막는다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #14).
- **기존 테스트 영향 명시**:
  - 1초 만에 재출발을 단언하는 [tests/DesktopRail.Core.Tests/AudioTests.cs](../tests/DesktopRail.Core.Tests/AudioTests.cs#L150-L158) (정지→탱크 가득→1초 뒤 Running) 및 `StalledOutOfFuel`에서 복구·정산하는 [tests/DesktopRail.Core.Tests/DebugShortcutTests.cs](../tests/DesktopRail.Core.Tests/DebugShortcutTests.cs#L42), [DebugShortcutTests.cs#L100](../tests/DesktopRail.Core.Tests/DebugShortcutTests.cs#L100), [tests/DesktopRail.Core.Tests/TrainSimulationPhase3Tests.cs](../tests/DesktopRail.Core.Tests/TrainSimulationPhase3Tests.cs#L196-L205)를 단위 ②에서 `MinStallSeconds` 계약에 맞춰 함께 확인·갱신한다.

### 2.3 기상 조율기(`WeatherTuner`) 동작 규칙 · 자원 소모 · 정지 분리
- **1차 원칙 예외 명시**: [COMPANION_CONTENT_TECH.md](COMPANION_CONTENT_TECH.md) 1절 1항에서는 오르골을 감정 조율 재화(톱니)와 경쟁시키지 않기 위해 금화 전용으로 두었으나, 기상 조율기는 오너 합의(2026-12-09)에 따라 *"초반에는 톱니가 신경 쓰이지만 중후반엔 연료가 주 소모원이 되는"* 구조로 **1회 해금·소량 정비 톱니 + 탱크 대량 연료 소모**를 채택한다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #23).
- **모듈 목록 (`WeatherTunerCatalog`) — 1레벨 공방 창고 상한(`50.4`톱니, [TrainSimulation.cs#L163](../src/DesktopRail.Core/TrainSimulation.cs#L163)) 이하 책정**:

| 구현 개방 단계 | WeatherKind | 표시 이름 | 1회 해금 톱니 | 1회 가동 정비 톱니 | 가동 연료 소비 | 지속 시간 |
|---|---|---|---|---|---|---|
| **단위 ②** (기존 3종) | `LightRain` | 가랑비 응축 코일 | `20` | `10` | 보유량 80% 즉시 + 60초 예열 소진 | `30분 (1800초)` |
| **단위 ②** (기존 3종) | `Fireflies` | 반딧불이 유인 등불 | `25` | `10` | 보유량 80% 즉시 + 60초 예열 소진 | `30분 (1800초)` |
| **단위 ②** (기존 3종) | `MeteorShower` | 별똥별 관측 프리즘 | `30` | `10` | 보유량 80% 즉시 + 60초 예열 소진 | `30분 (1800초)` |
| **단위 ④** (신규 그림 합류 후) | `FrostSnow` | 은빛 서리눈 결정판 | `40` | `10` | 보유량 80% 즉시 + 60초 예열 소진 | `30분 (1800초)` |
| **단위 ④** (신규 그림 합류 후) | `GoldenSteamMist` | 황금 증기 분사 밸브 | `45` | `10` | 보유량 80% 즉시 + 60초 예열 소진 | `30분 (1800초)` |
| **단위 ④** (신규 그림 합류 후) | `SunshowerSparkle` | 여우비 프리즘 거울 | `50` | `10` | 보유량 80% 즉시 + 60초 예열 소진 | `30분 (1800초)` |

- **가동 선행 조건**: `CompanionGate.IsUnlocked(Story)` && `!IsInGarage` && `MotionState == TrainMotionState.Running` && `OverloadRemainingSeconds <= 0` && 모듈 해금 완료 && `FuelTank + 1e-9 >= TankCapacity * 0.80` && `Gears + 1e-9 >= 10.0`.
- **2단계 연소 · 역 도착 · 정지 분리 규칙**:
  1. **즉시 소모**: `Gears -= 10.0`, `instantDrain = Math.Min(FuelTank * 0.80, TankCapacity * 0.80)` 차감(`FuelTank -= instantDrain` → 80% 보유 경계에서도 잔여 `16%`가 남아 첫 1초 즉시 정지를 막고 예열 감각을 제공).
  2. **60초 예열 과부하 (`OverloadRemainingSeconds = 60.0`)**:
     - 예열 잔여 초는 `Running` 중 매 1초 스텝에서 `1.0`초씩 차감하고, 그 초에 소비할 과부하 연료를 `(현재 FuelTank + producedFuel - 기본 주행 소비) / 남은 OverloadRemainingSeconds`로 계산해 60초 시점에 잔여 연료가 정확히 `0`에 도달하게 만든다.
     - `OverloadRemainingSeconds`가 `0`에 도달하면 즉시 `OverloadRemainingSeconds = 0`, `PendingTunedWeather = null`, **`TransitionToStalled(StallReason.WeatherTuner)`** + `WeatherTunerTriggered(kind)` 이벤트를 발행한다.
  3. **예열 중 역 도착(`DockedAtStation`) 처리**:
     - 60초 예열 도중 역에 도착하면 **역 정차를 기상 전환 정차 연출로 인정**해 즉시 잔여 예열을 종료(`OverloadRemainingSeconds = 0`, `PendingTunedWeather = null`)하고 `WeatherTunerTriggered(kind)`를 발동한다(남은 탱크는 그 상태로 유지). 이유: 역 도착이나 머무르기(`StayOnNextStation`) 중 날씨가 영영 안 열리거나, 재출발 직후 2차 정지가 나는 결함을 원천 차단하기 위해서다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #4).
  4. **일반 연료 부족 정지와의 분리**:
     - `StallReason.WeatherTuner`로 정지할 때는 **`StallCount`를 증가시키지 않고 `FuelStalled` 이벤트를 발행하지 않는다.** 대신 전용 **`WeatherTunerStalled(WeatherKind kind)`** 이벤트를 발행한다.
     - 이유: `FuelStalled`를 그대로 타면 0구간 「기쁨」 해금 직후 구간 전환 전 상태에서 `story_ch0.json`의 `ch0_first_stall_tutorial`("연료가 바닥났다, 연료실을 올려라")이 오발동하고 `fuel_stall` 경고음이 울리기 때문이다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #12). 조율기 정지는 전용 효과음(`weather_tuner_cool`)과 *"기상 조율기 냉각 정차 — [기상명]이 열립니다."* 토스트만 출력한다.
  5. **지속 저장 & 이벤트 경로 & 교차 보간**:
     - 이벤트 경로: `TrainSimulation.WeatherTunerTriggered` → `GameSession.WeatherTunerTriggered` → `Main` → `WeatherDirector.ForceWeather(kind, 1800.0, isTunedByPlayer: true)`.
     - **차고·앱 종료 시 상태 보존**: 30분 조율 기상 상태(`TunedWeatherKind`, `TunedWeatherRemainingSec`)를 `CompanionStateSnapshot`에 저장·복원한다. 또한 60초 예열 중에 차고에 들어가거나 앱을 종료할 때는 `ApplyOffline`/저장 정리 시 비용을 이미 지불한 플레이어가 날씨를 잃지 않도록 `PendingTunedWeather`를 즉시 발동 완료 상태(`TunedWeatherRemainingSec = 1800.0`)로 확정하고 `OverloadRemainingSeconds = 0`으로 정리한다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #13).
     - `WeatherDirector.ForceWeather(WeatherKind kind, double durationSeconds = 1800.0, bool isTunedByPlayer = false)`: 이미 다른 기상이 활성 상태였다면 `Intensity`를 부드럽게 교차 전환(짧은 페이드아웃 후 새 기상 `Intensity 0→1` 4초 보간)하고 `IsTunedByPlayer` 속성을 유지한다.
- **UI 통합 (`EmotionTunerCard.tscn` 확장 — 별도 카드 추가 폐기)**:
  - 공방 단면 위 `EmotionTunerCard` 상단에 **`[감정 조율 | 기상 조율]`** 전환 탭을 두어 한 카드 안에 통합한다(해금 전에는 탭 숨김 또는 잠금 툴팁).
  - 이유: 별도 좌하단 카드를 추가하면 720p·125% 좁은 뷰포트에서 단면을 과도하게 가리고 `Main.Layout.cs:611` 툴팁 제외·드래그 차단 지점을 늘리지만, 기존 `EmotionTunerCard` 탭 통합은 기존 `CardRect`·클릭 차단·스타일·툴팁 제외 계약을 그대로 재사용할 수 있기 때문이다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #17).

### 2.4 5채널 설비 ASMR 믹서 (`SoundPanel` + `AudioController`)
- **계층 구조**: 기존 마스터 `ASMR` 버스(`AudioChannel.Asmr`)를 유지하고, 그 아래에 5개 하위 환경음 채널을 둔다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #26).

| 채널 ID | 이름 | 음원 경로 | 기본 볼륨 | 재생 규칙 (`!IsAway && !IsInGarage`) |
|---|---|---|---|---|
| `rail` | 선로 주행음 | 현재 바이옴 `theme.AsmrWavPath` (폴백 `res://audio/asmr_rail_loop.wav`) | `1.0f` | 주행 페이드(`_asmrFade`) × `AsmrRailVolume` (0이면 `Stop()`) |
| `rain` | 가랑비 빗소리 | `res://audio/asmr_rain_loop.wav` | `0.0f` | `[기상 빗소리 연동]`(`AsmrRainWeatherLink=true`) 켜짐 시 `Max(weatherRainIntensity * 0.65f, AsmrRainVolume)`, 꺼짐 시 `AsmrRainVolume` (최종 0이면 `Stop()`) |
| `firebox` | 화구 불꽃 | `res://audio/asmr_firebox_loop.wav` | `0.0f` | 연속 루프 × `AsmrFireboxVolume` (0이면 `Stop()`) |
| `clocktower` | 시계탑 초침 | `res://audio/asmr_clocktower_loop.wav` | `0.0f` | 연속 루프 × `AsmrClocktowerVolume` (0이면 `Stop()`) |
| `night_wind` | 밤바람 소리 | `res://audio/asmr_night_wind_loop.wav` | `0.0f` | 연속 루프 × `AsmrNightWindVolume` (0이면 `Stop()`) |

- **오디오 코드 영향**: `AudioSettingsSnapshot`에 `AsmrRailVolume`, `AsmrRainVolume`, `AsmrFireboxVolume`, `AsmrClocktowerVolume`, `AsmrNightWindVolume`, `AsmrRainWeatherLink` 추가. `AudioLogic`에 하위 채널 Enum(`AsmrLayerChannel`) 및 `AudioMath` 헬퍼 추가(`AudioTests` 확장). `tools/gen_placeholder_audio.py`로 신규 3종 루프 WAV 생성 및 [AUDIO_SFX_CHECKLIST.md](AUDIO_SFX_CHECKLIST.md) `AUD-21~23` 등록.
- **`SoundPanel.tscn` 높이 초과 방지**: 일반 바(`compact=true`)에서 기존 채널 + 오르골 + 5채널 믹서 펼침 시 창 높이를 넘지 않도록, **일반 바·확장 뷰 모두에 최대 높이 `winSize.Y - 54dp` + `ScrollContainer`**를 적용하고 5채널은 `[설비 환경음 믹서 ▾]` 접이식(기본 접힘)으로 배치한다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #17).

### 2.5 게임 내 하루 90분 자체 시간 주기 (`D-V2-3`)
- **오너 결정 원문**: *"게임 속 시간을 실시간과 연동하지 말고, 게임 속 시간은 게임속대로 흐르게 변경. 게임 속 하루는 대충 1시간~2시간 정도로 설정하면 될 듯."*
- **(해석)**: 실시간 시계(`DateTime.Now`) 연동을 폐지하고, **게임 내 하루(24시간) = 실시간 90분 (`AtmosphereDirector.GameDayRealSeconds = 5400.0`)**으로 설정한다(1~2시간 범위의 정중앙, `24h / 90m = 16배속`).
  - **시간대별 실시간 길이**:
    - `Morning` (`06:00~11:59`, 6h): **22.5분**
    - `Day` (`12:00~17:59`, 6h): **22.5분**
    - `Twilight` (`18:00~21:59`, 4h): **15.0분**
    - `Night` (`22:00~05:59`, 8h): **30.0분**
    - 경계 `±30분(게임 시간)` 선형 보간 = 실시간 **3.75분**.
  - **상태 및 진행**:
    - `CompanionStateSnapshot.GameTimeHours` (`double`, 범위 `[0.0, 24.0)`, 기본값 **`18.5`** — 황혼 진입 시점).
    - `SkyTimeMode`: `"fixed_twilight"` | `"game_cycle"` (`SkyModeGameCycle`). `CompanionGate` 해금 시 기본 모드가 `game_cycle`로 작동하며(구 세이브 `"real_time"`은 `SanitizeCompanion`에서 `"game_cycle"`로 자동 변환), 우클릭 메뉴는 `"게임 내 시간 흐름 (하루 90분)"` 토글로 바꾼다.
    - 매 프레임 `SessionFrameGuard`가 산출한 실시간 델타(`AppliedRealtimeDelta`, 상한 5초)만큼 `(deltaSec / 5400.0) * 24.0`을 더하고 `mod 24.0`으로 감는다(`IsInGarage` 또는 `IsAway` 중에는 시간 흐름 정지).
    - `GirlChatContext.LocalHour`는 `DateTime.Now.Hour` 대신 `(int)Math.Floor(GameTimeHours)`를 전달한다(단, `DailyStatsTracker.DateKey`의 오늘/자정 통계 롤오버와 스탬프 날짜는 현실 달력 `utcNow.ToLocalTime()` 유지).
    - `--dev-time=HH:mm` 개발 옵션은 기존과 동일하게 `GameTimeHours`를 임시 덮어써 4구간 캡처를 즉시 검증할 수 있다.
  - **효과**: 기본 사용자도 90분 플레이 주기마다 반드시 `Night` 30분을 지나므로, 인위적 시간 치환 없이 밤 전용 변종·오로라 3종과 `postcards_all`을 100% 수집할 수 있다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #15).

---

## 3. 신규 `pixelfx` 4종 · 팔레트 변종 4종 · 복합 조건부 유인 · 도감 단서

### 3.1 신규 순수 이펙트 4종 (`tools/pixelfx/fx/rail/*.js`)
[tools/pixelfx/BRIEF.md](../tools/pixelfx/BRIEF.md) 계약(`patch-gg/pixelfx` **0.3.1**, 배경 채우기 금지, 1도트=2px, 저휘도·빛 버퍼 k=0.2~0.5, `Math.random` 금지)을 따른다. 모두 **단위 ④**에서 제작한다.

1. **은빛 서리눈 (`WeatherKind.FrostSnow`, `frost_snow_tile.js`)**: `256×160` 타일 루프. 사선 낙하 눈송이 + 드문 육각 반짝임, `FxLayer.Foreground`.
2. **황금 증기 안개 (`WeatherKind.GoldenSteamMist`, `steam_mist_band.js`)**: `256×96` 수평 타일 띠. 저채도 호박·황동 증기 흐름, `FxLayer.Foreground`.
3. **여우비 빛가루 (`WeatherKind.SunshowerSparkle`, `sunshower_tile.js`)**: `256×160` 타일 루프. 가는 빗줄기 + 금빛 프리즘 입자, `FxLayer.Foreground`.
4. **에테르 오로라 커튼 (`postcard_ether_aurora`, `ether_aurora.js`)**: `DurationSeconds = 150.0`. 확대 뷰 `FxLayer.SkyBackdrop`, 일반·중간 뷰(`SkyCeilingArt < SkyFxFrontCeilingArt`) `FxLayer.SkyFront` + `RareFxMath.FitSkyAlt`.

### 3.2 기존 4종 풍경 팔레트 변종 4종 & 복합 유인 조건
신규 `.js` 없이 [tools/pixelfx/fx.mjs](../tools/pixelfx/fx.mjs) `SHEETS` 표의 `opts.palette` / `opts.core`만 추가해 굽는다.

| ID / 이름 | 변종 원본 / 신규 시트 | 시간대(`DayPhase`) | 기상(`WeatherKind`) | 오르골(`SelectedTrackId`) |
|---|---|---|---|---|
| `postcard_airship_fleet_gold`<br>**황금 축전 비행선 편대** | `airship_gold`, `airship_small_gold` | `Twilight` | `SunshowerSparkle` 또는 `GoldenSteamMist` | `musicbox_twilight_waltz` |
| `postcard_sunset_birds_frost`<br>**서리날개 백조 무리** | `sunset_bird_frost` | `Morning`, `Twilight` | `FrostSnow` | 무관 |
| `postcard_clocktower_fireworks_ether`<br>**에테르 성운 불꽃놀이** | `firework_ether_a`, `firework_ether_b` | `Night` | `MeteorShower` | `musicbox_night_rail` |
| `postcard_express_pass_midnight`<br>**심야 유령 특급 교차** | `express_loco_midnight`, `express_coach_midnight` | `Night` | `GoldenSteamMist` 또는 `LightRain` | 무관 |
| `postcard_ether_aurora`<br>**에테르 오로라 커튼** *(신규)* | `ether_aurora` | `Night` | `FrostSnow` 또는 `MeteorShower` | 무관 |

### 3.3 `RareSightingDirector` 복합 조건 매칭 & 에지 1회 쿨다운 단축
- **`SightingUpdateContext` 레코드**: 기존 14개 인자 + 신규 3개 인자(`ActiveWeather`, `IsWeatherTunedByPlayer`, `ActiveMusicTrackId`)를 단일 `readonly record struct SightingUpdateContext`로 묶어 호출부를 단순화한다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #24).
- **선발 규칙 (`PickForContext`)**: `AllowedPhases`, `AllowedWeathers`, `RequiredTrackId` 3조건 일치 풀 중 복합 조건을 충족한 미수집 변종·오로라가 있으면 **85% 확률로 우선 선택**한다.
- **조율기 시작 에지 1회 쿨다운 단축**: 매 프레임 `Min`을 덮어쓰면 300초로 수렴하는 버그(#24)를 막기 위해, **플레이어 조율 기상이 새로 시작되는 에지(`OnPlayerWeatherTuned()`)에서 딱 1회만** `_cooldownSec = Math.Min(_cooldownSec, RollRange(rng, 300.0, 720.0))`를 굴려 `5~12분` 분포를 보존한다.

### 3.4 도감 단서 & 첫 목격 3~5줄 관찰 스크립트
- **`CodexTab` 엽서 잠금 단서**: 미수집 엽서 카드에 `UnlockHint` 1줄을 노출해 시간대·기상·오르골 조건을 추리할 수 있게 한다.
- **첫 목격 관찰 스크립트(`game/data/sighting_scripts.json`)**: 첫 수집(`DiscoverPostcard == true`) 시 3~5줄 관찰 대화(`SightingScriptCatalog`)를 재생하며, **저장 시에는 1.4절 계약대로 `NarrativeKind` 새 enum 값 대신 `CompanionStateSnapshot.UnlockedSightingScriptIds` 또는 기존 `NarrativeKind.Ambient` + `[관찰]` 태그로 일지에 기록**한다.
- **무결성 검증**: `RareFxSheets`에 신규 시트명 등록 후 `RareFxAssetDataTests`로 `fx.mjs` `SHEETS`·PNG·JSON·`PostcardCatalog`·`SightingScriptCatalog` 1:1 일치를 검증한다.

---

## 4. 포모도로 5분 단위 점진 자원 보상 (`D-V2-2`)

- **오너 결정 원문**: *"처음부터 즉시 자원 보상을 지급하되, 악용을 막기 위해 5분 단위로 점진적으로 보상이 올라가도록 설계"*
- **(해석) 구간별 점진 체증 공식**:
  - 0구간(해금 전)부터 즉시 지급하며, 5분 미만(`1~4분`)은 보상 0(`Math.Max(10.0, ...)` 하한 제거).
  - 5~25분 구간은 5분 단위 블록 수 `b = Math.Min(5, sessionWorkMinutes / 5)`에 대해 **삼각수 비례(`b * (b + 1) / 30.0`)**로 보상이 체증한다 → `25분 1회(15.0분치)`가 `5분 × 5회(7.5분치)`보다 정확히 **2배 유리**해 짧은 반복 쪼개기 악용 동기를 제거한다. `30~50분`은 5분당 `+3.0분치 금화 / +5.0% 연료`가 붙어 `50분 = 30.0분치 금화 / 50.0% 연료`로 이어진다.

| 설정 집중 시간 (`SessionWorkMinutes`) | 적용 블록 `b` | 금화 보상(분당 기본 수입 기준) | 연료 보충(`TankCapacity` 비율) | 5분 쪼개기 대비 효율 |
|---|---|---|---|---|
| `1 ~ 4분` | `0` | `0` | `0%` | 차단 |
| `5 ~ 9분` | `1` | `1.5분치` | `+2.5%` | 1.0× |
| `10 ~ 14분` | `2` | `3.75분치` | `+6.25%` | 1.25× |
| `15 ~ 19분` | `3` | `6.75분치` | `+11.25%` | 1.50× |
| `20 ~ 24분` | `4` | `10.5분치` | `+17.5%` | 1.75× |
| `25 ~ 29분` (기본) | `5` | `15.0분치` | `+25.0%` | **2.00×** |
| `30 ~ 50분` (`50분` 상한) | `6 ~ 10` | `15.0 + (b-5)×3.0` (`50분 = 30.0분치`) | `25% + (b-5)×5%` (`50분 = +50.0%`) | `2.00×` 유지 |

- **3중 악용 방어 ([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #3)**:
  1. **세션 길이 스냅샷 고정**: `FocusTimer.StartFocus(...)` 시 `SessionWorkMinutes`와 `SessionBreakMinutes`를 세션 전용 필드에 고정한다. 도중에 `ConfigurePresets`로 프리셋을 바꿔도 진행 중 세션의 보상·통계는 `SessionWorkMinutes`를 쓴다.
  2. **프레임 델타 실경과 95% 검증**: 완료 판정은 벽시계 `utcNow >= _endsAtUtc`를 유지하되, 별도로 `SessionFrameGuard`의 클램프된 델타(`AppliedRealtimeDelta`, 상한 5초)로 `ActiveFocusedSeconds`를 누적한다(`Focusing` 중이고 `!IsAway && !IsInGarage`일 때만 가산). 완료 순간 `ActiveFocusedSeconds >= SessionWorkMinutes * 60.0 * 0.95`를 통과해야 보상을 지급한다(시스템 시계 앞당김 차단).
  3. **초과 매각 차단**: `TrainSimulation.RefillFuelClamped(double amount)`로 `FuelTank = Math.Min(TankCapacity, FuelTank + amount)`만 수행해 `SurplusFuel` 판매를 막는다.
- **UI 피드백**: `FocusTimer.FocusRewardCalculator.Calculate(sessionWorkMinutes)` 순수 함수 결과를 토스트와 소녀 완료 대사(0구간은 `neutral` 무감정 톤, 해금 후는 `smile` 톤)에 표시한다.

---

## 5. 간이 메모(To-Do) · 선택지 대화 · 한글 조사 · Win32 포그라운드

### 5.1 간이 메모(`TodoMemoStore` & `game/ui/TodoPopupPanel.tscn`)
- **데이터 모델 (`TodoItem`)**: `string Id`, `string Text` (최대 **28자**, 개행·제어문자 제거·Trim), `bool IsCompleted`, `bool WasEverCompleted` (완료 체크 토글을 반복해 통계·마일스톤을 부풀리는 것 차단, #18), `DateTimeOffset CreatedAtUtc`.
- **상한**: 최대 **5항목**(미완료 + 완료 합계).
- **UI**: `FocusTimerChip.tscn` 옆 `[메모]` 버튼 + `ExpandedShell` 헤더 / 우클릭 메뉴에서 `TodoPopupPanel.tscn` 토글. 우측 도킹 슬롯 상호 배타 규칙(6.4절)에 편입하며 `winSize.Y - 12dp` 높이 클램프.

### 5.2 Win32 포그라운드 전환 & 한글 IME 프로토콜 (`WindowStyles.cs` + `Main.Todo.cs`)
- **핵심 원칙 (#2, #8)**: `WS_EX_NOACTIVATE` 스타일 자체는 끄지 않으며, `FixedCanvasPolicy.ShouldPassClickThrough`도 입력 중 변경하지 않는다.
- **전환 흐름**:
  1. `TodoPopupPanel`의 `LineEdit` 클릭 / 편집 시작 시 `EnterTextInputMode()`:
     - 현재 `WindowStyles.GetForegroundWindow()`가 우리 프로세스가 아니면 `_prevForeground`에 보관.
     - `WindowStyles.SetForeground(NativeHandle())` 호출(실패해도 다음 프레임 체크에서 안전 정리).
  2. 입력 중 보호 (#9):
     - `TodoPopupPanel`의 `[추가]`·체크박스·`[×]`·`[완료 비우기]` 버튼은 모두 **`FocusMode = None`** (클릭 시 `LineEdit` 포커스를 뺏어 한글 IME 마지막 음절이 날아가는 것을 방지).
     - `LineEdit.ContextMenuEnabled = false` (`embed_subwindows=false` 환경에서 Godot 우클릭 팝업 창으로 포커스가 이탈하는 문제 차단).
     - `Main` 키 단축키·디버그 키 처리 진입부에 `if (_isTextInputFocused) return;` 가드 추가.
     - 포그라운드 이탈 판정은 `NativeHandle()` 단일 핸들이 아니라 **`WindowStyles.IsWindowInCurrentProcess(fg)`** 기준 사용.
  3. **IME 조합 확정 & 4중 자동 복귀 (`ExitTextInputMode()`)**:
     - 텍스트 읽기(`[추가]` 클릭·`TextSubmitted`) 직전 Godot 4.7 `LineEdit.ApplyIme()` API 유무 확인 후 있으면 호출, 없으면 Win32 `ImmGetContext` → `ImmNotifyIME(NI_COMPOSITIONSTR, CPS_COMPLETE)` → `ImmReleaseContext`로 조합 중 마지막 음절을 먼저 확정한 뒤 문자열 읽기.
     - 가능하면 `LineEdit.EditingToggled` 신호(Godot 4.7 존재 여부 단위 ① 착수 시 확인)를 우선 사용하고, 이탈 조건 4종(① Enter/`[추가]`, ② `Esc`/닫기, ③ `!IsWindowInCurrentProcess(GetForegroundWindow())`, ④ `Collapsed`/`Medium`/컷신 전환) 시 `ExitTextInputMode()` 호출 → `_prevForeground`가 유효(`IsWindow && IsWindowVisible`)하면 `SetForegroundWindow(_prevForeground)`, 아니면 `ReleaseForeground(NativeHandle())`로 복귀.

### 5.3 한글 조사 자동 처리 (`src/DesktopRail.Core/Story/KoreanParticle.cs`)
- **지원 토큰**: `{task}`, `{task|은/는}`, `{task|이/가}`, `{task|을/를}`, `{task|과/와}`, `{task|으로/로}`, `{task|아/야}`, `{task|이/}`.
- **끝 글자 판별 (`InspectEnding(string text)`)**:
  1. 뒤쪽 공백·닫는 괄호(`)`, `]`, `}`, `>`, `」`, `』`)·따옴표·문장부호 건너뜀.
  2. **한글 음절(`0xAC00..0xD7A3`)**: `jong = (ch - 0xAC00) % 28` (`0`=무받침, `8`=ㄹ받침, 그 외=받침).
  3. **숫자(`0..9`)**: `0,1,3,6,7,8` 받침(`1,7,8` ㄹ받침), `2,4,5,9` 무받침.
  4. **영문자 ([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #25 반영)**:
     - 끝 토큰이 **대문자 2자 이상 연속 약어**(예: `PPT`, `API`, `SQL`, `PR`, `HTML`)이면 알파벳 글자 이름 읽기 규칙 적용: **`L, M, N, R`만 받침 있음**(그중 `L, R`은 ㄹ받침) → `PPT를`, `API를`, `PR로`, `SQL로`, `HTML로`, `LLM을`.
     - 그 외 소문자/혼합 단어(예: `docker`, `react`, `node`): `a,e,i,o,u,y,h,r` 무받침(`docker를`), `l` ㄹ받침, 나머지 자음 받침.

### 5.4 선택지 일상 대화 & 조용한 알림 배지
- **모델 (`GirlChatModels.cs`)**: `GirlChatChoice(string Id, string Label, List<DialogueLine> ReplyLines, string? SuggestedAction)`, `GirlChatEntry`에 `Choices`, `RequiresTodoTask`, `AllowAsPrompt` 추가(`AllowBeforeJoy`는 두지 않고 기존 `GirlStates` 필터로 단일화, #16).
- **검증 (`GirlChatCatalog.Validate`)**: `Choices.Count > 0`이면 2~3개, `{task` 포함 시 `RequiresTodoTask == true` 필수 및 허용 조사 토큰 외 차단.
- **일반 풀 분리 (#16)**: `GetMatchingEntries(GirlChatContext ctx, ..., bool includeInteractivePrompts = false)`로 확장해 기본 `[대화]` 버튼의 무작위 풀에서는 `Choices.Count > 0 || RequiresTodoTask` 항목을 제외한다(`{task}` 날문자 노출 방지).
- **배지·열기·클릭 제어 (#16)**:
  - 배지 표기는 컬러 이모지(`💬`) 대신 도트 아이콘 텍스처 + 알림 점 사용.
  - 사용자가 알림 배지 붙은 대화 버튼을 눌러 열기 직전 **`boundTaskId`가 아직 미완료 상태로 존재하는지 재검증**하고, 삭제·완료되었으면 현재 미완료 목록에서 다시 바인딩(없으면 비메모 대화로 폴백)한다.
  - `DialogueBubblePanel.tscn`: `Choices.Count > 0`인 마지막 줄에서는 **`HintLabel`("클릭: 다음 ▶")을 선택지 버튼 행(`ChoiceRow`)으로 교체하고 본문 패널 좌클릭 진행(`AdvanceRequested`)을 차단**해 선택지 건너뛰기를 막는다. 720p·125% 일반 바에서 세로 높이가 부족하면 선택지 버튼을 패널 우측 세로 열로 배치해 초상화/본문과 겹치지 않게 한다(`--dev-capture` 720p/1080p × 100%/125% 필수 확인).

---

## 6. 단편 승객 퀘스트 팝업 (`PassengerQuestEngine` & `QuestPopupPanel.tscn`)

### 6.1 원칙 및 동시 진행 규칙 (`D-V2-1`)
- **무강제 · 무페널티**: 제안 만료·거절·중도 포기·기한 초과 실패 모두 자원·호감도·운행 페널티 0.
- **동시 진행 A안 (`D-V2-1` 오너 결정)**:
  - **수락한 `Active` 퀘스트 개수 제한 없음**(스크롤 목록 수용).
  - 단, **같은 `QuestKind` 진행 카운트는 가장 먼저 수락한 1건에만 순차 누적**되어 타자/포모도로 1회로 여러 건 보상이 배수로 터지는 것을 차단한다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #10). 뒤쪽에 대기 중인 동종 퀘스트 카드에는 `"대기 중 (앞선 동일 의뢰 완료 후 진행)"` 안내 문구를 표시한다.
- **최소화/중간 뷰**: 작은 `[의뢰]` 알림 점만 표시(클릭 시 창 복귀 후 퀘스트 팝업 열기).

### 6.2 퀘스트 상태 머신 · 스냅샷 · 시계 규칙 (#28)
```text
[역 정차 스폰(30%, 쿨다운 15분)]
   ─▶ Offered (OfferRemainingSeconds = 1200s, 틱 차감·저장, 최대 3건)
        ├─ [거절] / 대기 만료 ─▶ 소멸
        └─ [수락] ─▶ Active (RemainingSeconds, 모든 유형 유한 MaxDuration)
                       ├─ [포기] / 기한 0 ─▶ 소멸
                       └─ 목표 달성 ─▶ ReadyToComplete ─▶ [완료] ─▶ Completed
```
- **시계 규칙**:
  - `Active`의 `RemainingSeconds` 및 `Offered`의 `OfferRemainingSeconds` 모두 `SessionFrameGuard` 델타(상한 5초)로 차감하고 `IsAway || IsInGarage` 중 정지한다.
  - 특히 **`WitnessWeather` 유형**은 `WeatherDirector`와 동일하게 **`Collapsed`/`Medium` 뷰에서도 기한 타이머를 일시정지**한다(#28).
  - 모든 퀘스트 유형(`ListenStory`, `DeliverResource` 포함)에 유한한 기한(`MaxDuration` 20~60분)을 강제해 완료 안 한 퀘스트가 세이브에 영구 적체되지 않게 한다.

### 6.3 퀘스트 유형 5종 & 보상 안전 장치 (`game/data/passenger_quests.json`)
| 유형(`QuestKind`) | 목표 예시 | 진행 판정 | 보상/안전 규칙 |
|---|---|---|---|
| `Keystrokes` | 기한 내 타자 N회 | 물리 키 카운트(선두 1건 누적) | 금화(10~20분치) 또는 연료 20~40%(클램프) / 톱니 10~30 |
| `FocusSession` | 기한 내 집중 주행 1회 | `FocusTimer` 완료(선두 1건 누적) | 위와 동일 |
| `DeliverResource` | 톱니 20개 또는 연료 30% | `[납품 & 완료]` 클릭 시 즉시 | **동종 자원 보상 금지** 및 **보상 가치 < 납품 가치** (`Category=Data` 검증, #10) |
| `ListenStory` | 단편 이야기(3~5줄+선택) | `DialogueBubble` 완료 시 | 완료 즉시 `ReadyToComplete` |
| `WitnessWeather` | 특정 기상 10초+ 감상 | 해당 기상 활성 10초 누적 | 기상 조율기와 직결 |

### 6.4 우측 도킹 슬롯 상호 배타 & 레이아웃 규격 (#17)
- **단일 우측 도킹 슬롯 규칙(`Main.ControlUi.cs`)**: 일반 뷰·외부 뷰·확대 뷰에서 우측 도킹 영역에 뜨는 팝업 **`SoundPanel`, `QuestPopupPanel`, `TodoPopupPanel`, `DialogueBubblePanel`** 은 **한 번에 하나만 열린다.** 새 팝업(또는 말풍선)을 열면 기존 열린 팝업을 자동으로 닫고(진행 상태는 유지, 배지만 유지) 배타 전환한다.
- **뷰별 위치·높이(px/dp 구분)**:
  - **확대 외부 뷰**: 창 우측 상단(`width: 310dp`, `maxHeight: min(360dp, winSize.Y - 56dp)`).
  - **확대 5탭 뷰**: `ExpandedShell` 헤더를 덮지 않도록 **`_expandedContentRect` 안쪽 우측 상단**에 배치(헤더 탭·머무르기·닫기 버튼 보호, #17).
  - **일반 뷰(18% 높이)**: 1080p 100%에서 `194px(=194dp)`, 720p 125%에서 `max(129.6, (108+16)*1.25) = 155px(=124dp)`이므로 팝업 높이를 **`maxHeight = winSize.Y - 12dp`**, 폭 `300dp`로 클램프하고 내부 `ScrollContainer`로 수용한다.
- **배지 통합**: `HudOverlays.tscn`, `ExpandedShell.tscn`에 소형 `QuestBadgeButton`, `MiniTabPanel.tscn`·`MediumOverlay.tscn`에 알림 수 반영.

---

## 7. 누적 통계 · 승차권 스탬프 & 마일스톤

### 7.1 누적 통계 (`LifetimeStatsSnapshot`)
일일 롤오버(`DailyStatsTracker`)와 분리하되 **출처 중복과 이중 집계를 원천 차단**한다([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #18).

- **단일 출처 분리**:
  - **정차 수 · 운행 거리**: 이미 `TrainSimulation.TotalStops` 및 누적 거리가 평생 누적값이므로 `LifetimeStats`에 중복 저장하지 않고 **`TrainSimulation`에서 직접 파생**(기존 누적 거리 필드가 없으면 `TrainSimulation.TotalDistanceUnits` 하나로 관리)해 v2→v3 이관 시 숫자가 어긋나지 않게 한다.
  - **동반자 누적치 (`LifetimeStatsSnapshot`)**: `long TotalKeystrokes`, `int TotalFocusSessions`, `int TotalFocusMinutes`, `int TotalTodosCompleted`, `int TotalQuestsCompleted`, `int TotalWeatherTunings`.
- **단일 증가 지점 (`GameSession`)**: `DailyStats`가 롤오버할 때 합산하지 않고 `GameSession`의 실시간 진입점(`RecordDailyKeystrokes`, `UpdateFocusTimer`, `CompleteTodo`, `CompleteQuest`, `OnWeatherTuned`)에서만 실시간 증가시킨다.
- **UI (`ResourceTab.tscn`)**: 720p 낮은 창 높이에서 8카드 그리드와 겹치지 않게 `ResourceTab` 본문 영역 또는 하단 패널에 `ScrollContainer`를 적용해 오늘 기록 + 누적 기록을 안전히 표시한다.

### 7.2 승차권 스탬프 & 마일스톤 **14종** (`MilestoneCatalog`, `game/data/milestones.json`)
- **총 14종 목록 및 단위별 `FeatureGate` ([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md) #5·#18)**:
  - **단위 ① (`core`, 9종)**: 집중 `1/5/15/30회` (`focus_1`, `focus_5`, `focus_15`, `focus_30`), 누적 타자 `10,000/50,000/150,000타` (`keys_10k`, `keys_50k`, `keys_150k`), 메모 완료 `1/10회` (`todo_1`, `todo_10`, `WasEverCompleted` 기준 1회만 카운트).
  - **단위 ② (`weather`, 1종)**: 첫 기상 조율 (`weather_1`).
  - **단위 ③ (`quest`, 2종)**: 단편 의뢰 완료 `1/5회` (`quest_1`, `quest_5`).
  - **단위 ④ (`variant`, 2종)**: 엽서 `4종` 수집 (`postcards_4`), **엽서 전체 9종 수집 (`postcards_all`, 고정 9개 카탈로그 완주 기준 — ④ 개방 전까지는 달성 처리하지 않음)**.
- **해금 · 마이그레이션 · 저장 규칙 (#1, #18)**:
  - v2→v3 최초 전환 시 기존 `TrainSimulation`/엽서 수치로 이미 충족한 마일스톤(`postcards_4` 등)은 **에피소드 알림 폭주 없이 스탬프와 날짜만 조용히 일괄 부여**한다.
  - 에피소드(3~6줄 고유 대화)는 1.4절 계약대로 `Story.Journal`에 새 `NarrativeKind`를 넣지 않고 `CompanionStateSnapshot.UnlockedMilestones` 및 `milestones.json` 카탈로그를 통해 **`JournalTab.tscn` 내 `[승차권 스탬프 (N/14)]` 전용 뷰**에서 열람·재감상한다(미확인 스탬프가 있으면 `JournalTab` 알림 배지에 합산).

---

## 8. 세이브 스키마 v3 통합 명세 (`SaveGameSnapshot.CurrentSchemaVersion = 3`)

### 8.1 확장 스냅샷 구조 (단위 ①에서 전체 선행 정의)
```csharp
// TrainStateSnapshot 추가 필드
public double TotalDistanceUnits { get; init; }
public double StallElapsedSeconds { get; init; }
public StallReason CurrentStallReason { get; init; } = StallReason.None;
public double OverloadRemainingSeconds { get; init; }
public WeatherKind? PendingTunedWeather { get; init; }

// AudioSettingsSnapshot 추가 필드
public float AsmrRailVolume { get; init; } = 1.0f;
public float AsmrRainVolume { get; init; } = 0.0f;
public float AsmrFireboxVolume { get; init; } = 0.0f;
public float AsmrClocktowerVolume { get; init; } = 0.0f;
public float AsmrNightWindVolume { get; init; } = 0.0f;
public bool AsmrRainWeatherLink { get; init; } = true;

// TodoItemSnapshot / QuestInstanceSnapshot / LifetimeStatsSnapshot
public sealed record TodoItemSnapshot(string Id, string Text, bool IsCompleted, bool WasEverCompleted, DateTimeOffset CreatedAtUtc);
public sealed record QuestInstanceSnapshot(
    string InstanceId,
    string QuestId,
    string Kind,
    string State,
    int Current,
    int Target,
    double RemainingSeconds,
    double OfferRemainingSeconds);

// CompanionStateSnapshot 추가 필드 (v3)
public double GameTimeHours { get; init; } = 18.5;
public string? TunedWeatherKind { get; init; }
public double TunedWeatherRemainingSec { get; init; }
public LifetimeStatsSnapshot LifetimeStats { get; init; } = new();
public List<TodoItemSnapshot> TodoItems { get; init; } = new();
public List<QuestInstanceSnapshot> OfferedQuests { get; init; } = new();
public List<QuestInstanceSnapshot> ActiveQuests { get; init; } = new();
public double QuestSpawnCooldownSec { get; init; }
public List<string> UnlockedWeatherModules { get; init; } = new();
public Dictionary<string, string> UnlockedMilestones { get; init; } = new();
public List<string> UnseenMilestoneIds { get; init; } = new();
public List<string> ObservedSightingScriptIds { get; init; } = new();
```

### 8.2 역직렬화 · `Sanitize` · 마이그레이션 방어 규칙
1. **선버전 검사**: `SnapshotJson.Deserialize`에서 `JsonDocument`로 `schemaVersion`을 먼저 확인해 `> CurrentSchemaVersion(3)`이면 즉시 `NotSupportedException` 발생(#1).
2. **유실 방지 (`c with { ... }`)**: `SanitizeCompanion`은 반드시 `c with { ... }` 레코드 복사식을 사용해 향후 필드 누락 시 0 초기화를 방지하고, 리플렉션 기반 왕복 테스트로 모든 공개 속성의 무손실 직렬화를 검증한다(#7).
3. **v2 → v3 마이그레이션**:
   - `SkyTimeMode`: 구 `"real_time"` → `"game_cycle"`, 그 외 미정의 값은 `"fixed_twilight"`로 정규화 (`GameTimeHours`는 `[0.0, 24.0)` 래핑).
   - `FuelTank`: `SchemaVersion <= 2`에서 v3로 처음 복원할 때 새 `TankCapacity`(2h) 초과분을 `SurplusFuel`로 이관(#22).
4. **정규화 상한**: 볼륨 `[0, 1]` 클램프, 메모 최대 5개·28자 절단·공백/제어문자 제거·중복 `Id` 제거, `OfferedQuests` 최대 3건, `ActiveQuests` 중복 `InstanceId` 제거 및 기한 `[0, MaxDuration]` 클램프, `UnlockedMilestones` 날짜 검증 및 `UnseenMilestoneIds` 정합성 유지.
5. **기존 테스트 호환**: v1 고정 픽스처([SaveSnapshotTests.cs#L86](../tests/DesktopRail.Core.Tests/SaveSnapshotTests.cs#L86))는 그대로 유지하며, `SaveSnapshotTests`와 `PersistenceTests`에서 v1/v2→v3 마이그레이션 및 v4 `FutureSchema` 보호를 검증한다(v2 하드코딩 단언은 없음 확인, #27).

---

## 9. 재정렬된 4단계 구현 로드맵 (`D-V2-1`~`3` 및 #5·#6 반영)

모든 구현 단위는 **Claude Opus 5.5 high (`--worktree new-child --agent claude --model claude-opus-5-5 --effort high`)** 워커로 진행하고, 신규 JSON 대본/대사 초안은 **Gemini 작성 → Claude Opus High 교차 검토**를 거친다. 각 단위 완료 시 `.\tools\run_checks.ps1` + `.\tools\run_checks.ps1 -Tier godot` 검증 후 `main`에 병합·푸시한다.

| 순서 | 단위 | 범위 (의존성 순방향 정렬) | 주요 파일 |
|---|---|---|---|
| **1** | **단위 ①**<br>v3 기반 · 메모 · 선택지 대화 · 누적/1차 스탬프 | **세이브 v3 전체 스냅샷 선행 정의** + `JsonDocument` 선버전 검사 + `c with` + 리플렉션 테스트, `KoreanParticle`(약어 규칙), `TodoMemoStore`, Win32 `_prevForeground` 전환 + IME/버튼 `FocusMode=None` + `todo-input` 스모크, `GirlChatCatalog` 선택지/일반풀 분리 + `DialogueBubblePanel` 선택지, `LifetimeStats`, `MilestoneCatalog` 1차(9종) + `JournalTab` 스탬프 뷰, `girl_chat.json` · `milestones.json` | `TodoMemoStore.cs`, `KoreanParticle.cs`, `MilestoneCatalog.cs`, `TodoPopupPanel.tscn/.cs`, `Main.Todo.cs`, `milestones.json` |
| **2** | **단위 ②**<br>90분 시간 주기 · 기상 조율기(기본 3종) · 5채널 ASMR · 포모도로 보상 | `AtmosphereDirector` 하루 90분 주기(`game_cycle`), `EconomyRules.TankHours=2.0` · `MinStallSeconds=180.0`, `RestartFromStall()`, `StallReason` & `WeatherTunerStalled` 분리, **기상 조율기 기본 3종(`20/25/30`톱니) + `EmotionTunerCard` 탭 통합** + 60초 예열/역 도착 완료/기상 저장, 5채널 ASMR(`SoundPanel` 스크롤 + 3WAV), 포모도로 5분 점진 보상 + 95% 실경과 검증(`0구간` 즉시), `weather_1` 스탬프, **`economy_sim.py`/GDD/기준선 갱신** | `WeatherTunerCatalog.cs`, `FocusRewardCalculator.cs`, `Main.WeatherTuner.cs`, `asmr_firebox/clocktower/night_wind_loop.wav` |
| **3** | **단위 ③**<br>단편 승객 퀘스트 | `PassengerQuestEngine`(5유형, `D-V2-1` A안 선두 1건 순차 누적, 납품 동종 보상 금지, 유한 기한), `QuestPopupPanel.tscn/.cs`(우측 슬롯 배타·확장 뷰 콘텐츠 안 배치·스크롤), `Main.Quest.cs`, 3뷰 알림 배지, `quest_1/5` 스탬프, `passenger_quests.json` | `PassengerQuestEngine.cs`, `QuestModels.cs`, `QuestPopupPanel.tscn/.cs`, `Main.Quest.cs`, `passenger_quests.json` |
| **4** | **단위 ④**<br>신규 `pixelfx` 4종 · 변종 4종 · 조율기 신규 3종 · 도감 단서 | `frost_snow_tile.js`, `steam_mist_band.js`, `sunshower_tile.js`, `ether_aurora.js`, `fx.mjs` 팔레트 변종 4종, `RareFxSheets`/`WeatherFxLayout`/`SightingFxLayout` 확장, 기상 조율기 신규 3종(`40/45/50`톱니) 개방, `RareSightingDirector`(`SightingUpdateContext` + 에지 1회 쿨다운 단축), `CodexTab` 힌트, `sighting_scripts.json`, `postcards_4`/`postcards_all` 스탬프 | `tools/pixelfx/fx/rail/*.js` 4종, 시트 PNG/JSON, `SightingScriptCatalog.cs`, `sighting_scripts.json` |

---

## 10. 4단계 테스트 검증 계획 ([AGENTS.md](../AGENTS.md) 기준)

1. **① 데이터 검증 (`[Trait("Category", "Data")]`)**:
   - `girl_chat.json`(선택지 2~3개, `{task}` 플래그·허용 조사), `milestones.json`(14종 및 `FeatureGate`), `passenger_quests.json`(납품 동종 보상 금지·보상 가치 < 납품 가치·유한 기한), `sighting_scripts.json` 검증.
   - `RareFxAssetDataTests`: 신규 4종 + 팔레트 변종 시트 포함 `RareFxSheets` vs `fx.mjs` `SHEETS` 1:1 및 PNG/JSON 정합성 검증.
2. **② 시뮬레이션 (`Category!=Data&Category!=Godot`)**:
   - `SaveSnapshotTests` / `PersistenceTests`: 리플렉션 기반 v3 전 속성 왕복 보존, v3 JSON 선버전 검사(`FutureSchema` 보호), v2→v3 8h 초과 연료 `SurplusFuel` 이관·`"real_time"→"game_cycle"` 매핑.
   - `KoreanParticleTests`: 한글 받침/ㄹ/숫자 + 대문자 약어(`PPT를`, `PR로`, `SQL로`, `API를`, `HTML로`) + 소문자 `r`(`docker를`).
   - `TodoMemoTests`: 5개 상한, 28자 절단, `WasEverCompleted` 토글 중복 차단.
   - `FocusRewardTests`: 0~4분 0원, 5~25분 체증표, 30~50분 선형, `SessionWorkMinutes` 변경 무시, 95% 미만 시계 앞당김 차단, `RefillFuelClamped` 초과 매각 차단.
   - `AtmosphereWeatherTests`: 90분 하루 주기 진행·경계 보간·차고/부재 정지.
   - `WeatherTunerAndStallTests`: `TankHours=2` 전 구간 `SpeedMultiplier < 12` 불변식, 최소 180초 정지(`RestartFromStall`, 오프라인 수령 우회 차단), 80% 즉시+60초 소진 정지, 예열 중 역 도착 시 즉시 발동 및 2차 정지 없음, `WeatherTunerStalled` 분리(`StallCount`·`onFuelStall` 비트리거), 기존 영향 테스트(`AudioTests.cs:150-158`, `DebugShortcutTests.cs`, `TrainSimulationPhase3Tests.cs`) 갱신.
   - `PassengerQuestTests`: 5유형, A안 동종 순차 누적, `WitnessWeather` 최소화 정지, `OfferRemainingSeconds` 저장.
   - `MilestoneTests`: 14종, `FeatureGate`, v2→v3 일괄 부여 시 에피소드 비폭주.
   - `RareSightingVariantTests`: 복합 조건 매칭, 에지 1회 쿨다운 `300~720초` 분포.
3. **③ 실제 실행 시나리오 (`[Trait("Category", "Godot")]`)**:
   - 기존 5종 스모크(`boot`, `window`, `party`, `save-roundtrip`, `medium-start`) + 신규 `--dev-smoke=todo-input` (포그라운드 전환·복귀 및 `WS_EX_NOACTIVATE` 유지 검증).
   - `--dev-capture` 720p·1080p × 100%·125% 일반 바 선택지 대화·퀘스트 팝업·사운드 패널 스크롤·신규 `pixelfx` 캡처 검수.
4. **④ 플레이 테스트 (`owner-check`)**:
   - 한글 IME 마지막 음절 + Enter/`[추가]`/바깥 클릭(고정 캔버스 일반 바 위쪽 빈 영역 클릭 포함) 포커스 반환, 기상 조율기 60초 예열 → 냉각 정차 + 날씨 전환 체감, 5채널 ASMR 음향 균형, 신규 `pixelfx` 눈부심·시인성 확인.

---

## 11. Claude Opus 5.5 high 교차 검토 16회차 반영표 ([claude_review.md](ai-log/assets/companion-v2-design/claude_review.md))

| # | 심각도 | 지적 요지 | 처리 | 이유·위치 |
|---|---|---|---|---|
| 1 | 높음 | `Story.Journal`에 `NarrativeKind` 새 enum 추가 시 v2 실행 파일이 버전 검사 전 `JsonException`으로 세이브를 손상 격리 | **반영** | v2 기존 enum 동결 계약, v3 `JsonDocument` 선버전 검사, 마일스톤·관찰 기록 분리 (1.4·3.4·7.2절) |
| 2 | 높음 | 고정 캔버스 일반 바에서 입력 중 클릭 투과를 끄면 상단 투명 여백이 바깥 클릭을 삼켜 포커스 복귀 실패 | **반영** | 입력 중에도 `ShouldPassClickThrough` 유지 (1.3·5.2절) |
| 3 | 높음 | 포모도로 보상이 세션 중 프리셋 변경(7.2배)·시계 앞당김·1분 하한(10G)으로 부풀려짐 | **반영** | `SessionWorkMinutes` 고정 + 95% 실경과 검증 + 0~4분 보상 0 (`D-V2-2` 5분 체증, 4절) |
| 4 | 높음 | 과부하 예열이 `Running`만 정의돼 역 도착/머무르기/재출발 후 2차 정지·80% 경계 1초 즉시 정지 발생 | **반영** | 보유량 80% 차감(16% 잔여) + 60초 선형 소진 + 역 도착 즉시 발동/예열 종료 (2.3절) |
| 5 | 높음 | 단위 ③이 ④의 미구현 기상 3종 판매, ① 마일스톤이 ②~④ 참조, 탱크 축소 전 ② 연료 퀘스트 균형 깨짐 | **반영** | 단위 순서 재정렬(①기반/메모/대화→②조율기3종/ASMR/포모도로→③퀘스트→④pixelfx·신규3종), `FeatureGate` (2.3·7.2·9장) |
| 6 | 중간 | 스키마 v3를 ①에 올리고 ②~④에 필드를 덧붙이면 중간 빌드 간 데이터 유실 | **반영** | 단위 ①에서 8.1절 v3 필드 전체 선행 정의 (1.4·8.1·9장) |
| 7 | 중간 | `SanitizeCompanion`이 새 객체 필드 나열이라 필드 누락 시 매 저장마다 초기화 | **반영** | `c with { ... }` 복사식 + 리플렉션 전 속성 왕복 테스트 (1.4·8.2절) |
| 8 | 중간 | `WS_EX_NOACTIVATE` 해제는 불필요, 스타일 유지 + `_prevForeground` 저장·복원이 안전 | **반영** | `WS_EX_NOACTIVATE` 유지, `_prevForeground` 저장/원복으로 전환 (1.3·5.2절) |
| 9 | 중간 | IME 마지막 음절 유실, `embed_subwindows=false` 별도 창, 입력 중 단축키 오발동 | **반영** | 버튼 `FocusMode=None`, `ApplyIme()`/`ImmNotifyIME`, `IsWindowInCurrentProcess`, `ContextMenuEnabled=false`, 단축키 가드 (5.2절) |
| 10 | 중간 | 퀘스트 `Active` 무제한 시 동종 목표 배수 보상, 납품 퀘스트 순이익, 유한 기한 누락 | **오너 결정 반영(`D-V2-1`)** | 오너 A안(목록 무제한 + 동종 선두 1건 순차 누적) + 납품 동종 보상 금지 + 전 유형 유한 기한 (6.1~6.3절) |
| 11 | 중간 | 해금 전 포모도로 금화가 0구간 페이싱(35톱니·1.6h)과 충돌하는데 표시 누락 | **오너 결정 반영(`D-V2-2`)** | 오너 지시대로 해금 전부터 5분 점진 보상 지급 수용, 1.1·1.2절에 0구간 페이싱 영향 명시 |
| 12 | 중간 | 조율기 정지가 `FuelStalled`·`StallCount`·0구간 `onFuelStall` 튜토리얼을 오발동 | **반영** | `StallCount`/`FuelStalled` 제외, 전용 `WeatherTunerStalled` 이벤트·효과음 분리 (2.3절) |
| 13 | 중간 | 조율 날씨(30분) 미저장, `ForceWeather` 시그니처/교차 보간 및 이벤트 경로 누락, 예열 중 종료 손실 | **반영** | `TunedWeatherKind`/`RemainingSec` 저장, 예열 중 종료 시 즉시 발동 확정, 이벤트 경로·보간 명세 (2.3·8.1절) |
| 14 | 중간 | 최소 3분 정지가 `ClaimOfflineRewards`·`EnsureRunningForDev`에서 우회, 가산 이중 기재, 영향 테스트 오류 | **반영** | `ApplyOffline` 단일 가산 + `RestartFromStall()` 통합 + `AudioTests.cs`·`DebugShortcutTests` 등 실제 영향 명시 (2.2절) |
| 15 | 중간 | 밤 전용 변종 3종이 기본 `fixed_twilight` 모드에서 영구 수집 불가 | **오너 결정 반영(`D-V2-3`)** | 오너 결정으로 실시간 연동 폐지 → 해금 후 게임 내 하루 90분 주기 자동 순환으로 대체 (2.5절) |
| 16 | 중간 | 선택지 대화 일반 바 높이 초과, 본문 클릭 건너뛰기, 일반 풀 혼입, `boundTaskId` 무효화, 이모지 | **반영** | 본문 클릭 차단, 힌트→선택지 교체/우측 열 폴백, 일반 풀 분리, 열기 시 재바인딩, `AllowBeforeJoy` 삭제, 도트 아이콘, 4종 캡처 (5.4절) |
| 17 | 중간 | 우측 팝업 4~5종 배타 규칙 불완전, 확장 헤더 덮음, 소리 패널 높이 초과, px/dp 혼용, 조율기 겹침 | **반영** | 우측 도킹 1슬롯 배타, 확장 뷰 `_expandedContentRect` 배치, `SoundPanel` 스크롤, 공방 `EmotionTunerCard` 탭 통합, px/dp 정확 표기 (2.3·2.4·6.4절) |
| 18 | 중간 | `TotalStops` 출처 중복, 증가 지점 미정, 메모 토글 농사, 마일스톤 12 vs 14 불일치, 마이그레이션 폭주 | **반영** | 정차/거리 `Simulation` 파생, `GameSession` 단일 증가, `WasEverCompleted`, 14종 통일, 일괄 부여 비팝업 (7.1·7.2절) |
| 19 | 낮음 | 2.1절 최대 승무원 배율 `1.4→1.45` 오산(6구간 `39.9%`) 및 데드락 불변식 `SpeedMultiplier < 12` 부정확 | **반영** | 전 구간 `1.45` 재계산 표 + `SpeedMultiplier < 12.0` 불변식 정정 (2.1절) |
| 20 | 낮음 | 1.1절 시뮬레이터 변동 수치 오기(`≤ 0.1` vs `66.0→66.3`, 10분 행 예시 오류, 30분 행 누락) | **반영** | 스크래치 실측 수치로 정확히 정정 (`≤ 0.3`, 1.1절) |
| 21 | 낮음 | 시뮬레이터에 `MIN_STALL_MIN=3`과 동반자 사용(`--companion`) 시나리오 누락 | **반영** | 단위 ② `economy_sim.py`에 `MIN_STALL_MIN=3` 및 `--companion` 추가·재가동 주기 실측 명시 (1.1절) |
| 22 | 낮음 | 탱크 `8h→2h` 축소 시 구 세이브 연료가 잘리는데 "손실 없이"로 서술 | **반영** | v2→v3 최초 마이그레이션 시 초과 연료를 `SurplusFuel`로 이관해 무손실 판매 (2.1·8.2절) |
| 23 | 낮음 | 조율기 톱니 비용이 1차 "톱니 경쟁 회피" 원칙과 다른 점 미표기 및 1레벨 창고(`50.4`) 초과 모듈 가격 | **반영** | 1차 원칙 예외 명시 + 해금 비용 `20/25/30`·`40/45/50`톱니로 1레벨 창고 이하 조정 (2.3절) |
| 24 | 낮음 | 쿨다운 단축 식 매 프레임 적용 시 300초 수렴 + `Update` 인자 17개 과다 | **반영** | `OnPlayerWeatherTuned()` 에지 1회만 굴림 + `SightingUpdateContext` 레코드 통합 (3.3절) |
| 25 | 낮음 | 한글 조사 영문 약어 규칙이 실제 읽기와 반대(`PPT을`, `PR으로`) | **반영** | 대문자 연속 약어 알파벳 읽기 규칙(`L·M·N·R`만 받침) 및 소문자 `r` 무받침 적용 (5.3절) |
| 26 | 낮음 | 5채널 ASMR `rail` 고정 경로 오기, 빗소리 끄기 불가, 볼륨 0 Stop·`AudioChannel`/`AudioTests` 누락 | **반영** | 바이옴 `theme.AsmrWavPath` 반영, `[기상 빗소리 연동]` 토글, 볼륨 0 `Stop()`, `AudioMath` 확장 명시 (2.4절) |
| 27 | 낮음 | 문서 `file:///C:/` 절대 링크, 존재하지 않는 `SaveRepositoryTests`·`SchemaVersion==2` 단언 언급 | **반영** | 전 문서 상대 링크 전환, `SaveSnapshotTests`/`PersistenceTests` 정정, v1 픽스처 유지 명시 (전체·8.2절) |
| 28 | 낮음 | `Offered` 만료 시계 및 `QuestInstanceSnapshot` 미정의, `WitnessWeather` 최소화 정지·`todo-input` 스모크 누락 | **반영** | `OfferRemainingSeconds` 틱 저장, `QuestInstanceSnapshot` 8필드, `WitnessWeather` 최소화 정지, `todo-input` 스모크 추가 (6.2·8.1·10절) |

---

## 12. 오너 최종 합의 및 결정 표 (2026-12-09)

| ID | 항목 | 확정안 | 오너 답 (원문) |
|---|---|---|---|
| `모델` | Claude 워커 기본 모델 | **`Opus 5.5 high`** (`--model claude-opus-5-5 --effort high`), 60% 초과 시 하향 | `"- 보완: 현재 claude 토큰량이 많으니, 기본 모델을 opus medium에서 opus high로 변경. 나머지는 그대로 진행하면 돼."` |
| `D-V2-1` | 퀘스트 동시 진행 | **A안** — 목록 무제한(스크롤) + 동종 `QuestKind` 선두 1건 순차 누적 | `"- 결정 카드 1 / - A안"` |
| `D-V2-2` | 포모도로 자원 보상 | **0구간부터 즉시 지급 + 5분 단위 점진 체증 보상** *(해석: 0~4분 0, 5~25분 삼각수 체증 `1.5→15.0분치`·`2.5→25%`, 30~50분 선형, 95% 실경과 검증)* | `"- 결정 카드 2 / - 처음부터 즉시 자원 보상을 지급하되, 악용을 막기 위해 5분 단위로 점진적으로 보상이 올라가도록 설계"` |
| `D-V2-3` | 하늘 시간 주기 | **실시간 연동 폐지 + 게임 내 하루 자체 흐름** *(해석: 하루 = 실시간 90분 `5,400초`, 「기쁨」 해금 후 기본 활성화, 우클릭 토글 유지)* | `"- 결정 카드 3 / - 게임 속 시간을 실시간과 연동하지 말고, 게임 속 시간은 게임속대로 흐르게 변경. 게임 속 하루는 대충 1시간~2시간 정도로 설정하면 될 듯."` |

---

## 13. 단위 ① 구현 결과 (2026-12-09, Claude Opus 5.5 high 워커)

> 이 절은 구현 결과 기록이다. 1~12절 설계 본문은 고치지 않았고, 설계와 다르게 한 점은 아래 표에 이유와 함께 적는다. 상세 보고서: [report.md](ai-log/assets/companion-v2-unit1/report.md).

### 13.1 구현 범위와 파일
- **코어(`src/DesktopRail.Core`)**: 세이브 v3 전체 선행 정의(8.1절 필드 전부, `CurrentSchemaVersion = 3`, `JsonDocument` 선버전 검사, `SnapshotJson.Companion.cs`의 `SanitizeCompanion`(`c with`)·`MigrateCompanionFromV2`, 신규 열거형 필드용 `LenientEnumConverter`), `Story/KoreanParticle.cs`, `Companion/TodoMemoStore.cs`, `Companion/LifetimeStatsTracker.cs`, `Companion/MilestoneCatalog.cs`, `Companion/ChatPromptScheduler.cs`, `Companion/RightDockArbiter.cs`, `GameSession.Companion.cs`, `GirlChatCatalog` 선택지 검증·일반 풀 분리.
- **게임(`game/`)**: `ui/TodoPopupPanel.tscn/.cs`, `Main.Todo.cs`(포그라운드 전환·이탈 4조건·우측 슬롯 배타·스탬프 토스트), `Main.ChatPrompt.cs`(알림 점·선택지 처리), `DialogueBubble`/`DialogueBubblePanel` 선택지 행·세로 열, `ui/JournalTab.Stamps.cs`(스탬프 뷰), `ResourceTab` 누적 기록, `Main.DevCompanion.cs`(`todo-input` 스모크, `--dev-ui`, `--dev-screen`).
- **데이터**: `game/data/milestones.json`(14종, 에피소드 `[초안]`), `girl_chat.json` 선택지 샘플 2건(`[초안]`).
- **선행 분할**: `Main.ControlUi.cs` 881줄 → 462줄(`Main.ControlUiLayout.cs`, `Main.SoundPanelUi.cs`로 이동, 동작 변경 없음). `Main.Menus.cs` 786줄·`Main.DevShot.cs` 780줄로 800줄 미만이라 분할하지 않았다.

### 13.2 설계와 다르게 한 점

| 항목 | 설계 | 구현 | 이유 |
|---|---|---|---|
| 연료 초과분 | 8.2절 "v2→v3 최초 마이그레이션 시" 이관 | 버전 조건 없이 복원 때마다 `FuelTank > 용량`이면 초과분을 `SurplusFuel`로 이관 | 기존 `TrainSimulation.RestoreFrom`은 `Math.Clamp(FuelTank, 0, TankCapacity)`로 **초과분을 버렸다**. 단위 ② `TankHours` 축소 뒤 v3 세이브를 다시 읽어도 손실이 없도록 조건을 뺐다. `TankHours`는 바꾸지 않았다. |
| `real_time` 하늘 모드 | 8.2절 `"real_time"→"game_cycle"` 매핑 | 매핑하되 단위 ①에서는 `game_cycle`도 지금처럼 현실 시계로 순환(`IsCyclingSkyMode`) | 90분 자체 주기는 단위 ② 범위. 매핑만 하고 동작을 바꾸지 않으려고 기존 메뉴 토글을 `game_cycle`도 켜짐으로 읽게 했다. |
| 신규 열거형 필드 | 1.4절 기존 열거형 동결 | 신규 `StallReason`·`PendingTunedWeather`(`WeatherKind?`)는 모르는 값을 기본값/`null`로 읽는 `LenientEnumConverter`, `TunedWeatherKind`는 문자열 | 단위 ④가 `WeatherKind`에 멤버를 더해도 v3 실행 파일이 그 세이브를 손상 격리하지 않게. 기존 열거형에는 멤버를 추가하지 않았다. |
| 선택지 알림 게이트 | 1.2절 표 "해금 후 전체 개방" vs #16 "`GirlStates`로 단일화" | 데이터의 `girlStates`로만 제어(샘플 1은 기쁨 전 상태, 샘플 2는 `joy_unlocked`) | 5.4절·#16 쪽이 더 구체적이고 `AllowBeforeJoy`를 두지 않는다고 명시. |
| 일지 배지 합산 | 7.2절 "미확인 스탬프를 `JournalTab` 알림 배지에 합산" | 확장 뷰 `일지 (N)` 탭 라벨·점과 최소화·중간 뷰 알림 수에 합산. 일반 바 HUD의 "놓친 대사" 배지에는 넣지 않음 | 일반 바 배지 문구가 "놓친 대사"라 스탬프를 세면 뜻이 틀린다. 획득 순간에는 상태 토스트로 알린다. |
| 우측 슬롯 배타 | 6.4절 "새 팝업이 기존 팝업을 닫는다" | 메모 **입력 중**에 자동으로 열린 말풍선(집중 완료 등)은 메모가 슬롯을 지키고 말풍선을 닫는다(스토리 대화는 대기열·배지 유지) | 자동 말풍선이 타이핑 중인 입력칸을 닫으면 한글 조합이 날아간다. |
| 메모 완료 표시 | 체크박스 | `○`/`✓` 글꼴 기호 토글 버튼(`FocusMode=None`) | 공용 테마에 `CheckBox` 아이콘이 없어 캡처에서 보이지 않았다. |
| 자원 탭 스크롤 | 본문 또는 하단 패널에 `ScrollContainer` | 본문 전체(`BgPanel/BodyScroll/RootVBox`)를 감쌈 | 720p·125%에서 하단 기록 패널이 확장 창 밖으로 밀려 잘렸다. 1080p에서는 스크롤이 생기지 않는다. |
| 대화 버튼 이모지 | 5.4절 도트 아이콘 + 알림 점 | 확장 헤더 좁은 폭의 `💬`를 `art_girl_clockwork` 도트 아이콘으로 교체. 일반 바·외부 뷰 버튼은 글자 뒤 `●` | 외부 뷰 `[💬 대화]`의 기존 이모지는 단위 ① 범위 밖이라 그대로 두었다. |

### 13.3 API 확인 결과 (Godot 4.7.2, `GodotSharp.xml`)
- `LineEdit.ApplyIme()`, `CancelIme()`, `HasImeText()`, `EditingToggled` 신호, `Edit(bool)`, `Unedit()`, `IsEditing()`, `KeepEditingOnTextSubmit`, `ContextMenuEnabled`, `EmojiMenuEnabled`, `VirtualKeyboardEnabled`가 모두 있다. 그래서 5.2절의 Win32 `ImmNotifyIME` 폴백은 만들지 않았다. (Godot MCP `class-info`는 `Resource file not found: res://`로 실패해 문서 XML로 확인했다.)
- Win32: `IsWindow`를 `Native`에 추가하고 `WindowStyles.SetForeground`, `IsValidForegroundTarget`(`IsWindow && IsWindowVisible`)을 더했다. 확장 스타일·`FixedCanvasPolicy`는 건드리지 않는다.

### 13.4 검증 요약
- `todo-input` 스모크: 첫 진입에서 `SetForegroundWindow` 성공 → 입력 종료 후 직전 창으로 복귀(`restoredToPrev=True`). 두 번째 이후 진입은 사용자 입력 없이 포그라운드를 다시 요청해 Windows 포그라운드 잠금으로 거부되며(`second:False`), 이때도 유예 0.25초 안에 Esc·뷰 전환 종료가 정상 동작하고 확장 스타일·`WS_EX_TRANSPARENT`가 그대로임을 확인했다. 실제 사용에서는 사용자가 입력칸을 클릭한 직후라 허용될 것으로 본다(실기 확인 항목).
- 캡처: 1080p·720p × 100%·125%(`--dev-screen`으로 흉내) × 메모 일반 바/확장, 선택지 말풍선, 알림 점, 스탬프 뷰, 누적 기록 24장. 720p·125% 일반 바에서 선택지는 우측 세로 열로, 메모 팝업은 `[완료 비우기]`를 머리줄로 올린 낮은 배치로 바뀐다.

### 13.5 남은 오너 실기 확인
1. 한글 IME 마지막 음절: 입력칸에 "메모 테스트"를 조합 중인 채로 Enter·`[추가]`·바깥 클릭 → 마지막 음절 보존(Enter·`[추가]`) 또는 입력 종료 후 직전 앱 포커스 복귀.
2. 입력칸 클릭 시 실제로 키 입력이 들어오는지(포그라운드 전환 허용), 다른 앱 클릭 시 즉시 입력 종료.
3. 고정 캔버스 일반 바 위쪽 투명 여백 클릭이 바깥 앱으로 그대로 전달되는지(입력 중에도 투과 규칙 불변).
4. 실제 720p·125% 모니터에서 메모 팝업·선택지 세로 열·스탬프 뷰·자원 탭 스크롤 표시.
5. 메모·대화 알림용 전용 도트 아이콘(지금은 `mat_joy_letter`·`art_girl_clockwork` 임시 사용) 제작은 Gemini 작업으로 남긴다.

### 13.6 대사 데이터 형식 보충 (코디네이터 지시 2026-12-09)
실제 대사는 Gemini가 따로 쓰고 병합 뒤 메인 에이전트가 `game/data`에 옮긴다. 단위 ①은 형식을 받을 수 있게만 했다.
- **`milestones.json` 해금 전 말투판**: 항목에 선택 필드 `episodeBeforeJoy`(대사 줄 목록)를 둔다. 기존 `episode`는 해금 후 말투판이다. 일지 스탬프 상세는 `CompanionGate.IsUnlocked`가 false이고 `episodeBeforeJoy`가 있으면 그것을, 아니면 `episode`를 보여 준다(`MilestoneDef.EpisodeFor`). 저장 스키마(`UnlockedMilestones`)는 바꾸지 않았다. 검증: core 게이트 항목에만 허용, 있으면 3~6줄(빈 목록도 거부), 화자는 `girl`·`scientist`만, mood는 girl `neutral`·`smile`, scientist `warm`·`cynical`(생략 불가). 지금 넣은 마일스톤 `title`은 견본이며 Gemini가 다시 제안한다.
- **선택지 `suggestedAction` 허용 토큰**: `null`, `complete_task`(묶어 둔 메모 완료, `requiresTodoTask=true` 대화에서만), `start_focus`(집중 주행 시작)만 허용하고 그 밖의 값은 `GirlChatCatalog.Validate`에서 막는다. 처음 구현했던 `open_todo`(메모 팝업 열기)는 동작 연결과 함께 뺐고, 샘플 대화 `prompt_rest_check`의 해당 선택지는 `start_focus` 견본(`[초안]`)으로 바꿨다. 두 토큰의 동작은 연결돼 있다(`Main.ChatPrompt.cs`).

---

## 14. 단위 ① 대사 작성 및 Claude 교차 검토 17회차 (2026-12-09)

- **작성**: Gemini(`gemini-4-neon-medium`, Orca Antigravity 워커) — 선택지 일상 대화 12개(메모 연동 6·일반 6, 해금 전/후 각 6), 승차권 스탬프 14종의 `title`·`stampText`·에피소드(core 9종은 `episodeBeforeJoy` 포함). 지시문 `.checks/gemini-companion-v2-dialogue-prompt.md`, 원본 [dialogue_draft.json](ai-log/assets/companion-v2-dialogue/dialogue_draft.json), 작성 메모 [notes.md](ai-log/assets/companion-v2-dialogue/notes.md).
- **교차 검토**: Claude Opus(읽기 전용 서브 에이전트) — 29건(높음 4·중간 13·낮음 12), 불확실 6건. 보고서 [claude_review.md](ai-log/assets/companion-v2-dialogue/claude_review.md).
- **반영본**: [dialogue_final.json](ai-log/assets/companion-v2-dialogue/dialogue_final.json) → `game/data/girl_chat.json`(견본 `prompt_todo_progress`·`prompt_rest_check` 삭제 후 12개 추가), `game/data/milestones.json`(조건 필드는 그대로, 제목·소개·에피소드 교체). `[초안]` 0건, `{task}`에 28자를 넣어도 가장 긴 줄 57자.

### 14.1 반영표

| # | 심각도 | 지적 요지 | 처리 | 이유·위치 |
|---|---|---|---|---|
| 1 | 높음 | 「거의 다 왔어」에 `start_focus`가 붙어 누르면 타이머가 켜짐 | 반영 | `suggestedAction: null`, 답 "마무리하시면 완료 표시는 제가 할게요" (`chat_todo_progress_joy`) |
| 2 | 높음 | 노선도 대화가 없는 속도 선택 기능을 묻고, 「이대로 쭉 달리자」가 타이머를 켬 | 반영 | 작업 흐름을 묻게 바꾸고 문구 「그래, 집중해 볼게」·「구경하며 쉴래」 (`chat_daily_route_before`) |
| 3 | 높음 | 오르골은 실제 BGM 주크박스인데 대화 선택이 재생·정지를 안 함 | 반영 | 소재를 공방 벽시계로 교체, id `chat_daily_wallclock_joy` |
| 4 | 높음 | `focus_30` "서른 개의 스탬프" — 스탬프는 14종 | 반영 | "서른 번 달린 길이 승차권 한 칸에 다 담겼네요." |
| 5 | 중간 | 집중 중에도 알림 대화가 대기해 `start_focus`가 헛돎 | 반영(코드) | `Main.ChatPrompt.cs`: 집중·휴식 중에는 알림 대화 대기 정지, 이미 대기한 알림에서 고르면 "이미 집중 주행 중입니다." 토스트 |
| 6 | 중간 | 주행 묘사 대사에 `motionStates` 없음 | 반영 | 선로·내리막 대화 2개에 `["running"]`, 창문 대화는 정차 중에도 맞게 "바깥 바람"으로 |
| 7 | 중간 | "꽤 오래 메모에 남아 있네요"가 1분 된 메모에도 나오고 재촉으로 읽힘 | 반영 | "선생님, {task\|은/는} 좀 어떠세요?" |
| 8 | 중간 | `complete_task` 답이 "지워 둘게요"·"정리"·"도장" — 실제는 완료 표시만 | 반영 | 세 곳 모두 "완료로 표시" |
| 9 | 중간 | "{task\|과/와} 집중 주행"이 나열로 읽힘 | 반영 | 두 줄로 나눠 "{task\|을/를} 붙잡고 집중 주행 한 구간 어떠세요?" |
| 10 | 중간 | "손보실", "다녀오세요"가 메모 내용을 짐작 | 반영 | "하실 건가요?", "편하게 시작하세요" |
| 11 | 중간 | 과학자가 자기 선택을 남의 판단처럼 칭찬 | 반영 | "도면이 흩어지면 나만 아는 정리법이 무너지거든." |
| 12 | 중간 | 과학자가 자기 선택을 "쓸데없는 장식"이라 깎아내림 | 반영 | "창틀에 하나쯤 있어도 나쁘진 않겠지. 바람에 날리지 않게만 해." |
| 13 | 중간 | 「집중할 때 같이 듣자」가 나중 일로 읽히는데 즉시 시작 | 반영 | #3 교체와 함께 「감아 두고 집중할게」 |
| 14 | 중간 | 과학자가 "뿌듯해 보이는군"으로 소녀 감정을 이름으로 부름 | 반영 | "목소리가 한 톤 올라갔군." |
| 15 | 중간 | "첫 번째 스탬프", "다섯 번째 스탬프" 순번이 실제와 다를 수 있음 | 반영 | "첫 집중 주행 스탬프", "다섯 번 완주 스탬프" |
| 16 | 중간 | `keys_10k`가 1천 타 잡담(`amb_keys_girl`)과 같은 문장 | 반영 | "만 번이라니, 선로 이음매를 지나온 횟수보다 많을지도 몰라요." |
| 17 | 중간 | 물·기지개 권유가 오후 대사 3곳과 겹침 | 반영 | 소재를 탁상 풍향계로 교체, id `chat_daily_windvane_joy` |
| 18 | 낮음 | 사물 존대("되셨어요"), 메모를 보고 있었다고 단정, "벌써요?" 앞뒤 어긋남 | 반영 | "어디까지 하셨어요?", "궁금해서요. 재촉하는 건 아니에요.", "다 하셨어요?" |
| 19 | 낮음 | 기존 대사와 비슷("일하시는 동안 … 신나게 달려") | 반영 | "끝나면 제일 먼저 수고하셨다고 말씀드릴게요." |
| 20 | 낮음 | 기존 대사와 짜임 같음("어쩐지 …더라니. 고맙다") | 반영 | "도면 눈금이 이제야 제대로 보이는군. 고맙다." |
| 21 | 낮음 | "고가선 바람이 제법 선선" — `story_ch0` 상인 대사와 겹침 | 반영 | #6과 함께 "바깥 바람이 제법 선선하네요." |
| 22 | 낮음 | 과학자가 자기 일을 남 일처럼 짐작("해치웠나 보군") | 반영 | "손가락이 고생 좀 했군.", "나치고는 부지런했어." |
| 23 | 낮음 | 타자기·키보드 혼용, "쓰신 문장"이 글쓰기로 짐작 | 반영 | "타자 소리", "두드리신 수많은 박자" |
| 24 | 낮음 | "멈추지 않고 달릴 수 있었던" — 열차는 정차·연료 정지가 있음 | 반영 | "여기까지 힘차게 달려온 건" |
| 25 | 낮음 | "첫 번째 항목"이 목록 맨 위로 읽힘 | 반영 | "메모 하나가 처음으로 완료됐네요." |
| 26 | 낮음 | 조율기 설명에서 톱니 비용 누락, 냉각 정차가 없는 경우와 어긋남 | 반영 | "연료랑 톱니만 넉넉하면", "날씨 하나 바꾸는 데 이만큼 공이 드는 줄은 몰랐어요." |
| 27 | 낮음 | "즐거워지겠네요" — 「즐거움」은 GDD 5.3의 세 번째 감정 | 반영 | 지시문(rail 작성)이 "즐거움"을 허용한 오류였고 GDD가 기준이라 오너 결정 없이 고침: "창밖 보는 맛이 한결 좋아지겠네요!" |
| 28 | 낮음 | 의뢰 완료를 "방금 내리신 손님"으로 묘사, 의뢰를 받는 주체 어긋남 | 반영 | "부탁을 들어 드린 손님", "다섯 분의 부탁을 들어 드렸어요", "다 받을 생각은 없다" |
| 29 | 낮음 | 엽서 9종을 모아도 비를 봤다는 보장 없음 | 반영 | "별똥별 내리던 밤도 다 함께 봤네요." |
| 불확실 1 | — | 집중 중에도 자율 잡담이 나옴(`AmbientChatterScheduler`는 집중 상태를 보지 않음) | 반영(대사) | "방해 안 하고 조용히 있을게요" 약속을 "열차는 제가 볼게요"로. 잡담 정지는 1차 설계 범위라 바꾸지 않음 |
| 불확실 2 | — | v2 이전 타자 기록은 누적 통계로 넘어오지 않음(오늘 `DailyStats`로만 시드) | 반영(대사) | `keys_150k` 해금 전 "처음 공방을 나설 때부터" → "그동안 들려온 소리가 전부 여기 쌓였네요." |
| 불확실 3~6 | — | 기존 엽서 조건, 스탬프 재감상 시 말투판, `postcards_all` 감상 정도, 견본 중복 | 미반영(확인만) | 3·5는 #29·톤 판단(오너)으로 정리, 4는 "방금" 표현을 #28에서 제거, 6은 견본 2개 삭제로 해소 |

### 14.2 함께 바꾼 것
- `MilestoneDef.StampText`(선택) 추가: 스탬프 상세에 조건 설명(`description`) 아래 한 줄 소개로 표시한다. 카드 툴팁은 계속 조건 설명을 쓴다(제목이 「익숙한 보폭」처럼 바뀌어도 무엇을 세는지 알 수 있게).
- 스탬프 카드의 새 표시를 `NEW` → `●`: 10자 제목에서 `NEW`가 "NE"로 잘렸다(1080p 캡처). 도감 탭과 같은 점 표기.
- `Main.DevCompanion.cs`의 `--dev-ui=choice` 견본 id를 `chat_todo_progress_before`로 교체.
- 교체한 두 대화(#3 벽시계, #17 풍향계)는 검토 지적을 받아 메인 에이전트(Claude)가 새 소재로 다시 쓴 것이라 오너 톤 확인 대상이다.

## 15. 단위 ② 구현 결과 및 Gemini 교차 검토 11회차 (2026-12-09)

### 15.1 구현 범위와 커밋
- 워커 브랜치 `tunde02/companion-v2-unit2` 3커밋(`20fd1a4` 코어, `de1354e` 오디오·UI·임시 WAV 4종, `a19579b` 시뮬레이터·GDD·구현 보고서·캡처 6장)을 `main`에 `--no-ff` 병합(`5c78ec6`)하고, Gemini 교차 검토 11회차 지적 3건 수정(`399cc39`)까지 마쳤다.
- **코어·경제·기상 조율기**: `TankHours` 8→2h, `MinStallSeconds` 180초, `RestartFromStall` 단일 경로 통합, 기상 조율기 기본 3종(`LightRain` 20·`Fireflies` 25·`MeteorShower` 30톱니; 정비 10톱니 + 탱크 80% + 60초 예열 → 냉각 정차 `StallReason.WeatherTuner`·`WeatherTunerStalled` 분리), `weather_1` 스탬프 개방(스탬프 총 10종 개방).
- **90분 하루 주기·포모도로·5채널 ASMR**: `SkyModeGameCycle` 기본 승격(5,400초 하루), 포모도로 5분 블록 점진 보상(0구간 포함·95% 실경과 검증·세션 시작 길이 고정·`RefillFuelClamped` 초과 매각 차단), ASMR 5채널(`Rail`/`Rain`/`Firebox`/`Clocktower`/`NightWind`, `AUD-21~24`)·`SoundPanel` `ScrollContainer` 높이 클램프·`EmotionTunerCard` `[감정 조율 | 기상 조율]` 탭 통합.

### 15.2 설계 대비 보완·정정과 경제 시뮬레이터 실측
- **포모도로 수식 정정**: 4절 본문의 `b*(b+1)/30` 오기는 표·"25분 1회 = 5분×5회의 2배" 설명과 맞지 않아 표 기준(`b = 1..5`일 때 금화분 `0.375*b*(b+3)` = `1.5, 3.75, 6.75, 10.5, 15.0`·연료 `0.00625*b*(b+3)` = `2.5%..25%`, `b = 6..10` 선형 `+3.0분`/`+5%`, 50분 상한)으로 구현했다(`FocusRewardCalculator`).
- **비배속 델타·예열 확정 시점 분리**: `SessionFrameGuard`에 `AppliedWallDeltaSeconds`를 추가해 20~40배속 실행(`run.cmd fast`/`story`)에서도 포모도로 95% 판정과 90분 하루 주기가 왜곡되지 않게 했다. 예열(`OverloadRemainingSeconds`)은 `CaptureSnapshot`에서는 그대로 보존해 5초 자동 저장·테스트 왕복을 지키고, `EnterOffline`(앱 재시작 `LoadAndSettle` 포함)과 `Main.Quit` 직전(`FinalizePendingWeatherTunerForOffline`)에만 즉시 확정하도록 나눴다.
- **경제 시뮬레이터 실측 (`python -X utf8 tools/economy_sim.py --companion`)**:
  - 평균·최저가, 탱크 2시간·최소 정차 3분 기준: 기본 `사랑 99.2h` / 포모도로만 `99.2h`(조율 0회) / +조율 1회/일 `100.0h`(17회·190톱니·7,805연료·51분 정차) / +2회/일 `100.9h`(34회·360톱니·15,763연료·102분 정차) / +3회/일 `101.7h`(51회·530톱니·23,726연료·153분 정차).
  - 0구간 유지 재가동 주기(1회 조율 → 80% 회복): 효율 구매 `1.0~1.5h` · 최저가 구매 `0.2~0.9h` · 냉각 정차 `3~8분`. 이유: 연료실이 계속 업그레이드되면서 연료 여유가 늘기 때문이며, 지시서·설계의 초기 추정(`~8h`)과 달라 오너 체감 확인(GDD 4.4.10 열린 질문 포함) 대상으로 남긴다.

### 15.3 Gemini 교차 검토 11회차 지적 (3건 전부 반영, `399cc39`)
- **#1 (높음) — 720p·125% 기상 탭 `[톱니 판매]` 버튼 가림**: `weather-tuner_720p_125.png`에서 `EmotionTunerCard.LayoutCard`가 `minSz.Y > maxCardH`여도 그대로 높이를 키워 하단 액션 바를 가렸다. 이유: `_weatherBox`에 스크롤 컨테이너가 없고 `cardH` 상한 클램프가 없었기 때문이다. 중복 제목(`_weatherTitle`)을 없애고 `_weatherBox`를 `_weatherScroll`(`ScrollContainer`)로 감싸 `availScrollH`를 계산(부족 시 `_weatherHint` 숨김·`cardH <= maxCardH` 클램프)한 뒤 `weather-tuner_1080p_100.png`·`weather-tuner_720p_125.png` 재캡처에서 겹침 해소를 육안 확인했다.
- **#2 (중간) — 포모도로 완료 미등록 효과음·`연료 +0` 문구**: `Main.Narrative.cs`의 `"station_arrive"`(미등록 키)를 `"station_bell"`로 바꾸고, `Coins >= 0.5`·`FuelAdded >= 0.5` 분기를 두어 연료 탱크 만충 시 `연료 +0` / `연료 0을 실었어요`가 나오지 않게 고쳤다.
- **#3 (낮음) — 설계서 절 번호 오기**: `SoundPanel.AsmrMixer.cs:9`, `AudioController.AsmrLayers.cs:10`, `docs/AUDIO_SFX_CHECKLIST.md:43`의 `COMPANION_V2_TECH 3절` 표기를 `2.4절`로 정정했다.

### 15.4 검증 결과 및 남은 오너 실기
- 수정 후 `.\tools\run_checks.ps1` 5줄 PASS(`.checks/checks-20261209-202031.log` — ① 데이터 **17/17** + ② 시뮬레이션 **494/494** = **511**, 게임 빌드 경고 0, KeyProbe `--selftest` PASS, 경제 시뮬레이터 = `tools/economy_sim.expected.txt`).
- `.\tools\run_checks.ps1 -Tier godot` PASS(`.checks/checks-20261209-202052.log` — 게임 빌드 경고 0, Godot 스모크 **6/6** PASS).
- **남은 오너 실기 (`owner-check`)**: ① 임시 환경음 3종(`asmr_firebox_loop.wav`, `asmr_clocktower_loop.wav`, `asmr_night_wind_loop.wav`)·냉각 정차음(`sfx_weather_tuner_cool.wav`) 음질과 루프 이음새 청취, ② 720p·125% 기상 조율 탭 스크롤·사운드 믹서 조작감, ③ 60초 예열 → 냉각 정차·해제 체감, ④ 90분 하루 주기 색온도 흐름, ⑤ 0구간 재가동 주기(`1~1.5h` vs `~8h` 의도) 확인.

## 16. 단위 ③ 구현 결과 · Claude 대사 교차 검토 18회차 · Gemini 구현 검토 12회차 (2026-12-09)

### 16.1 구현 범위와 커밋
- 워커 브랜치 `tunde02/companion-v2-unit3` 3커밋(`9fc5224` 코어, `e083470` UI, `7bcd6c5` 데이터·테스트·보고서)을 `main`에 `--no-ff` 병합(`ee40b64`)한 뒤, 정식 12종 대사 확정 및 Gemini 교차 검토 12회차 수정(`32c0497`)까지 마쳤다.
- **코어·카탈로그·스탬프**: `QuestModels.cs`, `PassengerQuestCatalog.cs`, `PassengerQuestEngine.cs`, `GameSession.Quest.cs` 추가 및 `LifetimeStatsTracker.cs`·`TrainSimulation.WeatherTuner.cs`·`GameSession.WeatherTuner.cs` 연동. 5유형(`Keystrokes`·`FocusSession`·`DeliverResource`·`ListenStory`·`WitnessWeather`), `D-V2-1` A안(진행 목록 무제한·동종 선두 1건 누적), `DeliverResource` 연료 보상 금지(`CoinsMinutes == 0 && FuelRatio == 0`), `MilestoneCatalog.cs` `GateQuest`(`quest_1`·`quest_5` 개방 → 스탬프 총 **12/14** 개방).
- **UI·4슬롯 도킹·3뷰 배지·이야기 완독**: `QuestPopupPanel.tscn`/`.cs`(카드 정렬 `완료 가능 → 제안 → 진행 중`, 좁은 높이 `< 220dp` 설명 툴팁 접힘, 4종 툴팁/안내), `Main.Quest.cs` + `Main.Todo.cs`(`ComputeRightDockLayout` 공용화·4슬롯 상호 배타 중재), 3뷰 배지(`ExpandedShell`·`MediumOverlay`·`MiniTabPanel`), `DialogueBubble` `CasualSourceId` 기반 `[승객 의뢰]` 태그·완독 판정(`Main.Narrative.cs`·`DialogueBubblePanel.cs`), `Main.DevCompanion.cs` `--dev-ui=quest-popup|quest-popup-expanded|quest-story|quest-medium|quest-mini` 추가.

### 16.2 설계 대비 보완·스스로 정한 사항
- **비납품 동종 선두 키 세분화**: `WitnessWeather`는 서로 다른 기상 의뢰(예: 여우비·반딧불·별똥별)가 서로를 막지 않도록 `(QuestKind, WeatherKind)`별로 선두를 판정한다.
- **포커스 의뢰 판정**: 집중 의뢰(`FocusSession`)는 5분 이상 세션과 95% 실경과 검증을 통과해야 진행으로 인정한다.
- **UI 통일 및 800줄 상한**: 여는 버튼 표기는 메모 버튼과 통일해 대괄호 없이(`의뢰 N ●`) 두었고, `Main.Menus.cs`는 3줄만 추가해 789줄(상한 800줄 이내)을 유지했다.

### 16.3 Claude 대사 교차 검토 18회차 (`claude_review.md`) 및 정식 12종 확정
- Gemini가 작성한 정식 초안 `docs/ai-log/assets/companion-v2-unit3-dialogue/quests_draft.json` 12종을 Claude Opus 5.5 high 읽기 전용 워커(`ctx_8859c67b458a`)가 `COMPANION_V2_TECH`·`GDD 5.3`·`story_ch0`·`milestones`·`girl_chat`·`EconomyRules`와 대조해 **14건(높음 1 · 중간 7 · 낮음 6)**을 보고했고, 14건 전부 반영해 `quests_final.json` → `game/data/passenger_quests.json`으로 확정했다(`[초안]` 0건).
- **높음 1건**: `TankCapacity = 120 * LoadMultiplier`가 객차 하중에 비례해 선실 1칸만 늘어도(`L = 1.04`) 탱크 용량이 124.8이 되면서 `fuelRatio: 0.10`의 연료 가치가 32.45코인으로 올라 부등식(`maxRewardCoins < minDeliverCoins`)이 깨졌다. 이를 근거로 카탈로그(`PassengerQuestCatalog`)·워커 보충 지시(`ctx_7578c7513330`)·정식 데이터(`q_deliver_fuel_gears`/`q_deliver_fuel_coins` 고정 금화 교체)에서 납품 의뢰 연료 보상을 원천 금지했다.
- **중간 7건·낮음 6건**: 식자공 연료 비율(15%→25%, GDD 6.3절 20~40%)·이중 보상 정리, 길버트/오토 말씨 통일, 3~6구간 모순 지명("고가선")·해금 후 종탑 광장 전제 수정, `ListenStory` 3인칭 설명→화자 대사 통일, 질문/답변 호응 맞춤, 길이/부등식 여유(0.2)·문장 59자 다듬기까지 모두 반영해 `total=12 errs=0`을 확인했다.

### 16.4 Gemini 교차 검토 12회차 (3건 전부 반영, `32c0497`)
- **#1 (중간) — 일반 바(`NormalBar`) 팝업 뒤 여는 버튼 비침**: `quest-popup_1080p_100.png`·`quest-popup_720p_125.png`에서 팝업(`y=6dp`)이 여는 버튼(`y=10dp`)을 덮어 반투명 헤더 뒤로 버튼 글자가 비쳤다. `Main.Todo.cs` `ComputeRightDockLayout`에서 `_state == DockState.Docked`일 때 우측 도킹 팝업(`_todoPanel`·`_questPanel`·`_soundPanel`) 중 하나라도 열리면 `showOpenButton`을 끄도록 고치고 6장을 재캡처해 해소를 확인했다.
- **#2 (중간) — 완료 토스트 소액 금화 `금화 +0` · 만충 시 연료 보상 생략**: `Main.Quest.cs` `OnQuestCompleted`에서 `Coins > 0`가 소수점에서 `금화 +0`으로 출력되고 `FuelRatio > 0`인데 탱크가 가득 차면 연료 문구가 빠지던 점을 `Coins >= 0.5` (`:N0`), `FuelAdded >= 0.05` else `FuelRatio > 0` → `"연료 탱크 가득"`, `Gears >= 0.05` 분기로 보완했다.
- **#3 (낮음) — `MediumOverlay._ExitTree` 스타일 해제 누락**: `_questBadgeStyle`·`_questBadgeHoverStyle` `Dispose()`와 `null` 초기화를 추가했다.

### 16.5 검증 결과 및 남은 오너 실기·열린 의문
- 수정 후 `.\tools\run_checks.ps1` 5줄 PASS(`.checks/checks-20261209-211155.log` — ① 데이터 **19/19** + ② 시뮬레이션 **518/518** (`PassengerQuestTests` 26건 포함, `MilestoneTests` 스탬프 12종) = **537**, 게임 빌드 경고 0, KeyProbe `--selftest` PASS, 경제 시뮬레이터 = `tools/economy_sim.expected.txt`).
- `.\tools\run_checks.ps1 -Tier godot` PASS(`.checks/checks-20261209-211210.log` — 게임 빌드 경고 0, Godot 스모크 **6/6** PASS).
- **남은 오너 실기(`owner-check`) 및 열린 의문**: ① 실제 마우스 조작(수락·거절·완료, 3뷰 배지 클릭, 접힌 카드 툴팁)과 이야기 4줄 완독 → 완료 토스트 흐름, ② 실제 720p 모니터 가독성, ③ *(열린 의문)* 같은 유형 대기 의뢰(`Active` 2번째 이후)의 기한도 흐르게 둘지 일시정지할지, ④ *(열린 의문)* 확장 5탭(차량 내부 등)에서는 기상 감상 시간(`WitnessWeather`) 누적을 멈추는 현재 방식이 맞는지.

## 17. 단위 ④ 구현 결과 · Claude 대사 교차 검토 19회차 · Gemini 구현 검토 13회차 (2026-12-09)

### 17.1 구현 범위와 커밋
- 워커 브랜치 `tunde02/companion-v2-unit4` 4커밋(`3d4011e` pixelfx, `742023c` Core·데이터·테스트, `aacff7e` 게임·UI, `3024bb5` 보고서·캡처)을 `main`에 `--no-ff` 병합(`32a0b88`)하고, 정식 대사 확정·Gemini 13회차 수정(`3c00b72`)과 테스트 갱신(`6bda600`)까지 마쳤다(이로써 동반자 v2 4개 단위 전체 완료).
- **`pixelfx` 신규 4종 + 변종 7시트 (`tools/pixelfx/`)**: `frost-snow-tile.js`(256×160·15fps), `steam-mist-band.js`(256×96·12fps), `sunshower-tile.js`(256×160·15fps), `ether-aurora.js`(320×112·12fps)를 각 3회 이상 Look/Judge/Fix와 `fx.mjs check` 4/4 통과로 제작하고, `fx.mjs sheets` 필터 굽기로 `airship_gold`, `airship_small_gold`, `sunset_bird_frost`, `firework_ether_a/b`, `express_loco_midnight`, `express_coach_midnight`까지 총 **28시트**(`RareFxSheets.All`)를 등록했다(기존 17종 34파일 sha1 불변).
- **코어·스탬프 14/14**: `WeatherKind` 3종 추가(기존 값 불변) 및 `WeatherDirector` 자연 분포·`IsRainAudioActive`(가랑비+여우비), `WeatherTunerCatalog` 6모듈(20/25/30/40/45/50톱니), `WeatherFxLayout` 3기상, `PostcardCatalog` 9종(`AllowedWeathers`/`RequiredTrackId`/`Matches`), `SightingFxLayout` 변종 4종+오로라 3장, `RareSightingDirector`(`SightingUpdateContext`·미수집 변종 85%·`OnPlayerWeatherTuned` 에지 300~720초·`MarkTunedWeatherRestored`), `SightingScriptCatalog` + `game/data/sighting_scripts.json` 9종, `MilestoneCatalog.OpenFeatureGates` `GateVariant` 개방 → **14/14** 스탬프 전체 개방.
- **게임·UI**: `Main.WeatherTuner.cs`(`TryPlaySightingObservationScript`), `Main.cs`·`Main.Input.cs` 연동, `DialogueBubblePanel.cs`(`SightingScriptSourcePrefix = "sighting:"`, `[관찰]` 태그), `CodexTab.cs`(749줄 — 미수집 단서 2줄+툴팁, 엽서 상세 `[첫 목격 관찰 기록]`), `Main.DevCompanion.cs`·`Main.DevShot.cs`(767줄 — `--dev-weather`/`--dev-sighting`/`--dev-ui=codex-postcards|codex-postcard-detail|sighting-obs`).

### 17.2 설계 대비 보완·하단 바 휘도 실측
- **오로라 고도 식(`SightingFxLayout.AuroraAltArt`)**: 지시서의 `FitSkyAlt(..., -12, 28)`은 커튼 기준점이 밑단(위로 96도트)이라 일반 뷰(천장 78)에서 커튼이 창 위로 나가고 1080p 확대 뷰(천장 224)에서도 상단이 잘렸다. 일반·중간 뷰(`<=160`도트)는 `-46~-30` 띠로 내리고, 확대 뷰(`>=200`도트)는 `천장 - 104` 상한을 두어 커튼 전체가 창 안에 들게 선형 보간으로 연결했다.
- **에지 판정 기준**: 크로스페이드 중 상승 에지가 두 번 잡히지 않도록 `ActiveKind` 대신 `TunedKindForSave`를 `RareSightingDirector`에 전달하고, `NarrativeKind` 동결 계약(1.4절)대로 관찰 기록은 `ObservedSightingScriptIds` + `NarrativeKind.Ambient`로 처리했다.
- **하단 바 휘도 실측 (`report.md` 7절, 기준 `×1.05` 이하)**: `weather-frost` 평균 `33.2`(×1.013, 밝은 화소 `0.15%`), `weather-mist` `54.8`(×1.032, `0.61%`), `weather-sunshower` `53.2`(×1.002, `0.99%`), `sighting-aurora-normal` `34.4`(×1.043, `0.33%`) — 모두 눈부심 허용치 이내.

### 17.3 Claude 대사 교차 검토 19회차 (`claude_review.md`) 및 정식 확정
- Gemini가 작성한 `docs/ai-log/assets/companion-v2-unit4-dialogue/sighting_draft.json`(신규 엽서 5종 메타 + 관찰 대화 9종 36줄)을 Claude Opus 5.5 high 읽기 전용 워커(`ctx_b9cc87787ae3`)가 검토해 **13건(높음 0 · 중간 5 · 낮음 8)**을 보고했고, 전건 반영해 `sighting_final.json` → `game/data/sighting_scripts.json` 및 `PostcardCatalog.cs`로 확정했다(`[초안]` 0건, 최대 줄 길이 53자).
- 주요 반영: ① **(중간 5건)** `obs_express_pass_midnight`에서 가랑비 가능 조건인데 "밤안개" 단정 수정 및 남보라 차체를 "은빛 도장"으로 오기한 표현 정정, 심야 특급 `GirlNote`와 도감 관찰 대화 간 중복 해소, `clocktower_fireworks_ether` `GirlNote` 마무리 틀 중복 제거, 기존 `obs_clocktower_fireworks` 3줄째 `GirlComment` 비유 반복 및 "어두운 하늘" 단정 해소; ② **(낮음 8건)** 정차 중 주행 전제·에테르 불꽃 잔광·금빛 비행선 중복 수사·서리 백조 창문 전제·`unlockHint` 3종 동사 호응·기존 급행 `Summary` "황동빛"→"남색 차체에 황동 띠를 두른"(`#13`) 정정까지 모두 반영.

### 17.4 Gemini 구현·캡처 교차 검토 13회차 (3건 전부 반영, `3c00b72`)
- **#1 (중간) — 다른 조율 기상으로 전환 시 쿨다운 단축 누락**: 기존 조율 기상이 끝난 뒤(혹은 도중에) 다른 조율 기상을 걸어도 `_tunedEdgeConsumed`가 같아 `OnPlayerWeatherTuned`가 무시되던 문제를 `_consumedTunedKind` 추적으로 해결해, 동일 기상 유지는 무시하되 다른 기상 전환 시 1회 300~720초 단축이 작동하도록 고치고 테스트(`TunedEdge_DifferentWeatherShortensAgainButSameWeatherDoesNot`)를 추가했다.
- **#2 (중간) — 50% 자동 수집 관찰 대화가 열린 우측 팝업 강제 닫음**: `TryPlaySightingObservationScript(postcard, bool fromUserClick)`로 구분해 클릭 수집은 즉시 열되 자동 수집은 `_soundPanel`/`_todoPanel`/`_questPanel`이 열려 있으면 말풍선을 띄우지 않고 기록만 남기도록 보완했다(미사용 `now` 매개변수도 제거).
- **#3 (낮음) — 기상 조율기 6모듈 이름 중복 접미사·720p 잘림**: `EmotionTunerCard.Weather.cs`에서 ` · {m.WeatherName}` 중복을 빼고 `m.DisplayName`만 표기하면서 `Name`·`Btn`에 `TooltipText`(`"{DisplayName} — 기상: {WeatherName}"`)를 붙여 5장 재캡처(`weather-tuner-6` 720p/1080p, `codex-postcards/detail`, `sighting-obs`)로 해소를 확인했다.

### 17.5 검증 결과 및 남은 오너 실기·열린 의문
- `.\tools\run_checks.ps1` 5줄 PASS(`.checks/checks-20261209-230110.log` — ① 데이터 **20/20** + ② 시뮬레이션 **558/558** = **578**, 게임 빌드 경고 0, KeyProbe `--selftest` PASS, 경제 시뮬레이터 = `tools/economy_sim.expected.txt`).
- `.\tools\run_checks.ps1 -Tier godot` PASS(`.checks/checks-20261209-230122.log` — 게임 빌드 경고 0, Godot 스모크 **6/6** PASS).
- **남은 오너 실기(`owner-check`) 및 열린 의문**: ① 신규 pixelfx 4종 실시간 루프 이음매·재생 중 눈부심 확인, ② 여우비 빗소리·6종 조율기 스크롤·기상 전환 시 풍경 단축 체감·도감 9종 관찰 대화 톤, ③ *(열린 의문 1)* 일반 뷰(`NormalBar`)에서 오로라가 `SkyLayerFor`(`SkyFront`)라 시안 빛살 끝이 지붕선 위에 겹치는 현재 방식을 유지할지 여부, ④ *(열린 의문 2)* 심야·기본 급행열차가 플레이어 열차와 같은 레일 높이로 지나가 겹치는 기존 동작을 유지할지 여부.


---

## 18. 오너 실기 확인 결과 및 피드백 반영 (2026-12-21)

`docs/OWNER_CHECK_COMPANION_V2.md` 기준 오너 실기 확인 결과를 반영했다.

### 18.1 열린 항목 5건 오너 확정
- **열린-1** (기상 조율 0구간 1~1.5h 재가동 주기): **유지**
- **열린-2** (동종 대기 의뢰의 제한시간 그대로 흘림): **유지**
- **열린-3** (확장 5탭에서 기상 감상 누적 중지): **유지**
- **열린-4** (일반 바 오로라 `SkyFront` 지붕선 겹침): **유지**
- **열린-5** (심야·기본 급행열차 플레이어 열차 겹침): **유지**

### 18.2 항목별 실기 피드백 반영
1. **A1 — 간이 메모(To-Do) 6건 개선**:
   - 최대 개수 `TodoMemoStore.MaxItems` 5 → **10**개 상향 (`TodoPopupPanel.tscn`/`cs` 동적 표기, 테스트 갱신).
   - 경고문 표시/소멸 시 패널 높이 변동 제거(`StatusLabel` 노드 제거, `FooterRow/HintLabel` 자리 공유·컴팩트 모드 시 플레이스홀더 표시).
   - `Enter`/`[추가]` 후 직전 앱으로 포커스 복귀하지 않고 입력칸 커서 유지(`KeepEditingOnTextSubmit = true`, `KeepEditingAfterSubmit()`; `Esc`·`[닫기]`·바깥 클릭·앱 전환·뷰 전환 시 포그라운드 복귀 유지, `todo-input` Godot 스모크 갱신).
   - 확대 외부 뷰 메모 패널을 창 우측 상단(`10dp`, 우측 `6dp`)에 밀착 배치, 팝업 열림 시 여는 버튼 겹침 숨김.
   - 종합 패널(확장 5탭) 열림 시 오른쪽 바깥 공간이 240dp 이상이면 종합 패널 오른쪽에 따로 나란히 배치(좁은 720p 화면만 안쪽 폴백).
   - `Scroll/ListMargin` 우측 여백(`14dp`)을 추가해 세로 스크롤바와 `[×]` 삭제 버튼 겹침 해소.
2. **B4 — 90분 하루 주기 색온도(`--dev-fast` 배속 반영)**:
   - `AtmosphereDirector.AdvanceGameHours(currentHours, wallDeltaSeconds, speedScale)` 및 `GameSession.AdvanceGameTime(wallDeltaSeconds, speedScale = 1.0)` 추가, `Main.cs`에서 `_simSpeedScale` 전달(1배속 실플레이 하루 90분 불변, 20배속 시 4.5분 주기로 색온도 변화 관찰 가능).
3. **C1 — 승객 의뢰 팝업 하단 불이익 문구 제거**:
   - `QuestPopupPanel.tscn`의 `HintLabel`("거절·포기·기한 만료에 불이익은 없어요.") 제거.
4. **D1 — 황금 증기 안개 하늘 확장 & 비 이펙트 30fps 매끄러운 낙하**:
   - **황금 증기 안개**: 레일 위 띠(`steam_mist_band`)에 더해 하늘 전체 반투명 황금 연무 타일 `steam_mist_sky` (`tools/pixelfx/fx/rail/steam-mist-sky.js`, 알파 절제)를 추가해 총 29시트로 확장.
   - **비 이펙트 끊김 근본 해결**: `sunshower-tile.js`(기존 15fps·`v=220` → 프레임당 14.7도트 점프)와 `rain-tile.js`(기존 20fps·`v=210`), `rain-ground.js`를 **`duration: 2`초 · `fps: 30`**(60프레임)으로 재설계하고 모든 레이어에서 `v/30 <= len` 조건을 맞춰 끊김을 제거, `fx.mjs sheets`로 시트 재생성.
5. **D3 — 희귀 풍경(`sighting`) 뷰 전환 시 레일 기준 고정 고도**:
   - `SightingFxLayout`의 에테르 오로라(`AuroraCurtains` 52~64도트 고정)·불꽃놀이(62~74 / 155~215도트 고정) 및 `WeatherFxLayout`의 유성우(66~80 / 140~230도트 고정)를 창 천장(`SkyCeilingArt`) 연동에서 레일 기준 고정 고도로 변경 → 일반↔확대 뷰 전환 시 창을 따라 올라가는 현상 제거.
6. **D4 — 도감(CodexTab) UI 단순화**:
   - 하단 `HintBar` 완전 제거(클릭 시 `CardGrid` 높이 변동 제거).
   - 미수집 카드의 중복 `TooltipText` 및 클릭 토스트 제거(카드 본문 단서만 간결하게 표시), 수집 완료 엽서 카드의 중복 부제 제거.
7. **기준 밖 피드백 — 우클릭·트레이 메뉴 전면 심플화 및 일관화**:
   - `_viewMenu`, `_miniMenu`, `_trayMenu`의 뷰 전환 4종(`일반 뷰`/`확대 뷰`/`중간 뷰`/`최소화`)을 모두 **라디오 체크**로 통일.
   - 화면 버튼/탭과 중복되는 항목(대화·메모·의뢰·확장 5탭 개별 6종·정류장 머무르기/즉시 출발)을 걷어내고 최상위를 `[뷰 4종 라디오] / [집중 주행 › · 소리 · 설정 ›] / [[DEV] · 종료]` 4그룹으로 단순화.

### 18.3 추가 실기 피드백 반영 (2026-12-21 2차)
- **A4 (소녀 선택지 말풍선 · 승차권 스탬프)**: 오너 재확인 **OK**.
- **도감(`CodexTab`) 리스트·상세 힌트 구조 개편**:
  - 리스트 카드에서 `???`와 잘리는 힌트 텍스트를 제거하고, 미수집 항목도 **이름만** 깔끔하게 표시(`TextMuted` + 어두운 아이콘 실루엣).
  - 미수집 카드를 클릭하면 상세 화면(`DetailView`)을 열어 `"획득 힌트"` / `"목격 조건 힌트"` 전체를 잘림 없이 표시(`이전`/`다음` 탐색 및 `ESC` 닫기도 전체 항목 지원).
- **도트 한글 폰트(`Galmuri11`) 12px 정수 배수 정렬**:
  - 비안티앨리어싱 도트 폰트가 `10·11·13·14·15·16·18px` 등 비배수 크기에서 획이 깨져 보이던 문제를 해결하기 위해 `UiStyle.FontPx`/`SnapFontPx`를 **`12px` 네이티브 격자 정수 배수(`12px`, `24px`, `36px`…)**로 스냅하도록 변경하고, `ArtAssets.LoadUiTheme().DefaultFontSize = 12` 및 `Main.Menus.cs` 팝업 메뉴 폰트 크기도 통일.

### 18.4 추가 실기 피드백 반영 (2026-12-21 3차)
- **전체 UI 글자 크기 상향 (`Galmuri14`, 16px 네이티브 도트 폰트 도입)**:
  - `Galmuri-v2.40.4` 공식 릴리즈(OFL-1.1)의 `Galmuri14.ttf`(16px 네이티브 격자)를 `game/assets/fonts/Galmuri14.ttf`로 도입하고 `ArtAssets.UiFontPath`·`UiStyle.PixelFontNativePx = 16`(16, 32, 48px… 정수 배수 스냅)으로 전환해, 도트 깨짐 없이 전체 UI 글자 크기를 12px → **16px**로 키움.
- **소녀 대화 집중 선택지 시 포모도로 자동 시작 제거**:
  - `Main.ChatPrompt.cs` `OnDialogueChoiceSelected`에서 `start_focus` 자동 타이머 시작을 제거해 대화 중 임의로 포모도로 타이머가 켜지지 않도록 수정.
- **메모 `Enter`/`Esc` 안내 문구 제거**:
  - `TodoPopupPanel.tscn`/`cs`의 하단 기본 텍스트 `"Enter 추가 · Esc 입력 마침"` 제거(평소 빈 공간, 경고 시에만 상태 문구 표시).

### 18.5 검증 결과
- `.\tools\run_checks.ps1`: **5줄 PASS** (① 데이터 **20/20** + ② 시뮬레이션 **558/558** = **578**, 게임 빌드 경고 0, KeyProbe PASS, 경제 시뮬레이터 = 기준 출력)
- `.\tools\run_checks.ps1 -Tier godot`: **PASS** (Godot 실기 스모크 **6/6 PASS**)
