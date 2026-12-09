# 작업: 동반자 v2 단위 ④ 구현 (신규 `pixelfx` 4종 · 팔레트 변종 4종 · 기상 조율기 신규 3종 · 복합 조건부 유인 · 도감 단서 · 관찰 스크립트 9종 · 스탬프 14/14 개방)

저장소·브랜치: `project-rail`, 현재 부여된 child worktree 브랜치(Orca `new-child` 브랜치, `tunde02/companion-v2-unit4`)에서 작업한다. **`main` 병합 및 `git push` 금지.** (`Co-Authored-By` 커밋 트레일러 금지. 메인 에이전트가 교차 검토 13회차·정식 대사 확정 후 병합한다.)

먼저 읽을 것:
- `AGENTS.md` 전체("프로토타입 & 빌드", "테스트 단계", 800줄 분할 규칙, 가상 키 `F13`만 사용 및 사용자 마우스 조작 금지)
- `docs/COMPANION_V2_TECH.md` — 1.2 · 1.4 · 1.5 · 2.3 · 3 · 7.2 · 8 · 9 · 10 · 16절
- `pixelfx` 계약 및 레퍼런스:
  - `tools/pixelfx/BRIEF.md`, `tools/pixelfx/fx.mjs`
  - `.agents/skills/pixelfx/SKILL.md`, `.agents/skills/pixelfx/docs/AUTHORING.md` (먼저 아래 워크트리 복사 선행 후 읽기)
  - 참고 기존 효과: `.agents/skills/pixelfx/src/fx/weather/snow.js`, `aurora.js`, `tools/pixelfx/fx/rail/rain-tile.js`, `rain-ground.js`, `airship.js`, `sunset-bird.js`, `express-loco.js`, `express-coach.js`, `.agents/skills/pixelfx/src/fx/explosions/firework-burst.js`
- Core 파일:
  - `src/DesktopRail.Core/Companion/RareFxTypes.cs`
  - `src/DesktopRail.Core/Companion/WeatherFxLayout.cs`
  - `src/DesktopRail.Core/Companion/SightingFxLayout.cs`
  - `src/DesktopRail.Core/Companion/WeatherDirector.cs`
  - `src/DesktopRail.Core/Companion/WeatherTunerCatalog.cs`
  - `src/DesktopRail.Core/Companion/PostcardCatalog.cs`
  - `src/DesktopRail.Core/Companion/RareSightingDirector.cs`
  - `src/DesktopRail.Core/Companion/MilestoneCatalog.cs`
  - `src/DesktopRail.Core/Companion/CompanionModels.cs`, `MusicBoxCatalog.cs`
  - `src/DesktopRail.Core/SnapshotJson.Companion.cs`
  - `src/DesktopRail.Core/GameSession.cs`, `GameSession.Companion.cs`, `GameSession.WeatherTuner.cs`
- Game/UI/Test 파일:
  - `game/Main.cs`, `Main.WeatherTuner.cs`, `Main.Input.cs`, `Main.DevCompanion.cs`, `Main.DevShot.cs`
  - `game/ExteriorView.Weather.cs`, `ExteriorView.Sightings.cs`, `game/PixelFxSheet.cs`
  - `game/ui/DialogueBubblePanel.cs`, `game/ui/CodexTab.cs`, `game/ui/EmotionTunerCard.Weather.cs`
  - `game/data/milestones.json`, `tests/DesktopRail.Core.Tests/DesktopRail.Core.Tests.csproj`
  - `tests/DesktopRail.Core.Tests/RareFxAssetDataTests.cs`, `RareSightingTests.cs`, `WeatherTunerAndStallTests.cs`, `AtmosphereWeatherTests.cs`, `MilestoneTests.cs`

---

## 오너 요구(원문)
- 작업 지시(2026-12-09): `"다음 작업 진행"` (`HANDOFF.md` 5.0-b 4번째 단위: 단위 ④ 착수)
- 모델 보완(2026-12-09): `"현재 claude 토큰량이 많으니, 기본 모델을 opus medium에서 opus high로 변경. 나머지는 그대로 진행하면 돼."`
- 확정 설계(`docs/COMPANION_V2_TECH.md` v0.2): 1.4절 v2 열거형 동결 계약 및 3.1~3.4절 · 7.2절(`postcards_4`, `postcards_all` 개방).

