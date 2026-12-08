# 교차 검토 보고서: 우클릭 메뉴 재정리 · 확대 뷰 좌측 배치 · 태엽 소녀 일상 대화

- 검토자: Claude Opus 5.5 (읽기 전용 교차 검토, `docs/procedures/ai-handoff.md` B절)
- 검토일: 2026-12-08
- 범위: `main`, `42efadd..f2955c1` (`8beabe1`, `f2955c1`)
- 근거: `.checks/review-packet-girl-chat-ux.md`의 diff + HEAD(`f2955c1`) 작업 트리 코드. 줄 번호는 HEAD 기준이다.
- 실행 검증: 하지 않음(테스트·빌드·Godot 실행 없음). 수치 계산은 코드 상수로 손 계산했다.

요약: 높음 0 · 중간 5 · 낮음 9

---

## 1. 지적 목록

| 번호 | 심각도 | 위치(경로:줄) | 근거 | 문제 | 제안 |
|---|---|---|---|---|---|
| 1 | 중간 | `game/DialogueBubble.cs:66-80`, `game/Main.Narrative.cs:14-54` | 일상 대화는 `_casualEntry`에 고정 저장되고, `Update()`는 `canDisplay=false`(컷신·최소화·중간 뷰)일 때 숨기기만 하며 다시 표시 가능해지면 같은 항목을 복원한다. 소녀 상태(`Story.GirlMoodState`)는 고르는 순간(`Main.Narrative.cs:28`)에만 읽는다. 자동 종료·시간 제한이 없다. | 무표정(`neutral`) 일상 대화를 연 채로 「기쁨」 해금 사건(`story_ch0.json`의 `girlStateAfter: "joy_unlocked"`)과 그 컷신이 지나가면, 컷신이 끝난 뒤 해금 전 무표정 대사가 그대로 다시 뜬다. `f2955c1`이 고치려 한 오너 2차 피드백("감정을 얻은 상태에서 이전의 무표정한 대화가 나오는 게 자연스럽지 않아")과 같은 증상이 타이밍에 따라 재현될 수 있다. 같은 이유로 "운행 중" 대사가 연료 고갈 정차 뒤에 다시 뜨는 등 문맥이 어긋난 대사도 남는다. | 일상 대화를 열 때의 `GirlMoodState`를 함께 저장하고, 상태가 바뀌었거나 컷신이 시작되면 `_casualEntry`를 버린다(스토리 대화와 달리 일상 대화는 보존할 가치가 낮다). 가장 단순한 안: `canDisplay=false`가 되는 순간 일상 대화를 닫는다. |
| 2 | 중간 | `src/DesktopRail.Core/Story/GirlChatCatalog.cs:174`, `game/Main.Narrative.cs:40-42`, `game/data/girl_chat.json`(42종 모두 `girlStates` 명시) | 집계 결과 42종 전부 `girlStates`가 있다(19종 `emotionless/observing/stirring`, 각 단일 상태 2종씩, 17종 `joy_unlocked`). `Validate()`(`:64`)는 `girlStates` 값을 검사하지 않는다. 매칭 0건이면 `PickNext`가 `null`을 돌려주고 `OpenGirlCasualChat`은 소리·토스트 없이 그냥 돌아간다. | 1구간 이후 스토리에 새 상태(예: `curiosity_unlocked`)가 생기면 일상 대화 4개 진입로가 모두 "눌러도 아무 일 없는" 상태가 된다. 메뉴 비활성화 조건(`Entries.Count == 0`)도 이 경우를 잡지 못한다. `girlStates`에 오타(`joy_unlock`)가 있어도 로드는 통과하고 그 대사만 영원히 안 나온다. 데이터 테스트(`GirlChatCatalogTests.cs:33`)는 상태 4개를 하드코딩해 새 상태를 놓친다. | (a) 데이터 테스트에 교차 검증 추가: `story_ch*.json`의 `initialGirlState`·`girlStateAfter` 값 전부를 모아 각 상태마다 `GetMatchingEntries`가 비어 있지 않은지 확인한다. 새 상태를 넣는 순간 테스트가 실패해 빠뜨림을 막는다(가장 싸고 확실함). (b) `Validate`에 알려진 상태 목록을 넘겨 오타를 막는다. (c) 런타임 폴백: 매칭 0건이면 상태 무관 폴백 풀(예: `"girlStates": ["*"]` 또는 별도 `fallback: true`)에서 고르거나, 최소한 "지금은 조용히 창밖을 보고 있다" 같은 토스트로 반응한다. `excludeGirlStates`는 권하지 않는다(설계 결정 의견 참조). |
| 3 | 중간 | `game/Main.Layout.cs:377`, `game/Main.Layout.cs:264-271`, `game/Main.ControlUi.cs:588` | `ShouldShowDialogueBadge`는 `!_bubble.IsOpen`만 본다. 일상 대화는 `_open=false`이므로, 일상 대화가 열린 상태에서 스토리 대화가 도착하면 **말풍선과 대화 알림 배지가 동시에** 보인다. 이전에는 스토리 말풍선이 열려 있으면 배지가 숨겨져 두 요소가 함께 나온 적이 없다. | 새로 생긴 조합이라 기존 배치 보호가 일부 화면에서만 작동한다. 일반 뷰는 `maxRightX`를 말풍선 왼쪽으로 제한해(`Main.Layout.cs:279-283`) 보호되지만, 순수 외부 뷰(배지 우측 하단 고정)와 확장 패널(패널 안 플로팅 폴백 배지)에서는 말풍선과 배지가 겹칠 수 있다(불확실, 시각 확인 필요). 또 배지를 누르면 `Open()`이 `_casualEntry=null`로 일상 대화를 말없이 버린다(이건 의도로 보이며 수용 가능). | 일상 대화가 열려 있을 때 스토리 대화가 도착하면 일상 대화를 자동으로 닫거나, 말풍선 헤더에 "새 이야기 도착" 표시를 붙이는 쪽 중 하나로 정한다. 최소한 순수 외부 뷰·확장 패널에서 두 요소 동시 표시를 Godot 스모크 시나리오로 확인한다. |
| 4 | 중간 | `game/Main.Narrative.cs:14-20`, `game/ui/CompactHud.cs`·`game/ui/ExpandedShell.cs`·`game/ui/HudOverlays.cs`(대화 버튼) | 우클릭 메뉴 항목만 `_bubble.IsOpen || Entries.Count == 0`일 때 비활성화된다(`Main.Menus.cs:388`). 버튼 3종(일반 뷰 `대화`, 확장 헤더 `대화`, 확대 뷰 `💬 대화`)은 같은 조건에서도 활성 상태이고, 누르면 아무 반응 없이 무시된다. | 스토리 대화를 읽는 중이거나 카탈로그 로드 실패 시 버튼이 "고장 난 것처럼" 보인다. 진입로 4곳의 활성 규칙이 서로 다르다. | `CanOpenGirlChat` 같은 판정 하나를 두고 메뉴·버튼 3종이 함께 쓰게 한다(`Disabled` 또는 흐리게 + 툴팁 "이야기를 먼저 읽어 주세요"). 지적 2의 매칭 0건도 이 판정에 넣으면 된다. |
| 5 | 중간 | `game/Main.Layout.cs:193`, `game/ui/ExpandedShell.cs:175,215,229-259` | 확장 헤더 오른쪽부터 손 계산(scale 1): 여백 8 + 닫기 24 + 외부 68 + 머무르기 80 + 대화 52 + 간격 5×4 = 252dp → 대화 버튼 왼쪽 끝 `End.X-247`, DevSpacer는 `[End.X-322, End.X-252]`. DEV 버튼 `[End.X-312, End.X-248]`은 대화 버튼과 1dp 떨어져 있다. 각 요소는 `Mathf.Round(n*scale)`로 따로 반올림되는데 DEV 위치는 `Px(312)` 하나로 계산한다. 버튼 글자 폭이 최소 폭(`52/80/68`)을 넘으면 HBox가 늘어나 위치가 밀린다. | 125%/150% DPI의 반올림 누적이나 글꼴 폭 차이로 DEV 버튼이 대화 버튼 위로 1~3px 겹칠 수 있다(불확실). 헤더 버튼을 하나 더할 때마다 매직 넘버를 고쳐야 하는 구조다(`254→312` 변경이 그 예). DEV 전용이라 플레이어 영향은 없다. | DEV 버튼 위치를 `_expandedShell`의 DevSpacer 실제 전역 사각형(`GetGlobalRect()`)에서 받아 오거나, DEV 버튼 자체를 헤더 HBox 안 노드로 옮긴다. |
| 6 | 낮음 | `game/ui/ExpandedShell.cs:175,215,229-259` | 헤더 최소 폭(scale 1, 버튼 최소 폭 기준): 비DEV 18+270+52+80+68+24+45 = 557dp, DEV(+DevSpacer 70+간격 5) 632dp. `SummaryLabel`은 `size_flags_horizontal=3`, `clip_text=true`라 0까지 줄어든다. | 640~680dp 폭 + DEV 모드에서 여유가 8~48dp뿐이다. 탭 글자(예: "구역 상세")가 최소 폭 54dp를 넘으면 헤더가 패널 폭을 넘어설 수 있다(불확실). 비DEV에서도 요약 라벨이 대화 버튼만큼(57dp) 늘 좁아졌다. | 640dp 폭, DEV 켬/끔, 100/125/150%에서 캡처 확인. 좁을 때 대화 버튼을 아이콘 전용(`💬`, 26dp)으로 줄이는 규칙을 검토한다. |
| 7 | 낮음 | `game/ui/CompactHud.cs:206,302` | HUD 높이 114dp(`Main.cs:105`) − 패널 여백 11 − 윗줄(손잡이 22) − 간격 4 ≈ 본문 77dp. 버튼 3개 20×3 + 간격 2×2 = 64dp로 들어간다. `FontPx` 최소 크기(8+boost)가 있어 scale이 작을수록 버튼 높이가 글자에 밀려 커지지만 계산상 여유가 남는다. | 계산상 잘림은 없다(불확실, 720p·150% 실측 필요). 다만 버튼 높이가 23→20dp, 간격 5→2dp로 줄어 클릭 목표가 작아지고 버튼끼리 잘못 누르기 쉬워졌다. | 실측 캡처로 확인. 오클릭이 보고되면 `대화`를 윗줄(손잡이 옆) 아이콘으로 옮기는 안을 검토한다. |
| 8 | 낮음 | `game/ui/CompactHud.cs:308,311` | 반복문이 `_talkButton`뿐 아니라 기존 `_stayButton`·`_exteriorButton`에도 `normal` 스타일박스와 흰 글자색을 새로 덮어쓴다. | 기존 두 버튼의 기본 모양이 바뀌었는데 설계 보고서 2.3절에는 "3버튼 62×20dp"만 적혀 있다. 의도한 통일이면 괜찮지만 변경 사실이 문서에 없다. | 설계 보고서에 "기존 2버튼 기본 스타일·글자색 통일, 높이 23→20dp, 간격 5→2dp"를 적는다. |
| 9 | 낮음 | `src/DesktopRail.Core/Story/GirlChatCatalog.cs:233-243` | 42종 모두 `girlStates`가 있어 `specificity` +1이 모든 항목에 똑같이 붙는다. 단일 상태 전용 대사(`emotionless`만 등)와 3상태 공통 대사가 같은 가중을 받는다. | 주석("감정 상태에 맞춘 대사가 조금 더 자주")과 실제 효과가 다르다. 상태 전용 대사가 공통 대사보다 우대받지 않는다. | `GirlStates.Count`가 적을수록(더 좁은 조건일수록) 가산하거나, 상태 항목은 specificity에서 빼고 주석을 고친다. |
| 10 | 낮음 | `src/DesktopRail.Core/Story/StoryModels.cs:26`, `game/ui/DialogueBubblePanel.cs:150` | `DialoguePresentation.Ambient` 문서 주석은 "알림·말풍선 없이 일지에만 읽음 상태로 기록"이다. 일상 대화는 `Kind=Bubble + Presentation=Ambient`로 말풍선에 뜨고 일지에는 남지 않는다. 패널은 이 두 값 조합으로 `[일상 대화]` 태그를 정한다. | 열거형의 뜻이 두 가지가 되었다. 나중에 스토리 데이터가 `kind: bubble, presentation: ambient`를 쓰면(현재 0건) 그 대사도 `[일상 대화]`로 표시된다. | 말풍선 패널은 `bubble.IsCasualOpen`(이미 있음)으로 판정하고, `StoryModels.cs:26` 주석에 "일상 대화 카탈로그(`GirlChatCatalog`)는 말풍선으로 표시" 예외를 적는다. |
| 11 | 낮음 | `game/Main.Narrative.cs:21-26` | 일상 대화가 열려 있을 때 같은 버튼을 다시 누르면 다음 줄로 넘기고, 마지막 줄에서 닫고, 한 번 더 누르면 새 대화를 연다. 매번 효과음이 난다. | 2줄 대화 기준 3번째 클릭은 "닫기", 4번째는 "새 대화"다. 버튼 글자가 늘 `대화`라 지금 누르면 무엇이 되는지 알 수 없다. 반복 연타 시 대화가 연달아 바뀐다. | 일상 대화가 열려 있을 때 버튼 글자를 `다음`/`닫기`로 바꾸거나, 닫힌 직후 짧은 쿨다운(예: 0.4초)을 둔다. |
| 12 | 낮음 | `game/Main.Narrative.cs:14-20` | 확인 대기 스토리 대화(`Story.PendingStoryDialogueCount > 0`)가 있어도 일상 대화를 열 수 있다. | 사연 진행이 확인을 기다리는데 일상 대화가 말풍선 자리를 차지한다(지적 3과 연결). | 대기 스토리가 있으면 대화 버튼이 스토리 말풍선을 먼저 열게(`OpenStoryDialogue()`) 하는 안을 오너 결정 후보로 올린다. |
| 13 | 낮음 | `game/Main.Layout.cs:196-203` | 외부 주행 뷰 분기와 `state == DockState.Expanded` 분기가 같은 `Rect2(_winSize.X - devW - Px(14), Px(10), …)`를 만든다. | 동작 문제는 없지만 같은 식이 두 번 있다. | 두 조건을 하나로 합친다. |
| 14 | 낮음 | `tests/DesktopRail.Core.Tests/GirlChatCatalogTests.cs` | 테스트 5건은 카탈로그 필터·반복 회피·표시 변환·중복/잘못된 토큰만 다룬다. | 빠진 경계: `schemaVersion != 1`, `weight <= 0`, 빈 `lines`, 문맥이 바뀌어 후보 수가 줄 때 최근 기억 처리, 해금 전 상태에서 `smile` 대사가 섞이지 않는지(반대 방향), `MinSection/MaxSection`(데이터에 0건이라 지금은 무방). `DialogueBubble` 상태 전이(스토리↔일상 공존)는 Godot 클래스라 단위 테스트가 없다. | 지적 2(a)의 교차 테스트와 "해금 전 상태 → `smile` 0건" 테스트 추가. `DialogueBubble`의 열림 상태 로직을 Core로 빼거나 Godot 스모크 시나리오(일상 대화 열기 → 스토리 도착 → 배지 클릭 → 일상 대화 사라짐)를 추가한다. |

