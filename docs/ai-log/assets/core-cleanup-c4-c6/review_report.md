# 교차 검토 보고서: Core 정리 (C6 1단계 `IStoryHost` + C4 `SectionDefinition`)

- 검토일: 2026-11-28
- 대상: `main` 미커밋 워킹 트리(HEAD `c4494c9` 기준 diff)
- 수행 제한 준수: 소스·테스트·문서는 수정하지 않았고, 이 파일 하나만 썼다.

## 1. 검토 범위 및 대조한 파일·명령

| 구분 | 내용 |
|---|---|
| diff | `git diff` (5파일, +73/−45) + 신규 `src/DesktopRail.Core/Story/IStoryHost.cs`(22줄) |
| 경계 대조 | `StoryEngine.cs`·`StoryEngine.Progress.cs`·`StoryEngine.Snapshot.cs`에서 `sim.` / `sim?.` 멤버 접근을 모두 뽑아 `IStoryHost` 멤버와 대조, `TrainSimulation.cs:532-559`(`CanSpendGears`·`SpendGears`·`AddCrew`)와 기본 매개변수 대조 |
| Story 폴더 잔존 의존 | `grep TrainSimulation src/DesktopRail.Core/Story/` |
| 수치 대조 | `EconomyRules.cs:50-59` ↔ `tools/economy_sim.py:41,52-53,56-57` ↔ `python tools/economy_sim.py` 실행 출력 표 ↔ `docs/GDD.md` 4.4.11 표(358~364줄)·296줄(역 수)·299줄(거리) |
| 호출부 | `EconomyRules.(SectionDistances|SectionStationCounts|SectionCoreStoryCounts|SectionStoryLengths|EmotionIds|EmotionTunerGears|Sections|Section()` 전수 검색(`src/`, `game/`, `tests/`) |
| 테스트 | `tests/DesktopRail.Core.Tests/`에서 `IStoryHost`·`Sections`·구간 1~6 수치 리터럴(1890, 4780 …) 검색 |
| 설계 문서 | `oop_solid_analysis.md` 3절 C4(171~197줄)·C6(222~245줄)·5.2절(410~415줄), `docs/PHASE3_TECH.md` 2.1절(78~92줄), `AGENTS.md` |
| 검증 결과 | 직접 재실행하지 않았다. `.checks/checks-20261128-015425.log`(01:54:36 기록)가 변경 파일의 최종 수정 시각(`EconomyRules.cs` 01:49:25 등)보다 뒤라서 이번 변경에 대한 결과로 보고 읽었다: ① 9/9, ② 271/271, 빌드 경고 0, KeyProbe PASS, 경제 시뮬레이터 = 기준 출력. 9 + 271 = 280으로 HANDOFF의 "기존 280개"와 맞다. |

### 확인한 사실 요약
- **`IStoryHost` ↔ 실제 사용 멤버: 12개 1:1 일치.** StoryEngine 3개 파일이 쓰는 멤버는 `Section`(8회), `SectionStops`(10), `ElapsedSeconds`(12), `Gears`(2), `MaxUnlockedSection`(1, `StoryEngine.cs:318`), `TotalStops`(1, `StoryEngine.Progress.cs:277`), `StallCount`(1, `StoryEngine.cs:559`), `CanAdvanceSection`·`AdvanceSection`(`:540`), `CanSpendGears`(`:475`), `SpendGears`(`:529`), `AddCrew`(`:538`, `:657`)뿐이다. 누락·과잉 멤버 없음. `sim`을 `TrainSimulation`으로 되돌려 캐스팅하는 곳도 없다.
- **기본 매개변수 일치.** `IStoryHost.cs:20`과 `TrainSimulation.cs:552`의 `AddCrew` 기본값(`kind = CrewKind.Story`, `autoAssignIfFree = true`, `preferredZone = null`)이 같다.
- **`SectionDefinition` 7행 × 7필드 전부 일치**(아래 표). 핵심 사연 합 2+5+8+8+11+10+10 = 54(주석 "총 54개"와 GDD 306줄과 일치), 역 수 합 33(GDD 296줄과 일치).

