# 방치형 · 데스크탑 프렌드 지속 콘텐츠 리서치 종합 (2026-12-09)

## 1. 조사 개요
- 조사 방식: 저추론 모델(`gemini-3.5-flash-lite`) 서브에이전트 2개 병렬 웹 검색(`search_web`) + *On-Together* / *Desktop Mate* / *Ropuka's Idle Island* / *Tiny Pasture* 보완 검색.
- 대상:
  1. **데스크탑 프렌드 · 코지 생산성 동반자류**: *Spirit City: Lofi Sessions*, *Virtual Cottage*, *gogh: Focus with Your Avatar*, *Chill Pulse*, *Weyrdlets*, *Desktop Mate*, *Bongo Cat (Steam)*, *Chill with You: Lo-Fi Story*, *On-Together: Virtual Co-Working*
  2. **하단 도킹 · 데스크탑 방치형류**: *Rusty's Retirement*, *Ropuka's Idle Island*, *Cornerpond*, *Tiny Pasture*, *Whimside*, *Chillquarium*, *Gourdlets*, *My Little Life*, *Desktopia*, *Fischer's Fishing Journey*

---

## 2. 장르별 지속적 콘텐츠 유형 분류표

| 콘텐츠 유형 | 핵심 작동 방식 | 대표 사례 | 자극하는 심리적 동기 |
|---|---|---|---|
| **① 생산성-보상 순환** | 포모도로·투두·습관·알람 완료 시 인게임 XP/재화 지급 | *Spirit City*, *Virtual Cottage*, *gogh*, *Weyrdlets*, *On-Together* | 현실 업무 성취감 + 게임 진행 동시 충족 |
| **② PC 입력 연동 보상** | 실제 키보드 타자·마우스 클릭 횟수 누적마다 전리품 상자/코스메틱 드랍 또는 반응 애니메이션 | *Bongo Cat*, *Desktop Mate*(창/커서 상호작용) | 일상 PC 작업 자체를 놀이/수집으로 전환 |
| **③ 사운드스케이프 / 개별 ASMR 믹서** | 로파이 BGM + 빗소리·모닥불·바람·선로 등 다수의 환경음 볼륨을 개별 조합·저장 | *Spirit City*, *Virtual Cottage*, *Chill Pulse*, *Ropuka's Idle Island*, *On-Together* | 게임이 아니라 '작업 필수 유틸리티'로 상시 실행 |
| **④ 조건부 희귀 스폰 · 도감 · 변종/색변이** | 시간대·날씨·BGM/ASMR·캐릭터 행동 조합에 따라 숨겨진 정령/생물 스폰(수수께끼 해금), 변종/색변이 등급, 천장·승급 보너스 | *Spirit City*(SpiritDex), *Chillquarium*(Painted/Golden/Rainbow, 천장), *Cornerpond*, *Whimside*(유전 교배), *Rusty's Retirement*(거대 작물) | 수수께끼 실험, 도감 완성욕, 우연한 발견의 기대감 |
| **⑤ 공간·아바타·소품 커스터마이징** | 수집/구매한 가구·식물·소품·스킨을 작업 창 안 자기 공간에 배치·꾸미기 | *Spirit City*, *gogh*, *Rusty's Retirement*(150+ 데코), *Gourdlets*, *Ropuka's Idle Island*(모자/의자/나무), *My Little Life*, *Tiny Pasture* | '나만의 아늑한 디지털 공간' 소유감과 표현 |
| **⑥ 비정기 방문객 · 돌발 이벤트 · 일상 반응** | 기차/포탈로 오는 방문객, 계절/주말/특별 이벤트, 랜덤 상인, 클릭 상호작용(쓰다듬기/스파크) | *Gourdlets*(기차 방문객), *Desktopia*(상인/재해), *Whimside*(포탈 퀘스트), *Rusty's Retirement*(거대 작물·시즌 맵), *Desktop Mate* | 반복 배경에 예측 못 한 생활감과 작은 서프라이즈 |
| **⑦ 관계 · 일상 루틴 · 서사 진행** | 함께 작업한 시간/누적에 따라 호감도·신뢰도 상승, 캐릭터의 자율 루틴과 잔잔한 대화·스토리 해금 | *Chill with You: Lo-Fi Story*, *Chill Pulse*, *My Little Life*(직업·소원) | 도구를 넘어선 정서적 동반자 애착 |
| **⑧ 비동기·멀티 코워킹 / 크로스오버** | 최대 16인 스터디룸, 아바타 이모트, 타 게임 콜라보 해금 | *gogh*, *Bongo Cat*, *On-Together*, *Ropuka × Tiny Pasture* | 혼자 일할 때의 고립감 해소 |

---

## 3. 우리 게임(`DesktopRail: Clockwork`) 현재 보유 현황 vs 갭(Gap) 매핑

