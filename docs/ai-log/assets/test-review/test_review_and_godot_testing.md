# dotnet 테스트 정리 검토 + Godot 테스트 도입 조사

- 작성: 2026-11-26, 기준 커밋 `06cee42`(Phase 3C 교차 검토 반영 테스트가 들어오기 직전)
- 범위: `tests/DesktopRail.Core.Tests` 24개 파일, 테스트 메서드 약 120개(Theory 행 포함 230개)를 모두 읽었다. 코드는 고치지 않았다.
- 참고: 교차 검토 보고서 5절의 추가 예정 테스트 9건(다장 로드, `StationName` 1구간 이상, 톱니 부동소수점 경계 등)은 다른 워커가 넣고 있으므로 이 보고서의 커버리지 구멍에서 뺐다.

## 요약

| 구분 | 건수 | 내용 |
|---|---|---|
| 삭제 | 3건(테스트 파일 2개 + 단언 1개) | 사용되지 않는 `StationApproachMath` 감속·접근 공식 테스트 2개 파일(케이스 9개), 실패할 수 없는 단언 1개 |
| 병합 | 6건 | `DialoguePresentationTests`와 `EventStationHoldTests` 사이 시나리오 중복 |
| Theory로 통합 | 1건 | 외부 뷰 높이 5% 스냅을 세 곳에서 따로 검증 |
| 수정(거짓 양성·약한 단언·구현 재기술) | 6건 | `"mouse"` 미포함 단언, OS 분기 조용한 통과, 약한 하한, 소급 발동 결과 미확인, 좌석 수 공식 재기술 2곳 |
| 유지 권장 | 13건 | 겉보기엔 중복·상수 확인이지만 남길 이유가 있는 것 |
| 느린 테스트 | 0건 | 230개 실행 146~300ms. 정리할 대상 없음 |

삭제·병합을 모두 반영하면 테스트 메서드 7개(케이스 12개)가 줄고(230 → 약 218), 줄어드는 커버리지는 없다(각 항목에 근거).

---

## 1부: 기존 dotnet 테스트 검토

### 0. 검증 규칙(AGENTS.md)

- `AGENTS.md:22` 빌드·검증은 `dotnet test DesktopRail.slnx`, `dotnet build game/DesktopRail.Game.csproj`, `dotnet run --project tools/KeyProbe -- --selftest`.
- `AGENTS.md:24` 자동 검증에서 가상 키는 F13만 쓰고, 사용자의 마우스를 움직이거나 다른 키를 보내지 않는다. → 2부에서 "클릭 투과 실제 동작"을 오너 실기로 남기는 근거.
- `AGENTS.md:25` Windows 동작(클릭 투과·포커스·확장 스타일)은 실측으로 확인한다.
- `AGENTS.md:78` 데이터·수치는 테스트와 시뮬레이터로 판단한다.

### (a) 중복

같은 장(ch0) 1정차 홀드 시나리오를 `DialoguePresentationTests`(PHASE3B2 15절, 나중에 추가)와 `EventStationHoldTests`(검토 4절, 먼저 추가)가 거의 같은 순서로 다시 돌린다. 나중에 만든 쪽이 대부분 더 강한 단언을 가지고 있다.

