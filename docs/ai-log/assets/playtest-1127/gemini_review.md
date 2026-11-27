# 오너 플레이 테스트 피드백 정리 문서(`docs/PLAYTEST_1127_STUDY.md`) 교차 검토 보고서

- **검토 모델**: Gemini 4 Neon (Medium)
- **검토 날짜**: 2026-11-27
- **검토 대상**: `docs/PLAYTEST_1127_STUDY.md` 및 현재 작업 트리의 `game/Main.Layout.cs` 변경분(읽기 전용 검토)
- **직접 실행한 명령**:
  1. `python tools/economy_sim.py --verbose`
  2. `git status --short; git diff game/Main.Layout.cs`
  3. `Get-ChildItem tests -Recurse -Filter *.cs | Select-Object -ExpandProperty FullName`
  4. `Get-ChildItem src -Recurse -Filter *.cs | Select-Object -ExpandProperty FullName`
  5. `python -c "..."` (`tools/economy_sim.py`의 `InputPattern`을 무작위 1/4 배분 + 게이지당 20/40/80타 조건으로 시뮬레이션해 평균 버프 산출)
  6. `Select-String -Path tests\DesktopRail.Core.Tests\*.cs -Pattern "..."` (S1·R4·K1 영향 테스트 집계)
  7. `Select-String -Path game\*.cs -Pattern "..."` (UI·뷰 참조 위치 확인)

> ※ `dotnet build` / `.\tools\run_checks.ps1`는 읽기 전용 검토 범위에서 직접 실행하지 않았으므로, 현재 작업 트리의 컴파일·테스트 통과 여부는 **불확실**이다.

---

## 지적 목록 (총 11건: 높음 4 · 중간 5 · 낮음 2)

### 1. [높음] S1 적용 시 `maxSectionStops`와 `skipRetroactiveOnRestore`로 전조·승무원 합류가 영구 누락될 수 있음
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 4절 (98~101줄)
- **근거**:
  - `game/data/story_ch0.json:169-178` (`ch0_foreshadow_1`: `minSectionStops: 8, maxSectionStops: 15, skipRetroactiveOnRestore: true`)
  - `game/data/story_ch0.json:207-215` (`ch0_foreshadow_2` / `crew_ch0_mid`: `minSectionStops: 16, maxSectionStops: 24`)
  - `src/DesktopRail.Core/Story/StoryEngine.cs:740-752, 886-887`
- **문제**: S1에서는 사연을 읽지 않아도 열차가 계속 정류장을 지난다. 사용자가 `ch0_story_1`을 16정차 이후에 읽거나 `ch0_story_2`를 25정차 이후에 끝까지 확인하면, `CanFireEvent`의 `sim.SectionStops > maxStops` 검사에 걸려 전조 1·전조 2(**클라라 합류 포함**)가 **영구히 발동하지 않는다**. 또한 `ch0_foreshadow_1`의 `skipRetroactiveOnRestore: true`는 저장 복원 시 `sim.SectionStops > 8`이기만 하면 미발동 이벤트를 `_firedEventIds`에 넣어 버려(`StoryEngine.cs:747-750`) 늦게 읽은 사용자가 전조 1을 보지 못한 채 소실된다.
- **제안**: S1 설계에서 사연 완료에 연동되는 정류장 이벤트(`ch0_foreshadow_1`, `ch0_foreshadow_2` 등)의 `maxSectionStops` 상한을 제거하고, `skipRetroactiveOnRestore`도 단순 정차 수 초과가 아니라 선행 사연 완료 여부와 함께 판정(또는 해당 이벤트에서 비활성화)해야 한다.

---

### 2. [높음] S1의 사연 단계 게이트·사연 간 간격·완료 시점(`ApplyEffects`)이 미정의되어 이벤트 동시 발동·상태 불일치 발생
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 4절 (94~101줄)
- **근거**:
  - `src/DesktopRail.Core/Story/StoryEngine.cs:804-878` (`AdvancePassengerStory`), `571-613` (`TryUnlockEmotion`, `HasPendingRequiredStoryDialogue`), `718-724` (`RestoreSnapshot`)
  - `game/data/story_ch0.json:310, 386, 462, 538` (`startAtSectionStop`: `1, 9, 17, 25`)
  - `src/DesktopRail.Core/Story/StoryScriptLoader.cs:152-182, 222-239`
