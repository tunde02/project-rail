# 작업: 동반자 v2 단위 ② 구현 (90분 하루 주기 · 기상 조율기 기본 3종 · 5채널 ASMR · 포모도로 5분 점진 보상 · economy_sim/GDD 갱신)

저장소·브랜치: `project-rail`, 현재 부여된 child worktree 브랜치(Orca가 만든 `new-child` 브랜치)에서 작업한다. **`main` 병합 및 `git push` 금지.** (메인 에이전트가 검증·교차 검토 뒤 병합한다.)

먼저 읽을 것:
- `AGENTS.md` 전체(특히 "프로토타입 & 빌드", "테스트 단계", 800줄 분할 규칙, 가상 키 `F13`만 사용 및 사용자 마우스 조작 금지)
- `docs/COMPANION_V2_TECH.md` — 1·2·4·7.2·8·9·10·12·13절
- 코드:
  - `src/DesktopRail.Core/EconomyRules.cs`
  - `src/DesktopRail.Core/TrainSimulation.cs`, `TrainSimulation.Offline.cs`, `TrainSimulation.Snapshot.cs`
  - `src/DesktopRail.Core/SessionFrameGuard.cs`
  - `src/DesktopRail.Core/GameSession.cs`, `GameSession.Companion.cs`
  - `src/DesktopRail.Core/Audio/AudioLogic.cs`
  - `src/DesktopRail.Core/Companion/AtmosphereDirector.cs`, `WeatherDirector.cs`, `FocusTimer.cs`, `MilestoneCatalog.cs`, `CompanionModels.cs`
  - `src/DesktopRail.Core/SnapshotJson.Companion.cs`
  - `game/AudioController.cs`
  - `game/ui/SoundPanel.cs`, `game/ui/EmotionTunerCard.cs`, `game/ui/EmotionTunerCard.tscn`
  - `game/Main.cs`, `Main.Menus.cs`, `Main.Narrative.cs`, `Main.ControlUi.cs`, `Main.ControlUiLayout.cs`, `Main.Persistence.cs`, `Main.DevCompanion.cs`
- 도구·문서: `tools/gen_placeholder_audio.py`, `tools/economy_sim.py`, `docs/AUDIO_SFX_CHECKLIST.md`, `docs/GDD.md`(4.4.5·4.4.10·4.4.11절)

## 오너 요구(원문)
- `D-V2-2` (`docs/COMPANION_V2_TECH.md` 12절): `"처음부터 즉시 자원 보상을 지급하되, 악용을 막기 위해 5분 단위로 점진적으로 보상이 올라가도록 설계"`
- `D-V2-3` (`docs/COMPANION_V2_TECH.md` 12절): `"게임 속 시간을 실시간과 연동하지 말고, 게임 속 시간은 게임속대로 흐르게 변경. 게임 속 하루는 대충 1시간~2시간 정도로 설정하면 될 듯."`
- 기상 조율기 합의 (`docs/COMPANION_V2_TECH.md` 2.3절): `"초반에는 톱니가 신경 쓰이지만 중후반엔 연료가 주 소모원이 되는"` 구조(1회 해금·소량 정비 톱니 + 탱크 대량 연료 소모).
- 모델 보완(2026-12-09): `"현재 claude 토큰량이 많으니, 기본 모델을 opus medium에서 opus high로 변경. 나머지는 그대로 진행하면 돼."`

## rail이 덧붙인 조건(이유)
1. **비배속 델타 분리 (`SessionFrameGuard`)**:
   - 현재 `FrameStepOutcome.AppliedRealtimeDelta`는 `safeDelta * safeScale`이라 20~40배속(`run.cmd fast`/`story`)에서 배속이 곱해진다. `FrameStepOutcome`에 기본값 `0.0`인 `double AppliedWallDeltaSeconds = 0.0`을 추가해(`!settledOffline && !_sessionEndingPending && !session.IsInGarage && lockCatchUpDelta <= 0.0`일 때 `safeDelta` 0..5초, 그 외 `0.0`), `FocusTimer.ActiveFocusedSeconds`와 `GameTimeHours` 진행에 반드시 이 비배속 델타를 쓴다.
   - `Main._Process`에서 `_frameGuard.ProcessFrame`을 `UpdateFocusTimer`·`AdvanceGameTime`·`AtmosphereDirector`보다 먼저 호출해 `IsAway`/`IsInGarage`와 비배속 델타가 정확히 반영되게 한다.
   - 이유: `AppliedRealtimeDelta`를 그대로 쓰면 개발 배속 실행 시 포모도로 95% 실경과 검증과 90분 하루 주기가 배속만큼 왜곡되기 때문이다.

