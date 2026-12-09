# 희귀 날씨·풍경 렌더러 순수 레이아웃 분리 — 워커 보고서 (2026-12-09)

- 작업자: Orca 워커(Claude Opus 5.5), 브랜치 `tunde02/rare-fx-refactor`(지시서의 `rare-fx-refactor` 워크트리). `main` 병합·`git push` 하지 않음.
- 오너 요구(원문): "그리고 리서치를 진행하는 동안, 희귀효과 관련 구조 개편들 병렬로 진행할 수 있는 것들은 진행해줘."
- 대상: AI 로그 58번 구조 검토에서 "보고만" 한 7건(`_animTime` float 누적, 풍경별 시간 기준 혼용, 세로 화면 밖 그리기, `DrawSetTransform` 덮어쓰기, 매직 넘버·시트 이름 이중 기재, 해시 두 벌, pixelfx 상류 버전 미고정) + 클로저 할당.

## 1. 바뀐 파일

| 파일 | 내용 |
|---|---|
| `src/DesktopRail.Core/Companion/RareFxTypes.cs` (새) | `RareFxSheets`(17종 상수 + `All`), `FxViewport`(`SkyCeilingArt`, `SkyWidth`), `FxSheetMetrics`(`Duration`, `FrameAt(double)`), `FxLayer`, `FxSpriteDraw`, `FxTiledDraw`, `FxBounds`(`Empty`, `IsEmpty`), `FxHash.Unit01(seed, a, b, c)`, `RareFxMath`(`FitSkyAlt`, `FxPx`, `SkyFxFrontCeilingArt = 160`, `SkyLayerFor`, `IsSpriteVisible`, `AddIfVisible`) |
| `src/DesktopRail.Core/Companion/WeatherFxLayout.cs` (새) | 가랑비·반딧불이·유성우 배치. 반딧불이 경로는 정적 `ComputeFireflyPos`(로컬 함수 제거), 가로·세로 컬링, 유성 층 판정, 명명 상수·일정표 배열 |
| `src/DesktopRail.Core/Companion/SightingFxLayout.cs` (새) | 풍경 4종 배치. `elapsed = clamp(progress) * DurationSeconds` 단일 시간 기준, 컬링 전 클릭 영역, 불꽃 `prewarmSheets` 4장·층 판정, 알 수 없는 ID/null → `FxBounds.Empty` |
| `game/ExteriorView.Weather.cs` | 얇은 어댑터: 재사용 버퍼 `_fxTiledScratch`·`_fxSpritesScratch`, `CollectRareFx`, 층별 그리기, `afterFarRidge` 대리자 1회 생성(`_afterFarRidge ??= DrawAfterFarRidge`) |
| `game/ExteriorView.Sightings.cs` | 얇은 어댑터: `CollectSightingFx`(미리 올리기, `RareSightingBounds`), `DrawForegroundSighting` |
| `game/ExteriorView.cs` | `_animTime` → `double`, `Draw`가 `FxLayer.SkyBackdrop/SkyFront/Foreground`를 따르게 단순화, 매 프레임 람다 제거. 861 → **850줄** |
| `game/ExteriorView.Effects.cs` | `_animTime` 사인·주기 계산을 `(float)Math.Sin(double)`·`(float)(... % 1.0)`로. 임의 모듈로(`% 3600` 등) 없음. 톱니 각도만 `% Math.Tau`(사인·코사인 주기라 위상 튐 없음) |
| `game/SkyLayerRenderer.cs` | `Draw(..., double animTime = 0.0)`, `DrawNightStars`의 `Math.Sin(double)` |
| `game/PixelFxSheet.cs` | 메타를 `FxSheetMetrics Metrics`로, `FrameAt(double)`, 정적 `GetMetrics(name)`, `Prewarm(ImmutableArray<string>)`, 반전을 음수 너비로(`DrawSetTransform` 제거) |
| `tools/pixelfx/fx.mjs` | `EXPECTED_PIXELFX_VERSION = "0.3.1"`, `sync()`에서 `package.json` `version` 불일치·읽기 실패 시 경고 |
| `tools/pixelfx/BRIEF.md`, `docs/COMPANION_CONTENT_TECH.md` 2.6절 | 기대 상류 버전 `patch-gg/pixelfx` 0.3.1, 구조 개편 요약 |
| `tests/DesktopRail.Core.Tests/RareFxLayoutTests.cs` (새) | 시뮬레이션 26건 |
| `tests/DesktopRail.Core.Tests/RareFxAssetDataTests.cs` (새) | 데이터 2건 |

