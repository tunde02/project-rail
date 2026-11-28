# 아트 에셋 명세·예상 비용 및 Control UI 전환 체크리스트

- 작성일: 2026-11-28
- 목적:
  1. 수직 슬라이스(0구간, 첫 감정 「기쁨」)와 본편(0~6구간)에 필요한 도트 PNG 에셋의 종류·규격·수량·예상 비용을 정리한다.
  2. 현재 `CanvasItem._Draw` 즉시 그리기로 구현된 모든 UI를 Godot 에디터 편집 가능한 **Control 장면(`game/ui/*.tscn`)** 으로 빠짐없이 전환하기 위한 **전수 체크리스트**를 고정한다.
- 근거 문서: `docs/GDD.md`, `docs/MOODBOARD.md`, `docs/BIOME_PROPOSALS.md`, `docs/V1_V2_TECH.md`, `docs/ai-log/2026-11-26_코드-구조-분석-solid-테스트-godot.md` 5절
- 실측 데이터 근거: `game/data/story_ch0.json` (승무원 3명: 루카·클라라·마르타 / 사연 승객 2명: 클라라·마르타 / 감정 재료 2종), `game/data/codex_ch0.json` (도감 5항목)

---

## 1. 공통 도트 아트 기술 규격

| 항목 | 기준 | 비고 |
|---|---|---|
| 화풍·밀도 | 16-bit / 32-bit 고밀도 스팀펑크 픽셀 아트 | 선명한 픽셀 클러스터, 안티앨리어싱 금지(계단/셀 셰이딩) |
| 픽셀 격자 통일 | **전 캐릭터·배경·UI 동일 논리 픽셀 밀도** | `MOODBOARD.md` 4절 미해결 과제: 현재 시안의 과학자(`~3px`)와 태엽 소녀(`~2.5px`) 격자 차이를 실제 PNG 제작 시 단일 격자로 통일 |
| 확대 방식 | **정수 스케일링(Nearest)** | Godot Texture Filter = `Nearest`, 100%/125%/150% DPI에서도 UI 프레임은 `NinePatchRect`로 선명 유지 |
| 키 비율 | 소녀 / 과학자 키 `~72%`(아호게 제외), 머리 `~80%` | 확정 전신 레퍼런스 `docs/moodboard/char_3_fullbody_v3j.jpg` 기준 |
| 소녀 안경 옵션 | 안경 파츠 분리 레이어(또는 있음/없음 2벌) | 오너 아이디어: 게임 옵션으로 안경 켜기/끄기 지원 대비(`char_3_girl_v3j_noglasses.jpg`) |
| 하단 바 눈부심 기준 | 평균 휘도 ≤ 130/255, 고휘도(>200) 화소 최소화 | 데스크탑 작업 중 상시 구동 시 피로도 방지(`BIOME_PROPOSALS.md` 측정 기준) |
| 파일 형식·경로 | 무손실 PNG (`game/assets/art/...`), 시트는 가로 스트립 또는 균일 그리드 | 스프라이트마다 앵커(발바닥 중앙 / 레일 기준선) 통일 |

---

## 2. 필요한 아트 에셋 목록 및 수량

### 2.1 1단계 — 수직 슬라이스 (0구간: 황혼의 구름 고가선, 「기쁨」 해금까지)

