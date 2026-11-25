# 객체 지향 패턴·SOLID 적용 분석 (project-rail)

- 작성: Claude Opus 5.5 워커, 2026-11-26
- 대상 커밋: `06cee42` (브랜치 `tunde02/kelp`)
- 범위: `src/DesktopRail.Core`, `src/DesktopRail.Windows`, `game/`, `tests/` 전체 읽기 + `AGENTS.md`, `docs/GDD.md`, `docs/PHASE3_TECH.md`
- 성격: 읽기 전용 분석. 코드는 고치지 않았고 테스트도 돌리지 않았다(바꾼 코드가 없으므로).
- 줄 번호는 위 커밋 기준이다.

---

## 0. 한눈에 보기

**결론부터:** 이 코드베이스는 interface가 하나도 없지만, "객체 지향이 부족하다"기보다 **경계는 이미 잘 그어져 있고, 경계 안쪽의 큰 클래스와 흩어진 구역(Zone) 지식이 비용을 만드는 상태**다.

- 잘 된 것: Core가 Godot·시계·파일에 의존하지 않고 시간을 인자로 받는다. `GameSession`은 이미 Facade이고, `TrainSimulation`/`StoryEngine`은 C# 이벤트(Observer)로 이어져 있다. `SessionFrameGuard`·`ArrivalSequence`·`UpgradePreview` 같은 순수 계산 클래스가 따로 떨어져 있다.
- 비용이 드는 것: (1) 구역 이름·색·수치가 7개 파일의 `switch`와 배열 4~5벌에 흩어져 있다. (2) `TrainSimulation`(1143줄)·`StoryEngine`(1089줄)·`Main`(partial 11개, 필드 약 90개)이 역할을 여럿 갖는다. (3) Phase 3D 저장이 들어갈 자리(`Main`)가 이미 파일·시계·OS 리스너를 직접 쥐고 있다.

**상위 5개 추천(우선순위 순)**

| 순위 | 추천 | 시점 | 작업량 |
|---|---|---|---|
| 1 | 저장을 `ISaveStore`(파일 접근만) + `SaveRepository`(복구 정책, Core)로 나눠 3D에서 바로 만든다 | 3D와 함께 | M |
| 2 | 3D 오디오·정산 배지는 `GameSession` 도메인 이벤트를 구독하는 별도 클래스로 만들고 `Main`에 넣지 않는다 | 3D와 함께 | S~M |
| 3 | 구역 표시 정보(이름·색·팔레트)를 `ZonePresentation` 표 하나로 모은다(스킨 대비) | 3D 직전·직후 | S |
| 4 | `TrainSimulation`에서 미리보기 계산·스냅샷 변환·승무원 배치를 떼어 낸다(동작 변경 없음, 테스트로 보호) | 3D 직후 | M |
| 5 | 확장 패널 5탭을 `IPanelTab` + `PanelContext`로 묶어 `Main`의 뷰 분기를 없앤다 | 수직 슬라이스 뒤 | L |

---

## 1. 사전 조사 결과 검증

| 사전 조사 항목 | 판정 | 근거·보정 |
|---|---|---|
| Core는 Godot에 의존하지 않고 시간을 인자로 받는다 | 맞음 | `GameSession.SettleOffline(DateTimeOffset utcNow, …)` `src/DesktopRail.Core/GameSession.cs:217`, `SessionFrameGuard.ProcessFrame(…, DateTimeOffset utcNow, …)` `src/DesktopRail.Core/SessionFrameGuard.cs:60`. `InputMinuteLog.Add(int[], DateTime now)`도 인자로 받는다 `src/DesktopRail.Core/InputMinuteLog.cs:19`. |
| interface·abstract class가 없다 | 맞음 | `src`·`game`·`tests`에서 `interface`/`abstract class` 검색 결과 0건. |
| `TrainSimulation.cs` 1143줄 | 맞음 | 주행 FSM(`:247`~`:370`), 업그레이드·증설(`:489`~`:531`), 미리보기 계산(`:534`~`:741`), 연료 구매·톱니 소비(`:744`~`:776`), 승무원(`:781`~`:881`), 오프라인(`:887`~`:946`), 스냅샷(`:949`~`:1080`), 개발용(`:1083`~`:1118`). |
| `StoryEngine.cs` 1089줄 | 맞음 | 상태 컬렉션만 15개 이상(`src/DesktopRail.Core/Story/StoryEngine.cs:19`~`:45`). |
| `Main` partial 11개, 필드 81개 | 대체로 맞음(필드 수 보정) | 파일 11개 맞음. 필드는 세는 방식에 따라 **약 90~98개**(정규식으로 센 근사치, `const`·`enum` 제외). 81보다 많다. |
| `ZoneType` switch가 7개 파일에 흩어져 있다 | 맞음, 더 심함 | `switch` 기준: `EconomyRules.cs:87,96,111`, `TrainSimulation.cs:565,696`, `InteriorView.cs:269,293,400`, `InteriorView.Tooltip.cs:161,168`, `CrewView.cs:659`, `ExteriorView.cs:568`, `UiStyle.cs:42,51`. 여기에 **switch가 아닌 중복 표**가 더 있다: 구역 이름이 4곳에 3가지 표기(`game/Main.cs:102` "여관", `game/InteriorView.cs:75`·`game/UiStyle.cs:55` "여관/객차", `game/ResourceView.cs:19` "여관 / 객차"), 구역 색이 3곳(`game/Main.cs:103`, `game/ResourceView.cs:38`, `game/UiStyle.cs:42`). |
| `StoryEffectType` switch가 있다 | 맞음 | 적용 `StoryEngine.cs:1002`, 검증 `StoryScriptLoader.cs:367`, 도감 `CodexLoader.cs:237`. 같은 4종을 세 곳이 따로 안다. |
| 뷰가 `TrainSimulation`·`GameSession` 전체를 받는다 | 맞음 | `InteriorView.Draw(…, TrainSimulation sim, …)` `game/InteriorView.cs:190`, `HandleInput(…, TrainSimulation sim, …)` `:81`, `CrewView.Draw(…, GameSession session, …)` `game/CrewView.cs:290`, `JournalView.cs:316`, `CodexView.cs:200`. 뷰가 입력 처리 중 상태를 직접 바꾼다: `sim.TryUpgrade` `InteriorView.cs:102`, `sim.TryAddCar` `:110`, `sim.TryBuyFuel` `:125`, `sim.TryAssignCrew` `CrewView.cs:262`. |
| `Main`이 `File`, `DateTime.Now`, `DesktopListener`를 직접 쓴다 | 맞음 | `File.ReadAllText` `game/Main.Init.cs:143`, UI 설정 원자적 쓰기 `game/Main.MiniTab.cs:50-51`, `DateTimeOffset.UtcNow` `game/Main.cs:123,225`·`game/Main.Init.cs:116`, `DateTime.Now` `game/Main.cs:261`, `new DesktopListener(_counter)` `game/Main.Init.cs:225`. |
| SaveService는 3D 예정 | 맞음 | `docs/PHASE3_TECH.md:31`, 4.3절(`:369`~`:399`). |

