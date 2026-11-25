# Phase 3C 구현 교차 검토 보고서 (읽기 전용)

- **검토 대상**: 브랜치 `tunde02/phase-3c`, `main..HEAD` 커밋 4건 (`11eea0b`, `525a250`, `15d9cab`, `2c35c8f`)
- **기준 문서**: `AGENTS.md`, `docs/PHASE3_TECH.md` 4.2절, `docs/GDD.md` 5.3절, `game/data/story_ch0.json` (`ch0_joy_climax`)
- **실행 검증**:
  - `dotnet test DesktopRail.slnx` → **230개 전량 통과** (실패 0, 건너뜀 0)
  - `dotnet build game/DesktopRail.Game.csproj` → **경고 0, 오류 0**
  - `11eea0b` / `2c35c8f` 분할 커밋 2건 → Python 전수 줄·연속 부분문자열 대조 결과 **동작 변경 없음 확정**

---

## 요약

| 구분 | 건수 | 핵심 항목 |
|---|---|---|
| **높음 (High)** | 2 | H1. 다장(`story_ch1`+) 로드 시 `AwaitingScene` 누락·토스트 감정명 오표시<br>H2. 컷신 재생 중 HUD `[▶ 새 장면]` 배지 클릭 시 대사 1줄 리셋 + `CelebrationStage` 2막 고착 |
| **중간 (Medium)** | 5 | M1. 28정차 도착 직후 마르타 마지막 대화 미확인 상태로 조율 가능(시간선 역전)<br>M2. 조율 장치 아이콘 슬롯이 전 구간 누적 재료 수 사용<br>M3. 좁은 세로 뷰포트에서 안내 문구와 버튼 겹침<br>M4. `CelebrationStage`가 모든 장 클라이맥스에 생일 파티 일괄 적용<br>M5. 차고 정차(`IsInGarage`) 중 `TryUnlockCurrentEmotion()` 가드 부재 |
| **낮음 (Low)** | 6 | L1. 톱니 `1e-9` 부동소수점 경계 표기 불일치 (`Ready`인데 `119/120`)<br>L2. `--dev-shot-out=shot.png` 디렉터리 미지정 시 예외 크래시<br>L3. 조율 완료 토스트가 확장 패널 헤더 폭에서 잘림<br>L4. 6구간(마지막 구간) 완료 카드 개통 문구<br>L5. `CelebrationStage` 불투명 양옆 무대의 클릭 투과 (불확실·오너 확인 권장)<br>L6. 6→7줄 촛불 유지 디테일 및 조율 카드 위 휠 줌 통과 |

- **오너 의도(직설 대사 없는 간접적 생일 파티) 대조**: `story_ch0.json`을 수정하지 않았고, `CelebrationStage.cs`에도 "생일 축하해" 같은 직설 문구·배너 없이 조율 장치(1막) → 문 열림·종이 장식·황동 촛대 2개·초 켠 케이크(2막) → 호박빛 알갱이(마지막 줄)로 구성해 GDD 5.3 의도에 잘 부합한다. 다만 위 H2·M4를 고쳐야 재진입 안정성과 다장 확장성이 지켜진다.

---

## 1. 발견 사항 상세

### [높음]

#### H1. 다장(`story_ch1` 이상) 로드 시 해금 직후 `AwaitingScene` 누락 및 토스트 감정명 오표시
- **위치**: `src/DesktopRail.Core/Story/EmotionTunerPanel.cs:42-73`, `game/Main.Tuner.cs:45-52`
- **원인**: `EmotionTunerPanel.Evaluate`가 42~53행에서 `story.GetEmotionTunerStatus(sim)`의 미해금 상태(`IsUnlocked: false`)를 직전 해금 감정의 미완료 클라이맥스(`PendingCutsceneIds`)보다 먼저 반환한다. 현재는 `story_ch1`이 없어 `GetEmotionTunerStatus`가 `null`을 반환하므로 우연히 56행 아래로 내려가 `AwaitingScene`이 나온다.
- **재현 상황**:
  1. `story_ch0`(0구간 「기쁨」)와 `story_ch1`(1구간 「호기심」)을 함께 로드한 세션에서 0구간 「기쁨」을 해금한다.
  2. `TryUnlockCurrentEmotion()` 내부에서 `sim.AdvanceSection()`이 실행되어 `sim.Section`이 `1`로 올라간다.
  3. 직후 `EmotionTunerPanel.Evaluate(Story, Sim)`를 호출하면 1구간 `status`가 `IsUnlocked: false`로 반환되어 `AwaitingScene`을 건너뛰고 바로 `Gathering`("「호기심」")을 돌려준다.
  4. 공방 카드에 `[장면 보기 ▶]` 버튼이 사라지고, `Main.Tuner.cs:49-51` 토스트에는 방금 해금한 「기쁨」 대신 `"「호기심」 조율 완료 · 1구간 선로 개통 — [장면 보기]로 확인하세요"`가 표시된다. `AwaitingScene` 상태에서 저장·복원해도 동일하게 누락된다.