## rail이 덧붙인 조건(이유)
1. **워크트리 선행 준비 (`pixelfx` 체크아웃 · Godot `.import` 캐시)**:
   - `.agents/skills/pixelfx/`는 `.gitignore` 대상이라 새 워크트리에 없다. 작업 시작 직후 아래 명령으로 메인 저장소의 읽기 전용 사본을 워크트리 안에 복사한 뒤 사용한다(메인 저장소 폴더 안 파일은 수정 금지):
     `Copy-Item -Recurse -Force "C:\Users\JSH\Documents\Workspace\project-rail\.agents\skills\pixelfx" ".agents\skills\pixelfx"`
   - 이 워크트리에 Godot uid 캐시가 없어 첫 `-Tier godot` 실행 시 `MCPRuntime` 오토로드 에러가 나면 `--headless --import`로 캐시를 만든 뒤, 줄끝만 바뀐 기존 `.import` 파일은 `git checkout --`으로 되돌려 커밋에 섞지 않는다(단위 ③ 교훈).
   - 주의: 사전 훅(`block_delete.py`)이 `Remove-Item`/`rm`/`del`을 차단한다. 쓰다 버릴 `.js` 초안은 `tools/pixelfx/fx/rail/`에 남기지 말고 필요 시 `.checks/`로 `Move-Item` 해 정리하며, PNG/JSON 생성물만 커밋한다.

2. **`pixelfx` 제작 품질 & 기존 17종 시트 무변경 규약**:
   - `tools/pixelfx/BRIEF.md` (`0.3.1` 상류, `Math.random` 금지, 배경 채우기 금지, 1도트=2px, 저휘도·k=0.2~0.5)와 `.agents/skills/pixelfx/SKILL.md`("Look, judge, fix" 최소 3회, `node tools/pixelfx/fx.mjs check <name>` 통과)를 엄수한다.
   - `node tools/pixelfx/fx.mjs sheets` 실행 시 **기존 17종 시트 PNG/JSON은 덮어쓰거나 변경하지 않는다**. 신규 11종만 이름 필터로 굽는다(예: `frost`, `steam_mist`, `sunshower`, `ether_aurora`, `airship_gold`, `airship_small_gold`, `bird_frost`, `firework_ether`, `express_loco_midnight`, `express_coach_midnight`).

3. **JSON 스키마 정확 고정 (`game/data/sighting_scripts.json`) 및 `[초안]` 유지**:
   - 정식 대사 및 엽서 5종 정식 문구는 Gemini 작성 + Claude 19회차 교차 검토 뒤 메인 에이전트가 교체한다. 워커는 아래 **정확한 JSON 스키마**에 맞춰 `game/data/sighting_scripts.json`을 작성하되 모든 `lines[].text`와 `PostcardCatalog` 신규 5종 문구(`Title`/`Summary`/`UnlockHint`/`GirlComment`/`GirlNote`)에 `[초안] ` 접두사를 붙여 구현·테스트·캡처를 완수한다(단 `58자` 길이 검증은 `[초안] ` 포함 58자 이내로 맞춘다).
   - `game/data/sighting_scripts.json` 형식:
     ```json
     {
       "schemaVersion": 1,
       "scripts": [
         {
           "id": "obs_airship_fleet",
           "postcardId": "postcard_airship_fleet",
           "title": "...",
           "lines": [
             { "speaker": "girl", "mood": "smile", "text": "[초안] ..." }
           ]
         }
       ]
     }
     ```
   - 9종 ID 매핑:
     - `obs_airship_fleet` ↔ `postcard_airship_fleet`
     - `obs_sunset_birds` ↔ `postcard_sunset_birds`
     - `obs_clocktower_fireworks` ↔ `postcard_clocktower_fireworks`
     - `obs_express_pass` ↔ `postcard_express_pass`
     - `obs_airship_fleet_gold` ↔ `postcard_airship_fleet_gold`
     - `obs_sunset_birds_frost` ↔ `postcard_sunset_birds_frost`
     - `obs_clocktower_fireworks_ether` ↔ `postcard_clocktower_fireworks_ether`
     - `obs_express_pass_midnight` ↔ `postcard_express_pass_midnight`
     - `obs_ether_aurora` ↔ `postcard_ether_aurora`

