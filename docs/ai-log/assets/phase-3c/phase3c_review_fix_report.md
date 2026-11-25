# Phase 3C 교차 검토 반영 보고 (워커, 2026-11-26)

- 입력: `phase3c_review_report.md`(Gemini 교차 검토), 오너 결정(M1·L5)
- 브랜치: `tunde02/phase-3c` (로컬 커밋만, push 안 함)

## 커밋
- `c429f4d` Phase 3C 교차 검토 반영: 조율 단계·차단 조건과 파티 컷신 입력 보완 (코드·테스트)
- `af662cd` Phase 3C 교차 검토 보고서·반영 기록과 확인 스크린샷 추가 (문서·자료)
- (이 보고서 커밋)

## 지적별 처리
모든 지적을 코드로 먼저 확인했고, 틀린 지적은 없었다.

| 지적 | 처리 | 내용 |
|---|---|---|
| H1 | 반영 | `EmotionTunerPanel.Evaluate`가 가장 최근 해금 감정의 클라이맥스가 큐에 남아 있으면 `AwaitingScene`을 먼저 반환. 토스트 감정 이름은 조율 실행 전에 잡음(`Main.Tuner.cs`). |
| H2 | 반영 | `CutsceneOverlay.Start`에서 `CelebrationStage.Reset()`. `[▶ 새 장면]` 배지 수·클릭 대상에서 재생 중인 장면 제외(`NextNotificationCutscene`, `PendingNotificationCutsceneCount`). |
| M1 | 반영(오너 결정) | 필수 사연 대화가 말풍선 큐에 남아 있으면 `GetEmotionTunerStatus` 사유 "마지막 사연 대화를 먼저 확인하세요", `TryUnlockEmotion` 실패 `StoryDialoguePending`. GDD 4.4.7·PHASE3_TECH 6절 결정 1 보완. |
| M2 | 반영 | 아이콘 슬롯은 `state.Status.CollectedMaterials`(현재 장)만 사용. `Draw`의 누적 재료 인자 제거. |
| M3 | 반영 | 카드가 자연 높이보다 낮으면 행 간격을 최소 13dp까지 압축, 그래도 모자라면 안내 문구 생략. 버튼 위치를 먼저 계산. |
| M4 | 반영(joy 한정) | `ClimaxEventIds` → `CelebrationEventIds`(감정 ID `joy`만). 감정별 연출 매핑은 만들지 않음. |
| M5 | 반영 | `GameSession.TryUnlockCurrentEmotion`이 `IsInGarage`면 `InGarage` 실패. UI 토스트 "차고 정차 중에는 조율할 수 없습니다." |
| L1 | 반영 | `EmotionTunerPanel.DisplayedGears`(1e-9 허용 오차)로 진행 막대 표시. |
| L2 | 반영 | 디렉터리가 빈 문자열이면 `CreateDirectory` 생략. |
| L3 | 반영(폴백) | 헤더 폭(`infoMaxW`)을 넘는 토스트는 헤더에 그리지 않고 본문 상단 폴백 배너(최대 460dp)로. 토스트 문구는 그대로. |
| L4 | 반영 | `EmotionTunerPanelState.OpenedNextSection`. 마지막 구간은 "조율 완료 · 마지막 구간 / 더 열릴 선로는 없습니다". |
| L5 | 반영(오너 결정) | 무대가 그려질 때만 `CutsceneOverlay.IsOverStage`로 클릭 투과 해제·클릭 소비. 무대 영역은 `CelebrationStage.TryGetStageRects` 한곳에서 계산. |
| L6 | 휠 반영, 촛불 유지 | 조율 카드 위 휠 이벤트 소비(다른 버튼·뗌 이벤트는 단면 드래그 종료를 위해 넘김). 7줄 대본에 초를 끄는 묘사가 없어 촛불은 그대로. |

## 테스트
- 230 → 241 (+11). `EmotionTunerPanelTests`에 보고서 5절 1~9와 M4·M5 회귀 추가.
- M1 계약 변경으로 기존 3건(`EmotionTunerPanelTests` 헬퍼, `DebugShortcutTests.DevJumps_JumpToSectionClimaxReady_...`, `StoryEngineTests.FinalSectionEmotionUnlock_...`)을 "대화 확인 뒤 조율"로 수정.
- `dotnet test DesktopRail.slnx` 241 통과, `dotnet build game/DesktopRail.Game.csproj` 경고·오류 0.
- `--dev-story --dev-shot=tuner|party` 캡처: `review-fix-tuner.png`, `review-fix-party.png`(파티 재생 중 새 장면 배지가 사라짐 확인).

## 확인하지 못한 것
- H2 배지 클릭, L5 무대 클릭 차단, L6 휠 소비, M3 좁은 뷰포트, L3 폴백 배너는 실제 마우스 조작으로 확인하지 않았다(자동 검증에서 마우스를 쓰지 않는 규칙). 빌드와 코드 경로만 확인.
- 다장(`story_ch1`) 실제 대본이 없어 H1은 테스트용 합성 장으로만 검증했다.
- `docs/ai-log/` 작업 기록과 `SUMMARY.md` 수치 갱신은 메인 에이전트 몫으로 남겼다.
