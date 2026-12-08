# 장기 방치 동반자 콘텐츠 5종 기술 설계서 (`A-1`, `A-2`, `A-3`, `B-5`, `C-6`)

- 작성일: 2026-12-08
- 대상 범위: 첫 감정 「기쁨」 해금 이후(0구간 수직 슬라이스 완결 후) 장기 방치 플레이 유지 콘텐츠
- 상태: **초안 (다른 AI 교차 검토 대기 — 구현 전)**

---

## 1. 설계 전제와 불변 계약

1. **경제·스토리 무침해**: `EconomyRules`의 공식·시뮬레이션 기준선(`tools/economy_sim.expected.txt`)과 `StoryEngine`의 0구간 진행 흐름을 깨지 않는다.
2. **비침습 동반자 원칙**: 모든 신규 콘텐츠는 작업 중 포커스를 뺏지 않으며(`NOACTIVATE`), 키 내용(문자)은 절대 수집하지 않고 물리 키 카운트만 사용한다.
3. **세이브 하위 호환**: 기존 `SaveGameSnapshot`을 그대로 로드할 수 있도록 신규 상태는 모두 nullable/기본값 필드로 `CompanionStateSnapshot` 블록에 격리한다.
4. **Control UI 규약**: 신규 UI는 모두 `game/ui/*.tscn` Control 장면 + `Galmuri11` 테마로 작성하며, `ExpandedShell` 최상위 5탭 개수는 늘리지 않는다(헤더 폭 압박 방지).
5. **Core / Game 계층 분리**: 확률·타이머·롤오버·해금 판정·카탈로그 검증은 모두 `src/DesktopRail.Core/Companion/`(Godot 비의존)에 두고 xUnit으로 검증한다.

---

## 2. 항목별 상세 설계

### 2.1 A-1. 현실 시각 연동 하늘 + 희귀 날씨

#### 목표
- 황혼 고정 배경에서 벗어나, 현실 시각에 맞춰 하루의 분위기 변화를 느끼고 드물게 찾아오는 날씨(비·반딧불이·유성우)로 켜두는 재미를 높인다.

#### Core (`src/DesktopRail.Core/Companion/AtmosphereDirector.cs`)
- **시각 모드(`SkyTimeMode`)**:
  - `FixedTwilight` (기본값, 0구간 서사 감성 보존)
  - `RealTime` (현실 `DateTime.Now` 연동 — 「기쁨」 해금 시 자동 안내하거나 우클릭 설정에서 언제든 전환 가능)
- **4구간 시간대(`DayPhase`)**:
  - `Morning` (06:00~10:59): 연한 아침 안개 + 차가운 살구/하늘빛 틴트
  - `Day` (11:00~16:59): 맑고 밝은 낮빛(단, 하단 바 눈부심 방지 휘도 상한 유지)
  - `Twilight` (17:00~20:59): 기존 황혼 팔레트 그대로(`tint = White`)
  - `Night` (21:00~05:59): 깊은 남색 별밤 + 별 반짝임 가중 + 열차 창문/전조등 밝기 강조
  - 구간 경계(±30분)는 선형 보간(`BlendFactor 0..1`)으로 급격한 색 전환을 막는다.
- **희귀 기상(`WeatherKind`)**:
  - `Clear` (기본), `LightRain` (전 시간대), `Fireflies` (`Twilight`/`Night`), `MeteorShower` (`Night`)
  - `WeatherDirector`: `Update(dt, dayPhase, rng)` — `Clear` 유지 18~35분 뒤 조건 맞는 희귀 기상을 4~8분간 발동. 기상 전환 시 `fade 0..1`을 4초간 보간.

