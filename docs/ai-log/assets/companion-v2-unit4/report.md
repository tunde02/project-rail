# 동반자 v2 단위 ④ 구현 보고서

- 작업: 신규 pixelfx 4종 + 팔레트 변종 7시트, 기상 조율기 신규 3종, 풍경 3조건 복합 유인, 도감 단서, 첫 목격 관찰 대화 9편, 스탬프 14/14 개방
- 브랜치: `tunde02/companion-v2-unit4` (main 병합·push 하지 않음)
- 기준 문서: `docs/COMPANION_V2_TECH.md` 3장(3.1~3.4절)·16절

## 1. 커밋

| 역할 | SHA | 내용 |
|---|---|---|
| pixelfx 자산 | `3d4011e` | `tools/pixelfx/fx/rail/` 4종, `fx.mjs` SHEETS 11종, `game/assets/fx` PNG·JSON 22개 |
| Core·데이터·테스트 | `742023c` | 기상 3종·조율기 6종, 엽서 9종·3조건 유인·에지 쿨다운, 배치 5+3종, 관찰 대화 카탈로그·데이터, 스탬프 개방, 테스트 |
| 게임·UI | `aacff7e` | 관찰 대화 재생, 도감 단서·관찰 기록, 개발 CLI·캡처 모드 |
| 보고서·캡처 | (이 커밋) | 이 문서, contact 4장, 인게임 캡처 14장 |

## 2. 구현 요약

### A. pixelfx
- `frost-snow-tile.js`(256×160, 15fps): 먼 점·중간 2×2 조각·가까운 5×5 결정(+/× 교대) + 은빛 반짝임 3개. x·y·t 무이음.
- `steam-mist-band.js`(256×96, 기준점 y=88, 12fps): 덩어리 18개를 버퍼에 쌓고 가로 결 잡음으로 질감, 레일에서 피어오르는 줄기 6개, 금빛 티끌. 위 70px·아래 6px에서 알파 0.
- `sunshower-tile.js`(256×160, 15fps): 옅은 따뜻한 사선 빗줄기 3깊이 + 햇빛 빗방울 반짝임 + 프리즘 티끌.
- `ether-aurora.js`(320×112, 기준점 [160,96], 12fps): 커튼 3겹, 아래 에메랄드·시안 → 위 자수정·남보라, 네 면 알파 감쇠, 빛 버퍼 k≤0.4.
- 변종 7시트: `airship_gold`·`airship_small_gold`(축전 금빛·자주 띠), `sunset_bird_frost`(서리청·은백 역광), `firework_ether_a/b`(자수정+시안 심지 / 청록+라벤더 심지), `express_loco_midnight`·`express_coach_midnight`(남보라·은빛·청록 창).
- 굽기는 이름 필터로만 했고, 기존 17종 34개 파일의 sha1이 처음과 같음을 마지막에 다시 확인했다.

### B. Core
- `WeatherKind`에 `FrostSnow, GoldenSteamMist, SunshowerSparkle`(기존 값 순서 불변). 여우비는 빗소리 채널을 켠다.
- 자연 분포: 아침·낮 가랑비 50·여우비 25·증기 15·서리눈 10 / 황혼 가랑비 35·반딧불 30·여우비 15·증기 10·서리눈 10 / 밤 가랑비 25·반딧불 35·유성 15·서리눈 15·증기 10.
- `WeatherTunerCatalog` 6모듈(20/25/30/40/45/50톱니).
- `PostcardDefinition`에 `AllowedWeathers`·`RequiredTrackId`·`IsConditionalVariant`·`Matches()`. 엽서 9종(변종 4 + 오로라, 텍스트 `[초안]`).
- `RareSightingDirector`: `SightingUpdateContext`(14필드), `CooldownSeconds`, `OnPlayerWeatherTuned`(에지 1회만 `Min(cooldown, 300~720초)`), `MarkTunedWeatherRestored`, `PickForContext`(3조건 일치 → 미수집 변종 85% → 미수집 75% → 전체).
- `SightingFxLayout`: 변종 3종은 원본 경로에 변종 시트·근경 색 곱 없음, 에테르 불꽃은 13발 모두 A/B 교대(야자수 자리는 B), 오로라 커튼 3장(0.24/0.56/0.84, 위상 0/1.7/3.1초, 가운데 좌우 반전, 처음·끝 10% 페이드).
- `WeatherFxLayout`: 서리눈·여우비는 하늘 전체 타일, 증기 안개는 레일 띠(모두 Foreground).
- `SightingScriptCatalog`(+ `game/data/sighting_scripts.json` 9편, 각 3~5줄 `[초안]`), `GameSession`의 `SightingScripts`·`AttachSightingScripts`·`HasObservedSightingScript`·`MarkSightingScriptObserved`.
- `MilestoneCatalog.OpenFeatureGates`에 `variant` 추가 → 14/14.

