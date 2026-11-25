# DesktopRail: Clockwork — 비주얼 무드 보드 (Mood Board)

이 문서는 `DesktopRail: Clockwork` (`project-rail`)의 도트 그래픽 톤, 바이옴 테마, 기차 스킨 및 향후 추가할 캐릭터·열차 내부 뷰 시안을 관리하는 비주얼 레퍼런스 문서입니다.

- **기본 아트 톤**: 16-bit / 32-bit 고밀도 픽셀 아트 (선명한 픽셀 클러스터, 정수 스케일링)
- **기본 바이옴 & 스킨**: **1번 황혼 스팀펑크 (Twilight Cozy)**
- **확장 방향**: 아래 3종을 초기 핵심 바이옴 및 기차 스킨으로 채택하며, 이후 다수의 바이옴으로 지속 확장
- **확장 바이옴 제안**: 유리온실·모래시계 사막·월광 설원·지하 시계도시 4종의 컨셉 시안은 [BIOME_PROPOSALS.md](./BIOME_PROPOSALS.md) 참고

---

## 1. 황혼의 구름 고가선 (기본 테마 / 기본 스킨)
- **팔레트**: 황동 골드, 호박색 가스등, 테라코타, 노을빛 보라·남색 하늘, 부드러운 흰 증기
- **감성**: 따뜻하고 아련한 황혼 스팀펑크 (지브리 / Spiritfarer 여운)

![황혼의 구름 고가선 시안](./moodboard/biome_1_twilight.jpg)

---

## 2. 비 내리는 강철 산업 협곡 (바이옴 & 중장갑 철제 스킨)
- **팔레트**: 짙은 슬레이트 블루, 차콜·강철, 붉은 용광로 불빛, 청록·호박색 가로등, 짙은 안개와 비
- **감성**: 묵직한 빅토리아 산업 느와르 (미스터리와 재건의 무게감)

![강철 산업 협곡 시안](./moodboard/biome_2_noir.jpg)

---

## 3. 창공의 에테르 부유 궤도 (바이옴 & 백은 에테르 스킨)
- **팔레트**: 청명한 하늘색, 하얀 구름, 광택 황동과 백은 차체, 에메랄드·시안 에테르 증기
- **감성**: 밝고 경쾌한 하늘 모험 스팀펑크

![창공의 에테르 궤도 시안](./moodboard/biome_3_aether.jpg)

---

## 4. 과학자 & 태엽 소녀 캐릭터 시트 (v3)
- **과학자**: 20대 초반의 마르고 키 큰 청년. 자연스럽게 내려오는 약간 헝클어진 백발~은발 내림머리, 날카로운 붉은빛 눈, 한쪽 입꼬리를 올린 자신만만한 미소. 소매를 걷은 크림색 실험 가운(약품 얼룩, 주머니의 펜·시험관), 짙은 조끼와 끈 넥타이. 손에는 플라스크나 수첩. "과학이면 뭐든 해낸다"는 천재의 자신감에 시니컬한 말투를 얹은 인물(GDD 5.2).
  - v1→v2→v3 변경 이유: v1은 고글·가죽 코트 때문에 조종사처럼 보였고, v2는 위로 솟구친 삐죽머리·청록 끝머리가 닥터스톤 센쿠와 너무 닮아 v3에서 자연스러운 백발~은발 내림머리로 바꿨다.