#### Game (`game/SkyLayerRenderer.cs`, `game/ExteriorView.Effects.cs`, `game/AudioController.cs`)
- **팔레트 모듈레이트**: 신규 바이옴 PNG를 대량 제작하지 않고, 기존 6층 배경(`sky`·`cloud`·`far_horizon`·`city`)에 시간대별 `Modulate` + 상단 그라데이션 틴트를 곱해 구현한다.
- **날씨 파티클**:
  - `LightRain`: 빗줄기 대각선 라인(속도 비례 기울기) + 레일 위 1~2px 빗방울 튀김 + `AudioController`에 보조 ASMR 레이어(`asmr_rain_loop.wav`, 기존 ASMR 볼륨 연동).
  - `Fireflies`: 전경/중경에 천천히 부유하며 명멸하는 황록색 2px 점 10~14개.
  - `MeteorShower`: 밤하늘 최상층에 4~7초 간격으로 사선 꼬리를 그리며 떨어지는 유성 1개.
- **설정 위치**: 우클릭 메뉴 `표시 · 환경 설정` 하위에 `하늘 시간대(황혼 고정 / 현실 시각)` 체크 항목 추가.

---

### 2.2 A-2. 포모도로 "집중 주행" 모드 & 오늘의 타자 리포트

#### 목표
- 데스크탑 작업자의 실제 루틴(집중/휴식)을 열차 운행과 자연스럽게 연결하고, 하루의 타자·운행 기록을 부담 없는 요약으로 제공한다.

#### Core (`src/DesktopRail.Core/Companion/FocusTimer.cs`, `DailyStatsTracker.cs`)
- **포모도로 상태 머신(`FocusTimer`)**:
  - 상태: `Idle` / `Focusing` / `Break` / `Paused`
  - 프리셋: `25분 집중 / 5분 휴식` (기본), `50분 집중 / 10분 휴식`
  - **벽시계 기반 경과**: 시뮬레이션 배속(`--dev-speed` 등)과 무관하게 **실제 벽시계 `rawDelta`** 로만 카운트한다.
  - **열차 연동(비침습)**:
    - 집중 시작/진행 중: 열차 경제·속도 공식은 건드리지 않는다.
    - 집중 완료 시: `FocusCompleted` 이벤트 발행 → 기적 SFX + 태엽 소녀의 짧은 휴식 권유 말풍선(일상 대화 경로) + 누적 집중 횟수 `+1`. (선택 옵션: "휴식 시작 시 다음 역 머무르기 자동 예약").
    - 휴식 완료 시: `BreakCompleted` 이벤트 발행 → 부드러운 차임 SFX + 선택적 재시작 안내.
- **오늘의 타자·운행 리포트(`DailyStatsTracker`)**:
  - 저장 필드(`DailyStatsSnapshot`): `DateKey (yyyy-MM-dd)`, `KeystrokesToday`, `FocusSessionsCompleted`, `FocusMinutesToday`, `StopsToday`, `DistanceUnitsToday`.
  - 로컬 날짜가 바뀌면 `DateKey`를 갱신하고 카운터를 0으로 롤오버(직전 1일 요약은 선택 보관 가능).

#### Game UI
- **타이머 표시**: `FocusTimer.State != Idle`일 때만 `CompactHud` 상단 또는 `HudOverlays` 좌측 상단(`StatusBanner`와 비충돌 위치)에 작은 `FocusTimerChip.tscn` (`🍅 18:42 [일시정지][중지]`) 표시. 최소화 뷰에서는 진행 막대 옆에 `18m` 압축 표기.
- **진입 경로**: 우클릭 메뉴 `상호작용` 그룹에 `집중 주행 (25/5)` / `집중 주행 (50/10)` / `집중 종료` 서브메뉴 추가.
- **오늘의 리포트 표시**: `ResourceTab.tscn` 하단 카드에 "오늘의 운행 기록 (타자 · 집중 · 정차)" 섹션 추가(새 탭 신설 없음).

---

### 2.3 A-3. 승무원 · 소녀 자율 미니 잡담

#### 목표
- 플레이어가 직접 `[대화]`를 누르지 않아도, 가끔 열차 안에서 승무원들과 태엽 소녀가 살아 숨 쉬는 듯한 짧은 한마디가 스쳐 지나가게 한다.

#### Core (`src/DesktopRail.Core/Companion/AmbientChatterScheduler.cs`)
- **데이터**: `game/data/chatter_ch0.json` (또는 `girl_chat.json`에 `"autonomous": true` 플래그 추가 — 교차 검토 시 택일).
  - 1줄(최대 2줄) 짧은 대사: 브람·클라라·마르타·과학자·소녀 조합 + 마일스톤 트리거(오늘 1,000/3,000타 달성, 비/유성우 시작, 포모도로 완료).