| 분류 | 에셋 항목 | 규격(논리 px) | 수량·프레임 | 비고 |
|---|---|---|---|---|
| **주연 캐릭터 (전신)** | 과학자 (대기·걷기·작업/필기) | ~40×80 | 3동작 × 4~6프레임 | `char_3_fullbody_v3j.jpg` 기반 |
| | 태엽 소녀 (대기·걷기·창가 앉기·차 서빙) | ~32×60 | 4동작 × 4~6프레임 (+안경 분리 레이어) | 등 태엽 회전 2~4프레임 포함 |
| **주연 초상화** | 과학자 (기본·시니컬·미소) | 64×64 ~ 96×96 | 3종 | 대화 말풍선·컷신·승무원 카드 |
| | 태엽 소녀 (무표정·동요·기쁨) | 64×64 ~ 96×96 | 3종 (+안경 레이어) | `char_3_portraits_v3g.jpg` 확정 |
| **0구간 조연/승객** | 루카·클라라·마르타 초상화 | 64×64 ~ 96×96 | 3명 × 2표정 = 6종 | `story_ch0.json` 실측 |
| | 루카·클라라·마르타 미니 전신 (대기·작업) | ~36×72 | 3명 × 2동작 × 4프레임 | 열차 내부·승강장 배치 |
| | 일반 배경 승객 (졸기·독서 등) | ~32×64 | 3종 × 2프레임 | 객차 생동감용 |
| **열차 외부 (기본 스킨)** | 기관차 (본체·바퀴 회전·전조등·증기) | ~128×64 | 본체 1 + 바퀴 4f + 증기 4f | `ExteriorView` 및 V1 중간 뷰 공용 |
| | 연료실·여관·공방 외부 칸 (칸별 고유 차체 색) | 각 ~104×56 | 3종 (+창문 불빛 켜짐/버프 오버레이) | 2026-11-24 결정: 칸별 차체 색 구분 |
| **열차 내부 단면** | 4구역 인형의 집 단면 배경 (기관·연료·여관·공방) | 각 ~320×160 | 4장 | Pan & Zoom 기준(`MOODBOARD.md` 5-1절) |
| | 공방 **감정 조율 장치** (비활성·충전·해금) | ~96×112 | 3상태 + 코어 맥동 4f | 0구간 클라이맥스 핵심 오브젝트 |
| | 구역별 설비 단계 소품 (기본/강화 2단계) | 가변 | 4구역 × 2단계 = 8세트 | 레벨업 시각 피드백 |
| **바이옴 1종 (황혼)** | 6층 패럴랙스 배경 (하늘·구름·먼 산/비행선·도시·안개·석조 아치 고가선/레일) | 타일 폭 320~640 | 6레이어 (심리스 루프) | `SkyLayout` 레일 기준선 정합 |
| | 0구간 정류장 3곳 (공용 승강장 + 역별 고유 지붕/종탑/아치 파츠) | ~320×120 | 베이스 1 + 파츠 3종 | 벙커 외곽·노을빛 아치·황동 종탑 |
| | 도착 예고 선로 소품 (이정표·신호기·가로등·울타리) | 24×48 ~ 48×64 | 4종 | `ArrivalPreview` 대응 |
| **클라이맥스 연출** | 「기쁨」 생일 파티 무대 소품 (케이크·촛불·가랜드·선물) | 가변 | 4종 (촛불 3f, 종이 꽃가루 4f) | `CelebrationStage` 대응 |
| **아이콘** | 자원 3종(금화·톱니·연료) + 4구역 아이콘 + 버프/상태 아이콘 | 16×16 ~ 24×24 | ~15종 | HUD·V2 최소화 뷰·자원 탭 공용 |
| | 0구간 감정 재료 2종 + 도감 항목 5종 | 32×32 | 5종 (`codex_ch0.json` 실측) | `mat_joy_letter`, `mat_joy_candle` 등 |
| **UI 프레임·폰트** | 스팀펑크 9-Slice 세트 (패널·카드·버튼 3상태·탭·진행 막대·말풍선·툴팁·슬라이더) | 24×24 ~ 48×48 (9-slice) | ~12파츠 | 모든 Control 장면(`.tscn`) 공용 테마 |
| | 도트/가독성 한글 폰트 (`TTF`/`OTF`) | — | 1~2종 | 상업용 무료(둥근모꼴/갈무리 등) 우선 검토 |

- **수직 슬라이스 합계 요약**: 캐릭터(주연 2 + 조연 3 + 배경 3), 열차 외부 4칸 + 내부 4칸 + 조율 장치, 바이옴 1종(6층 + 3역 + 4소품), 파티 무대 4종, 아이콘 ~20종, UI 9-Slice ~12파츠.

### 2.2 2단계 — 본편 전체 (0~6구간, 3대 바이옴 · 감정 7+1종) 추가 증분

