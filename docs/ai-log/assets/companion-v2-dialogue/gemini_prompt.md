# 작업: 동반자 v2 대사 초안 — 선택지 일상 대화 12개 + 승차권 스탬프(마일스톤) 14종 에피소드

모델: `gemini-4-neon-medium`
저장소: project-rail (`main` 브랜치 작업 폴더). **아래 출력 파일 2개만 새로 만들고, 다른 파일은 고치지 않는다. 커밋하지 않는다.**

## 먼저 읽을 것
- `AGENTS.md` "작업 위임과 모델 배정" 절의 대사·대본 규칙
- `game/data/girl_chat.json` 전체 — 소녀·과학자 말투의 기준. 여기 있는 대사와 내용이 겹치지 않게 쓴다.
- `game/data/story_ch0.json`, `game/data/ambient_chatter.json` — 현재 세계관·인물 관계·말투
- `docs/COMPANION_V2_TECH.md` 5.3절(한글 조사 토큰), 5.4절(선택지 대화), 7.2절(스탬프 14종)
- `docs/GDD.md` 5.2절(인물 성격). **단, 5.1절의 '대정지·폐허·지하 벙커' 세계관은 2026-11-29에 폐기됐다.** 지금 세계관은 "선로를 도로처럼 쓰고 개인 열차를 굴리는 일상 스팀펑크"다. 폐허·고립·대정지는 쓰지 않는다.

## 오너 요구(원문)
- 소녀 말투(2026-11-29): *"소녀의 말투가 너무 로봇같음. 감정만 없을 뿐이지, 말투는 사람과 비슷해야 함. (과학자를 닮아서 아주 살짝 깐족대거나 팩트를 말하는 경향은 있음)"* → 확정안 B'안: 외부인에게는 정중하고, 과학자("선생님")에게만 가까운 존댓말과 부드러운 팩트.
- 과학자 말투(2026-11-25 대본 톤 수정): 무뚝뚝하되 차갑지 않게, 말줄임표는 아껴 쓴다, 소녀의 감정을 이름으로 직접 부르지 않는다.
- 포모도로 보상(`D-V2-2`): *"처음부터 즉시 자원 보상을 지급하되, 악용을 막기 위해 5분 단위로 점진적으로 보상이 올라가도록 설계"* → 집중 주행 관련 대사는 「기쁨」 해금 전에도 나온다.

## rail이 덧붙인 조건(이유)
1. **화자는 `girl`, `scientist` 둘만.** mood는 girl `neutral`·`smile`, scientist `warm`·`cynical`만 쓴다. 이유: 이번 기능은 승무원 합류 여부와 무관하게 나와야 하고, 초상화가 이 조합만 있다.
2. **해금 전/후 말투를 나눈다.** 해금 전(`girlStates: ["emotionless","observing","stirring"]`)은 girl `neutral`만, 감정 표현 없이 사람다운 말투. 해금 후(`["joy_unlocked"]`)는 「기쁨」 하나만 얻은 상태라 반가움·즐거움은 드러나도 되지만 **호기심·슬픔·분노·두려움·사랑 같은 아직 없는 감정은 쓰지 않는다.** 이유: 감정 해금 순서(GDD 5.3)와 어긋나면 이후 장 대본과 모순된다.
3. **`{task}`는 플레이어가 실제로 적은 할 일 메모(최대 28자)로 바뀐다.** 예: "기획서 PPT", "docker 설정", "장보기", "3장 원고". 어떤 명사구가 와도 문장이 자연스러워야 하므로 내용을 짐작하는 말("잘 쓰셨어요", "맛있게 드세요")은 쓰지 않는다. 조사는 반드시 토큰으로 쓴다: `{task}`, `{task|은/는}`, `{task|이/가}`, `{task|을/를}`, `{task|과/와}`, `{task|으로/로}`, `{task|아/야}`, `{task|이/}`. 이 밖의 형태는 데이터 검증에서 막힌다.
4. **플레이어 = 선생님(과학자).** 메모·집중·타자 수는 화면 밖 플레이어의 실제 작업이다. 기존 `girl_chat.json`처럼 소녀가 "선생님"의 일을 지켜보는 시점으로 쓰고, 일을 재촉하거나 죄책감을 주지 않는다. 이유: 방치형 동반자 콘텐츠의 원칙이 무강제·무페널티다(설계서 6.1).
5. 컬러 이모지를 쓰지 않는다(도트 폰트에서 깨진다). 한 줄은 60자 이내로 쓴다(일반 바 말풍선 폭).