2. **포모도로 5분 점진 보상 수식 정정(표 기준)**:
   - 설계서 4절 본문의 `b * (b + 1) / 30.0` 표기는 오기이고, 같은 절 표(`1.5, 3.75, 6.75, 10.5, 15.0분치` / `2.5%, 6.25%, 11.25%, 17.5%, 25.0%`) 및 "25분 1회가 5분×5회(7.5분치)보다 정확히 2배 유리" 설명이 정확한 기준이다.
   - `sessionWorkMinutes < 5` → `b = 0`, 보상 0(`Eligible = false`).
   - `b = Math.Min(10, sessionWorkMinutes / 5)` (50분 상한):
     - `1 <= b <= 5`: `coinMinutes = 0.375 * b * (b + 3)` (`1.5, 3.75, 6.75, 10.5, 15.0`), `fuelRatio = 0.00625 * b * (b + 3)` (`2.5%, 6.25%, 11.25%, 17.5%, 25.0%`).
     - `6 <= b <= 10`: `coinMinutes = 15.0 + (b - 5) * 3.0` (`18..30`), `fuelRatio = 0.25 + (b - 5) * 0.05` (`30%..50%`).
   - `FocusTimer.Update(utcNow, isAwayOrGarage, double activeDeltaSeconds = 0.0)`는 기존 2-인자 호출 및 기존 테스트(`CompanionUnit1Tests`, `TodoMemoTests`)를 깨뜨리지 않도록 벽시계 완료 이벤트(`FocusCompleted` → 휴식 진입)는 유지하고, 자원 보상 지급 자격(`LastCompletionRewardEligible`)만 `ActiveFocusedSeconds + 1e-9 >= SessionWorkMinutes * 60.0 * 0.95`로 차단한다.
   - 금화 지급은 `StateMutated`를 발행하는 전용 메서드(예: `TrainSimulation.AddCoins`)로, 연료 보충은 `SurplusFuel` 판매를 막는 `TrainSimulation.RefillFuelClamped(double amount)`로 수행한다.
   - 이유: 오기된 수식을 그대로 구현하면 표 수치·2배 효율 계약과 어긋나고, 기존 테스트와 호환성을 지키면서 95% 실경과 방어를 적용해야 하기 때문이다.

3. **게임 내 90분 하루 주기 기본값 및 상태 보호**:
   - `CompanionStateSnapshot.SkyTimeMode` 기본값을 `SkyModeGameCycle`로 변경해 「기쁨」 해금 즉시 90분 주기가 자동 개방되게 한다(해금 전에는 `AtmosphereDirector.Evaluate`가 항상 `NeutralTwilight` 반환). `SnapshotJson.SanitizeCompanion`은 null/공백 → `SkyModeGameCycle`, `"real_time"`/`"game_cycle"` → `SkyModeGameCycle`, `"fixed_twilight"` → `SkyModeFixedTwilight`, 기타 손상 문자열(`"invalid_mode"`) → `SkyModeFixedTwilight`로 정규화한다.
   - `SaveSchemaV3Tests.FullCompanion()`의 `SkyTimeMode`를 기본값과 다른 `SkyModeFixedTwilight`로, `CompanionUnit1Tests:102`·`SaveSchemaV3Tests:255`(v1 기본값 검증)를 `SkyModeGameCycle`로 함께 맞춘다.
   - `GameSession.GameTimeHours`를 연속 진행할 때 매 프레임 `MarkDirty()`를 세우지 않는다(60초 주기 저장 계약 유지). `UpdateCompanionSettings`가 진행 중인 `GameTimeHours`나 조율 기상 남은 시간을 오래된 스냅샷 값으로 덮어쓰지 않게 보호한다.
   - 이유: 단위 ①에서는 기존 동작 유지를 위해 기본값이 `fixed_twilight`였고, `MarkDirty()`를 매 프레임 세우면 5초 디바운스 I/O가 폭주하며, 오래된 스냅샷 덮어쓰기는 시간·조율 기상 유실 버그가 되기 때문이다.