### 이미 구현된 5종 동반자 콘텐츠 (`COMPANION_CONTENT_TECH.md`)
1. **`A-1` 현실 시각 하늘 4구간 + 희귀 기상(`WeatherDirector`)**: `06/12/18/22` 시간대 보간, `Clear` 45~90분 뒤 `LightRain` / `Fireflies` / `MeteorShower` (25~35분).
2. **`A-2` 포모도로 집중 주행 + 일일 타자/운행 리포트(`FocusTimer`, `DailyStatsTracker`)**: `25/5`·`50/10` 등 마감 시각 기반 집중/휴식, 잠금/절전 자동 일시정지, `ResourceTab` 오늘의 기록(타자/집중 횟수·분/정차/거리).
3. **`A-3` 승무원·소녀 자율 미니 잡담 + 일상 대화(`ambient_chatter.json`, `girl_chat.json`, `AmbientChatterScheduler`)**: 시간/기상/포모도로/타자 1000타 트리거 기반 비침습 말풍선 + 클릭 일상 대화.
4. **`B-5` 오르골 악보 수집 & 주크박스(`MusicBoxCatalog`, `SoundPanel`)**: 금화 전용 3곡(3,000/5,000/8,000G), 1.2초 크로스페이드.
5. **`C-6` 희귀 풍경 목격 & 엽서 도감(`RareSightingDirector`, `PostcardCatalog`, `CodexTab`)**: 4종(비행선 3척 편대, 노을빛 철새 떼, 불꽃놀이, 급행열차 교차), 35~70분 간격, 노출 50%+ 자동 수집 또는 클릭 즉시 수집 + 소녀 코멘트.

### 아직 비어 있는 축 (Gap)
1. **환경음(ASMR) 믹서 깊이 부족**: 현재 `AudioController`는 채널 3개(ASMR/BGM/SFX) 일괄 음량 + 빗소리 자동 연동 1종뿐이라, 사용자가 직접 철도 선로음·빗소리·증기/화구·시계 태엽·바람 소리 등을 취향대로 켜고 끄며 믹싱하는 **유틸리티성 ASMR 레이어 조합**이 비어 있음.
2. **조건부/조합형 희귀 스폰(Cryptic / Seasonal) 깊이 부족**: 현재 희귀 날씨/풍경은 시간대(`DayPhase`) 조건만 있고, "비 오는 밤에만 지나가는 야광 증기선", "포모도로 집중 완료 직후/특정 오르골 재생 중 등장하는 특별 풍경이나 손님", "현실 요일·계절(주말·눈·벚꽃/낙엽) 반응" 같은 **조건 발견형 수수께끼 축**이 비어 있음.
3. **누적 마일스톤 & 장기 성장/수집 목표**: 현재 `DailyStatsTracker`는 날짜가 바뀌면 매일 0으로 초기화됨. 누적 집중 시간/누적 타자/모든 엽서·악보 수집에 따른 **장기 기념 훈장·도장·특별 엽서·소녀와의 유대/마일스톤 반응**이 없음.
4. **내 공간(객차/창가/외부 선로) 꾸미기 · 커스터마이징**: *Rusty*, *Gourdlets*, *Spirit City*, *Ropuka*에서 가장 강력한 리텐션 축인 **"내 열차/객실 창가 꾸미기"**가 현재 없음(구역 업그레이드/선실 증설만 존재).
5. **생산성 유틸리티 보조(메모/오늘의 할 일 1줄/기념일 반응)**: *Virtual Cottage*, *Spirit City*, *On-Together*처럼 작업 창에서 바로 적는 아주 가벼운 메모/오늘의 목표 한 줄이나, 정차역·승무원과 연결된 비정기 방문객/우편 배달 이벤트가 비어 있음.

---

## 4. 우리 게임 적용 추천 후보 (세계관 적합성 · 비침습 · 1인 개발 비용 기준)

### A. 소형 — 기존 시스템 확장에 바로 붙이기 좋은 후보
1. **다채널 ASMR 환경음 믹서 (`SoundPanel` 확장)**
   - **참고 사례**: *Spirit City*, *Virtual Cottage*, *Chill Pulse*, *Ropuka's Idle Island*
   - **우리 게임 적용안**: 기존 `ASMR` 슬라이더 옆/아래에 개별 토글/볼륨 4~5종(선로 주행음, 보일러 화구 불꽃, 빗소리 상시 선택, 원경 시계탑 째깍임, 밤 풀벌레/바람)을 제공해 날씨와 무관하게 원하는 소리 층을 섞어 저장할 수 있게 함.
   - **기대 효과**: "게임 보상과 무관하게 PC를 켜자마자 작업용 백색소음 앱으로 먼저 켜두는" 유틸리티 락인(Lock-in) 효과 극대화. 비용도 WAV 루프 몇 종 + `SoundPanel` 확장으로 낮음.