| ID | 위치 | 겹치는 상대 | 이유 | 제안 | 지워도 되는 근거 |
|---|---|---|---|---|---|
| A1 | `tests/DesktopRail.Core.Tests/EventStationHoldTests.cs:49`(케이스 B, 49~66줄) | `DialoguePresentationTests.cs:77` | 둘 다 1정차 도착 → 오래 기다려도 출발 안 함 → 확인하면 즉시 출발 | **병합**: 케이스 B만 지우고 케이스 A(60초 안에 확인하면 남은 정차를 채움)는 유지 | Dialogue 쪽이 30분 대기, `Presentation == Story`, 일지 읽음까지 확인한다. 케이스 B의 `DwellRemainingSeconds == 0` 단언은 같은 파일 `:386`, `:509`에도 있다 |
| A2 | `DialoguePresentationTests.cs:103` | `EventStationHoldTests.cs:397`(케이스 A) | `MarkJournalRead`로 홀드 해제·출발. 준비 과정과 단언이 같다 | **병합 후 삭제**: Dialogue 쪽의 `PendingStoryDialogueCount == 0` 단언 1줄을 `:407` 뒤로 옮기고 Dialogue 쪽 삭제 | 옮긴 단언 외 나머지는 EventStationHold 쪽이 같거나 더 많이(`HasActiveStationHoldEntries`) 확인한다 |
| A3 | `EventStationHoldTests.cs:95` | `DialoguePresentationTests.cs:118` | 1~4정차 출발 → 5정차(앰비언트)에서 홀드 없음 → 60초 뒤 출발. 준비가 같다 | **병합 후 삭제**(EventStationHold 쪽) | Dialogue 쪽이 홀드 없음·자동 출발에 더해 일지 읽음 상태·대기열 미적재까지 확인한다. `HasActiveStationHoldEntries == false` 1줄은 Dialogue 쪽 `:129` 뒤로 옮긴다 |
| A4 | `EventStationHoldTests.cs:200`(케이스 1, 200~210줄) | `DialoguePresentationTests.cs:178` | 부재 중 이벤트 역 도착 → 오래 지나도 같은 역 | **병합**: 케이스 1 삭제, 케이스 2(홀드 중 `SetAway`)는 유지 | Dialogue 쪽이 진행률 0 고정, 정차 중 생산 계속, 무음 알림, 확인 후 출발까지 확인한다 |
| A5 | `EventStationHoldTests.cs:547`(`LoadAndSettle_...` 2번째 절, 547~555줄)와 `:224`(`AwayOrOffline_...` 케이스 3) | `DialoguePresentationTests.cs:244` | 실행 중 `EnterOffline` → `SettleOffline` 뒤에도 홀드 유지·정산 보고에 역 이름 | **병합**: 두 절 삭제 | Dialogue 쪽이 홀드 유지, 정산 시간, 보고 역 이름, 복귀 후 대기·확인 출발, 대기 아닐 때 보고 없음까지 확인한다 |
| A6 | `EventStationHoldTests.cs:530`(`LoadAndSettle_...` 1번째 절) | `EventStationHoldTests.cs:236`, `DialoguePresentationTests.cs:279`(A) | `LoadAndSettle`로 복원한 뒤 홀드 재수화. 세 곳에서 검증 | **병합**: `:543~545`의 보고 단언(`IsHeldForStoryDialogue`, `StoryHoldEntryIds`)을 `:236` 테스트로 옮기고, A5와 함께 `LoadAndSettle_AfterLongOffline_...` 테스트 전체 삭제 | `:236`은 재수화·대기·확인 출발을, Dialogue A는 부재 경로와 중복 없는 대기열을 확인한다. 2시간 대 10분 차이는 정산 길이가 재수화 조건에 쓰이지 않아 의미 없다 |
| A7 | `SessionFrameGuardTests.cs:399` | `StoryEngineTests.cs:297` | 28정차까지 수동 루프를 똑같이 돈다. 이 테스트는 프레임 가드와 무관한 `StoryEngine` 검증이다 | **유지(이동)**: `StoryEngineTests`로 옮기고 준비는 `DevJumps.JumpToSectionClimaxReady`로 바꾼다 | 검증 내용(Forced/Notification 동시 대기, 읽기 전용 컬렉션)은 다른 곳에 없다 |
| A8 | `CodexTests.cs:144` / `:177` | 서로 | 4정차까지 진행·해금 수 확인이 일부 겹친다 | **유지** | 하나는 "2박자 해금(step 2에 물건, 완료에 재료)", 하나는 전 사연 누적 수라 관점이 다르다 |
| A9 | `TrainSimulationTests.cs:153` / `TrainSimulationPhase3Tests.cs:11` | 서로 | 둘 다 큰 dt 1회 Tick | **유지** | 하나는 1초 쪼개기와 결과 일치, 하나는 도착 이벤트 발행 수·순번을 본다 |
| A10 | 연료 정지 준비 코드 4곳: `TrainSimulationTests.cs:71`, `TrainSimulationPhase3Tests.cs:69`, `:206`, `StoryEngineTests.cs:127` | 서로 | 같은 4줄(자원 지급, 기관실 4회 업그레이드, 탱크 0, 60초 Tick) 반복 | **유지(헬퍼 추출)** | 동작 중복이 아니라 준비 중복. 기관실 비용이 바뀌면 4곳을 고쳐야 하니 `TestSessions.StallOutOfFuel(sim)` 같은 헬퍼로 묶기만 권장 |
| A11 | `UpgradePreviewTests.cs:96`, `:117` | `:9`(전 구역) | 기관실·공방 미리보기를 두 번 본다 | **유지** | `:9`는 "미리보기 == 실제 업그레이드 결과", `:96`/`:117`은 GDD 수치(1.05, 31.5, 0.625)를 고정한다. 둘이 다른 회귀를 잡는다 |

### (b) 구현 재기술·상수만 확인