**사전 조사에 없던 사실(보충)**
- `GameSession`은 이미 **Facade**다. 주석에도 "Core 통합 세션 파사드"라고 적혀 있다(`src/DesktopRail.Core/GameSession.cs:7`). 이벤트 구독·재구독, 오프라인 정산, 저장 스냅샷을 한 경계로 묶는다(`:33`~`:39`).
- **Observer도 이미 있다.** `TrainSimulation`의 `StepElapsed`·`StationArrived`·`FuelStalled`·`SectionAdvanced`·`StateMutated`(`TrainSimulation.cs:137`~`:141`)를 `GameSession`이 구독해 `StoryEngine`에 넘긴다. `IsDirty`도 이벤트로 세운다(`GameSession.cs:37-38`).
- 감정은 이미 **데이터 주도**다. 감정 정의는 대본 JSON(`StoryChapterData.Emotion`)에서 오고, `EconomyRules.EmotionIds`(`EconomyRules.cs:38`)는 로더가 대본과 대조하는 검증용이다(`StoryScriptLoader.cs:246`). 감정 8종 확장에 코드 분기는 거의 필요 없다.
- 구역은 **4개로 고정될 가능성이 높다.** GDD 4.1이 구역을 키보드 4그룹과 1:1로 묶는다(`docs/GDD.md:62`~`:79`, `EconomyRules.ToKeyGroup` `EconomyRules.cs:85`). "새 구역 종류 추가"보다 "스킨으로 칸 색 조합을 통째로 바꾸기"(`docs/GDD.md` 6.1절)와 "장식 칸 증설"(4.4.6 후반 소비처)이 실제 확장 축이다. 이 점이 아래 판단을 크게 바꾼다.

---

## 2. 원칙별 현황 (S·O·L·I·D)

### S — 단일 책임 원칙: **부분 위반 (큰 클래스 3개)**
- 지킨 곳: 순수 계산이 작은 클래스로 떨어져 있다. `SessionFrameGuard`(H1 프레임 계약만, `SessionFrameGuard.cs:31`), `ArrivalSequence`·`StationApproachMath`(정차 연출 수학), `EmotionTunerPanel`(조율 카드 상태 계산, `Story/EmotionTunerPanel.cs`), `SnapshotJson`(직렬화·값 정화, `Snapshots.cs:140`).
- 어긴 곳:
  - `TrainSimulation`이 주행 FSM·경제 생산·업그레이드·미리보기·승무원·오프라인·스냅샷을 모두 갖는다(1절 표의 줄 범위). 특히 미리보기 계산(`:534`~`:741`, 약 200줄)은 상태를 바꾸지 않는 읽기 전용 계산인데 같은 클래스에 있다.
  - `StoryEngine`이 트리거 평가(`:867`), 효과 적용(`:998`), 일지(`:1033`), 컷신·말풍선 큐(`:245`~`:337`), 이벤트 정차 추적(`:182`~`:240`), 감정 해금(`:552`), 스냅샷(`:602`~`:768`)을 갖는다.
  - `Main`은 창 상태, 입력, 메뉴, 버프 시각화(`_barDisplay` 등 `game/Main.cs:95`~`:98`), 프레임 진행(`:208`~`:300`), 파일 I/O, 개발 도구를 한 클래스의 필드 90여 개로 공유한다. partial로 파일은 나눴지만 책임은 나뉘지 않았다.

### O — 개방·폐쇄 원칙: **경제·서사 데이터는 지킴, 구역 표시는 위반**
- 지킨 곳: 사연·이벤트·앰비언트·감정·도감이 JSON 데이터다(`game/data/story_ch0.json`, `codex_ch0.json`). 장(chapter)이 늘어도 `StoryEngine(IReadOnlyList<StoryChapterData>)`(`StoryEngine.cs:52`)는 그대로다.
- 어긴 곳:
  - 구역 표시 정보를 바꾸려면(스킨, 이름 표기 통일) `UiStyle`·`InteriorView`·`ExteriorView`·`CrewView`·`ResourceView`·`Main`을 다 열어야 한다(1절 표).
  - 구간 수치가 **병렬 배열 5벌**이다: `SectionDistances`·`SectionStationCounts`(`EconomyRules.cs:31-32`), `SectionCoreStoryCounts`·`SectionStoryLengths`(`:35-36`), `EmotionTunerGears`(`:39`). 정류장 이름은 0구간만 코드에 박혀 있다(`EconomyRules.StationName` `:177`~`:192`). 구간·바이옴이 늘 때 한 구간의 정보를 여러 곳에서 맞춰야 한다.
  - 스토리 효과 4종이 세 곳의 switch에 있다(1절). 효과 종류가 늘면(GDD 4.2·4.4.6의 외형 보상·장식품·기억 조각 앨범) 세 곳을 같이 고쳐야 한다.

### L — 리스코프 치환 원칙: **해당 없음(상속이 거의 없음)**
- 상속은 Godot 노드(`Main : Node2D`, `game/Main.cs:25`)뿐이고 Core 클래스는 거의 모두 `sealed`다(`TrainSimulation` `:86`, `GameSession` `:11`, `StoryEngine` `:11`). 치환 관계가 없으니 어길 일도 없다. 이것은 좋은 상태로 본다. 아래 제안에서도 상속 대신 interface와 데이터 표를 쓴다.

### I — 인터페이스 분리 원칙: **위반 (뷰가 넓은 표면을 받음)**
- interface 자체가 없어서 "분리된 interface"도 없다. 실제로 필요한 표면은 작다.
  - `ExteriorView`는 `TrainSimulation`의 `MotionState`·`DistanceProgress`·`CurrentLegDistance`·`CurrentSpeedMultiplier`·`TotalStops`·`OrderedCars` 정도만 읽는다(`game/ExteriorView.cs:74`~`:93`, `:528`, `:555`). 그런데 `TryUpgrade`·`GrantResources`(공개, `TrainSimulation.cs:1083`)까지 부를 수 있는 객체 전체를 받는다.
  - `StoryEngine`이 `TrainSimulation`에서 쓰는 것은 읽기 7개(`Section`, `SectionStops`, `ElapsedSeconds`, `StallCount`, `TotalStops`, `Gears`, `MaxUnlockedSection`)와 쓰기 4개(`AddCrew`, `SpendGears`, `AdvanceSection`, `CanSpendGears`/`CanAdvanceSection`)뿐이다(`StoryEngine.cs` 내 `sim.` 사용 집계).