4. **기상 조율기 예열 중 차고/종료 확정 시점 분리**:
   - 평상시 자동 저장(`CaptureSnapshot`)에서는 60초 예열(`OverloadRemainingSeconds`, `PendingTunedWeather`)을 강제 확정하지 않고 그대로 직렬화한다(`SaveSchemaV3Tests` 왕복 보존 및 5초 dirty 저장 중 예열 조기 종료 방지).
   - `GameSession.EnterOffline`(앱 재시작 `LoadAndSettle` 포함) 및 `Main.Quit` 저장 직전 전용 호출(`FinalizePendingWeatherTunerForOffline`)에서만 예열 중 `PendingTunedWeather`를 `TunedWeatherKind`/`TunedWeatherRemainingSec = 1800.0`으로 즉시 확정하고 `OverloadRemainingSeconds = 0`, `PendingTunedWeather = null`로 정리한다.
   - 60초 예열 도중 역에 도착하면 `ArriveAtStation()`이 우선하여 예열을 종료(`OverloadRemainingSeconds = 0`, `PendingTunedWeather = null`, 남은 탱크 유지)하고 `WeatherTunerTriggered`를 발동한다(2차 정지 없음). 일반 주행 중 60초가 끝나면 `TransitionToStalled(StallReason.WeatherTuner)` + `WeatherTunerTriggered` + `WeatherTunerStalled`를 발행하며 **`StallCount`를 올리지 않고 `FuelStalled`를 발행하지 않는다.**
   - 이유: `CaptureSnapshot` 시점에 확정해 버리면 5초 자동 저장이나 테스트 왕복에서 예열 자체가 사라지기 때문이다.

5. **`SoundPanel` 720p·125% 높이 클램프 및 800줄 파일 분할**:
   - `SoundPanel`은 일반 바(`compact=true`)에서 `maxH = winSize.Y - 12dp`(720p·125% `124dp` 보호), 확대 외부 뷰에서 `maxH = winSize.Y - 54dp`, 확대 5탭 뷰에서 `_expandedContentRect` 안쪽(`y = _expandedContentRect.Position.Y + 8dp`, `maxH = _expandedContentRect.Size.Y - 16dp`)으로 클램프하고 내부 `ScrollContainer` 높이를 콘텐츠에 맞춰 동적 조정한다.
   - `AGENTS.md` C# 파일 800줄 상한 준수: `Main.Menus.cs`(786줄)에는 라벨/토스트 문구 교체만 하고 기능 추가를 금지한다. 신규 코드는 `game/Main.WeatherTuner.cs`, `game/ui/SoundPanel.AsmrMixer.cs`, 필요 시 `game/ui/EmotionTunerCard.Weather.cs`로 분리한다.
   - `AudioController._ExitTree()`에서 5개 ASMR 플레이어·스트림과 신규 SFX 스트림을 빠짐없이 `Stop()`/`Stream = null`/`Dispose()`해 Godot 스모크 종료 경고를 0으로 유지한다.
   - 이유: 720p·125% 창 높이 초과를 막고, 800줄 규칙 위반 및 ObjectDB 리소스 누수(Godot 스모크 실패)를 방지하기 위해서다.

6. **기존 WAV 보존 및 신규 WAV 4종 생성**:
   - `tools/gen_placeholder_audio.py`에 `asmr_firebox_loop.wav`, `asmr_clocktower_loop.wav`, `asmr_night_wind_loop.wav`, `sfx_weather_tuner_cool.wav` 4종을 추가하고 실행한다(기존 `asmr_rain_loop.wav`와 `bgm_musicbox_*.wav`는 건드리지 않음). `docs/AUDIO_SFX_CHECKLIST.md`에 `AUD-21~24` 등록.
   - 이유: 이미 작성된 빗소리·오르골 루프 음원을 덮어쓰지 않으면서 신규 3채널 ASMR과 조율기 냉각음만 추가하기 위해서다.

7. **대사 작성 범위**:
   - 단위 ②는 신규 대본 JSON을 만들지 않는다(`weather_1` 스탬프 에피소드는 단위 ①에서 `milestones.json`에 완료됨). `Main.Narrative.cs`의 포모도로 완료 토스트·1줄 대사만 보상 금액/연료 안내를 자연스럽게 보강한다(0구간 `neutral`, 해금 후 `smile`).
   - 이유: 대본 JSON은 Gemini 작성 + Claude 교차 검토 규칙 대상이고, 단위 ②는 설계상 신규 대본 파일이 없기 때문이다.