### C. 게임·UI
- `Main.cs`: 풍경 감독 호출을 컨텍스트로 바꿨다. `ActiveWeather = TunedKindForSave ?? ActiveKind`, `IsWeatherTunedByPlayer = TunedKindForSave is not null`, `ActiveMusicTrackId = SelectedTrackId`.
- `Main.WeatherTuner.cs`: 관찰 대화 로드, 복원 시 `MarkTunedWeatherRestored`, 발동 시 `OnPlayerWeatherTuned(_rng)`, 공통 헬퍼 `TryPlaySightingObservationScript`.
- `Main.Input.cs`: 첫 클릭 수집은 관찰 대화 먼저, 못 열거나 재클릭이면 기존 1줄 코멘트. 자동 수집 경로도 관찰 대화를 시도한다.
- `DialogueBubblePanel`: `SightingScriptSourcePrefix = "sighting:"`, 헤더 `[관찰]`.
- `CodexTab`(749줄): 미수집 카드 단서 2줄 줄바꿈 + 툴팁 `목격 단서: …`, 상세에 `[첫 목격 관찰 기록]`, `SelectPostcardFilter`·`OpenPostcardDetail`.
- 개발: `TryParseDevWeatherKind`·`ResolveDevSightingId`(Main.DevCompanion.cs), `Main.DevShot.cs`는 1줄 호출(767줄). `--dev-ui=codex-postcards|codex-postcard-detail|sighting-obs` 추가, `weather-tuner`는 4종 해금 + 예열.

## 3. 지시서와 다르게 한 것

1. **오로라 고도 식.** 지시는 `FitSkyAlt(205~235, 천장, 128, 290, -12, 28)`이었다. 시트 기준점이 커튼 밑단이고 커튼은 그 위로 96도트라, 띠 -12~+28이면 일반 뷰(천장 78)에서 커튼이 창 위로 거의 다 나간다. 띠를 -46~-30(창 위 끝 30~46도트 아래)으로 바꿨다. 또 첫 캡처에서 1080p 확대 뷰(실제 천장 약 224도트)에 FitSkyAlt만 쓰면 커튼 위가 잘렸다. 그래서 `SightingFxLayout.AuroraAltArt`를 두어, 천장 200 이상에서는 "천장 - 104도트"를 넘지 않게 커튼 전체를 창 안에 넣고, 160 이하는 띠에 모으고, 그 사이는 선형으로 이었다(테스트로 1도트당 4도트 이내 변화 고정).
2. **캡처 시점.** `--dev-capture=3` 대신 기상 8초(페이드인 4초 뒤), 오로라 22초(150초의 10% = 15초 페이드인), 비행선 60초·철새 30초·불꽃·급행 12초를 썼다(기존 단위 ② 확인표와 같은 시점).
3. **기상 캡처 시각.** 서리눈 23:00, 증기 안개·여우비 19:00(둘 다 해가 있는 시간대 기상이라 황혼이 더 맞다).
4. **조율기 캡처 1장 추가.** `weather-tuner-6_720p_125`는 스크롤 영역에 3줄만 보여 `weather-tuner-6_1080p_100`을 더 찍었다(6줄 모두 보임).
5. **인게임 검수 뒤 효과 2종 조정.** 증기 안개가 게임 화면에서 거의 안 보여 알파 상한 0.38 → 0.56, 빛 k 상한 0.2 → 0.24. 서리눈은 근경 결정·반짝임이 512px마다 같은 자리에서 별처럼 튀어, 반짝임 7 → 3, 결정 바깥 갈래를 한 단 옅게, 중간 조각 30 → 40으로 늘렸다. 두 시트만 다시 구웠다.

## 4. 스스로 내린 결정