| 분류 | 추가 항목 | 수량 추정 | 비용 절감 전략 |
|---|---|---|---|
| 본편 추가 바이옴 | 강철 산업 협곡(3~4구간), 에테르 부유 궤도(5~6구간) | 2종 (각 6층 + 역 파츠 4~5 + 소품 4) | 고가선/승강장 구조 레이아웃 재활용, 텍스처·팔레트 교체 |
| 기차 스킨 | 중장갑 철제 스킨, 백은 에테르 스킨 | 2세트 (각 4칸) | 기본 열차 애니메이션·바퀴 마스크 공유 |
| 소녀 표정 확장 | 호기심·즐거움·슬픔·분노·두려움·사랑·후회 초상화 | +7종 | 기본 얼굴·머리 레이어 고정, 눈·입·눈빛만 교체 |
| 추가 승무원/승객 | 1~6구간 주요 승무원·사연 승객 | 초상화 15~25종, 미니 전신 10~15종 | 54개 사연 전부 고유 스프라이트 대신 **파츠 조합(머리/의상/색 팔레트) 풀**로 다양성 확보 |
| 도감·재료·장식 | 감정 재료 14종+, 도감 유물 30종+, 장식품 | ~50종 (32×32) | |
| 확장 바이옴 4종(DLC) | 유리온실·모래시계 사막·설원 빙하·지하 시계도시 | 바이옴 4종 + 스킨 4세트 | 출시 후 업데이트 범위로 분리(`BIOME_PROPOSALS.md`) |

---

## 3. 예상 제작·외주 비용 (추정 범위)

> 아래 금액은 2026년 기준 국내 인디 외주(크몽·아트머그·개인 작가) 및 글로벌 프리랜서(PixelJoint·Fiverr·Upwork) 시세를 바탕으로 한 **추정 범위**다. 실제 견적은 작가 경력·애니메이션 프레임 수·수정 횟수·상업 저작권(매절 여부)에 따라 ±30~50% 달라질 수 있다.

### 3.1 수직 슬라이스(0구간) 항목별 외주 단가 추정 (방식 A: 100% 프로 외주 기준)

| 영역 | 추정 단가(KRW) | 수량 기준 | 소계(KRW) |
|---|---|---|---|
| 주연 2명 (전신 애니메이션 + 초상화 6종 + 안경 레이어) | 30~60만 / 인 | 2명 | 60만 ~ 120만 |
| 조연 3명 + 배경 승객 3종 (초상화 6 + 미니 전신) | 10~20만 / 인 | 6종 | 45만 ~ 90만 |
| 열차 외부 4칸 + 내부 단면 4칸 + 감정 조율 장치 + 설비 | 15~35만 / 칸·세트 | 9세트 | 135만 ~ 280만 |
| 황혼 바이옴 6층 패럴랙스 + 정류장 3곳 + 예고 소품 4종 | 60~130만 / 바이옴 | 1바이옴 | 60만 ~ 130만 |
| 「기쁨」 파티 무대 + 아이콘 ~20종 + UI 9-Slice 테마 세트 | 40~90만 / 일괄 | 1세트 | 40만 ~ 90만 |
| **수직 슬라이스 합계 (방식 A)** | — | — | **약 340만 ~ 710만 원** (약 \$2,500 ~ \$5,200) |

### 3.2 제작 방식별 비교 (수직 슬라이스 vs 본편 전체)

