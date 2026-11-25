# Phase 3 기술 설계 — 첫 감정 「기쁨」 수직 슬라이스 (v0.3.1)

> GDD 7장 Phase 3의 구현 설계. Phase 1(단일 창 오버레이·전역 키보드 4그룹 버프)과 Phase 2(실시간 경제·운행 엔진, 외부 주행 뷰, 구역 상세 뷰) 위에, **오프닝(지하 벙커 출발) → 0구간(황혼의 구름 고가선) 사연 4개·첫 승무원 합류·중간 전조 → 공방 감정 조율 장치 → 첫 번째 감정 「기쁨」(작은 생일 파티) 해금**까지 완전한 1사이클을 올린다.
>
> 이 설계는 타 계열 모델(Claude Opus 5.5)의 교차 검토(H1~H3, M1~M9, L1~L14)와 오너 확정 결정 4건을 반영해 개정되었다(상세 기록은 7절).

---

## 1. 목표 및 단계 분할 (3A / 3B / 3C / 3D)

### 1.1 수직 슬라이스 범위

| 포함 (Phase 3) | 제외 (Phase 4 이후) |
|---|---|
| `DesktopRail.Core` Phase 3 API 확장(`SectionStops`, `MaxUnlockedSection`, `AdvanceSection`, 승무원 모델/`AddCrew`, `SpendGears`, `ApplyOffline`, `GameSession`, 단일 버전 `SaveGameSnapshot`) | 1~6구간(「호기심」~「사랑」) 및 숨겨진 「후회」 에필로그 서사 |
| 다장 확장 가능한 데이터 주도 스토리 엔진(`StoryEngine` in Core) + 외부 대본(`game/data/story_ch0.json` `[초안]`) | 확장 바이옴(강철 산업 협곡·에테르 부유 궤도 등) 렌더링 및 기차 스킨 |
| 강제 표시 오프닝/튜토리얼 컷신 + 알림형 컷신(클라이맥스 등), 비방해 말풍선, 놓친 대사 일지, 승무원 합류·구역 배치 UI | 장식품 상점·일반 승무원 구매 UI, 승객 회상 앨범 UI |
| 공방 감정 조율 장치 UI(28정차 사연 4 완료 즉시 조율, 톱니 120) + 「기쁨」(작은 생일 파티) 해금 연출 + 1구간 개통 처리 | 연료 자동 구매 설정 UI, 역 특산물 교역, 전체 화면 앱 자동 숨김 |
| `user://save.json` 원자적 저장·백업 복구 + 벽시계·잠금(60분 경계)·절전 오프라인 정산 + 3채널 오디오(ASMR/BGM/SFX) 뼈대 | 전체 120시간 경제 재보정, Export Release 메모리 120MB 최적화 |
| `.\run.cmd story` 빠른 체험 모드 (40배속 + 디버그 점프) | 도트 스프라이트 시트 최종 교체(캐릭터 v3 시안 확정 후 순차 교체) |

### 1.2 단계 분할 및 완료 기준

작업을 4단계로 나눈 이유: Core 로직·서사 UI·해금 연출·영속화/오디오를 한 번에 묶으면 변경 범위가 커져 검증과 교차 검토가 어려워진다. Core(3A)를 먼저 xUnit으로 잠근 뒤 UI(3B·3C)와 영속화/오디오(3D)를 계약 위에 순서대로 얹는다.

| 단계 | 책임 범위 | 주요 산출물 | 완료 기준 (Definition of Done) |
|---|---|---|---|
| **Phase 3A** | Core API 확장 + `GameSession` 파사드 + 다장 `StoryEngine` + 0구간 `[초안]` JSON + 단위/통합 테스트 | `src/DesktopRail.Core/` 확장(`EconomyRules`, `TrainSimulation`, `CrewMember`, `Snapshots`, `SnapshotJson`, `GameSession`, `Story/*`), `game/data/story_ch0.json`, `tests/DesktopRail.Core.Tests/` | 기존 54개 xUnit 테스트 무수정 통과 + Phase 3A 신규 테스트 전량 통과 + 실제 `story_ch0.json` 무결성·0구간 완주·대본 변경 복원 테스트 통과 + `dotnet build game/DesktopRail.Game.csproj` 경고 0·오류 0 |
| **Phase 3B** | 서사 UI(강제 오프닝/튜토리얼 컷신, 알림 배지 컷신, 비방해 말풍선), 확장 뷰 4탭(`구역 상세 \| 외부 주행 \| 일지 \| 승무원`), `InteriorView` 승무원 표시 | `game/CutsceneOverlay.cs`, `game/DialogueBubble.cs`, `game/JournalView.cs`, `game/CrewView.cs`, `game/UiStyle.cs`, `src/DesktopRail.Core/SessionFrameGuard.cs`, `game/Main.cs`·`InteriorView.cs` 연동 | 오프닝 → 첫 역 도착 → 말풍선/일지 기록 → 첫 승무원 무료 배치 → 0구간 사연 진행이 화면에서 완결되고, 일반 뷰 호버 반투명·클릭 투과·비포커스 유지 |
| **Phase 3C** | 공방 감정 조율 장치 UI, 「기쁨」 알림형 클라이맥스(작은 생일 파티) 연출, 1구간 개통 배너, `.\run.cmd story` 빠른 체험 모드 | `game/EmotionTunerView.cs`(또는 `InteriorView` 공방 통합), `run.cmd` `story` 프리셋, `Main.cs` `--dev-story` 모드 | `.\run.cmd story`의 40배속 + 디버그 점프로 수 분 내에 오프닝 → 사연 4개 → 전조·승무원 → 톱니 120 조율 → 「기쁨」 해금 → 1구간 상한 상승까지 끊김 없이 체험 가능 |
| **Phase 3D** | `user://save.json` 원자적 저장/백업 복구, 벽시계+잠금(60분 경계)+절전 오프라인 정산, `WM_QUERYENDSESSION`/`WM_ENDSESSION` 저장, 3채널 오디오 뼈대 | `game/SaveService.cs`, `game/OfflineReportOverlay.cs`, `game/AudioController.cs`, `src/DesktopRail.Windows/DesktopListener.cs` 확장 | 종료·재실행 시 전체 상태 100% 복원, 손상 JSON `.bak` 복구, 벽시계·잠금 60분·절전 오프라인 정산 중복/유실 0건, 3채널 개별 볼륨/음소거 저장 |

### 1.3 전체 구조도

```mermaid
flowchart TB
    subgraph Core["src/DesktopRail.Core (net8.0, Godot/Windows 비의존)"]
        ER[EconomyRules]
        SIM["TrainSimulation (SectionStops, MaxUnlockedSection, AdvanceSection, Crew, SpendGears, ApplyOffline)"]
        LOADER["StoryScriptLoader (JSON 파싱, EconomyRules 교차 검증)"]
        SE["StoryEngine (다장 지원, 사연, 전조, 일지, 분리 큐, 조율)"]
        GS["GameSession 파사드 (Sim + Story + OfflineSinceUtc + IsAway + IsDirty)"]
        DTO["SaveGameSnapshot + SnapshotJson (단일 SchemaVersion=1)"]
        ER --> SIM
        ER --> SE
        ER --> LOADER
        LOADER --> SE
        SIM <--> GS
        SE <--> GS
        GS <--> DTO
    end

    subgraph Win["src/DesktopRail.Windows"]
        DL["DesktopListener (Raw Input, 잠금/절전/세션 종료 신호)"]
    end

    subgraph Game["game/ (Godot 4.7 .NET)"]
        JSON[("res://data/story_ch0.json")]
        MAIN["Main.cs (오버레이, 델타 상한 5s, 벽시계 오프라인, --dev-story)"]
        UI["Phase 3B/3C UI (Cutscene, Bubble, Journal, Crew, Tuner)"]
        SAVE["SaveService (user://save.json 원자적 쓰기/복구)"]
        AUDIO["AudioController (ASMR / BGM / SFX 3버스)"]
        JSON --> LOADER
        DL --> MAIN
        MAIN --> GS
        MAIN --> UI
        DTO <--> SAVE
        MAIN --> AUDIO
    end
```

---

## 2. Phase 3A Core API 확장 상세 설계

> Phase 2 교차 검토 #4(`AdvanceSection`, `SectionStops`, `AddCrew`, `SpendGears`, `ApplyOffline`, 스냅샷 직렬화)와 Phase 3 교차 검토(H1~H3, M1~M8, L1~L8) 및 오너 결정(28정차 즉시 조율, 첫 승무원 무료 배치)을 모두 반영한다.

### 2.1 `EconomyRules` 단일 권위 출처 (M1, M-3, M-5)

경제 수치의 단일 권위 출처는 `EconomyRules`다(`tools/economy_sim.py` 및 `docs/GDD.md` 4.4.11과 일치). JSON 대본에서 `tunerGearCost`를 생략하면 `EconomyRules.EmotionTunerCost(section)`를 사용하며, 명시한 경우 `StoryScriptLoader.Validate`가 일치 여부를 검사한다. `emotion.minSectionStops`는 생략 또는 `0`이면 추가 정차 대기 없이 **핵심 사연 완료 조건으로 갈음**(오너 결정 1)하며, `StoryScriptLoader.Validate`는 사연 수(`SectionCoreStoryCounts`), 사연 길이(`SectionStoryLengths`), 정차 배치(`i·2·L + 1`), 마지막 사연 종료(`RequiredSectionStops`), 중간 전조 시점(`MidSectionForeshadowStop`)까지 `EconomyRules`와 전수 교차 검증한다.

