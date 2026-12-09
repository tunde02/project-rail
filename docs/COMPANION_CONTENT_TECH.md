# 장기 방치 동반자 콘텐츠 5종 기술 설계서 (`A-1`, `A-2`, `A-3`, `B-5`, `C-6`)

- 작성일: 2026-12-08 (v0.2 — Claude Opus 5.5 교차 검토 15회차 18건 반영)
- 대상 범위: 첫 감정 「기쁨」 해금 이후(0구간 수직 슬라이스 완결 후) 장기 방치 플레이 유지 콘텐츠
- 상태: **5단위 전량 구현 완료 (2026-12-08, 데이터 12 + 시뮬레이션 316 = 328/328 PASS · 게임 빌드 경고 0 · 경제 시뮬레이터 기준 출력 불변)**

---

## 1. 설계 전제와 불변 계약

1. **경제·스토리 무침해**: `EconomyRules`의 공식·시뮬레이션 기준선(`tools/economy_sim.expected.txt`)과 `StoryEngine`의 0구간 진행 흐름을 깨지 않는다. B-5 악보는 감정 조율 재화(톱니)와 경쟁하지 않도록 **금화 전용**으로 설계한다(검토 #3).
2. **단일 해금 게이트 (`CompanionGate`)**: Core에 `CompanionGate.IsUnlocked(story)`(「기쁨」 해금 여부) 하나를 둔다(검토 #4).
   - `A-1` 실시간 하늘 모드, `A-3` 자율 잡담, `B-5` 오르골 상점, `C-6` 희귀 풍경 엽서는 모두 해금 후 개방(해금 전에는 메뉴 숨김/비활성).
   - `A-2` 포모도로 집중 주행·일일 리포트는 도구 성격이므로 해금 전에도 사용 가능하되, 완료 대사는 `girlStates` 필터로 0구간용 무감정 대사/SFX만 사용한다.
3. **비침습 동반자 원칙**: 포커스를 뺏지 않으며(`NOACTIVATE`), 키 문자는 수집하지 않고 물리 키 카운트만 사용한다.
4. **세이브 하위 호환 (`SchemaVersion = 2`)**: `SaveGameSnapshot.CurrentSchemaVersion`을 **2로 상승**시킨다(검토 #1).
   - v1 → v2: `Companion == null`이면 기본값으로 초기화 + `CleanCompanion` 정규화(null 리스트·중복 제거·분 범위 클램프·미해금 `SelectedTrackId` 제거·깨진 `DateKey` 보정, 검토 #17).
   - v2 → v1 구버전 실행 파일: 기존 미래 스키마 읽기 전용 안전 모드(`IsReadOnly`)가 작동해 악보·엽서 유실을 원천 차단한다.
5. **Control UI · 계층 분리 규약**:
   - 신규 UI는 `game/ui/*.tscn` + `Galmuri11` 테마 + 도트 아이콘 텍스처(컬러 이모지 금지, 검토 #16)로 작성하며, `ExpandedShell` 최상위 5탭은 유지한다.
   - Core(`src/DesktopRail.Core/Companion/`)에는 `res://` 경로·텍스처 등 표현 데이터를 두지 않는다. 경로·썸네일은 Game 표로 분리하고 ID 집합 일치 테스트로 검증한다(검토 #15).
6. **주변 연출 조정자 (`CanStartAmbient`)**: 날씨·자율 잡담·희귀 풍경이 한꺼번에 몰리지 않도록 최소 간격 **90초**, 동시 말풍선 1개, 부재·차고·최소화 중 모든 주변 타이머 정지를 단일 함수로 강제한다(검토 #10).

---

## 2. 항목별 상세 설계

### 2.1 A-1. 현실 시각 연동 하늘 + 희귀 날씨

- **시각 모드(`SkyTimeMode`)**: `FixedTwilight`(기본) / `RealTime`(「기쁨」 해금 시 1회 안내 후 사용자가 활성화, 검토 #4·결정 #1).
- **4구간 시간대(`DayPhase`)** — 기존 `GirlChatCatalog.TimeBandToken` 경계와 단일 함수로 통일(검토 #6):
  - `Morning` (06:00~11:59) / `Day` (12:00~17:59) / `Twilight` (18:00~21:59) / `Night` (22:00~05:59)
  - 구간 경계 ±30분은 선형 보간(자정 넘는 `Night` 구간 포함).
- **층별 조명 통일(`AtmosphereTint`)** (검토 #2):
  - Core가 `AtmosphereTint(SkyTop, SkyLayer, FarLayer, MidLayer, NearLayer)`를 계산하고, `SkyLayerRenderer`(하늘 위 `SkyTopColor` 채우기 사각형 포함)와 `ExteriorView` 근경(고가교·정류장·열차·소품) 모두 같은 값을 `modulate`로 받는다(구운 텍스처 재굽기 0).
  - `Night`는 틴트로 표현하고, `Morning`/`Day`는 하늘 0층만 코드 그라데이션(`_gradient`)을 시간대별로 교체하고 나머지 층은 15% 이하 중성 보간 + 하늘 0층 최대 휘도 상한으로 눈부심을 방지한다.
- **희귀 기상(`WeatherDirector`)** (검토 #11·#12):
  - `Clear` 유지 **45~90분**(시간당 1회 미만) 뒤 **25~35분(평균 30분)**간 `LightRain` / `Fireflies`(`Twilight`/`Night`) / `MeteorShower`(`Night`, 낮은 가중치) 발동. 전환 4초 보간.
  - 그리기: 2.6절(pixelfx 스프라이트 시트). 최소화·부재 중 그리기 생략. 완료 조건에 비 활성 유휴 CPU 측정 포함.
  - (이전) 빗줄기 `DrawMultiline` 1회·반딧불이·불꽃 배치 호출·`_p` 격자 스냅의 코드 도형 그리기. 2.6절로 바꿨다.

### 2.2 A-2. 포모도로 "집중 주행" 모드 & 오늘의 타자 리포트

- **포모도로 타이머(`FocusTimer`)** (검토 #5·#18):
  - 상태: `Idle` / `Focusing` / `Break` / `Paused`. 프리셋: `25/5`(기본), `50/10`.
  - **마감 시각(`EndsAtUtc`) 기반**: `SessionFrameGuard`와 동일한 `utcNow`로만 판정(delta 상한 5초 잘림·이중 계산 방지).
  - **잠금·절전 정책**: 잠금/절전 진입 시 **자동 일시정지**(남은 시간 보존), 복귀 시 칩에 `이어서`/`종료` 제공. 만료 판정은 잠금이 아닌 동안에만 수행(자리 비움 업적 부풀림 방지). 앱 재시작 시 진행 중 타이머는 저장하지 않고 `Idle`.
  - 1차 범위에서 "휴식 시 다음 역 자동 머무르기 예약"은 제외한다(검토 #18).
- **오늘의 타자·운행 리포트(`DailyStatsTracker`)** (검토 #14):
  - 필드: `DateKey (yyyy-MM-dd)`, `KeystrokesToday`, `FocusSessionsCompleted`, `FocusMinutesToday`, `StopsToday`, `DistanceUnitsToday` (직전 1일 요약 보관은 1차 제외).
  - 롤오버: 매 갱신 및 복원 시 `utcNow.ToLocalTime()` 기준 `DateKey != today`면(앞/뒤 방향 무관) 0으로 롤오버. `--no-save`에서는 메모리 유지, 자동 저장 주기 사이 손실 허용.
- **UI**: 도트 아이콘 기반 `FocusTimerChip.tscn`(컬러 이모지 금지, 검토 #16), `ResourceTab.tscn` 하단에 오늘의 리포트 카드 추가.

### 2.3 A-3. 승무원 · 소녀 자율 미니 잡담

- **데이터 및 로더** (검토 #8):
  - 별도 파일 `game/data/ambient_chatter.json`을 두고, `GirlChatEntry`와 동일한 스키마·로더(`GirlChatCatalog`)를 재사용하되 `trigger`(`interval`/`keystrokes_1000`/`weather_start`/`focus_completed`), `maxLines`(1~2) 및 `requiredCrewIds` 필수 검증을 추가한다.
- **표시 및 클리핑 안전성** (검토 #9):
  - `MiniChatterBubble.tscn`(클릭 투과 `MouseFilter=Ignore`, 7초 자동 페이드아웃, 일지 무기록).
  - `fixed-canvas` 일반 뷰(18% 높이) 잘림 방지: 위치를 현재 노출 영역 안으로 클램프(위 여백 부족 시 열차 옆 배치)하고, 일반 뷰에서는 1줄 대사만 선택·2줄 대사는 확대 뷰에서만 선택한다.

### 2.4 B-5. 오르골 악보 수집 & BGM 주크박스

- **경제 및 해금 규칙** (검토 #3·#15):
  - **금화 전용**(`GearCost` 제거). 상점은 `CompanionGate.IsUnlocked`(「기쁨」 해금) 후 개방.
  - 가격은 `tools/economy_sim.py`로 "「기쁨」 해금 후 평균 시간당 금화 수입 × 1~2시간" 기준으로 산정하고 구매 확인에 남는 금화를 표시.
  - Core `MusicBoxCatalog`는 `Id`·가격·해금 조건만 보유, `res://audio/...` 경로는 Game 표(`MusicTrackPresentation`)로 분리.
- **오디오 재생 규칙** (검토 #7):
  - `SelectedTrackId == null` → 구간 `BiomeTheme` BGM(현행), 값이 있으면 선택곡이 구간 BGM보다 우선.
  - `ApplyBgmTheme` 단일 경로 통합 + 크로스페이드용 보조 BGM 플레이어 1개. **셔플은 1차 제외**.
- **UI**: `SoundPanel.tscn` 하단에 `♫ 오르골: [◀] 트랙명 [▶]` 1줄 + 공방 구역(또는 잠금 트랙 클릭)에서 구매.

### 2.5 C-6. 희귀 풍경 목격 & 엽서 도감

- **풍경 4종 차별화** (검토 #13):
  - 기존 상시 비행선(`DrawSparseAirships`)과 확실히 구분되도록 `황동 비행선 3척 편대(깃발)` · `노을빛 철새 떼` · `시계탑 너머 불꽃놀이(별밤)` · `반대편 급행열차 교차`로 구성.
- **노출 영역 판정**: 희귀 풍경은 현재 노출 영역 안 높이에 배치하고, 자동 수집 채택 시 "통과 시간의 50% 이상이 노출 영역 안에 있었음"을 조건으로 한다.
- **UI**: 기존 `CodexTab.tscn`에 필터 버튼(`물건 | 승객 | 풍경 엽서`) 추가.

---

### 2.6 희귀 날씨·풍경 그림: pixelfx 스프라이트 시트 (2026-12-08)

- **바꾼 이유**: 오너 요청("pixelfx 스킬을 사용하여 아름답게 다시 꾸며보기, 지속시간은 지금과 동일하게"). 이전 그리기는 pixelfx 기법을 흉내 낸 코드 도형(`DrawCircle` 반투명 원·`DrawLine`)이라 pixelfx가 꼽는 "부드러운 그라데이션, 벡터 느낌" 약점이 그대로였다. 또 불꽃이 레일 위 100dp 남짓에서 작게 터져 확대 뷰(하늘 약 650px)에서는 지붕·구름과 섞여 보였다.
- **방식**: pixelfx(`patch-gg/pixelfx` **0.3.1**, `.agents/skills/pixelfx/`, 저장소 밖)로 효과를 만들고 투명 시트(`game/assets/fx/*.png` + `*.json`의 `meta.pixelfx`)로 굽는다. Godot는 `PixelFxSheet`로 프레임만 그린다. pixelfx가 Godot 같은 엔진에 권하는 방식이고, 색 단계·디더·빛 버퍼가 원본 그대로 나온다.
  - 이 게임 전용 효과 원본: `tools/pixelfx/fx/rail/*.js`(가로·세로가 이어지는 비 타일, 레일 물보라 띠, 반딧불이 한 마리, 유성, 철새, 비행선, 급행 기관차·객차). 불꽃은 pixelfx 기본 `explosions/firework-burst`(색 3종)·`firework-rocket`.
  - 굽기: `node tools/pixelfx/fx.mjs sheets`(표 `SHEETS`에 파일 이름·fps·옵션). 미리보기·검사: `fx.mjs render|check <이름>`. 공통 작업 조건은 `tools/pixelfx/BRIEF.md`.
  - 상류 버전 고정: 기대 버전은 `fx.mjs`의 `EXPECTED_PIXELFX_VERSION = "0.3.1"`이고, 체크아웃의 `package.json` `version`이 다르면(또는 읽지 못하면) 경고한다. 이유: 상류가 바뀌면 같은 원본으로 구워도 시트가 달라질 수 있다. 버전을 올리면 다시 굽고 캡처로 확인한 뒤 이 값과 `BRIEF.md`를 같이 고친다.
  - 도트 1칸 = 화면 `round(2*scale)`px(장면 도트와 같은 정수 배율, 최근접 필터). 위치는 계속 `railY`·`worldOriginX`·`refW` 기준이라 뷰 전환 때 튀지 않는다.
- **배치**(Core `WeatherFxLayout`·`SightingFxLayout`, 아래 "구조" 참고):
  - 가랑비: 256x160 비 타일을 레일 위 하늘 전체에 가로·세로로 깔고, 레일 윗면에 물보라 띠를 깐다.
  - 반딧불이: 처음엔 타일로 깔았으나 512px마다 같은 무늬가 되풀이되어 버렸다. 한 마리 시트(깊이 3종 + 두 번 깜빡임) 110개체가 각자 경로·위상·잔상으로 뜬다(55%는 레일~지붕 높이).
  - 유성우·불꽃놀이: 확대 뷰에서는 **도시 실루엣 뒤**(`SkyLayerRenderer`의 `afterFarRidge` 시점)에 그리고, 낮은 무리(82~150도트)와 높은 무리(190~300도트)가 하늘을 채운다. 불꽃은 20초 13발 일정표를 반복하며 회차마다 색·위치·좌우가 바뀐다.
  - 일반·중간 뷰(창 천장이 레일 위 160도트 미만, `RareFxMath.SkyFxFrontCeilingArt`)에서는 **실루엣 앞**에 그리고, `FitSkyAlt`로 고도를 창 천장 바로 아래 띠에 모은다(유성 출발 천장-8~+40도트, 불꽃 중심 천장-26~-6도트). 1920 폭 일반 뷰는 천장이 약 78도트라 지붕이 창 위 끝까지 차서, 실루엣 뒤에 그리면 집 사이 틈으로 불티 몇 개만 보였다(2026-12-09 실기 피드백 "일반 뷰에서 확인이 잘 안 됨").
  - 비행선 3척(선두 + 작은 호위 2척)·철새 15마리 V자·급행열차(기관차 + 객차 5량)는 실루엣 앞에 그린다.
- **지속 시간**: `WeatherDirector`(25~35분)·`PostcardCatalog.DurationSeconds`(70~150초)는 바꾸지 않았다. 풍경 그리기는 진행률에 각 엽서의 `DurationSeconds`를 곱한 경과 초(`elapsed`) **하나만** 쓴다(2026-12-09 구조 개편 전에는 비행선 출렁임·철새 날갯짓이 앱 누적 시간 `_animTime`을 따로 써서 시간 기준이 섞여 있었다).
- **진행 시간**: 중간 뷰도 바깥을 그리므로, 이미 시작한 풍경·날씨의 시계는 중간 뷰에서도 흐른다. 새 풍경·날씨 시작만 막는다(접힘에서는 전처럼 멈춘다). 전에는 중간 뷰로 바꾸면 철새·불꽃이 그 자리에 얼어붙었다(2026-12-09 실기 피드백).
- **메모리**: 시트는 효과가 켜진 동안만 올리고 8초간 안 쓰면 내린다(`PixelFxSheet.Sweep`, `Main._Process`에서 매 프레임 불러 접힘 중에도 내린다. 종료 때 `ReleaseAll`). 없거나 깨진 시트는 null로 남겨 다시 읽지 않는다.
- **로드 끊김**: 시트 한 장 첫 디코드가 약 25~40ms다. 불꽃은 셸 시트를 첫 발에서 처음 읽어 터지는 순간 끊겼으므로, 풍경 시작 직후 프레임마다 한 장씩 미리 올린다(`PixelFxSheet.Prewarm`). 4장을 한 프레임에 몰아 읽으면 약 120ms 끊김이 되어 나눠 읽는다.
- **성능(2026-12-09, `--dev-perf` 25초, 30fps 상한)**: 비·불꽃놀이 모두 평상시 `_Draw` CPU 중앙값 약 0.55ms로 맑음과 같고, GPU 중앙값 차이는 측정 잡음(±0.3ms) 안이다. 프레임 저하는 없고 위 로드 끊김만 있었다.
- **내보내기**: 내보낸 빌드에는 PNG가 임포트 리소스로만 들어가므로 `PixelFxSheet`는 원본 PNG가 없으면 `ResourceLoader`로 읽는다. JSON은 리소스가 아니라 `export_presets.cfg`의 `include_filter`에 `assets/fx/*.json`을 넣었다. 켜진 동안 VRAM은 불꽃놀이 약 63MB(시트 4장), 가랑비 약 15MB, 유성우 약 11MB, 나머지 1MB 이하다. 저장소에 들어가는 PNG는 모두 합쳐 약 3MB다.
- **확인 도구**: `--dev-capture=<초,초,...>`와 `--dev-shot-out=<접두>`를 주면 그 시각마다 화면을 저장하고 끝낸다. 캡처 중에는 강제 컷신이 뜨지 않는다. `--dev-start-view=normal|expanded|medium|collapsed`로 원하는 뷰에서 바로 시작할 수 있다.
- **구조(2026-12-09 개편, AI 로그 58번 구조 검토의 보류 7건 + 클로저 할당)**: 배치 계산을 Godot 비의존 순수 함수로 빼고 게임 쪽은 그리기만 한다. 이유: 새 효과를 넣을 때 고칠 곳을 줄이고, 배치·시간·클릭 영역을 단위 테스트로 지키기 위해서다. 그림·지속 시간·클릭 영역·노출 규칙은 그대로다(전·후 캡처 비교, `docs/ai-log/assets/rare-fx-refactor/`).
  - Core(`src/DesktopRail.Core/Companion/`): `RareFxTypes.cs`(시트 이름 `RareFxSheets` 17종·`FxViewport`·`FxSheetMetrics`(`FrameAt(double)`)·`FxSpriteDraw`·`FxTiledDraw`·`FxBounds`·`FxLayer`·해시 `FxHash.Unit01`·`RareFxMath.FitSkyAlt`/`FxPx`/`SkyFxFrontCeilingArt`), `WeatherFxLayout.Collect`(가랑비·반딧불이·유성우), `SightingFxLayout.Collect`(풍경 4종, 클릭 영역·층·미리 올릴 시트). 매직 넘버는 명명 상수와 일정표 배열로 모았다.
  - 게임(`ExteriorView.Weather.cs`·`ExteriorView.Sightings.cs`): 재사용 버퍼 2개(`_fxTiledScratch`, `_fxSpritesScratch`)를 매 프레임 `Clear()`해 채우고(스프라이트 버퍼 앞쪽은 날씨, 뒤쪽은 풍경), `FxLayer`대로 그린다. `SkyBackdrop` = `afterFarRidge` 시점, `SkyFront` = 하늘 바로 뒤, `Foreground` = 날씨는 열차 위·풍경은 정류장 앞. `afterFarRidge` 콜백은 한 번 만든 대리자를 써서 매 프레임 클로저를 만들지 않는다. 반딧불이 경로 로컬 함수도 정적 함수로 바꿨다.
  - 화면 밖 컬링: 스프라이트 사각형이 `[Left, Right] x [VisibleTopY, Bottom]` 밖이면 목록에 넣지 않는다(일반 뷰의 높은 반딧불이·창 밖 유성). 클릭 영역은 컬링 전 편대 전체로 잡는다. 비 타일 위 끝도 보이는 위 끝(`VisibleTopY`)까지만 깐다(격자는 레일 기준이라 무늬는 같다).
  - 해시: `WeatherHash01`·`SightHash01` 두 벌을 시드만 다른 `FxHash.Unit01` 하나로 합쳤다. 시드가 예전 상수와 같아 배치가 비트 단위로 같다(테스트로 확인).
  - 시간 정밀도: `ExteriorView._animTime`을 `double`로 바꿨다(`SkyLayerRenderer` 별 반짝임, `ExteriorView.Effects.cs` 사인·주기 계산도 `Math.Sin(double)` 후 `(float)`). 이유: `float` 누적은 약 11.6일(10⁶초)이면 한 칸이 0.0625초라 15fps 프레임이 뭉개진다. 위상이 튀는 임의 모듈로는 쓰지 않았다(톱니 각도만 `2π` 주기로 감는다).
  - 좌우 반전: `PixelFxSheet.Draw`가 `DrawSetTransform`으로 캔버스 변환을 덮어쓰고 단위 변환으로 되돌리던 것을 음수 너비 목적 사각형 `Rect2(x - (W - pivotX)*px, y, -W*px, H*px)`로 바꿨다. Godot 4.7.2 Compatibility 실측(`--dev-capture`, 비대칭 기준점 `express_loco`): 음수 너비는 위치를 왼쪽 끝으로 그대로 두고 좌우만 뒤집으며 예전 방식과 픽셀 차이 0, src 음수 너비도 차이 0, 위치를 `x + pivotX*px`로 두면 W만큼 밀린다.
  - 테스트: `RareFxLayoutTests`(시뮬레이션 26건: `FitSkyAlt` 경계·단조·연속, 해시 결정성·예전 해시와 일치, `FrameAt` 10⁶초·음수·단발 경계, 날씨 3종, 풍경 4종 단일 시간 기준·방향·2회 통과·클릭 영역·미리 올리기·알 수 없는 ID), `RareFxAssetDataTests`(데이터 2건: 17종 PNG·JSON·`meta.pixelfx`, `fx.mjs` `SHEETS` 표와 1:1).

## 3. 세이브 스냅샷 확장안 (`SchemaVersion = 2`)

```csharp
public sealed record CompanionStateSnapshot
{
    public string SkyTimeMode { get; init; } = "fixed_twilight"; // "fixed_twilight" | "real_time"
    public bool AutonomousChatterEnabled { get; init; } = true;
    public int FocusWorkMinutes { get; init; } = 25;
    public int FocusBreakMinutes { get; init; } = 5;
    public DailyStatsSnapshot DailyStats { get; init; } = new();
    public List<string> UnlockedTrackIds { get; init; } = new();
    public string? SelectedTrackId { get; init; }
    public List<string> DiscoveredPostcardIds { get; init; } = new();
}
```
- `SaveGameSnapshot.CurrentSchemaVersion = 2`, `public CompanionStateSnapshot? Companion { get; init; }`.

---

## 4. 구현 순서 (교차 검토 반영 — 위험·의존성 순 5단위)

1. **단위 1 — 공통 기반 + `A-2` 포모도로·일일 리포트**: `CompanionStateSnapshot`, 스키마 v2, `CleanCompanion`, `CompanionGate`, `CanStartAmbient`, `FocusTimer`, `DailyStatsTracker`, `FocusTimerChip.tscn`, `ResourceTab` 리포트.
2. **단위 2 — `A-3` 승무원·소녀 자율 미니 잡담**: `ambient_chatter.json`, `AmbientChatterScheduler`, `MiniChatterBubble.tscn`(노출 영역 클램프, 일반 뷰 1줄 제한).
3. **단위 3 — `A-1` 현실 시각 하늘 + 희귀 날씨**:
   - **3a**: `AtmosphereDirector`, `AtmosphereTint` 전 층 전달, 시간 모드 전환 + DevShot 4구간 캡처 확인.
   - **3b**: `WeatherDirector`, 빗줄기(`DrawMultiline`)·반딧불이·유성우 + 빗소리 ASMR + 유휴 CPU 측정.
4. **단위 4 — `C-6` 희귀 풍경 목격 & 엽서 도감**: `RareSightingDirector`, `PostcardCatalog`, 노출 영역 50% 판정, `CodexTab` 엽서 필터.
5. **단위 5 — `B-5` 오르골 악보 & 주크박스**: `economy_sim` 기반 금화 가격 확정, `MusicBoxCatalog`, `AudioController` 2플레이어 크로스페이드, `SoundPanel` UI.

---

## 5. Claude 교차 검토 15회차 반영표 (`claude_review.md`)

| # | 심각도 | 대상 | 지적 요지 | 처리 | 반영 내용 |
|---|---|---|---|---|---|
| 1 | 높음 | 공통·B-5·C-6 | 스키마 v1 유지 시 구버전 실행 파일이 `Companion` 유실 저장 | 반영 | `SchemaVersion = 2` 상승 확정(구버전 읽기 전용 안전 모드 활용) |
| 2 | 높음 | A-1 | 황혼 에셋 곱셈 틴트 한계·근경 조명 불일치·`SkyTopColor` 띠 | 반영 | `AtmosphereTint` 전 층 일괄 전달 + `Morning/Day` 하늘 0층 코드 그라데이션 교체 + 1차 범위 오너 결정 카드 상정 |
| 3 | 높음 | B-5 | 악보 톱니 비용이 다음 구간 감정 조율 재화와 경쟁 | 반영 | 악보 **금화 전용**(`GearCost` 제거) + `economy_sim` 가격 산정 + 구매 확인 남는 금화 표시 |
| 4 | 높음 | 공통·A-1·A-3 | 해금 경계 불일치(0구간 서사 침해·미영입 승무원 발화) | 반영 | `CompanionGate.IsUnlocked` 단일화, A-2는 0구간용 `girlStates` 필터, 잡담 `requiredCrewIds` 필수 검증 |
| 5 | 중간 | A-2 | delta 상한·절전 중 만료 업적 부풀림·재시작 미정 | 반영 | `EndsAtUtc` 마감 시각 기반, 잠금/절전 시 자동 일시정지, 재시작 시 `Idle` |
| 6 | 중간 | A-1·A-3 | `TimeBandToken`(06/12/18/22) vs `DayPhase`(06/11/17/21) 불일치 | 반영 | `DayPhase` 경계를 기존 `06/12/18/22` 단일 함수로 통일 |
| 7 | 중간 | B-5 | 크로스페이드 1플레이어 한계·구간 BGM 우선순위·셔플 | 반영 | 보조 BGM 플레이어 1개, `SelectedTrackId` 우선·`ApplyBgmTheme` 통합, 셔플 1차 제외 |
| 8 | 중간 | A-3 | 필터 로직 중복 vs `girl_chat.json` 혼합 | 반영 | 별도 파일(`ambient_chatter.json`) + 기존 `GirlChatCatalog` 스키마·로더 재사용 |
| 9 | 중간 | A-3 | `fixed-canvas` 일반 뷰(18%)에서 2줄 말풍선 상단 잘림 | 반영 | 노출 영역 클램프 + 일반 뷰 1줄 제한·2줄은 확대 뷰 전용 |
| 10 | 중간 | 공통 | 독립 타이머 겹침 및 부재/차고 중 동작 규칙 부재 | 반영 | `CanStartAmbient` 최소 간격 90초·말풍선 1개·부재/차고/최소화 중 정지 |
| 11 | 중간 | A-1 | 날씨 18~35분은 지나치게 잦음 | 반영 | `Clear` 45~90분(시간당 1회 미만)으로 조정 |
| 12 | 중간 | A-1·C-6 | 파티클 개별 드로우콜·DPI 번짐·유휴 CPU 상승 위험 | 반영 | `DrawMultiline` 배치·`_p` 격자 스냅·최소화/부재 중 그리기 생략·유휴 CPU 실측 포함 |
| 13 | 중간 | C-6 | 상시 비행선과 중복·일반 뷰 18% 밖에서 안 보였는데 수집 | 반영 | 3척 편대 깃발 차별화 + 노출 영역 안 배치 및 50% 이상 노출 판정 |
| 14 | 중간 | A-2 | 자정 통과·시계 역행·복원 시 롤오버 규칙 미정 | 반영 | `utcNow.ToLocalTime()` 기준 `DateKey != today`(양방향) 즉시 롤오버, 복원 시 동일 검사 |
| 15 | 낮음 | B-5·C-6 | Core에 `res://` 경로 혼입 | 반영 | 경로·썸네일을 Game 표로 분리, Core/Game ID 집합 일치 테스트 추가 |
| 16 | 낮음 | A-2 | `🍅` 컬러 이모지 픽셀 폰트 깨짐 위험 | 반영 | 도트 아이콘 텍스처로 대체 |
| 17 | 낮음 | 공통 | `CompanionStateSnapshot` `Sanitize` 정규화 누락 | 반영 | `CleanCompanion` 정규화 및 경계 테스트 추가 |
| 18 | 낮음 | A-2 | 휴식 시 자동 머무르기 예약의 경제 접촉 | 반영 | 1차 범위에서 제외 |

---

## 6. 오너 결정 (2026-12-08 확정)

| ID | 항목 | 확정안 | 오너 답 (원문) |
|---|---|---|---|
| D-C1 | `A-1` 시간대 1차 범위 | **4구간(아침·낮·황혼·별밤) 구현 후 DevShot 실기 검수** | `(Recommended) 4구간(아침·낮·황혼·별밤) 구현 후 DevShot 실기 검수` |
| D-C2 | `C-6` 엽서 수집 방식 | **화면 노출 50%+ 자동 수집 + 클릭 시 소녀 코멘트 (B안)** | `(Recommended) 화면 노출 50%+ 자동 수집 + 클릭 시 소녀 코멘트 (B안)` |
| D-C3 | `B-5` 오르골 음원 | **1차 합성 오르골 루프 3곡으로 기능 먼저 완성 후 음원 교체** | `(Recommended) 1차 합성 오르골 루프 3곡으로 기능 먼저 완성 후 음원 교체` |