- **태엽 소녀**: 도자기처럼 하얗고 갸름한 얼굴, 어깨 아래로 내려오는 애시 블론드 세미롱 머리(정수리 바보털, 사선 앞머리, 왼쪽의 작은 검은 리본), 윗테가 없는 얇은 황동 밑테(언더림) 안경, 옅은 청회색 눈. 등의 큰 황동 태엽 열쇠, 남색 원피스와 선명한 흰 옷깃·크림색 앞치마. 키는 과학자 어깨 아래(비율·반소매 관절 이음매 참고는 `_v3b`·v2 기준).
- **표정 변화**: 왼쪽 초상화는 감정이 없는 무표정(안경 너머 빛 없는 청회색 눈, 일자 입술), 오른쪽은 첫 감정 「기쁨」을 얻은 순간(양쪽 입꼬리가 대칭적으로 올라간 따뜻한 미소, 안경 너머 호박빛으로 빛나는 눈). 감정이 늘수록 눈빛과 표정 폭이 넓어지는 방향의 기준점이다.
- **v3 후보 선정 이유**: 1차(`char_3_scientist_girl.jpg`)·2차(`_v3b`)·3차(`_v3c`) 세 후보 중, v3 인물 외형 요건(과학자 백발 내림머리, 소녀 세미롱·갸름한 하관·윗테 없는 밑테 안경·오른쪽 초상화 양쪽 입꼬리 상승·남색 원피스+흰 옷깃)을 모두 동시에 충족한 `char_3_scientist_girl.jpg`를 채택했다. 다만 1차 시안은 좌측 과학자 풀높이·우측 상단 소녀·우측 하단 초상화로 2단 동일 바닥선 구도가 어긋나고 긴소매로 팔 관절 이음매가 가려진 점(측면 눈은 호박색은 아니나 옅은 녹회색 기운)이 있어, 동일 바닥선 키 차이 비교·관절 이음매 참고용으로 `char_3_scientist_girl_v3b.jpg`(구도·측면 눈 일치, 단 보라회색 원피스·어두운 옷깃·넓은 하관 잔존)를 함께 보관한다.

![과학자와 태엽 소녀 캐릭터 시트 v3](./moodboard/char_3_scientist_girl.jpg)

- 이전 버전(`char_1_scientist_girl.jpg`, `char_2_scientist_girl.jpg`)과 v3 비교 후보(`char_3_scientist_girl_v3b.jpg`, `char_3_scientist_girl_v3c.jpg`)는 참고·비교용으로 남겨 둔다. 5절의 열차 내부 시안들은 v1 인물로 그려져 있어 다음 재생성 때 v3로 맞춘다.

---

## 5. 열차 내부 단면 (구역 상세 뷰 분위기)
- **구성**: 왼쪽부터 공방 칸 → 여관/객차 → 연료실 → 기관실(GDD 4.1의 4구역). 칸마다 실내 조명 색으로 구역을 나눈다: 공방 청록, 객차 호박색, 연료실 붉은 화로빛, 기관실 구리빛.
- **인물**: 과학자는 공방 작업대에, 태엽 소녀는 객차 오른쪽 창가에 앉아 있다.
- **한계(다음 시안에서 보완)**: 벽을 잘라 낸 단면은 공방 칸뿐이고, 객차·연료실은 창 너머로 보이는 수준이다. 열차가 화면에 작게 들어가 감정 조율 장치 같은 세부가 거의 안 보이고, 기관실에는 설정에 없는 기관사가 들어갔다. 구역 상세 뷰(Pan & Zoom)의 기준으로 쓰려면 칸 하나를 화면 가득 채운 단면 시안이 따로 필요하다.

![열차 내부 단면 시안](./moodboard/interior_1_cutaway.jpg)

### 5-1. 구역별 확대 단면 (구역 상세 뷰 기준)
칸 하나를 화면 가득 채우고 앞벽을 통째로 없앤 인형의 집 구도다. 구역 상세 뷰(Pan & Zoom)에서 확대했을 때의 기준 화면으로 쓴다.
- **공방 칸**: 청록 작업등. 왼쪽부터 톱니 깎는 선반 기계와 톱니 선반, 공구 벽과 작업대, 오른쪽 3분의 1에 **감정 조율 장치**(유리 돔 안의 빛나는 심장 모양 코어, 황동 링, 바늘만 있는 다이얼, 감정 재료 서랍장). 과학자가 렌치를 들고 서 있고 태엽 소녀가 의자에 앉아 무표정하게 장치를 바라본다. 감정 해금 장면의 무대가 되는 칸이다.
- **객차 칸**: 호박색 가스등, 마주 보는 칸막이 좌석 3쌍, 짐 선반, 커튼 창. 승객 4명이 졸고, 생각에 잠기고, 책을 읽고, 차를 받는다. 태엽 소녀가 승객에게 차를 건넨다(승무원 생활 애니메이션의 예).
- **차체 색은 칸마다 다르게 둔다** (2026-11-24 결정): 구역마다 차체 겉면의 색·재질을 달리해 바깥에서도 어느 칸이 무슨 구역인지 알 수 있게 한다(예: 객차는 갈색 목재, 공방은 녹청 금속). 스킨은 칸별 색 조합을 통째로 바꾸는 단위다. 위 확대 단면 두 장은 둘 다 회색 강철로 나와 다음 재생성 때 구역별 색으로 맞춘다.