| k | Distance (py `SECTION_DIST` / GDD 299줄) | StationCount (py `SECTION_STATIONS` / GDD 296줄) | CoreStoryCount (sim 출력 / GDD 표) | StoryLength (py `STORY_LEN` / GDD 표) | EmotionId (py `EMOTIONS` 순서) | TunerGears (sim 출력 / GDD 표) | 결과 |
|---|---|---|---|---|---|---|---|
| 0 | 1.00 | 3 | 2 | 4 | joy = 기쁨 | 140 | 일치 |
| 1 | 1.25 | 4 | 5 | 5 | curiosity = 호기심 | 1,890 | 일치 |
| 2 | 1.50 | 4 | 8 | 5 | delight = 즐거움 | 4,780 | 일치 |
| 3 | 1.75 | 5 | 8 | 6 | sadness = 슬픔 | 7,300 | 일치 |
| 4 | 2.00 | 5 | 11 | 6 | anger = 분노 | 15,380 | 일치 |
| 5 | 2.25 | 6 | 10 | 7 | fear = 두려움 | 29,910 | 일치 |
| 6 | 2.50 | 6 | 10 | 8 | love = 사랑 | 38,420 | 일치 |

- `Index`는 0~6이 행 위치와 같다. 정적 필드 초기화 순서도 `Sections`(`:50`)가 파생 배열(`:66-71`)보다 앞이라 안전하다.
- 동작 보존: 기존 `Math.Clamp(section, 0, X.Length - 1)` → `Section(section)`의 경계(0~6)가 같고, 인터페이스 디스패치만 늘어 호출 순서·`StateMutated` 발행·스레드 모델은 바뀌지 않는다.

## 2. 지적 목록

### 1
- **심각도**: 중간
- **위치**: `src/DesktopRail.Core/EconomyRules.cs:65-71`
- **근거**: 파생 배열 6개가 `public static readonly double[]`/`int[]`/`string[]`라 원소 대입(`EconomyRules.SectionDistances[0] = 9;`)이 컴파일된다. 반면 `Sections`는 `Array.AsReadOnly`(`:50`)이고 레코드 속성은 init 전용이라 바뀌지 않는다. 지금 호출부는 두 경로를 섞어 쓴다: `MaxLevel`·`MaxCabins`·`StationOccupancyMultiplier`·`StationName`·`RequiredSectionStops`·`EmotionTunerCost`는 `Sections`, `TrainSimulation.cs:110,116,148,365`·`TrainSimulation.Snapshot.cs:85`·`StoryScriptLoader.cs:154,155,268,315`·`ArrivalPreview.cs:79`는 배열. 현재 원소 대입 코드는 없음(전수 검색 확인).
- **문제**: 변경 전에도 배열은 가변이었지만 출처가 하나였다. 이제는 표와 사본이 둘이라, 누가(테스트 포함) 배열 원소를 바꾸면 "단일 출처: Sections"(`:65` 주석)가 깨지고 같은 구간의 역 수가 `StationName`과 `NextStationIndex`에서 서로 다르게 나오는 식의 조용한 분기가 생긴다.
- **제안**: 파생 필드 타입을 `System.Collections.Immutable.ImmutableArray<T>`로 바꾼다(`[...]` 인덱서와 `.Length`가 있어 기존 호출부·테스트가 소스 수정 없이 컴파일된다). 설계 문서 C4의 "계산 프로퍼티"(`oop_solid_analysis.md:191`)는 매 접근마다 배열을 새로 만들어 `Tick` 경로(`TrainSimulation.cs:148`)에 할당을 늘리므로, 필드로 둔 이번 선택 자체는 유지하는 편이 낫다.

### 2
- **심각도**: 중간
- **위치**: `tests/DesktopRail.Core.Tests/EmotionTunerPanelTests.cs:117-118`, `StoryEngineTests.cs:48-49,493` (대표), 신규 테스트 없음
- **근거**: 구간 1~6의 수치 리터럴(1890, 4780, 7300, 15380, 29910, 38420)을 검사하는 테스트가 하나도 없다(`grep` 결과 0건). 기존 테스트는 `EconomyRules.EmotionTunerGears[0]`처럼 **배열 값 자체를 기대값으로** 쓰므로 표에 오기가 있어도 함께 바뀌어 통과한다. `run_checks.ps1`의 "경제 시뮬레이터 = 기준 출력"은 `economy_sim.py` 출력만 비교하고 C# 표와는 대조하지 않는다.
- **문제**: 5.2절이 C4의 보호를 "강함 + `economy_sim.py` 표 대조"로 적었지만, 자동으로 대조되는 것은 없다. "기존 280개 무수정 통과"는 이번 전사(轉寫)의 정확성을 증명하지 못한다(이번에는 위 1절 표처럼 수동 대조로 일치를 확인했다).
- **제안**: `Category=Data` 또는 일반 테스트로 `SectionDefinitionTests`를 추가한다. ① GDD 4.4.11 값 7행을 리터럴로 단언, ② `Sections.Count == 7`·`Sections[i].Index == i`, ③ 합계 54/33, ④ 6개 파생 배열이 `Sections` 투영과 같음(`Assert.Equal(Sections.Select(s => s.Distance), SectionDistances)`), ⑤ `Section(-1).Index == 0`, `Section(99).Index == 6`. 한 걸음 더 가면 `tools/economy_sim.expected.txt`의 첫 표(사연 수 × 길이, 톱니)를 읽어 `Sections`와 비교하는 Data 테스트로 C#↔Python 대조를 자동화할 수 있다.