4. **1.4절 세이브 하위 호환 & 열거형 동결 계약 엄수**:
   - `StoryModels.cs`의 `NarrativeKind` 등 v2 기존 열거형에는 **절대 새 멤버를 추가하지 않는다**. 첫 목격 관찰 대화는 `NarrativeKind.Ambient` + `DialogueBubble`의 `SourceId = "sighting:" + script.Id`로 재생하고, 해금·중복 방지는 이미 v3 스키마에 선행 정의된 `CompanionStateSnapshot.ObservedSightingScriptIds`만 사용한다.
   - `WeatherKind`에 3개 멤버(`FrostSnow`, `GoldenSteamMist`, `SunshowerSparkle`)를 추가할 때, 단위 ①에서 `TrainStateSnapshot.PendingTunedWeather`에 `LenientEnumConverter`를 달아 두었고 `TunedWeatherKind`는 문자열이라 v3 세이브 하위 호환이 유지되는지 `SaveSchemaV3Tests`/`WeatherTunerAndStallTests`로 확인한다.

5. **800줄 파일 상한 엄수 (`AGENTS.md`)**:
   - `game/ui/CodexTab.cs`(현재 715줄)는 엽서 힌트/관찰 기록/개발 헬퍼 추가 후 **780줄 이하**를 유지한다.
   - `game/Main.DevShot.cs`(현재 780줄)에 긴 switch나 메서드를 직접 덧붙이지 말고, 파싱·적용 헬퍼는 `game/Main.DevCompanion.cs`(393줄)에 두고 `Main.DevShot.cs`에서는 1~2줄 호출만 추가해 **790줄 이하**를 유지한다.
   - 수정한 모든 `.cs` 파일은 800줄 이하여야 한다.

6. **자동화 안전 규약 (`AGENTS.md`)**:
   - 가상 키는 `F13` 외 전송 금지, 사용자 마우스 이동/조작 금지. 캡처는 `--dev-multi --no-save --dev-capture=3 --dev-screen=... --dev-shot-out=...`를 사용한다.

---

## 할 일

### A. `pixelfx` 신규 4종 제작 + 팔레트 변종 7시트 추가
1. **`tools/pixelfx/fx/rail/` 신규 4종 작성 (각 3회 이상 Look, judge, fix + `fx.mjs check` 통과)**:
   - **`frost-snow-tile.js`** (`size: [256, 160]`, `origin: [0, 0]`, `duration: 4`, `loop: true`, `fps: 15`, ~9.8MB):
     - `rain-tile.js`·`weather/snow.js` 기법 참고. 3깊이(원경 1px 점·중경 2px 부드러운 조각·근경 3×3/+ 십자 결정) 사선 눈송이 + 드문 육각/4각 은빛 반짝임. X/Y/t 완전 무이음 타일. 차가운 흰색 원색 대신 남보라·황혼 하늘과 어울리는 은청빛(`#405478`~`#eaf4ff`) + 절제된 빛 버퍼(`k=0.2~0.35`).
   - **`steam-mist-band.js`** (`size: [256, 96]`, `origin: [0, 88]`, `duration: 4`, `loop: true`, `fps: 12`, ~4.7MB):
     - `rain-ground.js` 배치 모델 참고(레일 위 띠, y=88 기준). `tileNoise`/`loopNoise` 또는 4초 루프 입자 구름으로 가로 X/t 무이음 황금빛·호박빛 증기 안개 띠 구현. **상단·하단 경계가 알파 0으로 자연스럽게 소멸**해 타일 사각 컷오프가 절대 보이지 않게 한다. 저채도 황동·호박(`#3c2418`~`#f4c878`) + 은은한 glow(`k<=0.25`).
   - **`sunshower-tile.js`** (`size: [256, 160]`, `origin: [0, 0]`, `duration: 4`, `loop: true`, `fps: 15`, ~9.8MB):
     - `rain-tile.js` 기반의 맑고 가벼운 여우비: 가는 사선 빗줄기(일반 비보다 옅고 따뜻함) + 반짝이는 금빛 프리즘 입자·짧은 햇빛 빗방울(따뜻한 황금·크림 `#5a4a3a`~`#fff4c4`), X/Y/t 완전 무이음, 눈부심 주의.
   - **`ether-aurora.js`** (`size: [320, 112]`, `origin: [160, 96]`, `duration: 4`, `loop: true`, `fps: 12`, ~6.9MB):
     - `weather/aurora.js` 참고. 수직 커튼 리본 다중 밴드(아래 에메랄드·시안 코어 → 위로 자수정 보라·남보라 띠로 천천히 흩어짐), 도트 리본 계단 + 반투명 빛 커튼(light 버퍼 `k=0.22~0.40`). **좌·우·상·하 4면 모두 알파 0으로 감쇠**해 프레임 사각 테두리가 보이지 않아야 하며 4초 주기(`TAU * phase`)로 매끄럽게 루프해야 한다.
   - 각 효과의 `records/rail/<name>/contact.png`를 `docs/ai-log/assets/companion-v2-unit4/`에 `contact_frost_snow.png`, `contact_steam_mist.png`, `contact_sunshower.png`, `contact_ether_aurora.png`로 복사하고 이미지 도구로 열어 검수한다.