- `Tick(double dtSeconds, double[] groupMultipliers)`(`TrainSimulation.cs:222`)는 "길이 4 배열"을 런타임에 검사한다(`:225`). 타입으로 표현할 수 있는 계약을 배열로 받는 것은 작은 ISP·타입 안전 문제다.

### D — 의존 역전 원칙: **Core↔시간은 모범, 게임 계층↔인프라는 위반**
- 모범: Core가 시계를 주입받는 대신 **시간을 값으로 받는다**. 테스트가 `DateTimeOffset`을 그냥 넘기면 되므로 `IClock`보다 더 단순하고 강하다(`SessionFrameGuardTests.cs` 525줄이 그 덕을 본다).
- 위반:
  - `Main`이 파일(`Main.Init.cs:143`, `Main.MiniTab.cs:32-51`, `Main.Menus.cs:377`), 시계(`Main.cs:123,225,261`), OS 리스너(`Main.Init.cs:225`)를 직접 만든다. 3D 저장이 같은 방식으로 들어오면 저장 복구 규칙(L11: `.bak` 폴백, 손상 파일 격리, 미래 스키마 읽기 전용, `PHASE3_TECH.md:391`~`:394`)을 자동 테스트할 수 없다.
  - `StoryEngine`이 구체 클래스 `TrainSimulation`에 읽기·쓰기로 의존한다(`TryUnlockEmotion`이 `sim.SpendGears`·`sim.AddCrew`·`sim.AdvanceSection`을 차례로 호출, `StoryEngine.cs:581`~`:592`).

---

## 3. 적용 후보 목록

각 후보: 위치 / 문제 / 패턴·원칙 / 바꾼 뒤 모습 / 작업량 / 위험 / 테스트 영향.

### C1. 저장 경계: `ISaveStore` + `SaveRepository` (DIP, 3D 신규)
- **위치**: 3D에서 새로 만들 `game/SaveService.cs`(계획, `PHASE3_TECH.md:31`). 지금 있는 UI 설정 저장 `game/Main.MiniTab.cs:28-55`.
- **문제**: L11 복구 규칙은 경우의 수가 많다(정상, `.bak`만 있음, `.tmp`만 남음, 손상 JSON, 미래 스키마). 이것을 `Godot.FileAccess`나 `System.IO.File`을 직접 쓰는 Godot 클래스에 넣으면 xUnit으로 못 돌리고, 실기에서 파일을 일부러 망가뜨려 확인해야 한다. UI 설정 저장도 같은 "tmp 쓰고 Move" 코드를 따로 갖고 있다(`Main.MiniTab.cs:50-51`).
- **패턴**: 의존 역전 + 작은 포트(port) 하나. 파일 접근만 interface로 빼고, 복구 정책은 Core의 순수 클래스로 둔다.
- **바꾼 뒤 모습**:
  ```csharp
  // Core: 파일 시스템의 '필요한 만큼'만
  public interface ISaveStore
  {
      string? ReadText(string name);              // 없으면 null
      void WriteAtomic(string name, string text); // tmp → Replace(+bak)
      void Quarantine(string name, string newName);
  }

  // Core: L11 정책(테스트 대상)
  public sealed class SaveRepository(ISaveStore store)
  {
      public SaveLoadResult Load();   // Ok / RecoveredFromBackup / Corrupt / FutureSchema(ReadOnly)
      public void Save(SaveGameSnapshot snap) => store.WriteAtomic("save.json", SnapshotJson.Serialize(snap));
  }

  // game: 실제 파일 (얇게)
  public sealed class UserDirSaveStore : ISaveStore { /* user:// → File.Replace */ }
  // tests: 메모리
  sealed class InMemorySaveStore : ISaveStore { public Dictionary<string,string> Files = new(); … }
  ```
- **작업량**: M (새 코드 위주, 기존 코드 수정은 `Main.MiniTab.cs` 정도).
- **위험**: 낮음. 새 기능이라 기존 동작을 바꾸지 않는다. `File.Replace`의 원자성은 실제 파일 구현에만 있으므로 Windows 실측 1회는 필요하다.
- **테스트 영향**: L11 다섯 경우를 xUnit으로 추가할 수 있다. 기존 `SaveSnapshotTests.cs`(직렬화)는 그대로.

### C2. 3D 오디오·정산 배지는 도메인 이벤트 구독자로 (Observer, SRP)
- **위치**: 3D 신규 `game/AudioController.cs`, `game/OfflineReportOverlay.cs`(계획). 지금 정산 처리 `game/Main.cs:226-258`.
- **문제**: GDD 6.2의 SFX(정류장 도착 종소리, 버프 활성화, UI 조작음)와 정산 배지를 `Main._Process`에서 "이전 프레임 값과 비교"로 감지하면 `Main`이 또 커진다. 이미 정산 토스트가 `hadReportableOffline`/`prevPendingOfflineSec`를 프레임마다 비교하는 방식이다(`Main.cs:226-227`, `:255-258`). 큰 dt 한 프레임에 정차가 여러 번 일어나면(1초 스텝 분할, `TrainSimulation.cs:239-244`) 비교 방식은 몇 번 도착했는지 놓친다.
- **패턴**: Observer. Core에는 이미 이벤트가 있으니 **`GameSession`이 바깥용 이벤트를 다시 내보내고**, 오디오·배지는 그것을 구독하는 별도 클래스로 만든다. 전역 이벤트 버스는 쓰지 않는다(4절).
- **바꾼 뒤 모습**:
  ```csharp
  // GameSession (Core)
  public event Action<StationArrivalEventArgs>? StationArrived;   // 내부 OnStationArrived 끝에서 발행
  public event Action<EmotionUnlockResult>? EmotionUnlocked;
  public event Action<OfflineSettlement>? OfflineSettled;

  // game/AudioController.cs (Node)
  public void Attach(GameSession s)
  {
      s.StationArrived += _ => PlaySfx(Sfx.StationBell);
      s.EmotionUnlocked += r => { if (r.Succeeded) PlaySfx(Sfx.Unlock); };
  }
  public override void _ExitTree() { /* 구독 해제 */ }
  ```
  `NarrativePresentation.PlaySound`(쿨다운 반영 결과, `StoryEngine.cs:904`)는 이미 "소리를 낼지"를 Core가 결정해 둔 값이니 그대로 쓴다.
- **작업량**: S~M.
- **위험**: 중간. 이벤트 순서가 H-1 계약(시간 이벤트 → 정차 판정 순서, `GameSession.cs:186-188`)에 걸려 있다. 바깥용 이벤트는 `StoryEngine` 처리 **뒤에** 발행해야 한다. 구독 해제를 잊으면 세션 교체(재로드) 때 이전 세션 이벤트가 남는다.
- **테스트 영향**: Core 쪽 이벤트 발행 순서와 횟수(큰 dt에서 정차 N번 → 이벤트 N번)를 xUnit으로 검증할 수 있다. 기존 테스트는 영향 없음.

