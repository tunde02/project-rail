# 객실 내부 아트 생성 프롬프트 가이드 (Nano Banana 3)

`DesktopRail: Clockwork`의 4개 구역(공방 · 여관/객차 · 연료실 · 기관실) **확대 단면 / 인터랙티브 내부 뷰** 아트를 **Nano Banana 3**에서 생성하기 위한 프롬프트 모음입니다.

---

## 1. 공통 규칙 · 레퍼런스 첨부 방법

- **해상도 / 비율**: `16:9` (가로로 긴 객차 1칸이 화면 폭의 88~92%를 채우는 인형의 집(dollhouse) 정면 단면 구도)
- **화풍 기준**:
  - 픽셀 밀도·선: `docs/moodboard/biome_2_noir.jpg` (고밀도 16-bit/32-bit 스팀펑크 픽셀 아트, 선명한 1px 외곽선)
  - 캐릭터 v3 확정본: `docs/moodboard/char_3_fullbody_v3j.jpg` (은발 내림머리 과학자 + 밑테 안경·재빛 금발 반묶음·남색 원피스·크림 앞치마·등 태엽 소녀)
  - 기존 단면 구도 참고(선택): `docs/moodboard/interior_2_workshop.jpg` / `docs/moodboard/interior_3_inn.jpg`
- **구역별 차체 외벽 색 · 실내 조명** (`game/ZonePresentation.cs` 기준 — 구역마다 겉면 색을 달리해 바깥에서도 구분):
  | 구역 | 외벽 차체 색 | 지붕 색 | 실내 주 조명 |
  |---|---|---|---|
  | **공방 (Workshop)** | 녹청 금속 (`#2E6B6B`) | 짙은 청록 (`#214047`) | 차가운 청록 작업등 (`#59E6E0`) + 황동빛 |
  | **여관/객차 (Inn)** | 따뜻한 갈색 목재 (`#7D4533`) | 짙은 적갈색 (`#472B29`) | 따뜻한 호박색 가스등 (`#FAC25C`) |
  | **연료실 (Fuel)** | 검붉은 철판 (`#59332B`) | 짙은 철회색 (`#332426`) | 강렬한 주황-붉은 화로빛 (`#FA6B2E`) |
  | **기관실 (Engine)** | 짙은 강철 청회색 (`#404554`) | 어두운 철회색 (`#26242E`) | 따뜻한 구리-금빛 보일러등 (`#E09E4D`) |
- **중요 금지 사항**: 텍스트·숫자·라벨·UI 요소 금지, 계기판은 바늘만(숫자 없음), 기관실에 설정상 존재하지 않는 기관사 금지.
- **인터랙티브 내부 뷰 팁**:
  - 먼저 아래 **배경 전용(인물 제외) 버전** 또는 **인물 포함 기준 시안**을 생성한 뒤,
  - 클릭·호버 하이라이트 대상(감정 조율 장치, 태엽 소녀, 과학자 등)을 별도 오브젝트로 분리하려면 각 프롬프트 하단의 *배경 전용 변형 문구*를 붙여 생성하세요.

---

## 2. 공방 칸 (Workshop Car)

### 첨부 레퍼런스 (최대 3장)
1. `docs/moodboard/biome_2_noir.jpg` (픽셀 밀도·선·기계 디테일)
2. `docs/moodboard/char_3_fullbody_v3j.jpg` (과학자 & 태엽 소녀 v3 외형·키 비율)
3. `docs/moodboard/interior_2_workshop.jpg` (단면 구도·감정 조율 장치 참고, 단 회색 외벽은 녹청 금속으로 교체)