### 확인했지만 문제없음(참고)
- 메뉴 비활성화가 오래된 값으로 남는 문제는 없다: `ShowContextPopup`(`game/Main.Menus.cs:222-225`)이 팝업 직전에 `UpdateMenus()`를 부른다.
- 컷신 중에는 `ShowViewContextMenu`(`game/Main.Input.cs:80-83`)가 바로 돌아가 뷰 메뉴 자체가 뜨지 않는다. 중간 뷰 오버레이는 `_miniMenu`를 쓴다(`game/Main.ControlUi.cs:143`).
- `ViewMenuId.TalkToGirl = 200`: 다른 대역(101+, 301+)과 겹치지 않고, `_viewMenu` 구분선 자동 ID(항목 인덱스, 현재 약 24개 미만)와도 겹치지 않는다. 각 메뉴가 별도 `IdPressed` 핸들러를 쓰므로 메뉴 간 충돌도 없다.
- `_trayMenu`·`_miniMenu`에 대화 항목이 없는 것은 일상 대화가 최소화·중간 뷰에서 표시되지 않는 규칙과 맞는다.
- `StoryEngine` 무부작용: 일상 대화 마지막 줄은 `AcknowledgeBubble` 없이 `Close()`로 끝나고(`game/DialogueBubble.cs:125-129`), `Open()`이 `_casualEntry`를 비우고 `OpenCasual()`이 `_open`이면 거절해 "스토리 열림 + 일상 대화" 상태는 만들어지지 않는다.
- NOACTIVATE·클릭 투과 계약: 새 버튼 3종 모두 `focus_mode=0`/`FocusMode.None`, `mouse_filter=0`, 우클릭·휠클릭 전달(`OnPassthroughGuiInput`, `WireButton`)을 따른다.
- 확대 뷰 좌상단 `[◀ 패널]`(x 12~88dp) + `[💬 대화]`(x 94~162dp), y 10~34dp: 오프라인 정산 배지는 외부 주행 뷰에서 숨겨지고(`game/Main.ControlUi.cs:625`), 상태 배너는 HUD 위 또는 숨김, 순수 외부 뷰 대화 배지는 우측 하단이라 코드상 겹침은 없다. DEV 버튼은 우상단으로 분리되었다.
- 난수: `_rng`(`game/Main.cs:120`)는 시드 없는 시각화용이라 일상 대화가 써도 시뮬레이션 결정성에 영향이 없다.
- 설계 보고서의 데이터 수치(해금 전 25종, 해금 후 17종, 승무원 대사 2/3종, 소녀 대사 `neutral` 25 / `smile` 17)는 `girl_chat.json` 집계와 일치한다.