### C3. 구역 표시 정보 표: `ZonePresentation` (데이터 테이블, OCP·DRY)
- **위치**: `game/UiStyle.cs:42-58`, `game/Main.cs:102-106`, `game/ResourceView.cs:19,38`, `game/InteriorView.cs:75,269-275`, `game/ExteriorView.cs:568-573`, `game/InteriorView.Tooltip.cs:161-166`.
- **문제**: 구역 이름이 4곳에 3가지 표기, 강조색이 3곳, 차체·실내 팔레트가 2곳에 따로 있다. GDD 6.1은 "스킨은 칸별 색 조합을 통째로 바꾼다"고 한다. 지금 구조로는 스킨 하나에 파일 5개를 고쳐야 하고, 이름 표기 불일치는 이미 생겼다.
- **패턴**: 데이터 테이블(Type Object에 가까움). 구역마다 클래스를 만들지 않고, `ZoneType`을 키로 하는 읽기 전용 표 하나를 둔다. 스킨은 표를 통째로 바꾸는 값이다.
- **바꾼 뒤 모습**:
  ```csharp
  // game/ZonePresentation.cs
  public sealed record ZoneLook(string Name, string ShortName, string GlossaryKey,
                                Color Accent, Color Body, Color Roof, Color WindowLit,
                                Color InteriorWall, Color InteriorLight, Color Shell);

  public sealed class TrainSkin
  {
      private readonly ZoneLook[] _looks;            // index = (int)ZoneType
      public ZoneLook this[ZoneType z] => _looks[(int)z];
      public static readonly TrainSkin TwilightDefault = new(…);
  }

  // 사용
  var look = skin[zone];
  canvas.DrawRect(r, look.InteriorWall);
  ```
  실내 소품 그리기(`InteriorView.cs:293`의 구역별 그림 switch)는 **표로 옮기지 않는다.** 그림 모양 자체가 구역마다 다른 코드이기 때문이다(4절).
- **작업량**: S.
- **위험**: 낮음. 색 값 하나를 잘못 옮기면 화면만 달라진다. `buffLvl`로 알파를 바꾸는 부분(`InteriorView.cs:271-274`)은 표에 기본색만 두고 계산은 그대로 둔다.
- **테스트 영향**: 게임 계층이라 자동 테스트 없음. `--dev-shot`(`game/Main.DevShot.cs:10-13`) 캡처를 바꾸기 전후로 비교하면 수동 회귀가 된다. 이름 표기 통일은 의도된 변경이므로 오너 확인이 필요하다("여관" vs "여관/객차" — 미니 바 공간 때문에 짧은 이름을 쓴 것일 수 있어 `ShortName`을 따로 둔다).

### C4. 구간 정의 표: `SectionDefinition` (데이터 테이블, OCP)
- **위치**: `src/DesktopRail.Core/EconomyRules.cs:31-39`(병렬 배열 5벌), `:182-198`(정류장 이름 하드코딩).
- **문제**: 한 구간의 정보(거리, 역 수, 핵심 사연 수, 사연 길이, 조율 톱니, 역 이름, 바이옴)가 배열 5개와 함수 1개에 나뉘어 있다. 1구간 이후 정류장 이름은 `"{k}구간 {idx + 1}번 정류장"`이라는 임시 값이다(`:191`, 최근 커밋 `15d9cab`에서 손봤음). 구간 1~6과 바이옴 3종이 들어오면 이 함수가 커지거나 배열 길이가 어긋나기 쉽다.
- **패턴**: 데이터 테이블. 경제 수치는 `economy_sim.py`와 맞춰야 하므로(AGENTS.md "경제 시뮬레이터 규칙") **수치는 C# 상수 표로 남기고**, 역 이름·바이옴처럼 서사 쪽 정보는 장 JSON으로 옮긴다.
- **바꾼 뒤 모습**:
  ```csharp
  public sealed record SectionDefinition(
      int Index, double Distance, int StationCount,
      int CoreStoryCount, int StoryLength, double TunerGears, string BiomeId);

  public static class EconomyRules
  {
      public static readonly IReadOnlyList<SectionDefinition> Sections = new[]
      {
          new SectionDefinition(0, 1.00, 3, 4, 4,  120.0, "twilight_viaduct"),
          new SectionDefinition(1, 1.25, 4, 7, 5,  570.0, "twilight_viaduct"),
          // …
      };
      public static SectionDefinition Section(int k) => Sections[Math.Clamp(k, 0, Sections.Count - 1)];
      // 기존 배열은 한동안 계산 프로퍼티로 남겨 호출부를 깨지 않는다
      public static double[] SectionDistances => Sections.Select(s => s.Distance).ToArray(); // (임시)
  }
  // 역 이름: StoryChapterData.StationNames (JSON) → 없으면 기존 기본값
  ```
- **작업량**: S~M.
- **위험**: 낮음~중간. 수치를 옮기다 틀리면 경제가 바뀐다. 기존 배열을 계산 프로퍼티로 남기면 호출부는 그대로다.
- **테스트 영향**: `EconomyRules` 관련 테스트(`TrainSimulationTests.cs`, `TrainSimulationPhase3Tests.cs`, `EventStationHoldTests.cs`의 28정차 등)가 수치를 지켜 준다. `python tools/economy_sim.py` 기본 출력 표가 GDD 4.4.11과 같은지도 같이 확인한다. 역 이름 이동은 대본 JSON 수정이므로 AGENTS.md 규칙상 Gemini 쪽 작업이 섞일 수 있다(불확실: 역 이름이 "대본"에 속하는지는 오너 판단).