| 방식 | 설명 | 수직 슬라이스(0구간) | 본편 전체(0~6구간) | 장단점 |
|---|---|---|---|---|
| **A. 100% 프로 도트 외주** | 전 에셋을 전문 픽셀 아티스트 1~2명에게 일괄 의뢰 | **340만 ~ 710만 원** | **1,100만 ~ 2,200만 원** | 화풍·격자 일관성 최상 / 1인 인디 초기 예산 부담 큼 |
| **B. 하이브리드 (권장)** | **주연 캐릭터·열차 외부/내부 핵심·UI 테마**만 프로 외주, 배경 패럴랙스·아이콘·소품은 AI 시안(`MOODBOARD`) 기반 리터칭·도트화 또는 Aseprite 직접 작업 | **120만 ~ 280만 원** | **400만 ~ 850만 원** | 눈에 가장 띄는 주연·열차·UI 퀄리티 확보 + 비용 60% 절감 / 오너의 검수·정리 공수 필요 |
| **C. 최소 예산 (1인 + 에셋 팩)** | 상용 도트 UI/아이콘 팩 구매 + AI 시안을 Aseprite로 직접 수동 리도트 | **10만 ~ 40만 원** (에셋·툴·폰트) | **30만 ~ 80만 원** | 현금 지출 최소 / 1인 제작 시간 대폭 증가, 화풍 통일 난이도 높음 |

---

## 4. Control 노드(`.tscn`) 전환 전수 체크리스트 (필수 이행)

> **강제 규칙 (2026-11-28 오너 지시)**:
> 1. 앞으로 새로 추가하는 모든 UI는 즉시 그리기(`CanvasItem._Draw`)로 만들지 않고 **처음부터 `game/ui/*.tscn` Control 장면**으로 작성한다.
> 2. 아래 체크리스트 13항목은 현재 남아 있는 즉시 그리기 UI의 **전수 목록**이다. 아트 투입 및 UI 개편 시 이 표를 기준으로 한 항목씩 전환하며, 항목을 완료할 때마다 **원본 `_Draw` 코드와 수동 히트박스(`Rect2`)를 삭제하고** 이 표의 상태를 `[x]`로 갱신한다.
> 3. **2D 게임 씬 렌더러 3개**(`ExteriorView.cs` + `SkyLayerRenderer.cs`, `CelebrationStage.cs`, `InteriorView.cs`의 차량 단면 Pan & Zoom 캔버스 자체)는 게임 월드 렌더링이므로 Control 전환 대상에서 제외하고 2D 스프라이트(`Texture2D`/`Sprite2D`)로 교체한다.

### 이미 전환 완료된 Control 장면 (기준 레퍼런스)
- [x] **C-00a** 오프라인 정산 배지 — `game/ui/OfflineReportBadge.tscn` + `OfflineReportBadge.cs` (Phase 3D-1a 완료)
- [x] **C-00b** 3채널 사운드 슬라이더 패널 — `game/ui/SoundPanel.tscn` + `SoundPanel.cs` (Phase 3D-2 완료)

### 전환 대상 전수 체크리스트 (총 13항목 — 누락 0건)