2. **조건부 희귀 스폰 & "발견 단서" 도감 (`CodexTab` + `RareSightingDirector`)**
   - **참고 사례**: *Spirit City* (SpiritDex 조건 조합), *Chillquarium* (변종/천장), *Fischer's Fishing Journey* (날씨/시간 연동)
   - **우리 게임 적용안**: 현재 4종 희귀 풍경에 더해, **복합 조건(시간대 × 날씨 × 오르골 트랙 또는 집중 타이머 상태 × 구간)**으로만 뜨는 희귀 풍경/변종을 추가하고 도감 잠금 칸에 짧은 수수께끼 힌트 제공.
   - **기대 효과**: 지금 있는 `pixelfx` + `RareSightingDirector` + `CodexTab` 파이프라인을 그대로 재사용하면서 "다른 시간/날씨/음악 조합을 시험해보기 위해 계속 켜두는" 동기 부여.
3. **누적 마일스톤(승차권 스탬프/장기 운행 기록) + 소녀·승무원 특별 반응**
   - **참고 사례**: *Bongo Cat* (누적 입력 보상), *Chill with You* (함께한 시간에 따른 유대감)
   - **우리 게임 적용안**: `DailyStatsTracker`가 매일 초기화하는 값과 별개로 누적 통계(총 집중 세션, 총 타자 수, 총 엽서/악보)를 `CompanionStateSnapshot`에 기록하고, 이정표마다 **소녀가 건네는 기념 스탬프·특별 대사·고유 엽서** 해금.
   - **기대 효과**: 포모도로와 키보드 입력이 매일 휘발되지 않고 "열차 여행의 누적 기록"으로 남음.
4. **초경량 "오늘의 목표 1줄 / 간이 메모" + 포모도로 연동 감성 보상**
   - **참고 사례**: *Virtual Cottage*, *Spirit City*, *On-Together*
   - **우리 게임 적용안**: `FocusTimerChip`이나 확장 뷰 한쪽에 **승차권/포스트잇 형태의 오늘 할 일 1~3줄 메모**를 두고, 체크 시 소녀/승무원이 짧은 칭찬 잡담이나 작은 스탬프로 반응.

### B. 중형 — 1구간 확장과 함께 넣으면 시너지 큰 후보
1. **객실 창가·선반 소품 꾸미기 (Interior / Exterior 데코 슬롯)**
   - **참고 사례**: *Rusty's Retirement*, *Gourdlets*, *Ropuka's Idle Island*, *Spirit City*
   - **우리 게임 적용안**: 도감 물건/기념 엽서/오르골/화분·랜턴·머그컵 등을 여관이나 공방 창가·열차 외부 지정 슬롯에 배치할 수 있고, 금화로 소품 구매 가능.
   - **기대 효과**: 장기 방치로 남아도는 금화의 상시 소비처 확보 + "나만의 열차" 애착 형성.
2. **비정기 방문객 · 플랫폼 상인 · 우편열차 이벤트**
   - **참고 사례**: *Gourdlets*(기차 방문객), *Desktopia*(상인 방문), *Tiny Pasture*
   - **우리 게임 적용안**: 특정 역 정차 시 아주 가끔 승강장에 **떠돌이 악보상/우체부/특별 손님**이 등장해 짧은 대화, 한정 엽서/소품 구매, 또는 소소한 팁 제공(놓쳐도 손해 없는 Zero-Penalty 구조).
3. **현실 계절·특별 날짜/주말 테마 연출**
   - **참고 사례**: *Rusty's Retirement*(시즌 맵), *Spirit City*
   - **우리 게임 적용안**: `DateTime.Now` 기반 현실 계절/특수일(겨울 첫눈 날씨, 주말 특별 불꽃, 심야 전용 연출 등).

### C. 우리 게임에 맞지 않아 피해야 할 것 (안티 패턴)
- **강제 QTE / 미끼·청소 등 잦은 유지보수 강요** (*Cornerpond* 대어 QTE, *Tiny Pasture* 배설물 치우기 피로감 지적): 본 게임의 "작업 방해 없는 제로 마찰 오버레이(`NOACTIVATE`)" 철학에 위배.
- **타이머 일시정지 불가 같은 과도한 강제성** (*Virtual Cottage* 일부): 실제 업무 환경에서는 잠금/회의/전화 등 변수가 많아 현재의 자동 일시정지 정책이 우월.
- **일일 출석 강박(Streak 끊김 패널티) · 유료/가챠형 과도한 파편화**: 실패 상태(Punishing state)가 생기면 사용자가 앱을 꺼버리게 됨(리서치 결과 "Zero Penalty"가 핵심 리텐션 요인).
- **멀티플레이/소셜 스터디룸**: 현재 1인 서사+오프라인 로컬 기반 구조에서 서버 비용·동기화 복잡도 대비 수직 슬라이스 및 1인 개발 범위 초과.
- **0구간 경제 공식/서사를 침해하는 보상**: 포모도로·타자 보상이 금화/톱니/연료 균형을 무너뜨리지 않도록 코스메틱·수집·감성 영역에 한정해야 함(기존 `COMPANION_CONTENT_TECH.md` 원칙 유지).