`Main.Draw.cs`의 `_exterior.Draw(...)` 시그니처는 그대로다.

## 2. 좌우 반전 실측 (Godot 4.7.2 Compatibility)

추측하지 않고 실측했다. 임시 프로브(커밋하지 않음, 측정 뒤 제거)로 `express_loco` 프레임 3(기준점 (16, 55) — 좌우 비대칭이라 위치 차이가 드러난다)을 같은 기준점 x=600에 다섯 줄로 그려 `--dev-capture=3`(확대 뷰)으로 찍고 픽셀을 비교했다. 그림: `flip_probe_express_loco.png`(위에서부터 0~4번 줄).

| 줄 | 방식 | 그려진 가로 범위(기준점 기준) | 예전 변환 방식과 픽셀 차이 |
|---|---|---|---|
| 0 | 반전 없음 | -9 ~ +97 (불투명 픽셀) | (거울상이 1번 줄과 차이 0) |
| 1 | 예전: `DrawSetTransform(x, 0, scale(-1, 1))` + 리셋 | -97 ~ +9 | 기준 |
| 2 | `Rect2(x - (W - pivotX)*px, y, -W*px, H*px)` | -97 ~ +9 | **0** |
| 3 | `Rect2(x + pivotX*px, y, -W*px, H*px)` | +39 ~ +145 | 6820픽셀 다름 (W=136만큼 오른쪽으로 밀림) |
| 4 | 목적 사각형 양수 + `src` 음수 너비 | -97 ~ +9 | **0** |

- 결론: Godot 4.7.2 Compatibility의 `DrawTextureRectRegion`은 음수 너비 사각형을 **정규화하지 않는다**. `Position.X`가 왼쪽 끝으로 남고 `[Position.X, Position.X + |W|]`에 좌우 반전으로 그린다. `src` 음수 너비도 같은 결과다.
- 채택: 2번(목적 사각형 음수 너비). 이유: 호출부가 걸어 둔 캔버스 변환을 덮어쓰거나 단위 변환으로 되돌리지 않는다. 결과는 `PixelFxSheet.Draw` 주석에 기록했다.
- 실제로 반전되는 시트(반딧불이 기준점 16/32, 불꽃 셸 120/240, 야자수 150/300)는 기준점이 가운데라 2번과 3번이 같았을 것이다. 그래서 비대칭 시트로 따로 쟀다.
- 측정 중 실수: 첫 두 번은 프로브를 창 위 투명 영역(y=40)에 그리거나 반전 스프라이트가 옆 칸 위에 겹치게 배치해 비교가 무효였다. 세 번째부터 변형마다 한 줄씩 같은 x에 두고, 캡처와 캔버스의 세로 어긋남(+108px)을 검은 사각형 위치로 재서 보정했다.

## 3. 시각 회귀 확인

같은 명령으로 바꾸기 전(작업 시작 시점 코드)과 뒤를 찍어 위아래로 붙였다(`cmp_*.png`, 위 = 전, 아래 = 후). 실행마다 시작 시점이 수십 ms씩 달라 픽셀 단위로 같지는 않으므로 직접 열어 보고 판정했다.