```csharp
// src/DesktopRail.Core/EconomyRules.cs (추가 상수·공식 — 기존 시그니처 불변)
public static readonly int[] SectionCoreStoryCounts = { 4, 7, 8, 9, 8, 9, 7 }; // 총 52개(28정차·첫 승무원 무료 반영 재보정)
public static readonly int[] SectionStoryLengths    = { 4, 5, 5, 6, 6, 7, 8 }; // 사연 1개당 정차 수
public const int StoryCycleMultiplier               = 2;                        // 사연 뒤 같은 길이 일반 정차
public static readonly string[] EmotionIds          = { "joy", "curiosity", "delight", "sadness", "anger", "fear", "love" };
public static readonly double[] EmotionTunerGears   = { 120.0, 570.0, 1170.0, 1880.0, 3440.0, 4320.0, 7320.0 };

public const int MaxStoryCrewPerCar         = 2;
public const int MaxGeneralCrewPerCar       = 1;
public const double CrewBaseCoinCost        = 100.0;
public const double CrewCostGrowth          = 1.6;
public const double FirstCrewElapsedSeconds = 3600.0; // 누적 실행 1시간(GDD 4.4.6)
public static readonly ZoneType[] DefaultCrewZoneOrder = { ZoneType.Engine, ZoneType.Inn, ZoneType.Workshop, ZoneType.Fuel };

public const double OfflineProductionRate   = 0.5;     // 버프 제외 생산량의 50%
public const double OfflineMaxHours         = 12.0;
public const double OfflineMaxSeconds       = OfflineMaxHours * 3600.0; // 43,200초
public const double OfflineReportMinSeconds = 300.0;   // 오프라인 정산 비모달 HUD 배지 표시 기준 5분(오너 결정 4, M-5)
public const double LockGraceSeconds        = 3600.0;  // 잠금 60분 이하는 실행 중 간주
public const double AlertCooldownSeconds    = 600.0;   // 일반 도착 알림 최소 간격 10분(GDD 4.4.1)

/// <summary>
/// 구간의 마지막 핵심 사연이 끝나는 정차 수(오너 결정: 마지막 사연 뒤 일반 정차 대기 없음).
/// 공식: (N × 2 − 1) × L. 0구간(4×4) = 28정차, 1구간(7×5) = 65정차.
/// </summary>
public static int RequiredSectionStops(int section)
{
    int k = Math.Clamp(section, 0, SectionDistances.Length - 1);
    return (SectionCoreStoryCounts[k] * StoryCycleMultiplier - 1) * SectionStoryLengths[k];
}

/// <summary>구간 중간 전조·승무원 합류 시점 정차 수(economy_sim.py L456 일치, 0구간 = 16정차).</summary>
public static int MidSectionForeshadowStop(int section)
{
    int k = Math.Clamp(section, 0, SectionDistances.Length - 1);
    return (int)Math.Ceiling(SectionCoreStoryCounts[k] / 2.0) * SectionStoryLengths[k] * StoryCycleMultiplier;
}

/// <summary>
/// 사연 승무원 일회성 배치 비용(GDD 4.4.6 + 오너 결정: 첫 승무원 settledCount=0만 0G 무료).
/// settledStoryCrewCount는 정산 완료된 사연 승무원 수(0-based)다.
/// 0(1번째) = 0G, 1(2번째) = 160G, 2(3번째) = 256G.
/// </summary>
public static double CrewPlacementCost(int settledStoryCrewCount)
{
    if (settledStoryCrewCount < 0) throw new ArgumentOutOfRangeException(nameof(settledStoryCrewCount));
    if (settledStoryCrewCount == 0) return 0.0;
    return CrewBaseCoinCost * Math.Pow(CrewCostGrowth, settledStoryCrewCount);
}

public static double EmotionTunerCost(int section)
{
    int k = Math.Clamp(section, 0, EmotionTunerGears.Length - 1);
    return EmotionTunerGears[k];
}
```

### 2.2 `SectionStops`, `MaxUnlockedSection`, `AdvanceSection()` 및 도메인 이벤트

- **`SectionStops`**: 현재 구간에서 정차한 횟수(`int`, 초기값 0). `ArriveAtStation()`에서 `TotalStops++`와 함께 증가한다.
- **`MaxUnlockedSection`**: 개통된 최대 구간 번호(`int`, 초기값 = 생성자의 `section`, 0~6).
  - `CanUpgrade`와 `CanAddCar`는 `Section` 대신 `MaxUnlockedSection`을 사용한다(GDD 4.4.6도 "개통된 최대 구간 번호"로 동기화, L2). 예전 구간으로 돌아가도 상한이 거꾸로 줄어들지 않게 하기 위해서다.
- **`AdvanceSection()` (L1, L6 반영)**:
  1. `!CanAdvanceSection`(`MaxUnlockedSection >= 6`)이면 `false` 반환, 상태 불변.
  2. `MaxUnlockedSection++`, `Section = MaxUnlockedSection`.
  3. `SectionStops = 0`, `DistanceProgress = 0.0`, `IsFirstStop = false`.
     - **주행 중 해금 시 진행도 리셋(L6)**: 새 구간 노선으로 옮겨 출발하므로 `DistanceProgress`는 의도적으로 0으로 초기화한다.
  4. **`CurrentStationIndex = EconomyRules.SectionStationCounts[Section] - 1` (L1 수정)**:
     - 이유: `NextStationIndex`는 `IsFirstStop == false`일 때 `(CurrentStationIndex + 1) % count`다. `CurrentStationIndex`를 `0`으로 두면 첫 도착 역이 `1`번 역(탑승률 ×0.8)이 되어 `economy_sim.py`(첫 도착이 `0`번 역)와 어긋난다. `count - 1`로 두면 `NextStationIndex == 0`이 되어 첫 도착 역이 정확히 `0`번 역이 된다.
  5. `_innBuffWeightedSum = 0.0; _innBuffWeightedSeconds = 0.0;`.
  6. `MotionState`: `StalledOutOfFuel`은 유지, `DockedAtStation`/`StayingAtStation`은 `Running`으로 전환(`DwellRemainingSeconds = 0`, `StayOnNextStation = false`).
  7. `SectionAdvanced?.Invoke(Section)` 발행 후 `true` 반환.
- **실시간 도메인 이벤트 (L5 근거 보정)**:
  - 큰 `dt`(프레임 끊김, `--dev-fast`/`--dev-story` 가속, 디버그 `+1시간` 점프 등)가 들어와 1초 분할 루프 안에서 정차가 여러 번 일어나더라도 `StoryEngine`이 매 정차·매 연료 정지를 누락 없이 수신하도록 `StationArrived`, `FuelStalled`, `SectionAdvanced` 이벤트를 제공한다.

### 2.3 승무원 모델 및 `AddCrew` / `IsPlacementSettled` (M2, 오너 결정 2)

기존 `TrainCar.StoryCrew`·`GeneralCrew`·`CrewMultiplier`는 유지하고, 식별 가능한 `CrewMember` 목록을 단일 진실 원천으로 두어 변경 시 `RecalculateCarCrewCounts()`로 `TrainCar`에 자동 반영한다.

- **`IsPlacementSettled` 도입 이유(M2)**:
  - 오너 결정으로 1번째 승무원은 무료(0G) 즉시 배치된다. 기존 `IsPlacementPaid`처럼 유료일 때만 `true`로 두면 1번째 승무원이 순번에서 빠져 2번째 승무원도 다시 0G/100G가 되고, 1번째 승무원을 재배치할 때 뒤늦게 비용이 청구되는 버그가 생긴다.
  - 따라서 `IsPlacementSettled`("배치 정산 완료")로 정의하고, 무료든 유료든 **최초 배치 시 `true`**로 고정한다. `SettledStoryCrewCount`가 1이 되므로 2번째 승무원은 정상 순번(`100 × 1.6^1 = 160G`)이 적용되며, 1번째 승무원 재배치는 영구 무료가 된다.

```csharp
public enum CrewKind { Story, General }
public enum CrewAssignResult { Success, NotFound, InvalidCar, CarSlotFull, AlreadyAssignedHere, InsufficientCoins }

public sealed class CrewMember
{
    public string Id { get; }
    public string Name { get; }
    public CrewKind Kind { get; }
    public bool IsPlacementSettled { get; internal set; }
    public ZoneType? AssignedZone { get; internal set; }
    public int? AssignedCarIndex { get; internal set; }
    public bool IsAssigned => AssignedZone.HasValue && AssignedCarIndex.HasValue;
}
```