## 할 일
### A. 경제 · 정차 · 기상 조율기 Core
- `src/DesktopRail.Core/EconomyRules.cs`: `TankHours = 2.0`, `MinStallSeconds = 180.0`.
- `src/DesktopRail.Core/Companion/WeatherTunerCatalog.cs`: 기본 3종(`LightRain` 20톱니·"가랑비 응축 코일", `Fireflies` 25톱니·"반딧불이 유인 등불", `MeteorShower` 30톱니·"별똥별 관측 프리즘"; 정비 10톱니; 연료 80%; 예열 60초; 지속 1800초).
- `src/DesktopRail.Core/TrainSimulation.cs`, `TrainSimulation.Offline.cs`, `TrainSimulation.Snapshot.cs`:
  - `RestartFromStall(bool emitDeparted = false)` 통합, `MinStallSeconds` 판정(`StepSingle`·`ClaimOfflineRewards`), `ApplyOffline` 단일 `StallElapsedSeconds += applied`, `EnsureRunningForDev`도 `RestartFromStall(emitDeparted: false)` 경유.
  - `TransitionToStalled(StallReason)`, `TryStartWeatherTunerOverload(WeatherKind kind, out string? failReason)`(선행 조건: `!IsInGarage && MotionState == Running && OverloadRemainingSeconds <= 0 && FuelTank + 1e-9 >= TankCapacity * 0.80 && Gears + 1e-9 >= 10.0`), 60초 선형 소진(`(현재 FuelTank + producedFuel - 기본 주행 소비) / 남은 OverloadRemainingSeconds`), 역 도착(`ArriveAtStation`) 시 예열 완료 발동(2차 정지 없음), `FinalizePendingWeatherTunerForOffline()`, `RefillFuelClamped`, `AddCoins`, `WeatherTunerTriggered` / `WeatherTunerStalled` 이벤트.
- `src/DesktopRail.Core/Companion/WeatherDirector.cs`: `ForceWeather(WeatherKind kind, double durationSeconds = 1800.0, bool isTunedByPlayer = false)` 교차 보간(이미 다른 기상이 활성 상태였다면 부드럽게 페이드아웃 후 새 기상 `Intensity 0→1` 4초 보간), `IsTunedByPlayer`, `ActiveRemainingSeconds`, 복원 헬퍼.
- `src/DesktopRail.Core/Companion/MilestoneCatalog.cs`: `OpenFeatureGates`에 `GateWeather` 추가(`weather_1` 개방 → 10종).
- `src/DesktopRail.Core/GameSession.cs`, `GameSession.Companion.cs` (또는 `GameSession.WeatherTuner.cs`): 조율기 모듈 해금/가동 API(해금 20/25/30톱니 + 가동 조건 검증·`TotalWeatherTunings` 증가·`CheckMilestones`), `WeatherTunerTriggered`/`WeatherTunerStalled` 전달, `EnterOffline` 시 예열 확정, `GameTimeHours` 진행 및 `TunedWeather` 남은 시간 동기화(dirty 미발행).

### B. 90분 하루 주기 Core & Game
- `src/DesktopRail.Core/Companion/AtmosphereDirector.cs`: `GameDayRealSeconds = 5400.0`, `AdvanceGameHours(double currentHours, double wallDeltaSeconds)`.
- `src/DesktopRail.Core/Companion/CompanionModels.cs`, `SnapshotJson.Companion.cs`: `SkyTimeMode` 기본값 `SkyModeGameCycle` 및 정규화(위 조건 3).
- `src/DesktopRail.Core/SessionFrameGuard.cs`: `FrameStepOutcome.AppliedWallDeltaSeconds`.
- `game/Main.cs`, `game/Main.Menus.cs`, `game/Main.Narrative.cs`: `_Process` 순서 정비(`ProcessFrame` 선행), `AdvanceGameTime`, `GirlChatContext.LocalHour = (int)Math.Floor(_devTimeHours ?? _session.GameTimeHours)`, 메뉴 `"게임 내 시간 흐름 (하루 90분)"` 및 토스트 갱신, 앱 시작 시 저장된 `TunedWeatherKind`/`RemainingSec` 복원.