- **문제**:
  1. 현재 `AdvancePassengerStory`는 도착 즉시 `CurrentStep`을 올리고 마지막 단계 도착 즉시 `_completedStoryIds.Add`와 `ApplyEffects`(기억 조각·감정 재료 지급)를 실행한다. 문서 4절은 `requiredCompletedStories`의 "완료"를 "마지막 단계 확인"으로 바꾸자고 했지만, **보상 지급과 `CompletedStoryIds` 등록 자체를 확인 시점(`AcknowledgeBubble`/`MarkJournalRead`)으로 미룰지**, 아니면 별도 `ConfirmedStoryIds`를 둘지가 정해지지 않았다.
  2. 다음 사연 시작 조건이 `s.StartAtSectionStop <= arrival.SectionStops`(`StoryEngine.cs:826`)로 고정 정차 번호에 묶여 있다. 사용자가 사연 2를 늦게(예: 18정차 이후) 확인하면, 그 다음 정류장에서 **클라라 합류(`ch0_foreshadow_2`)와 사연 3 1단계(`ch0_story_3`, `startAtSectionStop: 17`)가 같은 정류장에 동시에 발동**한다. 반대로 12정차에 사연 2를 일찍 확인하면 `minSectionStops: 16` 때문에 "확인한 바로 다음 정류장(13정차)"이 아니라 16정차까지 기다리게 된다.
  3. `StoryScriptLoader.Validate`의 `validateEconomySchedule` 검사가 `1, 9, 17, 25` 고정 시작점과 `MidSectionForeshadowStop(0) = 16`을 강제하므로(`StoryScriptLoader.cs:169-171, 236-239`), 기존 `[Trait("Category", "Data")]` 테스트(`StoryEngineTests.cs:27-33, 61-66`)도 함께 깨진다.
- **제안**:
  - `ActiveStory`의 현재 단계 대화가 미확인 상태면 다음 정류장에서 단계를 올리지 않는 게이트를 명시하고, `CompletedStoryIds`·보상 지급을 **마지막 단계 확인 시점**으로 통일한다(이 경우 `HasPendingRequiredStoryDialogue`·`EmotionUnlockFailure.StoryDialoguePending` 중복 가드도 단순화된다).
  - 사연 간 일반 정차 간격(4정차)과 승무원 합류("사연 2 확인 다음 정류장")가 겹치지 않도록, 고정 `startAtSectionStop` 대신 **직전 사연 완료 이후 경과 정차 수(또는 1정류장당 핵심 이벤트 1건 우선순위 규칙: 합류/전조 > 다음 사연 시작)**를 도입하고 `StoryScriptLoader` 검증 규칙을 같이 개정한다.

---

### 3. [높음] R4의 칸별 레벨 트랙 통합이 승무원 슬롯·보너스 공식·저장 스냅샷·뷰 렌더링에 미치는 핵심 파급 누락
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 2.4절 (68~74줄)
- **근거**:
  - `src/DesktopRail.Core/TrainSimulation.cs:4-19, 803-881, 949-1080, 1141-1142`
  - `src/DesktopRail.Core/EconomyRules.cs:41-42, 128-133`
  - `src/DesktopRail.Core/Snapshots.cs:8, 11-17, 50-51`
  - `game/CrewView.cs:130, 144, 505, 653`, `game/ExteriorView.cs:519-563`, `game/InteriorView.cs:209-245`