| 화면 | 명령(공통 `--no-save`) | 판정 |
|---|---|---|
| 일반 뷰 불꽃 6초 | `--dev-time=21:30 --dev-sighting=fireworks --dev-capture=6,12` | 같음. 지붕 앞 층, 창 위쪽 띠 고도, 좌우 반전된 셸 위치 동일 |
| 확대 뷰 불꽃 12초 | 위 + `--dev-start-view=expanded` | 같음. 실루엣 뒤 층, 야자수 꼬리·셸 위치 동일(프레임 1~2장 차이) |
| 일반 뷰 유성 8초 | `--dev-time=21:30 --dev-weather=meteor --dev-capture=8,14` | 같음. 사선 위치·지붕 앞 층 |
| 일반·확대 뷰 반딧불이 8초 | `--dev-weather=fireflies --dev-capture=8` | 같음. 개체 위치·밝기·잔상 동일(확대해 대조) |
| 일반 뷰 철새 30초 | `--dev-time=19:00 --dev-sighting=birds --dev-capture=30` | 같음 |
| 확대 뷰 비행선 60초 | `--dev-time=12:00 --dev-sighting=airship --dev-start-view=expanded --dev-capture=60` | 같음. 3척 위치·호위함 색 |
| 일반 뷰 급행열차 12초 | `--dev-time=12:00 --dev-sighting=express --dev-capture=12` | 같음 |

- 실행 로그에 오류·경고 없음.
- 스크린샷은 저장소 용량 때문에 256색으로 줄였다(도트 그림이라 판정에 지장 없음).

## 4. 동등성을 지키려고 한 것

- 해시: `FxHash.Unit01(seed, a, b, c)`의 시드를 예전 `WeatherHash01`(0x9E3779B9)·`SightHash01`(0x5BD1E995) 상수로 주면 예전과 비트 단위로 같다. 테스트가 예전 식을 그대로 옮겨 9,600가지 입력에서 비교한다.
- `FxPx`: Godot `Mathf.Round(float)`가 짝수 쪽 반올림(GodotSharp 4.7.2 문서 "halfway cases rounded towards the nearest multiple of two")이라 Core는 `MathF.Round`(같은 규칙)를 쓴다.
- 그리기 순서: 하늘 층은 유성 → 불꽃, 반딧불이는 잔상 → 본체, 급행열차는 객차(뒤에서 앞) → 기관차, 비행선은 호위함 → 선두. 예전과 같다.
- 노출 규칙: 세기 0.01 이하 날씨 생략, 유성·불꽃 층 판정(천장 160도트), 시트 누락 시 건너뛰기, 비행선 호위함 시트가 없으면 선두 시트로 대신 그리기, 급행열차·철새·비행선 필수 시트 누락 시 클릭 영역 비움, 불꽃은 시트 누락에도 하늘 클릭 영역 유지 — 모두 예전 그대로.
- 미리 올리기: 예전에는 `Prewarm`이 그 프레임의 시트 조회보다 먼저였고, 지금은 Core가 메타를 조회한 뒤에 `Prewarm`을 부른다. 한 프레임에 새로 읽는 시트 수(최대: 미리 올리기 1장 + 막 쏜 발 1장)는 같다. 풍경 시작 프레임에는 쏜 발이 없어(첫 발 0.2초) 시트를 찾지 않는 것을 테스트로 지킨다.
- 시간 기준 통일로 달라지는 것: 비행선 출렁임·프레임, 철새 날갯짓·고도 흔들림이 앱 누적 시간 대신 풍경 경과 초를 따른다. 같은 경과 초면 같은 그림이라 접혔다 돌아와도 위치·날갯짓이 이어진다. 주기·진폭은 같아 움직임 느낌은 같고, 진행률이 연속이라 프레임도 연속이다. 급행열차 2회 통과는 `elapsed / (Duration / 2)`로 예전 `(t * 2) % 1`과 같은 식이다.

## 5. 스스로 내린 결정