### C5. `TrainSimulation` 분해 (SRP, 동작 변경 없음)
- **위치**: `src/DesktopRail.Core/TrainSimulation.cs` 전체.
- **문제**: 1143줄로 AGENTS.md의 800줄 기준을 넘는다. 3D에서 저장·오프라인 정산을 손대면 이 파일을 다시 읽어야 한다. 중복도 있다: 증설 미리보기가 하중·탱크 용량 공식을 다시 쓴다(`:686-694`, 원본은 `:184-193`). 공식이 바뀌면 한쪽만 고칠 위험이 있다.
- **패턴**: SRP에 따른 추출. 상태를 가진 쪽은 `TrainSimulation`에 남기고, 읽기 전용 계산과 변환을 떼어 낸다. **State 패턴은 쓰지 않는다**(4절).
- **바꾼 뒤 모습**:
  ```text
  TrainSimulation.cs          상태 + Tick/FSM + 정차 + 업그레이드 실행 + 오프라인 (≈550줄)
  TrainPreviewCalculator.cs   GetUpgradePreview / GetAddCarPreview (읽기 전용, ≈220줄)
  TrainSnapshotMapper.cs      CaptureSnapshot / FromSnapshot + 손상 값 보정 (≈140줄)
  CrewRoster.cs               AddCrew / TryAssignCrew / Unassign / SuggestCrewSlot (≈110줄)
  ```
  ```csharp
  // 공식 중복 제거
  public static double LoadMultiplierFor(int nonEngineCars) =>
      1.0 + EconomyRules.LoadPerExtraCar * Math.Max(0, nonEngineCars - 3);
  ```
  FSM 전이는 클래스로 쪼개지 않고, 흩어진 `MotionState = …` 대입 13곳(`:272`, `:284`, `:292`, `:359`, `:364`, `:393`, `:430`, `:437`, `:456`, `:462`, `:479`, `:940`, `:1110`/`:1116`)을 `private void TransitionTo(TrainMotionState next)` 하나로 모으는 정도면 충분하다. 3D 오디오(출발 기적·정차음)를 붙일 자리도 이 한 곳이 된다.
  - 공개 API(`sim.GetUpgradePreview(...)`)는 위임 메서드로 남겨 호출부를 바꾸지 않는다.
  - 파일만 나누고 싶으면 `partial class`로 먼저 나누는 것도 AGENTS.md와 맞는다. 다만 partial은 `Main`처럼 "파일은 나뉘었는데 필드는 공유"가 되므로, 미리보기·스냅샷처럼 **상태를 안 바꾸는 부분은 별도 클래스**가 낫다.
- **작업량**: M.
- **위험**: 낮음. 순수 이동이다. `TrainCar`의 `internal set`(`:13-15`)과 `internal` 개발용 메서드는 같은 어셈블리라 그대로 접근된다.
- **테스트 영향**: 가장 잘 보호된다. `UpgradePreviewTests.cs`(315줄), `SaveSnapshotTests.cs`(245줄), `TrainSimulationPhase3Tests.cs`, `EventStationHoldTests.cs`가 공개 API만 쓰므로 코드 수정 없이 통과해야 한다.

### C6. `StoryEngine` 분해 + 좁은 의존 interface (SRP, ISP, DIP)
- **위치**: `src/DesktopRail.Core/Story/StoryEngine.cs` 전체.
- **문제**: 1089줄. 큐·일지·정차 추적(사용자 확인 흐름)과 트리거 평가·효과 적용(서사 규칙)이 같은 클래스다. 구간 1~6과 감정 7종이 들어오면 트리거 조건(`CanFireEvent` `:867-886`)과 효과가 늘어날 쪽은 서사 규칙 쪽인데, 고칠 때마다 큐 코드까지 같이 읽어야 한다. `TrainSimulation`에 구체 의존해서 서사 테스트마다 실제 시뮬레이션을 돌려 정차를 만들어야 한다.
- **패턴**: SRP 추출 + 좁은 interface(ISP/DIP). `TrainSimulation`이 그 interface를 구현한다.
- **바꾼 뒤 모습**:
  ```csharp
  // StoryEngine이 열차에 바라는 것만
  public interface IStoryHost
  {
      int Section { get; }  int SectionStops { get; }  int TotalStops { get; }
      int StallCount { get; }  double ElapsedSeconds { get; }  double Gears { get; }
      bool AddCrew(string id, string name, CrewKind kind = CrewKind.Story, bool autoAssignIfFree = true);
      SpendResult SpendGears(double amount);
      bool CanAdvanceSection { get; }  bool AdvanceSection();
  }
  public sealed class TrainSimulation : IStoryHost { … }   // 멤버는 이미 다 있음

  // 분리
  NarrativeInbox     // 일지 + 컷신 큐 + 말풍선 큐 + 이벤트 정차 추적 (UI가 소비하는 쪽)
  StoryEngine        // 트리거 평가, 사연 진행, 효과 적용, 감정 해금 (NarrativeInbox에 넣기만)
  ```
- **작업량**: `IStoryHost` 도입은 S, `NarrativeInbox` 분리는 M~L.
- **위험**: `IStoryHost`는 낮음(시그니처만 바꿈). `NarrativeInbox` 분리는 중간: 스냅샷 복원(`RestoreSnapshot` `:636`~`:768`)이 두 쪽 상태를 같이 채우고, 정차 해제 이벤트(`StationHoldEntriesCleared`)가 `GameSession`까지 이어진다(`GameSession.cs:39`, `:308-309`).
- **테스트 영향**: `StoryEngineTests.cs`(442줄), `EventStationHoldTests.cs`(557줄), `DialoguePresentationTests.cs`가 지켜 준다. 다만 이 테스트들이 `story.Journal`, `story.TryPeekBubble` 같은 공개 멤버를 쓰므로, `StoryEngine`에 위임 프로퍼티를 남기지 않으면 테스트 수정이 생긴다. **위임을 남겨 테스트 무수정으로 1차 분리 → 이후 정리** 순서를 권한다.

### C7. 스토리 효과 처리기 표 (Strategy/레지스트리, OCP) — 조건부
- **위치**: `StoryEngine.cs:998-1019`, `StoryScriptLoader.cs:367-385`, `CodexLoader.cs:237-240`.
- **문제**: 효과 4종(`SetFlag`, `AddCrew`, `GrantMemoryFragments`, `GrantMaterial`)의 "검증"과 "적용"이 다른 파일에 있다. 종류가 늘면 세 곳을 같이 고쳐야 하고 하나를 빠뜨리면 로더는 통과하는데 실행에서 무시된다.
- **패턴**: Strategy를 표로 등록. 종류별로 `Validate`와 `Apply`를 한 곳에 둔다.
- **바꾼 뒤 모습**:
  ```csharp
  internal sealed record EffectHandler(
      Func<StoryEffectDef, string?> Validate,            // 오류 문자열 또는 null
      Action<StoryEngine, IStoryHost, StoryEffectDef> Apply);

  internal static class StoryEffects
  {
      public static readonly IReadOnlyDictionary<StoryEffectType, EffectHandler> Handlers = new Dictionary<…>
      {
          [StoryEffectType.SetFlag] = new(e => Req(e.TargetId), (s, _, e) => s.AddFlag(e.TargetId!)),
          …
      };
  }
  ```
- **작업량**: S.
- **위험**: 낮음.
- **테스트 영향**: 로더 테스트·엔진 테스트가 지켜 준다.
- **판단**: 4종일 때는 switch가 더 읽기 쉽다. **효과가 6종 이상이 되거나 1구간 대본 작업이 시작될 때** 적용한다(불확실: 실제 늘어날 효과 종류는 GDD에 구체 목록이 없다).

