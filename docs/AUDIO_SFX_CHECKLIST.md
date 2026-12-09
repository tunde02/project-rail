# 오디오(ASMR · BGM · SFX) 전수 체크리스트

- 작성일: 2026-11-29
- 목적: 수직 슬라이스(0구간, 「기쁨」 해금)와 본편 전체에 필요한 모든 ASMR·BGM·SFX를 빠짐없이 추적한다.
- 음원 경로: `game/audio/` (현재 임시 합성음은 `tools/gen_placeholder_audio.py`로 생성. 최종 상용 음원으로 교체할 때 같은 파일명으로 덮어쓰고 아래 표의 **음원 상태**를 `최종`으로 갱신한다.)
- 버스 구조: `Master` → `ASMR` / `BGM` / `SFX` (`game/default_bus_layout.tres`, `game/AudioController.cs`)
- 중복 재생 방지: `SfxCooldownTracker` (동일 SFX 키 0.3초 쿨다운, `IsAway` 상태에서는 모든 SFX 차단).

---

## 1. 수직 슬라이스(0구간) 필수 오디오 전수 체크리스트 (16항목)

| ID | 분류 | 항목 | 파일명 (`game/audio/`) | 트리거 / 호출 위치 | 코드 연결 | 음원 상태 | 비고 |
|---|---|---|---|---|---|---|---|
| **AUD-01** | ASMR | 열차 주행 레일·증기 루프 | `asmr_rail_loop.wav` | `AudioController.UpdatePlayback` (주행 중 반복, 정차·연료정지·차고·부재 시 1초 페이드아웃) | `[x]` | 임시 합성 | 4.0초 심리스 루프 |
| **AUD-02** | BGM | 메인 황혼 오르골·왈츠 루프 | `bgm_main.ogg` (우선) / `bgm_main.wav` (폴백) | `AudioController.UpdatePlayback` (부재·차고 시 정지, 복귀 시 재개) | `[x]` | 임시 합성 (`wav`) | 최종 `.ogg` 교체 시 자동 우선 로드 |
| **AUD-03** | 운행 SFX | 정류장 도착 종소리 | `sfx_station_bell.wav` | `GameSession.StationArrived` → `AudioController.OnStationArrived` | `[x]` | 임시 합성 | 맑은 황동 역 종소리 |
| **AUD-04** | 운행 SFX | 열차 출발 증기 기적 | `sfx_depart_whistle.wav` | `GameSession.TrainDeparted` → `AudioController.OnTrainDeparted` | `[x]` | 임시 합성 | 따뜻한 3화음 증기 기적 |
| **AUD-05** | 운행 SFX | 연료 부족 정지 감압음 | `sfx_fuel_stall.wav` | `GameSession.FuelStalled` → `AudioController.OnFuelStalled` | `[x]` | 임시 합성 | 하강하는 증기 감압음 |
| **AUD-06** | 서사 SFX | 새 대화·사연 알림 차임 | `sfx_alert.wav` | `GameSession.NarrativeAlert` → `AudioController.OnNarrativeAlert` | `[x]` | 임시 합성 | 2음 태엽 차임 |
| **AUD-07** | 서사 SFX | 감정 조율 해금 팡파르 | `sfx_unlock.wav` | `GameSession.EmotionUnlocked` → `AudioController.OnEmotionUnlocked` | `[x]` | 임시 합성 | 따뜻한 아르페지오 화음 |
| **AUD-08** | UI SFX | 기본 UI 클릭 / 탭 전환 | `sfx_ui_click.wav` | `AudioController.PlayUiClick()` — 탭 전환·일반 버튼·선택적 키 클릭(`KeyClickSfx`) | `[x]` | 임시 합성 | 0.06초 태엽 틱 |
| **AUD-09** | 경제 SFX | 구역 효율 업그레이드 | `sfx_upgrade.wav` | `InteriorPanel` / `Main` 업그레이드 성공 시 `PlaySfx("upgrade")` | `[x]` | 임시 합성 | 황동 렌치 + 상승 화음 |
| **AUD-10** | 경제 SFX | 선실 증설 (정차 중) | `sfx_car_expand.wav` | `InteriorPanel` / `Main` 선실 증설 성공 시 `PlaySfx("car_expand")` | `[x]` | 임시 합성 | 철제 커플러 체결 + 증기 |
| **AUD-11** | 경제 SFX | 연료 구매 / 톱니 판매 | `sfx_coin.wav` | `InteriorPanel` / `Main` 거래 성공 시 `PlaySfx("coin")` | `[x]` | 임시 합성 | 황동 금화 짤랑임 |
| **AUD-12** | 승무원 SFX | 승무원 배치 / 이동 | `sfx_crew_assign.wav` | `CrewTab` 승무원 배치 변경 시 `PlaySfx("crew_assign")` | `[x]` | 임시 합성 | 부드러운 배지 딸깍 + 2음 |
| **AUD-13** | UI SFX | 행동 불가 / 자원 부족 거절음 | `sfx_denied.wav` | 업그레이드·증설·거래 실패 시 `PlaySfx("denied")` | `[x]` | 임시 합성 | 낮은 둔탁 기계음 |
| **AUD-14** | 서사 SFX | 컷신·말풍선 대사 넘김 | `sfx_page_turn.wav` | `CutscenePanel` / `DialogueBubblePanel` 다음 줄 진행 시 `PlaySfx("page_turn")` | `[x]` | 임시 합성 | 종이 넘김 + 소프트 틱 |
| **AUD-15** | UI SFX | 뷰 전환 (일반·확장·중간·최소화) | `sfx_view_switch.wav` | `Main` 뷰 상태 변경(`ApplyState`) 시 `PlaySfx("view_switch")` | `[x]` | 임시 합성 | 기계식 셔터 전환음 |
| **AUD-16** | 경제 SFX | 밤사이 오프라인 정산 수령 | `sfx_coin.wav` (공용) | `OfflineReportBadge` 수령 버튼 클릭 시 `PlaySfx("coin")` | `[x]` | 임시 합성 | 필요 시 전용 음원 분리 가능 |

