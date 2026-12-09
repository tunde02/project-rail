대사 데이터 형식 보충 2건입니다. 실제 대사는 Gemini가 아래 형식으로 따로 쓰고, 병합 뒤 메인 에이전트가 game/data에 옮깁니다. 지금 단계에서는 이 형식을 받을 수 있게만 해 주세요.

1. milestones.json 에피소드의 해금 전 말투판
- 마일스톤 항목에 선택 필드 `episodeBeforeJoy`(대사 줄 목록)를 둡니다. 기존 `episode`(또는 지금 정한 이름)는 해금 후 말투판입니다.
- 보여 줄 때 `CompanionGate.IsUnlocked`가 false이고 `episodeBeforeJoy`가 있으면 그것을, 아니면 기본 에피소드를 씁니다. 저장 스키마(`UnlockedMilestones`)는 바꾸지 않습니다.
- 이유: core 9종은 「기쁨」 해금 전에도 달성할 수 있는데, 해금 전 소녀는 무표정(neutral) 말투여야 합니다.
- 검증: `episodeBeforeJoy`는 core 게이트 항목에만 허용하고, 있으면 3~6줄입니다. 화자는 girl/scientist만, mood는 girl은 neutral·smile, scientist는 warm·cynical입니다.
- 마일스톤 `title`은 Gemini가 다시 제안하니 지금 넣은 제목은 견본으로 봅니다.

2. 선택지 `suggestedAction` 허용 토큰
- `null`, `complete_task`(바인딩된 메모를 완료 처리), `start_focus`(집중 주행 시작)만 허용하고, 그 밖의 값은 `Validate`에서 막습니다.
- 동작 연결은 간단하면 붙이고, 범위가 커지면 토큰 검증만 하고 보고서에 남겨 주세요. `complete_task`는 `requiresTodoTask=true` 항목에서만 허용합니다.
