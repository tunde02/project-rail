# DesktopRail: Clockwork — 신규 확장 바이옴 제안서

> **문서 목적**: 본편(0~6구간: 황혼의 구름 고가선, 비 내리는 강철 산업 협곡, 창공의 에테르 부유 궤도) 및 에필로그(「후회」) 이후의 **확장 구간·업데이트용 신규 바이옴 4종**을 제안합니다.  
> 각 바이옴은 `docs/GDD.md` 4.4.7절의 노선 구조를 따라 **고유 역을 도는 순환 구간**으로 설계했습니다. 아래 정류장 아이디어는 바이옴마다 3곳이지만, 본편 후반 구간(역 5~6개)처럼 확장 구간에서 오래 머물게 한다면 역을 2~3곳 더 채워야 합니다. 또한 기존 3대 바이옴과 색감·시간대·감성이 겹치지 않으면서도 데스크탑 하단 바(Docked Bar) 상시 구동 시 시각적 피로를 최소화하도록 구성했습니다.
>
> **컨셉 이미지 안내**: 아래 시안(`docs/moodboard/biome_proposal_*_noirref.jpg`)은 기존 무드보드 2번 `biome_2_noir.jpg`를 레퍼런스 이미지로 넣어 생성했습니다. 이 방향(2번 레퍼런스)을 기준으로 삼습니다. 앞서 1번 `biome_1_twilight.jpg`를 레퍼런스로 만든 시안(`docs/moodboard/biome_proposal_*.jpg`, `_noirref` 없음)은 비교용으로만 남겨 둡니다. 추후 수정·재생성 시 참고할 수 있도록 문서 하단에 바이옴별 생성 프롬프트를 함께 기록했습니다.
>
> **2번 레퍼런스 시안의 알려진 차이**: 레퍼런스 구도를 강하게 따라, 4종 모두 크레인 달린 공방 칸과 오른쪽 고딕 정류장 윤곽을 공유합니다. 모래시계 사막선과 지하 태엽 시계도시는 처음에 2번의 철제 트러스 다리로 나와, 다리만 프롬프트대로(사암 아치 수로교, 톱니 지지 청동 다리) 고쳐 다시 생성한 `_v2` 시안을 씁니다. 다리가 트러스인 첫 시안(`_noirref.jpg`)은 비교용으로 남겨 둡니다. 재생성 때는 프롬프트에 "no steel lattice truss bridge"를 넣어 다리 묘사를 보강합니다.

---

## 기존 바이옴 vs 신규 바이옴 색감·분위기 배치 요약

| 구분 | 바이옴 이름 | 주조 색감 / 시간대 | 핵심 분위기 |
|---|---|---|---|
| 본편 0~2구간 (기존) | 황혼의 구름 고가선 | 노을 보라 · 피치 · 황동 / 황혼 | 따뜻하고 아련한 황혼 스팀펑크 |
| 본편 3~4구간 (기존) | 비 내리는 강철 산업 협곡 | 짙은 슬레이트 · 차콜 · 붉은 화로 · 청록 / 비 오는 밤 | 묵직한 빅토리아 산업 느와르 |
| 본편 5~6구간 (기존) | 창공의 에테르 부유 궤도 | 청명한 하늘색 · 흰 구름 · 백은 · 시안 / 맑은 낮 | 밝고 경쾌한 하늘 모험 |
| **확장 1 (신규)** | **안개 낀 침수 유리온실 수목원** | 세이지 그린 · 이끼 녹색 · 녹청 구리 · 안개 크림 / 안개 낀 아침 | 고요하고 치유적인 식물 스팀펑크 |
| **확장 2 (신규)** | **적토의 모래시계 사막선** | 모래안개 양피지 · 황토 · 적토 · 사막 청자 / 나른한 오후 | 건조하고 아득한 고대 유적 캐러밴 |
| **확장 3 (신규)** | **월광의 설원 빙하선** | 극지 남색 · 달빛 은설 · 진홍 차체 · 난로 호박빛 / 고요한 겨울밤 | 아늑하고 포근한 극지 침대특급(휘게) |
| **확장 4 (신규)** | **지하 심층 태엽 시계도시** | 심층 에스프레소 · 고풍 청동 · 적동 · 상아빛 문자판 / 지하 공동 | 경외롭고 묵직한 세피아 태엽 대성당 |