- **발동 조건(엄격한 방해 금지)**:
  - 기본 간격: `8~14분` 무작위 쿨다운.
  - 차단 조건: 컷신 활성, 스토리 대화 대기/열림, 수동 일상 대화 열림, 최소화/중간 뷰, 부재 모드(`IsAway`), 설정에서 `자율 잡담 끄기` 선택 시 발동 안 함.
  - **표시 방식**: 대형 `DialogueBubblePanel`을 쓰지 않고, **열차 위 작은 반투명 미니 말풍선(`MiniChatterBubble.tscn`, 클릭 투과 `MouseFilter=Ignore`, 7초 후 자동 페이드아웃)** 으로 띄워 작업을 전혀 방해하지 않는다.
  - **일지·세이브 무부작용**: 일지에 쌓이지 않고, 놓친 대사 배지도 올리지 않는다.

---

### 2.4 B-5. 오르골 악보 수집 (BGM 교체 주크박스)

#### 목표
- 첫 감정 해금 이후 쌓이는 금화·톱니에 감성적 소비처를 제공하고, 오래 켜두는 동안 BGM 피로도를 낮춘다.

#### Core (`src/DesktopRail.Core/Companion/MusicBoxCatalog.cs`)
- **악보 정의(`MusicTrackDef`)**: `Id`, `Title`, `Description`, `OggPath`, `WavPath`, `UnlockType (Default / Shop / Achievement)`, `CoinCost`, `GearCost`, `AchievementKey`.
- **초기 구성(예시 4곡)**:
  1. `bgm_main` ("황혼 고가선의 오르골" — 기본 해금)
  2. `bgm_rainy_station` ("비 오는 벽돌 우편소" — 상점 구매: 금화 1,200G + 톱니 40)
  3. `bgm_starlight_viaduct` ("별밤의 고가선" — 상점 구매: 금화 2,400G + 톱니 80)
  4. `bgm_morning_clockwork` ("아침 태엽 왈츠" — 업적 해금: 집중 주행 3회 또는 「기쁨」 해금)
- **상태 저장**: `CompanionStateSnapshot`에 `UnlockedTrackIds`, `SelectedTrackId`, `ShuffleTracks` 저장.
- **오디오 연동(`AudioController.cs`)**:
  - `SelectBgmTrack(string trackId)` 호출 시 현재 BGM을 0.8초 크로스페이드(또는 페이드아웃→교체→페이드인)로 전환. 파일 누락 시 기본 `bgm_main`으로 안전 폴백.
- **UI**:
  - 재생·선택: `SoundPanel.tscn` 하단에 `♫ 오르골: [◀] 트랙명 [▶] [셔플]` 1줄 추가.
  - 구매: `InteriorPanel.tscn` 공방 구역 카드(또는 `SoundPanel` 내 잠금 트랙 클릭 시 즉시 구매 확인)로 연결.

---

### 2.5 C-6. 희귀 풍경 목격 & 엽서 도감

#### 목표
- 주행 배경을 바라보다가 드문 풍경을 발견하는 소소한 설렘과 수집 목표를 제공한다.

#### Core (`src/DesktopRail.Core/Companion/RareSightingDirector.cs`, `PostcardCatalog.cs`)
- **희귀 풍경 4종(`RareSightingDef`)**:
  1. `sighting_airship_fleet` ("황동 비행선 편대" — 전 시간대, 원경)
  2. `sighting_migratory_birds` ("노을빛 철새 떼" — 아침·낮·황혼, 중경)
  3. `sighting_night_fireworks` ("시계탑 너머 불꽃놀이" — 별밤, 원경)
  4. `sighting_express_pass` ("반대편 급행열차 교차" — 전 시간대, 근경 레일 너머)