| ID | 위치 | 이유 | 제안 |
|---|---|---|---|
| B1 | `tests/DesktopRail.Core.Tests/ArrivalSequenceTests.cs:125` | `DistanceAtStart`는 테스트 안에서 만든 람다다. `DistanceAtStart(2,1) > DistanceAtStart(1,1)`은 제품 코드를 하나도 부르지 않아 실패할 수 없다 | **삭제**(이 단언만). 같은 테스트 `:126`의 `RemainingRealSeconds` 단언은 유지. 커버리지 변화 없음 |
| B2 | `UpgradePreviewTests.cs:46` | 여관 좌석 기대값을 `BaseSeats * FacilityMultiplier`로 다시 계산한다. 다른 구역은 업그레이드 후 실제 `sim` 값과 비교하는데 여관만 구현 공식을 다시 적었다 | **수정**: 업그레이드 후 `sim`의 실제 좌석 값(또는 다음 정차 운임 기반)과 비교 |
| B3 | `UpgradePreviewTests.cs:258` | B2와 같다(칸 증설 후 좌석 합을 공식으로 재계산) | **수정**: B2와 같이 |
| B4 | `StationBrakeMetricsTests.cs:16`, `ArrivalSequenceTests.cs:24`, `:28` | 7.0초·120초 상수 확인이 두 파일에 있다 | 오너 결정 수치를 고정하는 의미가 있어 **유지**. 단 `StationBrakeMetricsTests`는 C1로 지워지므로 `ArrivalSequenceTests` 쪽 하나만 남는다 |
| B5 | `ParallaxLayersTests.cs:12` | 층 수 상수(5) 확인. 이름은 "Six"라 헷갈린다 | **유지**(층 추가 시 렌더러 확인을 강제하는 장치). 주석대로 이름만 정리 권장 |
| B6 | `KeyGroupMapTests.cs:63` | `letters.Length == 26`은 테스트 안 배열을 센다 | **유지**: 배열에 오타로 키가 빠지는 것을 막는 자기 점검이라 해롭지 않다 |
| B7 | `ArrivalSequenceTests.cs:33` | 예고·느린 접근 길이 기대값을 구현과 같은 식(`2*(length-refBrakeDist)/(v0+vRef)`)으로 다시 계산한다 | **유지 권장(재작성 고려)**: 설계 규칙("줄어든 감속 1초는 느린 접근으로 간다")을 지키는 유일한 테스트다. `ApproachReferenceBrakeSeconds`를 바꿔 만든 두 프로필을 비교하는 방식으로 바꾸면 구현 재기술을 없앨 수 있다 |

### (c) 사라졌거나 의미가 바뀐 동작

| ID | 위치 | 이유 | 제안 | 근거 |
|---|---|---|---|---|
| C1 | `tests/DesktopRail.Core.Tests/StationApproachMathTests.cs:13`, `:39`(파일 전체, 케이스 4개) | `Compute1xApproachX`, `ComputeBrakingStationX`, `ComputeBrakingSpeedPx`는 `game/`·`src/`·`tools/` 어디에서도 부르지 않는다(검색 결과: 정의 파일 `src/DesktopRail.Core/StationApproachMath.cs`에만 있음). 외부 뷰 정차 연출은 2분 도착 시퀀스(`ArrivalSequence`)로 바뀌었다. 감속 시간도 옛 값 2.8초를 쓴다 | **삭제**(사용되지 않는 코드와 같은 커밋에서) | 정차 연출의 속도 연속성·정차 위치·실제 시뮬레이션 동기는 `ArrivalSequenceTests.cs:48`, `:59`, `:284`가 현행 코드로 확인한다. 구간별 `CurrentLegDistance`는 `TrainSimulationTests.cs:140`, `TrainSimulationPhase3Tests.cs:28`이 확인한다 |
| C2 | `StationBrakeMetricsTests.cs:13`, `:34`(파일 전체, 케이스 5개) | `ComputeBrakeMetrics`도 C1과 같이 정의 파일 밖에서 쓰이지 않는다. 이 파일은 "옛 2.8초 대비 비례"를 검증한다 | **삭제**(C1과 함께) | 7.0초 상수는 `ArrivalSequence.BrakeSeconds`가 `DefaultBrakeDurationSeconds`를 읽으므로 `ArrivalSequenceTests.cs:28`이 계속 확인한다. 코드 쪽에서는 `BaseScrollSpeed`, `DefaultBrakeDurationSeconds` 두 상수만 남기면 된다 |
| C3 | `SkyLayoutTests.cs:100` | 지워진 옛 구현(`ExteriorView.DrawTwilightSky`)을 테스트 안에 복사해 비교한다 | **유지 권장** | "일반 바 하늘이 예전보다 밝지 않다"는 검토 7번 결정을 지키는 기준선이라 옛 구현 복사본이 곧 기준값이다 |
| C4 | `UiSettingsSnapshotTests.cs:66` | 반투명 기능은 제거됐다 | **유지** | 옛 세이브·설정 파일 하위 호환 검증이라 기능이 없어도 필요하다 |