| ID | 상태 | 그룹 | UI 항목 | 현재 즉시 그리기 위치 (전환 후 삭제 대상) | 목표 Control 장면 | 전환 시 주의사항·검증 기준 |
|---|---|---|---|---|---|---|
| **UI-01** | [x] | A. 상시·컴팩트 | **V2 최소화 뷰 패널** (`208×64dp`) | ~~`game/Main.Draw.cs` (`DrawCollapsedMiniTab`, `DrawCollapsedInfo`)~~ (삭제 완료) | `game/ui/MiniTabPanel.tscn` + `.cs` | **완료(2026-11-28)**: 좌측 4구역 버프 바 + 우측 진행 막대·실제 도트 PNG 아이콘(`coin/gear/fuel`) 자원 현황 + 우상단 배지 Control 전환 완료 |
| **UI-02** | [x] | A. 상시·컴팩트 | **V1 중간 뷰 오버레이** (`480×160dp`, 거리·버프·자원 HUD + 말풍선 알림 + 정적 점) | ~~`game/Main.Draw.cs` (`DrawMediumView` 중 말풍선·정적 점)~~ (삭제 완료) | `game/ui/MediumOverlay.tscn` + `.cs` | **완료(2026-11-28)**: 하단 고가선 바(4구역 버프·다음 역 진행 막대·금화/톱니/연료) + 기관차 앞쪽 말풍선 알림 버튼 + 우상단 정적 점 Control 전환 완료 |
| **UI-03** | [x] | A. 상시·컴팩트 | **일반 뷰 컴팩트 HUD** (`476×114dp`) | ~~`game/Main.Draw.cs` (`DrawCompactHud`, `DrawGaugeBars`) + `Main.Layout.cs` (`_handleRect`, `_stayBtnRect`, `_exteriorBtnRect`)~~ (삭제 완료) | `game/ui/CompactHud.tscn` + `.cs` | **완료(2026-11-28)**: 도트 아이콘 3종 + 4구역 스펙트럼 비주얼라이저 + `[▲/▼]`/`[머무름]`/`[외부뷰]` Control 전환 및 원본 `_Draw`/히트박스 삭제 |
| **UI-04** | [x] | A. 상시·컴팩트 | **HUD 알림 배지 3종 + 토스트/오류 배너 + 외부 뷰 `[◀ 패널]`** | ~~`game/Main.Draw.cs` (`DrawNotificationBadges`, `DrawDialogueBadge`, `DrawStatusOrErrorBanner`, `DrawExteriorReturnButton`, `DrawDevButton`)~~ (삭제 완료) | `game/ui/HudOverlays.tscn` + `.cs` | **완료(2026-11-28)**: `[새 대화]`·`[▶ 새 장면]`·`[놓친 대사]`·`[◀ 패널]`·`[DEV]`·토스트/오류 배너 Control 전환 및 원본 `_Draw`/클릭 판정 삭제 |
| **UI-05** | [x] | B. 서사·공통 | **스토리 대화 말풍선** | ~~`game/DialogueBubble.cs` (`Draw`, `HitRect`)~~ (삭제 완료) | `game/ui/DialogueBubble.tscn` + `DialogueBubblePanel.cs` | **완료(2026-11-28)**: 0구간 초상화 PNG `TextureRect` 슬롯 추가, 자동 줄바꿈, `Collapsed`/`Medium`/컷신 시 `Visible=false` 차단 보장 |
| **UI-06** | [x] | B. 서사·공통 | **컷신 오버레이** | ~~`game/CutsceneOverlay.cs` (`Draw`, `DrawPortrait`, 수동 히트박스)~~ (삭제 완료) | `game/ui/CutsceneOverlay.tscn` + `CutscenePanel.cs` | **완료(2026-11-28)**: 0구간 초상화 PNG + 2D `CelebrationStage` 레이어 분리 + 양옆 무대 투명 클릭 차단기(`StageLeftBlocker`/`StageRightBlocker`) 유지 |
| **UI-07** | [x] | B. 서사·공통 | **호버 툴팁** | ~~`game/HoverTooltip.cs` (`Draw`, 줄바꿈 캐시)~~ (삭제 완료) | `game/ui/HoverTooltip.tscn` + `HoverTooltipPanel.cs` | **완료(2026-11-28)**: `PanelContainer` 자동 크기 + 창 경계 반전/클램핑 + 드래그/접힘 시 자동 숨김 |
| **UI-08** | [x] | C. 확장 5탭 | **확장 뷰 공통 크롬 (5탭 헤더 + 우측 3버튼)** | ~~`game/Main.Draw.cs` (`DrawExpandedChrome`, `DrawTab` 등) + `Main.Layout.cs` (`_tab*Rect`, `_panel*Rect`, `_expandedCloseRect`)~~ (삭제 완료) | `game/ui/ExpandedShell.tscn` + `.cs` | **완료(2026-11-28)**: 5탭 버튼·미확인 점·중앙 요약/토스트·지속 오류 스트립·`[머무르기]`·`[외부 뷰]`·`[▼]` Control 전환 |
| **UI-09** | [x] | C. 확장 5탭 | **구역 상세 탭 UI + 감정 조율 장치 카드** | ~~`game/InteriorView.cs` (푸터/버튼 부분), `game/EmotionTunerView.cs`~~ (삭제 완료) | `game/ui/InteriorPanel.tscn`, `game/ui/EmotionTunerCard.tscn` | **완료(2026-11-28)**: Pan & Zoom 차량 단면만 2D 유지, 하단 4액션 버튼·구역 헤더·[뷰 리셋]·감정 조율 카드 Control 전환 완료 (**13/13 전수 전환 완결!**) |
| **UI-10** | [x] | C. 확장 5탭 | **일지 탭** | ~~`game/JournalView.cs`~~ (파일 삭제 완료) | `game/ui/JournalTab.tscn` + `.cs` | **완료(2026-11-28)**: 필터 4종·`[모두 읽음]`·핵심 사연 진행 카드·네이티브 `ScrollContainer` 목록/대사 전문·컷신 다시 보기 |
| **UI-11** | [x] | C. 확장 5탭 | **승무원 관리 탭** | ~~`game/CrewView.cs`~~ (파일 삭제 완료) | `game/ui/CrewTab.tscn` + `.cs` | **완료(2026-11-28)**: 0구간 도트 초상화 `TextureRect` 적용 승무원 목록·상세 카드·4구역 배치 보드 |
| **UI-12** | [x] | C. 확장 5탭 | **자원 효율 탭** | ~~`game/ResourceView.cs`~~ (파일 삭제 완료) | `game/ui/ResourceTab.tscn` + `.cs` | **완료(2026-11-28)**: 4그룹 키보드 리듬 버프 스펙트럼 카드 + 4×2 자원/운행 효율 카드 + 호버 툴팁 연동 |
| **UI-13** | [x] | C. 확장 5탭 | **도감 탭** | ~~`game/CodexView.cs`~~ (파일 삭제 완료) | `game/ui/CodexTab.tscn` + `.cs` | **완료(2026-11-28)**: 필터 3종·페이지 전환·도트 PNG `TextureRect`(미매핑 시 `CodexIconDrawer` 폴백)·상세 감상문 `ScrollContainer` |