---

## 1. 안개 낀 침수 유리온실 수목원 (Submerged Glasshouse Arboretum)

![안개 낀 침수 유리온실 수목원 시안](./moodboard/biome_proposal_1_glasshouse_noirref.jpg)

- **이름**: 안개 낀 침수 유리온실 수목원 *(Submerged Glasshouse Arboretum)*
- **한 줄 컨셉**: '대정지' 이후 증기 관개망이 멈추며 수면 아래로 반쯤 잠긴 빅토리아식 대온실 숲을, 이끼 낀 석조 수로교 위로 미끄러지듯 지나는 식물 스팀펑크 노선.
- **팔레트 (6색)**:
  - 심림 이끼 녹색 (Deep Forest Moss): `#1D332B`
  - 차분한 세이지 잎색 (Muted Sage Green): `#4D7358`
  - 청동 녹청 (Aged Verdigris Copper): `#5A8F7B`
  - 안개 낀 비취 수면 (Misty Jade Water): `#7EA89B`
  - 아침 안개 크림 (Morning Mist Cream): `#E4DFC8`
  - 반딧불 호박 등불 (Firefly Amber): `#E5B95C`
- **감성**: 깨진 유리 돔 사이로 부드러운 아침 안개빛이 스며드는 습윤하고 정적인 치유 감성. *천공의 성 라퓨타*의 정원 로봇이나 *Spiritfarer*의 안개 낀 숲처럼, 멈춘 문명 위를 식물이 다정하게 감싸 안은 평온한 여운을 전합니다.
- **'대정지' 세계관과의 연결**: 대정지 이전, 이곳은 대륙 전체의 약초·목재·공기 정화를 담당하던 제국 중앙 **증기 관개 식물원 지대**였습니다. 대정지로 중앙 증기 밸브와 배수 펌프가 멈추자 응축수가 유리 지붕을 깨뜨리고 저지대를 침수시켰지만, 수십 년 동안 야생 덩굴과 수련, 거대한 버드나무가 철골 아치와 태엽 스프링클러를 감싸며 스스로 살아 숨 쉬는 조용한 성역으로 다시 피어났습니다.
- **어울리는 감정 또는 승객 사연 방향**:
  - **핵심 정서**: **치유와 재생(Healing & Renewal)**, **내려놓음(Letting Go)**
  - **승객 사연 방향**: 기계가 멈추면 모든 것이 끝난다고 믿었던 옛 온실 관리인, 사라진 꽃의 씨앗을 품고 떠도는 식물 채집가, 깨진 유리 온실을 고치려다 결국 자연 그대로를 받아들이는 유리 세공사의 사연. 본편 에필로그에서 「후회」까지 알게 된 태엽 소녀가 *"망가진 것도 원래 모습으로 돌아가지 않은 채 아름답게 이어질 수 있다"*는 위로를 배우는 구간입니다.
- **정류장 3곳 아이디어 (4.4.7 순환 노선)**:
  1. **이끼 낀 온실 중앙역 (Mossy Conservatory Central)**: 반쯤 금이 간 거대한 빅토리아식 철골 유리 돔 아래, 덩굴이 황동 급수관을 타고 내려오며 노란 가스등이 습기를 머금은 플랫폼을 비추는 기점 역.
  2. **수련 저수지 나루역 (Waterlily Reservoir Pier)**: 수면과 거의 맞닿은 낮은 석조 둑길 위 정류장. 잔잔한 비취빛 물결 위로 수련 잎과 반딧불이 갈대가 떠 있고, 옆에서는 느린 목조 물레방아가 돌아갑니다.
  3. **고목 시계탑 수목역 (Great-Tree Clocktower Grove)**: 오래된 철도 시계탑을 거대한 반얀·버드나무 뿌리가 통째로 끌어안아 지탱하는 종점 역. 시계탑의 톱니 대신 나뭇가지 사이로 바람개비와 빗물 받이가 천천히 움직입니다.