C1·C2는 코드 삭제를 동반하므로 이 보고서 범위(코드 수정 금지) 밖이다. 사용되지 않는 코드를 남겨 둘 거라면 테스트도 남겨야 한다(남은 코드가 깨지는 것을 막으려면).

### (d) 거짓 양성·약한 단언

| ID | 위치 | 문제 | 제안 |
|---|---|---|---|
| D1 | `tests/DesktopRail.Core.Tests/DesktopListenerRegistrationTests.cs:26` | `Assert.DoesNotContain("mouse", desc)`: `DesktopListener.Describe()`(`src/DesktopRail.Windows/DesktopListener.cs:261`)는 키보드 등록(usage 6)만 조회해 출력한다. 마우스 Raw Input을 다시 등록해도 문자열에 "mouse"가 나올 일이 없어 **이 단언은 실패할 수 없다** | **수정**: `FindRawInputRegistration(usagePage: 1, usage: 2)`(마우스)를 조회하는 내부 확인 메서드를 열거나 `Describe()`에 마우스 등록 여부를 넣고 "없음"을 단언 |
| D2 | `DesktopListenerRegistrationTests.cs:16`, `SessionFrameGuardTests.cs:461` | `if (!OperatingSystem.IsWindows()) return;`이라 Windows가 아닌 곳에서는 아무것도 검증하지 않고 "통과"로 보고된다 | **수정(낮은 우선순위)**: 지금은 Windows 전용이라 실제 피해는 없다. CI를 붙일 때 `Skip`으로 보이게 바꾼다(xUnit 2.5에는 동적 Skip이 없어 `Xunit.SkippableFact` 패키지나 Windows 전용 테스트 프로젝트 분리) |
| D3 | `DebugShortcutTests.cs:61` | `SectionStops > 5`: 주석은 8정차(전조) 또는 9정차(사연 2)라고 하는데 하한만 본다. 다음 단언들이 일부 보완하지만 "다음 스토리 역을 건너뛰고 더 뒤에서 멈춤" 회귀는 못 잡는다 | **수정**: `Assert.Contains(session.Simulation.SectionStops, new[] { 8, 9 })` 또는 대본에서 다음 스토리 정차를 계산해 정확히 비교 |
| D4 | `StoryEngineTests.cs:293` | "소급 발동 방지"를 `FiredEventIds`에 전조가 들어 있는지로만 본다. 구현(`src/DesktopRail.Core/Story/StoryEngine.cs:731~737`)은 복원 때 발동 기록만 남기는 방식이라 표시 자체는 확인되지만, 정작 "말풍선·일지가 소급해서 생기지 않는다"는 결과는 확인하지 않는다(테스트가 Tick을 돌리지 않음) | **수정**: 복원 뒤 `Advance` 1회 후 `PendingBubbleCount == 0`, 일지에 `ch0_foreshadow_1`이 없음을 추가 |
| D5 | `EmotionTunerPanelTests.cs:54` | `SpendGears(...).Succeeded \|\| Gears <= 0`: OR 때문에 약하다 | **유지**: 바로 뒤 `Phase == Gathering`, `"톱니 부족"` 단언이 실제 조건을 확인한다 |
| D6 | `DialoguePresentationTests.cs:233` | `PendingStoryDialogueCount >= 1` | **유지**: 1시간 첫 승무원 알림이 같이 쌓일 수 있어 의도적으로 느슨하다(주석에 이유가 있음). 바로 위 `:232`가 정확한 값을 본다 |

### (e) 실행 시간

- 측정: `dotnet test DesktopRail.slnx`(빌드 포함) 전체 6.3초, 그중 테스트 실행 300ms. `--no-build` 재실행은 전체 1.4초, 테스트 실행 146ms, 230개 모두 통과.
- 느린 상위 10개(`--no-build` 실행, trx 기준):