- **주요 API**:
  - `AddCrew(string id, string name, CrewKind kind = CrewKind.Story, bool autoAssignIfFree = true)`:
    - 중복 `id`면 `false`.
    - `autoAssignIfFree == true`이고 `kind == CrewKind.Story && NextStoryCrewPlacementCost <= 0.0`(즉 첫 승무원 0G)이면 `SuggestCrewSlot(CrewKind.Story)`(1순위 기관실 0칸)로 즉시 무료 배치(`IsPlacementSettled = true`)한다! 이유: 오너 결정("첫 승무원만 무료(0G) 즉시 배치")과 GDD 4.4.1("켜두기만 해도 진행")을 동시에 만족한다.
  - `TryAssignCrew(string crewId, ZoneType zone, int carIndex)` → `CrewAssignResult` (외부 무료 우회 방지를 위해 `chargeCost` 공개 인자를 두지 않음, L-2).
  - `UnassignCrew(string crewId)` → 배치 해제(`IsPlacementSettled` 유지).
  - `SuggestCrewSlot(CrewKind kind = CrewKind.Story)` → GDD 4.4.6 우선순위(`Engine → Inn → Workshop → Fuel`, 승무원 수 적은 구역·앞 칸 우선).

### 2.4 `SpendGears`

```csharp
public enum SpendFailureReason { None, InvalidAmount, InsufficientGears }
public readonly record struct SpendResult(bool Succeeded, SpendFailureReason Failure, double SpentAmount, double RemainingGears);

public bool CanSpendGears(double amount);
public SpendResult SpendGears(double amount);
```

- `NaN`/`Infinity`/`<= 0` → `InvalidAmount`(상태 불변). `Gears + 1e-9 < amount` → `InsufficientGears`(상태 불변). 성공 시 `Gears = Math.Max(0.0, Gears - amount)`.

### 2.5 `ApplyOffline` & `ClaimOfflineRewards` (L4 반영)

- **해석적 정산 선택 이유**: 차고 정차 중에는 주행·정차·소비·버프가 모두 정지하고 `FuelProductionPerMin(1.0)`·`GearProductionPerMin(1.0)`이 상수이므로 `생산량 = 분당 생산률 × (유효 초 / 60) × 0.5`가 수학적으로 정확하며 `O(1)`이다.
- **부수 규칙 명시(L4)**:
  1. `ApplyOffline`은 `ElapsedSeconds`를 증가시키지 않는다(GDD 4.4.9: 시간은 모두 누적 실행 시간; `onElapsedSeconds` 1시간 승무원과 알림 쿨다운 보호).
  2. 비정상 입력(`<= 0`, `NaN`, `Infinity`)은 0 반환·상태 불변.
  3. 누적 수령함 상한 12시간(`OfflineMaxSeconds - PendingOfflineSeconds`로 클램프).
  4. `ClaimOfflineRewards()`는 톱니를 창고 상한 무시하고 지급(기존 `StepSingle` L170이 초과분 보존), 연료는 탱크 빈 공간 우선 → 초과분 `SurplusFuel` 적립, `PendingOffline*`(시간 포함) 전부 0으로 초기화.
  5. `StalledOutOfFuel` 상태에서 수령 시 재출발 판정은 버프 없는 기준(`FuelBurnPerMin(1.0) * RestartMinutes`)으로 일관 처리해 복원 직후(`_lastBuffs = 1.0`)와 실행 중 기준이 흔들리지 않게 한다.

### 2.6 단일 버전 스냅샷 & `SnapshotJson` (H2, M5, M8)

- **버전 단일화(M5)**: `SchemaVersion = 1`은 최상위 `SaveGameSnapshot` 한 곳에만 둔다(`TrainStateSnapshot`·`StoryStateSnapshot`의 중복 버전 필드 제거).
- **오프라인 기준 시각 단일화(H2)**: `SaveGameSnapshot.OfflineSinceUtc`(`DateTimeOffset?`) 하나가 차고 진입(잠금 60분 초과)·절전·종료 시점을 통합한다. 정산 완료 후 `null`로 초기화하며, 차고 중 자동 저장이 일어나도 이 값을 보존해 유실·이중 정산을 원천 차단한다.
- **`SnapshotJson` 단일 직렬화 옵션(M5)**:
  - `PropertyNamingPolicy = JsonNamingPolicy.CamelCase`
  - `PropertyNameCaseInsensitive = true`
  - `WriteIndented = true`
  - `ReadCommentHandling = JsonCommentHandling.Skip`
  - `AllowTrailingCommas = true`
  - `Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }` (열거형을 camelCase 문자열 `"engine"`, `"running"` 등으로 저장해 순서 변경에도 세이브 안전, M-6)
  - **쓰기·읽기 양방향 정화(M-1, L-5)**: `Serialize`와 `Deserialize` 모두에서 null 하위 객체(`Train`/`Story`/`Audio`/`Ui`)·null 리스트 항목을 정규화하고, `Journal[].OccurredAtElapsedSeconds`를 포함한 모든 `double` 필드의 비유한값(`NaN`/`Infinity`)을 정화하며, 오디오 볼륨(`0..1`)과 `ExteriorHeightPercent`(40~60% 5% 단위)를 정규화한다. `_lastAlertElapsedSeconds` 기본값도 `-1e9`로 통일한다.

### 2.7 `GameSession` 파사드 (M6, H-1, M-2, M-5, M-6)

Godot `Main.cs`·xUnit E2E 테스트·`--dev-story`가 이벤트 구독·재구독·오프라인 정산·저장 dirty 관리를 중복 작성하지 않도록 Core에 `GameSession`을 둔다.

```csharp
// src/DesktopRail.Core/GameSession.cs
public sealed class GameSession
{
    public GameSession(
        TrainSimulation simulation,
        StoryEngine story,
        DateTimeOffset? offlineSinceUtc = null,
        AudioSettingsSnapshot? audioSettings = null,
        UiSettingsSnapshot? uiSettings = null);

    public static GameSession CreateNew(IReadOnlyList<StoryChapterData> chapters);
    public static GameSession FromSnapshot(SaveGameSnapshot snapshot, IReadOnlyList<StoryChapterData> chapters);
    public static (GameSession Session, OfflineSettlement Settlement) LoadAndSettle(
        SaveGameSnapshot snapshot,
        IReadOnlyList<StoryChapterData> chapters,
        DateTimeOffset utcNow,
        bool autoClaimIfBelowReportThreshold = true);

    public TrainSimulation Simulation { get; }
    public StoryEngine Story { get; }
    public DateTimeOffset? OfflineSinceUtc { get; private set; }
    public bool IsInGarage { get; }
    public bool IsAway { get; }                    // Story.IsAway 위임(M-6)
    public bool IsDirty { get; private set; }      // 이벤트성 변경 플래그(연속 생산은 60초 타이머 저장, M-6)
    public AudioSettingsSnapshot AudioSettings { get; set; }
    public UiSettingsSnapshot UiSettings { get; set; }

    public void Start();                           // Startup 이벤트(오프닝 등) 평가
    public void SetAway(bool isAway);              // 부재 모드 전환(M4)
    public void Advance(double dtSeconds, double[] groupMultipliers); // 차고 중이면 Tick 생략
    public void EnterOffline(DateTimeOffset utcNow);                  // OfflineSinceUtc가 null이거나 더 이르면 기록(H2)
    public OfflineSettlement SettleOffline(DateTimeOffset utcNow, bool autoClaim = false);
    public OfflineClaimResult ClaimOfflineRewards();
    public EmotionUnlockResult TryUnlockCurrentEmotion();
    public SaveGameSnapshot CaptureSnapshot(DateTimeOffset utcNow);
    public void ClearDirty();
}
```

- `GameSession` 생성자가 `Simulation.StepElapsed`, `Simulation.StationArrived`, `Simulation.FuelStalled`, `Simulation.SectionAdvanced`, `Simulation.StateMutated`, `Story.StateMutated`를 모두 자동 연결한다.
  - **H-1 시간 순서 보장**: `TrainSimulation.StepSingle`이 매 1초 스텝에서 `ArriveAtStation()` 판정 직전에 `StepElapsed`를 발행하므로, 큰 `dt`를 한 번에 넘겨도 시간 기반 이벤트(`OnElapsedSeconds` 3600초 루카)가 정차 이벤트(16정차 클라라)보다 정확히 먼저 실행된다.
  - **H-1 구간 이월**: `StoryEngine.EvaluateTick`은 `chapter.Section <= sim.MaxUnlockedSection`인 모든 로드 장의 미발동 `OnElapsedSeconds` 이벤트를 평가해, 1시간 전 구간 이동으로 첫 승무원이 영구 누락되지 않게 한다.
- **M-2 로드·정산 분리/통합**: `FromSnapshot`은 저장 당시 `OfflineSinceUtc`를 그대로 보존해(주행 중 저장이면 `IsInGarage == false`) 호스트 실수로 열차가 멈추는 문제를 막는다. 앱 시작 표준 경로는 `LoadAndSettle(snapshot, chapters, utcNow)`을 사용해 정상 종료·크래시 복구(`SavedAtUtc`)·차고 중 종료(`OfflineSinceUtc`)를 일괄 정산하고 `IsInGarage == false` 상태로 시작한다.
- **M-5 수령함 잠김 방지**: `SettleOffline`은 새 양수 오프라인 구간을 정산하기 직전 이전 미수령 수령함이 남아 있으면 자동 수령(`ClaimOfflineRewards`)해, 닫지 않은 배지 때문에 다음 오프라인 정산이 0으로 잠기는 문제를 막는다.
- **M-6 `IsDirty` 범위**: `IsDirty`는 정차 도착·연료 정지·감정 해금·승무원 추가/배치·업그레이드·오프라인 정산·컷신 완료 같은 이벤트성 변경에만 켜지며, 연속 생산(금화·톱니·연료)만 흐른 구간은 4.3절의 60초 주기 자동 저장이 담당한다.