- **수정 제안**:
  - `EmotionTunerPanel.Evaluate`에서 먼저 "이미 해금된 장 중 `PendingCutsceneIds`에 `ClimaxEventId`가 남아 있는 가장 최근 장"을 검사해 존재하면 `EmotionTunerPhase.AwaitingScene`을 최우선으로 반환한다.
  - `Main.Tuner.cs:45-51`에서도 해금 직전 `EmotionName`을 저장해 두거나 해금 결과에서 감정 이름을 가져와 토스트를 만든다.

#### H2. 클라이맥스 컷신 재생 중 HUD `[▶ 새 장면]` 배지 클릭 시 대사 1줄 리셋 + `CelebrationStage` 2막 고착
- **위치**: `game/CelebrationStage.cs:40-48`, `game/CutsceneOverlay.cs:37-43`, `game/Main.Input.cs:199-206`, `game/Main.Layout.cs:299-300, 424`
- **원인**:
  1. `_cutscene.IsActive` 상태에서도 `UpdateBadgeLayout`이 `_sceneBadgeRect`를 배치하고 `Main.Layout.cs:424`가 `overBadge` 클릭을 허용한다.
  2. `CelebrationStage.Update`는 `_activeEntryId != current.EntryId`일 때만 `_time = 0; _revealAt = -1;`로 초기화한다.
- **재현 상황**:
  1. 공방 `[장면 보기 ▶]`(또는 `[▶ 새 장면]`)로 `ch0_joy_climax`를 열고 4번째 줄(2막, 문 열림·케이크 공개) 이후까지 진행한다.
  2. 컷신 카드 아래 HUD 우측에 여전히 깜빡이는 `[▶ 새 장면]` 배지를 클릭한다.
  3. `OpenCutscene(notif, isReplay: false)` → `_cutscene.Start`가 `_lineIndex = 0`으로 되돌리지만, `_current`가 `null`인 프레임을 거치지 않아 `CelebrationStage._activeEntryId`가 유지되면서 `_time`과 `_revealAt`이 리셋되지 않는다.
  4. 결과적으로 대사는 1/8줄(1막, 조율 장치 단계)인데 오른쪽 무대는 이미 문이 활짝 열리고 케이크가 다 나온 2막 상태로 어긋난다.
- **수정 제안**:
  - `CelebrationStage`에 `public void Reset()`(`_activeEntryId = null; _time = 0; _revealAt = -1;`)을 추가하고 `CutsceneOverlay.Start`에서 매번 호출한다.
  - `Main.Input.cs:201`에서 이미 같은 컷신(`_cutscene.IsActive && _cutscene.Current?.SourceId == notif.SourceId`)이 열려 있으면 재시작을 무시한다. 가능하면 `UpdateBadgeLayout`에서 현재 재생 중인 알림 컷신 1건만 남았을 때 `_sceneBadgeRect`를 숨긴다.

---

### [중간]

