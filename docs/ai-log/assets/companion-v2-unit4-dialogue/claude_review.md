# 교차 검토 19회차: 동반자 v2 단위 ④ 신규 엽서 5종 메타 · 첫 목격 관찰 대화 9종

- 검토자: Claude Opus 5.5 (Orca 워커, 읽기 전용)
- 검토일: 2026-12-09

## 1. 요약

- **검토 대상**: `docs/ai-log/assets/companion-v2-unit4-dialogue/sighting_draft.json`
  - `newPostcards` 5종(`title`·`summary`·`unlockHint`·`girlComment`·`girlNote`·`conditions`)
  - `scripts` 9종 × 4줄 = 36줄(기존 4종 + 신규 5종)
- **기준 파일**: `docs/COMPANION_V2_TECH.md`(1.2·1.4·3.1~3.4·7.2절), `docs/GDD.md`(5.3절), `src/DesktopRail.Core/Companion/PostcardCatalog.cs`, `src/DesktopRail.Core/Companion/MusicBoxCatalog.cs`, `game/data/milestones.json`, `game/data/girl_chat.json`, `game/data/story_ch0.json`
- **심각도별 건수**: 높음 **0** / 중간 **5** / 낮음 **8** (총 13건)
- **한 줄 결론**: 조건(`conditions`)·스키마·길이·화자·말투·금지 감정어는 전부 통과. 고칠 것은 (1) 기상 2종 허용 항목에서 한쪽 기상만 단정한 대사 1줄, (2) 심야 특급 도장 색 오기, (3) 도감 상세에서 `GirlNote`와 관찰 기록이 한 화면에 이어 붙는데 같은 문장이 두 번 나오는 중복, (4) 기존 엽서 `GirlNote`·`GirlComment`와 수사가 겹치는 곳이다.

### 기계 측정 결과

| 항목 | 결과 |
|---|---|
| `scripts` 9종 줄 수 | 전부 4줄 (3~5줄 계약 통과) |
| 각 줄 `text` 길이 | 최대 52자(`obs_express_pass_midnight` 4줄째). 전부 55자 이하. 단위 ④ 워커가 붙일 `[초안] `(5자)을 더해도 최대 57자로 58자 이내 |
| `speaker`/`mood` | `girl`=`smile`/`neutral`, `scientist`=`warm`/`cynical`만 사용. 위반 0 |
| 미해금 감정명(`호기심`·`즐거움`·`슬픔`·`분노`·`두려움`·`사랑`) | `scripts`·`summary`·`girlComment`·`girlNote` 전체에서 0건 |
| `newPostcards` 길이 | `title` 10~12자, `summary` 47~53자, `unlockHint` 32~44자, `girlComment` 41~45자, `girlNote` 73~81자. 기존 `PostcardCatalog.cs` 4종(요약 40~50자대, 메모 60~80자대)과 같은 규모 |
| `conditions` ↔ 3.2절 표 | 5종 전부 `phases`·`weathers`·`requiredTrackId` 정확히 일치(`COMPANION_V2_TECH.md:170-174`) |

## 2. 지적 목록

### #1 — 중간 — 기상 2종 허용인데 「안개」만 단정
- **위치**: `scripts` › `obs_express_pass_midnight` › 4줄째 (`sighting_draft.json:156`) "밤안개 속에서 헛것을 본 건 아닐 테지. …"
- **근거**: `COMPANION_V2_TECH.md:173` — `postcard_express_pass_midnight`은 `Night` + `GoldenSteamMist` **또는** `LightRain`. `src/DesktopRail.Core/Companion/WeatherTunerCatalog.cs:32` — `LightRain`의 표시명은 「가랑비」.
- **문제**: 가랑비 밤에 발동하면 화면에 안개가 없는데 과학자가 "밤안개 속"이라고 말한다. 같은 항목의 `summary`("촉촉한 대기")와 3줄째("촉촉한 밤공기")는 두 기상 모두에 맞게 잘 썼는데 이 줄만 한쪽으로 기울었다.
- **수정 제안**: "궂은 밤공기 탓에 헛것을 본 건 아닐 테지. 기록해 두면 나중에 좋은 이야깃거리가 되겠군." (50자)