2. **`tools/pixelfx/fx.mjs` `SHEETS` 표에 11종 추가 (기존 17종 불변)**:
   - 신규 4종: `frost_snow_tile`, `steam_mist_band`, `sunshower_tile`, `ether_aurora`
   - 팔레트 변종 7종(각 기존 `.js`의 `meta.options` 팔레트 필드명을 정확히 확인해 맞춰 넣는다!):
     - `airship_gold` (`rail/airship`, `fps: 15`) / `airship_small_gold` (`rail/airship`, `fps: 15`, `small: 1` 포함): 축전 금빛 기낭(`palette`), 자주·금 띠(`band`), 짙은 적갈색 나무(`wood`), 밝은 호박/금빛 등불(`glow`).
     - `sunset_bird_frost` (`rail/sunset-bird`, `fps: 15`): 서리청·남백 실루엣(`palette`), 얼음빛 시안/은백 역광 테두리(`rim`).
     - `firework_ether_a` (`explosions/firework-burst`, `fps: 15`, `seed: 17`): 에테르 자수정 보라 `palette` + 시안 화이트 `core`.
     - `firework_ether_b` (`explosions/firework-burst`, `fps: 15`, `seed: 23`): 에테르 청록·에메랄드 `palette` + 라벤더 `core`.
     - `express_loco_midnight` (`rail/express-loco`, `fps: 15`): 깊은 밤 남보라 `palette`, 은빛 `brass` 자리, 은청 `wheel`/`steel`, 창백한 청록 `warm`(전조등/창문), 푸른 안개빛 `smoke`.
     - `express_coach_midnight` (`rail/express-coach`, `fps: 15`): 동일 심야 팔레트(`palette`, `brass`, `wheel`, `steel`, `warm`).
   - Filter로 11종만 `node tools/pixelfx/fx.mjs sheets ...` 실행해 `game/assets/fx/*.png` + `*.json` 생성.

### B. Core (`src/DesktopRail.Core`)
1. **`Companion/WeatherDirector.cs`**:
   - `WeatherKind`에 `FrostSnow`, `GoldenSteamMist`, `SunshowerSparkle` 추가(기존 값 순서 불변: `Clear=0, LightRain=1, Fireflies=2, MeteorShower=3`).
   - `IsRainAudioActive => (ActiveKind == WeatherKind.LightRain || ActiveKind == WeatherKind.SunshowerSparkle) && Intensity > 0.01f;`.
   - `PickWeatherForPhase(DayPhase, Random)` 확률 분포 반영(아침/낮 4기상, 황혼 5기상, 밤 5기상 — 위 `COMPANION_V2_TECH` / 할 일 분포).
2. **`Companion/WeatherTunerCatalog.cs`**:
   - `All`에 3종 추가(기존 3종 뒤):
     - `(WeatherKind.FrostSnow, "tuner_frost_snow", "은빛 서리눈 결정판", "은빛 서리눈", 40.0)`
     - `(WeatherKind.GoldenSteamMist, "tuner_golden_steam_mist", "황금 증기 분사 밸브", "황금 증기 안개", 45.0)`
     - `(WeatherKind.SunshowerSparkle, "tuner_sunshower_sparkle", "여우비 프리즘 거울", "여우비", 50.0)`
3. **`Companion/RareFxTypes.cs`**:
   - `RareFxSheets`: 11개 상수(`FrostSnowTile`, `SteamMistBand`, `SunshowerTile`, `EtherAurora`, `AirshipGold`, `AirshipSmallGold`, `SunsetBirdFrost`, `FireworkEtherA`, `FireworkEtherB`, `ExpressLocoMidnight`, `ExpressCoachMidnight`) 추가 및 `All`에 28종 전부 등록.
4. **`Companion/WeatherFxLayout.cs`**:
   - `Collect`: `FrostSnow` (`FxLayer.Foreground`, `FrostSnowTile` 하늘 전체 타일), `GoldenSteamMist` (`FxLayer.Foreground`, `SteamMistBand` 레일 위 가로 띠, `RainGround` 동일 정렬), `SunshowerSparkle` (`FxLayer.Foreground`, `SunshowerTile` 하늘 전체 타일) 추가.