- **문제**: 2.4절은 "칸마다 따로 있던 레벨 트랙은 없애고 구역 하나에 레벨 하나로 합친다. 산출 = 기본값 × 효율 배율 × 선실 수"라고만 정리했으나, 현재 코드는 **`TrainCar` 리스트에 칸별 레벨·사연 승무원 2자리·일반 승무원 1자리가 모두 결합**되어 있다.
  1. **승무원 슬롯·보너스 변화**: 칸별 `AssignedCarIndex`가 사라지면 구역당 사연/일반 승무원 슬롯 상한을 새로 정해야 한다(엔딩 기준 사연 승무원 14명, 일반 승무원 16칸 분량). 또한 구역 전체 산출에 `(1 + 0.2 × 구역 승무원 수)`를 곱하면 기존 "칸별 곱셈" 대비 승무원 1명의 가치가 후반에 크게 증폭된다.
  2. **그려지는 칸 수 경계값 미확정**: "선실 5개마다 칸 1개 추가, 최대 3개 추가(총 4칸)"에서 시작 선실이 1개일 때 2번째 그림 칸이 **선실 5개(`1 + min(3, count / 5)`)**인지 **선실 6개(`1 + min(3, (count - 1) / 5)`)**인지 모호하다. `ExteriorView.DrawTrain`과 `InteriorView.Draw`는 현재 `sim.OrderedCars()`를 그대로 그리므로 논리 선실 수와 시각 칸 수의 분리가 필요하다.
  3. **하중 공식의 스케일 문제**: 선실 수가 클리커처럼 10~20개 이상 늘어나면 기존 `LoadPerExtraCar = 0.2`를 선실 수에 그대로 곱할 때 연료 소비가 폭증하고, 반대로 그려진 칸 수에 묶으면 5개마다 연료 소비가 계단식으로 급등해 갑작스러운 연료 부족 정지가 발생한다.
  4. **스냅샷·테스트 파급**: `TrainStateSnapshot.Cars`와 `CrewMemberSnapshot.AssignedCarIndex`, `UpgradePreview`/`AddCarPreview`, `UpgradePreviewTests.cs`(16건), `TrainSimulationTests.cs`(9건), `SaveSnapshotTests.cs`가 전면 개편된다.
- **제안**: R4 설계 문서에 ① 구역 단위 승무원 슬롯 상한(예: 사연 승무원 `2 × 그려진 칸 수` 또는 구간 연동 상한)과 보너스 공식, ② 시각 칸 수 경계식(예: `1 + min(3, cabinCount / 5)`), ③ 하중 계수 재설계(선실 수당 소폭 증가 vs 그려진 칸 수 연동 시뮬레이션 비교), ④ `TrainStateSnapshot`의 구역별 `(Level, CabinCount)` 스키마 전환을 모두 명시한다.

---

### 4. [높음] K1 무작위 배분 계층을 잘못 잡으면 `KeyProbe --selftest`·`InputMinuteLog`·단위 테스트 재현성이 깨짐
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 3절 (81줄), 7절 (137줄)
- **근거**:
  - `src/DesktopRail.Windows/DesktopListener.cs:304-307`
  - `src/DesktopRail.Core/KeyGroupMap.cs:30-45`, `src/DesktopRail.Core/StrokeCounter.cs:6-24`, `src/DesktopRail.Core/BuffSet.cs:4-23`, `src/DesktopRail.Core/InputMinuteLog.cs:9-48`
  - `tools/KeyProbe/Program.cs:17-33` (`--selftest`: `got[0] == 0 && got[1] == 0 && got[2] == 0 && got[3] == 2` 단언, `tools/run_checks.ps1` 필수 단계)
  - `game/Main.cs:212-214, 261-262, 271, 380` (`UpdateVisualizer`가 `strokes[g]`로 펄스 생성)
- **문제**: 문서 3절은 "세지 않는 키만 남기고 그룹 구분은 없앤다"고 적었다. 만약 `KeyGroupMap`이나 `DesktopListener`(입력 스레드)에서 무작위 그룹을 뽑도록 바꾸면 ① `KeyProbe --selftest`가 비결정적 실패(F13 2타가 그룹 4로만 가지 않음)를 일으켜 `run_checks.ps1`이 깨지고, ② 입력 스레드에 비 스레드 안전 `Random`이 들어가며, ③ `InputMinuteLog` CSV에 무작위 잡음이 기록되고, ④ `KeyGroupMapTests`·`InputPipelineTests`·`BuffGaugeTests`의 재현성이 무너진다.
- **제안**: 계층을 분리한다.
  1. `KeyGroupMap`(또는 `KeyInputFilter`)·`DesktopListener`·`StrokeCounter`는 **"세는 키 여부 판정 + 총 타수 집계"**(또는 `KeyProbe` 호환용 진단 분류 유지, `--selftest`는 총 타수 == 2 검증으로 갱신)만 맡기고 무작위성을 넣지 않는다.
  2. 무작위 1/4 배분은 게임 스레드의 `BuffSet`에서 **주입 가능한 `Random`(기본 `Random.Shared`, 테스트 시 고정 시드)**으로 처리하고, `int[] AddRandomStrokes(int totalStrokes, double now)`가 이번 프레임에 각 게이지에 배분된 `int[4]`를 반환하게 하면 `Main.UpdateVisualizer`의 펄스 연출도 정확히 올라간 게이지에 맞춰 동작하고 xUnit 테스트도 100% 결정론적으로 유지된다.