### #2 — 중간 — 심야 특급 차체를 「은빛 도장」이라고 오기
- **위치**: `scripts` › `obs_express_pass_midnight` › 2줄째 (`sighting_draft.json:154`) "차체도 은빛 도장에 창문 불빛까지 창백한 청록색이었어."
- **근거**: `docs/ai-log/assets/companion-v2-unit4/worker_spec.md:112-113` — `express_loco_midnight`/`express_coach_midnight`은 차체 `palette`가 **깊은 밤 남보라**, 은빛은 기존 황동 띠 자리(`brass`)와 바퀴·강철부(`wheel`/`steel`)에만 쓴다. 원본 `tools/pixelfx/fx/rail/express-loco.js:8`도 "navy and brass casing"(남색 차체 + 황동 띠).
- **문제**: 실제 캡처에서는 짙은 남보라 차체에 은빛 띠가 둘러진 열차가 지나가는데, 대사는 차체 전체가 은빛이라고 말한다. 기존 `obs_express_pass` 2줄째("유선형 덮개에 황동 띠를 둘렀더군")가 렌더와 정확히 맞는 것과 대비된다.
- **수정 제안**(#3의 「시간표」 중복도 함께 피하는 안): "그 편성, 시간표엔 없을 텐데. 남보라 차체에 은빛 띠, 창문 불빛까지 창백한 청록색이었어." (51자)

### #3 — 중간 — 심야 특급 `girlNote`가 관찰 대화와 두 번 겹침
- **위치**: `newPostcards` › `postcard_express_pass_midnight` › `girlNote` (`sighting_draft.json:49`) ↔ `obs_express_pass_midnight` 2줄째·3줄째 (`:154-155`)
- **근거**: `game/ui/CodexTab.cs:595-596` — 수집 엽서 상세는 `Summary`·`GirlNote`를 표시하고, `worker_spec.md:167` — 단위 ④에서 `GirlNote` 바로 뒤에 `[첫 목격 관찰 기록]` 대사 줄을 이어 붙인다.
- **문제**: 메모의 "시간표에도 없는 심야 특급이라니"가 2줄째 "심야 시간표에 없는 편성인데"와, 메모의 "전설 속 열차를 만난 기분"이 3줄째 "꼭 전설 속 심야 특급 같았어요"와 겹친다. 도감 한 화면 안에서 같은 말을 두 번 읽게 된다.
- **수정 제안**(`girlNote` 쪽을 바꾸는 안): "맞은편 창마다 청록빛이 희미하게 번져서, 잠깐 꿈속 열차를 본 줄 알았어요. 밤공기에 남은 은은한 푸른 증기가 오래 기억에 남을 것 같아요." (78자)

### #4 — 중간 — 에테르 불꽃 `girlNote` 끝 문장이 기존 비행선 메모를 그대로 따라 씀
- **위치**: `newPostcards` › `postcard_clocktower_fireworks_ether` › `girlNote` (`sighting_draft.json:36`) "선생님도 도면을 덮어 두고 한참 창밖을 바라보셨답니다."
- **근거**: `src/DesktopRail.Core/Companion/PostcardCatalog.cs:34` — `postcard_airship_fleet` `GirlNote` "선생님도 찻잔을 내려놓고 한참 올려다보셨답니다."
- **문제**: "선생님도 ~을 (내려놓고/덮어 두고) 한참 (올려다/바라)보셨답니다" 틀이 같다. 도감에서 두 장을 연달아 넘기면 바로 보인다(9종 중 2종이 같은 마무리).
- **수정 제안**: "「별밤의 선로」가 잔잔히 흐르는 밤에 별똥별과 에테르 불꽃이 함께 빛났어요. 오르골 태엽이 다 풀릴 때까지 둘 다 말없이 창밖만 보았답니다." (78자)

### #5 — 중간 — 기존 시계탑 불꽃 관찰 대화가 `GirlComment` 비유를 그대로 반복 + 황혼에 「어두운 하늘」 단정
- **위치**: `scripts` › `obs_clocktower_fireworks` › 3줄째 (`sighting_draft.json:100`) "소리 대신 어두운 하늘에 별이 한꺼번에 피어났다 지는 것 같아서 더 신기해요."
- **근거**: `PostcardCatalog.cs:51` — `GirlComment` "밤하늘에 작은 별들이 한꺼번에 피어난 것 같아요." / `PostcardCatalog.cs:54` — `AllowedPhases`는 `Twilight`, `Night`.
- **문제**: (1) "별이 한꺼번에 피어났다"가 `GirlComment` 비유와 거의 같은 문장이다. 같은 엽서를 다시 클릭하면 `GirlComment`가 나오므로(`game/Main.Input.cs:83-92`) 처음 본 대사와 재클릭 대사가 같은 말이 된다. (2) 황혼에 발동하면 하늘이 아직 노을빛인데 "어두운 하늘"이라고 단정한다.
- **수정 제안**: "소리 없이 빛만 번졌다 사라지니까, 창밖에 커다란 그림책이 한 장씩 넘어가는 것 같아요." (49자)

### #6 — 낮음 — 주행 중이라고 전제한 마무리 대사 (정차·연료 정지 중에도 발동 가능)
- **위치**: `obs_ether_aurora` 4줄째 (`sighting_draft.json:167`) "이런 하늘 아래를 달릴 수 있다면 밤샘 작업도 나쁘지 않겠어." / `obs_express_pass` 4줄째 (`:112`) "자, 우리도 페이스를 유지하자고."
- **근거**: `src/DesktopRail.Core/Companion/RareSightingDirector.cs:55-61` — `Update` 차단 조건은 해금·자리 비움·차고·축소·컷신·말풍선·뷰 노출뿐이고 주행 상태 조건이 없다. 정차(`docked`/`staying`)·연료 정지(`stalled`) 중에도 풍경이 나온다.
- **문제**: 오로라 줄은 지금 그 하늘 아래 있는데 "달릴 수 있다면"이라는 가정법이라 어색하고, 두 줄 모두 정차 중이면 상황과 어긋난다.
- **수정 제안**: 오로라 "이런 하늘이라면 밤샘 작업도 나쁘지 않군. 눈에 잘 담아 둬." (34자) / 급행 "이 넓은 선로 위에 우리만 있는 건 아니라는 증거지. 자, 우리도 우리 길을 가자고." (47자)

### #7 — 낮음 — 에테르 불꽃이 「오래 남는다」는 설명이 렌더와 다름
- **위치**: `obs_clocktower_fireworks_ether` 2줄째 (`sighting_draft.json:143`) "빛깔이 성운처럼 오래 남는 게 특징이지."
- **근거**: `worker_spec.md:110-111` — `firework_ether_a`/`_b`는 기존 `explosions/firework-burst`에 `palette`/`core`/`seed`만 바꾼 변종이라 잔광 시간은 기존 불꽃과 같다.
- **문제**: 플레이어가 화면에서 확인할 수 없는 특성을 과학자가 단정한다.
- **수정 제안**: "보통 화약이 아니야. 에테르 결정을 섞었군. 그래서 빛깔이 성운처럼 번지는 거지." (45자)

### #8 — 낮음 — 황금 축전 비행선 대사의 반복·어색한 표현
- **위치**: `obs_airship_fleet_gold` 1줄째·3줄째·4줄째 (`sighting_draft.json:120`, `:122`, `:123`)
- **근거**: `tools/pixelfx/fx/rail/airship.js:9` — 비행선은 수평으로 순항한다("cruising right"). `sighting_draft.json:10` `girlNote` "평소 보던 황동 비행선보다 훨씬 찬란한 금빛 편대".
- **문제**:
  - 1줄째: "금빛으로 물든 … 온몸이 황금빛인"으로 금빛이 두 번 나오고, 옆으로 지나가는 편대를 "떠올랐어요"라고 한다.
  - 3줄째: "의장용 **황동** 도금" — 메모가 평소의 황동 비행선과 금빛 편대를 대비시키는데, 과학자가 다시 황동이라고 말해 대비가 흐려진다.
  - 4줄째: "오늘 엽서첩에서 가장 화려한 한 장" — 「오늘 엽서첩에서」 조합이 어색하다.
- **수정 제안**: 1줄째 "선생님! 황혼 하늘을 가로질러 온몸이 금빛인 축전 비행선 편대가 지나가요!" (41자) / 3줄째 "기낭을 통째로 금박으로 입히고 축전 깃발까지 달았군. 이런 황혼에 마주치다니 운이 좋아." (49자) / 4줄째 "오르골 선율까지 딱 맞아떨어졌어. 엽서첩에서 제일 화려한 한 장이 되겠군." (41자)

### #9 — 낮음 — 서리날개 백조: 창문 개폐 전제·요약 조사·문장 중복
- **위치**: `postcard_sunset_birds_frost` `summary`(`:20`), `girlComment`(`:22`), `girlNote`(`:23`) / `obs_sunset_birds_frost` 1줄째(`:131`), 4줄째(`:134`)
- **근거**: 같은 항목 내부 비교, `CodexTab.cs:595-596`·`worker_spec.md:167`(요약·메모·관찰 기록 동시 표시).
- **문제**:
  - 4줄째 "창문 틈으로 찬 바람 들어오겠다. ……보고 닫지"는 누가 창을 열었다는 말 없이 창이 열려 있다고 전제한다. 메모의 "창문에 성에가 맺힐 뻔했지만"(닫힌 창)과도 엇갈린다.
  - `summary` "서리눈이 흩날리는 **하늘 사이로**" — 「사이로」는 여럿인 대상에 붙어야 자연스럽다.
  - 1줄째 "깃털 끝이 얼음처럼 빛나요"와 `girlComment` "깃털 끝이 얼음 결정처럼 반짝여요"가 거의 같다(재클릭 시 같은 말).
- **수정 제안**: `summary` "은빛 서리눈이 흩날리는 가운데 서리빛 깃털을 지닌 백조 무리가 V자 대열로 날아갔습니다." (49자) / 1줄째 "은빛 서리눈 사이로 하얀 날개를 펼친 백조 무리가 지나가요! 꼭 눈보라를 타고 온 손님 같아요." (53자) / 4줄째 "찬 기운이 차창까지 스며드는군. ……다 지나갈 때까지만 보고 객실 온기 좀 올려 두지." (48자)

### #10 — 낮음 — `unlockHint` 3종의 동사 호응
- **위치**: `postcard_airship_fleet_gold` `unlockHint`(`:8`), `postcard_express_pass_midnight` `unlockHint`(`:47`), `postcard_ether_aurora` `unlockHint`(`:60`)
- **근거**: `WeatherTunerCatalog.cs:32·34`, `worker_spec.md:123-125` — 표시명 「가랑비」·「별똥별」·「여우비」·「황금 증기 안개」·「은빛 서리눈」(단서 단어 선택 자체는 정확함).
- **문제**: "**여우비**나 황금 증기 안개가 **감돌고**"(여우비가 감돌다), "**가랑비**나 황금 증기 안개가 **낀**"(가랑비가 끼다), "은빛 **서리눈**이나 별똥별이 **흐르는**"(서리눈이 흐르다) — 「A나 B가 + 동사」에서 동사가 B에만 맞는다.
- **수정 제안**: "황혼에 여우비가 내리거나 황금 증기 안개가 감돌고, 「황혼의 왈츠」가 흐를 때 나타납니다." (50자) / "깊은 밤, 가랑비가 내리거나 황금 증기 안개가 낀 맞은편 선로를 스쳐 지나갑니다." (45자) / "은빛 서리눈이 내리거나 별똥별이 흐르는 깊은 밤하늘에 펼쳐집니다." (36자)

### #11 — 낮음 — 심야 특급 `girlComment` 첫머리가 기존 급행과 같은 틀
- **위치**: `postcard_express_pass_midnight` › `girlComment` (`sighting_draft.json:48`) "어머, 푸른 등불을 켠 심야 특급이 스쳐 갔어요! …"
- **근거**: `PostcardCatalog.cs:60` — `postcard_express_pass` `GirlComment` "어머, 방금 맞은편 선로로 특급열차가 스쳐 갔어요! …"
- **문제**: "어머, … 특급(열차)이 스쳐 갔어요!" 틀이 같아 변종임이 덜 드러난다.
- **수정 제안**: "푸른 등불을 켠 심야 특급이 소리 없이 지나갔어요! 창문 불빛까지 청록빛이었어요." (45자)

### #12 — 낮음 — 기존 비행선 관찰 대화 1줄째가 `Summary`와 거의 같은 문장
- **위치**: `obs_airship_fleet` 1줄째 (`sighting_draft.json:76`) "… 붉은 깃발을 단 황동 비행선 세 척이 V자로 지나가요."
- **근거**: `PostcardCatalog.cs:31` — `Summary` "붉은 깃발을 매단 황동 비행선 세 척이 V자 대형으로 …"
- **문제**: 도감 상세에서 요약과 관찰 기록 첫 줄이 같은 정보를 같은 어순으로 반복한다(크게 거슬리진 않음).
- **수정 제안**: "선생님, 잠깐 고개 들어 보세요! 깃발 단 비행선 세 척이 나란히 떠 가요."(42자) 정도로 줄여 요약과 겹치는 수식(황동·V자)을 덜어 낸다.

### #13 — 낮음(참고, 검토 범위 밖 기존 문구) — 기존 급행 엽서 `Summary`의 차체 색이 렌더·관찰 대화와 다름
- **위치**: `PostcardCatalog.cs:58` `Summary` "황동빛 특급열차" ↔ `obs_express_pass` 1줄째 (`sighting_draft.json:109`) "남색 특급열차"
- **근거**: `express-loco.js:8`·`tools/pixelfx/fx/rail/express-coach.js:8` — 차체는 남색(navy), 황동은 띠.
- **문제**: 관찰 대화는 렌더와 맞지만, 단위 ④부터 같은 도감 화면에 기존 `Summary`와 나란히 보이므로 "황동빛"과 "남색"이 부딪친다.
- **수정 제안**: 관찰 대화는 그대로 두고, 메인 에이전트가 기존 `Summary`를 "남색 차체에 황동 띠를 두른 특급열차" 쪽으로 손볼지 판단한다(오너 확정 문구라면 그대로 두고 이 항목은 무시).

## 3. 문제없는 항목 · 긍정적 확인 사항

- **조건 정합**: 신규 5종 `conditions`가 3.2절 표와 정확히 일치한다. `requiredTrackId`가 없는 3종은 `null`로 명시돼 있다.
- **복합 조건 대사 처리**: 기상이 2종 허용인 `obs_airship_fleet_gold`·`obs_ether_aurora`는 대사에서 기상을 아예 언급하지 않고, `summary`도 "황혼의 금빛 대기"·"차가운 밤하늘"처럼 두 기상에 다 맞게 썼다. 시간대가 2종인 `postcard_sunset_birds_frost`·`obs_sunset_birds_frost`·`obs_sunset_birds`도 아침/황혼을 단정하지 않는다(#1만 예외).
- **오르골 제목**: 「황혼의 왈츠」·「별밤의 선로」 표기가 `MusicBoxCatalog.cs`의 `Title`과 정확히 같다. 오르골이 필요 없는 항목에는 오르골 언급이 없다.
- **기상 표시명**: 단서에 쓴 「여우비」·「황금 증기 안개」·「은빛 서리눈」·「가랑비」·「별똥별」이 조율기 표시명과 일치해 플레이어가 조율기에서 그대로 찾을 수 있다.
- **렌더와 맞는 묘사**: 금빛 비행선의 축전 깃발·흔들리는 등불(`airship.js:9` bunting·swaying lanterns), 철새 V자 대열(`sunset-bird.js` 주석 "V자 편대로 15마리쯤"), 오로라 초록·보라(`worker_spec.md:103` 에메랄드·시안→자수정 보라), 심야 특급 청록 창문·푸른 증기(`worker_spec.md:112` `warm`·`smoke`), 기존 급행 객차 창문의 승객(`express-coach.js:8` "warm windows with passengers")이 모두 맞다.
- **원경 무음 설정**: `obs_clocktower_fireworks` 2줄째 "거리가 꽤 돼서 폭음은 안 들리는군"이 기존 `GirlNote`(`PostcardCatalog.cs:52` "소리까지는 안 들렸지만")와 맞고, 에테르 불꽃 대사에도 폭음 묘사가 없다.
- **구간·지명**: 신규 문구와 관찰 대화 36줄 어디에도 0구간 고유 지명(「고가선」·「구름 고가선」)이나 특정 승무원·승객 이름이 없어 1~6구간에서도 그대로 재생할 수 있다.
- **해금 순서·말투**: 희귀 풍경은 `IsCompanionUnlocked` 이후에만 나오므로(`game/Main.cs:344`, 1.2절 표) 「기쁨」 이후 말투가 맞다. 소녀 18줄은 전부 존댓말, 과학자 18줄은 전부 반말이며 `girl_chat.json`의 `joy_unlocked` 항목(「……」 머뭇거림, "~군", "~지")과 결이 같다. 과학자가 자기 열차·공방을 남 일처럼 말하는 줄은 없다.
- **좋은 연결**: `obs_airship_fleet` 4줄째 "……찻잔은 다 식었군"은 기존 `GirlNote`의 "찻잔을 내려놓고"를 과학자 쪽에서 받아 주는 호응이라 도감에서 함께 읽을 때 효과가 좋다. `obs_express_pass_midnight` 1줄째만 `neutral`로 둔 것도 「유령 특급」 분위기에 맞는 선택이다.
- **마일스톤과의 관계**: `postcards_4`·`postcards_all` 에피소드(엽서첩·아홉 칸·별똥별 밤)와 문장 단위로 겹치는 곳은 없다.

## 4. 추가로 읽은 파일 (기준 파일 7개 외)

지시서의 「최대 5개」를 넘겼다. 렌더링 스펙·발동 조건·도감 표시 방식을 확인하려면 필요했으며, 1~3번 외에는 검색 결과의 몇 줄만 봤다.

1. `docs/ai-log/assets/companion-v2-unit4/worker_spec.md` — 변종 팔레트(108~113줄), 조율기 표시명(123~125줄), 관찰 대화 재생·도감 표시(161~167줄)
2. `tools/pixelfx/fx/rail/express-loco.js` — 진행 방향·차체 색·전조등(1~40줄)
3. `game/Main.cs` — 희귀 풍경 해금 게이트(335~349줄)
4. `game/Main.Input.cs` — 수집·재클릭 시 `GirlComment` 표시(80~99줄)
5. `src/DesktopRail.Core/Companion/RareSightingDirector.cs` — `Update` 인자(검색만)
6. `tools/pixelfx/fx/rail/express-coach.js`, `tools/pixelfx/fx/rail/airship.js`, `tools/pixelfx/fx/rail/sunset-bird.js` — 머리 주석·`desc`(검색만)
7. `tools/pixelfx/fx.mjs` — 기존 `SHEETS` 표(검색만, 변종은 아직 없음)
8. `src/DesktopRail.Core/Companion/WeatherTunerCatalog.cs` — 기상 표시명(검색만)
9. `game/ui/CodexTab.cs` — 엽서 상세의 `Summary`·`GirlNote` 표시(검색만)