---

## 3. 데이터 주도 스토리 엔진 설계 (`StoryEngine` + `game/data/story_ch0.json`)

### 3.1 다장 지원 & 스냅샷 분리 (M8)

- `StoryEngine(IReadOnlyList<StoryChapterData> chapters)`로 복수 장을 받는다(단일 장 편의 생성자도 제공).
- `sim.Section`에 해당하는 장을 활성 장으로 선택한다. Phase 3에서 「기쁨」 해금 후 1구간으로 넘어가 `story_ch1.json`이 아직 로드되지 않은 경우에는 앰비언트·사연을 안전하게 무동작 처리한다(0구간 대사가 1구간에 새어 나오지 않음).
- 스냅샷 분리:
  - **전역 상태**: `GirlMoodState`, `MemoryFragments`, `FiredEventIds`, `CompletedStoryIds`, `CollectedMaterials`, `UnlockedEmotionIds`, `Flags`, `PendingCutsceneIds`, `Journal`, `LastAlertElapsedSeconds`.
  - **장별 상태 (`ChapterProgress`: `Dictionary<string, ChapterProgressSnapshot>`)**: 각 `chapterId`별 `ActiveStory`(`StoryId`, `CurrentStep`)와 `AmbientCursor`.

### 3.2 컷신 표시 규칙 & 비파괴 분리 큐 (H3, M4, M7, 오너 결정 4)

- **컷신 표시 모드(`CutsceneDisplayMode`)**:
  - `Forced`: **최초 플레이 오프닝(`ch0_opening`)과 튜토리얼(`ch0_first_stall_tutorial`)**에만 사용. 일반 바(18%) 상태에서도 비포커스(`WS_EX_NOACTIVATE`) 자동 확장(55%) 등으로 강제 표시한다.
  - `Notification`: **「기쁨」 클라이맥스(`ch0_joy_climax`)를 포함한 나머지 대부분의 컷신·이벤트**에 사용. 일반 게임 흐름을 멈추거나 강제로 창을 키우지 않고, 알림(우체통/장면 배지)만 띄워 사용자가 원할 때 열어 본다.
- **분리 큐 + 비파괴 Peek/Ack (H3, M7)**:
  - **컷신 큐**와 **말풍선 큐**를 분리해 컷신이 말풍선을 막지 않게 한다.
  - 모든 `Cutscene`·`Tutorial` 강제/알림 컷신은 발동 시 `PendingCutsceneIds`에 등록되며, `RestoreSnapshot` 시 미완료 컷신을 큐에 자동 복원하고 `CompleteCutscene(eventId)`로만 제거한다(오프닝·클라이맥스 유실 및 이중 재생 원천 방지).
  - UI 소비 API:
    - `TryPeekCutscene(out NarrativePresentation? item)` / `CompleteCutscene(string eventId)` (표시 불가 상태면 꺼내지 않고 그대로 유지; `TryUnlockEmotion`의 `ClimaxCutscene` 반환값은 정보용이며 재생은 항상 컷신 큐 단일 경로로 수행)
    - `TryPeekBubble(out NarrativePresentation? item)` / `AcknowledgeBubble(string entryId)`
- **부재 모드(`IsAway`, M4)**:
  - 화면 잠금(60분 이내) 등 부재 중 발생한 말풍선은 말풍선 큐에 쌓지 않고 **일지(`Journal`)에만 `IsRead = false`로 기록**한다.
  - 10분 알림 쿨다운(`_lastAlertElapsedSeconds`)은 부재 중에는 소비하지 않고 **실제로 소리를 재생할 알림에만 갱신**한다. 복귀 시 UI는 미확인 일지 개수 배지("놓친 대사 N건") 1개로 요약한다.

### 3.3 `game/data/story_ch0.json` 스키마 및 `[초안]` 대본 설계 (M1, L7, L8, L14, 오너 결정 3)

- **대본 파일 위치**: `game/data/story_ch0.json` (Godot에서 `res://data/story_ch0.json` 로드, 테스트 csproj에 `CopyToOutputDirectory` 링크로 포함해 bin 경로에서 결정적으로 로드, L10).
- **임시 초안 표기**: 챕터 제목·대사 메타에 `[초안]`을 명시해 추후 오너가 GDD 5장 톤에 맞춰 자유롭게 다듬는 기준 초안임을 분명히 한다.
- **승객·승무원 구성 (GDD 4.3 반영 + L14 직업 중복 해소)**:
  - `crew_ch0_first`: **루카** (퇴역 기관보조, 누적 1시간 합류, 첫 승무원 0G 무료 즉시 배치, 선호 구역 `Engine`).
  - `ch0_story_1` (정차 1~4): **베르너** (회중시계 수리공) → 기억 조각 +2, `mat_joy_spark`.
  - `ch0_story_2` (정차 9~12): **클라라** (우편배달부) → 기억 조각 +2, `mat_joy_letter`. 사연 완료 후 중간 전조 2(정차 16)에서 차장 승무원(`crew_ch0_mid`, 선호 구역 `Inn`)으로 합류! *(GDD 4.3 전용 승객 영입)*
  - `ch0_story_3` (정차 17~20): **미노** (오르골을 품은 소년) → 기억 조각 +3, `mat_joy_melody`.
  - `ch0_story_4` (정차 25~28): **마르타** (빵집 제빵사, 케이크를 전하는 사연 → 「기쁨」 생일 파티 복선) → 기억 조각 +3, `mat_joy_candle`. 「기쁨」 해금 시 열차 승무원(`crew_ch0_joy`, 선호 구역 `Workshop`)으로 합류! *(GDD 4.3 전용 승객 영입, L14 시계공 중복 완전 해소)*
  - `ch0_foreshadow_1` (정차 8, 사연 1 완료 후): 전조 1 (`girlState = "observing"`).
  - `ch0_foreshadow_2` (정차 16): 전조 2 (`girlState = "stirring"`) + `crew_ch0_mid` 클라라 합류.
  - `ambientPools`: 0구간 일반 정차(12회)를 반복 없이 채울 수 있도록 **15줄 이상** + 역별(`stationIndex: 0|1|2|null`)·소녀 상태별(`girlStates`) 태그로 구성.
- **스키마 세부 정규화(L7)**:
  - `DialogueLine`: `speaker` (`"scientist" | "girl" | "passenger" | "crew" | "narrator"`), `speakerName?`, `mood?` (`"neutral" | "cynical" | "curious" | "warm" | "smile" | "surprised"`), `text`, `durationSec?`(Core는 `double?` 그대로 전달하며 기본 6.0초 적용은 Phase 3B 말풍선 UI 책임, M-6).
  - `StoryEventDef`: `kind` (`"cutscene" | "bubble" | "foreshadow" | "tutorial"`), `displayMode` (`"forced" | "notification"`, 컷신·튜토리얼에 적용), `maxSectionStops?`(복원 시 소급 발동 방지 상한, M3).
  - `ch0_first_stall_tutorial`은 `kind: "tutorial"`, `displayMode: "forced"`로 통일.
  - `girlStateAfter`는 `emotion`에만 단일 정의(`ch0_joy_climax` 중복 제거).
- **`StoryScriptLoader.Validate` 무결성 규칙 (M1, L8)**:
  1. `chapterId`, `title`, `events[].id`, `passengerStories[].id`, `crewDefs[].id` 비어 있지 않고 중복 없음.
  2. `emotion.id`가 `EconomyRules.EmotionIds[section]`과 일치, `tunerGearCost` 명시 시 `EconomyRules.EmotionTunerCost(section)`과 일치, `minSectionStops`는 `0..RequiredSectionStops(section)` 범위.
  3. `requiredStoryIds`, `requiredMaterials`(사연 보상으로 실제 지급 가능 여부), `climaxEventId`, `rewardCrewId`, `addCrew` 대상 ID 참조 무결성.
  4. `DialogueLine.speaker`·`mood` 허용값 검사, `text` 비어 있지 않음.
  5. 사연 일정 겹침 금지(`story[i].startAtSectionStop + steps.Count - 1 < story[i+1].startAtSectionStop`), 마지막 사연 종료 정차 ≤ `EconomyRules.RequiredSectionStops(section)`.
  6. 전조 이벤트(`foreshadow`)의 `minSectionStops`가 사연 진행 정차 구간과 충돌하지 않음 검증.

### 3.4 대본 변경 후 세이브 복원 정합 규칙 (M3)