---

### 5. [중간] K1 3절의 "5초 유지 규칙은 어느 게이지에든 키가 들어오는 동안 문제없다" 서술이 실제 구현과 다름 + 시뮬레이터 평균 버프 재산정 결과
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 3절 (85~86줄), 7절 (137줄)
- **근거**:
  - `src/DesktopRail.Core/BuffGauge.cs:16, 29-46` (게이지별 독립 `_lastInput`)
  - `tools/economy_sim.py:131-233` (`InputPattern`, `SCENARIOS["평균"]`)
- **문제**: 실제 `BuffGauge`는 **4개 게이지가 각자 독립된 5초 유지 타이머**를 가진다. 따라서 키가 다른 게이지로만 계속 들어가면, 5초 동안 한 번도 선택되지 못한 게이지는 타이핑 중에도 감소하기 시작한다(초당 2타 코딩 시 5초 미선택 확률 `(3/4)^10 ≈ 5.6%`, 초당 0.5타 웹 시 약 `49%`). "어느 게이지에든 계속 들어오는 동안은 문제없다"는 서술은 현재 구현과 다르다.
  - 실제로 `economy_sim.py`의 `InputPattern`(30일 평균)을 무작위 1/4 배분 + 게이지당 40타로 시뮬레이션한 결과는 다음과 같다:
    - 기존(20·20·20·10 고정 그룹): 개발자 `×1.12/1.12/1.12/1.08`, 사무직 `×1.16/1.16/1.16/1.01`, 가벼운 사용 `×1.00/1.00/1.01/1.00`
    - **K1(무작위 1/4 + 게이지당 40타)**: 개발자 `×1.07/1.07/1.07/1.07`, 사무직 `×1.13/1.13/1.13/1.13`, 가벼운 사용 `×1.00/1.00/1.00/1.00`
  - 즉 연료·기관·여관 평균 버프는 `×1.14 → ×1.10`으로 내려가지만, **공방(그룹 4)은 오히려 `×1.05 → ×1.10`으로 올라간다**(사무직은 `×1.01 → ×1.13`).
- **제안**: 설계 문서에서 5초 유지 타이머를 현재처럼 **게이지별 독립 유지**로 둘지 **공용 유지**로 바꿀지 명시하고, `economy_sim.py`의 `InputPattern`을 무작위 1/4 + 40타로 개정한 뒤 평균 시나리오 상수를 약 `(1.10, 1.10, 1.10, 1.10)`으로 재보정한다. 또한 40타(4게이지 합계 약 160타) 대비 5초 유지가 실기에서 너무 짧게 느껴지는지는 플레이테스트 확인 항목으로 둔다.

---

### 6. [중간] S1에서 `[머무르기]` 버튼 자체를 없애는지, 안내(툴팁)만 철회하는지 모호하며 R4와 충돌 가능
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 4절 (101줄)
- **근거**:
  - `docs/PLAYTEST_1127_STUDY.md:70` (R4: 정차 중에만 선실 증설), `58` (R3: 정차 중에만 연료 구매)
  - `src/DesktopRail.Core/TrainSimulation.cs:124-125, 406-487` (`IsEventHoldActive`, `StayOnNextStation`, `ToggleStay`, `DepartNow`)
  - `src/DesktopRail.Core/GameSession.cs:13, 138-147, 177-182, 237-250, 283-315`
  - `game/Main.Layout.cs:474-491`, `game/Main.Input.cs:150-155, 235-240`, `game/Main.Menus.cs:62, 168-170, 271-272`