---

## 2. 설계 결정별 의견

| 설계 결정 | 의견 | 한 줄 근거 |
|---|---|---|
| 일상 대화를 스토리 말풍선(`DialogueBubble`)에 얹고 `_open`/`_casualEntry`로 나눔 | 동의(조건부) | UI·입력 경로를 재사용해 변경이 작다. 다만 일상 대화의 수명 규칙(지적 1·3)을 스토리 대화와 다르게 정해야 한다. |
| 스토리 대화가 일상 대화보다 우선(`Open()`이 일상 대화를 버림) | 동의 | 사연 진행이 우선이고, 일상 대화는 다시 열면 된다. |
| 일상 대화를 일지·세이브에 남기지 않음 | 동의 | 무부작용 원칙에 맞고 저장 형식이 안 바뀐다. 최근 기억(`_recentIds`)이 재시작마다 초기화되는 것은 수용 가능하다. |
| 모든 대사에 `girlStates` 화이트리스트 명시(`f2955c1`) | 동의 | 오너 피드백의 핵심은 "해금 뒤 이전 톤이 섞이지 않게"이며 화이트리스트가 이를 가장 확실히 막는다. 대신 새 상태 누락은 지적 2(a) 교차 테스트로 막는다. |
| (대안) `excludeGirlStates` | 반대 | 새 상태가 생기면 이전 무표정 대사가 기본으로 새어 나와 오너가 지적한 증상이 다시 생긴다. |
| (대안) 매칭 0건 시 폴백 풀 | 동의(보조) | 무반응보다는 낫지만, 폴백 대사도 톤 문제가 있으므로 테스트 실패로 먼저 잡고 런타임 폴백은 최후 수단으로 둔다. |
| `GirlChatCatalog`를 Core(`Story` 네임스페이스)에 두고 Godot 비의존 | 동의 | 데이터 검증·필터를 xUnit으로 시험할 수 있다. 다만 `_recentIds`·`_sequence` 가변 상태가 있어 "카탈로그"보다 "선택기"에 가깝다(이름은 그대로 둬도 무방). |
| 진입로 4곳(메뉴·일반 뷰·확장 헤더·확대 뷰) | 동의(조건부) | 접근성은 좋다. 활성 규칙을 하나로 모아야 한다(지적 4). 외부 주행 뷰(HUD 표시)에서는 HUD `대화`와 좌상단 `💬 대화`가 동시에 보이는 중복이 있다. |
| 우클릭 메뉴 6그룹 + 구분선, 대화를 맨 위에 | 동의 | 상호작용 → 뷰 → 탭 → 운행 → 설정 → 종료 순서가 자연스럽다. 맨 위 항목이 우클릭 직후 커서 바로 아래라 잘못 누를 수 있으나, 부작용 없는 동작이라 위험이 낮다. |
| 확대 뷰 `[◀ 패널]` 좌상단 이동 + DEV 버튼 우상단 분리 | 동의 | 서로 다른 성격의 버튼이 분리되어 겹침 위험이 줄었다. |
| 확장 헤더 DEV 버튼 X를 `Px(312)` 매직 넘버로 조정 | 반대 | 버튼이 늘 때마다 깨지기 쉬운 구조다(지적 5). |

