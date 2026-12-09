# 동반자 v2 단위 ① 구현 보고서

- 브랜치: `tunde02/companion-v2-unit1` (main 병합·push 하지 않음)
- 작업자: Claude Opus 5.5 high 워커 (Orca task `task_289ecf2ef0e3`)
- 기준 문서: [`docs/COMPANION_V2_TECH.md`](../../../COMPANION_V2_TECH.md) v0.2, 구현 결과는 같은 문서 13절
- 커밋: `1af8deb`(코어), `af36672`(`Main.ControlUi.cs` 분할), 이 보고서가 들어간 마지막 커밋(게임 UI·스모크·보충 2건)

## 1. 결과 한 줄

세이브 v3 선행 정의, 간이 메모(우측 팝업·한글 입력·포그라운드 전환), 선택지 대화와 알림 점, 평생 통계와 자원 탭 누적 기록, 승차권 스탬프 14종(개방 9종)과 일지 스탬프 뷰를 넣었고 `run_checks` 5줄 PASS, Godot 계층 6/6 PASS다.

## 2. 할 일별 결과

| # | 할 일 | 결과 |
|---|---|---|
| 1 | 세이브 v3 | `CurrentSchemaVersion = 3`, 8.1절 필드 전부 정의·저장·복원·정리(`SanitizeCompanion`). v1·v2 세이브는 격리 없이 마이그레이션. 기존 열거형에 멤버 추가 없음(신규 필드는 `LenientEnumConverter`·문자열). |
| 2 | `KoreanParticle` | 은/는·이/가·을/를·과/와·으로/로·이랑/랑, 영문 대문자 약어 알파벳 읽기(L·M·N·R 받침), 숫자 읽기. |
| 3 | `TodoMemoStore` + `TodoPopupPanel` | 최대 20개·28자, 완료 토글(`WasEverCompleted`로 완료 수 농사 차단), 완료 비우기. 팝업은 일반 바·외부·확장 뷰별 배치, 낮은 높이에서 압축 배치. |
| 4 | Win32 포그라운드·IME + `todo-input` 스모크 | 입력칸을 누르면 `SetForegroundWindow`, 종료 4조건(제출·Esc·바깥 클릭/포그라운드 상실·뷰 전환)에서 직전 창으로 복귀. 오버레이 확장 스타일·클릭 투과는 건드리지 않음. |
| 5 | 선택지 대화 | 말풍선 마지막 줄에서 힌트 대신 선택지 행, 높이가 모자라면 우측 세로 열. 본문 클릭 건너뛰기 차단. 15~30분마다 알림 점만 붙이고 자동으로 열지 않음. |
| 6 | 평생 통계 + 자원 탭 | 타자·집중 주행 회수/분·메모 완료·정차·주행 거리. 자원 탭 본문 전체를 스크롤로 감쌈. |
| 7 | 마일스톤 + 스탬프 뷰 | 14종 정의, core 9종만 판정 개방, 나머지는 "이후 업데이트에서 열림". 획득 토스트, 일지 탭 미확인 점, 상세에 에피소드. |
| 8 | 설계서 결과 절 | `COMPANION_V2_TECH.md` 13절(13.1~13.6). |
| 보충 | 코디네이터 대사 형식 보충 2건 | 아래 6절. |

## 3. 지시서와 다르게 한 것과 이유

설계서 13.2절 표에 전부 있다. 요약:

1. **연료 초과분 이관을 버전 조건 없이** 했다. 기존 `TrainSimulation.RestoreFrom`은 `Math.Clamp(FuelTank, 0, TankCapacity)`로 **초과분을 버렸다**(기존 복원의 초과분 처리 보고). 이제 복원 때 `FuelTank > 용량`이면 초과분을 `SurplusFuel`로 옮긴다. `TankHours`는 바꾸지 않았다.
2. `real_time` 하늘 모드는 `game_cycle`로 매핑만 하고, 90분 자체 주기는 단위 ② 몫이라 지금은 기존처럼 현실 시계로 순환한다.
3. 선택지 알림 게이트는 데이터 `girlStates`로만 제어(1.2절 표와 #16이 갈렸고 #16 쪽이 구체적).
4. 미확인 스탬프 수는 확장 뷰 `일지` 탭과 최소화·중간 뷰 알림 수에만 합산하고, 일반 바 "놓친 대사" 배지에는 넣지 않았다(문구 뜻이 틀려짐).
5. 우측 슬롯 배타: 메모 **입력 중**에 자동으로 뜬 말풍선은 메모가 슬롯을 지킨다(한글 조합 보호).
6. 메모 완료 표시는 체크박스 대신 `○`/`✓` 버튼(공용 테마에 `CheckBox` 아이콘이 없어 안 보였음).
7. 자원 탭은 하단 패널이 아니라 본문 전체를 스크롤로 감쌌다(720p·125%에서 잘림).
8. 확장 헤더 좁은 폭의 `💬`를 도트 아이콘으로 바꿨고, 외부 뷰의 기존 `[💬 대화]`는 범위 밖이라 두었다.
9. 선택지 `open_todo`는 처음 구현했다가 코디네이터 보충 지시로 뺐다(6절).

## 4. 스스로 내린 결정과 이유

- **입력 중 키 입력도 Raw Input 게이지·평생 통계에 센다.** 메모를 쓰는 것도 타자이고, 입력 중에만 빼면 게이지가 멈칫해 보인다. 게임 단축키만 막는다(`_Input`에서 소비, `_UnhandledInput`에서 키 무시).
- **v2 → v3 평생 통계 시드는 오늘 `DailyStats`로만** 한다. 과거 날짜 기록이 세이브에 없어서 그 이상은 추정이 된다.
- **마이그레이션 때 조건을 이미 채운 스탬프는 조용히 일괄 부여**한다(토스트 폭주 방지, #18).
- **우측 슬롯 중재기 `RightDockArbiter`를 코어에 따로 두었다.** 이번 프레임에 새로 열린 것이 주인, 나머지는 닫을 목록으로 돌려준다. 단위 ③ `QuestPopup`은 id 하나만 더하면 된다. 단위 테스트 5개.
- **메모·대화 아이콘은 임시로 `mat_joy_letter`·`art_girl_clockwork`** 를 쓴다. 전용 도트 아이콘은 Gemini 작업으로 남긴다.
- **주행 거리 단위는 "구간"** 으로 표기(`TotalDistanceUnits`가 게임 거리 단위라서).
- **`--dev-ui`·`--dev-screen` 개발 인자**를 만들어 해상도·배율을 흉내 낸 캡처를 사용자 입력 없이 찍었다(`--no-save`일 때만 동작).
- **`.uid` 파일**: 저장소는 `.cs.uid`를 추적하는 관례라 새 스크립트 7개의 uid만 커밋했다.

## 5. 시도했다가 버린 방법

- 메모 완료에 `CheckBox` → 테마 아이콘이 없어 보이지 않아 버림.
- 자원 탭 하단 기록만 `DailyScroll`로 감싸기 → 720p·125%에서 패널 자체가 창 밖으로 밀려 버림.
- 스모크에서 두 번째 입력 진입도 포그라운드 획득을 기대 → Windows 포그라운드 잠금 규칙상 사용자 입력 없는 프로세스는 거부되는 게 정상이라, 결과를 `first`/`second`로 나눠 보고하고 거부 시엔 유예(0.25초) 안 안전 종료만 확인하도록 바꿈.
- Win32 `ImmNotifyIME` 폴백 → Godot 4.7.2에 `LineEdit.ApplyIme`/`CancelIme`가 있어 만들지 않음.
- 선택지 `open_todo`(답 대사 뒤 메모 팝업 열기, 말풍선과 같은 슬롯이라 지연 실행) → 코디네이터 보충으로 허용 토큰에서 빠져 코드째 제거.

## 6. 코디네이터 보충 2건 반영 (2026-12-09 수신)

1. **`milestones.json` `episodeBeforeJoy`**: `MilestoneDef.EpisodeBeforeJoy`(선택) + `EpisodeFor(bool joyUnlocked)`. 일지 스탬프 상세가 `CompanionGate.IsUnlocked(session.Story)`로 고른다. 저장 스키마는 그대로. 검증은 core 게이트에만, 3~6줄(빈 목록 거부), 화자 girl·scientist만, mood는 girl `neutral`·`smile`, scientist `warm`·`cynical`(생략 거부). 지금 데이터에는 `episodeBeforeJoy`를 넣지 않았다(대사는 Gemini 몫). 테스트 2개(`EpisodeBeforeJoy_IsShownOnlyBeforeJoyUnlock`, `EpisodeBeforeJoy_ValidatesGateLineCountSpeakerAndMood`).
2. **`suggestedAction` 허용 토큰**: `null`·`complete_task`·`start_focus`만. `open_todo`를 허용 목록·게임 처리·샘플 데이터에서 뺐고(샘플 선택지는 `start_focus` `[초안]` 견본으로 교체), `open_todo` 거부 테스트를 더했다. `complete_task`는 `requiresTodoTask=true`에서만 허용(기존 검증). 두 동작 모두 연결돼 있다: `start_focus`는 집중 타이머가 쉬는 중이면 설정 분으로 시작, `complete_task`는 대화를 열 때 다시 묶은 메모를 완료.

## 7. 보고할 위험 6항목

| 위험 | 확인 결과 |
|---|---|
| v2 세이브 격리 | v1·v2 세이브는 `JsonDocument`로 버전을 먼저 읽어 v3로 마이그레이션하며 손상 격리하지 않는다(`SaveSchemaV3Tests.V2SaveThroughRepository_IsNotQuarantined`, `RealV2Save_LoadsAsV3_MapsRealTimeAndSeedsLifetimeFromToday`). v3 세이브의 모르는 열거형 값은 기본값으로 읽는다. |
| 남은 필드 정리 | `SanitizeCompanion`이 8.1절 v3 필드 전부를 범위 고정·길이 자르기·중복 제거로 정리한다(단위 ②~④ 필드는 저장·복원·정리만 하고 동작 없음). |
| 포그라운드 복귀 실패 | 스모크: 첫 진입 전환 성공, 종료 후 직전 창 복귀 `restoredToPrev=True`. 직전 창이 사라졌으면 `IsValidForegroundTarget`으로 걸러 포그라운드를 놓기만 한다. 두 번째 진입은 잠금 규칙으로 거부(`second:False`)되며, 실사용에서는 사용자 클릭 직후라 허용될 것으로 보지만 **불확실**(오너 실기). |
| 입력 중 키 게이지 | 센다(4절 결정). 게임 단축키만 막는다. |
| `{task}`의 일반·잡담 풀 혼입 | 실제 데이터로 모든 소녀 상태·시간·운행 상태 조합을 돌려 기본 풀에 선택지·`{task}` 대화가 없음을 확인(`RealGirlChat_InteractiveEntriesAreValidAndNeverInDefaultPool`), 자율 잡담 파일에도 없음(`RealAmbientChatter_HasNoInteractiveEntries`). 검증 단계에서도 막는다. |
| 720p·125% 잘림 | 아래 캡처. 선택지는 우측 세로 열, 메모 팝업은 압축 배치, 자원 탭은 스크롤. 실제 모니터 확인은 오너 실기. |

## 8. 검증 결과

- `.\tools\run_checks.ps1` 5줄 PASS — 로그 `.checks/checks-20261209-173924.log`
  - ① 데이터 17개(기준선 14 → +3), ② 시뮬레이션 444개(기준선 344 → +100), 게임 빌드 경고 0, KeyProbe `--selftest`, 경제 시뮬레이터 = 기준 출력(불변)
- `.\tools\run_checks.ps1 -Tier godot` 6/6 PASS(기존 5 + `todo-input`) — 로그 `.checks/checks-20261209-173941.log`
- `todo-input` 스모크 직접 실행 출력:
  ```
  SMOKE_PASS[todo-input] fgSwitched=first:True,second:False prev=0x2311210 restoredToPrev=True exits=submit,view-change,escape styles=ok clickThrough=unchanged exclusivity=ok
  ```
  스모크는 사용자 마우스·키보드를 쓰지 않는다. 진입·종료는 코드 호출(`BeginEditing`, `CollapseToMiniTab`, `HandleTextInputKey`에 Esc 이벤트 객체 전달)로 하고, 확장 스타일 `WS_EX_NOACTIVATE|TOOLWINDOW|LAYERED` 유지와 `WS_EX_TRANSPARENT` 불변을 확인한다.
- 환경 메모: 이 워크트리에는 `game/.godot/uid_cache.bin`이 없어 처음 Godot 계층이 6/6 모두 `Resource file not found: res://`(autoload `uid://`)로 실패했다(`.checks/checks-20261209-173503.log`). `--headless --import`로 캐시를 만든 뒤 통과했다. 이 import가 기존 `.import` 파일 81개의 줄끝만 바꿔서 되돌렸고, 저장소에 없던 `game/assets/fx/*.png.import`·`game/audio/*.wav.import` 21개와 기존 스크립트 7개의 `.cs.uid`(`ExteriorView.*`, `MusicTrackPresentation`, `PixelFxSheet`, `FocusTimerChip`, `MiniChatterBubble`)는 단위 ① 범위 밖이라 커밋하지 않고 미추적으로 남겼다.

### `[초안]` grep 출력

```
$ grep -rn "\[초안\]" game/data/girl_chat.json game/data/milestones.json
```
출력(행 번호 기준, 본문은 모두 `[초안]` 자리표시):
- `game/data/girl_chat.json`: 585, 594, 602, 609, 623, 631, 639
- `game/data/milestones.json`: 3(`_comment`), 16, 31, 46, 61, 76, 91, 106, 121, 136, 151, 166, 181, 196, 211 (에피소드 14종)

선택지 **라벨**(`다 끝냈어`, `집중해 볼게`, `나중에`, `조금 쉬자`, `집중할래`)과 스탬프 `title`은 12자 제한·UI 표시 때문에 `[초안]` 접두가 없다. 둘 다 견본이며 Gemini 대사 작업에서 바뀐다.

## 9. 캡처

`--dev-screen=WxH@scale`로 해상도·배율을 흉내 내고 `--dev-ui`로 화면을 준비해 찍었다(사용자 입력 없음).

| 화면 | 1080p 100% | 720p 125% |
|---|---|---|
| 메모 팝업(일반 바) | ![](todo_1080p_100.png) | ![](todo_720p_125.png) |
| 메모 팝업(확장 뷰) | ![](todo-expanded_1080p_100.png) | ![](todo-expanded_720p_125.png) |
| 선택지 말풍선 | ![](choice_1080p_100.png) | ![](choice_720p_125.png) |
| 알림 점 | ![](choice-dot_1080p_100.png) | ![](choice-dot_720p_125.png) |
| 스탬프 뷰 | ![](stamps_1080p_100.png) | ![](stamps_720p_125.png) |
| 자원 탭 누적 기록 | ![](lifetime_1080p_100.png) | ![](lifetime_720p_125.png) |

추가: `choice_1080p_125.png`, `choice_720p_100.png`(선택지 행 ↔ 세로 열 경계 확인).

## 10. 남은 의문·불확실 항목 (오너 실기)

1. **불확실**: 한글 IME 마지막 음절 — 조합 중 Enter·`[추가]`는 `ApplyIme`로 보존, 바깥 클릭·Esc는 `CancelIme`로 버리는 설계. 실기 확인 필요.
2. **불확실**: 사용자가 입력칸을 클릭했을 때 매번 포그라운드 전환이 허용되는지(스모크의 두 번째 진입은 사용자 입력이 없어 거부됨).
3. **불확실**: 입력 중에도 일반 바 위쪽 투명 여백 클릭이 바깥 앱으로 전달되는지(스타일 불변은 확인, 실제 클릭은 미확인).
4. **불확실**: 실제 720p·125% 모니터 표시(캡처는 흉내).
5. 메모·대화 전용 도트 아이콘 제작(Gemini).
6. 마일스톤 `episodeBeforeJoy`·`title`, 선택지 라벨·답 대사의 실제 문안은 Gemini 대사 작업 대기.