### C. 포모도로 5분 점진 보상 Core & Game
- `src/DesktopRail.Core/Companion/FocusRewardCalculator.cs`: 5분 블록 점진 계산기(위 조건 2 수식).
- `src/DesktopRail.Core/Companion/FocusTimer.cs`: `SessionWorkMinutes`/`SessionBreakMinutes` 스냅샷 고정, `ActiveFocusedSeconds` 누적, 95% 실경과 검증(`LastCompletionRewardEligible`).
- `src/DesktopRail.Core/GameSession.cs`: `UpdateFocusTimer(utcNow, activeWallDeltaSeconds)`에서 0구간 포함 즉시 보상 지급(`AddCoins` + `RefillFuelClamped`) 및 `LastFocusReward` 노출.
- `game/Main.Narrative.cs`: 완료 토스트 및 소녀 1줄 대사에 보상 반영.

### D. 5채널 설비 ASMR & UI
- `src/DesktopRail.Core/Audio/AudioLogic.cs`: `AsmrLayerChannel` Enum(`Rail`, `Rain`, `Firebox`, `Clocktower`, `NightWind`), `AudioMath` 5채널 볼륨 조회/변경/`ComputeEffectiveAsmrLayerVolume`.
- `tools/gen_placeholder_audio.py`, `game/audio/*.wav` 4종, `docs/AUDIO_SFX_CHECKLIST.md`(`AUD-21~24`).
- `game/AudioController.cs`: 5채널 ASMR 플레이어(`Rail`은 바이옴 `theme.AsmrWavPath` 폴백 `res://audio/asmr_rail_loop.wav` + 구간 전환 시 갱신, 유효 볼륨 0이면 `Stop()`), `WeatherTunerStalled` 구독 → `weather_tuner_cool`, `_ExitTree`에서 모든 플레이어·스트림 정리.
- `game/ui/SoundPanel.cs`, `game/ui/SoundPanel.AsmrMixer.cs`: `ScrollContainer` + 뷰별 높이 클램프(위 조건 5) + `[설비 환경음 믹서 ▾]` 접이식 5슬라이더 + `[기상 빗소리 연동]` 체크박스.
- `game/ui/EmotionTunerCard.tscn/.cs`(+ `EmotionTunerCard.Weather.cs`), `game/Main.WeatherTuner.cs`, `game/Main.ControlUi.cs`, `game/Main.ControlUiLayout.cs`, `game/Main.Persistence.cs`: 공방 카드 `[감정 조율 | 기상 조율]` 탭 통합(`CompanionGate.IsUnlocked` 전에는 탭 숨김), 모듈 해금/가동·예열 카운트다운·활성 기상 표시, `Main.Quit` 직전 예열 확정.

### E. 시뮬레이터 · GDD · 기준선
- `tools/economy_sim.py`: `TANK_HOURS = 2`, `MIN_STALL_MIN = 3`, 선택 플래그 `--companion`(조율기 하루 N회·포모도로 시간당 1회·0구간 효율 빌드 8h 재가동 주기 실측).
- `docs/GDD.md`: 4.4.5절(탱크 2시간분·최소 3분 정차·조율기 정차 분리), 4.4.10절(8h→2h 문구 동기화), 4.4.11절(`python -X utf8 tools/economy_sim.py` 실측 표로 갱신).
- `.\tools\run_checks.ps1 -UpdateEconomyBaseline`으로 `tools/economy_sim.expected.txt` 갱신.