#### M1. 28정차 도착 직후 마르타 마지막 대화를 확인하기 전에 조율 가능(`Ready`) — 시간선 역전
- **위치**: `src/DesktopRail.Core/Story/EmotionTunerPanel.cs:37-53`, `src/DesktopRail.Core/Story/StoryEngine.cs:511-600`, `src/DesktopRail.Core/GameSession.cs:314-319`
- **원인**: 28정차 도착 시 `AdvancePassengerStory`가 마르타 마지막 단계(`ch0_story_4#step4`)의 보상(`mat_joy_candle`)과 사연 완료(`CompletedStoryIds`)를 즉시 반영하고, 정차 연장(`IsEventHoldActive`)과 말풍선 대기열에 대화를 넣는다. `GetEmotionTunerStatus`와 `TryUnlockEmotion`은 해당 대화가 확인되었는지 확인하지 않는다.
- **재현 상황**: 잠금(60분 이내) 중 또는 주행 중 28정차에 도착한 직후(또는 `[DEV] 0구간 사연 4 완료 직전 점프` 직후), 사용자가 `[💬 대화 대기]`를 열어 마르타의 배웅 대사("이 밀랍 초 조각을 드릴게요")를 읽기 전에 공방에서 `[감정 조율 실행]`을 누른다. `AdvanceSection()` → `OnSectionAdvanced` → `ClearStationHoldEntries()`가 정차 홀드를 풀어 1구간으로 출발해 버리고, 0구간 마르타의 배웅 대사는 `_bubbleQueue`에 남아 1구간 주행 중에 뒤늦게 뜬다(이미 밀랍 초로 생일 파티 조율까지 끝낸 뒤).
- **수정 제안**: 현재 구간 `emo.RequiredStoryIds`에 속한 대화가 `PendingStoryDialogue`에 남아 있으면 `GetEmotionTunerStatus` / `TryUnlockEmotion`에서 조율을 보류("마지막 사연 대화를 먼저 확인하세요")하는 방안을 검토한다. (기존 28정차 즉시 조율 정책과의 관계는 오너 확인 권장.)

#### M2. 조율 장치 아이콘 슬롯이 전 구간 누적 재료 수(`Story.CollectedMaterials.Count`)를 표시
- **위치**: `game/Main.Tuner.cs:30`, `game/EmotionTunerView.cs:53, 89-90`
- **원인**: `Main.Tuner.cs:30`이 현재 구간 수집 수(`state.Status?.CollectedMaterials`) 대신 전 구간 전체 재료 집합의 크기(`Story.CollectedMaterials.Count`)를 전달하고, `EmotionTunerView.cs:90`이 이를 슬롯 점등 수에 사용한다.
- **재현 상황**: 1구간(`story_ch1`) 이후에 진입하면 `Story.CollectedMaterials`에 0구간 재료 4종이 이미 들어 있으므로, 1구간 진행 막대는 `감정 재료 0/4`인데 장치 아이콘의 4개 슬롯은 처음부터 전부 호박빛으로 켜져 있다.
- **수정 제안**: `EmotionTunerView.Draw`에서 `int collectedMaterials` 파라미터를 제거하고 `state.Status?.CollectedMaterials ?? 0`을 사용한다.

#### M3. 좁은 세로 뷰포트에서 `EmotionTunerView`의 안내 문구와 버튼 겹침
- **위치**: `game/EmotionTunerView.cs:64-71, 153-161`
- **원인**: `cardH`는 `viewport.Size.Y - 12f * scale`로 줄어들지만, 내부 행(`headerH + rows * rowH`)과 `note` 텍스트는 위에서 아래로 고정 간격으로 그리고 `_buttonRect`는 카드 바닥 기준(`_cardRect.End.Y - pad - btnH`)으로 고정 배치한다.
- **재현 상황**:
  - 확장 높이 40% 최소 바닥(`340dp`) + 지속 오류 배너(20dp)가 뜬 상태(`ViewportRect.H ≈ 140dp` → `cardH = 128dp`), 또는
  - `showStops == true`(4줄, 필요 높이 `165dp`)인 구간에서 `ViewportRect.H < 177dp`일 때,
  - `note` 텍스트(`y + 12`)가 `_buttonRect` 안으로 들어가 버튼 라벨(`감정 조율 실행`)과 겹쳐 그려진다.
- **수정 제안**: `cardH`가 자연 높이보다 작아진 경우 `rowH`를 압축하거나 `y + 12f * scale > _buttonRect.Position.Y - 4f * scale`이면 `note`를 생략해 버튼과 겹치지 않게 한다.

#### M4. `CelebrationStage`가 모든 장의 클라이맥스에 「기쁨」 생일 파티 무대를 일괄 바인딩
- **위치**: `src/DesktopRail.Core/Story/EmotionTunerPanel.cs:90-101`, `game/Main.Init.cs:111`, `game/CelebrationStage.cs:9-31`
- **원인**: `EmotionTunerPanel.ClimaxEventIds`가 로드된 모든 장의 `ClimaxEventId`를 반환해 생일 케이크·종이 장식·촛대를 그리는 `CelebrationStage`에 등록한다.
- **재현 상황**: Phase 4에서 1구간 「호기심」·3구간 「슬픔」·4구간 「분노」 등의 장이 추가되면, 감정 테마와 무관하게 모든 해금 컷신에 생일 케이크와 파티 장식이 표시된다.
- **수정 제안**: `ClimaxEventIds`를 `emotion.Id == "joy"`로 한정(예: `JoyCelebrationEventIds`)하거나, `CelebrationStage`가 감정 ID별 연출 테마를 매핑하도록 분리한다.