- **문제**: 101줄의 "`[머무르기]` 버튼 안내 철회"가 ① `[머무르기]` 버튼의 이벤트 홀드 관련 툴팁 문구(`Main.Layout.cs:486`)만 고친다는 뜻인지, ② `[머무르기]` 기능 자체(`StayOnNextStation`, `StayingAtStation`)를 없앤다는 뜻인지 불분명하다. 만약 `[머무르기]` 자체를 없애면, R4(정차 중에만 선실 증설)와 R3(정차 중에만 연료 구매)에서 기본 정차 60초를 놓쳤을 때 다음 역까지 10~15분을 다시 기다려야 하므로 UX가 나빠진다.
- **제안**: **이벤트 정차 연장(`IsEventHoldActive`, `AutoHoldOnEventStation`, `PendingStationHoldEntryIds`, `OfflineSettlement.StoryHoldStationName/EntryIds`)만 제거**하고, 사용자 수동 제어인 **`[머무르기]`(`ToggleStay`/`StayingAtStation`)는 유지**하되 툴팁 문구만 "정류장에 계속 머물며 선실 증설·연료 구매·풍경 감상"으로 고치는 것을 권장한다. 아울러 `EventStationHoldTests.cs`(77건 참조), `DialoguePresentationTests.cs`(26건 참조), `DebugShortcutTests.cs`(10건 참조) 및 `DevJumps.cs`의 `AutoHoldOnEventStation` 우회 코드 정리 계획을 설계에 포함한다.

---

### 7. [중간] R1 재보정 목표("0구간 구매 간격 5~8분" + "「기쁨」 6~8시간")와 현재 0구간 상한·28정차 고정의 긴장
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 2.1절 (39~40줄), 6절 (125줄)
- **근거**:
  - `python tools/economy_sim.py --verbose` 출력 (0구간 평균·최저가: 도달 `5.7h`, 시간당 구매 `3.0회`, 최종 레벨 `F7 E2 I5 W7` = 총 17회 구매)
  - `tools/economy_sim.py:51, 106-108` (`LOCKED_STORIES = {0: 4}`, 0구간 28정차 고정, `ENGINE_CAP(0) = 7`, `ZONE_CAP(0) = 13`)
- **문제**:
  1. 6~8시간 동안 5~8분마다 구매하려면 0구간에 **45~85회 구매**가 필요하다. R4(3구역 선실 개수 추가) 덕분에 구매 축이 4개→7개로 늘어 수용 자체는 가능해지지만, 현재 평균 사용자 도달 시간은 **이미 5.7시간**으로 목표(6~8시간)보다 빠르다.
  2. 구매가 잦아져 기관실 레벨이 빨리 오르면 도달 시간이 4시간대로 더 줄어들고, 반대로 R2(톱니 병목)를 강하게 걸면 톱니 대기 때문에 5~8분 구매 간격 목표가 깨진다.
  3. R4의 "정차 중에만 선실 증설" 제약도 현재 `economy_sim.py`(`shop()`이 매 분 실행)에 반영되어 있지 않아, 시뮬레이터가 실제보다 빠르게 선실을 사 버릴 수 있다.
- **제안**: 순서(S1·K1·R4 구조 반영 → R1·R2 일괄 재보정)는 그대로 유지하되, 재보정 시 ① `economy_sim.py`에 "선실 증설은 정차 중에만" 제약을 넣고, ② 0구간 도달 6~8시간을 맞추기 위해 기관실 `EngineStep`·비용 증가율(또는 `BaseStopMinutes`)을 함께 조정하며, ③ R1·R2 충돌을 피하도록 금화 중심 구매(공방·선실 등)와 톱니 병목 구매를 엇갈리게 설계한다.

---