- **기차 스킨**: **청동 온실 수목 스킨 (Verdigris Botanical Skin)**
  - 세월의 녹청이 슨 구리와 짙은 삼나무 차체. 객차 지붕에 작은 아치형 유리 테라리움 돔이 얹혀 있고, 공방 칸에는 황동 물뿌리개 파이프와 덩굴 장식이 둘러져 있습니다. 굴뚝에서는 하얀 증기와 함께 미세한 금빛 꽃가루 입자가 흩날립니다.
- **환경음(ASMR)**: 석조 수로교 아래를 잔잔히 스치는 물결 소리, 나뭇잎 사이를 통과하는 부드러운 증기 분출음, 멀리서 들리는 물레방아의 느린 나무 삐걱임과 간헐적인 아침 새소리·풀벌레 소리.
- **데스크탑 하단 바 장시간 눈 피로도 메모**:
  - **매우 우수(최적)**. 저채도 세이지·이끼 녹색 계열은 시각적 긴장을 가장 크게 낮추는 파장대이며, 안개가 원경의 디테일 대비를 부드럽게 눌러 주어 텍스트 에디터나 문서 작업 중 주변 시야를 방해하지 않습니다. 라이트 모드·다크 모드 데스크탑 환경 모두와 무난하게 어울립니다. 다만 2번 레퍼런스 시안은 하늘과 유리 돔이 밝아져 1번 레퍼런스 시안보다 화면이 밝습니다(평균 휘도 124 → 137/255, 휘도 200 이상 화소 6% → 26%). 다크 모드에서 쓸 때는 안개 하늘의 명도를 한 단계 낮추는 조정을 검토합니다.

---

## 2. 적토의 모래시계 사막선 (Ochre Sandclock Dunes)

![적토의 모래시계 사막선 시안](./moodboard/biome_proposal_2_sandclock_noirref_v2.jpg)

- **이름**: 적토의 모래시계 사막선 *(Ochre Sandclock Dunes)*
- **한 줄 컨셉**: 모래바람 속에 반쯤 파묻힌 거대 황동 아스트롤라베와 풍차 모래시계 사이로, 붉은 사암 수로교를 따라 흐르는 건조하고 아늑한 오후의 사막 캐러밴 노선.
- **팔레트 (6색)**:
  - 모래안개 양피지 하늘 (Hazy Parchment Sky): `#E5D1B3`
  - 황금 황토 사구 (Warm Golden Ochre): `#D29B5E`
  - 적토 테라코타 (Burnt Terracotta): `#B5673F`
  - 깊은 협곡 엄버 (Deep Canyon Umber): `#5E3929`
  - 사막 청자 타일 (Desert Turquoise Glaze): `#3A7D7E`
  - 황동 등불빛 (Warm Brass Glow): `#F2C166`
- **감성**: 노을의 보라빛(황혼 고가선)도, 쨍한 파란 낮(에테르 궤도)도 아닌 **나른하고 건조한 모래안개 오후의 감성**. 바람에 펄럭이는 천막과 오래된 사암 아치, 모래 속에 잠든 거대 천문 기계가 어우러져 고독하지만 포근한 노마드 여행의 정취를 자아냅니다.
- **'대정지' 세계관과의 연결**: 대정지 이전, 이 지역은 정밀 태엽 시계용 석영 렌즈와 유리를 생산하던 **'모래시계 교역로'**였습니다. 대정지로 거대 풍력 증기탑들이 회전을 멈추자 모래언덕이 서서히 선로와 역사를 덮었고, 남은 유목민 정비공과 사막 기록관들은 증기 시계 대신 **해그림자와 거대한 모래시계**로 시간을 재며 고립된 오아시스들을 지켜 왔습니다.
- **어울리는 감정 또는 승객 사연 방향**:
  - **핵심 정서**: **그리움과 기억의 풍화(Nostalgia & Impermanence)**, **인내(Patience)**
  - **승객 사연 방향**: 모래에 파묻힌 고향 역의 위치만 기억하는 늙은 지도 제작자, 닿지 못한 편지를 모래시계 유리병에 보관해 온 사막 집배원, 렌즈를 깎으며 옛 동료를 기다리는 유리 장인의 사연. 시간이 흐르면 모든 것이 모래처럼 흘러가지만, 누군가 기억해 주는 순간만큼은 지워지지 않는다는 잔잔한 울림을 다룹니다.