### F. 테스트 & 시각 캡처
- 기존 영향 테스트 갱신: `AudioTests.cs:150-158`, `MilestoneTests.cs:58,157`, `CompanionUnit1Tests.cs:102`, `SaveSchemaV3Tests.cs:19,255` (및 `TrainSimulationPhase3Tests.cs`/`DebugShortcutTests.cs` 중 `MinStallSeconds` 계약 영향 항목 확인).
- 신규 단위 테스트 작성:
  - `FocusRewardTests.cs`: 0~4분 0원, 5~25분 표 전 구간(`1.5, 3.75, 6.75, 10.5, 15.0` / `2.5%..25%`), 30~50분 선형 및 50분 상한(60분 입력도 50분 캡), 세션 중 프리셋 변경 무시, 95% 미만 시계 앞당김 차단, `RefillFuelClamped` 초과 매각 차단, 0구간(해금 전) 즉시 지급.
  - `WeatherTunerAndStallTests.cs`: `TankHours=2` 전 구간 `SpeedMultiplier < 12` 불변식, 최소 180초 정지(`StepSingle`·`ClaimOfflineRewards` 우회 차단·`EnsureRunningForDev` 즉시 복구), 80% 즉시 차감(16% 잔여) + 60초 선형 소진 정지, 예열 중 역 도착 즉시 발동·2차 정지 없음, `WeatherTunerStalled` 분리(`StallCount`/`FuelStalled`/`onFuelStall` 비트리거), 예열 중 `EnterOffline` 확정 vs 일반 `CaptureSnapshot` 예열 보존, `WeatherDirector.ForceWeather` 교차 보간 및 같은 기상 연장, `weather_1` 스탬프 해금.
  - `AtmosphereWeatherTests.cs` 확장: 90분 하루 주기(`AdvanceGameHours`), 경계 보간, 차고/부재/해금전 정지.
  - `AudioTests.cs` 확장: `AsmrLayerChannel`, `ComputeEffectiveAsmrLayerVolume`(연동 on/off, 차고/부재 0, 볼륨 0 Stop 판정).
- `game/Main.DevCompanion.cs`: `--dev-ui=sound-mixer`, `--dev-ui=weather-tuner` 추가 후 1080p·100% 및 `--dev-screen=1280x720@1.25` 캡처를 `docs/ai-log/assets/companion-v2-unit2/`에 저장.

## 이번 작업의 위험(작업마다 새로 쓴다)
- `FrameStepOutcome.AppliedRealtimeDelta`(배속 포함)를 실수로 포모도로/90분 주기에 쓰면 20배속 시 95% 방어와 90분 주기가 무너진다.
- `CaptureSnapshot`에서 예열을 무조건 확정하면 5초 자동 저장 중 예열이 조기 종료되고 `SaveSchemaV3Tests`가 깨진다.
- `SoundPanel`을 `ScrollContainer`로 감쌀 때 `CustomMinimumSize`를 동적 계산하지 않으면 720p·125% 일반 바에서 찌그러지거나 창 밖으로 넘친다.
- `AudioController`에 플레이어 3개 추가 후 `_ExitTree`에서 누락하면 Godot 스모크에서 ObjectDB 리소스 누수 경고가 발생해 `-Tier godot`이 실패한다.
- `UpdateCompanionSettings`가 진행 중인 `GameTimeHours`를 오래된 스냅샷 값으로 되돌릴 위험이 있다.
- 자동 검증·캡처 중 사용자 마우스를 움직이거나 `F13` 외 가상 키를 보내지 않는다(`AGENTS.md`).

## 완료 기준(검증 명령과 기대 결과)
- `.\tools\run_checks.ps1` → 5줄 모두 `PASS` (데이터 17/17+, 시뮬레이션 444→신규 테스트 포함 전량 PASS, 게임 빌드 경고 0, KeyProbe `PASS`, 경제 시뮬레이터 = 기준 출력).
- `.\tools\run_checks.ps1 -Tier godot` → Godot 스모크 `6/6 PASS`, 경고 0.
- `python -X utf8 tools/economy_sim.py --companion` → 정상 실행 및 재가동 주기/0구간 8h 수치 출력(보고서에 요약 포함).
- 720p·125% 및 1080p·100% 캡처 PNG 확인(`sound-mixer` 일반 바/확장, `weather-tuner` 공방 카드).
- 작업 브랜치에 역할별(예: 코어 / 오디오·UI / 시뮬레이터·GDD)로 깔끔히 커밋한다(`main` 병합·push 금지).

## 보고 형식
상세 보고서는 `docs/ai-log/assets/companion-v2-unit2/report.md`에 쓰고(스크린샷과 `--companion` 요약도 같은 문서/폴더), 답으로는 아래만 짧게 돌려준다.
- 결과 한 줄과 커밋 SHA
- 지시서와 다르게 한 것과 이유 (없으면 "없음")
- 스스로 내린 결정과 이유
- 시도했다 버린 방법
- 남은 의문·막힌 것
- 확인 못 한 항목은 '불확실'
- 검증 결과 요약(통과·실패 수)과 로그 경로, 상세 보고서 경로

Placement: this machine (local), the user named it.