### C8. 뷰에 좁은 읽기 interface, 조작은 `GameSession` 경유 (ISP, 얇은 Command 경계)
- **위치**: `game/InteriorView.cs:81,102,110,125,190`, `game/CrewView.cs:170,237,262,290`, `game/ExteriorView.cs:104,258`, `game/JournalView.cs:240,270`.
- **문제**: 뷰가 그리기(`Draw`)에서도 조작 가능한 객체 전체를 받는다. 조작 경로가 뷰마다 달라서(어떤 것은 `Sim.ToggleStay()` 직접, 어떤 것은 `_session.DepartNow()`, `game/Main.Menus.cs:272,276`) 3D에서 "UI 조작음"이나 "조작 뒤 즉시 저장"을 붙일 공통 지점이 없다. `ToggleStay`는 `Main`의 다섯 곳에서 직접 부른다(`Main.Input.cs:152,237`, `Main.Menus.cs:272`, `Main.Perf.cs:55` 등).
- **패턴**: 읽기는 좁은 interface(ISP), 쓰기는 `GameSession` 메서드로 모은다. 되돌리기(undo)가 필요 없으므로 **Command 객체까지는 만들지 않는다.** "명령은 세션을 거친다"는 경계만 둔다.
- **바꾼 뒤 모습**:
  ```csharp
  public interface ITrainView        // 외부 주행 뷰용
  {
      TrainMotionState MotionState { get; }  double DistanceProgress { get; }
      double CurrentLegDistance { get; }     double CurrentSpeedMultiplier { get; }
      int TotalStops { get; }
      IEnumerable<(ZoneType Zone, int IndexInZone, TrainCar Car)> OrderedCars();
  }
  // TrainSimulation : ITrainView, IStoryHost

  // GameSession (조작 단일 경로)
  public bool TryUpgrade(ZoneType z, int car) { var ok = Simulation.TryUpgrade(z, car); if (ok) CommandApplied?.Invoke(GameCommand.Upgrade); return ok; }
  public void ToggleStay() { … }
  ```
- **작업량**: M (호출부가 많다: `Main` 쪽 `Sim.`/`_session.` 사용 68곳).
- **위험**: 낮음~중간. 기능은 같고 경로만 바뀐다. 하나를 빠뜨려도 동작은 그대로라 눈에 안 띈다.
- **테스트 영향**: `GameSession`에 추가한 메서드는 xUnit으로 테스트 가능. 뷰 쪽은 수동 확인.
- **판단**: `ITrainView`는 외부 주행 뷰처럼 읽기 표면이 작은 곳에만 효과가 크다. 구역 상세·승무원 뷰는 읽는 멤버가 많아 interface가 결국 `TrainSimulation` 공개 API의 복사본이 된다(헤더 interface, 4절). 그래서 **쓰기 경로 통일을 먼저, 읽기 interface는 외부 주행 뷰만** 권한다.

### C9. 확장 패널 5탭: `IPanelTab` + `PanelContext` (Strategy/다형성, OCP, SRP)
- **위치**: `game/Main.Draw.cs:309-327`(그리기 분기), `game/Main.Layout.cs:475-480`(툴팁 분기), `ActiveView` 참조 29곳.
- **문제**: 탭을 하나 더하면(GDD 4.4.6 장식품 상점, 회상 앨범) `ActiveView` enum, 메뉴 ID(`ViewMenuId` `Main.cs:42-58`), 그리기·입력·툴팁·레이아웃 분기를 다 고쳐야 한다. 탭마다 `Draw` 시그니처가 다르다(`InteriorView`는 `TrainSimulation`+`BuffSet`, `ResourceView`는 막대 배열까지, `ResourceView.cs:50`).
- **패턴**: interface 하나로 탭을 다형적으로 다룬다. Godot 노드로 바꾸지 않고 지금의 즉시 그리기(immediate-mode `CanvasItem` 그리기) 방식을 유지한다.
- **바꾼 뒤 모습**:
  ```csharp
  public readonly record struct PanelContext(
      GameSession Session, BuffSet Buffs, UiGlossary Glossary, double Now, float Scale);

  public interface IPanelTab
  {
      string Title { get; }
      void Draw(CanvasItem canvas, Rect2 rect, in PanelContext ctx);
      bool HandleInput(InputEvent e, Rect2 rect, in PanelContext ctx);
      bool TryGetHoverTooltip(Vector2 p, in PanelContext ctx, out TooltipContent content);
  }

  // Main
  private readonly IPanelTab[] _tabs = { _interior, _journal, _crew, _resourceView, _codexView };
  _tabs[_activeTab].Draw(this, _expandedContentRect, ctx);
  ```
- **작업량**: L (5개 뷰 시그니처 변경 + `Main` 분기 정리 + 조율 카드처럼 탭에 붙은 예외 처리 `Main.Draw.cs:313`).
- **위험**: 중간. 입력 우선순위(조율 카드가 구역 상세 위에 뜨는 경우 `Main.Layout.cs:477`)처럼 탭 사이 예외가 있다.
- **테스트 영향**: 자동 테스트 없음. `--dev-shot` 캡처와 실기 확인이 필요하다.

### C10. `Main` 책임 분리 (SRP) — 3D 신규 코드부터
- **위치**: `game/Main*.cs`.
- **문제**: 필드 약 90개를 11개 파일이 공유한다. partial 분할은 "읽을 범위"는 줄였지만, 어떤 필드를 어느 파일이 바꾸는지는 여전히 한 클래스 전체를 봐야 안다.
- **패턴**: 일반 C# 클래스로 협력자를 뽑는다(노드일 필요 없음). `Main`은 조립(composition root)과 Godot 콜백 전달만 한다.
- **바꾼 뒤 모습**:
  ```text
  Main (Node2D)            _Ready에서 조립, _Process/_Draw/_Input을 협력자에 전달
  ├─ SessionDriver         버프 → SessionFrameGuard → 자동 저장 판단(C1) [Core로 둘 수 있음]
  ├─ DockWindowController  DockState·창 크기·클릭 투과·항상 위
  ├─ BuffVisualizer        _barDisplay/_barPulse/_barPeak… (Main.cs:95-98)
  ├─ PanelRouter           IPanelTab[] (C9)
  └─ AudioController / OfflineReportOverlay (C2, 3D 신규)
  ```
  특히 **자동 저장 판단**(`IsDirty`이거나 60초 경과, `CanAutoSave`, `PHASE3_TECH.md:382`)은 `SessionFrameGuard`처럼 시간을 인자로 받는 Core 클래스(`AutosavePolicy`)로 두면 테스트할 수 있다.
  ```csharp
  public sealed class AutosavePolicy(double intervalSeconds = 60)
  {
      public bool ShouldSave(bool canAutoSave, bool isDirty, DateTimeOffset utcNow);
      public void MarkSaved(DateTimeOffset utcNow);
  }
  ```