## 쓸 것
### A. 메모 연동 선택지 대화 6개 (`requiresTodoTask: true`)
- 해금 전 3개, 해금 후 3개. `lines`는 1~3줄이고 `{task…}` 토큰이 한 번 이상 들어간다.
- 선택지(`choices`)는 2~3개, 버튼 문구(`label`)는 플레이어(선생님) 쪽 대답으로 12자 이내, 각 선택지의 답(`replyLines`)은 1~2줄.
- `suggestedAction`은 `null`, `"complete_task"`(그 메모를 완료 처리), `"start_focus"`(집중 주행 시작) 중 하나. "다 했어" 류 선택지에는 `complete_task`, "지금 집중해 볼게" 류에는 `start_focus`를 단다.
- 상황을 겹치지 않게: 진행 묻기, 집중 주행 권하기, 끝낸 걸 알아채기, 너무 오래 붙잡고 있으면 쉬어 가자고 하기 등.

### B. 일반 선택지 대화 6개 (`requiresTodoTask: false`)
- 해금 전 3개, 해금 후 3개. `{task}` 토큰을 쓰지 않는다. `suggestedAction`은 `null` 또는 `"start_focus"`.
- 열차 일상(창밖, 차, 정차, 오르골, 공방 정비 등) 소재로, 고른 답에 따라 소녀 반응이 달라지는 재미가 있게 쓴다.

### C. 승차권 스탬프 14종
각 항목에 스탬프 이름 `title`(10자 이내)과 카드 설명 `stampText`(24자 이내), 에피소드 대사 3~6줄을 쓴다.

| id | 달성 조건 | 쓸 판 |
|---|---|---|
| `focus_1` · `focus_5` · `focus_15` · `focus_30` | 집중 주행(포모도로) 누적 1·5·15·30회 | `episodeBeforeJoy` + `episode` |
| `keys_10k` · `keys_50k` · `keys_150k` | 누적 타자 1만·5만·15만 타 | `episodeBeforeJoy` + `episode` |
| `todo_1` · `todo_10` | 메모 완료 누적 1·10회 | `episodeBeforeJoy` + `episode` |
| `weather_1` | 기상 조율기로 처음 날씨를 바꿈(해금 후 기능) | `episode`만 |
| `quest_1` · `quest_5` | 단편 승객 의뢰 완료 1·5회(해금 후 기능) | `episode`만 |
| `postcards_4` · `postcards_all` | 희귀 풍경 엽서 4종·전체 9종 수집(해금 후 기능) | `episode`만 |

- `episodeBeforeJoy`는 해금 전 말투(girl `neutral`), `episode`는 해금 후 말투다. 같은 스탬프의 두 판은 같은 사건을 다르게 받아들이는 것으로 쓴다.
- 횟수가 커질수록 쌓인 시간이 느껴지게 쓴다(1회와 30회가 같은 말이면 안 된다).

## 출력
1. `docs/ai-log/assets/companion-v2-dialogue/dialogue_draft.json` — 아래 형식 그대로(UTF-8, 주석 없이):

```json
{
  "choiceChats": [
    {
      "id": "chat_todo_progress_before",
      "girlStates": ["emotionless", "observing", "stirring"],
      "requiresTodoTask": true,
      "allowAsPrompt": true,
      "lines": [
        { "speaker": "girl", "mood": "neutral", "text": "선생님, 아까 적어 두신 {task|은/는} 어떻게 되어 가요?" }
      ],
      "choices": [
        { "id": "done", "label": "방금 끝냈어", "suggestedAction": "complete_task",
          "replyLines": [ { "speaker": "girl", "mood": "neutral", "text": "..." } ] },
        { "id": "not_yet", "label": "아직이야", "suggestedAction": null,
          "replyLines": [ { "speaker": "girl", "mood": "neutral", "text": "..." } ] }
      ]
    }
  ],
  "milestones": [
    {
      "id": "focus_1",
      "title": "첫 집중 운행",
      "stampText": "...",
      "episodeBeforeJoy": [ { "speaker": "girl", "mood": "neutral", "text": "..." } ],
      "episode": [ { "speaker": "girl", "mood": "smile", "text": "..." } ]
    }
  ]
}
```
   (예시 문장은 형식 설명용이다. 그대로 쓰지 않아도 된다.)
2. `docs/ai-log/assets/companion-v2-dialogue/notes.md` — 항목마다 한 줄 작성 의도, 자신 없는 곳, 기존 대사와 겹칠까 걱정되는 곳.

## 완료 기준
- `choiceChats` 12개(해금 전 6·해금 후 6, 그중 `requiresTodoTask: true` 6개), `milestones` 14개, 위 조건 1~5를 모두 지킴.
- JSON이 파싱되는지 직접 확인한다(예: `python -c "import json;json.load(open('docs/ai-log/assets/companion-v2-dialogue/dialogue_draft.json',encoding='utf-8'))"`).

## 보고 형식(짧게)
- 결과 한 줄
- 지시문과 다르게 한 것과 이유(없으면 "없음")
- 스스로 내린 결정과 이유
- 확인 못 한 항목은 '불확실'
- 출력 파일 경로 2개