| 순위 | 시간 | 테스트 |
|---|---|---|
| 1 | 0.103s | `CodexTests.CodexCatalog_DerivedUnlock_TracksOpeningAndAllFourStories` |
| 2 | 0.102s | `EmotionTunerPanelTests.Unlock_MovesToAwaitingScene_ThenCompletedAfterCutscene` |
| 3 | 0.091s | `StoryEngineTests.Chapter0VerticalSlice_EndToEndFromOpeningToJoyUnlockAndSection1` |
| 4 | 0.078s | `UiSettingsSnapshotTests.CollapsedTabPosition_RoundTripsThroughGameSessionAndJson` |
| 5 | 0.072s | `DebugShortcutTests.DevJumps_AdvanceElapsed_BypassesIntermediateEventHoldsAndRestoresSetting` |
| 6 | 0.064s | `EventStationHoldTests.LoadAndSettle_AfterLongOffline_AndRuntimeOffline_BothKeepHoldAndReportStation` |
| 7 | 0.064s | `SaveSnapshotTests.SettleOffline_AutoClaimsPriorUnclaimedRewardsAndHandlesNegativeElapsedAndLoadAndSettle` |
| 8 | 0.051s | `DialoguePresentationTests.AwayArrival_HoldsAtStoryStation_NoDistanceAccrues_ThenDepartsAfterConfirm` |
| 9 | 0.045s | `SessionFrameGuardTests.NonFiniteOrNegativeDeltaAndSpeedScale_AreSafelyIgnored` |
| 10 | 0.031s | `StoryEngineTests.LargeSingleAdvance_PreservesLukaFreeFirstCrewOrderAndCarriesOverAcrossSectionAdvance` |

- 판단: 순위는 측정마다 바뀌고(첫 실행은 `UiSettingsSnapshot`, `DesktopListener`가 상위), 대부분 병렬 실행 중 첫 JIT·대본 JSON 읽기 비용이다. **정리할 느린 테스트는 없다.** 앞으로 28정차 진행이 늘면 수동 루프 대신 `DevJumps.JumpToSectionClimaxReady`를 쓰는 정도면 충분하다(A7).

### 그 밖의 정리(동작 무관)

- 파일 위치가 맞지 않는 테스트: `FlickerAnalysisTests.cs:108`(`PerfStats` 검증), `SessionFrameGuardTests.cs:399`(StoryEngine 검증, A7), `SessionFrameGuardTests.cs:459`(DesktopListener 메시지 분류). 각각 `PerfStatsTests`, `StoryEngineTests`, `DesktopListener...Tests`로 옮기면 실패 시 찾기 쉽다.
- 외부 뷰 높이 5% 스냅이 세 곳에 흩어져 있다: `SaveSnapshotTests.cs:110`(47→45), `:145`(53→55), `UiSettingsSnapshotTests.cs:52`(52→50). **Theory로 통합** 권장: `UiSettingsSnapshotTests`에 `[InlineData(47,45)] [InlineData(52,50)] [InlineData(53,55)]`와 지금 없는 상·하한 클램프(예: 10, 99) 행을 모으고, 세이브 경로 쪽은 한 행만 남긴다. 줄어드는 커버리지 없음(같은 정리 함수).
- `story_ch0.json` 읽는 `LoadChapter0()` 헬퍼가 9개 파일에 복사돼 있다. 공용 `TestData` 정적 클래스 하나로 모으면 다장(ch1) 테스트 추가 때 편하다.

### 커버리지 구멍 상위 5개

교차 검토 5절 9건과 Phase 3D 미구현 세이브 입출력은 제외했다.

1. **입력 → 버프 → 시뮬레이션 배선**(`game/Main.cs:212~222`): 타수를 `BuffSet`에 넣고 `KeyGroup` 순서대로 배수 배열을 만들어 `SessionFrameGuard`에 넘기는 코드가 `game/`에 있어 테스트가 없다. 배열 순서가 구역 순서와 어긋나면 버프가 엉뚱한 구역에 걸려도 아무 테스트도 실패하지 않는다. → `BuffSet.Multipliers(now)`를 Core로 옮기고 "그룹 n 타수 → n번째 구역 생산만 증가" 테스트.
2. **창 레이아웃·화면 배율**(`game/Main.Layout.cs:30~52`, `_scale = DPI/96`, 높이 % → 창 Rect, `BottomStrip`): 100/125/150/175% 배율, 세로·위쪽 작업 표시줄, 보조 모니터에서의 창 위치 계산이 검증되지 않는다. `MiniTabPlacement`처럼 Core 순수 함수로 빼면 Theory로 바로 덮을 수 있다(2부 B2와 같은 작업).
3. **배속(`speedScale`)과 프레임 가드의 상호작용**: `SessionFrameGuardTests`는 유효한 배속으로 1.0만 쓴다(`src/DesktopRail.Core/SessionFrameGuard.cs:70`에서 쓰는 값). `--dev-fast`(20배)·`--dev-speed`에서 5초 상한과 30초 오프라인 판정이 배속 전 시간인지 후 시간인지 고정하는 테스트가 없다.
4. **키 반복 필터 초기화**: `KeyRepeatFilter.Reset()`(`src/DesktopRail.Core/KeyRepeatFilter.cs:24`)을 부르는 테스트가 없다. 잠금·절전 때 리스너가 `Reset()`을 부르지만(`DesktopListener.cs:237`, `:299`), 키를 누른 채 잠금 → 해제 후 그 키가 다시 세지는지 확인하지 않는다. `ClassifySystemMessage`의 `ResetKeyFilter` 플래그는 테스트되지만 실제 초기화 효과는 아니다.
5. **수치 표시 포맷**(`game/MetricFormatter.cs`): Godot 의존이 없는 순수 static인데 `game/`에 있어 테스트가 없다. 부호(+/−), 퍼센트·분당 단위, 0 변화 표시가 업그레이드 툴팁에 그대로 나간다. Core(또는 별도 UI 로직 어셈블리)로 옮기거나 테스트 프로젝트에서 파일 링크로 컴파일해 Theory 테스트.