### 8. [중간] `game/Main.Layout.cs` B1 수정 뒤 미사용 지역변수(`overBadge`, `overDevBtn`)와 구 주석 잔존
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 1절 (20~26줄), `game/Main.Layout.cs:433-434`
- **근거**:
  - `game/Main.Layout.cs:433-434` (`bool overBadge = IsOverNotificationBadge(local);`, `bool overDevBtn = ...;`)
  - `game/Main.cs:21` ("패널 밖 클릭 투과"), `game/Main.cs:161` ("패널 밖 클릭 투과 중에도 클릭 수신"), `game/CutsceneOverlay.cs:11, 39-40` ("패널 밖은 클릭 투과를 유지")
- **문제**: B1 수정(`git diff game/Main.Layout.cs`) 자체는 **최소화 뷰 드래그(`_state == DockState.Collapsed` 분기 유지), 컷신 무대(`CutsceneOverlay.HandleInput:141-142`), 툴팁(`_expandedRect.HasPoint` 가드), 구역 상세 드래그(`InteriorView.HandleInput:137-177`, 오히려 창 밖 여백 드래그가 안정화됨) 모두를 깨뜨리지 않는다.**
  - 다만 클릭 투과 분기 2개가 삭제되면서 `Main.Layout.cs:433-434`의 `overBadge`와 `overDevBtn`이 전혀 쓰이지 않는데도 매 프레임 `IsOverNotificationBadge(local)`을 호출하는 데드 코드로 남아 있고, `Main.cs`·`CutsceneOverlay.cs`의 주석이 예전 "패널 밖 클릭 투과" 규칙을 그대로 적고 있다. (컴파일러 경고 발생 여부는 직접 빌드하지 않아 불확실하나, `run_checks.ps1`의 빌드 경고 0 기준과 코드 가독성 차원에서 정리가 필요하다.)
- **제안**: `Main.Layout.cs:433-434`의 `overBadge`, `overDevBtn` 선언을 삭제하고, `Main.cs:21,161`·`CutsceneOverlay.cs:11,39-40` 주석을 "창 전체 클릭 수신(최소화 뷰 미니 탭 바깥만 투과)"에 맞게 갱신한다.

---

### 9. [중간] S1 반영 시 `economy_sim.py`의 `IDLE_CONFIRM_MIN` 재해석 방식 구체화 필요
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 4절 (101줄)
- **근거**: `tools/economy_sim.py:56-68, 475-477, 619-625`
- **문제**: 101줄은 `IDLE_CONFIRM_MIN` 가정을 "사연 진행 지연으로 옮김"이라고 적었다. 현재 시뮬레이터는 `is_story_stop`에서 `dwell = max(DWELL_MIN, confirm_min)`으로 열차를 세운다. S1에서 열차가 멈추지 않고 계속 달린다면, 방치 사용자가 30분 뒤에 대화를 확인하는 동안 **열차는 2~3개 정류장을 더 지나가며(운임·업그레이드 정상 진행) 그 정류장들에서는 사연 단계가 진행되지 않고 일반 정차로만 소비**된다. 즉 단순한 시간 지연이 아니라 **구간 완료에 필요한 총 정차 수 증가**로 모델링해야 하며, 확인 지연이 길수록 방치 사용자의 금화·레벨은 오히려 더 높아진 상태로 사연을 마치는 현상이 생긴다.
- **제안**: 시뮬레이터의 `run()`에서 `stops`와 별개로 `story_steps_done`·`pending_story_confirm_at`을 추적해, 확인 완료 전 도착은 경제 정산만 하고 사연 단계는 건너뛰도록 모델링하면 S1의 실제 플레이와 정확히 일치한다.

---

### 10. [낮음] 2.1절 시뮬레이터 인용 수치에 "최저가 구매 기준" 명시 누락
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 2.1절 (34~38줄)
- **근거**: `python tools/economy_sim.py --verbose` 출력
  - 최저가 구매 0구간: 평균 163G/시간·3.0회·12.4분, 적극 316G/시간·4.9회, 방치 163G/시간·1.9회·31.6분·대기 60.3%
  - 효율 구매 0구간: 평균 174G/시간·3.2회·12.3분, 적극 338G/시간·4.7회, 방치 161G/시간·1.9회·31.6분·대기 60.4%