### 4.1 권장 전환 순서 (점진 전환 4단계 — 한 번에 다 바꾸지 않는다)
1. **1차 (공통 테마 + 작은 독립 UI)**: 스팀펑크 `Theme`(`game/ui/clockwork_theme.tres`, 9-Slice 스타일박스 + 폰트) 구축 → **UI-07(툴팁) → UI-01(V2 최소화 뷰) → UI-02(V1 중간 뷰 알림)**.
2. **2차 (상시 HUD + 서사 오버레이)**: **UI-03(컴팩트 HUD) → UI-04(배지·토스트) → UI-05(대화 말풍선) → UI-06(컷신 오버레이)**. (이 시점에 주연·조연 초상화 PNG 투입!)
3. **3차 (확장 5탭 셸 + 단순 탭)**: **UI-08(확장 셸) → UI-10(일지) → UI-12(자원 효율) → UI-13(도감) → UI-11(승무원)**.
4. **4차 (복합 탭)**: **UI-09(구역 상세 UI + 감정 조율 카드)** — 2D 차량 단면과 UI 레이어 분리 완료.

### 4.2 항목별 완료(DoD) 검증 규칙
각 `UI-XX` 항목은 아래 4가지를 모두 만족해야 `[x]`로 체크한다:
1. 해당 UI가 `game/ui/*.tscn` Control 장면으로 렌더링·입력 처리되며, `Theme` 리소스를 통해 폰트·색·9-Slice 프레임이 일괄 적용된다.
2. 기존 `Main.Draw.cs`/`Main.Layout.cs`/`Main.Input.cs`에 남아 있던 대응 `_Draw` 메서드와 수동 히트박스 `Rect2`가 제거된다.
3. `.\tools\run_checks.ps1` + `.\tools\run_checks.ps1 -Tier godot` 전부 PASS, 게임 빌드 경고 0.
4. 1080p 100% 및 720p 125%에서 `--dev-shot` 또는 실기 확인으로 잘림·겹침·유령 클릭 없음 확인.

---

## 5. Claude 교차 검토 반영표 (2026-11-28)

- 원문 보고서: `docs/ai-log/assets/control-ui-conversion/cross_review_claude_v1.md` (Claude Opus 5.5 + 하위 에이전트 3개, 대상 `3d3cd3d..229a645`, 총 29건: 높음 3·중간 12·낮음 14)