### 프롬프트 (복사해서 사용)
```text
16:9 high-density 16-bit/32-bit steampunk pixel art side-view cutaway illustration with crisp pixel clusters and sharp 1-pixel outlines, matching the pixel density and linework of biome_2_noir.jpg. Absolutely NO text, NO letters, NO numbers, NO labels, and NO UI elements anywhere.

COMPOSITION & SHELL: A single steampunk Workshop train car fills 88% to 92% of the frame width, resting on a dark stone viaduct rail at the very bottom against a serene twilight sky (deep purple-navy fading to warm sunset peach at the horizon). Shown in full open dollhouse cross-section with the entire front wall completely removed so the whole interior is unobstructed from floor to ceiling and wall to wall. The cut-open cross-section thickness of the dark riveted teal-slate roof (#214047), exterior weathered verdigris teal-green metal body panels (#2E6B6B) with warm brass rivets and trim, wooden floor, and left and right end walls clearly frames the open room.

LIGHTING & ATMOSPHERE: Lit primarily by cool glowing teal-cyan task lamps (#59E6E0) hanging from the ceiling and warm brass reflections, contrasting subtly with the dark twilight sky visible through small arched back windows.

INTERIOR PROPS (left to right):
- Left third: A brass gear-cutting lathe machine, tiered wooden shelves neatly stocked with gleaming brass gears, springs, blueprints (blank diagrams only, no text), and hanging wrenches on a pegboard wall.
- Center: A sturdy cluttered wooden workbench with small glass vials, tweezers, a brass desk lamp, and loose clockwork parts.
- Right third (focal centerpiece): An ornate steampunk Emotion-Tuning Apparatus — a tall clear glass dome containing a softly glowing crystalline heart-shaped core, encircled by concentric brass rings, slender curving copper and glass tubes, analog pressure dials with needles only (strictly NO numbers), and a tidy wooden cabinet of small labeled-free drawers for emotion materials beneath it.

CHARACTERS (match char_3_fullbody_v3j.jpg faithfully in design, pixel density, and height ratio where the girl reaches the scientist's mid-chest):
- By the workbench: The tall lean early-20s male scientist with messy downward-falling pure silver-white hair, crimson eyes, confident slight smirk, rolled-up cream-white lab coat over a dark vest and loose string tie, holding a small brass wrench while inspecting a gear.
- Seated on a wooden stool facing the Emotion-Tuning Apparatus: The petite clockwork girl with semi-long faded ash-blonde hair (tiny ahoge cowlick, small black ribbon at the back), thin brass under-rim glasses with NO top rim, pale porcelain skin, dim neutral grey eyes, blank expression, dark navy knee-length dress with crisp white collar and cream apron, and a brass wind-up key protruding from her back, quietly observing the glowing core.
```

> **배경 전용(인물 제외) 변형**: 마지막 `CHARACTERS` 문단을 지우고 `No characters or people inside the room; keep the workbench stool empty so interactive character sprites can be layered separately in-engine.`로 교체하세요.

---

## 3. 여관 / 객차 칸 (Inn & Passenger Car)

### 첨부 레퍼런스 (최대 3장)
1. `docs/moodboard/biome_2_noir.jpg` (픽셀 밀도·선)
2. `docs/moodboard/char_3_fullbody_v3j.jpg` (태엽 소녀 v3 외형)
3. `docs/moodboard/interior_3_inn.jpg` (객차 단면 구도 참고, 단 회색 외벽은 따뜻한 갈색 목재 차체로 교체)

### 프롬프트 (복사해서 사용)
```text
16:9 high-density 16-bit/32-bit steampunk pixel art side-view cutaway illustration with crisp pixel clusters and sharp 1-pixel outlines, matching the pixel density and linework of biome_2_noir.jpg. Absolutely NO text, NO letters, NO numbers, NO labels, and NO UI elements anywhere.

COMPOSITION & SHELL: A single steampunk Passenger & Inn train car fills 88% to 92% of the frame width, resting on a dark stone viaduct rail at the very bottom against a serene twilight sky (deep purple-navy fading to warm sunset peach). Shown in full open dollhouse cross-section with the entire front wall completely removed so the entire cozy interior is unobstructed from floor to ceiling and wall to wall. The cut-open cross-section frames the room with a dark burgundy-brown riveted roof (#472B29), warm mahogany-brown wooden exterior body paneling (#7D4533) accented with polished brass rails and corner brackets, and a patterned woven carpet runner on the wooden floor.

LIGHTING & ATMOSPHERE: Warm, inviting golden-amber light (#FAC25C) from ornate hanging brass gas lamps casting soft pools of light across plush booth seats, contrasting with the deep twilight sky and drifting clouds visible through tall arched back windows framed by draped velvet curtains.

INTERIOR PROPS (left to right):
- Overhead luggage racks running along the upper wall holding vintage leather suitcases, wrapped parcels, and hatboxes.
- Three pairs of cozy facing velvet-cushioned booth seats with small dark-wood tables between them, each table holding a tiny brass table lamp, porcelain teacups, or a closed book.
- Near the far left end wall: A small brass tea samovar and wooden service counter with stacked cups.

CHARACTERS:
- Three relaxed steampunk-era passengers seated naturally in the booths (one dozing with a scarf, one reading a book, one gazing out the twilight window).
- Standing beside the right-center table (match char_3_fullbody_v3j.jpg faithfully): The petite clockwork girl with semi-long faded ash-blonde hair (tiny ahoge, small black ribbon at the back), thin brass under-rim glasses with NO top rim, pale porcelain skin, dim neutral grey eyes, blank expression, dark navy knee-length dress with white collar and cream apron, and a brass wind-up key on her back, gently setting down a warm porcelain teacup on the table.
```