---

## 2. 본편 확장 오디오 체크리스트 (후속 단계)

| ID | 분류 | 항목 | 목표 시점 | 상태 | 비고 |
|---|---|---|---|---|---|
| **AUD-17** | BGM | 바이옴별 BGM (강철 산업 협곡 / 에테르 부유 궤도) | 본편 3~6구간 | `[ ]` | 구간 전환 시 2초 크로스페이드 |
| **AUD-18** | ASMR | 정류장 정차 앰비언스 (승강장 바람·먼 종소리) | 본편 확장 | `[ ]` | 정차 중 ASMR 페이드아웃 대신 교차 재생 |
| **AUD-19** | 서사 SFX | 컷신 화자별 타이핑 틱 (과학자/소녀/승객 톤 구분) | 선택 보강 | `[ ]` | 옵션 토글 연동 권장 |
| **AUD-20** | UI SFX | 도감 신규 항목 해금 차임 | 선택 보강 | `[ ]` | 도감 첫 기록 순간 재생 |

### 2-1. 동반자 v2 단위 ② 설비 환경음 믹서·기상 조율기 (COMPANION_V2_TECH 2.4절)

ASMR 버스 아래 5채널(레일·빗소리·화실·시계탑·밤바람)을 `AudioMath.ComputeEffectiveAsmrLayerVolume`으로 각각 계산한다. 차고·부재 중에는 모두 0, 채널 음량 0이면 플레이어를 정지한다. 레일은 구간 테마 `AsmrWavPath`(없으면 `asmr_rail_loop.wav`)를 쓰고, 빗소리는 `[기상 빗소리 연동]`이 켜져 있으면 가랑비 세기 × 0.65와 슬라이더 중 큰 값을 쓴다.

| ID | 분류 | 항목 | 파일 | 트리거 / 연결 지점 | 상태 | 출처 | 비고 |
|---|---|---|---|---|---|---|---|
| **AUD-21** | ASMR | 화실 불길·장작 타닥임 루프 | `asmr_firebox_loop.wav` | `AudioController.UpdateExtraAsmrLayers` (화실 슬라이더, 기본 0) | `[x]` | 임시 합성 | 6.0초 심리스 루프 |
| **AUD-22** | ASMR | 먼 시계탑 톱니 째깍 루프 | `asmr_clocktower_loop.wav` | `AudioController.UpdateExtraAsmrLayers` (시계탑 슬라이더, 기본 0) | `[x]` | 임시 합성 | 4.0초 심리스 루프, 1초 틱·톡 |
| **AUD-23** | ASMR | 창밖 밤바람 루프 | `asmr_night_wind_loop.wav` | `AudioController.UpdateExtraAsmrLayers` (밤바람 슬라이더, 기본 0) | `[x]` | 임시 합성 | 8.0초 심리스 루프 |
| **AUD-24** | 운행 SFX | 기상 조율기 냉각 정차음 | `sfx_weather_tuner_cool.wav` | `GameSession.WeatherTunerStalled` → `AudioController.OnWeatherTunerStalled` (`weather_tuner_cool`) | `[x]` | 임시 합성 | 증기 배출 + 하강 금속 공명, 연료 정지음과 분리 |

---

## 3. 음원 교체·검증 규칙
1. 모든 신규 SFX는 반드시 이 표에 `AUD-XX` ID를 등록한 뒤 `AudioController.LoadStreams()`에 키를 추가한다.
2. 최종 음원은 데스크탑 상시 구동 환경에 맞춰 피크 `-3 dBFS` 이하, 날카로운 고주파(>6kHz)를 억제해 귀 피로를 줄인다.
3. `tools/gen_placeholder_audio.py` 실행으로 전체 임시 음원을 언제든 재생성할 수 있다.