`StoryEngine.RestoreSnapshot(StoryStateSnapshot snapshot, TrainSimulation? sim = null)` 동작:
1. **삭제/개명된 ID 방어**: `ActiveStory`의 `StoryId`가 현재 로드된 장에 없으면 `ActiveStory = null`로 안전 폐기. `PendingCutsceneIds` 중 존재하지 않는 이벤트 ID도 폐기.
2. **스텝 축소·손상 보정(M-6, L-4)**: `ActiveStory.CurrentStep <= 0`(손상)이면 1단계 건너뜀을 막기 위해 `ActiveStory = null`로 미시작 복구한다. `ActiveStory.CurrentStep >= story.Steps.Count`이면 사연을 완료 처리(`CompletedStoryIds.Add`)하고, 누락된 필수 보상 재료(`grantMaterial`)가 있으면 자동 보전한 뒤 `ActiveStory = null`로 정리한다.
3. **완료 사연 보상 보전**: `CompletedStoryIds`에 있는 사연의 `grantMaterial` 보상이 대본 수정으로 추가됐을 경우 `CollectedMaterials`에 누락 없이 보전해 감정 해금 영구 막힘(소프트락)을 방지.
4. **소급 발동 방지**: `once` 이벤트에 `maxSectionStops`가 지정돼 있으면 현재 `SectionStops > maxSectionStops`일 때 발동하지 않는다. 또한 `skipRetroactiveOnRestore = true`인 이벤트는 복원 시점 `sim.SectionStops`가 이미 `minSectionStops`를 넘겼다면 발동 없이 `FiredEventIds`에 등록할 수 있다.
5. **6구간 엔딩 처리(L3)**: `TryUnlockEmotion`은 `sim.CanAdvanceSection`이 `true`일 때만 `sim.AdvanceSection()`을 호출한다. 마지막 6구간(「사랑」)에서는 `AdvanceSection()`을 건너뛰고 정상 해금 성공(에필로그 전환)으로 처리한다.

---

## 4. Phase 3B / 3C / 3D 연동 계약

### 4.1 Phase 3B 계약 — 서사 UI & 확장 뷰 4탭 (H3, M9)

- **창 상태 × 뷰 모드 규칙 확장 (M9, `PHASE2_TECH.md` 3절 동기화)**:
  - 확장 상단 탭을 4개(`구역 상세 | 외부 주행 | 일지 | 승무원`)로 구성한다.
  - **`일지` 탭 & `승무원` 탭**: `구역 상세`와 동일하게 **확장 높이 55%, 불투명(1.0), 패널+HUD 영역만 클릭 수신·바깥 여백 투과**. `외부 주행` 탭(40~60% 가변 높이)에서 `구역 상세`/`일지`/`승무원`으로 전환하면 창 높이가 55%로 재계산된다.
- **컷신 오버레이 (`CutsceneOverlay`, H3 & 오너 결정 4)**:
  - `GameSession.Story.TryPeekCutscene(out var cut)` 폴링:
    - `cut.DisplayMode == Forced` (최초 오프닝, 첫 연료 부족 정지 튜토리얼): 창이 `Docked`(18%)이면 자동으로 비포커스(`WS_EX_NOACTIVATE`) `Expanded`(55%) 전환 후 중앙 컷신 패널 표시(`Collapsed`면 사용자가 열 때 표시).
    - `cut.DisplayMode == Notification` (「기쁨」 클라이맥스 등): 창 크기를 바꾸지 않고 HUD 우측에 `[▶ 새 장면]` 우체통 배지를 띄움. 사용자가 클릭하면 확장 패널에서 컷신 재생.
  - 재생 완료 또는 `[건너뛰기]` 클릭 시 `Story.CompleteCutscene(cut.SourceId)` + `Story.MarkJournalRead(cut.EntryId)`.
- **비방해 말풍선 (`DialogueBubble`)**:
  - `Story.TryPeekBubble(out var bubble)` → 열차 상단 중앙에 최대 2줄 표시, `DurationSec` 후 자동 페이드아웃 + `Story.AcknowledgeBubble(bubble.EntryId)`. 일반 뷰 호버 반투명 시 말풍선도 함께 반투명해져 뒤 앱 시야를 가리지 않는다.
  - 창이 `Collapsed` 상태인 동안에는 새 말풍선을 소비하지 않고 보류해 펼쳤을 때 순차 표시한다(대사 유실 방지; `Collapsed` 중 알림음 재생 여부 등 세부 정책은 Phase 3D 오디오 연동 시 확정, L-G).

### 4.2 Phase 3C 계약 — 공방 감정 조율 UI & `.\run.cmd story` (L12)

- **공방 감정 조율 UI**: `InteriorView`에서 `ZoneType.Workshop` 선택 시 `Story.GetEmotionTunerStatus(sim)` 표시(사연 4/4, 재료 4/4, 톱니 120/120). `[감정 조율 실행]` → `session.TryUnlockCurrentEmotion()` → 성공 시 알림 배지(또는 공방 내 즉시 `[장면 보기]` 버튼)로 「기쁨」 해금(작은 생일 파티) 컷신 재생 + 1구간 개통 안내.
- **`.\run.cmd story`**:
  - 실제 `user://save.json`과 격리(메모리 전용 `--no-save`).
  - 기본 40배속 + 초기 자원(금화 3,000, 톱니 200) + 외부 뷰 우클릭 디버그 메뉴(`다음 정차로 이동`, `+1시간 경과`, `사연 4 완료로 점프`). *(40배속만으로는 28정차 약 11분 소요되므로, 수 분 내 체험 완료 기준은 디버그 점프 활용을 전제한다, L12.)*

- **3C 구현 기록 (2026-11-26)**:
  - 표시 단계 판정은 Core `EmotionTunerPanel.Evaluate(story, sim)`가 맡는다: `Gathering`(조건 부족) → `Ready`(조율 가능) → `AwaitingScene`(해금 직후, 클라이맥스가 컷신 큐에 남음) → `Completed`(장면 확인 끝). 해금하면 열차가 1구간으로 넘어가 `GetEmotionTunerStatus`가 `null`(1구간 대본 없음)이 되므로, 그때는 가장 최근 해금 감정과 클라이맥스 대기 여부로 단계를 정한다. 테스트: `EmotionTunerPanelTests`.
  - UI(`game/EmotionTunerView.cs`, `game/Main.Tuner.cs`): 구역 상세에서 공방 칸을 선택하면 단면 뷰포트 오른쪽 아래에 조율 카드(사연·재료·톱니 진행 막대, 구간 최소 정차가 0보다 크면 정차 줄 추가)를 겹쳐 그린다. 조율 가능하면 `구역 상세` 탭에 알림 점을 띄운다. [감정 조율 실행] 성공 시 상태 토스트로 구간 개통을 알리고, 카드의 [장면 보기 ▶]는 알림 배지와 같은 컷신 큐 항목을 연다(재생 경로는 하나).
  - 해금 연출(`game/CelebrationStage.cs`): 클라이맥스 컷신 카드 양옆에 무대를 그린다. 왼쪽은 조율 장치로 재료 조각 4개가 모여 호박빛으로 녹아들고, 오른쪽은 닫힌 객차 문 틈으로 빛이 새다가 두 번째 해설 줄(문을 여는 줄)부터 문이 열리며 종이 장식·황동 촛대 2개·초가 켜진 케이크가 드러난다. 마지막 줄에서 빛 알갱이가 떠오른다. 박자는 대본 문구가 아니라 줄 구조(`EmotionTunerPanel.CelebrationRevealLineIndex`, 두 번째 해설 줄 또는 절반 지점)로 잡아 대본을 다듬어도 연출 코드를 고치지 않는다. 창이 좁아 양옆 공간이 150dp보다 작으면 카드 위쪽 테두리에 종이 장식만 건다.
  - 개발용 캡처: `--dev-story`와 함께 `--dev-shot=tuner|party [--dev-shot-out=경로.png]`를 주면 마우스 입력 없이 28정차로 점프해 조율 카드 또는 클라이맥스 마지막 줄까지 진행한 뒤 창 화면을 저장하고 종료한다.

- **3C 교차 검토 반영 (2026-11-26, 보고서 `docs/ai-log/assets/phase-3c/phase3c_review_report.md`)**:
  - 단계 판정(H1): 가장 최근 해금 감정의 클라이맥스가 컷신 큐에 남아 있으면 다음 장 대본이 로드돼 있어도 `AwaitingScene`을 먼저 돌려준다. 조율 완료 토스트의 감정 이름은 실행 전에 잡는다.
  - 조율 차단: 필수 사연 대화가 말풍선 큐(확인 대기)에 남아 있으면 `"마지막 사연 대화를 먼저 확인하세요"`로 막는다(M1, 오너 결정, `EmotionUnlockFailure.StoryDialoguePending`). 차고 정차(`IsInGarage`) 중에는 `GameSession.TryUnlockCurrentEmotion()`이 `InGarage`로 막는다(M5).
  - 컷신 재진입(H2): `CutsceneOverlay.Start`가 무대를 1막으로 초기화하고, `[▶ 새 장면]` 배지는 지금 재생 중인 장면을 빼고 센다(재생 중 배지로 같은 장면이 1줄부터 다시 시작되지 않음).
  - 생일 파티 무대는 「기쁨」 장 클라이맥스에만 붙인다(`EmotionTunerPanel.CelebrationEventIds`, M4). 다른 감정의 연출은 그 장을 만들 때 정한다.
  - 파티 컷신의 양옆 무대가 그려질 때는 그 위 클릭을 뒤 앱으로 통과시키지 않고 소비한다(L5, 오너 결정). 무대 영역 계산은 `CelebrationStage.TryGetStageRects` 한곳에서 그리기와 공유한다.
  - 카드: 장치 아이콘 슬롯은 현재 장 재료 수만 센다(M2). 카드가 자연 높이보다 낮으면 행 간격을 줄이고, 그래도 모자라면 안내 문구를 생략해 버튼과 겹치지 않는다(M3). 톱니 표시는 소비 판정과 같은 1e-9 허용 오차를 쓴다(`DisplayedGears`, L1). 마지막 구간(6구간)은 구간 개통 문구 대신 "조율 완료 · 마지막 구간"을 보인다(`OpenedNextSection`, L4). 카드 위 휠은 소비해 뒤 단면이 줌되지 않는다(L6).
  - 그 밖: 헤더 폭을 넘는 상태 토스트는 본문 상단 폴백 배너로 보낸다(L3). `--dev-shot-out`에 파일 이름만 줘도 동작한다(L2). 6→7줄 촛불은 대본에 끄는 묘사가 없어 그대로 둔다(L6).