- **발동·수집 규칙**:
  - 주행 중 `15~25분` 간격으로 조건에 맞는 희귀 풍경 1종이 `12~18초`간 배경을 가로질러 통과.
  - **수집 방식(열린 결정 #2)**:
    - A안: 통과 중 배경의 희귀 요소를 클릭해 수집(발견의 손맛) + 이미 1회 이상 놓친 경우 자동 힌트.
    - B안: 일반/확대/중간 뷰로 화면에 켜둔 상태에서 통과를 지켜보면 자동 수집(완전 방치 친화) + 클릭 시 즉시 소녀 코멘트.
- **도감 UI**:
  - 기존 `CodexTab.tscn` 상단에 필터 버튼 추가(`물건 | 승객 | 풍경 엽서`) → 최상위 5탭 구조 유지.
  - 수집된 엽서는 썸네일 + 발견 시각 + 태엽 소녀의 한 줄 감상문 표시.

---

## 3. 세이브 스냅샷 확장안 (`Snapshots.cs`)

```csharp
public sealed record CompanionStateSnapshot
{
    public string SkyTimeMode { get; init; } = "fixed_twilight"; // "fixed_twilight" | "real_time"
    public bool AutonomousChatterEnabled { get; init; } = true;
    public int FocusWorkMinutes { get; init; } = 25;
    public int FocusBreakMinutes { get; init; } = 5;
    public bool FocusAutoStayOnBreak { get; init; } = false;
    public DailyStatsSnapshot DailyStats { get; init; } = new();
    public List<string> UnlockedTrackIds { get; init; } = new();
    public string? SelectedTrackId { get; init; }
    public bool ShuffleTracks { get; init; }
    public List<string> DiscoveredPostcardIds { get; init; } = new();
}
```
- `SaveGameSnapshot`에 `public CompanionStateSnapshot? Companion { get; init; }` 추가.
- 구 세이브 로드 시 `Companion == null` → 기본값으로 안전 초기화(`SaveGameSnapshot.SchemaVersion` 유지 또는 호환 상승).

---

## 4. 구현 단위 분할 및 순서 (제안)

1. **단위 1 — `A-1` 현실 시각 하늘 + 희귀 날씨**: Core(`AtmosphereDirector`·`WeatherDirector`) + `SkyLayerRenderer` 틴트 + 빗줄기/반딧불이/유성우 + 빗소리 ASMR.
2. **단위 2 — `A-2` 포모도로 집중 주행 + 오늘의 타자 리포트**: Core(`FocusTimer`·`DailyStatsTracker`) + `FocusTimerChip.tscn` + `ResourceTab` 리포트 카드 + 스냅샷 연동.
3. **단위 3 — `A-3` 승무원·소녀 자율 미니 잡담**: Core(`AmbientChatterScheduler`) + `MiniChatterBubble.tscn` + 마일스톤 연동.
4. **단위 4 — `B-5` 오르골 악보 수집 & 주크박스**: Core(`MusicBoxCatalog`) + 신규 BGM 3곡(합성 임시 WAV 또는 최종 음원) + `AudioController` 전환 + `SoundPanel` UI.
5. **단위 5 — `C-6` 희귀 풍경 목격 & 엽서 도감**: Core(`RareSightingDirector`·`PostcardCatalog`) + 배경 연출 4종 + `CodexTab` 엽서 필터.

---

## 5. 열린 결정 후보 (교차 검토 후 오너에게 확인)

1. **`A-1` 기본값**: 처음 시작할 때부터 `RealTime`으로 둘지, 0구간은 `FixedTwilight`으로 두고 「기쁨」 해금 시 `RealTime` 전환을 안내할지.
2. **`C-6` 엽서 수집 방식**: 클릭 수집(A안) vs 화면에 켜둔 상태면 자동 수집 + 클릭 시 소녀 코멘트(B안).
3. **`B-5` 오르골 음원**: 1차로 `gen_placeholder_audio.py` 스타일 합성 오르골 루프 3곡을 넣어 기능을 먼저 완성할지, 외부 무료/제작 음원을 먼저 구해 넣을지.
4. **`A-3` 데이터 위치**: 기존 `girl_chat.json`에 `autonomous` 플래그를 얹을지, 별도 `chatter_ch0.json`으로 분리할지.