#### M5. 차고 정차(`IsInGarage`) 중 `TryUnlockCurrentEmotion()` 가드 부재 *(일부 불확실)*
- **위치**: `src/DesktopRail.Core/GameSession.cs:256-262`, `game/Main.Tuner.cs:45`
- **원인**: `GameSession.Advance`는 `if (IsInGarage) return;`으로 차고 정차 중 진행을 막지만, `TryUnlockCurrentEmotion()`과 `Main.Tuner.cs`에는 `IsInGarage` 확인이 없다.
- **재현 상황**: `PowerSuspend` 수신 직후 절전 진입 전이나 `WM_QUERYENDSESSION`/`SessionEnding` 대기 중(`IsInGarage == true`, OS 종료 취소 전)에 조율이 호출되면, 차고 정차 중에도 톱니가 차감되고 `AdvanceSection()`이 `MotionState`를 `Running`으로 전환하며 클라이맥스를 발동한다. *(불확실: Phase 3D 종료 핸드셰이크 중 실제 UI 입력이 도달할 빈도는 낮으나, Core 계약 일관성 차원에서 방어하는 편이 안전하다.)*
- **수정 제안**: `Main.Tuner.cs`에서 `_session.IsInGarage`일 때 조율을 막거나, `GameSession.TryUnlockCurrentEmotion()`에도 `IsInGarage` 방어 정책을 명시한다.

---

### [낮음]

#### L1. 톱니 부동소수점 경계(`120.0 - 1e-10`)에서 `Ready`인데 `119/120` 표시
- **위치**: `game/EmotionTunerView.cs:126-127`, 참고 `src/DesktopRail.Core/TrainSimulation.cs:762`
- **재현 상황**: `TrainSimulation.CanSpendGears(120.0)`은 `Gears + 1e-9 >= amount`로 판정하므로 `Gears = 119.9999999995`일 때 `Phase == Ready`("조건 충족 — 조율할 수 있습니다", 버튼 활성)가 되지만, `EmotionTunerView.cs:127`은 `Math.Floor(Math.Min(st.CurrentGears, st.RequiredGears))`로 내림해 `119/120`(미충족 색상)으로 그린다.
- **수정 제안**: `(int)Math.Floor(Math.Min(st.CurrentGears + 1e-9, st.RequiredGears))`로 허용 오차를 맞춘다.

#### L2. `--dev-shot-out=shot.png`처럼 디렉터리 없는 파일명 전달 시 예외 크래시
- **위치**: `game/Main.DevShot.cs:70-71`
- **재현 상황**: `--dev-story --dev-shot=tuner --dev-shot-out=shot.png` 실행 시 `Path.GetDirectoryName("shot.png")`가 `""`를 반환하고 `Directory.CreateDirectory("")`가 `ArgumentException`을 던져 종료한다.
- **수정 제안**: `string? dir = Path.GetDirectoryName(path); if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);`로 방어한다.

#### L3. 조율 완료 토스트가 확장 패널 헤더 폭에서 잘림
- **위치**: `game/Main.Tuner.cs:51`, `game/Main.Draw.cs:281-288`
- **재현 상황**: `"「기쁨」 조율 완료 · 1구간 선로 개통 — [장면 보기]로 확인하세요"`(약 380~430px)가 확장 패널 헤더 중앙 요약 영역(`infoMaxW` 일반 ~275px, `--dev-story` ~200px)에 그려지며 뒤쪽 안내가 클리핑된다. `_expandedHeaderToastDrawn = true`가 되어 하단 폴백 배너도 뜨지 않는다.
- **수정 제안**: 토스트를 짧게 줄이거나(`"「기쁨」 해금 · 1구간 개통!"`), 문자열 폭이 `infoMaxW`보다 크면 헤더 대신 본문 상단 폴백 배너(최대 460dp)로 표시한다.