- **작업량**: 전체는 L. 3D 신규 부분(`SessionDriver`/`AutosavePolicy`, 오디오, 배지)만 따로 만들면 S~M.
- **위험**: 전체 분리는 중간~높음(입력·창 상태가 얽혀 있음). 신규 부분만이면 낮음.
- **테스트 영향**: `AutosavePolicy`는 xUnit 추가. 나머지는 수동.

### C11. 게임 계층 시계: .NET 8 `TimeProvider` (DIP) — 게임 계층만
- **위치**: `game/Main.cs:123,225,261`, `game/Main.Init.cs:116`, `game/PerfRecorder.cs:57`, `game/Main.cs:119`(`Stopwatch`).
- **문제**: `DateTimeOffset.UtcNow`를 여기저기서 직접 읽는다. 개발 메뉴 "+1시간"(`DevMenuId.Plus1Hour`, `Main.cs:69`)이나 절전·잠금 재현을 실기 없이 하려면 시계를 바꿀 수 있어야 한다.
- **패턴**: 의존 역전. 직접 만든 `IClock` 대신 .NET 8 표준 `System.TimeProvider`를 쓴다(테스트용 `FakeTimeProvider`는 `Microsoft.Extensions.TimeProvider.Testing` 패키지).
- **바꾼 뒤 모습**:
  ```csharp
  // Main 조립부 한 곳에서만
  private TimeProvider _time = TimeProvider.System;
  DateTimeOffset utcNow = _time.GetUtcNow();
  ```
  **Core에는 넣지 않는다.** Core는 지금처럼 `utcNow`를 인자로 받는다.
- **작업량**: S.
- **위험**: 낮음.
- **테스트 영향**: 없음(게임 계층). C10의 `SessionDriver`를 Core로 옮기면 그때 테스트에서 시간을 넘긴다.

### C12. 버프 배열 → 값 타입 `ZoneBuffs` (타입 안전, ISP) — 작음
- **위치**: `TrainSimulation.Tick(double, double[])` `:222-236`, `GameSession.Advance` `:189`, `SessionFrameGuard.ProcessFrame` `:62`, `Main.cs:216-222`.
- **문제**: "길이 4, 인덱스 0=연료 … 3=공방"이라는 약속을 런타임 검사로 지킨다. `groupMultipliers[2]`처럼 숫자 인덱스가 코드에 남는다(`:252`, `:257`, `:282`).
- **바꾼 뒤 모습**:
  ```csharp
  public readonly record struct ZoneBuffs(double Fuel, double Engine, double Inn, double Workshop)
  {
      public static readonly ZoneBuffs None = new(1, 1, 1, 1);
      public double this[ZoneType z] => z switch { … };
  }
  ```
- **작업량**: S~M (테스트 호출부가 배열을 많이 쓴다).
- **위험**: 낮음.
- **테스트 영향**: 테스트 코드 수정이 생긴다(배열 → 구조체). 배열을 받는 오버로드를 남기면 무수정.
- **판단**: 우선순위 낮음. 프레임마다 `Clone()`(`:236`)하는 할당도 없어지는 덤이 있다.

---

## 4. 적용하지 않는 편이 나은 곳

| 하지 않을 것 | 이유 |
|---|---|
| **주행 상태 State 패턴(`IMotionState` 클래스 4개)** | 상태 4개, 상태별 처리는 `StepSingle`의 switch 약 40줄(`TrainSimulation.cs:264-302`)이다. 상태가 늘 계획이 GDD에 없다. 상태가 스냅샷에 enum으로 저장된다(`Snapshots.cs` `TrainStateSnapshot.MotionState`). 클래스로 쪼개면 직렬화 변환과 파일 4개가 늘고 얻는 것은 없다. 흩어진 대입을 `TransitionTo` 하나로 모으는 것(C5)으로 충분하다. |
| **구역별 상속(`FuelCar : TrainCar`, `IZoneBehavior`)** | 구역은 키보드 4그룹과 1:1로 고정이다(GDD 4.1). 구역마다 공식 모양이 달라(연료는 합산, 기관은 1칸 고정, 여관·공방은 마일스톤) 공통 메서드로 묶으면 오히려 분기가 숨는다. 수치는 표(C3·C4), 공식 모양은 `EconomyRules`의 switch로 두는 편이 `economy_sim.py`와 줄 단위로 대조하기 쉽다. |
| **Core에 `IClock` 주입** | Core는 이미 "시간을 값으로 받는" 더 단순한 방식을 쓴다. 주입으로 바꾸면 테스트가 가짜 시계 객체를 만들어야 해서 오히려 복잡해진다. 시계는 게임 계층 조립부에만(C11). |
| **DI 컨테이너(`Microsoft.Extensions.DependencyInjection`)** | 조립 지점이 `Main._Ready` 하나뿐이다. 객체 수십 개 규모에서 손으로 조립하는 것이 더 읽기 쉽고 Godot 노드 수명과도 충돌이 없다. |
| **전역 이벤트 버스·싱글톤 메신저(Godot Autoload 포함)** | H-1 계약은 "시간 이벤트 → 정차 판정" 순서에 기대고 있다(`GameSession.cs:186-188`, `TrainSimulation.cs:319-324`). 전역 버스는 누가 언제 받는지를 숨겨서 이 순서 보장을 깨기 쉽다. 이벤트는 지금처럼 소유 객체의 C# 이벤트로 둔다(C2). |
| **뷰를 Godot Control 노드·씬 트리로 전환** | 지금 뷰는 일반 C# 클래스가 `Main`의 `CanvasItem`에 즉시 그리는 구조다. 창 전체 클릭 투과·영역 판정(`Main.Layout.cs`)과 묶여 있어 노드로 바꾸는 것은 OOP 정리가 아니라 렌더링·입력 구조 변경이다(불확실: 이 구조를 고른 원래 이유는 기술 문서에서 확인하지 못했다). OOP 정리는 이 구조 안에서 interface로(C9). |
| **모든 클래스에 interface(`ITrainSimulation`이 공개 API 전체를 복사)** | 구현이 하나뿐인 헤더 interface는 파일만 늘린다. interface는 소비자가 실제로 쓰는 만큼만(`IStoryHost`, `ITrainView`, `ISaveStore`) 만든다. |
| **업그레이드·구매에 undo 가능한 Command 객체** | 방치형 게임에 되돌리기가 없다. 필요한 것은 "조작은 세션을 거친다"는 경계뿐이다(C8). |
| **저장에 Repository + Unit of Work** | 저장 대상은 `save.json` 하나(+UI 설정)다. `SaveRepository` 하나면 된다(C1). |
| **`EconomyRules`를 여러 클래스로 쪼개기** | 의도적으로 "단일 권위 출처"로 둔 클래스다(`EconomyRules.cs:21-24`, `PHASE3_TECH.md` 2.1절). `economy_sim.py`와 대조하려면 한 파일인 편이 낫다. 병렬 배열만 표로 묶는다(C4). |
| **감정 조율 검증을 Specification/Chain of Responsibility로** | `TryUnlockEmotion`의 검사 6단계(`StoryEngine.cs:563-583`)는 순서가 곧 실패 사유 우선순위이고 enum으로 결과를 돌려준다. 지금 형태가 가장 읽기 쉽다. |
| **효과 처리기 표(C7)를 지금 당장** | 4종에서는 switch가 낫다. 늘어날 때 한다. |