- **에지 판정에 `TunedKindForSave`를 쓴 것.** `ActiveKind`는 조율 직전 크로스페이드 동안 자연 기상이었다가 바뀌어, 그 사이 상승 에지가 두 번 잡힐 수 있다.
- **같은 조율 중 재조율은 다시 줄이지 않는다.** `OnPlayerWeatherTuned`는 에지가 이미 소비됐으면 아무것도 하지 않는다(조율 기상이 끝나 맑음·자연 기상이 되면 다시 장전). 조율기는 예열 60초·정비 톱니가 있어 남용 위험은 작지만, 매 프레임 호출과 같은 경로로 300초 수렴을 원천 차단하려는 선택이다.
- **관찰 기록은 말풍선을 못 열어도 남긴다.** 텍스트 입력·스토리 말풍선·컷신·최소화·중간 뷰 중에는 열지 않고 `ObservedSightingScriptIds`만 기록한다. 도감 상세에서 언제든 읽을 수 있다. 상세는 수집한 엽서에만 열리므로, 단위 ④ 전에 모은 엽서도 관찰 기록을 읽을 수 있게 관찰 여부와 상관없이 표시한다.
- **관찰 대화 검증.** 한 줄 상한은 승객 의뢰와 같은 58자(`PassengerQuestCatalog.MaxLineLength` 재사용), 컬러 이모지도 거부한다.
- **개발 시드.** `codex-*` 모드는 엽서 4장(기본 2·에테르 불꽃·오로라)을 수집해 「네 장의 풍경」 스탬프가 실제로 발급되는 것도 같이 보인다. `sighting-obs`는 오로라 첫 수집으로 5줄 대화를 연다.
- **테스트 시트 표 공유.** `RareFxLayoutTests`의 시트 메타·뷰포트를 `internal`로 바꿔 `RareSightingVariantTests`가 같은 값을 쓴다.

## 5. 시도했다 버린 방법

- 서리눈 육각 결정: 2배 확대에서 'H'·'#' 글자처럼 읽혀 버리고, 긴 갈래 + 짧은 가지 십자로 바꿨다.
- 증기 안개 첫 구현(픽셀마다 덩어리 전부 합산): `fx.mjs check`가 17.7ms로 느리다고 경고해, 덩어리별 사각 범위만 훑는 버퍼 방식으로 바꿨다.
- 황금 비행선 첫 팔레트: 원본 황동과 거의 같아 채도 높은 금빛으로 다시 구웠다.
- 오로라 FitSkyAlt 단독 고도(위 3절 1항).
- 증기 안개 알파 0.38(위 3절 5항).

## 6. 검증

| 항목 | 결과 | 로그 |
|---|---|---|
| `fx.mjs check` 4종 | 4/4 ok, 경고 0 | - |
| `.\tools\run_checks.ps1` | 5줄 PASS (① Data 20, ② Sim 557, 빌드 경고 0, KeyProbe PASS, 경제 시뮬레이터 = 기준) | `.checks/checks-20261209-225033.log` |
| `.\tools\run_checks.ps1 -Tier godot` | 빌드 경고 0, 스모크 6/6 PASS | `.checks/checks-20261209-225044.log` |
| 줄 수 | 최대 `Main.DevShot.cs` 767, `CodexTab.cs` 749, 그 외 수정 `.cs` 모두 800 이하 | - |

- Core 테스트(Godot 제외) 537 → 577건.
- 환경 메모: 처음 run_checks에서 KeyProbe `--selftest`가 FAIL(그룹 0,0,0,0)이었다가 다시 돌린 마지막 실행에서는 PASS였다(백그라운드 비포커스 환경 제약, HANDOFF 기재). Godot 계층은 처음 6건 모두 `ERROR: Resource file not found: res://`로 실패해 `--headless --import`로 캐시를 만든 뒤 통과했고, 줄끝만 바뀐 기존 `.import` 85개는 되돌렸다. 새로 생긴 미추적 `.import`·`.cs.uid`는 커밋하지 않았다(새 게임 스크립트가 없어 커밋할 `.uid`도 없음).

## 7. 하단 바 휘도(눈부심)

창 아래 194px(1080p 일반 바 높이)를 잰다. 일반 바 캡처는 왼쪽 HUD 패널(0~500px)을 뺀다. 기준은 같은 시각·같은 뷰에서 기상·풍경 없이 찍은 캡처(스크래치패드, 커밋 안 함).

| 캡처 | 평균 휘도 | 밝은 화소(>180) | 기준 평균 | 기준 밝은 화소 | 배율 |
|---|---|---|---|---|---|
| weather-frost | 33.2 | 0.15% | 32.8 (확대 23:00) | 0.09% | ×1.013 |
| weather-mist | 54.8 | 0.61% | 53.1 (확대 19:00) | 0.94% | ×1.032 |
| weather-sunshower | 53.2 | 0.99% | 53.1 (확대 19:00) | 0.94% | ×1.002 |
| sighting-aurora-normal | 34.4 | 0.33% | 33.0 (일반 23:00) | 0.11% | ×1.043 |