5. **`Companion/PostcardCatalog.cs`**:
   - `PostcardDefinition`에 `ImmutableArray<WeatherKind> AllowedWeathers = default, string? RequiredTrackId = null` (기본값으로 기존 호출/테스트 호환) 및 `public bool IsConditionalVariant => (!AllowedWeathers.IsDefaultOrEmpty) || !string.IsNullOrWhiteSpace(RequiredTrackId);` 추가.
   - 신규 5종 상수(`AirshipFleetGoldId`, `SunsetBirdsFrostId`, `ClocktowerFireworksEtherId`, `ExpressPassMidnightId`, `EtherAuroraId`) 및 정의 추가(총 9종). 조건(`AllowedPhases`, `AllowedWeathers`, `RequiredTrackId`, `DurationSeconds`)은 `COMPANION_V2_TECH` 3.2절·16절대로 정확히 설정하고, 텍스트 필드 5종에는 `[초안] ` 임시 문구를 넣는다.
6. **`Companion/SightingFxLayout.cs`**:
   - 5종 렌더링 배치 추가:
     - `AirshipFleetGoldId` (`AirshipGold`/`AirshipSmallGold`, `UseNearTint: false`), `SunsetBirdsFrostId` (`SunsetBirdFrost`, `UseNearTint: false`), `ExpressPassMidnightId` (`ExpressLocoMidnight`/`ExpressCoachMidnight`, `UseNearTint: false`).
     - `ClocktowerFireworksEtherId`: `layer = RareFxMath.SkyLayerFor(vp)`, `prewarmSheets = EtherFireworkPrewarmSheets` (`FireworkEtherA`, `FireworkEtherB`), `FireworkSchedule` 13발 전체를 `(i + cycleIdx) % 2 == 0 ? FireworkEtherA : FireworkEtherB`로 발사(`s.Shell < 0`도 `FitFireworkAlt` 고도에서 `FireworkEtherB` 발사 — 야자수 로켓 없이 에테르 불꽃만 사용).
     - `EtherAuroraId`: `layer = RareFxMath.SkyLayerFor(vp)`, `metrics(RareFxSheets.EtherAurora)` 사용. `vp.SkyWidth`에 2~3개 오로라 커튼(`XFrac`: 예 `0.24f, 0.56f, 0.84f`)을 배치하되 고도는 `RareFxMath.FitSkyAlt(205f..235f, vp.SkyCeilingArt, 128f, 290f, -12f, 28f)` 적용, `progress` `[0, 0.10]` 페이드인·`[0.90, 1.0]` 페이드아웃(`Alpha`), 서로 다른 위상 오프셋/`FlipX` 적용. `BoundsAccumulator`로 클릭 영역 계산.
7. **`Companion/RareSightingDirector.cs`**:
   - `SightingUpdateContext` `readonly record struct` 추가(설계 3.3절 14필드).
   - `Update(in SightingUpdateContext ctx, ref double lastAmbientSeconds, out PostcardDefinition? autoCollectedPostcard, Random? rng = null)` 구현(기존 테스트 편의를 위해 기존 시그니처가 필요하면 `SightingUpdateContext` 오버로드로 위임 또는 테스트를 `SightingUpdateContext`로 깔끔히 전환).
   - `CooldownSeconds` 읽기 전용 프로퍼티 추가.
   - `OnPlayerWeatherTuned(Random? rng = null)`: `_cooldownSec = Math.Min(_cooldownSec, RollRange(rng ?? Random.Shared, 300.0, 720.0));` 딱 1회 적용 후 `_tunedEdgeConsumed = true`.
   - `MarkTunedWeatherRestored()`: 세이브 복원된 조율 기상에서는 에지가 재발동하지 않도록 `_tunedEdgeConsumed = true` 설정.
   - `Update` 내부: `ctx.IsWeatherTunedByPlayer && ctx.ActiveWeather != WeatherKind.Clear`이면 `!_tunedEdgeConsumed`일 때 `OnPlayerWeatherTuned(random)` 호출(Active가 없을 때 또는 무관하게 에지 소비), 반대로 조건이 꺼지면 `_tunedEdgeConsumed = false`.
   - `PickForContext(DayPhase phase, WeatherKind activeWeather, string? activeMusicTrackId, IReadOnlyCollection<string> discoveredIds, Random rng)`:
     - 조건 일치 판정: `AllowedPhases.Contains(phase)` && `(AllowedWeathers.IsDefaultOrEmpty || AllowedWeathers.Contains(activeWeather))` && `(string.IsNullOrWhiteSpace(RequiredTrackId) || string.Equals(RequiredTrackId, activeMusicTrackId, StringComparison.Ordinal))`.
     - 미수집 조건부 변종·신규(`undiscoveredVariants`: `!discoveredIds.Contains(p.Id) && p.IsConditionalVariant`)가 있으면 **85%** 확률로 `undiscoveredVariants` 우선, 아니면 일반 `undiscovered`(75%), 그 외 `eligible`에서 선택.