- **정류장 3곳 아이디어 (4.4.7 순환 노선)**:
  1. **풍차 모래시계역 (Windmill Hourglass Halt)**: 사암 아치 역사 위로 낡은 캔버스 돛 풍차와 거대한 유리 모래시계 탑이 서 있어, 열차가 정차할 때마다 천천히 모래가 흐르는 관문 역.
  2. **오아시스 청자 차양역 (Turquoise Oasis Canopy)**: 대추야자 나무 그늘과 지하 수로(카나트) 저수지 옆에 자리 잡은 역. 청자빛 유약 타일과 천막 차양이 뜨거운 햇살을 부드럽게 가려 줍니다.
  3. **매몰된 천문 관측역 (Sunken Astrolabe Observatory)**: 붉은 사암 절벽과 모래언덕 사이로 거대한 황동 혼천의 고리와 해시계 기둥이 비스듬히 솟아 있는 사막 끝자락 관측 정류장.
- **기차 스킨**: **사막 유목민 캐러밴 스킨 (Desert Caravan Sun-Brass Skin)**
  - 빛바랜 크림색 캔버스 차양이 객차 지붕을 덮고, 기관차 전면에는 모래 필터 그릴과 튼튼한 제사판(배장기)이 장착된 외형. 탄수차에는 도자기 물통과 황동 응축 코일이 묶여 있으며, 무광 브론즈와 청자 타일 문양이 포인트로 들어갑니다.
- **환경음(ASMR)**: 모래알을 쓸고 지나가는 건조하고 낮은 바람 소리, 객차 지붕 천막이 느리게 펄럭이는 소리, 정류장 처마에 매달린 작은 황동 풍경(윈드차임)의 맑은 울림, 모래 위 철로에서 나는 차분한 바퀴 구름음.
- **데스크탑 하단 바 장시간 눈 피로도 메모**:
  - **보통(난색이지만 밝음, 다크 모드에서 주의)**. 원색 노랑과 하얀 모래 반사는 피했고, 블루라이트가 적어 Windows 야간 모드(Night Light)와는 잘 어울립니다. 다만 양피지 모래안개(`#E5D1B3`)는 명도가 높은 색이라, 시안의 평균 밝기는 신규 4종 중 가장 밝고 기존 「창공의 에테르 궤도」와 비슷하거나 더 밝습니다(평균 휘도 152/255, 휘도 200 이상 화소 36%). 다크 모드 IDE 아래에서는 하단 바가 튈 수 있으므로, 하늘을 황토 쪽으로 한두 단계 낮추거나 하단 바 표시 영역(선로·열차 주변)을 중간톤 모래 언덕 위주로 잡는 조정을 검토합니다.

---

## 3. 월광의 설원 빙하선 (Moonlit Glacier Snowfield)

![월광의 설원 빙하선 시안](./moodboard/biome_proposal_3_snowfield_noirref.jpg)

- **이름**: 월광의 설원 빙하선 *(Moonlit Glacier Snowfield)*
- **한 줄 컨셉**: 눈송이가 조용히 흩날리는 극지의 별밤 아래, 서리 낀 침엽수 계곡과 지열 온천 마을을 따뜻한 진홍빛 침대특급으로 잇는 포근한 설원 노선.
- **팔레트 (6색)**:
  - 극지 자정 남색 (Deep Polar Navy): `#162238`
  - 서리 소나무 청회색 (Frosted Pine Slate): `#2B4259`
  - 달빛 은설색 (Moonlit Muted Snow): `#B8C9D9`
  - 침대특급 진홍 (Sleeper Crimson): `#8C2D36`
  - 난로 호박빛 (Hearth Amber): `#F2B463`
  - 무광 황동 (Brushed Brass): `#C99A4E`