- 스프라이트 버퍼는 지시대로 1개(`_fxSpritesScratch`)로 두고 앞쪽을 날씨, 뒤쪽을 풍경 구간으로 나눴다. 이유: 날씨(유성)와 풍경(불꽃)이 같은 하늘 층에 섞여 그려지고 날씨 전경(반딧불이)은 한참 뒤에 그려져, Collect를 그리는 자리마다 다시 부르지 않으려면 두 목록이 동시에 살아 있어야 한다. 그래서 `Collect`는 목록을 비우지 않고 **덧붙이며**, 비우는 것은 호출부다(`Collect` 문서 주석과 테스트에 명시).
- 비 타일 위 끝을 `vp.Top` 대신 `vp.VisibleTopY`로 잡았다. 고정 캔버스(확대 뷰)에서 창 위 잘린 영역에 깔던 타일을 안 그린다. 격자가 레일(아래 끝) 기준이라 보이는 무늬는 같다.
- `afterFarRidge` 람다를 한 번 만든 대리자 + 필드(`_ridgeCtx`)로 바꿨다(클로저 할당 개편). 이 블록과 하늘 층 그리기는 `ExteriorView.Weather.cs`로 옮겨 `ExteriorView.cs`를 850줄로 줄였다.
- 반딧불이 경로를 `double`로 계산한다(장시간 실행 시 사인 위상 정밀도). 화면 위치는 예전처럼 도트 격자에 반올림한다.
- `FxViewport`에 지시서에 없던 계산 프로퍼티 `SkyWidth`(= `max(320*scale, refW)`, 4곳에서 쓰던 식)를 더했다.

## 6. 시도했다 버린 것

- 반전 실측 프로브 1·2차 배치(창 투명 영역에 그림, 반전 스프라이트가 옆 칸에 겹침) — 위 2절.
- 실행 간 캡처 픽셀 차이 비율로 회귀를 판정하려 했으나 배경 스크롤·시작 시점 차이로 0.3~16%가 섞여 쓸 수 없었다. 직접 열어 보고 판정했다.

## 7. 검증

- `.\tools\run_checks.ps1`(최종, `.checks/checks-20261209-103801.log`): 데이터 **14/14**(12 → 14), 시뮬레이션 **342/342**(316 → 342), 게임 빌드 경고 0, KeyProbe `--selftest` PASS, 경제 시뮬레이터 = 기준 출력. **전부 PASS**.
- `.\tools\run_checks.ps1 -Tier godot`(`.checks/checks-20261209-103218.log`): **4/4 PASS**.
- 참고: 첫 실행(`checks-20261209-103139.log`)에서는 KeyProbe만 `selftest group1..4 = 0,0,2,2`로 FAIL했고, 단독 재실행 3회도 `0,0,2,3`·`4,3,0,2`·`4,2,2,2`였다. 자가 시험은 실제 전역 키 입력도 함께 세므로 그때 이 PC에서 타이핑이 있었던 것으로 보인다(추정). 이번 변경은 `tools/KeyProbe`, `src/DesktopRail.Windows`, 입력 코드를 건드리지 않았고, 최종 실행에서는 PASS했다.
- 로그: `.checks/checks-*.log`(저장소에 넣지 않음).

## 8. 남은 것·불확실

- 중간 뷰(`focusLocomotive`)는 자동으로 띄울 방법이 없어 캡처하지 못했다(불확실). 같은 `FxViewport` 경로를 쓰고 Core 테스트가 천장별 층 전환을 확인한다.
- 장시간(수 일) 실행에서의 실제 화면은 확인하지 못했다. `FrameAt` 10⁶초 정확성만 단위 테스트로 확인했다(불확실).
- 내보낸 빌드에서의 동작은 이번에도 확인하지 않았다(로드 경로는 바꾸지 않음).
- AI 활용 로그(`docs/ai-log/`)·HANDOFF 갱신은 메인 에이전트 몫으로 남겼다.
- 작업 중 Godot 임포트가 만든 `.import`·`.uid` 생성물(줄바꿈 변경 포함)은 커밋하지 않고 되돌렸다.
