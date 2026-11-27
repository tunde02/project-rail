# Phase 3E 단위 ① (S1 사연 분리 · 루카 분리 · D7) 구현 교차 검토 보고서

- 검토 대상: `git diff main..HEAD` (브랜치 `tunde02/phase-3e-story-split`, 커밋 6건: `0bd3d76`, `b89cd80`, `f9a1f41`, `0032233`, `2011d7b`, `0881ad3`)
- 기준 명세: `docs/PHASE3E_TECH.md` 3절(3.1~3.7), `docs/PLAYTEST_1127_STUDY.md` 4·7절
- 직접 실행한 검증:
  - `pwsh -NoProfile -File tools/run_checks.ps1`: 데이터 검증 9 PASS, 시뮬레이션 229 PASS, 게임 빌드 경고 0 PASS, 경제 시뮬레이터 = 기준 출력 PASS, `KeyProbe --selftest` FAIL(아래 '불확실' 참고)
  - `python tools/economy_sim.py` 및 `--stress --autobuy --idle-confirm=0 / 30`: GDD 4.4.11 표 수치와 전부 일치 확인

---

## 1. 항목별 점검 요약 (a~f)

| 항목 | 결과 | 요약 |
|---|---|---|
| a. 사연 단계 확인 경로 | **대체로 양호** (다장 경계 지적 #4) | 말풍선 넘김(`AcknowledgeBubble`), 일지 읽음(`MarkJournalRead`), 모두 읽음(`MarkAllJournalRead`), 일상 대화 등급 도착(`DeliverStoryStep`) 모두 `ConfirmStoryEntry` 단일 경로를 탄다. `game/` 호출부도 전부 `GameSession` 경유. |
| b. 한 도착 핵심 대화 하나(3.4) | **양호** | `CoreDialogueRank`(`addCrew` 0 → `foreshadow`/`cutscene` 1 → 기타 정류장 이벤트 2 → 사연 단계 4)가 명세와 일치. 미뤄진 이벤트·사연은 조건이 남아 다음 도착에 재평가된다. |
| c. 저장·복원 | **대체로 양호** (보강 제안 #5) | 마지막 단계 미확인 상태 보존, `StoryConfirmedAtStop` 부재 시 `0` 폴백, `ch0_foreshadow_1`/`ch0_foreshadow_2`/`ch0_first_crew`의 소급 방지 제거 모두 정상 동작. |
| d. 경제 시뮬레이터 & GDD 수치 | **수치 일치 / 문구 모순 1건** (#3) | `StoryProgress`가 확인 지연을 정차 수 증가로 정확히 모델링. GDD 4.4.11 모든 표·`--stress --autobuy` 수치가 실제 출력과 일치하나, `docs/GDD.md:378`에 이전 커밋 문구 모순이 남음. |
| e. 루카 만남→합류 분리(`afterEventConfirmed`) | **0구간 정상 / 컷신 일반화 버그** (#1) | 0구간 `ch0_luka_meet`→`ch0_first_crew`는 읽기 전 합류가 불가능하며 저장·복원도 정상. 단, `StoryEngine.CompleteCutscene`이 `EventConfirmedAtStop`을 기록하지 않는 일반화 빈틈 존재. |
| f. D7(`PendingCoreEntryId`) | **실게임 정상 / DevJumps 컷신 버그** (#2) | 일지 `IsRead` 단일 판정 + 부재/읽음 시 자동 비움으로 교착 방지. 시뮬레이터 `core_confirm_at` 직렬화도 일치. 단, `DevJumps.ConfirmAllBubbles`가 컷신 채널 정류장 이벤트를 처리하지 못함. |

---

## 2. 지적 사항

### #1. [중간] `CompleteCutscene`이 `EventConfirmedAtStop`을 기록하지 않아 컷신 채널 이벤트의 `afterEventConfirmed` 간격이 무시됨
- **위치**:
  - `src/DesktopRail.Core/Story/StoryEngine.cs:268-280` (`CompleteCutscene`)
  - `src/DesktopRail.Core/Story/StoryEngine.cs:365-387` (`RecordEventConfirmed`, `TryGetEventConfirmedStop`)
  - `src/DesktopRail.Core/GameSession.cs:137-143`
  - `game/Main.Input.cs:62-63`, `game/Main.DevShot.cs:50`
- **근거**: `StoryEngine.CompleteCutscene(string eventId)`는 `sim` 인자를 받지 않고 `SetJournalRead(eventId)`만 호출한다. `RecordEventConfirmed` 주석(`:363`)에는 "컷신처럼 일지 읽음이 먼저 처리된 경우도 여기서 기록된다"고 되어 있으나, 실제로는 `Main.Input.cs:62-63`에서 호출자가 `CompleteCutscene` 직후 `_session.MarkJournalRead(completedCut.EntryId)`를 따로 한 번 더 호출해 주는 것에 의존한다. `Main.DevShot.cs:50`이나 Core 테스트·호출부에서 `CompleteCutscene`만 부르면 `EventConfirmedAtStop`에 아무것도 기록되지 않는다.
- **문제**: 향후 `kind: "cutscene"` 또는 `"tutorial"` 이벤트를 다른 이벤트가 `afterEventConfirmed` + `stopsAfterConfirm >= 2`로 참조할 때, `CompleteCutscene`만 호출되면 `EventConfirmedAtStop`이 비어 `TryGetEventConfirmedStop`의 폴백(`stop = 0`)이 탄다. 예를 들어 10정차에 컷신을 보고 `stopsAfterConfirm: 4`(14정차 기대)여도 `11 >= 0 + 4`가 참이 되어 바로 다음 정류장(11정차)에 조기 발동한다.
- **제안**: `GameSession.CompleteCutscene(string eventId)` 파사드를 추가하고, `StoryEngine.CompleteCutscene(string eventId, TrainSimulation? sim = null)`(또는 `sim`을 받는 오버로드)에서 `sim is not null`이면 `RecordEventConfirmed(eventId, sim)`까지 일괄 처리한다. `Main.Input.cs:62-63`과 `Main.DevShot.cs:50`도 `_session.CompleteCutscene(...)` 단일 호출로 정리한다.

### #2. [중간] `DevJumps.ConfirmAllBubbles`가 컷신 채널 정류장 이벤트를 완료하지 않아 D7 대기가 영원히 풀리지 않음
- **위치**:
  - `src/DesktopRail.Core/Dev/DevJumps.cs:58-75` (`JumpToNextStoryStop`)
  - `src/DesktopRail.Core/Dev/DevJumps.cs:116-143` (`JumpToSectionClimaxReady`, `ConfirmAllBubbles`)
  - `src/DesktopRail.Core/Story/StoryEngine.Progress.cs:37-42`, `:62-63`, `:82-89`
- **근거**: 3.4절과 `CoreDialogueRank`는 `OnStationArrival` 트리거를 가진 `Cutscene`·`Tutorial` 이벤트를 핵심 대화로 분류하고 `prog.PendingCoreEntryId = coreEvent.Id`를 설정한다. 컷신 채널 이벤트는 `_bubbleQueue`가 아니라 `_cutsceneQueue`에 적재되며 일지 항목은 `IsRead = false`다.
- **문제**: `DevJumps.ConfirmAllBubbles`는 `TryPeekBubble` / `AcknowledgeBubble`만 반복하므로, `OnStationArrival` 컷신이 한 번 뜨면 `PendingCoreEntryId`의 일지가 영원히 미읽음으로 남는다. 그 결과 `JumpToNextStoryStop`과 `JumpToSectionClimaxReady`는 이후 모든 정류장에서 D7 대기에 막혀 헛돌다 `false`를 반환한다(현재 `story_ch0.json`에는 `OnStationArrival` 컷신이 없어 드러나지 않았을 뿐, 명세 3.4절의 `foreshadow·cutscene` 규칙을 쓰는 장이 추가되면 즉시 재현된다).
- **제안**: `DevJumps`에서 대기 중인 핵심 대화를 비울 때 `_cutsceneQueue`의 미완료 항목(또는 `PendingCoreEntryId`에 해당하는 컷신)도 함께 `CompleteCutscene` 처리한다.

### #3. [중간] `docs/GDD.md:378` 본문 서술이 바로 위 L364 및 실제 보정 결과와 모순됨
- **위치**: `docs/GDD.md:378` (대조: `docs/GDD.md:355-364`, `src/DesktopRail.Core/EconomyRules.cs:35-39`)
- **근거**: L364에는 "2026-11-27 루카 만남·합류 분리 뒤 보정기가 1~4구간 사연 수를 7·8·9·8 → 6·9·8·9로, 0구간 조율 톱니를 130 → 140으로 다시 골랐다"고 기록되어 있고 `EconomyRules.cs`와 `economy_sim.py` 출력도 이와 같다.
- **문제**: L378 끝에 첫 커밋(`0bd3d76`)에서 쓴 `"경제 공식·상수와 보정 결과(사연 수·조율 톱니)는 바뀌지 않았다."`가 그대로 남아 L364와 정면으로 충돌한다.
- **제안**: L378 해당 문장을 `"경제 공식·상수는 바뀌지 않았다(루카 만남·합류 분리 뒤 보정 결과 변화는 위 참고)."` 등으로 수정한다.

### #4. [중간] 다장(M8) 확장 시 타 구간의 사연·이벤트를 일지에서 확인하면 현재 구간의 `sim.SectionStops`가 다른 장에 기록됨
- **위치**:
  - `src/DesktopRail.Core/Story/StoryEngine.Progress.cs:196-218` (`ConfirmStoryEntry`)
  - `src/DesktopRail.Core/Story/StoryEngine.cs:365-372` (`RecordEventConfirmed`)
- **근거**: `ConfirmStoryEntry`는 `_chapterProgress.Values`를 순회하며, `RecordEventConfirmed`는 `_eventsById`에서 장을 찾은 뒤 `pair.Chapter.Section == sim.Section`을 확인하지 않고 현재 구간의 `sim.SectionStops`를 그대로 `StoryConfirmedAtStop` / `EventConfirmedAtStop`에 기록한다.
- **문제**: GDD 4.4.7은 예전 구간 복귀를 지원한다. 개발 점프나 다장 전환 뒤 다른 구간의 미확인 사연·이벤트를 일지에서 읽으면, 현재 구간의 큰 `SectionStops`(예: 50)가 다른 장의 확인 정차로 들어가, 나중에 그 장으로 돌아갔을 때(정차 수가 더 낮을 때) 다음 사연이나 `afterStoryConfirmed`/`afterEventConfirmed` 이벤트가 의도치 않게 크게 밀린다.
- **제안**: `pair.Chapter.Section == sim.Section`일 때만 `sim.SectionStops`를 쓰고, 타 구간 항목이라면 `0`(즉시 진행 가능)으로 기록해 구간 간 정차 번호 오염을 막는다.

### #5. [낮음] 스냅샷 복원의 경계 케이스 3건(`PendingCoreEntryId` 큐 복구, `sim == null` 교착 방지, 대본 축소 시 확인 정차 기록)
- **위치**: `src/DesktopRail.Core/Story/StoryEngine.Snapshot.cs:104`, `:125-134`, `:184-202`
- **근거**:
  1. `RestoreSnapshot`은 `PendingStoryDialogueIds`만 `_bubbleQueue`로 복원한다. 정상 `CaptureSnapshot`에서는 둘이 일치하지만, 수동·손상 스냅샷에서 `PendingCoreEntryId`가 미읽음 일반 대화인데 `PendingStoryDialogueIds`에 빠져 있으면 화면에 `💬 새 대화` 배지는 뜨지 않으면서 D7 대기가 걸려 사용자가 일지 탭을 직접 열기 전까지 핵심 대화가 막힌다.
  2. `:192`의 `if (sim is not null)` 때문에 `RestoreSnapshot(snapshot)` 단독 호출(`sim = null` 기본값)에서는 일지가 이미 읽음이거나 없는 미확인 `ActiveStory`에 대한 교착 방지(`ConfirmStoryEntry`)가 실행되지 않는다.
  3. `:125-134`에서 대본 축소로 사연이 완료 처리될 때 `StoryConfirmedAtStop`을 기록하지 않아 `0` 폴백이 타며, 그 사연에 묶인 `stopsAfterConfirm: 4` 같은 간격이 0 기준으로 당겨진다.
- **문제**: 실게임 표준 경로(`GameSession.FromSnapshot`)에서는 대부분 문제없으나, 방어 로직의 완결성이 떨어진다.
- **제안**: (1) `RestoreSnapshot`에서 `prog.PendingCoreEntryId`가 미읽음 일반 대화라면 `EnqueueBubbleFromJournal(prog.PendingCoreEntryId)`로 큐 복구를 보장하고, (2) 대본 축소 완료 시 `sim is not null`이면 `prog.StoryConfirmedAtStop.TryAdd(active.StoryId, Math.Max(0, sim.SectionStops))`를 기록한다.

### #6. [낮음] `docs/PHASE3E_TECH.md` 3.3~3.7절 및 일부 코드 주석에 루카 분리(30정차)·홀드 제거 이전 표현이 남아 있음
- **위치**:
  - `docs/PHASE3E_TECH.md:89-95`, `:106-107`, `:125`, `:140`
  - `tools/economy_sim.py:565`
  - `game/Main.Input.cs:76`
- **근거**:
  - `PHASE3E_TECH.md` 1절·3.4절에는 D7을 추가했으나 3.3·3.4·3.6·3.7절의 0구간 일정은 루카 만남·합류 분리 전 수치(루카 2정차 합류, 전조 1 = 9, 클라라 = 14, 0구간 29정차) 그대로다.
  - `tools/economy_sim.py:565` 주석: `# 0구간 2정차 첫 승무원` (현재는 2정차 만남 → 확인 다음 정류장 합류).
  - `game/Main.Input.cs:76` 주석: `(확인 완료 → 정차 조건 충족 시 자동 출발)` (제거된 이벤트 정차 연장 시절 주석).
- **문제**: 문서를 참고해 후속 단위(②~④)를 작업하는 에이전트가 29정차·홀드 동작을 오해할 수 있다.
- **제안**: 위 문서 절과 주석 두 줄을 현재 구현(30정차, 루카 만남·합류 분리, 정차 연장 없음)에 맞게 갱신한다.

### #7. [낮음] 경계·예외 경로 단위 테스트 4건 누락
- **위치**: `tests/DesktopRail.Core.Tests/StoryConfirmProgressTests.cs`, `tests/DesktopRail.Core.Tests/DialoguePresentationTests.cs`
- **근거**: 현재 테스트 238개는 핵심 흐름을 잘 덮고 있으나 아래 4개 경로의 직접 검증이 없다.
  1. 일상 대화 등급(`presentation: "ambient"`) 사연 단계의 도착 즉시 확인·보상·완료 및 D7 비차단(`StoryEngine.Progress.cs:50-56`, `:181-185`).
  2. 컷신 채널(`NarrativeKind.Cutscene`) 정류장 이벤트의 D7 대기 및 `CompleteCutscene` 후 해제.
  3. `afterEventConfirmed`에서 `stopsAfterConfirm >= 2`인 경우의 간격 유지(및 #1 수정 후 `CompleteCutscene` 경유 검증).
  4. `StoryConfirmedAtStop`이 비어 있는 완료 사연 스냅샷 복원 후 `TryGetStoryConfirmedStop` 폴백(`0`)으로 다음 사연·전조가 막히지 않는지 검증.
- **문제**: 향후 장 확장이나 리팩터링 시 회귀를 놓칠 수 있다.
- **제안**: `StoryConfirmProgressTests`에 위 4개 테스트를 추가한다.

---

## 3. 확인 못 한 항목 (불확실)

- **`KeyProbe --selftest` 통과 여부**: 이번 검토 환경(비대화형 백그라운드 PowerShell)에서 `tools/run_checks.ps1` 실행 시 `selftest group1..4 = 0,0,0,0`으로 FAIL이 발생했다. 이번 브랜치(`main..HEAD`)는 `DesktopRail.Windows`와 `tools/KeyProbe`를 변경하지 않았으므로 비대화형 세션의 전역 키 후킹 제약으로 추정되나, 대화형 데스크탑 환경에서의 통과는 직접 확인하지 못해 **불확실**로 둔다.
- **실제 Godot 실행 화면·체감(④ 플레이 테스트)**: `game/` 빌드 경고 0과 호출부 정적 검토만 마쳤고, 실제 실행에서의 `💬 새 대화` 알림, 최소화 탭 좌클릭(뷰만 전환), `[머무르기]` 툴팁, `CrewView` 문구 표시는 직접 실행하지 않아 **불확실**로 둔다.

---

## 4. 구현이 택한 판단별 동의 / 반대

1. **사연 단계 확인을 `ConfirmStoryEntry` 단일 경로로 모으고 `GameSession` 파사드(`AcknowledgeBubble`·`MarkJournalRead`·`MarkAllJournalRead`)로 `sim`을 넘김**: **동의** — 네 가지 확인 경로가 보상·완료·확인 정차 기록을 빠짐없이 공유한다.
2. **도감 단계 조건(`HasReachedStoryStep`)을 확인한 단계까지만 인정하고 `EmotionUnlockFailure.StoryDialoguePending`을 제거해 `StoriesIncomplete`로 통합**: **동의** — 읽기 전 도감 스포일러를 막고 조율 가드가 단순·일관해졌다.
3. **`StoryEngine`을 `.cs` / `.Progress.cs` / `.Snapshot.cs` 3개 partial 파일로 분리(`b89cd80`)**: **동의** — 800줄 규칙을 충족하며 사연 진행·복원 로직의 추적성이 크게 개선되었다.
4. **루카 만남(`ch0_luka_meet`)과 합류(`ch0_first_crew`)를 `afterEventConfirmed` + `EventConfirmedAtStop`으로 분리(`f9a1f41`)**: **동의** — 대화를 읽기 전에 승무원이 합류하던 체감 문제를 구조적으로 해결했다(#1 컷신 확인 정차 기록만 보완하면 완벽).
5. **D7(`PendingCoreEntryId`) 판정을 일지 `IsRead` 상태 하나로 통일하고 읽음·부재 시 자동 비움으로 교착 방지(`0881ad3`)**: **동의** — 확인 경로가 여럿이어도 상태 어긋남이나 영구 교착 없이 단순하게 풀린다(#2 `DevJumps` 컷신 처리만 보완 필요).
6. **최소화 뷰 좌클릭 시 일반 뷰 전환만 하고 대기 대화를 자동으로 열지 않음(`0032233`)**: **동의** — 오너 실기 피드백에 정확히 맞고 기본 바의 `💬 새 대화` 흐름과 일관된다.
7. **경제 시뮬레이터에서 `StoryProgress`를 정차 수와 분리하고 `core_confirm_at`으로 D7 직렬화를 모델링**: **동의** — 확인 지연을 "정차 수 증가 + 그사이 정상 운행"으로 정확히 옮겼고, GDD 4.4.11 표 수치도 실제 출력과 100% 일치한다.
8. **확인 정차 기록이 없는 완료 사연·읽음 이벤트의 폴백을 `stop = 0`으로 처리**: **동의** — 구 스냅샷·대본 축소 시 영구 막힘을 막는 안전한 선택이다(#5 대본 축소 시 `sim.SectionStops` 기록을 더하면 더 정확).