- **문제**: 인용된 모든 수치는 최저가 구매 기준과 정확히 일치하지만, "최저가 구매 기준"이라는 단서가 빠져 있어 `--verbose` 출력의 효율 구매 표와 대조할 때 혼동할 수 있다.
- **제안**: 34줄 괄호 안에 `최저가 구매 기준`을 덧붙인다.

---

### 11. [낮음] 5.2절 V2(최소화 뷰 탭 가로 확장) 구현 시 `MiniTabPlacement`의 정사각형 가정 변경 필요
- **위치**: `docs/PLAYTEST_1127_STUDY.md` 5.2절 (119줄)
- **근거**: `game/Main.MiniTab.cs:60-72`, `game/Main.Layout.cs:37, 79`
- **문제**: 5.2절은 미니 탭을 `64×64 → 약 200×64`로 가로로 넓히는 안을 제시했다. 현재 `ResolveMiniTabRect(int size, ...)`와 `MiniTabPlacement.Resolve(..., int size, ...)`는 정사각형 단일 `size`를 전제한다.
- **제안**: V2 설계 시 `MiniTabPlacement.Resolve`를 `(int width, int height)`로 확장하고 `MiniTabPlacementTests.cs`도 직사각형 클램프 케이스로 갱신한다.

---

## 7절 오너 결정 및 4·2.4·3절 해석에 대한 의견

### 7절 오너 결정
- **S1 읽지 않은 사연 ("읽어야 다음 단계")**: **동의** — 열차 운행·경제와 서사를 분리해 방치 대기 60% 악순환을 끊으면서도 미확인 대화가 쌓여 시간선이 역전되는 문제를 막는다(단, `maxSectionStops` 제거와 사연 간 간격 재설계가 필수).
- **R2 톱니 ("공방 유지 + 병목 재보정")**: **동의** — 공방 칸·버프·승무원 배치 구조를 깨지 않고 수치만으로 톱니에 의미를 부여할 수 있다(단, R1의 5~8분 구매 간격과 충돌하지 않게 소비처 배분 필요).
- **R4 선실 범위 ("연료실·여관·공방 셋 다")**: **동의** — 기관실 1칸 고정으로 속도 폭주를 막으면서 나머지 3구역을 동일한 "효율 × 선실 수" 구조로 통일해 클리커식 성장 감성을 일관되게 제공한다.
- **S1 승무원 합류 ("사연을 확인한 그 다음 정류장")**: **동의** — 정차 연장 없이도 사연 완료와 승무원 합류의 서사적 연결을 자연스럽게 유지한다(단, 다음 사연 시작과 같은 정류장에 겹치지 않는 우선순위 규칙 필요).
- **K1 "4배" 해석 ("게이지당 2배 = 40타")**: **동의** — 키 구역 강요를 없애고 공방 버프 소외까지 해소하는 균형 잡힌 타협점이다(단, 5초 유지 타이머와 40타의 체감 균형은 실기 테스트로 재확인 권장).

### 4·2.4·3절 해석
- **4절 해석 (정류장 도착 트리거 합류에만 적용, 시간 트리거 첫 승무원·해금 보상 승무원은 유지)**: **동의** — `crew_ch0_first`는 1시간 경과 알림, `crew_ch0_joy`는 감정 조율 즉시 보상으로 정류장 도착과 무관하므로 범위 한정이 정확하다.
- **2.4절 해석 (효율 레벨 + 선실 수 통합, 칸별 레벨 트랙·3.5배율 제거, 5개당 1칸 최대 +3칸, 정차 중 증설)**: **조건부 동의** — 구조 단순화와 연출 방향은 타당하나, 승무원 슬롯·보너스 공식 전환, 5개당 경계값(5 vs 6), 하중 공식 재설계, 그리고 `[머무르기]` 유지 여부가 설계에서 반드시 보완되어야 한다.
- **3절 해석 (세지 않는 키만 유지, 그룹 4의 10타 예외 제거해 4게이지 모두 40타, 평균 버프 재측정)**: **동의** — 무작위 배분에서는 그룹 4 예외를 둘 근거가 없으며, 실제 시뮬레이션에서도 4구역 평균 버프가 약 `×1.10`으로 균등화된다.