#### L4. 6구간(마지막 구간) 해금 완료 카드의 구간 개통 문구
- **위치**: `game/EmotionTunerView.cs:137-143`
- **재현 상황**: 마지막 6구간(「사랑」)은 `AdvanceSection()`을 호출하지 않는데도 `Completed`/`AwaitingScene` 카드가 무조건 `"{MaxUnlockedSection}구간 선로 개통"`과 `"시설 레벨·칸 증설 상한이 늘어났습니다"`를 표시한다.
- **수정 제안**: 해금 감정이 마지막 구간(6구간)일 때는 구간 개통 대신 최종 감정 완료 문구로 분기한다.

#### L5. `CelebrationStage` 양옆 불투명 무대(`alpha = 0.96`)의 클릭 투과 *(불확실 · 오너 확인 권장)*
- **위치**: `game/Main.Layout.cs:422-425`, `game/CelebrationStage.cs:66-70, 84`
- **재현 상황**: 클라이맥스 컷신 중 카드 양옆에 `250dp × 270dp` 크기의 불투명(`0.96`) 황동 테두리 무대가 그려지지만, `Main.Layout.cs:424`는 `_cutscene.PanelRect`만 클릭을 받아 무대 위를 클릭하면 뒤 앱이 클릭된다. "카드 밖은 뒤 앱 클릭 투과" 원칙과는 일치하지만, 불투명 프레임이 클릭 투과되는 점이 의도인지 오너 확인을 권장한다.

#### L6. 대본 6→7줄 촛불 유지 및 조율 카드 위 마우스 휠 통과
- **위치**: `game/CelebrationStage.cs:158-163`, `game/Main.Tuner.cs:36`
- **내용**:
  - `ch0_joy_climax` 6줄("초 녹기 전에 불어") → 7줄(마지막 줄)에서도 케이크 초 불꽃이 계속 켜져 있다(선택적 연출 디테일).
  - 조율 카드 위에서 마우스 휠을 돌리면 `HandleTunerInput`이 좌클릭만 소비하므로 뒤쪽 `InteriorView` 단면이 줌인/줌아웃된다.

---

## 2. 상태 전이·시나리오 점검 결과

| 시나리오 | 결과 | 비고 |
|---|---|---|
| `Gathering → Ready → AwaitingScene → Completed` (0구간 단독) | 통과 | 단, 다장 로드 시 H1 발생 |
| 저장 복원 (`FromSnapshot` / `LoadAndSettle`) | 통과 (0구간) | `PendingCutsceneIds`로 `AwaitingScene` 유지. 다장 로드 시 H1 영향 |
| `[나중에]` 닫은 뒤 재진입 (공방 `[장면 보기 ▶]` / HUD `[▶ 새 장면]`) | 통과 | `CloseWithoutComplete` → 다음 프레임 `Update(null)`로 `CelebrationStage` 정상 리셋. 단, 열려 있는 중 HUD `[▶ 새 장면]` 클릭 시 H2 발생 |
| 일지 다시 보기 (`JournalView`) | 통과 | `SourceId = "ch0_joy_climax"` 유지로 `CelebrationStage` 정상 재생, `wasReplay = true`라 `CompleteCutscene` 중복 호출 없음. 단, 미시청 상태에서 일지 목록 클릭 시 우측 본문에 대사가 먼저 노출됨(기존 3B 동작) |
| 잠금(60분 이내) 중 28정차 도달 / 오프라인 톱니 수령 후 해금 | 주의 | 오프라인 수령 후 `Ready` 전이는 정상. 단, 28정차 대화 미확인 조율 시 M1, `IsInGarage` 중 호출 시 M5 |

---

## 3. 분할 커밋 무변경 검증 (`11eea0b`, `2c35c8f`)

- **`11eea0b` (`Main.cs` → 6개 partial 파일)**
  - 분할 전 `11eea0b^:game/Main.cs`와 분할 후 6개 파일의 비어 있지 않은 줄 멀티셋 대조: 추가된 줄은 파일 헤더(`using`, `namespace`, XML 요약, `public partial class Main { }`)뿐이며 삭제·변경 줄 **0건**.
  - 분할된 5개 파일(`Main.Init.cs`, `Main.Layout.cs`, `Main.Input.cs`, `Main.Draw.cs`, `Main.Menus.cs`)의 클래스 본문이 모두 원본 `Main.cs`의 **정확한 연속 부분문자열(`EXACT SUBSTRING: True`)**. 필드 이동 없음.