### 4.3 Phase 3D 계약 — `user://save.json` 원자적 저장, 오프라인 판정, 3채널 오디오 (H1, H2, L11)

- **앱 시작 로드 순서 및 프레임 처리 순서 (H1, M-2, L-13, `SessionFrameGuard`)**:
  - **시작 시**: `SaveService.Load()` → 유효 스냅샷이 있으면 **`GameSession.LoadAndSettle(snapshot, chapters, utcNow)`** 호출(정상 종료·크래시 복구 `SavedAtUtc`·차고 중 종료 `OfflineSinceUtc`를 모두 일괄 정산하고 `IsInGarage == false`로 시작) → `session.Start()`.
  - **매 프레임**:
    1. `DesktopListener` 전원·세션 이벤트 큐 드레인 (`SessionLocked`, `SessionUnlocked`, `PowerSuspend`, `PowerResume`, `SessionEnding`, `SessionEndingCancelled`).
    2. **벽시계 간격·절전·잠금 60분 경계 판정 (`SessionFrameGuard`)**:
       - `double wallGap = (utcNow - _lastFrameUtc).TotalSeconds`.
       - **잠금 + 절전 중 복귀(L-A)**: 잠금(`_lockedAtUtc != null`) 상태에서 `PowerResume`이 오면(잠금 화면 복귀) 차고를 즉시 해제하지 않고 `SessionUnlocked` 시점에 1회 통합 정산한다.
       - **잠금 60분 이내 프레임 정지(M-B)**: 잠금 상태에서 절전 없이 DWM 프레임 일시정지로 `wallGap > 30.0`초가 발생한 경우, GDD 4.4.8에 따라 잠금 60분 경계(`_lockedAtUtc + 60분`)까지는 부재 모드(`IsAway = true`) 실시간 추격(`Advance`)을 수행하고, 60분을 초과한 분량만 차고 정차(`EnterOffline(lockStart + 60m)`) 후 오프라인 정산한다.
       - **단독 `PowerSuspend` 고착 안전망(M-A)**: `PowerSuspend`만 수신되고 `PowerResume`이나 30초 초과 공백 없이 정상 프레임이 연속 2회 이상 진행되면(`_sessionEndingPending == false`, 잠금 중 아님), `IsInGarage` 영구 고착을 방지하기 위해 자동 `SettleOffline(utcNow)`로 복귀한다.
       - **일반 절전 복귀/프로세스 중단(L-13)**: 잠금 중이 아닐 때 `PowerResume`을 받았거나 `wallGap > 30.0`초(창 드래그·모달 루프·짧은 디버거 정지 오탐 방지)이면 `session.EnterOffline(_lastFrameUtc)` → `session.SettleOffline(utcNow)` (`_listener == null`이어도 동작).
    3. **실시간 `Tick` 상한**: `double safeDelta = Math.Min(delta, 5.0);` (`NaN`/음수/`Infinity`는 0 정화) → `session.Advance(safeDelta * _simSpeedScale, mults);` — 절전 복귀 첫 프레임 큰 `delta`가 주행·정차와 `ApplyOffline`에 이중 정산되는 문제를 구조적으로 차단한다.
    4. **저장**: `CanAutoSave == true`이고 `session.IsDirty`이거나 60초 타이머 도달 시 `Advance` 완료 후 프레임당 최대 1회 `SaveService.Save(session.CaptureSnapshot(utcNow))` 후 `session.ClearDirty()`.
- **배포(Export) 체크리스트 및 대본 로드 실패 안전 모드 (L-12, M-D)**:
  - 추후 `export_presets.cfg` 생성 시 비리소스 필터(`include_filter`)에 `data/*.json`을 반드시 포함해 `res://data/story_ch0.json`이 Export 배포본에 누락되지 않게 한다.
  - 로더 탐색 순서: `res://data/story_ch0.json`(`FileAccess`) → 실행 파일 옆 `data/story_ch0.json` → 개발 소스 트리 `game/data/story_ch0.json`.
  - 모든 경로 로드/검증 실패 시 오류 로그와 화면 HUD 영구 경고 배너를 띄우고, `CanAutoSave = false`(읽기 전용 안전 모드)를 유지해 Phase 3D 자동 저장이 기존 세이브의 서사 진행을 0장으로 덮어쓰지 않도록 차단한다.
- **원자적 저장/복구 및 종료 훅 (H2, L11, M-C)**:
  - 경로: `user://save.json`, 임시 `save.json.tmp` (`Flush(true)`), 백업 `save.json.bak`. `File.Replace`로 원자적 교체.
  - 종료 저장: `NotificationWMCloseRequest` 외에 `DesktopListener`가 Windows `WM_QUERYENDSESSION`/`WM_ENDSESSION`을 수신하면 `OnSessionEndingSync` 동기 콜백을 호출하고(`WM_QUERYENDSESSION` 반환 `1`, `WM_ENDSESSION` 반환 `0`), 메인 스레드 큐에 `SessionEnding`(취소 `wParam == 0` 시 `SessionEndingCancelled`)을 적재한다(M-C). Phase 3B는 `SessionEnding` 시 `Quit()`을 호출하지 않고 차고 상태(`IsInGarage == true`, 안전망 중지)를 유지해 OS 취소(`SessionEndingCancelled`) 시 정상 복귀하며, Phase 3D에서 `OnSessionEndingSync`에 동기 저장 핸드셰이크를 연결한다.
  - 복구 세부(L11):
    - `save.json`이 없고 `save.json.bak`만 있으면 `.bak`으로 자동 복구(임시 `.tmp`만 남은 불완전 파일은 무시/격리).
    - `save.json` 손상 시 `save.corrupt.{yyyyMMddHHmmss}.json`으로 격리 후 `.bak` 폴백.
    - 미래 `SchemaVersion` 예외(`NotSupportedException`) 발생 시 기존 파일을 절대 덮어쓰지 않도록 **읽기 전용 안전 모드(자동 저장 비활성화)**로 새 세션을 띄우고 사용자에게 경고를 표시한다.
- **오프라인 정산 UI 표시 방식 (오너 결정 4 확정, 2026-11-25)**:
  - Core `ApplyOffline`과 `GameSession.OfflineSinceUtc`·`AppliedSeconds` 반환 계약은 Phase 3A에서 구현한다.
  - UI 표시 기준은 정산된 차고 시간(`AppliedSeconds`)을 따른다. **`AppliedSeconds >= 300초`(5분 이상)**이면 작업을 방해하지 않는 **비모달 HUD 배지**로 "밤사이 정산" 요약을 띄우고, **5분 미만(`AppliedSeconds < 300초`)이거나 사용자가 배지를 닫으면 자동으로 수령(`ClaimOfflineRewards`)**한다(누적 12시간 상한 잠김 방지 + GDD 4.4.1·4.4.8 정합).
- **3채널 오디오 뼈대**: `ASMR` / `BGM` / `SFX` 3버스 + `AudioSettingsSnapshot` 저장 + 트레이 메뉴 채널별 음소거/볼륨 제어.

---

## 5. Phase 3A xUnit 테스트 계획

기존 54개 테스트는 무수정 통과를 유지하며, 아래 3개 파일을 추가한다(`tests/DesktopRail.Core.Tests/DesktopRail.Core.Tests.csproj`에 `game/data/story_ch0.json` 링크 복사 설정 추가, L10).