- **감성**: 빗속 산업 협곡(어둡고 습하며 무거운 느와르)과 정반대인 **고요하고 포근한 겨울밤의 휘게(Hygge) 감성**. 밖은 차갑고 적막한 눈밭이지만, 커튼 드리운 진홍빛 객차 창문 안쪽과 통나무 역사 난로에서 번지는 호박빛 불빛이 강한 안도감을 줍니다.
- **'대정지' 세계관과의 연결**: 대륙 최북단의 **'극지 중계선'**은 빙하 기상 관측소와 대륙 전신 중계탑을 잇던 노선이었습니다. 대정지 이후 남쪽의 석탄 보급 열차가 끊겼지만, 북부 마을 주민들은 빙하 아래의 **지열 증기공**을 끌어다 난로와 작은 역사의 불을 꺼뜨리지 않고 버텨 냈으며, 언젠가 눈보라 너머로 다시 기적 소리가 들려올 날을 기다려 왔습니다.
- **어울리는 감정 또는 승객 사연 방향**:
  - **핵심 정서**: **온기와 연대(Warmth & Solidarity)**, **기다림(Patient Waiting)**
  - **승객 사연 방향**: 열차가 끊긴 뒤에도 10년째 플랫폼 난로에 장작을 지펴 둔 역장, 얼어붙은 우편함을 매일 비워 편지를 분류하던 설원 우체부, 지열 온천 여관을 지키며 손님을 기다리던 주인의 사연. 벙커에 홀로 닫혀 지내던 과학자가 타인의 온기에 마음을 열게 되는 서사적 여운과 맞닿아 있습니다.
- **정류장 3곳 아이디어 (4.4.7 순환 노선)**:
  1. **서리 소나무 우체국역 (Frost-Pine Post Station)**: 눈이 두껍게 쌓인 가파른 목조 박공지붕과 고드름 아래, 따뜻한 등불을 켠 우체국 플랫폼에 서리 낀 우편 자루들이 가지런히 놓인 역.
  2. **지열 온천 증기역 (Geothermal Hot-Spring Halt)**: 얼어붙은 폭포 절벽 옆, 석조 온천탕 지붕과 굴뚝에서 하얀 지열 수증기가 겨울밤 공기로 피어오르는 포근한 휴게 역.
  3. **빙하 등대 관측역 (Glacier Lighthouse Terminus)**: 얼어붙은 피오르드 교각 끝에 선 석조·황동 등대 역사. 눈송이 사이로 느리고 은은한 호박빛 등대 불빛이 수평선을 비춥니다.
- **기차 스킨**: **극지 침대특급 진홍 스킨 (Polar Sleeper Crimson Skin)**
  - 깊은 버건디·진홍 도장에 황동 몰딩을 두른 클래식 야간 침대특급 외형. 기관차 앞면에 묵직한 제설 배장기가 달리고, 처마 끝에는 작은 고드름과 눈이 얹혀 있으며, 객차 창문 안쪽의 따뜻한 커튼과 램프 불빛이 설원 위로 포근하게 번집니다.
- **환경음(ASMR)**: 눈 쌓인 철로 위를 바퀴가 부드럽게 눌러 지나가는 먹먹한(muffled) 주행음, 소나무 숲 사이로 스치는 잔잔한 겨울 밤바람, 객차 내부 난로에서 타닥거리는 아주 작은 장작 소리, 눈 속에 흡수되어 은은하게 울리는 역 종소리.
- **데스크탑 하단 바 장시간 눈 피로도 메모**:
  - **눈부심 방지 설계 적용(우수)**. 설원 배경은 순백색(`#FFFFFF`)을 쓰면 다크 모드 IDE나 문서 작업 시 하단 바가 형광등처럼 눈부시게 튀는 치명적 단점이 있습니다. 이를 막기 위해 밤하늘(`#162238`) 아래 **달빛에 가라앉은 저명도 은청회색 설면(`#B8C9D9`)**으로 명도를 억제하고, 눈송이 낙하 속도도 매우 느리게 설정해 산만함과 눈부심을 동시에 차단했습니다.