### 3
- **심각도**: 중간
- **위치**: `docs/PHASE3_TECH.md:82-89`, `:110-136`
- **근거**: 2.1절 "`EconomyRules` 단일 권위 출처"의 코드 블록이 여전히 병렬 배열 정의와 옛 수치(`SectionCoreStoryCounts = { 4, 7, 8, 9, 8, 9, 7 }` 총 52개, `EmotionTunerGears = { 120.0, 570.0, … }`)와 `Math.Clamp(section, 0, SectionDistances.Length - 1)` 공식을 보여 준다.
- **문제**: 수치는 이번 변경 전부터 낡았지만(사전 존재), 이번 변경으로 **구조**(정준 정의가 `SectionDefinition` 표, 배열은 파생 사본)까지 문서와 달라졌는데 diff에 문서 갱신이나 "문서 후속" 표시가 없다. AGENTS.md 기준 문서 갱신 원칙과 어긋난다.
- **제안**: 2.1절 코드 블록을 `SectionDefinition`/`Sections`/`Section(k)`와 현재 수치로 바꾸고, "파생 배열은 호환용 사본, 정의는 `Sections`" 한 줄을 넣는다. finish-unit 단계에서 처리해도 되지만 HANDOFF에 후속으로 적어 둔다.

### 4
- **심각도**: 낮음
- **위치**: `src/DesktopRail.Core/EconomyRules.cs:154`, `:162`, `:238`, `:247`
- **근거**: 변경 전 `MaxLevel`·`MaxCabins`·`StationName`의 `k`는 `Math.Clamp`로 얻은 **위치**였다. 이제 `Section(section).Index`, 즉 **레코드에 손으로 적은 필드**다.
- **문제**: 행 위치와 `Index`가 중복 정보가 되었다. 나중에 행을 끼워 넣거나 복사하다 `Index`를 틀리게 적으면 상한 레벨·선실 수·역 이름이 조용히 다른 구간 값이 된다. 현재 값(0~6)은 정확하다.
- **제안**: 지적 2의 `Sections[i].Index == i` 불변식 테스트로 막는다. 또는 정적 생성 시 검사(`Debug.Assert`나 정적 생성자에서 불일치 시 예외)를 둔다.

### 5
- **심각도**: 낮음
- **위치**: `src/DesktopRail.Core/Story/EmotionTunerPanel.cs:38`, `:142`
- **근거**: `Evaluate(StoryEngine story, TrainSimulation sim)`와 `UnlockedState(..., TrainSimulation sim)`가 `TrainSimulation`을 직접 받는다. 본문에서 쓰는 것은 `story.GetEmotionTunerStatus(sim)`(이제 `IStoryHost`를 받음)과 `sim.MaxUnlockedSection`(`:57-58`)뿐이며 둘 다 `IStoryHost`에 있다. `Story/` 폴더에서 `TrainSimulation` 직접 의존이 남은 곳은 이 파일뿐이다(103줄은 주석).
- **문제**: C6 1단계 목적("스토리 테스트는 경량 구현을 넘길 수 있다", `IStoryHost.cs:5`)이 조율 패널 테스트에는 아직 적용되지 않는다. 동작 영향은 없다.
- **제안**: 두 시그니처를 `IStoryHost`로 바꾼다. `TrainSimulation`이 암시적으로 변환되므로 `GameSession`·게임 계층·`EmotionTunerPanelTests` 호출부는 수정이 필요 없다. 이번 범위에서 일부러 뺐다면 HANDOFF에 이유를 남긴다.