| 파일 | 검증 대상 | 주요 테스트 케이스 |
|---|---|---|
| `TrainSimulationPhase3Tests.cs` | `SectionStops`, `MaxUnlockedSection`, `AdvanceSection`, 승무원(`IsPlacementSettled`), `SpendGears`, `ApplyOffline` | 1. 큰 `dt`(1시간)에서 `StationArrived` 매 정차 누락 없이 발행 + `SectionStops` 증가<br>2. `AdvanceSection()`: `MaxUnlockedSection` 상승, `SectionStops = 0`, `NextStationIndex == 0`(L1), 상한 상승, 6구간 `false`, 연료 정지 유지<br>3. 첫 승무원 무료(0G) 즉시 배치 + `IsPlacementSettled = true` → 재배치 무료 + 2번째 승무원 160G·3번째 256G(M2)<br>4. 4대 구역 승무원 +20% 효과, 슬롯 상한(2명), 금화 부족 실패<br>5. `SpendGears` 정상·경계·부족·0/음수/`NaN`/`Infinity` 거부<br>6. `ApplyOffline` 50% 계산, `ElapsedSeconds` 불변(L4), 12시간 누적 상한, 창고 초과 톱니 보존, 탱크→`SurplusFuel` 분배, 정지 재출발 |
| `SaveSnapshotTests.cs` | `SaveGameSnapshot`, `SnapshotJson`, `GameSession` 복원 | 1. 복합 상태 JSON 왕복(문자열 enum·camelCase 확인, M5) + 복원 후 30분 `Tick` 동일성<br>2. 비유한값(`NaN`/`Infinity`) 정화 후 직렬화 성공(M5)<br>3. `OfflineSinceUtc` 차고 진입→저장→복원→정산→`null` 초기화(H2)<br>4. 미래 `SchemaVersion` 예외 및 손상 필드 안전 보정 |
| `StoryEngineTests.cs` | `StoryScriptLoader`, 다장 `StoryEngine`, `GameSession`, 실제 `story_ch0.json` | 1. `data/story_ch0.json` 실제 파일 로드 및 `Validate` 오류 0건(L10)<br>2. 잘못된 JSON 검증 실패: `EconomyRules` 수치 불일치(M1), 사연 일정 겹침·전조 충돌(L8), 끊긴 ID<br>3. 컷신 `Forced`(오프닝·튜토리얼) vs `Notification`(클라이맥스) 구분, `PendingCutsceneIds` 복원, 비파괴 Peek/Ack(H3·M7)<br>4. 부재 모드(`IsAway = true`) 일지 전용 적재 + 알림 쿨다운 비소비(M4)<br>5. 대본 변경 후 복원(삭제된 ID 폐기, 스텝 축소 완료+보상 보전, 소급 발동 방지, M3)<br>6. **0구간 수직 슬라이스 E2E 완주**: `GameSession`으로 오프닝 → 첫 역 → 1시간 루카 무료 배치 → 사연 1~4(28정차) + 전조 1·2(클라라 합류) → 톱니 120 「기쁨」 해금(마르타 합류 + 1구간 개통 + 1구간 앰비언트 무누출, M8) |

---

## 6. 오너 확정 결정 (전 항목 확정 완료, 2026-11-25)

1. **「기쁨」 조율 해금 시점**: **28정차 사연 4개 완료 즉시 조율 허용** (일반 정차 대기 없음; `tools/economy_sim.py`·`GDD.md` 4.4.11 동기화, 0구간 톱니 120). *(2026-11-26 보완: 필수 사연 대화(28정차 마르타 배웅)를 확인한 뒤에만 조율. 3C 교차 검토 M1.)*
2. **첫 승무원 배치 비용**: **첫 승무원만 무료(0G) 즉시 배치**, `IsPlacementSettled = true`로 1번째 순번 카운트 및 무료 재배치, 2번째부터 정상 비용(160G~) 유지.
3. **`story_ch0.json` 대본**: **`[초안]` 표시 임시 대본 선채움** (GDD 4.3 사연 승객 영입 구조, 직업 중복 해소, 앰비언트 18줄 및 역/상태 태그).
4. **컷신 표시 규칙**: **최초 실행 오프닝·튜토리얼만 강제 표시**, 클라이맥스 포함 나머지는 알림 배지 + 비방해 진행, 전 컷신 `PendingCutsceneIds` + 비파괴 Peek/Ack 보장.
5. **오프라인 정산 UI 표시 방식**: **정산된 차고 시간(`AppliedSeconds`) 5분(300초) 이상이면 비모달 HUD 배지로 표시**, 5분 미만 또는 배지 닫기 시 자동 수령(`ClaimOfflineRewards`).

---

## 7. 교차 검토 기록 (Claude Opus 5.5, 2026-11-25)

| # | 심각도 | 지적 | 처리 |
|---|---|---|---|
| H1 | 높음 | 절전 복귀 큰 `delta`와 `ApplyOffline` 이중 정산, OS 이벤트 단독 의존 취약 | **반영** (4.3절: 실시간 `delta` 5초 상한 + 벽시계 간격 1차 감지 + 프레임 순서 명시) |
| H2 | 높음 | 오프라인 기준 시각 미저장으로 차고 중 종료/절전 시 유실·중복 | **반영** (2.6·2.7·4.3절: `SaveGameSnapshot.OfflineSinceUtc` 단일화 + `WM_QUERYENDSESSION`/`WM_ENDSESSION` 계약) |
| H3 | 높음 | 오프닝 컷신이 일반 바(18%)에 안 들어감 + 파괴적 Dequeue 유실 | **반영** (3.2·4.1절 + 오너 결정 4: 오프닝/튜토리얼만 강제 확장, 나머지 알림형 + 분리 큐 비파괴 Peek/Ack) |
| M1 | 중간 | `EconomyRules`와 `story_ch0.json` 수치 이중 정의 | **반영** (2.1·3.3절: `EconomyRules` 단일 권위 + `Validate` 교차 검증) |
| M2 | 중간 | 무료 배치 시 순번 누락 및 재배치 과금 버그 | **반영** (2.3절: `IsPlacementSettled` 도입, 2번째 승무원 160G 정상 순번) |
| M3 | 중간 | 대본 수정 후 복원 정합 규칙 부재 | **반영** (3.4절 + 테스트: 삭제 ID 폐기, 스텝 클램프+보상 보전, 소급 발동 방지) |
| M4 | 중간 | 잠금 60분 이내 말풍선 몰림 및 알림 쿨다운 소비 | **반영** (2.7·3.2절: `IsAway` 부재 모드 일지 전용 적재 + 실제 재생 시에만 쿨다운 갱신) |
| M5 | 중간 | STJ 옵션·비유한값 쓰기 방어·중복 `SchemaVersion` | **반영** (2.6절: `SnapshotJson.Options` 단일화, 문자열 enum·camelCase, 쓰기 전 비유한값 정화, 최상위 단일 `SchemaVersion`) |
| M6 | 중간 | 연결 코드 `Main.cs` 집중 + `Tick` 도중 디스크 I/O | **반영** (2.7절: `GameSession` 파사드 도입 + `IsDirty`로 `Tick` 뒤 1회 저장) |
| M7 | 중간 | 오프닝 `PendingCutsceneIds` 누락 + 클라이맥스 이중 재생 경로 | **반영** (3.2절: 모든 컷신 `PendingCutsceneIds` 일반화 + 컷신 큐 단일 재생 경로) |
| M8 | 중간 | 단일 장 구조로 1구간 개통 직후 0구간 앰비언트 누출 | **반영** (3.1절: 다장 `IReadOnlyList<StoryChapterData>` + 전역/장별 스냅샷 분리) |
| M9 | 중간 | 일지·승무원 탭 창 높이·투과 규칙 미정의 | **반영** (4.1절 + `PHASE2_TECH.md` 3절 표 갱신: 55%, 불투명, 패널 밖 투과) |
| L1~L14 | 낮음 | `AdvanceSection` 첫 역 인덱스(L1), GDD 문구(L2·L9), 6구간 엔딩(L3), `ApplyOffline` 부수 규칙(L4), 근거 문장(L5), 진행도 리셋(L6), 스키마 세부(L7), `Validate` 보강(L8), 테스트 JSON 경로(L10), 복구 세부(L11), `run.cmd story` 전제(L12), `HANDOFF.md` 54건(L13), 직업 중복(L14) | **전량 반영** (문서·Core·`story_ch0.json`·`GDD.md`·`HANDOFF.md`·`PHASE2_TECH.md` 일괄 동기화) |

### 7.2 2차 교차 검토 — Phase 3A 구현 (Claude Opus 5.5, 2026-11-25)