---

## 3. 확인 못 한 항목(불확실)

- **불확실**: 순수 외부 뷰·확장 패널에서 일상 대화 말풍선과 스토리 대화 배지가 동시에 보일 때 겹치는지(지적 3). Godot 실행·캡처 필요.
- **불확실**: 640~680dp 폭 + DEV 모드 + 125%/150%에서 확장 헤더가 넘치거나 DEV 버튼이 대화 버튼에 겹치는지(지적 5·6). 버튼 글자 실제 폭에 달려 있다.
- **불확실**: 720p·150%에서 `ButtonCol` 3버튼 실측 높이(지적 7). 계산상으로는 들어간다.
- **불확실**: 「기쁨」 해금이 컷신과 함께 오는지, 일상 대화를 연 채 해금 사건이 실제로 발생할 수 있는 타이밍(지적 1). 코드상 막는 장치는 없다.
- **불확실**: 중간 뷰에서 배경 우클릭이 `_UnhandledInput`을 거쳐 `_viewMenu`를 띄울 수 있는지. 띄운다면 `TalkToGirl`이 활성으로 보이지만 눌러도 무시된다.
- **불확실**: 설계 보고서 3절의 테스트 결과(10/10, 293/293, 빌드 경고 0)는 다시 돌리지 않았다. `KeyProbe --selftest` 실패와 Godot 스모크 미실행은 보고서에 적힌 대로 남아 있다.

---

## 4. 묶음 목록 밖에서 읽은 파일

전체를 읽은 파일은 없다. 근거 확인용으로 아래 파일의 일부 줄 또는 검색 결과만 봤다(검색 결과까지 세면 5개를 넘으므로 모두 적는다).

1. `game/Main.Input.cs` — 55~83줄(`ShowViewContextMenu`, 배경 우클릭 처리)
2. `game/data/story_ch0.json` — `initialGirlState`·`girlStateAfter` 값 검색 결과만
3. `src/DesktopRail.Core/Story/StoryEngine.cs`, `StoryEngine.Progress.cs`, `StoryEngine.Snapshot.cs`, `src/DesktopRail.Core/Snapshots.cs` — `GirlMoodState` 검색 결과 줄만
4. `src/DesktopRail.Core/Story/StoryScriptLoader.cs` — `DialoguePresentation.Ambient` 검색 결과 한 줄만