### 6
- **심각도**: 낮음
- **위치**: `src/DesktopRail.Core/Story/IStoryHost.cs:20`
- **근거**: StoryEngine의 `AddCrew` 호출 2곳(`StoryEngine.cs:538`, `:657`)은 모두 `(id, name, preferredZone: …)`만 넘긴다. `kind`·`autoAssignIfFree`는 쓰지 않는다. 기본값은 인터페이스와 `TrainSimulation.cs:552`에 두 벌로 적혀 있다.
- **문제**: ① ISP 관점에서 쓰지 않는 매개변수 2개가 계약에 들어 있다(경량 구현도 이를 구현해야 함). ② C#은 기본값을 **호출 식의 정적 타입**에서 가져오므로, 나중에 한쪽 기본값만 바꾸면 `IStoryHost`로 부를 때와 `TrainSimulation`으로 부를 때 결과가 달라진다. 현재는 같아서 문제없다.
- **제안**: 지금처럼 `TrainSimulation`의 공개 시그니처를 그대로 옮겨 암시적 구현을 쓰는 것은 "시그니처만 바뀜" 원칙에 맞으므로 유지해도 된다. 다만 `IStoryHost.cs:20`에 "기본값은 `TrainSimulation.AddCrew`와 같게 유지" 주석을 달거나, 2단계에서 `bool AddStoryCrew(string id, string name, ZoneType? preferredZone)`처럼 좁히고 `TrainSimulation`에서 명시적 구현으로 위임하는 방안을 검토한다.

### 7
- **심각도**: 낮음
- **위치**: `docs/ai-log/assets/oop-analysis/oop_solid_analysis.md:177-191` (C4 예시), `:229-236` (C6 예시)
- **근거**: C4 예시 레코드는 `(Index, Distance, StationCount, CoreStoryCount, StoryLength, TunerGears, BiomeId)`이고 역 이름을 장 JSON으로 옮기라고 했다. 구현은 `BiomeId` 없이 `EmotionId`를 넣었고 역 이름 하드코딩(`EconomyRules.cs:236-247`)은 그대로다. 파생 배열은 "계산 프로퍼티"가 아니라 필드다. C6 예시 인터페이스에는 `MaxUnlockedSection`·`CanSpendGears`·`AddCrew`의 `preferredZone`이 없지만 구현에는 있다(실사용 확인 결과 구현 쪽이 맞다).
- **문제**: 설계 문서와 다른 결정이 코드에만 있고 어디에도 표시되지 않았다. 다음 작업자가 문서 예시를 기준으로 C4 2단계(바이옴·역 이름 이동)를 하다 혼동할 수 있다.
- **제안**: AI 활용 로그나 HANDOFF에 "C4는 수치 표만(바이옴·역 이름 JSON 이동은 보류, 오너 판단 필요 — 문서 C4 '불확실' 항목), `EmotionId` 추가, 파생은 필드; C6 인터페이스는 실사용 기준으로 12멤버" 정도를 남긴다.

### 8
- **심각도**: 낮음
- **위치**: `src/DesktopRail.Core/ArrivalPreview.cs:70`, `:79`; `TrainSimulation.cs:29`, `:89`; `TrainSimulation.Snapshot.cs:56`; `StoryScriptLoader.cs:69-71`; `Codex/CodexLoader.cs:184-185`; `game/JournalView.cs:329`
- **근거**: 이 호출부들은 "구간 개수"를 `SectionDistances.Length`로 얻거나 `Math.Clamp(..., SectionDistances.Length - 1)`을 손으로 반복한다(`ArrivalPreview.cs:79`는 `Section(section).Distance`와 같은 일을 직접 함). `JournalView.cs:329`는 `SectionCoreStoryCounts[sim.Section]`을 보정 없이 인덱싱하지만 `sim.Section`은 생성자·스냅샷 복원에서 항상 0~6으로 보정되므로 범위 밖 접근은 없다.
- **문제**: 동작 문제는 없다. 다만 구간 수 의미를 "거리 배열 길이"로 표현하는 곳이 남아 C4의 의도(구간 정보는 표 한 곳)가 호출부까지는 닿지 않았다.
- **제안**: 이번 커밋 범위(동작 변경 없음·호출부 무수정)에서는 그대로 두는 것이 맞다. 후속으로 `EconomyRules.SectionCount => Sections.Count` 또는 `Sections.Count`, `Section(k).Distance` 등으로 옮기고, 다 옮긴 뒤 파생 배열에 `[Obsolete]`를 붙여 테스트만 남기는 순서를 권한다.