8. **`Companion/SightingScriptCatalog.cs` & `GameSession.cs`**:
   - `SightingScriptDef(Id, PostcardId, Title, List<DialogueLine> Lines)`, `SightingScriptData(SchemaVersion, List<SightingScriptDef> Scripts)`.
   - `SightingScriptCatalog`: `LoadFromJson`/`LoadFromFile`/`Validate`/`FindByPostcardId`/`FindById`. 검증: `SchemaVersion == 1`, `Scripts.Count == PostcardCatalog.All.Length`, 모든 `PostcardCatalog.All` ID와 **1:1 매핑**, `Lines.Count` 3~5줄, `speaker`는 `girl` | `scientist`, `mood`는 `girl`(`neutral`|`smile`) · `scientist`(`warm`|`cynical`), 각 `text` 비공백 및 **58자 이내**.
   - `GameSession`: `SightingScripts` (`SightingScriptCatalog.Empty`), `AttachSightingScripts(SightingScriptCatalog catalog)`, `HasObservedSightingScript(string scriptId)`, `MarkSightingScriptObserved(string scriptId)` (`CompanionSettings.ObservedSightingScriptIds` 기록 + `MarkDirty()`).
9. **`Companion/MilestoneCatalog.cs`**:
   - `OpenFeatureGates`에 `GateVariant` 추가 (`core` 9 + `weather` 1 + `quest` 2 + `variant` 2 = **14/14** 스탬프 전체 개방).

### C. Game / UI (`game/`)
1. **데이터 로드·관찰 스크립트 재생 (`Main.cs`, `Main.WeatherTuner.cs`, `Main.Input.cs`, `DialogueBubblePanel.cs`)**:
   - `Main.cs`: 초기화 시 `res://data/sighting_scripts.json` 로드(`TryReadResOrAdjacentJson` 패턴) → `_session.AttachSightingScripts(catalog)`.
   - `Main.cs`: `_rareSightingDirector.Update(new SightingUpdateContext(...), ...)`로 전환.
   - `Main.WeatherTuner.cs`: `InitWeatherTuner()`에서 `_session.TunedWeatherKind` 복원 시 `_rareSightingDirector.MarkTunedWeatherRestored()` 호출; `OnWeatherTunerTriggered()`에서 `_rareSightingDirector.OnPlayerWeatherTuned(_rng)` 호출.
   - 공통 헬퍼 `TryPlaySightingObservationScript(PostcardDefinition postcard, double now)` 작성(예: `Main.cs` 또는 `Main.WeatherTuner.cs`에 배치, 두 파일 800줄 여유 확인 — `Main.cs` 593줄, `Main.WeatherTuner.cs` 104줄):
     - 첫 수집(`_session.DiscoverPostcard(postcard.Id) == true`) 시 `SightingScripts.FindByPostcardId(postcard.Id)`를 찾아 아직 `!_session.HasObservedSightingScript(script.Id)`이면 `MarkSightingScriptObserved(script.Id)`를 호출한다.
     - `!_isTextInputFocused && !_bubble.IsOpen && !_bubble.IsCasualOpen && !_cutscene.IsActive`일 때 `_bubble.OpenCasual(new NarrativePresentation(EntryId: $"sighting:{script.Id}", SourceId: $"{DialogueBubblePanel.SightingScriptSourcePrefix}{script.Id}", Kind: NarrativeKind.Ambient, DisplayMode: CutsceneDisplayMode.Notification, Title: script.Title, Lines: script.Lines, ...), Story.GirlMoodState, Story.PendingStoryDialogueCount)`를 열어 3~5줄 관찰 대화를 재생한다.
   - `Main.Input.cs`: 첫 클릭 수집(`newlyCollected == true`)이면 `TryPlaySightingObservationScript`를 먼저 시도(불가능 시 1줄 코멘트 폴백), 재클릭(`newlyCollected == false`)은 기존 1줄 `postcard.GirlComment` 유지.
   - `DialogueBubblePanel.cs`: `public const string SightingScriptSourcePrefix = "sighting:";` 추가, `isCasualChat && bubble.CasualSourceId?.StartsWith(SightingScriptSourcePrefix, StringComparison.Ordinal) == true`일 때 `kindTag = "[관찰]"`.