- **`2c35c8f` (`InteriorView.cs` → `InteriorView.Tooltip.cs`)**
  - 비어 있지 않은 줄 대조: `public sealed class InteriorView` → `public sealed partial class InteriorView`와 헤더만 변경, 삭제·변경 줄 **0건**.
  - `InteriorView.Tooltip.cs` 본문이 원본 `InteriorView.cs`의 **정확한 연속 부분문자열(`EXACT SUBSTRING: True`)**. 필드 이동 없음.
- **결론**: 두 분할 커밋 모두 동작 변경 없음 확인 완료.

---

## 4. 정류장 이름 수정 검증 (`15d9cab`)

- 변경: `src/DesktopRail.Core/EconomyRules.cs:191`에서 1구간 이상 기본 정류장 이름을 `"{k + 1}구간 {idx + 1}번 정류장"` → `"{k}구간 {idx + 1}번 정류장"`으로 수정.
- 전수 검색(`src/`, `game/`, `tests/`, `game/data/`) 결과:
  - **테스트**: 1구간 이상 정류장 문자열을 하드코딩해 검증하는 테스트 없음 (`dotnet test` 230개 통과).
  - **저장 데이터**: `TrainStateSnapshot.LastArrival.StationName`은 표시용 문자열로만 저장·복원되며 키·비교에 사용되지 않음.
  - **대본·도감·용어집**: `story_ch0.json`, `codex_ch0.json`, `ui_glossary.json` 모두 0구간 고유 역명("벙커 외곽 간이역", "노을빛 아치 정류장", "황동 종탑 중앙역")만 참조.
  - **UI 일관성**: `ResourceView`, `EmotionTunerView`, `Main.Tuner`, `CodexView`, `CrewView`가 모두 0-based(`0구간`, `1구간`)를 사용하므로 기존 `"2구간 1번 정류장"` 불일치가 해소됨.
- **결론**: 다른 곳을 깨지 않음. (단, 아래 5절 #8 회귀 테스트 추가 권장.)

---

## 5. 테스트가 빠진 경계 조건

현재 `tests/DesktopRail.Core.Tests/EmotionTunerPanelTests.cs`(6개)에 아래 케이스가 빠져 있다:

1. **다장(`ch0` + `ch1`) 로드 후 0구간 해금 시 `AwaitingScene` 유지 및 `FindPendingClimax` 반환** (H1 회귀 테스트).
2. **`GameSession.LoadAndSettle` 복원 시 `AwaitingScene` 생존 및 오프라인 정산(`ApplyOffline` + `ClaimOfflineRewards`)으로 톱니가 120 이상이 될 때 `Gathering → Ready` 전이**.
3. **6구간(마지막 구간, `CanAdvanceSection == false`) 해금 시 `EmotionTunerPanel.Evaluate`의 `AwaitingScene → Completed` 전이**.
4. **`minSectionStops > 0`인 장에서 사연·재료·톱니 충족 + 정차 수 미달일 때 `Gathering` 유지 및 충족 후 `Ready` 전이**.
5. **잠금(`IsAway = true`) 중 28정차 도달 후 복귀 시 상태 및 사연 4 대화 미확인 시 조율 동작 계약(M1), 차고 정차(`IsInGarage = true`) 중 해금 시도 경계(M5)**.
6. **`EmotionTunerPanel.FindPendingClimax` 경계**: `PendingCutsceneIds`에 다른 컷신(예: 튜토리얼)만 있을 때 `null` 반환, 강제 컷신과 클라이맥스가 함께 대기 중일 때 정확한 `ClimaxEventId`만 조회.
7. **`EmotionTunerPanel.CelebrationRevealLineIndex` 경계 입력**: 빈 리스트(`0`), 1줄, `narrator` 0개 / 3개 이상, 대소문자 혼용(`"Narrator"`).
8. **`EconomyRules.StationName` 1구간 이상 회귀 테스트**: `StationName(1, 0) == "1구간 1번 정류장"`, `StationName(6, 5) == "6구간 6번 정류장"` (`15d9cab`).
9. **톱니 부동소수점 경계(`Gears = 120.0 - 1e-10`)에서의 `Evaluate == Ready` 및 `TryUnlockCurrentEmotion().Succeeded == true` 일관성**.