| # | 심각도 | 지적 | 처리 |
|---|---|---|---|
| H-1 | 높음 | `EvaluateTick`이 `Tick` 종료 후·현재 장에서만 실행되어 큰 `dt`에서 루카/클라라 순서 역전 및 구간 이동 시 첫 승무원 영구 누락 | **수정** (`TrainSimulation.StepElapsed` 매 스텝 정차 전 발행 + `StoryEngine.EvaluateTick` 개통 장 전체 이월 평가 + 큰 `dt` 단일 호출 E2E 회귀 테스트 추가) |
| M-1 | 중간 | 세이브 JSON 하위 객체·리스트 항목이 `null`이면 `ArgumentNullException`/`NullReferenceException` 크래시 | **수정** (`SnapshotJson.Deserialize`에서 `Sanitize` 일괄 실행으로 null 하위 객체·리스트 항목 정규화 + 손상 세이브 테스트 추가) |
| M-2 | 중간 | `FromSnapshot` 직후 항상 `IsInGarage == true`로 고착 위험 | **수정** (`FromSnapshot`은 `snapshot.OfflineSinceUtc`만 보존 + 앱 시작 표준 `GameSession.LoadAndSettle` 신설 + 4.3절 로드 순서 명문화) |
| M-3 | 중간 | `StoryScriptLoader.Validate`가 `EconomyRules` 사연 수·길이·배치·전조 16정차 정합을 미검사, `minSectionStops` 기본값 문서 불일치 | **수정** (`Validate`에 사연 수·길이·정차 배치·마지막 종료·중간 전조 시점 교차 검증 추가 + `minSectionStops` 문서·코드 일치 + 검증 테스트 추가) |
| M-4 | 중간 | 부재 모드 테스트가 900초 간격이라 10분 쿨다운 비소비를 실제 검증 못 함(거짓 양성) | **수정** (`LastAlertElapsedSeconds` 직접 단언 + 600초 쿨다운 창 내부 비바이패스 알림 소리 검증) |
| M-5 | 중간 | 미수령 수령함 방치 시 다음 오프라인 정산이 0으로 잠김 + 300초 상수 부재 | **수정** (`EconomyRules.OfflineReportMinSeconds = 300` 추가 + `GameSession.SettleOffline`에서 양수 새 정산 전 이전 미수령분 자동 수령 + 테스트 추가) |
| M-6 | 중간 | `PHASE3_TECH.md` 2.6·2.7·3.3·3.4와 구현 6곳 불일치(`SectionAdvanced` 미구독 등) | **수정** (`GameSession`에 `SectionAdvanced`→`Story.OnSectionAdvanced` 연결 + 문서 6곳 전량 동기화) |
| L-1 | 낮음 | `TryUnlockEmotion`에 현재 구간 일치 가드 부재 | **수정** (`chapter.Section != sim.Section` 시 `EmotionUnlockFailure.WrongSection` 반환) |
| L-2 | 낮음 | `TryAssignCrew`의 public `chargeCost:false` 무료 우회 여지 | **수정** (공개 `chargeCost` 인자 제거) |
| L-3 | 낮음 | `AddCrew` 무료 자동 배치 실패 시 `StateMutated` 누락 | **수정** (미배치/실패 시에도 반드시 `StateMutated` 발행) |
| L-4 | 낮음 | `RestoreSnapshot`이 손상된 `CurrentStep=0`을 1로 올려 1단계 건너뜀 | **수정** (`CurrentStep <= 0`이면 `ActiveStory = null` 미시작 복구) |
| L-5 | 낮음 | `Journal[].OccurredAtElapsedSeconds`·오디오 로드 범위·`ExteriorHeightPercent` 5% 단위 미정화 | **수정** (`SnapshotJson.Sanitize`에 전부 포함 및 양방향 적용) |
| L-6 | 낮음 | `Validate` null 필드 NRE + 다장 간 ID 중복 덮어쓰기 | **수정** (`Validate` null 안전화 + `StoryEngine` 다장 중복 ID 즉시 `ArgumentException`) |
| L-7 | 낮음 | 부재 중 컷신·튜토리얼이 알림 쿨다운을 소비 | **수정** (`IsAway == true`면 컷신도 쿨다운 비소비·무음 대기) |
| L-8 | 낮음 | 컷신 큐 `List.Sort` 불안정 정렬 | **수정** (우선순위 내림차순 안정 삽입으로 교체) |
| L-9 | 낮음 | `story_ch0.json` 0구간 앰비언트의 도달 불가 `"joy_unlocked"` 태그 | **수정** (도달 불가 태그 제거) |
| L-10 | 낮음 | `Tick`이 `groupMultipliers`의 NaN·음수 미검증 | **수정** (비유한·음수 시 `ArgumentOutOfRangeException`) |
| L-11 | 낮음 | `_lastBuffs` 미저장으로 복원 첫 틱 전 버프 표시 1.0 | **보류(의도)** — 5초 유지 실시간 버프는 앱 재실행 시 1.0 초기화가 GDD 4.4.5 의도에 부합 |
| L-12 | 낮음 | Export 시 `data/*.json` 필터 누락 주의 | **반영** (4.3절 Export 체크리스트 명시) |
| L-13 | 낮음 | `wallGap > 5초` 오프라인 판정이 창 드래그·모달 루프에서 오탐 가능 | **반영** (4.3절 벽시계 임계값 30초 상향 + OS `PowerResume` 병행) |

### 7.3 3차 교차 검토 — Phase 3B 구현 (Claude Opus 5.5, 2026-11-25)

| # | 심각도 | 지적 | 처리 |
|---|---|---|---|
| M-A | 중간 | `PowerSuspend` 뒤 `PowerResume`/30초 공백이 오지 않으면 `IsInGarage` 영구 고착 | **수정** (`SessionFrameGuard`에 연속 2 정상 프레임 복귀 안전망 추가; 잠금·종료 대기 중에는 비활성) |
| M-B | 중간 | 60분 이내 잠금 중 DWM 30초 초과 프레임 정지가 GDD 4.4.8과 달리 오프라인 정산으로 우회되고 테스트 이름과 불일치 | **수정** (잠금 60분 경계까지는 `IsAway` 실시간 추격, 초과분만 `lockStart+60m` 기준 오프라인 정산 + `SessionFrameGuardTests` 이름·단언 정합화) |
| M-C | 중간 | `DesktopListener`에 `WM_QUERYENDSESSION`/`WM_ENDSESSION` 수신 미구현 및 Phase 3D 동기 저장 훅 부재 | **수정** (`Native.cs`·`DesktopListener.cs`에 `WM_QUERYENDSESSION`/`WM_ENDSESSION` 분류기 + `OnSessionEndingSync` 콜백 + `SessionEndingCancelled` 추가; `Main.cs` 조기 `Quit()` 제거로 OS 취소 시 차고 복귀 보장) |
| M-D | 중간 | `story_ch0.json` 로드 실패 시 화면 경고 부재·Export 실행 파일 옆 경로 누락·3D 자동 저장 시 0장 덮어쓰기 위험 | **수정** (실행 파일 옆 `data/story_ch0.json` 폴백 추가, HUD 영구 경고 배너·토스트 출력, `Main.CanAutoSave` 안전 모드 가드 추가) |
| M-E | 중간 | 30초/60분 경계, 비유한 `delta`/`speedScale`, 단독 `Suspend`, `SessionEnding` 등 경계 테스트 누락 | **수정** (`SessionFrameGuardTests` 7→15개 확장 + `DesktopListener.ClassifySystemMessage` 단위 테스트 추가, 총 92/92 통과) |
| L-A | 낮음 | 잠금+절전 중 `PowerResume` 시 `SessionUnlocked`까지 정산 보류하는 의도가 문서에 미명시 | **반영** (4.3절 `SessionFrameGuard` 규칙에 명시 + 회귀 테스트 추가) |
| L-B | 낮음 | 미수령 밤사이 정산(5분 이상)이 새 짧은 오프라인 정산에 자동 수령될 때 안내 부재 | **수정** (`Main.cs`에 이전 정산 자동 수령 토스트 알림 추가) |
| L-C | 낮음 | 작은 해상도·고DPI에서 `Docked` 높이 부족(`_hudRect.Y < 0`) 및 우측 알림 배지(특히 밤사이 정산) 소실 | **수정** (`Main.cs` 최소 `Docked` 높이 `HudDp.Y+16dp` 보장 + `밤사이 정산` 최우선·행 줄바꿈·상단 폴백 배치) |
| L-D | 낮음 | 창 높이가 `usable.Size.Y` 대신 `screenSize.Y` 비율 기준 | **보류** — Phase 1·2 실측 기준("화면 전체 높이의 18%/55%")을 유지하되 `usable.Size.Y` 상한 클램프만 추가(비율 기준 변경 시 실기 재측정 필요) |
| L-E | 낮음 | 매 프레임 LINQ·문자열 줄바꿈·일지 전수 순회 할당 | **수정** (`InteriorView`·`CrewView`·`JournalView` 무할당 루프 및 `WrapText` 캐시, `Main.UnreadDialogueBadgeCount` `StateMutated` 기반 캐시) |
| L-F | 낮음 | `StoryEngine`이 내부 `List`를 `IReadOnlyList`로 직접 반환해 다운캐스트 변이 가능 + `GetLoadedChapters` 매 호출 정렬 | **수정** (`AsReadOnly()` 래핑 + 생성자 1회 정렬 캐싱 + 검증 테스트 추가) |
| L-G | 낮음 | `Collapsed` 상태 말풍선 보류 및 알림음 정책 미확정 | **보류** — 대사 유실 방지를 위해 접힘 중 말풍선 보류·펼침 시 순차 표시를 유지하고, 접힘 중 알림음 재생 정책은 Phase 3D 오디오 연동 시 확정(4.1절·`Main.cs` 주석 명시) |
| L-H | 낮음 | `CrewView`/`JournalView`가 `Draw` 도중 히트 영역을 계산해 첫 클릭 오작동 위험 | **수정** (두 뷰 모두 `UpdateLayout` 분리해 `HandleInput`과 `Draw` 양쪽에서 선행 계산) |
| L-I | 낮음 | `PHASE3_TECH.md`의 `SpeechBubbleOverlay.cs` 표기가 실제 파일명 `DialogueBubble.cs`와 불일치 | **수정** (1.2절 표·4.1절을 `DialogueBubble.cs`/`DialogueBubble`로 통일) |