모두 이전 기준(평균 1.05배 이하)을 넘지 않는다. 오로라 일반 뷰는 밝은 화소가 0.11% → 0.33%로 늘었다(시안 빛살 끝). 기준 캡처는 열차·역 위치가 조금 달라 비교는 근사다.

## 8. 캡처

모두 이미지 도구로 열어 확인했다. `--dev-multi --no-save --dev-screen=… --dev-shot-out=…`로 사용자 입력 없이 찍었다.

| 화면 | 파일 | 확인한 것 |
|---|---|---|
| 서리눈(확대 23:00) | ![](weather-frost_1080p_100.png) | 은청빛 눈, 결정·반짝임이 튀지 않음 |
| 황금 증기 안개(확대 19:00) | ![](weather-mist_1080p_100.png) | 레일 위 호박빛 띠, 열차 실루엣 비침, 위·아래 경계 없음 |
| 여우비(확대 19:00) | ![](weather-sunshower_1080p_100.png) | 옅은 따뜻한 빗줄기·금빛 티끌 |
| 오로라(확대 23:00, 22초) | ![](sighting-aurora_1080p_100.png) | 커튼 3장이 지붕 위 하늘에 온전히, 사각 테두리 없음 |
| 오로라(일반 바 23:00) | ![](sighting-aurora-normal_1080p_100.png) | 창 위 띠에 밑단·빛살 |
| 황금 축전 비행선(확대 19:30) | ![](sighting-airship-gold_1080p_100.png) | 금빛 기낭·자주 띠, 원본과 확연히 다름 |
| 서리날개 백조(확대 19:00 + 서리눈) | ![](sighting-birds-frost_1080p_100.png) | 서리청 실루엣 V자 |
| 에테르 성운 불꽃(확대 23:00 + 유성) | ![](sighting-fireworks-ether_1080p_100.png) | 청록·라벤더 셸(12초 시점 1발) |
| 심야 유령 특급(확대 23:00 + 증기) | ![](sighting-express-midnight_1080p_100.png) | 남보라 차체·청록 창 |
| 조율기 6종(720p 125%) | ![](weather-tuner-6_720p_125.png) | 기상 탭, 스크롤 목록 위 3줄 |
| 조율기 6종(1080p, 보조) | ![](weather-tuner-6_1080p_100.png) | 6줄: 해금 4(가동 3·예열 중 1) + 잠금 2(30·45톱니) |
| 도감 엽서 | ![](codex-postcards_1080p_100.png) | 4/9, 미수집 단서 2줄, 「네 장의 풍경」 스탬프 토스트 |
| 엽서 상세 | ![](codex-postcard-detail_1080p_100.png) | 감상문 뒤 `[첫 목격 관찰 기록]` 5줄 |
| 관찰 말풍선(720p 125%) | ![](sighting-obs_720p_125.png) | `[관찰] 태엽 소녀 (1/5)` |

contact: ![](contact_frost_snow.png) ![](contact_steam_mist.png) ![](contact_sunshower.png) ![](contact_ether_aurora.png)

## 9. 남은 의문·불확실

- **불확실: 움직임.** 루프 이음매·흐름은 contact 6프레임과 정지 캡처로만 봤다. 실제 재생 중 끊김·눈부심은 오너 실기 확인이 필요하다.
- **오로라 일반 뷰 층.** 지시대로 `SkyLayerFor`라 일반 바에서는 하늘 앞층이어서 시안 빛살 끝이 지붕선 위에 겹친다. 의도(불꽃과 같은 처리)대로지만 보기에 어떤지 오너 판단이 필요하다.
- **급행 변종 위치.** 심야 특급도 기본 급행과 같은 배치(레일 높이)라 플레이어 열차와 겹쳐 지나간다. 기존 동작이며 이번에 바꾸지 않았다.
- **불확실: 소리.** 여우비 빗소리 채널은 테스트(`IsRainAudioActive`)로만 확인했고 실제로 듣지 않았다.
- **에테르 불꽃 캡처.** 12초 시점에 1발만 보이고 유성 기상은 그 프레임에 보이지 않는다(유성은 간헐적).
- **`[초안]` 문구.** 엽서 5종 텍스트와 관찰 대화 9편 36줄은 모두 초안이다. 오너 확정과 Gemini 교차 검토가 남았다.
- **기준 문서 미갱신.** `COMPANION_V2_TECH.md` 3.3절의 오로라 고도·에지 재조율 처리, HANDOFF는 지시 범위 밖이라 고치지 않았다.