### 9
- **심각도**: 낮음
- **위치**: 신규 테스트 없음 (`tests/DesktopRail.Core.Tests/`에 `IStoryHost` 참조 0건)
- **근거**: `IStoryHost.cs:4-5` 주석은 "스토리 테스트는 경량 구현을 넘길 수 있다"고 하지만 그런 구현이 하나도 없다. 기존 테스트는 모두 `TrainSimulation`을 그대로 넘긴다(5.2절 계획과 일치).
- **문제**: 인터페이스가 실제로 `TrainSimulation` 없이도 충분한지(예: `TryUnlockEmotion`이 `CanSpendGears` → `SpendGears` → `AddCrew` → `CanAdvanceSection`/`AdvanceSection` 순서로만 호스트를 건드리는지)가 테스트로 확인되지 않는다. 5.2절 완료 기준은 "기존 테스트 무수정 통과"라 필수는 아니다.
- **제안**: 호출 기록을 남기는 `FakeStoryHost` 하나로 ① `TryUnlockEmotion` 성공 시 호출 순서와 `SpendGears` 금액, ② 톱니 부족 시 `SpendGears`·`AdvanceSection`이 불리지 않음, ③ `StallCount`로 `OnFuelStalled` 이벤트 발동을 확인하는 테스트 2~3개를 추가하면 C6 1단계의 효용이 증명된다.

## 3. 불확실 항목

- **영문 `EmotionId`의 권위 출처**: `economy_sim.py:41`과 GDD 4.4.11은 한글 감정명만 쓴다. 영문 ID 7개는 순서상 한글 이름과 대응하고 HEAD의 `EmotionIds`·`PHASE3_TECH.md:87`과 같지만, 1~6구간 장 JSON이 아직 없어(`game/data/story_ch0.json`만 `joy` 사용) 데이터와 대조하지 못했다. 이번 변경으로 값이 바뀌지 않은 것은 확인했다.
- **검증 재실행**: `run_checks.ps1`를 직접 돌리지 않고 기존 로그(`.checks/checks-20261128-015425.log`)를 읽었다. 로그 시각이 변경 파일 수정 시각보다 늦다는 것까지만 확인했다.
- **게임 계층(`game/`)의 StoryEngine 호출부**: 하나씩 읽지는 않았다. 로그상 게임 빌드 경고 0 통과이고 `TrainSimulation` → `IStoryHost` 암시적 변환이라 소스 영향은 없다고 판단하지만, 리플렉션·`dynamic` 사용 여부는 확인하지 않았다.

## 4. 주요 설계 결정별 동의 / 반대

- `IStoryHost` 멤버를 설계 문서 예시가 아니라 실제 사용 12멤버로 정한 것: **동의** (문서 예시에 없던 `MaxUnlockedSection`·`CanSpendGears`·`preferredZone`이 실제로 필요함).
- 기존 테스트가 `TrainSimulation`을 그대로 넘기도록 암시적 구현만 쓴 것: **동의** (테스트 무수정 원칙과 맞음).
- `IStoryHost`를 `DesktopRail.Core.Story` 네임스페이스에 둔 것: **동의** (소비자 쪽에 둔 DIP 배치. `GameSession.cs`·`Snapshots.cs`가 이미 같은 `using`을 써서 새 순환은 아님).
- `EmotionTunerPanel`을 `TrainSimulation` 의존으로 남긴 것: **반대** (같은 이유로 `IStoryHost`를 받을 수 있고 호출부 수정도 없음, 지적 5).
- 구간 정의를 `SectionDefinition` 레코드 + `Array.AsReadOnly` 표로 모은 것: **동의**.
- `EmotionId`를 경제 표에 같이 넣고 `BiomeId`·역 이름 이동은 미룬 것: **동의** (단, 문서에 표시 필요, 지적 7).
- 파생 배열을 계산 프로퍼티가 아니라 정적 필드로 둔 것: **동의** (Tick 경로 할당 방지). 타입을 가변 배열로 둔 것: **반대** (`ImmutableArray<T>` 권장, 지적 1).
- `Section(k)`를 Clamp 진입점으로 두고 내부 함수의 위치 `k`를 `Index` 필드로 바꾼 것: **조건부 동의** (불변식 테스트가 있을 때, 지적 4).
- 새 테스트 없이 "기존 280개 무수정 통과"만 완료 기준으로 삼은 것: **반대** (구간 1~6 오기를 잡지 못함, 최소 `SectionDefinition` 표 테스트 필요, 지적 2).