| # | 심각도 | 지적 요지 | 처리 | 이유·위치 |
|---|---|---|---|---|
| 1-1 | **높음** | `EmotionTunerCard`가 우클릭·휠클릭까지 삼킴 | **반영** | `EmotionTunerCard.cs`: 좌클릭·휠만 소비, 우클릭·휠클릭을 `ContextMenuRequested`/`MiddleClickRequested`로 전달(`ActionButton` 포함), `Main.Persistence.cs` 연결 |
| 1-2 | **높음** | `CutscenePanel`에서 휠클릭 → Collapsed 미동작 | **반영** | `CutscenePanel.cs`: `MiddleClickRequested` 추가, 카드·본문·무대 차단기 2개·버튼 3개 연결 → `Main.Persistence.cs` `CycleViewByMiddleClick` |
| 1-3 | 중간 | `CrewTab`/`CodexTab` 동적 카드가 우클릭·휠클릭 삼킴 | **반영** | `CrewTab.cs:292`, `CodexTab.cs:349`: 좌클릭 외 이벤트 `OnPassthroughGuiInput` 호출 |
| 1-4 | 중간 | `CodexTab` `DetailView`가 Stop이라 전달 차단 | **반영** | `CodexTab.tscn:85`: `mouse_filter = 1`(Pass)로 변경 |
| 1-5 | 낮음~중간 | 탭 내 고정 버튼에 우클릭·휠클릭 전달 누락 | **반영** | `JournalTab.cs`, `CrewTab.cs`, `CodexTab.cs`, `InteriorPanel.cs` 고정 버튼에 `OnPassthroughGuiInput` 연결 |
| 1-6 | 중간 | `ApplyState` 끝에서 `UpdateControlUiLayout` 미호출(1프레임 지연) | **반영** | `Main.Layout.cs:166`: `ApplyState` 끝에서 `UpdateControlUiLayout(0f)` 호출 |
| 1-7 | 낮음 | 컷신 중 HUD/배지 우클릭이 메뉴를 열 수 있음 | **반영** | `Main.Input.cs`: `ShowViewContextMenu()`에 `if (_cutscene.IsActive) return;` 가드 추가 |
| 1-8 | 낮음 | Stop Control 클릭 시 사운드 패널 바깥 클릭 닫기 누락 | **반영** | `Main.Input.cs`: `_Input`에서 툴팁 숨김 및 사운드 패널 바깥 클릭 닫기 처리 |
| 1-9 | 낮음 | 미사용 상수 `HandleHitDp` 잔존 | **반영** | `Main.cs`: 미사용 `HandleHitDp` 제거 |
| 1-10 | 낮음 | 단면 드래그 중 튜너 카드/[뷰 리셋] 통과 시 팬 중단 가능 | **보류(실기 확인)** | 실기 체감 확인 후 필요 시 드래그 캡처 보강 |
| 2-1 | 중간 | `UpdateState` 매 프레임 테마 오버라이드 재호출 | **반영(핵심)** | `CompactHud.cs`: 연료 색상·버튼 강조 캐시 가드로 변경 시에만 오버라이드 호출 |
| 2-2 | 낮음 | 문자열 → `StringName` 매 프레임 할당 | **반영(핵심)** | `CompactHud.cs`: `static readonly StringName` 상수 도입 |
| 2-3 | 낮음 | 배율 변경 시 일부 장면 `StyleBox` 미Dispose | **미반영(경미)** | 배율 변경이 드물고 `_ExitTree`에서 전량 해제되어 실제 누수 없음(추후 정리) |
| 2-4 | 낮음 | `Main.Persistence.cs` 람다 구독 2건 `-=` 없음 | **미반영(경미)** | 발행자가 `Main` 자식으로 수명 동일(실제 누수 없음 확인됨) |
| 2-5 | 낮음(잠재) | `_ExitTree` 해제 vs `_Ready` 구독 비대칭 | **미반영(잠재)** | 현재 트리 재부착 경로 없음 |
| 3-1 | 중간 | `HoverTooltipPanel`이 낮은 창에서 밖으로 잘림 | **반영** | `HoverTooltipPanel.cs`: 창 높이 초과 시 `Meta` → `Live` 순 축약 |
| 3-2 | 중간 | `EmotionTunerCard`가 `[뷰 리셋]`·하단 푸터를 가림 | **반영** | `EmotionTunerCard.cs`: 상단 `topLimitY` 제한 및 높이 부족 시 `_noteLabel` 숨김 |
| 3-3 | 중간 | `DialogueBubblePanel` 긴 3줄 대사 아래 잘림 가능 | **반영** | `DialogueBubblePanel.cs`: 폭 설정 후 `GetCombinedMinimumSize().Y` 반영 |
| 3-4 | 중간 | 720p Docked에서 말풍선이 `[▶ 새 장면]`·일지 배지 덮음 | **반영** | `Main.Layout.cs`: 말풍선 표시 중 Docked 배지 우측 한계를 말풍선 좌측으로 제한 |
| 3-5 | 중간 | 오프라인 정산 배지와 말풍선 우상단 겹침 | **반영** | `Main.Persistence.cs`: 겹칠 때 오프라인 배지를 말풍선 왼쪽으로 이동 |
| 3-6 | 중간 | 720p Docked에서 상태 배너가 HUD 윗줄 덮음 | **반영** | `Main.Persistence.cs`: HUD 위 여백 부족 시 HUD 오른쪽 상단으로 배치 |
| 3-7 | 낮음 | 좁은 화면에서 2D 깃발 장식이 컷신 카드 아래 깔림 | **보류(실기 확인)** | 720p 실기 확인 후 필요 시 조정 |
| 3-8 | 낮음 | 720p 컷신 카드 최소 높이 여유 4px | **보류(실기 확인)** | 720p 실기 확인 후 필요 시 초상화 축소 |
| 3-9 | 낮음 | `HoverTooltipPanel` autowrap 첫 프레임 높이 오차 가능 | **보류(실기 확인)** | 실기에서 튐 관찰 시 보강 |
| 3-10 | 낮음 | `HoverTooltipPanel` 제목·태그 clip 없음 | **반영** | `HoverTooltipPanel.cs`: `_titleLabel`/`_tagLabel` `ClipText = true` |
| 3-11 | 낮음 | `WM_DPICHANGED` 실시간 반영 미확인 | **보류(실기 확인)** | 기존 `VIEW_RENDER_STUDY` 4.4절 알려진 제약과 동일 |
| 4-1 | **높음** | 다중 역 스냅 시 `profileWidth` 누락으로 중간 뷰 정류장 튐 | **반영** | `ExteriorView.cs:130`: `SnapToCurrentState(sim, scale, viewportSize, profileWidth)` 전달 |
| 4-2 | 중간 | 정류장 상단 역명판이 중간 뷰 160dp를 초과 | **반영** | `Main.cs:102`: `MediumSizeDp = new(480, 184)`로 상향(아트 3세트 `166dp` 정류장 포함 수용) + `V1_V2_TECH.md` 갱신 |
| 4-3 | 낮음 | 중간 뷰 역 실루엣 시차 분리 | **보류(실기 확인)** | 실기 감상 후 시차 축소 여부 결정 |
| 4-4 | 낮음 | `ComputeLocomotiveCameraShiftX` 열차 폭 중복·Clamp 누락 | **반영** | `ExteriorView.cs`: `ComputeTrainTotalWidth` 통합 + `Mathf.Max(12f * scale, ...)` Clamp 공유 |
| 4-5 | 낮음 | 도착 연출 중 작업 영역 폭 변경 시 프로파일 변동 | **수용(문서화)** | 드문 OS 이벤트로 수용, `V1_V2_TECH.md` 3.2절 기록 |
| 4-6 | 낮음(문서) | `V1_V2_TECH.md` 3.2절이 구 `CenterX=0` 서술 | **반영** | `docs/V1_V2_TECH.md` 3.2절 카메라 오프셋 방식으로 갱신 |