---

## 5. 우선순위와 시점

### 5.1 Phase 3D(저장·오프라인 정산·오디오)와 함께 할 것
3D는 어차피 새 코드를 쓰는 단계이므로, **새 코드를 처음부터 경계 바깥에 만드는 것**이 가장 싸다.

| 순서 | 후보 | 이유 | 동작 변경 | 기존 테스트로 지킬 수 있나 |
|---|---|---|---|---|
| 1 | C1 `ISaveStore` + `SaveRepository` | L11 복구 경우의 수를 xUnit으로 잡을 수 있는 유일한 방법 | 신규 기능 | 신규 테스트 필요(기존 영향 없음) |
| 2 | C10 일부: `AutosavePolicy`(Core) | 저장 타이밍 규칙(`IsDirty` 또는 60초, `CanAutoSave`)을 테스트 가능하게 | 신규 기능 | 신규 테스트 |
| 3 | C2 `GameSession` 도메인 이벤트 + `AudioController`·`OfflineReportOverlay` 구독자 | `Main`에 프레임 비교 코드를 더 쌓지 않기 위해 | 신규 기능 | 이벤트 발행은 신규 테스트, 기존 이벤트 순서는 `EventStationHoldTests`가 지킴 |
| 4 | C11 `TimeProvider`(게임 계층) | 3D의 절전·잠금 재현에 도움, 작음 | 없음 | 해당 없음(게임 계층) |
| 5 | C3 `ZonePresentation` | 작고 위험이 낮다. 이름 표기 불일치를 3D 오프라인 배지 문구 전에 정리 | 이름 표기만(오너 확인) | 자동 테스트 없음 → `--dev-shot` 전후 비교 |

### 5.2 3D 직후(수직 슬라이스 마무리 전후) — 동작 변경 없는 정리
| 후보 | 동작 변경 | 테스트 보호 |
|---|---|---|
| C5 `TrainSimulation` 분해 + `TransitionTo` + 하중 공식 중복 제거 | 없음 | **강함.** 공개 API를 위임으로 남기면 기존 테스트 무수정 통과가 기준이 된다. |
| C6 1단계 `IStoryHost` | 없음 | 강함(시그니처만 바뀜, 테스트는 `TrainSimulation`을 그대로 넘김). |
| C4 `SectionDefinition` | 없음(수치) | 강함 + `economy_sim.py` 표 대조. |

### 5.3 수직 슬라이스 뒤로 미룰 것
| 후보 | 미루는 이유 |
|---|---|
| C6 2단계 `NarrativeInbox` 분리 | 스냅샷 복원·정차 해제 흐름이 얽혀 있어 중간 위험. 1구간 대본 작업과 같이 하는 편이 낫다. |
| C7 효과 처리기 표 | 효과 종류가 늘 때. |
| C8 조작 경로 통일 | 3D 오디오의 UI 조작음을 C2 이벤트로 먼저 해 보고, 부족하면 그때. |
| C9 `IPanelTab` | L 작업, 자동 테스트 없음. 새 탭(장식품 상점·회상 앨범)이 생길 때가 적기다. |
| C10 전체 `Main` 분리 | L 작업, 입력·창 상태가 얽혀 위험. 3D 신규분만 먼저 밖에 만들어 두면 이후 분리가 쉬워진다. |
| C12 `ZoneBuffs` | 이득이 작다. |

### 5.4 동작 보호 관점 요약
- **Core 리팩터링(C4·C5·C6·C7·C12)**: `[Fact]`/`[Theory]` 169개(테스트 클래스 24개)가 공개 API를 통해 지켜 준다. 원칙은 "공개 멤버는 위임으로 남기고, 테스트 파일을 고치지 않고 통과"다.
- **게임 계층 리팩터링(C3·C8·C9·C10)**: 자동 테스트가 없다. `tests` 프로젝트는 `game/`을 참조하지 않는다(`tests/DesktopRail.Core.Tests/DesktopRail.Core.Tests.csproj`). `--dev-shot=tuner|party` 캡처 전후 비교와 `.\run.cmd fast` 실기 확인이 사실상 유일한 회귀 수단이다. 그래서 게임 계층에서는 **판단 로직을 Core로 내리는 것(C1·C10의 `AutosavePolicy`)이 테스트 범위를 넓히는 가장 효과적인 리팩터링**이다.

---

## 6. 포트폴리오 관점

면접에서 설명하기 좋은 설계 결정은 이미 코드에 있는 것 두 가지와 3D에서 만들 것 하나다. 첫째, **"엔진 비의존 Core + 시간을 값으로 받는 설계"**: 시뮬레이션·서사·오프라인 정산이 Godot과 시계에 의존하지 않아, 절전 복귀·화면 잠금 60분 경계·큰 delta 이중 정산 같은 재현하기 어려운 시간 버그를 `SessionFrameGuard`와 xUnit(`SessionFrameGuardTests` 525줄)으로 결정론적으로 검증했다는 이야기는 "IClock을 주입하지 않은 이유"까지 포함해 설득력이 크다. 둘째, **"Facade + 도메인 이벤트로 순서 계약을 지킨 것"**: `GameSession`이 `TrainSimulation`과 `StoryEngine`을 묶고, 1초 고정 스텝마다 `StepElapsed`를 정차 판정보다 먼저 발행해 큰 dt에서도 "시간 이벤트 → 정차 이벤트" 순서가 뒤집히지 않게 한 설계(H-1)는 게임 루프와 Observer를 함께 이해하고 있음을 보여 준다. 그리고 3D에서 C1을 적용하면 셋째로 **"저장 복구 정책을 파일 시스템과 분리해 손상·백업·미래 스키마를 단위 테스트로 검증한 것"**을 말할 수 있다. 반대로 "State 패턴이나 DI 컨테이너를 일부러 쓰지 않은 이유"(4절)를 같이 설명하면, 패턴을 아는 것보다 규모에 맞게 고를 줄 안다는 점을 보여 주기 좋다.
