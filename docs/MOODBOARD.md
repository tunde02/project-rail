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

## 4. 과학자 & 태엽 소녀 캐릭터 시트
- **과학자**: 헝클어진 회색 머리, 이마에 올린 둥근 황동 고글, 기운 자국이 있는 긴 갈색 실험복, 공구 벨트. 무뚝뚝하지만 어딘가 다정한 인상(GDD 5.2).
- **태엽 소녀**: 도자기처럼 매끈한 얼굴, 짧은 흑갈색 단발, 등의 큰 황동 태엽 열쇠, 손목·팔꿈치 관절 이음매, 단순한 원피스와 앞치마. 키는 과학자 어깨 아래.
- **표정 변화**: 아래 줄 왼쪽은 감정이 없는 무표정(빛 없는 회색 눈), 오른쪽은 첫 감정 「기쁨」을 얻은 순간(옅은 미소, 호박색으로 빛나는 눈). 감정이 늘수록 눈빛과 표정 폭이 넓어지는 방향의 기준점이다.

![과학자와 태엽 소녀 캐릭터 시트](./moodboard/char_1_scientist_girl.jpg)

---

## 5. 열차 내부 단면 (구역 상세 뷰 분위기)
- **구성**: 왼쪽부터 공방 칸 → 여관/객차 → 연료실 → 기관실(GDD 4.1의 4구역). 칸마다 실내 조명 색으로 구역을 나눈다: 공방 청록, 객차 호박색, 연료실 붉은 화로빛, 기관실 구리빛.
- **인물**: 과학자는 공방 작업대에, 태엽 소녀는 객차 오른쪽 창가에 앉아 있다.
- **한계(다음 시안에서 보완)**: 벽을 잘라 낸 단면은 공방 칸뿐이고, 객차·연료실은 창 너머로 보이는 수준이다. 열차가 화면에 작게 들어가 감정 조율 장치 같은 세부가 거의 안 보이고, 기관실에는 설정에 없는 기관사가 들어갔다. 구역 상세 뷰(Pan & Zoom)의 기준으로 쓰려면 칸 하나를 화면 가득 채운 단면 시안이 따로 필요하다.

![열차 내부 단면 시안](./moodboard/interior_1_cutaway.jpg)

---

## 추후 추가 예정 시안 (TODO)
- [x] **괴짜 천재 과학자 & 태엽 소녀** 캐릭터 도트 시트 / 포트레이트 (무표정 → 첫 감정 '기쁨' 표정 변화) — 4절
- [x] **열차 내부 구역 상세 뷰 (Pan & Zoom)** 시안 — 기관실, 연료실, 여관, 공방 단면도 — 5절(전체 분위기)
- [ ] **구역별 확대 단면** — 칸 하나를 화면 가득 채운 실제 단면도(벽 제거, 시설 레벨에 따라 늘어나는 설비가 보이게)

---

## 부록: 생성 프롬프트

시안은 Antigravity 워커(`gemini-4-neon-medium`)가 `biome_2_noir.jpg`(픽셀 밀도·선)와 `biome_1_twilight.jpg`(색감)를 레퍼런스 이미지로 첨부해 생성했다.

1. **`docs/moodboard/char_1_scientist_girl.jpg`**
   - `16:9 high-density 16-bit/32-bit steampunk pixel art character design sheet with crisp pixel clusters, matching the pixel density and linework of biome_2_noir.jpg and the warm twilight brass-and-amber palette of biome_1_twilight.jpg. Clean near-solid dark twilight navy-to-deep-purple background (#16182C to #241D35) with subtle warm vignette. Absolutely no text, no letters, no numbers, no labels, no UI elements anywhere. Upper section shows two characters standing on the same horizontal ground line so their height difference is clearly visible (the girl reaches only the scientist's chest height). Upper left: two full-body standing sprites of an eccentric middle-aged male scientist (one front-facing pose, one side-profile pose facing right) with messy unkempt gray hair, round brass goggles resting on his forehead, a long worn brown lab coat with stitched patches, a leather tool belt with wrenches and pouches around his waist, dark boots, and a gruff cynical yet subtly gentle expression. Upper right: two full-body standing sprites of a small clockwork girl (one front-facing pose, one side-profile pose facing left) with a smooth porcelain-like face, short dark-brown bob haircut, a large ornate brass wind-up key protruding from her back (clearly visible in side view and peeking behind her in front view), subtle mechanical ball-joint seams at her wrists and elbows, and a simple muted twilight-toned dress with a light apron and dark shoes. Lower row centered below the full-body sprites: two large square close-up face portraits of the clockwork girl side by side in simple dark brass pixel borders (no text). Lower-left portrait shows her emotionless blank expression with still lips and dim, dull eyes with minimal catchlight. Lower-right portrait shows the exact moment she discovers her first emotion of joy, with a very subtle gentle smile and warm golden-amber light glowing softly in her eyes.`
2. **`docs/moodboard/interior_1_cutaway.jpg`**
   - `16:9 side-view cutaway 16-bit/32-bit high-density steampunk pixel art illustration with crisp pixel clusters, matching the pixel art density, train proportions, and intricate mechanical detail of biome_2_noir.jpg and the warm twilight sky, brass, and amber palette of biome_1_twilight.jpg. Absolutely no text, no letters, no numbers, no UI elements anywhere. A four-car steampunk steam train facing right runs across a stone arched elevated viaduct track spanning the lower quarter of the frame, against a serene twilight sky of deep purple-navy fading into warm sunset peach and drifting clouds, with soft cream steam trailing from the locomotive chimney. The outer side wall of every train car is cleanly cut away in cross-section to reveal detailed, cozy lived-in interiors, with each car lit by a distinct interior light color to clearly separate the four zones. From left to right: Car 1 (far left, Workshop Car) lit by cool teal-cyan and brass task lamps, packed with hanging wrenches, shelves of brass gears, a sturdy wooden workbench, and an ornate glowing brass-and-glass emotion-tuning apparatus; a middle-aged scientist with messy gray hair, brass goggles on his forehead, and a brown lab coat works at the workbench. Car 2 (second from left, Inn and Passenger Car) lit by warm cozy golden-amber hanging gas lamps, featuring wooden paneling, cushioned booth seats, small tables, a few relaxed passengers, and a small clockwork girl with a short dark-brown bob, simple dress with apron, and a tiny brass wind-up key on her back sitting quietly by a window gazing out at the twilight sky. Car 3 (third from left, Fuel Car) lit by intense fiery orange-red embers, showing a dark coal bunker pile, a glowing stoked hearth furnace, riveted fuel tanks, and brass feed pipes. Car 4 (far right, Engine Car / Steam Locomotive) lit by warm copper-gold cab light and boiler glow, showing the cutaway brass-and-iron steam boiler, pressure gauges with needles only (no numbers), throttle levers, valves, and mechanical linkages inside the locomotive cab.`
   - 이 프롬프트로는 "cut away"를 넣어도 칸 대부분이 창 너머 묘사로 나왔다. 확대 단면 시안에서는 칸 하나만, 화면 가득, 앞벽이 없는 인형의 집(dollhouse) 구도로 지시한다.