![공방 칸 확대 단면](./moodboard/interior_2_workshop.jpg)

![객차 칸 확대 단면](./moodboard/interior_3_inn.jpg)

---

## 추후 추가 예정 시안 (TODO)
- [x] **괴짜 천재 과학자 & 태엽 소녀** 캐릭터 도트 시트 / 포트레이트 (무표정 → 첫 감정 '기쁨' 표정 변화) — 4절
- [x] **열차 내부 구역 상세 뷰 (Pan & Zoom)** 시안 — 기관실, 연료실, 여관, 공방 단면도 — 5절(전체 분위기)
- [x] **구역별 확대 단면** — 공방·객차 칸 (5-1절)
- [ ] 연료실·기관실 확대 단면, 시설 레벨에 따라 설비가 늘어나는 단계별 비교

---

## 부록: 생성 프롬프트

시안은 Antigravity 워커(`gemini-4-neon-medium`)가 `biome_2_noir.jpg`(픽셀 밀도·선)와 `biome_1_twilight.jpg`(색감)를 레퍼런스 이미지로 첨부해 생성했다.

1. **`docs/moodboard/char_1_scientist_girl.jpg`**
   - `16:9 high-density 16-bit/32-bit steampunk pixel art character design sheet with crisp pixel clusters, matching the pixel density and linework of biome_2_noir.jpg and the warm twilight brass-and-amber palette of biome_1_twilight.jpg. Clean near-solid dark twilight navy-to-deep-purple background (#16182C to #241D35) with subtle warm vignette. Absolutely no text, no letters, no numbers, no labels, no UI elements anywhere. Upper section shows two characters standing on the same horizontal ground line so their height difference is clearly visible (the girl reaches only the scientist's chest height). Upper left: two full-body standing sprites of an eccentric middle-aged male scientist (one front-facing pose, one side-profile pose facing right) with messy unkempt gray hair, round brass goggles resting on his forehead, a long worn brown lab coat with stitched patches, a leather tool belt with wrenches and pouches around his waist, dark boots, and a gruff cynical yet subtly gentle expression. Upper right: two full-body standing sprites of a small clockwork girl (one front-facing pose, one side-profile pose facing left) with a smooth porcelain-like face, short dark-brown bob haircut, a large ornate brass wind-up key protruding from her back (clearly visible in side view and peeking behind her in front view), subtle mechanical ball-joint seams at her wrists and elbows, and a simple muted twilight-toned dress with a light apron and dark shoes. Lower row centered below the full-body sprites: two large square close-up face portraits of the clockwork girl side by side in simple dark brass pixel borders (no text). Lower-left portrait shows her emotionless blank expression with still lips and dim, dull eyes with minimal catchlight. Lower-right portrait shows the exact moment she discovers her first emotion of joy, with a very subtle gentle smile and warm golden-amber light glowing softly in her eyes.`
