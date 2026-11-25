# Phase 3C 구현 보고 (브랜치 tunde02/phase-3c, push 안 함)

## 커밋
1. 11eea0b Main.cs 역할별 partial 파일로 분할(동작 변경 없음)
2. 525a250 공방 감정 조율 장치 UI와 「기쁨」 해금 파티 연출 추가(Phase 3C)
3. 15d9cab 1구간 이후 정류장 이름을 GDD 구간 번호(0부터)에 맞춤
4. 2c35c8f InteriorView 호버 툴팁 부분을 partial 파일로 분리(동작 변경 없음)

## 바뀐 파일과 역할
- 분할(1): Main.cs(447줄: 필드·_Process·컷신 세션·종료), Main.Init.cs(시작·세션/대본 로드), Main.Layout.cs(창 상태·배지·뷰 전환·클릭 투과·툴팁), Main.Input.cs(입력), Main.Draw.cs(그리기), Main.Menus.cs(트레이·뷰·디버그 메뉴, 입력 기록). 분할 전후 비어 있지 않은 줄 정렬 대조 누락 0.
- src/DesktopRail.Core/Story/EmotionTunerPanel.cs: 표시 단계 Gathering → Ready → AwaitingScene → Completed 판정, [장면 보기]용 대기 클라이맥스 비파괴 조회, 클라이맥스 ID 목록, 파티 공개 줄(CelebrationRevealLineIndex).
- tests/DesktopRail.Core.Tests/EmotionTunerPanelTests.cs: 6개(새 게임 Gathering, 28정차 Ready/톱니 부족 시 Gathering, 해금 → AwaitingScene → 컷신 완료 → Completed, 스냅샷 복원 뒤 AwaitingScene 유지, 대본 없음 None, 실제 대본에서 공개 줄 = 3번째 해설 아닌 두 번째 해설 줄(인덱스 3)).
- game/EmotionTunerView.cs: 조율 카드(사연·재료·톱니 진행 막대, 최소 정차가 0보다 크면 정차 줄, 조건/부족 사유, [감정 조율 실행] / [장면 보기 ▶] / 완료 요약).
- game/Main.Tuner.cs: 카드 그리기·클릭, TryUnlockCurrentEmotion 호출, 성공 토스트, 구역 상세 탭 알림 점(조율 가능 시).
- game/CelebrationStage.cs + CutsceneOverlay.cs: 클라이맥스 컷신 양옆 무대(왼쪽 조율 장치에 조각 4개가 모여 호박빛, 오른쪽 닫힌 객차 문 → 두 번째 해설 줄부터 문 열림: 종이 장식·황동 촛대 2·초 켠 케이크, 마지막 줄 빛 알갱이). 폭 부족 시 카드 위 종이 장식만.
- game/InteriorView.cs: SelectedZone·ViewportRect 공개 속성. 이후 툴팁 부분을 InteriorView.Tooltip.cs로 분리(4).
- game/Main.DevShot.cs: --dev-story 전용 --dev-shot=tuner|party [--dev-shot-out=경로] (마우스 없이 진행 후 PNG 저장·종료).
- src/DesktopRail.Core/EconomyRules.cs(3): StationName이 1구간 이상에서 "{k+1}구간"이라 해금 직후 HUD에 "2구간 1번 정류장"이 떠서 "{k}구간"으로 고침.
- docs/PHASE3_TECH.md 4.2절에 3C 구현 기록 추가.

## 검증 결과
- dotnet test DesktopRail.slnx: "통과! - 실패: 0, 통과: 230, 건너뜀: 0, 전체: 230" (기존 224 + 신규 6)
- dotnet build game/DesktopRail.Game.csproj: "경고 0개 / 오류 0개" (각 커밋 시점)
- economy_sim: 수치 변경 없어 돌리지 않음.

## 스크린샷 (임시 스크래치패드, 지워질 수 있음 — 재생성: run.cmd와 같은 Godot로 `--path game -- --dev-story --no-save --dev-multi --dev-shot=tuner|party --dev-shot-out=<경로>`)
- 조율 장치 카드: C:\Users\JSH\AppData\Local\Temp\claude\7941bac1dcd55f7d\b352d324-e5ee-4cb5-9960-e3d7f0b7864d\scratchpad\tuner.png
- 해금 파티(마지막 줄): C:\Users\JSH\AppData\Local\Temp\claude\7941bac1dcd55f7d\b352d324-e5ee-4cb5-9960-e3d7f0b7864d\scratchpad\party.png

## 계약과 다르게 한 점·추가한 것
- 계약은 "공방 선택 시 상태 표시"만 정했고 배치는 정하지 않아, 단면 뷰포트 오른쪽 아래 겹침 카드로 했다(오른쪽 칸 일부를 가림 — 오너 피드백 대상).
- 조율 성공 시 알림 배지와 카드 [장면 보기]를 둘 다 둔다(계약의 "또는"을 둘 다 제공, 재생 경로는 컷신 큐 하나).
- 구역 상세 탭 알림 점(조율 가능 시)은 계약에 없던 추가.
- 정류장 이름 수정(3)은 범위 밖 기존 표시 버그지만 3C 흐름(해금 직후)에서 바로 보여 고쳤다.

## 대본 관련(문구 수정 안 함)
- ch0_joy_climax 대사는 그대로 사용. 컷신 제목과 다수 문구에 "[초안]" 표기가 34곳 남아 있어 화면에 "[초안] 첫 번째 감정 — 기쁨"으로 보인다. 확정 시 Gemini 쪽에서 제거 필요.
- 생일 복선(사연 4 마르타·소녀·과학자 대화)은 이미 있어 클라이맥스의 "저번에 들은 '생일'"과 이어진다. 부족한 문구는 발견하지 못했다.
- 연출 박자는 "두 번째 해설 줄 = 문 여는 줄" 구조에 기댄다. 대본을 다듬어 해설 줄 순서가 바뀌면 연출 시점도 따라 바뀐다.

## 확인하지 못한 것(불확실)
- story 모드에서 실제 마우스로 [디버그: 28정차 점프] → 구역 상세 → 공방 카드 → [감정 조율 실행] → [장면 보기]를 누르는 경로는 직접 클릭해 보지 않았다(마우스 사용 금지). 같은 API를 --dev-shot 자동 진행으로 Godot에서 실행해 카드·컷신 표시까지는 확인.
- 1280×720·125% 같은 좁은 화면에서 카드 크기와 파티 무대 대체(종이 장식만) 표시: 불확실.
- 해금 후 1구간(대본 없음) 장시간 주행 시 이상 여부: 불확실(Core E2E 테스트로만 확인됨).

## 오너 실기 확인 포인트
- 공방 카드 위치·크기(오른쪽 칸 가림), 문구, 막대 색.
- 조율 실행 → 토스트 "「기쁨」 조율 완료 · 1구간 선로 개통" → [장면 보기 ▶] / 알림 배지 어느 쪽으로든 컷신 재생.
- 컷신 4번째 줄(문을 열자…)에서 문이 열리며 파티 무대가 드러나는 박자, 케이크·촛대 크기, 마지막 줄 빛 알갱이.
- [나중에]로 닫았다가 카드 [장면 보기]로 다시 열리는지, 완료 후 카드가 "장면은 일지에서 다시 보기"로 바뀌는지, 일지 다시 보기에서도 무대가 나오는지.
- 해금 직후 HUD·외부 뷰 정류장 이름이 "1구간 n번 정류장"으로 나오는지.
