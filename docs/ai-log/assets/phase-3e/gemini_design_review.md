# Phase 3E 기술 설계 교차 검토 보고서

- **사용 모델**: Gemini 4 Neon (Medium)
- **검토 날짜**: 2026-11-27
- **검토 대상**: `docs/PHASE3E_TECH.md` (v0.1)
- **브랜치 확인**: `tunde02/design-playtest-1127` (요청과 일치, 읽기 전용 유지)
- **직접 실행한 명령 목록**:
  1. `git branch --show-current; Get-ChildItem -Name tests\DesktopRail.Core.Tests\`
  2. `python tools/economy_sim.py --verbose`
  3. `Select-String` 기반 홀드/칸/테스트 심볼 참조 집계 및 `tools/KeyProbe/Program.cs` 확인
  4. `Select-String` 기반 `game/Main*.cs` 및 `game/data/*.json` 참조 확인
  5. `python -c "..."` — K1 무작위 40타(개별 유지 vs 공용 유지) 평균 버프 시뮬레이션 및 R4 선실 개수 임시 수치 0구간 도달 시간 시뮬레이션

---

## 요약

총 **8건**의 지적 사항을 확인했다(**높음 3 · 중간 4 · 낮음 1**).
오너 결정(D1~D6)의 방향은 전반적으로 충실히 반영되어 있으나, ① 사연 간격·전조·합류 정차 번호가 3.2·3.3·3.4·3.7절 사이에서 서로 충돌하고, ② 사연 효과·완료를 확인 순간으로 옮길 때의 영속 스냅샷·복원·일지 일괄 읽음·도감 파급이 누락되었으며, ③ 선실 개수 모델의 승무원 배율(`÷ V`)이 그림 칸 경계(C=4→5)에서 보너스 급락·역전을 일으킨다.

---

## 지적 목록

### 1. [높음] 3.2·3.3·3.4절의 사연 간격·전조·합류 정차 번호 계산 충돌 및 오프바이원(±1) 오류

- **위치**: `docs/PHASE3E_TECH.md` 3.2절(68~70줄), 3.3절(74~83줄), 3.4절(86~89줄), 3.7절(113줄)
- **근거**: `game/data/story_ch0.json:100-105`, `:170-179`, `:208-216`, `:311`, `:387`, `:463`, `:539`, `src/DesktopRail.Core/EconomyRules.cs:198-209`
- **문제**:
  1. **사연 간격 공식의 오프바이원**: 3.2절은 "사연 k(k ≥ 2)는 사연 k−1의 마지막 단계를 확인한 정차 번호 + 사연 길이 뒤의 첫 도착에서 시작한다"며 "제때 읽는 사용자는 지금 일정(1·9·17·25, 28정차에 끝)과 정확히 같다"고 적었다. 그러나 0구간 기준 사연 1의 마지막 단계가 4정차라면, 사이에 일반 정차 4번(5·6·7·8정차)을 둔 뒤 사연 2가 시작하는 정차는 **9정차** = `4 + 4 + 1`이다.
     - 3.3절 표(`4 + 4 = 8`, `12 + 1 = 13`)처럼 "A + B 뒤의 첫 도착"을 `SectionStops >= A + B`로 구현하면, 사연 2를 20정차에 늦게 확인했을 때 `20 + 4 = 24정차`가 되어 사이 일반 정차가 3번(21·22·23)뿐이다. 반면 3.7절 테스트 4번은 "20정차에 확인 → 사연 3은 25정차 뒤 첫 도착"이라고 `confirmStop + storyLen + 1`(=25)을 전제로 적어 문서 내부 기준이 엇갈린다.
  2. **3.3절 표가 3.4절(A5)의 2정차 밀림을 반영하지 않음**: 3.4절(A5)대로 2정차에 루카 합류가 사연 1의 2단계를 3정차로 밀면, 제때 읽는 사용자의 사연 1은 **1·3·4·5정차**에 진행되어 마지막 확인 정차 번호가 **5정차**가 된다.
     - `confirmStop + L + 1` 기준: `ch0_foreshadow_1`은 `5 + 4 = 9정차`(표는 8), 사연 2는 `10~13정차`, `ch0_foreshadow_2`(클라라)는 `13 + 1 = 14정차`(표는 13), 사연 3은 `18~21정차`, 사연 4는 `26~29정차`(총 29정차).
     - `confirmStop + L` 기준: 9정차에서 `ch0_foreshadow_1`(`5 + 4 = 9`)과 사연 2(`max(5 + 4, 9) = 9`)가 **충돌**해 A5로 사연 2가 10~13정차로 밀리고, 클라라는 14정차, 사연 3은 `max(13 + 4, 17) = 17~20정차`, 사연 4는 `max(20 + 4, 25) = 25~28정차`가 되어 3.4절이 주장한 **29정차**가 아니라 **28정차**로 되돌아온다.
- **제안**:
  - 3.2절 공식을 명시적으로 `SectionStops >= prevStoryConfirmedStop + storyLen + 1` (사이 일반 정차 정확히 `storyLen`번)으로 확정하고, 3.3절의 `stopsAfterConfirm`은 `SectionStops >= confirmedStop + stopsAfterConfirm`으로 구분해 적는다.
  - 3.3절 표의 제때 읽는 사용자 발동 정차를 3.4절(A5)과 일치시켜 `ch0_foreshadow_1` = **9정차**, `ch0_foreshadow_2`(클라라) = **14정차**로 수정한다. 3.6절 경제 시뮬레이터도 클라라 합류 시점과 0구간 29정차를 같은 규칙으로 맞춘다.

---

### 2. [높음] 사연 단계 효과·완료를 "확인 순간"으로 옮길 때의 스냅샷·복원·일괄 읽음·도감 파급 누락 (점검 5a)

- **위치**: `docs/PHASE3E_TECH.md` 3.1절(59~62줄), 3.2절(68~71줄)
- **근거**: `src/DesktopRail.Core/Story/StoryEngine.cs:159-169`, `:299-309`, `:460-508`, `:612-613`, `:615-780`, `:804-878`, `src/DesktopRail.Core/Snapshots.cs:55-95`, `src/DesktopRail.Core/Codex/CodexCatalog.cs:74-83`
- **문제**:
  1. **영속 스냅샷 필드 누락**: 3.2절·3.3절이 저장·복원 뒤에도 유지되려면 ① 사연별 마지막 단계 확인 정차 번호(예: `StoryConfirmedAtStop: Dictionary<string, int>`)와 ② 현재 `ActiveStory` 단계의 확인 완료 여부(예: `ActiveStoryProgress.IsCurrentStepConfirmed`)가 `StoryStateSnapshot` / `ChapterProgressSnapshot`에 저장되어야 하는데 설계에 빠져 있다.
  2. **`RestoreSnapshot`의 조기 완료 버그**: `StoryEngine.cs:718-724`는 복원 시 `active.CurrentStep >= pair.Story.Steps.Count`이면 무조건 `_completedStoryIds.Add(active.StoryId)` + `EnsureStoryMaterialsPreserved` + `prog.ActiveStory = null`을 실행한다. 새 규칙에서는 마지막 단계(예: 4단계)가 도착했으나 **아직 미확인**인 상태로 저장될 수 있으므로, 현 코드 그대로 두면 재실행 시 읽지 않은 사연이 강제 완료되고 보상이 조기 지급되며 `StoryConfirmedAtStop`도 비어 후속 사연·클라라 합류가 깨진다.
  3. **확인 메서드의 `TrainSimulation` / 현재 정차 번호 전달 누락**: 현재 `AcknowledgeBubble(string entryId)`, `MarkJournalRead(string entryId)`, `MarkAllJournalRead()`(`StoryEngine.cs:299`, `:460`, `:484`)는 `TrainSimulation`이나 `SectionStops`를 받지 않는다. 확인 순간 `ApplyEffects(step.Effects, sim)`(향후 `AddCrew` 등 `sim` 의존 효과 포함)와 `StoryConfirmedAtStop = sim.SectionStops`를 기록하려면 시그니처 확장 또는 `GameSession` 경유 확인 API가 필요하다.
  4. **`MarkAllJournalRead()` 경로 누락**: 일지 탭의 "모두 읽음"(`StoryEngine.cs:484-508`)은 미확인 일지를 읽음 처리하고 `_bubbleQueue.Clear()`만 수행한다. 여기서 대기 중인 사연 단계의 효과·완료·확인 정차 번호를 함께 처리하지 않으면 사연이 영구 교착된다.
  5. **도감(`CodexCatalog`) 조기 해금**: `CodexCatalog.cs:78`은 `StoryEngine.HasReachedStoryStep`(`:159-169`)을 호출해 `active.CurrentStep >= stepIndex`를 본다. 도착 즉시 `CurrentStep`을 올리면 읽기도 전에 도감이 해금되어 "읽어야 진행·보상" 원칙과 어긋난다.
  6. **앰비언트 등급 사연(`presentation: "ambient"`) 및 `StoryDialoguePending` 정리**: 앰비언트 등급 사연은 도착 즉시 동일 확인 헬퍼(효과 적용 + 완료 + `StoryConfirmedAtStop` 기록)를 타야 후속 사연·`afterStoryConfirmed`가 끊기지 않는다. 또한 3.1절에서 `HasPendingRequiredStoryDialogue`를 완료 조건과 합친다고 했으나, 기존 `EmotionUnlockFailure.StoryDialoguePending`(`StoryModels.cs:234`)과 관련 테스트의 유지/제거 여부가 명시되지 않았다.
- **제안**:
  - `ActiveStoryProgress`에 `bool IsCurrentStepConfirmed`를 추가하고, `ChapterProgressSnapshot`(또는 `StoryStateSnapshot`)에 `Dictionary<string, int> StoryConfirmedAtStop`을 추가한다.
  - 단일 내부 메서드 `ConfirmStoryStep(...)`을 두고 `AcknowledgeBubble`, `MarkJournalRead`, `MarkAllJournalRead`, 앰비언트 등급 사연 도착이 모두 이 경로를 타게 통일한다.
  - `RestoreSnapshot`(:718)은 `active.IsCurrentStepConfirmed`이거나 대본 축소로 해당 단계가 사라진 경우(`active.CurrentStep > pair.Story.Steps.Count`)에만 자동 완료하도록 분리한다.
  - `HasReachedStoryStep`은 확인된 단계(`active.IsCurrentStepConfirmed ? active.CurrentStep : active.CurrentStep - 1`)까지만 인정하게 수정한다.

---

### 3. [높음] 선실 개수 모델의 승무원 배율(`÷ V`)이 그림 칸 경계에서 보너스 급락·역전을 유발 (점검 5d)

- **위치**: `docs/PHASE3E_TECH.md` 5.1절(156~160줄), 5.4절(186줄)
- **근거**: `src/DesktopRail.Core/TrainSimulation.cs:17-19`, `:1141-1142`, `src/DesktopRail.Core/EconomyRules.cs:41-42`, `:73-74`
- **문제**:
  1. **명제 오류**: 5.1절은 `승무원 배율 = 1 + (0.2 × S + 0.05 × G) ÷ V`가 "지금 공식에서 승무원이 칸마다 고르게 앉았을 때의 칸 평균과 같다"고 주장한다. 이는 산출에 `V`를 곱할 때만 성립하며, 새 공식은 `V`가 아니라 **`C`(선실 수)**를 곱한다(`시설 배율 × C × 승무원 배율`).
  2. **경계(C = 4→5, 9→10, 14→15)에서의 보너스 급락과 승무원 기여 역전**:
     - 예: 사연 승무원 2명(`S = 2, G = 0`)이 배치된 구역.
     - `C = 4` (`V = 1`): 승무원 배율 = `1 + 0.4 / 1 = ×1.40`(+40%). 총 계수 = `4 × 1.40 = 5.60` (승무원 기여 `+1.60`).
     - 선실 1개 증설 → `C = 5` (`V = 2`): 승무원 배율 = `1 + 0.4 / 2 = ×1.20`(+20%)로 **갑자기 반토막** 난다. 총 계수 = `5 × 1.20 = 6.00` (승무원 기여 `+1.00`, 오히려 **0.60 감소**).
     - `C = 3 → 4` 증설 시 산출이 `+1.40` 올랐는데, 더 비싼 `C = 4 → 5` 증설(그림 칸이 늘어나는 기분 좋은 마일스톤)에서는 `+0.40`만 오르고(일반 승무원 1명 추가 시 `+0.325`) UI의 승무원 보너스 표시가 `+40% → +20%`로 떨어지는 부자연스러운 UX가 발생한다.
- **제안**:
  - 그림 칸 수 `V`는 시각 표시와 승무원 슬롯 상한(`2 × V`, `V`)에만 쓰고, 승무원 배율은 계단이 없는 연속식으로 바꾼다.
  - **대안 A(권장)**: `승무원 배율 = 1 + (0.2 × S + 0.05 × G) ÷ C` (동치: `산출 = 시설 배율 × (C + 0.2 × S + 0.05 × G)`). 선실 1개당 증가폭이 항상 정확히 `+1.0 × 시설 배율`로 일정하며 역전이 전혀 없다.
  - **대안 B**: 후반에도 승무원 비중을 유지하고 싶다면 `1 + (0.2 × S + 0.05 × G) ÷ (1 + (C - 1) / 5.0)` 같은 연속 분모를 쓴다.

---

### 4. [중간] "한 정류장에 핵심 대화 하나"(A5)의 우선순위 기준과 `DevJumps` 파급 누락 (점검 5b)

- **위치**: `docs/PHASE3E_TECH.md` 3.4절(86~90줄), 3.5절(95·97줄)
- **근거**: `src/DesktopRail.Core/Story/StoryEngine.cs:399-441`, `game/data/story_ch0.json:93-96`, `:164-167`, `:202-205`, `src/DesktopRail.Core/Dev/DevJumps.cs:57-86`, `:141-169`
- **문제**:
  1. **승무원 합류 vs 전조 판정 기준 불명확**: 3.4절은 우선순위를 `승무원 합류 > 전조 > 사연 단계`로 정했지만, `story_ch0.json`에서 `ch0_first_crew`(루카)는 `kind: "bubble", priority: 80`이고, `ch0_foreshadow_1`(전조 1)과 `ch0_foreshadow_2`(클라라 합류)는 둘 다 `kind: "foreshadow", priority: 85`다. 현 코드(`StoryEventDef`)에 "승무원 합류" 전용 `NarrativeKind`가 없으므로 `Effects.Any(e => e.Type == StoryEffectType.AddCrew)`로 분류할지 `Priority`로 통일할지 명시가 필요하다.
  2. **타 트리거와의 경계 미명시**: 정류장 외 트리거(`OnElapsedSeconds`, `OnFuelStall`, `OnGameStart`, `ManualOnly`)는 이 규칙의 대상이 아님을 명시해야 하며, 향후 `OnStationArrival` 컷신이 들어올 때의 우선순위 위치도 정해 두는 편이 안전하다.
  3. **`DevJumps` 두 메서드가 깨짐**:
     - `JumpToNextStoryStop`(`DevJumps.cs:73`)은 `session.Story.LastStationArrivalResult?.HasBlockingDialogue == true`로 다음 스토리 역을 찾는다. 3.5절대로 도착 시 `Blocking` 반환값을 단순히 삭제하면 `JumpToNextStoryStop`이 동작하지 않는다.
     - `JumpToSectionClimaxReady`(`DevJumps.cs:146-163`)는 `targetStops = session.Simulation.RequiredStopsForCurrentSection`(=28)까지 점프한다. 3.4절(A5)로 0구간 완주가 **29정차**가 되면 28정차에서 멈춰 사연 4의 4단계에 도달하지 못하고 `--dev-shot=tuner|party` 및 `DebugShortcutTests`가 실패한다.
- **제안**:
  - `OnStationArrived`의 단일 핵심 대화 선택 우선순위를 코드 기준으로 명시한다(예: `AddCrew` 효과 포함 이벤트 > `Foreshadow`/`Cutscene` > 기타 `OnStationArrival` 이벤트 > 사연 단계, 동률 시 `Priority` 내림차순).
  - `StationArrivalNarrativeResult`를 `HasCoreDialogue` / `EmittedEntryId` 형태로 유지해 `DevJumps.JumpToNextStoryStop`이 계속 동작하게 한다.
  - `JumpToSectionClimaxReady`는 고정 `RequiredStopsForCurrentSection` 대신 "현재 구간 감정의 `RequiredStoryIds`가 모두 완료될 때까지(안전 상한 포함)" 점프하도록 변경한다.

---

### 5. [중간] 단위 ⓪(`TrainSimulation` 분해) 선행 시 ③에서의 중복 재작업 범위 (점검 5e)

- **위치**: `docs/PHASE3E_TECH.md` 2절(43~52줄), `docs/PHASE3D_TECH.md` 2절(39~52줄)
- **근거**: `src/DesktopRail.Core/TrainSimulation.cs:184-193`, `:534-741`, `:781-881`, `:949-1080`
- **문제**:
  - 2절은 3D 단위 ①(`TrainSimulation` 분해)을 단위 ⓪으로 먼저 수행하면 "③의 읽기·변경 범위가 준다"고 설명했다.
  - 그러나 ⓪에서 추출하는 3개 파일(`TrainPreviewCalculator.cs`, `TrainSnapshotMapper.cs`, `CrewRoster.cs`)과 `LoadMultiplierFor(int nonEngineCars)` 공식 통합은 **전부 ③(R4 선실 개수)에서 시그니처와 구현을 전면 재작성**하게 된다(`carIndex` 제거, `AddCar` → `AddCabin`, `Cars` → `Zones`, `AssignedCarIndex` 제거, `LoadMultiplier` → `k_C × 선실 수`).
  - 따라서 ⓪이 ③의 "충돌"을 줄이는 효과는 제한적이고(①에서 `IsEventHoldActive` 15곳도 지우므로 ⓪ 직후 바로 건드림), 실질적 이점은 ③ 워커가 읽어야 할 파일 크기를 1143줄에서 600줄 이하로 줄이는 것뿐이다. 특히 `PHASE3D_TECH.md` 2절의 두 번째 커밋("공식 통합 커밋")은 ③에서 곧바로 폐기되므로 순수 낭비다.
- **제안**:
  - **대안 A(순서 유지·경량화)**: ⓪을 유지하되 `LoadMultiplierFor` 공식 통합 커밋은 생략하고 순수 파일 분리(`TrainPreviewCalculator`, `TrainSnapshotMapper`, `CrewRoster`, `TransitionTo`) 1커밋만 수행한다.
  - **대안 B(순서 조정)**: ①·②를 먼저 끝내고, ③을 `ZoneState` 모델로 바꿀 때 처음부터 3개 파일로 분리 작성한다(③의 변경량이 크므로 `Core 모델+분해`와 `게임 UI+시뮬레이터` 2소단위로 분할).

---

### 6. [중간] R4 임시 수치의 공방 톱니 0 버그 및 시뮬레이터 구매 정책 미정의 (점검 5d)

- **위치**: `docs/PHASE3E_TECH.md` 5.1절(156~161줄), 5.2절(175줄), 5.3절(181줄)
- **근거**: `src/DesktopRail.Core/EconomyRules.cs:96-103`, `tools/economy_sim.py` 기반 Python 직접 시뮬레이션 결과
- **문제**:
  1. **임시 수치 0구간 도달 시간 실측**: 5.2절 임시 수치(효율 기본 × 2, 증가율 1.25, `k_C = 0.04`, 상한 `5 + 5k`, 29정차·클라라 14정차)로 0구간 「기쁨」을 직접 시뮬레이션한 결과, 평균 사용자·최저가/효율 모두 **5.80시간**으로 기존(5.6시간) ±1시간 조건은 통과한다.
  2. **공방 선실 톱니 비용 0 문제**: `EconomyRules.UpgradeBaseGear(ZoneType.Workshop)`은 **0**이다(`EconomyRules.cs:101`). 5.2절의 "톱니 기본은 효율의 2배"를 그대로 적용하면 공방 선실 증설은 `0 × 2 = 0`이 되어 톱니를 전혀 쓰지 않는다. 6절의 "선실 증설은 톱니 비중을 높게 둔다"는 방향과 모순된다.
  3. **엔딩 승무원 14명 수용과 저선실 주의점**: `V = 1 + min(3, ⌊C ÷ 5⌋)`에서 기관실 2자리 + 3구역 × 최대 8자리 = **최대 26자리**이므로 상한 기준 14명 수용은 충분하다(2구간 상한 `5 + 5×2 = 15` → 4칸 도달도 계산 정확). 단, 플레이어가 선실을 5 미만으로만 유지하면(`V = 1` 고정) 총 8자리뿐이라 4구간(10명)부터 배치가 막히므로 UI에 "선실 5개마다 승무원 자리 +2" 안내가 필요하다.
  4. **시뮬레이터 정차 중 구매 유보 정책 미정의**: 주행 중에는 선실 증설이 후보에서 빠져, 최저가 정책이 선실을 기다리지 않고 더 비싼 효율 업그레이드를 먼저 사 버린다(위 시뮬레이션에서도 0구간 끝까지 선실을 1~2개만 구매). ④ 재보정 전에 시뮬레이터가 선실을 위해 정차까지 금화를 유보할지 여부를 정해야 한다.
- **제안**:
  - 5.2절 임시 수치에서 공방 선실의 톱니 기본 비용을 `0 × 2` 대신 명시적 양수(예: `10`)로 지정한다.
  - 5.3절 시뮬레이터 항목에 정차 중 선실 증설의 금화 유보 정책을 한 줄로 명시한다.

---

### 7. [중간] K1·R4·S1에서 누락된 게임 UI·데이터 파급 및 `BuffSet.AddRandom` 0타 가드 (점검 5c)

- **위치**: `docs/PHASE3E_TECH.md` 4.2절(129~135줄), 4.4절(144~145줄), 5.3절(180줄)
- **근거**: `game/ResourceView.cs:22-25`, `:92`, `:295`, `game/data/ui_glossary.json:31`, `:48-90`, `game/CrewView.cs:312`, `:347-348`, `:404`, `:525`, `:648-666`, `game/InteriorView.cs:46-68`, `game/Main.cs:214`, `:271`, `src/DesktopRail.Core/BuffGauge.cs:29-46`
- **문제**:
  1. **`BuffGauge.Touch(now)`와 0타 가드(점검 5c)**: `BuffGauge.Touch(now)`가 `_levelAtLastInput = Level(now); _lastInput = now;`를 수행하면 기존 감소 규칙(`BuffGauge.cs:29-35`)과 충돌 없이 감소 중이던 게이지도 현재 레벨에서 5초 유지된다. 그러나 `Main.cs:214`가 매 프레임 `_buffs.AddRandom(strokes.Sum(), now)`를 부르므로, `totalStrokes <= 0`일 때 `Touch(now)`를 건너뛰는 조기 반환 가드가 빠지면 게이지가 영원히 줄어들지 않는다.
  2. **K1 공용 유지 평균 버프 실측**: 직접 시뮬레이션 결과(40타 무작위 1/4 분배):
     - 개별 유지: 개발자 ×1.073, 사무직 ×1.133, 가벼운 사용 ×1.001.
     - **공용 유지(A2)**: 개발자 **×1.109**, 사무직 **×1.153**, 가벼운 사용 **×1.004** (네 게이지 동일, 개발자·사무직 중간값 약 **×1.13**). 공방(그룹 4) 평균 버프가 기존 ×1.05에서 ×1.13으로 크게 오르므로 ④ 재보정 시 반영이 필요하다.
  3. **누락된 UI·데이터 파일**:
     - `game/ResourceView.cs:22-25`: `"왼손 자음"`, `"오른손 모음"`, `"제어 키"`, `"숫자·특수"` 부제목과 `:92` 헤더 문구가 4그룹 키보드 체계를 하드코딩한다.
     - `game/data/ui_glossary.json:48-90`: `key_group_1~4`와 구역 태그에 옛 키보드 그룹 설명이, `:31`·`:50`에 "칸 증설" 설명이 남아 있다.
     - `game/CrewView.cs:347-348`: 빈 목록 안내가 `"누적 운행 1시간: 루카"`, `"0구간 중간 전조(16정차): 클라라"`로 옛 시점을 가리킨다. `:312`, `:404`, `:656-664`의 `"+20%"` 문구도 R4 배율 공식에 맞춰야 한다.
     - `game/InteriorView.cs:46-68`: `UpgradePreviewCacheKey`·`AddCarPreviewCacheKey`가 `CarIndex`·`CarCount`·`ZoneLevelSum` 기반이라 구역 단위로 함께 바꿔야 한다.
     - `game/Main.cs:271`: `UpdateVisualizer(strokes, now, visualDt)` 호출부도 `dealt`로 바꿔야 4.2절의 `:380-382` 변경이 실제로 동작한다.
- **제안**:
  - 4.2절에 `AddRandom`의 `if (totalStrokes <= 0) return new int[4];` 가드, `Main.cs:271`, `ResourceView.cs`, `ui_glossary.json` 갱신을 명시한다.
  - 3.5절·5.3절에 `CrewView.cs:347-348`·`ui_glossary.json`·`InteriorView` 캐시 키 갱신을 추가한다.

---

### 8. [낮음] 설계 문서의 코드 참조 개수 및 영향 테스트 목록 불일치

- **위치**: `docs/PHASE3E_TECH.md` 3.5절(93~98줄), 3.7절(117줄), 4.4절(143~144줄), 5.4절(185줄)
- **근거**: `src/`, `game/`, `tests/` 전체 심볼 검색 및 `tests/DesktopRail.Core.Tests/BuffGaugeTests.cs:53-60`, `InputPipelineTests.cs:1-69`, `StoryEngineTests.cs:15-97`
- **문제**:
  1. **3.5절 홀드 관련 참조 개수 오차**:
     - `GameSession.cs`: 설계 "12곳" → 실제 홀드 관련 심볼 참조 **52곳**(핵심 메서드/분기만 세도 20곳 이상).
     - `StoryEngine.cs`: 설계 "4곳" → 실제 `_stationHoldEntryIds`·`RehydrateStationHoldFromJournal`·`ResolveStationHoldEntry` 등 **10곳 이상** + `StoryModels.cs:250-254`의 `StationArrivalNarrativeResult`.
     - `DevJumps.cs`: 설계 "12곳" → 실제 **15곳**.
     - `TrainSimulation.cs`(15곳, `OfflineSettlement` 3곳 별도), `Main.Draw.cs`(4), `Main.cs`(2), `Main.Init.cs`(1), `Main.Layout.cs`(1), `Main.Menus.cs`(1)는 일치.
  2. **4.4절 테스트 파일 오기**: "`BuffGaugeTests`는 그대로(`Touch` 테스트만 추가)"이고 "`InputPipelineTests` 등 중 그룹 1 키 → 연료실 버프 단언을 바꾼다"고 썼으나, 실제로는 **`InputPipelineTests.cs`에 버프 테스트가 없고**, **`BuffGaugeTests.cs:54-60`(`BuffSet_UsesGddStrokeCaps`)**가 `set.Add(new[] { 20, 20, 20, 10 }, now: 0)`을 직접 단언한다.
  3. **3.7절·5.4절 영향 테스트 누락/개수 오차**:
     - `StoryEngineTests.cs:15-97`의 `[Trait("Category", "Data")]` 데이터 테스트 2개가 `MidSectionForeshadowStop(0)`과 전조 충돌 검사를 직접 단언한다(3.7절 목록에 명시 필요).
     - `EmotionTunerPanelTests.cs`에도 홀드 참조 2곳이 있다.
     - `UpgradePreviewTests.cs`: 설계 "16곳" → 실제 칸/미리보기 API 참조 **30곳**(`TrainSimulationTests.cs` 9곳은 일치). `TrainSimulationPhase3Tests.cs`의 승무원 배치·칸 참조도 5.4절 목록에 빠져 있다.
- **제안**: 3.5절·3.7절·4.4절·5.4절의 파일명과 참조 개수를 실제 코드 기준으로 정정한다.

---

## AI 결정(A1~A5) 검토 의견

| # | 판단 | 이유 |
|---|---|---|
| **A1** (`[머무르기]` 유지, 스토리 정차 연장 제거) | **동의** | 선실 증설·연료 구매가 정차 중에만 가능하므로 수동 머무르기가 필수이며, 오너의 S1 의도(강제 대기 제거)와 정확히 맞다. |
| **A2** (버프 유지 시간 4게이지 공용 5초) | **동의** | 무작위 1/4 분배에서 개별 유지면 타이핑 중에도 게이지가 따로 꺼져 거슬림이 커지며, 공용 유지 실측 평균(개발자 ×1.11, 사무직 ×1.15)도 균형 잡혀 있다(단 `totalStrokes == 0` 가드 필수). |
| **A3** (무작위 분배는 `BuffSet`, 난수 주입) | **동의** | 입력 계층·`KeyProbe --selftest`·`InputMinuteLog`의 결정성을 유지하면서 단위 테스트 재현성(고정 시드)까지 확보하는 가장 깔끔한 경계다. |
| **A4** (그림 칸 수 `V = 1 + min(3, ⌊C ÷ 5⌋)`) | **동의** | 오너 원문("선실 5개마다 1개씩", 최대 +3칸)과 정확히 일치한다. 단, `V`는 시각 표시와 승무원 슬롯 상한에만 쓰고 승무원 배율 분모에서는 분리해야 경계 급락을 막을 수 있다(지적 #3). |
| **A5** (한 정류장에 핵심 대화 하나: 합류 > 전조 > 사연) | **동의(조건부)** | 2정차 루카+사연 겹침과 확인 부담을 깔끔하게 해소한다. 단, 이로 인해 밀리는 0구간 정차 일정(전조 1 = 9정차, 클라라 = 14정차, 완주 = 29정차)과 `DevJumps.JumpToSectionClimaxReady`를 일관되게 맞춰야 한다(지적 #1, #4). |