---

## 4. 지하 심층 태엽 시계도시 (Subterranean Clockwork Core)

![지하 심층 태엽 시계도시 시안](./moodboard/biome_proposal_4_clockcity_noirref_v2.jpg)

- **이름**: 지하 심층 태엽 시계도시 *(Subterranean Clockwork Core)*
- **한 줄 컨셉**: 대륙의 모든 시간을 맞추던 거대 진자가 멈춰 선 지하 공동 속, 층층이 깎인 태엽 장인들의 회랑과 황동 톱니 대성당을 가로지르는 심층 노선.
- **팔레트 (6색)**:
  - 심층 공동 에스프레소 (Cavern Espresso-Umber): `#1F1716`
  - 고풍 청동 (Aged Tarnished Bronze): `#5C4030`
  - 적동 마호가니 (Burnished Copper-Mahogany): `#8E5338`
  - 촛불 꿀호박색 (Candlelit Honey Amber): `#D99441`
  - 상아빛 시계 문자판 (Luminous Ivory-Gold): `#EFE0B6`
  - 앤티크 황동 (Antique Brass): `#B88C4A`
- **감성**: 하늘과 구름이 전혀 보이지 않는 **완전한 지하 실내 공간** 특유의 웅장함과 아늑함이 공존하는 세피아·청동 감성. 동굴 천장에 매달린 거대 진자와 멈춘 톱니바퀴 숲, 절벽에 빼곡히 들어선 시계공 공방의 촛불들이 경외감과 고요한 집중감을 줍니다.
- **'대정지' 세계관과의 연결**: 대륙 지하 깊은 곳에 자리한 **'심층 탈진기 중추(Escapement Core)'**는 과거 기계식 공명 진자로 대륙 모든 역의 열차 시각표와 도시 시계탑을 동기화하던 전설적인 지하 시계도시입니다. '대정지'는 바로 이곳의 대진자가 이유 모르게 멈추며 시작되었거나 정점에 달했습니다. 지하 벙커 출신인 과학자와 태엽으로 빚어진 소녀가 본편 이후 이곳으로 내려와, 멈춘 거대 시계들의 침묵 속에서 **소녀를 이루는 태엽 기술의 뿌리와 대정지의 잔향**을 마주합니다.
- **어울리는 감정 또는 승객 사연 방향**:
  - **핵심 정서**: **경외와 수용(Awe & Acceptance)**, **정체성과 뿌리(Identity & Roots)**
  - **승객 사연 방향**: 거대 진자가 멈춘 뒤에도 작은 회중시계만큼은 손으로 감아 돌리며 살아온 노 시계공, 지하 회랑의 오일 램프를 켜고 다니는 점등원, 오래전 주인을 잃고도 공명음을 기억하는 구형 자동인형의 사연. 태엽 소녀가 거대한 태엽의 고향을 보며 *"나는 단순한 기계도 평범한 인간도 아니지만, 지금 내 안에서 울리는 시간은 분명 나만의 것"*임을 담담히 받아들이는 성장 서사로 이어집니다.