2. **도감 단서 및 관찰 기록 (`game/ui/CodexTab.cs`, 780줄 이하 유지)**:
   - 미수집 엽서 카드: `card.TooltipText = $"목격 단서: {pc.UnlockHint}";`, `subLbl`은 `AutowrapMode = TextServer.AutowrapMode.WordSmart`, `ClipText = false`, `CustomMinimumSize` 조정 또는 깔끔한 2줄 표시로 잘림을 완화한다.
   - 수집된 엽서 상세(`UpdatePostcardDetail`): `session.SightingScripts.FindByPostcardId(pc.Id)`가 있으면 `_noteLabel.Text` 뒤에 `\n\n[첫 목격 관찰 기록]\n`과 `FormatSpeaker(line): line.Text` 줄들을 덧붙여 표시한다(열거형/씬 구조 변경 없음).
   - 개발 캡처용 메서드 `SelectPostcardFilter()`, `OpenPostcardDetail(string postcardId)` 추가.
3. **개발 CLI & 캡처 모드 (`Main.DevCompanion.cs` 위주, `Main.DevShot.cs` 790줄 이하)**:
   - `Main.DevCompanion.cs`에 `TryParseDevWeatherKind(string)` · `ResolveDevSightingId(string)` 정적 헬퍼를 두어 `Main.DevShot.cs` 호출은 1줄로 대체.
   - `--dev-weather`: `rain`/`lightrain`, `fireflies`, `meteor`/`meteorshower`, `frost`/`frostsnow`, `mist`/`goldensteammist`, `sunshower`/`sunshowersparkle`.
   - `--dev-sighting`: 기존 4종 + `airship-gold`, `birds-frost`, `fireworks-ether`, `express-midnight`, `aurora`.
   - `--dev-ui`: 기존 모드 + `codex-postcards`(도감 → 풍경 엽서 필터: 일부 수집 + 미수집 단서 표시), `codex-postcard-detail`(엽서 상세 → 감상문 + 첫 목격 관찰 기록), `sighting-obs`(일반 바에서 `[관찰]` 다중 줄 말풍선), `weather-tuner`(6종 중 4종 해금 + 예열 상태 확인).

### D. 데이터 · 테스트 · 캡처 · 보고서
1. `game/data/sighting_scripts.json`: 9종 `[초안]` 작성 및 `tests/DesktopRail.Core.Tests/DesktopRail.Core.Tests.csproj`에 `CopyToOutputDirectory="PreserveNewest"` 등록.
2. **테스트**:
   - `RareFxAssetDataTests.cs`: `RareFxSheets.All` **28종** 무결성·`fx.mjs` 1:1 일치 + `sighting_scripts.json` (`Category=Data`) 9종 검증 테스트 추가.
   - `RareSightingTests.cs`: 9종 메타데이터 + `SightingUpdateContext` 적용.
   - `WeatherTunerAndStallTests.cs`: 6모듈(20/25/30/40/45/50톱니) 및 신규 3기상 예열·저장/복원 테스트 추가.
   - `AtmosphereWeatherTests.cs`: 신규 3기상 자연 분포 및 `SunshowerSparkle` `IsRainAudioActive == true` 확인.
   - `MilestoneTests.cs`: `ClosedFeatureGates_AreNeverGranted` 대신 **14/14 전체 개방**과 `postcards_4`/`postcards_all` 달성·9종 미만 미달성 테스트로 갱신.
   - 신규 `RareSightingVariantTests.cs`: 3조건 복합 매칭(오르골·기상·시간대), 미수집 조건부 변종 85% 우선, `OnPlayerWeatherTuned` 1회 호출 300~720초 분포 vs 매 프레임 재호출 비붕괴, `MarkTunedWeatherRestored` 에지 억제, `SightingFxLayout` 신규 5종 & `WeatherFxLayout` 신규 3종 배치/레이어/바운드 검증, `SightingScriptCatalog` 유효성·위반 거부 검증.