2. **`docs/moodboard/interior_1_cutaway.jpg`**
   - `16:9 side-view cutaway 16-bit/32-bit high-density steampunk pixel art illustration with crisp pixel clusters, matching the pixel art density, train proportions, and intricate mechanical detail of biome_2_noir.jpg and the warm twilight sky, brass, and amber palette of biome_1_twilight.jpg. Absolutely no text, no letters, no numbers, no UI elements anywhere. A four-car steampunk steam train facing right runs across a stone arched elevated viaduct track spanning the lower quarter of the frame, against a serene twilight sky of deep purple-navy fading into warm sunset peach and drifting clouds, with soft cream steam trailing from the locomotive chimney. The outer side wall of every train car is cleanly cut away in cross-section to reveal detailed, cozy lived-in interiors, with each car lit by a distinct interior light color to clearly separate the four zones. From left to right: Car 1 (far left, Workshop Car) lit by cool teal-cyan and brass task lamps, packed with hanging wrenches, shelves of brass gears, a sturdy wooden workbench, and an ornate glowing brass-and-glass emotion-tuning apparatus; a middle-aged scientist with messy gray hair, brass goggles on his forehead, and a brown lab coat works at the workbench. Car 2 (second from left, Inn and Passenger Car) lit by warm cozy golden-amber hanging gas lamps, featuring wooden paneling, cushioned booth seats, small tables, a few relaxed passengers, and a small clockwork girl with a short dark-brown bob, simple dress with apron, and a tiny brass wind-up key on her back sitting quietly by a window gazing out at the twilight sky. Car 3 (third from left, Fuel Car) lit by intense fiery orange-red embers, showing a dark coal bunker pile, a glowing stoked hearth furnace, riveted fuel tanks, and brass feed pipes. Car 4 (far right, Engine Car / Steam Locomotive) lit by warm copper-gold cab light and boiler glow, showing the cutaway brass-and-iron steam boiler, pressure gauges with needles only (no numbers), throttle levers, valves, and mechanical linkages inside the locomotive cab.`
   - 이 프롬프트로는 "cut away"를 넣어도 칸 대부분이 창 너머 묘사로 나왔다. 확대 단면 시안에서는 칸 하나만, 화면 가득, 앞벽이 없는 인형의 집(dollhouse) 구도로 지시한다.
3. **`docs/moodboard/interior_2_workshop.jpg`**, **`docs/moodboard/interior_3_inn.jpg`**
   - 레퍼런스: `biome_2_noir.jpg`, `char_1_scientist_girl.jpg`, `interior_1_cutaway.jpg`(생성 도구가 한 번에 3장까지만 받아 `biome_1_twilight.jpg`는 빼고 프롬프트로 색감을 지시).
   - 구도 지시의 핵심: `A single ... train car fills 88% to 92% of the frame width ... shown in full open dollhouse cross-section with the entire front wall completely removed so the whole interior is completely unobstructed from floor to ceiling and wall to wall. The cut-open cross-section thickness of the riveted roof, ... floor, and left and right end walls clearly frames the open room.` 이렇게 칸 하나만 화면 가득 지시하면 단면이 제대로 나온다.
   - 공방 칸 소품: `Occupying the right one-third of the car interior as the large focal centerpiece is an ornate steampunk Emotion-Tuning Apparatus: a tall clear glass dome containing a small softly glowing heart-shaped core, encircled by concentric brass rings, slender curving glass and copper tubes, blank analog gauges with needles only (absolutely no numbers or markings), and a cabinet of small neatly arranged drawers for emotion materials beneath it.`
   - 전체 프롬프트는 길어서 핵심 문단만 남겼다. 재생성할 때는 위 두 문단과 5-1절 묘사를 합쳐 쓴다.
4. **`docs/moodboard/char_2_scientist_girl.jpg`** (캐릭터 시트 v2)
   - 레퍼런스: `biome_2_noir.jpg`, `biome_1_twilight.jpg`, `char_1_scientist_girl.jpg`(시트 구성·배치만). 태엽 소녀의 헤어스타일은 사용자가 준 참고 그림의 특징을 글로만 옮겼고, 그림 자체는 넣지 않았다.
   - 과학자 지시의 핵심: `Early 20s young man, tall and lean build ... Wildly spiky hair shooting upward in jagged tufts, faded ash-grey transitioning to pale muted teal-green at the tips ... Sharp reddish-crimson eyes ... confident, slightly cocky one-sided smirk ... Cream-white lab coat with sleeves rolled up ... dark vest, collared shirt, and a loose ribbon string tie ... Strictly NO goggles ..., NO brown leather coat, NO aviator gear`
   - 태엽 소녀 지시의 핵심: `Chin-length layered bob in faded ash-blonde, with lightly flicked-out natural ends, a few stray wisps, a single short ahoge cowlick ..., and diagonal side-swept bangs slightly grazing over her eyes. A small black ribbon ... on the left side of her hair ... Thin round brass-rimmed glasses over pale blue-grey eyes.`