---

## 2부: Godot 계층 테스트 적용 가능성

### 현재 상태

- `game/`는 C# 약 9,500줄, `Main`이 partial 11개 파일로 나뉜 `Node2D` 하나가 거의 모든 것을 그린다. 화면 대부분이 `_Draw`의 즉시 모드 그리기(`Main.Draw.cs:23`, `InteriorView.Draw`, `ExteriorView.Draw`)이고 Control 노드는 메뉴(`Main.Menus.cs`)에만 있다. → Control 노드를 찾아 누르는 UI 테스트 도구의 이점이 작다.
- 창은 테두리 없음·투명·항상 위·포커스 없음(`game/project.godot`), Compatibility 렌더러. 클릭 투과·확장 스타일은 `DesktopRail.Windows.WindowStyles`(P/Invoke)로 바꾼다.
- 이미 있는 자동 진행: `--dev-shot=tuner|party`(`game/Main.DevShot.cs`)가 마우스 없이 28정차 점프 → 조율 카드/파티 마지막 줄 → PNG 저장 → 종료한다. `--dev-window-mode=cycle`, `--dev-flicker-probe`, `--dev-perf`도 있다(`run.cmd perf`).
- CI는 없다(`.github` 없음). 검증은 로컬 Windows에서 돈다.

### 방법 비교

| 방법 | Godot 4.7.2 / .NET 8 호환 | 유지보수 | 헤드리스·CI | 이 프로젝트 적합도 | 도입 비용 |
|---|---|---|---|---|---|
| **GdUnit4Net**(`gdUnit4.api` + `gdUnit4.test.adapter`) | 4.7을 최소 버전으로 올린 5.1.0이 **아직 RC**(master v5.1.0-rc7이 4.7~4.7.2, .NET 8/10 표기). 안정판 5.0.0의 4.7.2 동작은 **불확실** | 활발(2026-10 이슈 처리) | `dotnet test` + `.runsettings`로 Godot 실행 파일 지정, `--headless` 전달 가능. 헤드리스 입력 처리 문제 보고 있음 | 장면 실행기(`ISceneRunner`)로 프레임 대기·입력 흉내 가능. 단 UI가 즉시 모드 그리기라 좌표 클릭 위주가 됨. 기존 xUnit과 같은 `dotnet test`에 붙는 점은 장점 | M |
| **Chickensoft GoDotTest + GodotTestDriver** | NuGet 메타데이터상 GodotSharp 4.7.2 이상·net8.0 요구 → **호환**(변경 기록에 명시는 없어 메타데이터 기준) | 활발(Renovate로 4.7 SDK 갱신, 2026-10) | 게임 실행 파일에 `--run-tests` 같은 인자로 테스트 장면을 띄우고 종료 코드로 판정. 헤드리스 가능 | 테스트 코드가 게임 어셈블리에 들어가야 함(릴리스에서 빼는 설정 필요). GodotTestDriver의 Control 드라이버는 이 프로젝트에서 쓸 곳이 적다 | M |
| **Godot 헤드리스로 장면 띄우기**(`--headless`) | 엔진 기본 기능, 호환 | — | 가능 | 헤드리스에서는 표시 서버가 가짜라 `WindowGetNativeHandle`이 실제 HWND가 아니고 렌더링도 없다 → 창 스타일·클릭 투과·스크린샷을 못 본다. `WindowStyles` P/Invoke가 0 핸들로 불려도 안전한지 **불확실**(가드 없음, `Main.Init.cs:220`) | S(로직 스모크만) |
| **기존 `--dev-shot`식 자동 진행을 스모크 테스트로**(창 모드) | 이미 4.7.2에서 동작 확인됨(Phase 3C) | 자체 코드 | 실제 창이 잠깐 뜬다. 오너 PC에서는 가능, GPU 없는 CI 러너에서 Compatibility(OpenGL) 동작은 **불확실** | 가장 잘 맞음: 같은 `Main`·같은 `DevJumps` API를 쓰고, 실제 HWND로 창 스타일 비트까지 확인할 수 있다. 판정만 "PNG 저장"에서 "단언 실패 시 종료 코드 ≠ 0"으로 바꾸면 된다 | S~M |
| **스크린샷 비교**(골든 이미지) | `GetViewport().GetTexture().GetImage()`는 창 모드에서만 의미 있음(헤드리스 불가) | 자체 코드 | 창 모드만. 배율·글꼴·GPU 차이로 픽셀 차가 남 | 시각 요소는 오너 피드백이 기준(`AGENTS.md:78`)이라 자동 합격 판정보다 "검토용 산출물"로 쓰는 게 맞다. 투명 배경의 알파까지 비교해야 해 허용 오차 설계가 필요 | M(합격 판정까지 가면 L) |