> **배경 전용(인물 제외) 변형**: `CHARACTERS` 문단을 `No characters or passengers inside the car; leave all booth seats and aisles completely empty for interactive sprite layering.`로 교체하세요.

---

## 4. 연료실 칸 (Fuel Car)

### 첨부 레퍼런스 (최대 2장)
1. `docs/moodboard/biome_2_noir.jpg` (픽셀 밀도·선·기계 디테일)
2. `docs/moodboard/interior_2_workshop.jpg` (인형의 집 정면 단면 구도 참고용, 내부 소품은 연료실로 완전 교체)

### 프롬프트 (복사해서 사용)
```text
16:9 high-density 16-bit/32-bit steampunk pixel art side-view cutaway illustration with crisp pixel clusters and sharp 1-pixel outlines, matching the pixel density and linework of biome_2_noir.jpg. Absolutely NO text, NO letters, NO numbers, NO labels, and NO UI elements anywhere.

COMPOSITION & SHELL: A single steampunk Fuel & Firebox train car fills 88% to 92% of the frame width, resting on a dark stone viaduct rail at the very bottom against a serene twilight sky. Shown in full open dollhouse cross-section with the entire front wall completely removed so the whole industrial interior is unobstructed from floor to ceiling and wall to wall. The cut-open cross-section frames the room with a dark soot-iron riveted roof (#332426), deep rusty-maroon iron exterior hull plates (#59332B) with heavy brass bolts, and a grated dark-iron floor.

LIGHTING & ATMOSPHERE: Dramatic warm fiery orange-red ember glow (#FA6B2E) radiating from the stoked furnace firebox grate, illuminating floating warm soot sparks, riveted iron surfaces, and gleaming copper pipes against deep shadowed corners.

INTERIOR PROPS (left to right):
- Left third: A large open iron coal bunker piled high with glistening dark coal chunks, a heavy steel coal shovel leaning against the wall, and a sturdy iron wheelbarrow.
- Center: A heavy cast-iron auxiliary furnace hearth with an open iron grate glowing intensely with bright orange-amber embers and dancing flames, topped with brass pressure domes and curved exhaust flues rising into the roof.
- Right third: Two tall vertical riveted cylindrical fuel reserve tanks banded in brass, connected by thick copper feed pipes, red-painted handwheel shutoff valves, and blank analog gauges with needles only (strictly NO numbers).

No characters or people inside the room.
```

---

## 5. 기관실 칸 (Engine Car / Steam Locomotive)

### 첨부 레퍼런스 (최대 2장)
1. `docs/moodboard/biome_2_noir.jpg` (픽셀 밀도·선·기관차 기계 디테일)
2. `docs/moodboard/interior_2_workshop.jpg` (인형의 집 정면 단면 구도 참고용)

### 프롬프트 (복사해서 사용)
```text
16:9 high-density 16-bit/32-bit steampunk pixel art side-view cutaway illustration with crisp pixel clusters and sharp 1-pixel outlines, matching the pixel density and linework of biome_2_noir.jpg. Absolutely NO text, NO letters, NO numbers, NO labels, and NO UI elements anywhere.

COMPOSITION & SHELL: A single steampunk Steam Locomotive Engine car facing RIGHT fills 88% to 92% of the frame width, resting on a dark stone viaduct rail at the very bottom with large spoked iron driving wheels and brass coupling rods below, against a serene twilight sky. Shown in full open dollhouse cross-section with the entire front outer wall completely removed so the internal steam machinery and cab are completely unobstructed. Exterior hull is dark gunmetal blue-steel (#404554) with charcoal roof (#26242E), polished brass boiler bands, a tall chimney smokestack with faint cream steam wisps at the right front, and a warm brass headlamp.

LIGHTING & ATMOSPHERE: Warm copper-gold cab lantern light (#E09E4D) and a soft orange glow from the rear firebox peeking through the boiler tubes, highlighting gleaming brass pipes, polished steel pistons, and intricate clockwork governor gears.

INTERIOR PROPS (left to right):
- Left third (locomotive cab): The operator's cab interior featuring tall brass throttle levers, reversing wheel, wooden control console, hanging copper lantern, and a cluster of round brass pressure gauges with needles only (strictly NO numbers or text). Strictly NO human driver or engineer inside the cab (the train is operated autonomously / by the scientist and clockwork girl).
- Center to right two-thirds (boiler cutaway): Cut-open cylindrical iron-and-brass steam boiler revealing horizontal glowing copper fire-tubes, upper brass steam dome internals, spinning centrifugal brass governor, interlocking clockwork gears, and heavy steel valve linkages leading down toward the front drive cylinders.

Strictly NO characters, NO driver, and NO people anywhere in the image.
```