3. **캡처 및 시각·휘도 검수 (`docs/ai-log/assets/companion-v2-unit4/`)**:
   - `contact_frost_snow.png`, `contact_steam_mist.png`, `contact_sunshower.png`, `contact_ether_aurora.png` (4장)
   - 인게임 캡처 13장:
     - 날씨 3종(`1920x1080@1.0`, `--dev-start-view=expanded --dev-time=23:00`): `weather-frost_1080p_100.png`, `weather-mist_1080p_100.png`, `weather-sunshower_1080p_100.png` (참고: `--dev-time=19:00`도 무방, 하늘/레일 시인성 잘 보이는 시간 선택)
     - 오로라 확대 & 일반 뷰: `sighting-aurora_1080p_100.png`, `sighting-aurora-normal_1080p_100.png` (`--dev-sighting=aurora --dev-time=23:00`)
     - 변종 4종(`1920x1080@1.0`, 확대 뷰): `sighting-airship-gold_1080p_100.png` (`19:30`), `sighting-birds-frost_1080p_100.png` (`19:00` + `frost`), `sighting-fireworks-ether_1080p_100.png` (`23:00` + `meteor`), `sighting-express-midnight_1080p_100.png` (`23:00` + `mist`)
     - UI 4장: `weather-tuner-6_720p_125.png` (`--dev-ui=weather-tuner --dev-screen=1280x720@1.25`), `codex-postcards_1080p_100.png`, `codex-postcard-detail_1080p_100.png`, `sighting-obs_720p_125.png`
   - **전부 이미지 도구로 열어 육안 검수**하고, `weather-frost`, `weather-mist`, `weather-sunshower`, `sighting-aurora-normal`에 대해 **하단 바 영역 평균 휘도 및 밝은 화소(>180) 비율**을 Python/PIL 등으로 측정해 보고서에 기록한다(`AGENTS.md` 비주얼 검증 규칙).

---

## 이번 작업의 위험
- **`pixelfx` 타일·오로라 루프 이음매 & 눈부심**: X/Y 타일 래핑 오류나 오로라 사각 테두리 알파 절단, 하단 바 위 과도한 glow로 인한 눈부심.
- **시트 덮어쓰기 사고**: `node tools/pixelfx/fx.mjs sheets`를 필터 없이 돌리면 기존 17종 PNG/JSON이 불필요하게 재생성될 수 있음.
- **기존 테스트 단언 변경**: `RareFxAssetDataTests`(17→28), `RareSightingTests`(4→9), `WeatherTunerAndStallTests`(3→6), `MilestoneTests`(12→14).
- **에지 쿨다운 재진입 버그**: `IsWeatherTunedByPlayer`가 켜져 있는 매 프레임마다 `OnPlayerWeatherTuned`를 부르면 300초로 수렴(11장 #24). 상승 에지 + `MarkTunedWeatherRestored()`로 막는다.
- **800줄 초과 & `.import` 캐시**: `CodexTab.cs`(715줄)와 `Main.DevShot.cs`(780줄)가 800줄을 넘지 않도록 주의하고, `--headless --import` 뒤 `.import` 줄끝 변경을 커밋에 넣지 않는다.

## 완료 기준(검증 명령과 기대 결과)
1. `node tools/pixelfx/fx.mjs check <name>` 4종(`frost-snow-tile`, `steam-mist-band`, `sunshower-tile`, `ether-aurora`) 모두 PASS.
2. `.\tools\run_checks.ps1`: 5줄 모두 PASS (① Data + ② Sim 전량 통과, 게임 빌드 경고 0·오류 0, KeyProbe `--selftest` PASS, 경제 시뮬레이터 = 기준 출력).
3. `.\tools\run_checks.ps1 -Tier godot`: 게임 빌드 경고 0, Godot 스모크 **6/6 PASS**.
4. 수정된 모든 `.cs` 파일 800줄 이하 확인.
5. `contact` 4장 + 인게임 캡처 13장 전부 `docs/ai-log/assets/companion-v2-unit4/`에 존재 및 육안 검수·휘도 수치 기록 완료.
6. 역할별 3~4커밋으로 현재 워커 브랜치에 깔끔히 커밋(**`main` 병합/push 금지**).

## 보고 형식
상세 보고서는 `docs/ai-log/assets/companion-v2-unit4/report.md`에 쓰고(스크린샷·contact.png도 같은 폴더), `worker_done` 응답으로는 아래만 짧게 돌려준다:
- 결과 한 줄과 커밋 SHA 목록(역할별)
- 지시서와 다르게 한 것과 이유 (없으면 "없음")
- 스스로 내린 결정과 이유
- 시도했다 버린 방법
- 남은 의문·막힌 것
- 확인 못 한 항목은 '불확실'
- 검증 결과 요약(Data/Sim/Godot 통과·실패 수, 로그 경로, 휘도 수치, 상세 보고서 경로)