### 이 프로젝트 특화 위험: 자동화 가능 vs 오너 실기

| 위험 | 자동화할 수 있는 부분 | 오너 실기로 남는 부분 |
|---|---|---|
| 투명 오버레이 창 | 창 모드 스모크에서 `WindowStyles.Describe(hwnd)`로 `WS_EX_LAYERED`·`TOOLWINDOW`·`NOACTIVATE`·`TOPMOST` 비트, 창 크기·위치가 목표와 같은지(`Main.Window.cs:72`의 경고가 안 나오는지) | DWM 합성 결과(배경이 실제로 비치는지, 가장자리 잔상·깜빡임 체감), 다른 항상-위 앱과의 겹침 |
| 클릭 투과 | `SetClickThrough(true/false)` 뒤 `WS_EX_TRANSPARENT` 비트 왕복 확인, 상태 전이(일반 바 ↔ 확장)마다 기대 비트 | 실제로 클릭이 아래 앱에 닿는지. 마우스를 움직이거나 클릭을 보내는 것은 `AGENTS.md:24`가 금지하므로 자동화하지 않는다. 게임 안 입력은 `Input.ParseInputEvent`로 흉내 낼 수 있지만 OS 투과 검증은 아니다 |
| Windows 전용 DesktopListener | Raw Input 등록(이미 `DesktopListenerRegistrationTests`), 메시지 분류(이미 `ClassifySystemMessage` 테스트), F13 가상 키 → 타수 증가(`KeyProbe --selftest` 방식을 게임 스모크에 적용 가능). F13 스캔코드 0x64의 그룹 분류는 확인 필요 | 실제 잠금·절전·로그오프 이벤트, 한/영 키·IME 상태, 다른 앱이 Raw Input을 빼앗는 경우(`--dev-steal-raw`로 흉내는 가능하나 실제 앱과 다름) |
| 화면 배율 | 배율별 레이아웃 계산을 Core 순수 함수로 빼면 xUnit Theory로 전부(커버리지 구멍 2번). Godot 안에서 배율을 강제하는 개발 인자는 지금 없다 | 실제 125%/150% 모니터, 배율이 다른 다중 모니터 사이 이동, 배율 변경 중 실행(`WM_DISPLAYCHANGE`) |

### 추천안

**기존 `--dev-shot` 자동 진행을 "Godot 스모크 러너"로 일반화하고, dotnet 쪽 xUnit에서 Godot 프로세스를 띄워 종료 코드로 판정한다. 외부 테스트 프레임워크는 지금 들이지 않는다.**

이유:
- 같은 실행 경로(실제 `Main`, 실제 HWND, 실제 렌더러)를 지나므로 이 프로젝트의 가장 큰 위험(창 스타일·레이아웃·장면 진행 중 예외)을 바로 잡는다.
- GdUnit4Net의 4.7 지원은 아직 RC이고, GoDotTest는 테스트 코드를 게임 어셈블리에 넣어야 한다. 둘 다 즉시 모드 그리기 UI에서는 장점(Control 드라이버·장면 실행기)이 줄어든다.
- 대부분의 계산은 이미 Core로 빠져 있어, 남은 `game/` 로직(레이아웃·배선·포맷)을 Core로 더 빼는 쪽이 Godot 안 단위 테스트보다 싸다.
- GdUnit4Net 5.1.0 안정판이 나오고, Godot 안에서만 검증할 수 있는 노드 수준 테스트가 늘면 그때 다시 검토한다.