- **정류장 3곳 아이디어 (4.4.7 순환 노선)**:
  1. **진자 중앙 회랑역 (Grand Pendulum Gallery)**: 동굴 아치 천장에서 내려온 초대형 황동 진자가 플랫폼 뒤편에 고요히 멈춰 서 있고, 다층 철제 발코니마다 따뜻한 오일 램프가 줄지어 선 관문 역.
  2. **태엽 장인 계단역 (Clockmaker's Terraced Arcade)**: 지하 암벽을 따라 층층이 쌓인 목조·황동 시계 공방과 나선형 승강기가 어우러진 역. 작은 작업대 등불들이 벌집처럼 은은하게 빛납니다.
  3. **공명 태엽 심장역 (Resonant Mainspring Sanctum)**: 거대한 적동 태엽 코일과 상아빛 천문 시계 문자판이 돔 천장을 감싸는 최심부 종점 역. 열차가 정차하면 미세한 황동 공명음이 공간 전체에 낮게 울려 퍼집니다.
- **기차 스킨**: **황동 천문 시계공 스킨 (Horologist Astrolabe Brass Skin)**
  - 차체 외벽이 스켈레톤 시계처럼 부분 개방되어 내부의 정교한 금빛 톱니가 천천히 맞물려 돌아가는 모습의 고급 시계공 스킨. 공방 칸 지붕 위에는 작은 황동 혼천의(천구의)가 회전하고, 객차 창문은 둥근 시계 베젤 형태로 장식됩니다.
- **환경음(ASMR)**: 심박수와 유사한 60 BPM 전후의 낮고 깊은 괘종시계 똑딱임, 지하 석조 공동에 은은하게 반향되는 열차 주행음, 탈진기 태엽이 감기는 미세한 금속 마찰음과 간헐적인 낮은 황동 차임 공명음.
- **데스크탑 하단 바 장시간 눈 피로도 메모**:
  - **다크 모드 작업자 최적화(매우 우수)**. 전체가 따뜻한 에스프레소·청동 어두운 톤으로 구성되어 화면 하단이 시선을 빼앗지 않으며, 포인트 조명도 자극적인 네온이 아닌 부드러운 촛불·상아색(`#EFE0B6`)으로 제한했습니다. 단, 배경의 거대 톱니와 진자는 작업 집중을 해치지 않도록 **대부분 정지(대정지의 흔적)하거나 시차 스크롤에만 아주 느리게 반응**하도록 연출하는 것이 핵심입니다.

---

## 확장 구간 적용 시 공통 연출·밸런스 메모

- **노선 구조 (GDD 4.4.7 준수)**: 각 신규 바이옴은 고유 역으로 구성된 독립 순환 구간으로 추가되며(제안 정류장 3곳, 오래 머무는 구간이면 5~6곳으로 확장), 플레이어는 본편 엔딩 이후에도 원하는 바이옴 구간으로 자유롭게 노선을 전환해 풍경 감상(전경 감상 모드) 및 확장 사연을 즐길 수 있습니다.
- **스킨 해금 연계 (GDD 4.4.6 / 6.1 준수)**: 각 바이옴에 처음 진입하거나 핵심 확장 사연을 완료하면 해당 바이옴의 전용 기차 스킨이 해금되어, 다른 바이옴 주행 시에도 자유롭게 조합할 수 있습니다.
- **데스크탑 상시 구동 원칙 (GDD 1장 / 3장 준수)**: 4종 모두 순백색 반사광·고채도 네온·빠른 점멸 효과를 배제하고, 패럴랙스 배경 속도와 입자(꽃가루·모래 먼지·눈송이·황동 먼지) 밀도를 낮게 유지해 장시간 코딩·문서 작업 중에도 피로감 없는 배경 동반자 역할을 유지합니다.

---

## 부록: 컨셉 도트 이미지 생성용 프롬프트

공통 조건: `16:9` 가로 비율, `biome_2_noir.jpg`를 레퍼런스 이미지로 첨부(구도·배치·픽셀 밀도만 따르고 색감·시간대·날씨는 각 프롬프트를 따름), 측면 횡스크롤 구도(하단 1/3 수평 고가 선로, 오른쪽을 향한 4칸 구성 스팀펑크 증기 열차[왼쪽부터 공방 칸·객차·탄수차·기관차], 우측 끝 정류장, 다층 패럴랙스 배경), 16-bit/32-bit 고밀도 픽셀 아트, 선명한 픽셀 클러스터, **글자·숫자·UI 없음**.

1. **`docs/moodboard/biome_proposal_1_glasshouse_noirref.jpg`**
   - `16:9 side-view 16-bit/32-bit high-density pixel art with crisp pixel clusters and no text. Horizontal mossy stone viaduct across lower third over calm misty jade water with lily pads. Four-car steampunk steam train facing right (left to right: verdigris botanical workshop car with brass gears and skylight, conservatory wooden passenger car with miniature glass greenhouse roof and warm amber windows, verdigris tender car, verdigris-copper steam locomotive puffing cream steam with tiny golden pollen). Victorian wrought-iron glasshouse train station with trailing ivy, round clock (hands only, no numbers), and amber lanterns on the right edge. Multi-layered misty morning background of shattered glass conservatory domes and weeping trees. Palette: #1D332B, #4D7358, #5A8F7B, #7EA89B, #E4DFC8, #E5B95C.`
2. **`docs/moodboard/biome_proposal_2_sandclock_noirref_v2.jpg`**
   - `16:9 side-view 16-bit/32-bit high-density pixel art with crisp pixel clusters and no text. Horizontal weathered sandstone aqueduct viaduct across lower third above sweeping terracotta-ochre sand dunes. Four-car desert caravan steampunk train facing right (left to right: bronze desert workshop car with gears and canvas wind-vane, caravan passenger car with sun-bleached cream canvas awning, turquoise ceramic trim and warm arched windows, bronze tender with water casks, sun-brass and terracotta locomotive with sand-filter grille puffing dusty ivory steam). Sandstone oasis station on the right edge with turquoise dome trim, hourglass clocktower (hands only, no numbers), palm fronds, and brass lanterns. Multi-layered hazy warm afternoon parchment sky with mesas, half-buried giant brass astrolabes, and frozen canvas windmills. Palette: #E5D1B3, #D29B5E, #B5673F, #5E3929, #3A7D7E, #F2C166.`
3. **`docs/moodboard/biome_proposal_3_snowfield_noirref.jpg`**
   - `16:9 side-view 16-bit/32-bit high-density pixel art with crisp pixel clusters and no text. Horizontal snow-dusted stone viaduct across lower third spanning a moonlit snowy pine valley. Four-car cozy winter sleeper steampunk train facing right (left to right: deep crimson and brass workshop car with snow-dusted roof, burgundy mahogany sleeper passenger car with warm amber curtained arched windows, coal tender with glowing embers, crimson-and-brass steam locomotive with heavy iron snowplow puffing soft ivory steam). Cozy Nordic timber-and-stone snowbound station on the right edge with icicles, round clock (hands only, no numbers), and warm golden hanging lanterns. Multi-layered deep starry polar midnight navy sky, faint crescent moon, moonlit snow-capped glacier peaks, frosted evergreens, gentle drifting pixel snowflakes. Muted low-glare moonlit snow (#B8C9D9, not pure white). Palette: #162238, #2B4259, #B8C9D9, #8C2D36, #F2B463, #C99A4E.`
4. **`docs/moodboard/biome_proposal_4_clockcity_noirref_v2.jpg`**
   - `16:9 side-view 16-bit/32-bit high-density pixel art with crisp pixel clusters and no text. Horizontal ornate antique-bronze mechanical viaduct across lower third supported by massive interlocking motionless brass gears above a deep subterranean chasm. Four-car horologist steampunk train facing right (left to right: skeletonized brass workshop car revealing golden gears with an armillary sphere on top, burnished copper-walnut passenger car with round watch-dial warm candlelit windows, coiled mainspring tender, burnished bronze steam locomotive puffing warm ivory-gold steam). Grand subterranean clocktower station on the right edge with vaulted stone, luminous ivory-gold astronomical clock dial (hands and ticks only, no text/numbers), and hanging oil lanterns. Completely enclosed underground cavern background (no outdoor sky, no clouds) with arched cavern ceiling, hanging chains, colossal suspended brass pendulums, interlocking tarnished bronze gears, and tiered warm-lit clockmaker tenements. Palette: #1F1716, #5C4030, #8E5338, #D99441, #EFE0B6, #B88C4A.`