5. **`docs/moodboard/char_3_scientist_girl.jpg`** (캐릭터 시트 v3 — 2026-11-25 생성·채택, 비교 후보 `_v3b`·`_v3c` 보관)
   - 레퍼런스(최대 3장): `biome_2_noir.jpg`(픽셀 밀도·선), `biome_1_twilight.jpg`(황혼 황동·호박색 색감), `char_2_scientist_girl.jpg`(시트 구도·의상 톤만 참고, 머리·안경·하관·미소는 아래 프롬프트로 전면 교체).
   - 생성 프롬프트 (1차·채택본 `char_3_scientist_girl.jpg`에 그대로 사용):
     `16:9 high-density 16-bit/32-bit steampunk pixel art character design sheet with crisp pixel clusters, matching the pixel density and linework of biome_2_noir.jpg and the warm twilight brass-and-amber palette of biome_1_twilight.jpg. Clean near-solid dark twilight navy-to-deep-purple background (#16182C to #241D35) with subtle warm vignette. Absolutely no text, no letters, no numbers, no labels, no UI elements anywhere. Upper row shows four full-body standing sprites on the exact same horizontal ground line (the clockwork girl reaches below the scientist's shoulder). Upper left: two full-body standing sprites of an early-20s tall lean eccentric genius male scientist (front-facing holding a glass flask with amber liquid; right-facing side-profile writing in a small notebook) with natural downward-falling slightly messy pure silver-white hair (medium bangs falling gently over his forehead and hair resting softly around his ears and nape; strictly NO upward spiky hair, NO green or teal tips), sharp reddish-crimson eyes, confident one-sided smirk, cream-white lab coat with rolled-up sleeves and subtle stains, pens/test tube in pockets, dark vest, collared shirt, loose ribbon string tie, dark trousers and boots (strictly NO goggles or aviator gear). Upper right: two full-body standing sprites of a small delicate porcelain-skinned clockwork girl (front-facing; left-facing side-profile) with a slender dainty jawline and small chin, longer semi-long layered faded ash-blonde hair reaching past her shoulders to upper chest with diagonal side-swept bangs, tiny single ahoge cowlick, and a small black ribbon on her left side; thin brass under-rim (bottom half-rim) glasses with NO upper/top rim drawn above the eyes; dark navy-blue dress with crisp white collar, light cream apron, dark shoes, large ornate brass wind-up key protruding from her back, subtle wrist/elbow joint seams; dim emotionless pale blue-grey eyes in BOTH front and side-profile sprites (never amber in side-profile). Lower row centered below the sprites: two large square close-up face portraits of the clockwork girl side by side in thin dark brass pixel borders, both showing her longer shoulder-to-chest faded ash-blonde hair, slender pretty jawline and small chin, small black ribbon on her left side, thin brass under-rim glasses with NO top rim line above the lenses, and dark navy-blue dress with crisp white collar peeking at the bottom edge. Lower-left portrait shows her blank emotionless expression with still straight lips and dim dull pale blue-grey eyes with minimal catchlight. Lower-right portrait shows her first emotion of joy with a genuine gentle warm smile where BOTH left and right corners of her mouth clearly curve upward symmetrically (strictly never downturned on the right side), slightly warm cheeks, and eyes softly glowing warm golden-amber with bright catchlights.`
   - 재시도 기록: 1차 시안에서 2단 동일 바닥선 구도가 어긋나 2단 구도 지시를 보강한 `_v3b`(구도·측면 눈 일치, 단 v2의 보라회색 원피스·넓은 하관 잔존)와 의상·하관 지시를 추가 보강한 `_v3c`(남색 원피스·흰 옷깃 일치, 단 초상화 풀림 안경·과학자 측면 삐죽머리·소녀 측면 호박색 눈으로 퇴행)를 추가 생성했으나, 인물 외형 요건 충족도가 가장 높은 1차 시안(`char_3_scientist_girl.jpg`)을 최종 채택했다.