### 첫 단계: 테스트 4개

1. **부팅 스모크**: `--dev-story --no-save --dev-smoke=boot` → 3초 진행 후 종료. 종료 코드 0, 로그에 `ERROR`·처리되지 않은 예외 없음, `DesktopListener.Describe()`에 `keyboard target=ours`.
2. **창 스타일 스모크**: 일반 바·확장·최소화 탭으로 차례로 전환하며 각 상태의 확장 스타일 비트와 창 Rect가 목표와 같은지 단언(`--dev-window-mode=cycle` 재사용). 클릭 투과 비트 왕복 포함. 마우스는 쓰지 않는다.
3. **조율·파티 진행 스모크**: `--dev-shot=party` 경로를 그대로 쓰되 단계마다 `EmotionTunerPanel.Evaluate`가 `Ready → AwaitingScene → Completed`로 가는지 단언하고, 컷신 마지막 줄 도달 후 종료. PNG는 판정 없이 산출물로만 저장.
4. **F13 입력 스모크**: 게임 실행 중 F13을 `keybd_event`로 1회 눌러 `StrokeCounter`가 1 늘었는지(`--dev-strokes` 로그). 0x64가 `KeyGroup.None`이면 리스너 수신 카운터로 판정한다.

xUnit 쪽은 `[Trait("Category", "Godot")]`로 묶어 기본 `dotnet test`에서는 빠지게 하고(실제 창이 떠 작업을 방해하므로), 명시적으로 `dotnet test --filter Category=Godot`일 때만 돈다. Godot 경로는 `run.cmd`와 같은 winget 경로 탐색을 쓴다.

**작업량: M**(스모크 러너 일반화 + 시나리오 4개 + xUnit 래퍼. 커버리지 구멍 1·2번의 Core 추출은 별도 S씩).

### 필요한 구조 변경(연결점만, OOP·SOLID 분석 워커와 겹치는 부분)

- **시나리오 진입점**: `Main.UpdateDevShot()`(`game/Main.DevShot.cs:34`)의 단계 스위치를 "시나리오 객체 목록"으로 바꿔 `Main._Process`가 하나만 부르게 한다. 시나리오가 단언 실패를 보고하고 `GetTree().Quit(exitCode)`로 끝낼 수 있어야 한다.
- **OS 의존 경계**: `NativeHandle()`·`WindowStyles`·`DisplayServer` 호출이 `Main.Init/Layout/Window/MiniTab`에 흩어져 있다. 이를 인터페이스 하나(창 제어)로 모으면 스모크에서 상태를 읽기 쉽고, 헤드리스에서 가짜 구현으로 바꿔 로직만 도는 스모크도 가능해진다.
- **순수 계산 추출**: 레이아웃(배율·높이 %·작업 표시줄), 버프 배수 조립, `MetricFormatter`를 Core로 옮긴다. `Main`의 크기를 줄이는 작업과 같은 방향이다.

---

## 출처

- gdUnit4Net 4.7 최소 버전 상향 이슈: https://github.com/godot-gdunit-labs/gdUnit4Net/issues/522
- gdUnit4Net 저장소(호환표: master v5.1.0-rc7, Godot 4.7~4.7.2, .NET 8/10): https://github.com/godot-gdunit-labs/gdUnit4Net
- gdUnit4 v7.0.0(4.7 미만 지원 중단): https://github.com/godot-gdunit-labs/gdUnit4/issues/1354
- gdUnit4.api NuGet(5.0.0 안정판, 5.1.0-rc 프리릴리스): https://www.nuget.org/packages/gdUnit4.api/ , https://packages.nuget.org/packages/gdUnit4.api/5.1.0-rc5
- GdUnit4 C# 설정 문서: https://godot-gdunit-labs.github.io/gdUnit4/latest/csharp_project_setup/csharp-setup
- gdUnit4Net 리눅스 CI 토론(`.runsettings`의 `--headless`, 헤드리스 입력 문제): https://github.com/godot-gdunit-labs/gdUnit4Net/discussions/350
- GodotTestDriver 릴리스 3.1.89(Godot.NET.Sdk 4.7): https://github.com/chickensoft-games/GodotTestDriver/releases/tag/3.1.89
- Chickensoft.GodotTestDriver NuGet: https://www.nuget.org/packages/Chickensoft.GodotTestDriver/
- Chickensoft.GoDotTest NuGet: https://www.nuget.org/packages/Chickensoft.GoDotTest
- Godot 4.7.2 안정판(2026-08-18): https://en.wikipedia.org/wiki/Godot_(game_engine)
