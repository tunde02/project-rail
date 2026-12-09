# 인수인계 (2026-12-09 갱신, 처음 작성 2026-11-24)

> 실행 환경을 옮기기 전에 남긴 기록이다. 새 환경의 세션은 `AGENTS.md` → 이 문서 → 해당 기준 문서 순서로 읽는다.
> 이 문서는 "지금 어디까지 왔고 다음에 무엇을 하는가"만 다룬다. 설계 결정과 근거는 각 기준 문서에 있다.

## 0. 주 에이전트 운용 (2026-11-27, 11-29, 12-09 고침)
- **현재 운용 방식 (2026-12-09 오너 확정 — B안 + 보완)**: `project-rail` `main` 브랜치 세션에서 **Gemini Neon Orchestrator**가 메인(설계·지시서·소규모 실기 수정·문서/AI 로그·검증 판단)을 맡고, 중형 이상 구현·다중 파일 변경·구조 개편·독립 코드 검토는 Orca 워커(`--agent claude`, `--worktree new-child`)로 **Claude 위주**로 배정한다. Claude 토큰 여유에 따라 현재 기본 워커 모델은 **`--model claude-opus-5-5 --effort high` (`Opus 5.5 high`)**를 적용한다.
  - **예외(기존 유지 + 교차 검토 강화)**: 대사·스토리 스크립트(`game/data/story_*.json`, `girl_chat.json`, `ambient_chatter.json`, 퀘스트·마일스톤·관찰 스크립트 등)와 이미지 생성은 Gemini(Antigravity) 담당. 작성한 대사·스크립트는 확정 전 **Claude 교차 검토**(말의 앞뒤 흐름·모순·화자 말투·트리거 정합성)를 거친다.
  - **세션 시작**: 새 `main` 세션은 `AGENTS.md` → `docs/HANDOFF.md` → `.checks/wip-handoff.md`(있을 때) 순으로 읽고, 5절 "다음에 할 일"의 미완료 항목부터 진행한다.
- **주 에이전트는 오너의 남은 토큰량에 따라 Claude(데스크탑 앱)와 Gemini(Antigravity) 중에서 그때그때 고른다**(2026-11-29 오너). 어느 쪽이든 세션을 시작하면 이 문서부터 읽고, 끝낼 때 이 문서를 갱신한다. 세션 사이 연속성은 이 문서가 맡는다. `AGENTS.md`의 "메인 에이전트" 규칙은 모델과 무관하게 그대로 적용된다.
- 반복 절차는 모델 중립 문서 `docs/procedures/*.md`(decision-card, owner-check, ai-handoff, finish-unit, ai-log, wip-handoff)를 직접 읽고 따른다. `.claude/skills/`는 Claude용 껍데기라 Gemini는 무시해도 된다.
- 토큰 절감 장치: Claude Code에는 긴 도구 출력 축약 훅이 있고, Gemini에는 없다. 구조와 측정은 `docs/TOKEN_EFFICIENCY_PLAN.md`.
- 교차 검토 상대는 작업자와 다른 계열이다(`AGENTS.md` 표·60% 규칙): Claude 워커가 구현한 큰 작업은 Gemini가, Gemini가 작성한 큰 설계/구현은 Claude 워커가 독립 검토한다. 작은 변경은 60% 규칙대로 검토를 생략할 수 있다.
- 마지막 Claude 세션의 작업: Phase 3E ⓪ `TrainSimulation` 분리, ① 사연 분리(실기 피드백 3건·오너 결정 D7·Gemini 구현 검토 7건 반영). 기록은 `docs/ai-log/2026-11-27_phase-3e-0-…`, `…phase-3e-1-…`.
- **바로 할 일(순서대로)**:
  1. ~~① 구현 검토에서 넘긴 두 건(`docs/PHASE3E_TECH.md` 11절 #5·#7): 복원 방어 보강 3건, 경계 테스트 4개(`StoryConfirmProgressTests`).~~ **완료**(11-27, Gemini 주 에이전트, 테스트 238 → 243)
  2. ~~루카 합류 대사 다시 쓰기: `game/data/story_ch0.json`의 `ch0_first_crew`~~ **완료**(11-27, Gemini 주 에이전트, 3줄 대사로 교체)
  3. ~~Phase 3E ② 무작위 버프(`docs/PHASE3E_TECH.md` 4절)~~ **완료**(11-27, Gemini 주 에이전트, 무작위 1/4·40타·공용 유지, 테스트 243 → 246)
  4. ~~Phase 3E ③ 선실 개수(`docs/PHASE3E_TECH.md` 5절)~~ **완료**(11-27, Gemini 주 에이전트, `ZoneState`·정차 중 선실 증설·연속 하중·그림 칸 V·UI·시뮬레이터, 테스트 246 → 247. Claude 구현 교차 검토 대상)
  5. ~~Phase 3E ④ 금화·톱니 재보정 + 첫 감정 「기쁨」 빠른 기준 ~2시간 목표 반영(D8 C-1)~~ **완료**(11-27, Gemini 주 에이전트, 0구간 사연 2개·`BaseStopMinutes=12`·금화/톱니/선실 수치 확정, 적극 「기쁨」 2.0~2.2h·평균 2.8~2.9h·0구간 구매 간격 7.8분·톱니 대기 25~26%·창고 3h·연료 정지 0회, 테스트 247. Claude 구현 교차 검토 대상)
  6. ~~Phase 3D 단위 ② `ZonePresentation`(C3, 동작 변경 없음)~~ **완료**(11-27, Gemini 주 에이전트, `game/ZonePresentation.cs` 신설·7개 뷰/스타일 파일 통합, 여관 표기 통일 A안 반영, `--dev-shot=tuner|party` 확인)
  7. ~~Phase 3D 단위 ③ (3D-1a 저장·복구·OS 종료 핸드셰이크·오프라인 정산 배지)~~ **완료**(11-27, Gemini 주 에이전트, `ISaveStore`·`SaveRepository`·`AutosavePolicy`·`SessionEndCoordinator`·`UserDirSaveStore`·첫 Control 장면 `OfflineReportBadge`, 실기 #1·#2 OK, 오프라인 금화 50%(D5 B안) 및 자원관리 마찰 완화 5건(D10) 반영, Claude 교차 검토 13건 전량 반영(`ef58b60`), 테스트 272·빌드 경고 0)
  8. ~~Phase 3D 단위 ④ (3D-1b Godot 스모크 러너)~~ **완료**(11-28, Gemini 주 에이전트, `ISmokeScenario` 러너·`boot`/`window`/`party`/`save-roundtrip` 4종·xUnit `[Trait("Category", "Godot")]` 래퍼·`-Tier godot` 4/4 PASS(12s))
  9. ~~Phase 3D 단위 ⑤ (3D-2 3채널 오디오 + 최소화 뷰 우클릭 메뉴 + 슬라이더 패널)~~ **완료**(11-28, Gemini 주 에이전트, `AudioLogic`·6종 오디오 이벤트·`gen_placeholder_audio.py` 임시 WAV 7종·`default_bus_layout.tres`·`AudioController`·최소화 뷰 우클릭 메뉴·`SoundPanel.tscn`, 오너 실기 1·2차 피드백 5건 반영 — 2줄 배치·현재 음량 표시·밖 클릭/창 전환 닫기·하위 메뉴 지연 해소·뷰 메뉴 종료 추가, 테스트 272 → 280·Godot 스모크 4/4 PASS·경고 0). **Phase 3D 5단위 전부 완료!**
- **다음 작업 순서(2026-11-28 오너 확정 — 새 세션에서 "다음 작업 시작" 지시 시 미완료 첫 항목부터 즉시 착수)**:
  1. ~~**Core 정리 (동작 변경 없음)**: `StoryEngine`의 `IStoryHost` 도입(C6 1단계) + `EconomyRules`의 `SectionDefinition` 단일 표 통합(C4).~~ **완료**(11-28, Gemini 주 에이전트 구현 + Claude 교차 검토 9건 중 8건 반영·1건 후속 보류: `IStoryHost` 12멤버·`EmotionTunerPanel` 적용·`SectionDefinition` 단일 표·불변 파생 `ImmutableArray<T>`·`CoreCleanupTests` 5개 추가, 기존 280개 무수정 통과 → 총 285개·빌드 경고 0·경제 기준 출력 불변. 참고: `BiomeId`·역 이름 JSON 이동은 보류하고 `EmotionId`를 표에 포함)
  2. ~~**V1·V2 진행 (중간 뷰 + 최소화 뷰 정보 확장)**: `docs/V1_V2_TECH.md`.~~ **완료**(11-28, Gemini 주 에이전트 설계·구현 + Claude 설계 교차 검토 22건 반영 + 오너 결정 D-V1-1 B(배경 좌클릭 무시): 휠클릭 4단계 순환 `ViewCycle`·중간 뷰 `320×136dp` 기관차 앞부분 프레이밍·기차 앞쪽 여백 말풍선 알림·드래그/위치 저장 `MediumViewX/Y`·최소화 뷰 `208×64dp` 2분할 진행 막대/자원 현황·`MiniTabPlacement` 직사각형/모니터 튐 방지·`WindowSmokeScenario` 갱신, 단위 테스트 285 → 302·Godot 스모크 4/4 PASS·빌드 경고 0)
  3. ~~**필요한 아트에 대한 정보 및 예상 비용 정리**: 수직 슬라이스(0구간) 및 전체 게임에 필요한 도트 에셋 목록·규격·시트 수량·예상 제작/외주 비용 문서화 + 아트 적용 시 기존 즉시 그리기 UI의 Control 장면(`.tscn`) 점진 전환 계획 연계.~~ **완료**(11-28, `docs/ART_AND_CONTROL_UI_PLAN.md`: 0구간·본편 도트 에셋 명세·규격·3방식 비용표 + 즉시 그리기 UI 13항목 `UI-01~UI-13` Control 장면 전환 전수 체크리스트 및 `AGENTS.md` 신규 UI Control 필수 규칙 등록)
  4. ~~**owner-check 항목 제시**~~ **완료(11-28, 오너 실기 11항목 A-1~A-7·B-1~B-4 확인 완료)**: A-1·3·4·5·7·B-1~4 전부 OK! 피드백 2건 즉시 반영 — A-2 중간 뷰 `480×160dp`(가로 1.5배 + 역명판 전체 표시), A-6 선실 증설 톱니 기본값 30% 인하(`34 → 24`, GDD 4.4.11·경제 기준 출력 갱신). 남은 선택 확인: B-5 로그오프 1회 저장, C-1 720p·125%, C-2 다중 모니터.
- **다음 작업 (2026-11-28 오너 확정 — 새 세션 즉시 착수 진입점)**:
  - ~~**수직 슬라이스 아트 파일럿 1세트**~~ **완료**(11-28, `image-generator` 0구간 아이콘 9종 3×3 시트 → `tools/process_pixel_sheet.py --size 0` 원본 해상도 투명화 PNG `game/assets/art/icons/*.png` + `ArtAssets.cs` 런타임 로더 + `UI-01` V2 `MiniTabPanel.tscn` Control 전환 + `UI-02` V1 `MediumOverlay.tscn` 아이콘 적용, 기존 `DrawCollapsedMiniTab` 158줄 삭제, 게임 빌드 경고 0·Godot 스모크 4/4 PASS).
  - ~~**Godot MCP 도입**~~ **완료**(11-28, 3종 비교 → 최종 **GoPeak** `HaD0Yun/Doyunha-Gopeak` v2.4.1 `compact` 프로파일 + Bun 1.4.5 설치, 애드온 `game/addons/godot_mcp_editor`·`godot_mcp_runtime`·`auto_reload` 배치, 루트 `README.md` 신설, `AudioController._ExitTree()`·`ArtAssets.ClearCache()` 리소스 정리, Godot 스모크 4/4 PASS).
  - ~~**수직 슬라이스 아트 2세트 + Control UI 2차 전환 (`UI-03~UI-06`)**~~ **완료**(11-28, 0구간 초상화 6종(`girl_neutral/smile` v3g 추출 + `scientist/luka/clara/marta` 2×2 시트) + 열차 외부 4칸 본체 투명 PNG(`car_engine/fuel/inn/workshop`) 제작·`ExteriorView`/`ArtAssets` 적용, `UI-03`(`CompactHud.tscn`)·`UI-04`(`HudOverlays.tscn`)·`UI-05`(`DialogueBubble.tscn`)·`UI-06`(`CutsceneOverlay.tscn`) Control 전환 및 원본 `_Draw`/수동 히트박스 삭제, `--dev-shot=party` 시각 자가 검수, 게임 빌드 경고 0·Godot 스모크 4/4 PASS).
  - ~~**Control UI 3~4차 전수 전환 (`UI-07~UI-13`)**~~ **완료**(11-28, `HoverTooltip`·`ExpandedShell`·`JournalTab`·`CrewTab`·`ResourceTab`·`CodexTab`·`InteriorPanel`·`EmotionTunerCard` 8개 Control 장면 추가 및 구식 즉시 그리기 5개 파일 삭제 → **Control UI 체크리스트 13/13 전수 전환 완결!**, 게임 빌드 경고 0·Godot 스모크 4/4 PASS·`shot_tuner_v1.png` 확인).
  - ~~**수직 슬라이스 아트 3세트 (열차 내부 4구역 단면 + 황혼 정류장 승강장 + 도감 물건 아이콘 4종)**~~ **완료**(11-28, 오너 이미지 승인, `a2daa6d`).
  - ~~**Claude 교차 검토 10회차 반영 (Control UI 13/13 전수 전환 `3d3cd3d..229a645`)**~~ **완료**(11-28, Claude Opus 5.5 + 하위 에이전트 3개 지적 32건 중 높음 3·중간 12 전량 포함 22건 반영·6건 실기 보류·3건 경미 미반영·1건 문서화 수용, 반영표 `docs/ART_AND_CONTROL_UI_PLAN.md` 5절, `948f9bc`).
  - ~~**수직 슬라이스 통합 실기 점검(`owner-check`) 및 피드백 전량 반영**~~ **완료**(11-28, A-1~A-4·B-1~B-7 확인 및 피드백 반영: 단면 내부 여백 6dp 복원, 정류장 144dp·380dp+앞쪽 정렬·넉넉한 황동 역명판, 중간 뷰 196dp·`...` 알림·최소화 5초 미만 통과 시 스냅 금지·단일 `cameraShiftX` 카메라 크롭 통일, 대화 힌트 우측 하단 고정, 여관 업그레이드/증설 주 지표 `FarePerStop` 정차당 운임 금화, 툴팁 단위/보너스 문구 명확화 — `b391e65`, `f3dab22`, `44cb7fb`).
  - **다음 즉시 착수 단계 (2026-11-28 오너 확정 순서 — 새 세션에서 미완료 첫 항목부터 즉시 착수)**:
    1. ~~**열차 바퀴 회전 애니메이션**: 기관차·연료실·여관·공방 외부 스프라이트 주행 시 바퀴/로드 회전 애니메이션 적용(`ExteriorView.cs`).~~ **완료**(11-28, `game/TrainWheelAnimator.cs` 신설·`ExteriorView.cs` 연동, 4량 PNG 바퀴 좌표 실측·`_scroll / radiusPx` 물리 동기화 회전 스포크·기관차 사이드로드/크로스헤드 피스톤 왕복·객차 대차 프레임 복원 레이어, `--dev-shot=party` 3배 확대 육안 검수, 데이터 9/9·시뮬레이션 293/293·게임 빌드 경고 0)
    2. ~~**생일 파티 무대(`CelebrationStage`) · 황혼 배경 · 선로 소품 도트 아트 교체 + PCG 모듈러 다중 에셋(A안) + 기관차 증기 4프레임**:~~ **전량 완료**(11-28~29)
       - 1차(11-28): `stage_tuner`/`stage_party`·`prop_signal/lamp/warehouse/fence`·`viaduct_twilight`·`city_twilight`·`sky_twilight`·`clouds_twilight`·`station_silhouette_twilight` 적용.
       - 2차 PCG 보강(11-29, 오너 결정 A안 완료): `cloud_pcg_0..5.png`(온전한 개별 도트 구름 6종, 절단면 0px) + `city_residential.png`(주택가·돌다리) + `city_industrial.png`(공장·급수탑·크레인) + `far_horizon_twilight.png`(3겹 황혼 산맥·수도교·비행선 2척) + `steam_puff_0..3.png`(기관차 증기 4프레임) 13종 PNG 추출 및 `SkyLayerRenderer`(PCG 풀 조합)·`ExteriorView`(증기 4f) 연동 완료. 3440px 전체 폭·증기 2배 확대 육안 검수·데이터 9/9·시뮬레이션 293/293·빌드 경고 0.
    3. ~~**도트 한글 폰트 적용**: 상업용 무료 도트 한글 폰트(둥근모꼴/갈무리 등) 검토·도입 및 전체 Control UI 테마(`ThemeDB`/공용 폰트) 적용.~~ **완료**(11-28, **Galmuri11 v2.40.4 (OFL-1.1)** `game/assets/fonts/Galmuri11.ttf` + `OFL-1.1-Galmuri.txt` 도입, `ArtAssets.LoadUiFont()`/`LoadUiTheme()` 비안티앨리어싱 도트 렌더링 + `ThemeDB.FallbackFont` 기호 폴백 체인, 전체 13개 Control 장면·팝업 메뉴·2D 렌더러 6곳 일괄 적용, `ClearCache()` 정리, 컷신·HUD·확장 탭 3종 육안 검수·데이터 9/9·시뮬레이션 293/293·빌드 경고 0)
    4. ~~**대본 `[초안]` 정리 및 BGM/SFX 보강**: `game/data/story_ch0.json` `[초안]` 태그 34곳 제거·대사/도감 감상문 최종 다듬기 + `bgm_main.ogg`/SFX 보강.~~ **완료**(11-29, `story_ch0.json` 33곳·`codex_ch0.json` 5곳 `[초안]` 제거 및 `isDraft: false`·승무원 요약 다듬기·`StoryEngineTests` 단언 갱신 + `docs/AUDIO_SFX_CHECKLIST.md` 전수 체크리스트 `AUD-01~AUD-20` 작성 + `bgm_main.wav` 황혼 오르골 루프 및 신규 SFX 7종 생성·`AudioController`/UI 전량 연결, 데이터 9/9·시뮬레이션 293/293·빌드 경고 0)
    5. ~~**외부 주행 뷰 단일 진실 소스 선로 투영(`TrackProjection`) 리팩터링**:~~ **완료**(11-29, 구형 `ArrivalSequence`/`ArrivalPreview` 이중 상태 머신 및 65% 가드 제거 → Core `DistanceProgress` 순수 투영 + C¹ S-커브 가감속(`src/DesktopRail.Core/TrackProjection.cs`) 도입, `game/ExteriorView.cs` 916→783줄 단순화, `TrackProjectionTests` 9개 추가·총 288/288 PASS·빌드 경고 0)
    6. ~~**콘텐츠 확장 대비 구조 개편(단계 0~2) + `루카→브람` 개명 + 0구간 5분/1.5h 3×3 스토리·경제 개편(단계 3)**:~~ **완료**(11-29, Claude 교차 검토 11회차 20건 반영 + 오너 결정 1-A·2-A + B'안 대사 채택: `Main.Persistence` 3파일 순수 분리(`5fa1e82`) · 다장 로더/`portraitKey`/`BiomeTheme`/`SectionPresentation`/`CodexIconDrawer` 통합(`eb817f2`) · `luka→bram` 전수 변경(`faf39c2`) · 0구간 5분 정차/1.5h 컷신/3×3 신규 스토리·도감·GDD 동기화(`c26df98`), 데이터 9 + 시뮬레이션 279 = 288/288 PASS·게임 빌드 경고 0)
    7. ~~**뷰 전환 렌더링 3종 정량 비교(Phase A/B) 및 고정 크기 투명 창(`fixed-canvas`) 기본 승격**:~~ **완료**(11-29, Claude 교차 검토 12·13회차 18+16건 반영: `perf_sysmon.ps1`/`bench_resize.ps1` 구축·모드명 `default/dwm-sync` 통일(`300e721`) · `fixed-canvas`+`WorldCanvasControl` GL 시저 클리핑·0.20초 스르륵 전환·황동 테두리·`cmd.exe` `=` 분리 대응(`c6296df`) · 모니터 절전 방지(`0e268da`) · 3종 본 측정 61회 확정(섬광 `default` 16.4%·`dwm-sync` 59.0% → `fixed-canvas` **0.0%**, `apply_ms` p95 8.46→**1.39ms**, 대가 VRAM +42.3MB·총 GPU 3D +3.6%p) 및 기본 승격(`fe83c2b`), 데이터 9 + 시뮬레이션 289 = **298/298 PASS**·게임 빌드 경고 0)
    8. ~~**우클릭 메뉴 재정리 · 확대 뷰 패널 버튼 좌측 이동 · 태엽 소녀 일상 대화**:~~ **완료**(12-08, `8beabe1`·`f2955c1`·`9d8dedd`, Claude 교차 검토 14회차 14건 중 12건 반영: 6그룹 메뉴·좌상단 `[◀ 패널]`/`[💬 대화]`·`GirlChatCatalog`·`girl_chat.json` 42종(해금 전/후 분리)·4곳 진입 경로 활성 통일·`DevSpacerRect` 실좌표·스토리 상태 교차 검증, 데이터 11 + 시뮬레이션 294 = 305/305 PASS·플레이테스트 릴리즈 `DesktopRail_playtest_20261208.zip` 생성)
    9. ~~**전조등 다층 그라데이션(1-A) 및 열차 4량 동적 애니메이션**:~~ **완료**(12-08, `0fbbc1e`·`a904023`·`0c0f251`: `ExteriorView.Effects.cs` 분리, 3계층 Vertex Color 전조등 + 부유 먼지, 이음매 서스펜션 파동, 하부 실린더 증기, 제동 스파크·불티, 호스 흔들림, 4량 스프라이트 좌표 기반 전용 디테일 — 연료실 화구 불꽃/깃발·여관 랜턴/실루엣·공방 4톱니 회전/작업 불꽃·기관차 운전실/안전 밸브 김/황동 돔 광택)
    10. **장기 방치 동반자 콘텐츠 5종 (`docs/COMPANION_CONTENT_TECH.md`, Claude 검토 15회차 18건 반영, D-C1~D-C3 확정)**:
        - ~~**단위 1 (공통 기반 + `A-2` 포모도로 집중 주행 & 일일 타자 리포트)**~~: **완료**(12-08, `SaveGameSnapshot` v2 + `SanitizeCompanion`·`CompanionGate`·`AmbientEventBudget`·`FocusTimer`·`DailyStatsTracker`·`FocusTimerChip.tscn`·우클릭 집중 메뉴·`ResourceTab` 오늘의 운행 기록, 데이터 11 + 시뮬레이션 300 = **311/311 PASS**·빌드 경고 0)
        - ~~**단위 2 (`A-3` 승무원·소녀 자율 미니 잡담)**~~: **완료**(12-08, `ambient_chatter.json` 29종·`GirlChatCatalog` `trigger`/`maxLines`/`requiredCrewIds` 검증 확장·`AmbientChatterScheduler`·`MiniChatterBubble.tscn` 클릭 투과/노출 영역 클램프/일반 뷰 1줄 제한·우클릭 자율 미니 잡담 토글, 데이터 12 + 시뮬레이션 304 = **316/316 PASS**·빌드 경고 0)
        - ~~**단위 3 (`A-1` 현실 시각 하늘 4구간 + 희귀 날씨)**~~: **완료**(12-08, `AtmosphereDirector` 4구간 `06/12/18/22` 경계 ±30분 보간·`SkyLayerRenderer`/`ExteriorView` 전 층 `AtmosphereTint` 전달 + `Morning/Day` 저휘도 코드 그라데이션·`WeatherDirector` 45~90분 쿨다운/4초 보간·`ExteriorView.Weather.cs` `DrawMultiline` 빗줄기/반딧불이/유성우·`asmr_rain_loop.wav` 빗소리 ASMR·우클릭 `현실 시각 하늘` 토글·`--dev-time`/`--dev-weather`, 데이터 12 + 시뮬레이션 310 = **322/322 PASS**·빌드 경고 0)
        - ~~**단위 4 (`C-6` 희귀 풍경 목격 & 엽서 도감)**~~: **완료**(12-08, `PostcardCatalog` 4종·`RareSightingDirector` 노출 50%+ 자동 수집/클릭 즉시 수집 + 소녀 코멘트(D-C2)·`ExteriorView.Sightings.cs` 4종 렌더·`CodexTab` `풍경 엽서` 필터 및 상세 감상문·`--dev-sighting`, 데이터 12 + 시뮬레이션 314 = **326/326 PASS**·빌드 경고 0)
        - ~~**단위 5 (`B-5` 오르골 악보 수집 & BGM 주크박스)**~~: **완료**(12-08, `MusicBoxCatalog` 3곡 금화 전용(`economy_sim` 0구간 말 시간당 수입 근거 3,000/5,000/8,000G)·`MusicTrackPresentation` Game 경로 분리·합성 오르골 루프 WAV 3곡(D-C3)·`AudioController` 보조 플레이어 1.2초 크로스페이드/선택곡 우선·`SoundPanel` 오르골 주크박스 1줄 UI, 데이터 12 + 시뮬레이션 316 = **328/328 PASS**·빌드 경고 0). **장기 동반자 콘텐츠 5단위 전량 완료!**
        - ~~**희귀 날씨·풍경 pixelfx 리디자인**~~: **완료**(12-09, 코드 도형 그리기를 pixelfx 스프라이트 시트로 교체 — 전용 효과 원본 `tools/pixelfx/fx/rail/*.js`·굽기 `tools/pixelfx/fx.mjs sheets`·`game/assets/fx/`·`PixelFxSheet` 지연 로드/8초 미사용 해제, 유성우·불꽃놀이는 도시 실루엣 뒤로, 지속 시간 그대로, `--dev-capture` 연속 캡처 추가, 데이터 12 + 시뮬레이션 316 = **328/328 PASS**·Godot 스모크 4/4·빌드 경고 0, `docs/COMPANION_CONTENT_TECH.md` 2.6절). **오너 실기 확인 대기**(아래 5절 0번).
        - ~~**희귀 효과 실기 피드백 수정**~~: **완료**(12-09, 중간 뷰에서 진행 중 풍경·날씨 시계가 멈춰 얼어붙던 버그 수정, 일반·중간 뷰는 유성·불꽃을 도시 실루엣 앞·창 위쪽 띠에 그림(`FitSkyAlt`), 불꽃 시트 프레임당 1장 미리 올리기로 터질 때 25ms 끊김 제거, `PixelFxSheet` 내보내기 대체 로드·실패 캐시·접힘 중 해제, 성능 측정 결과 비·불꽃 프레임 저하 없음, 구조 검토 5.6/10과 남은 개편 후보는 AI 로그 58번, 데이터 12 + 시뮬레이션 316 = **328/328 PASS**·Godot 스모크 4/4·빌드 경고 0). **오너 실기 재확인 완료**(12-09 10:10 KST).
        - ~~**희귀 효과 순수 레이아웃 개편 · 중간 뷰 자동 실행 · 지속 콘텐츠 리서치**~~: **완료**(12-09, 58번 구조 검토 보류 7건 + 클로저 할당 해소: Core 순수 배치 `RareFxTypes`/`WeatherFxLayout`/`SightingFxLayout` 분리, 풍경 시간 기준 `elapsed` 통일, 가로+세로 컬링 + `FlipX` 보강, `_animTime` `double`, `DrawTextureRectRegion` 음수 너비 반전 실측 픽셀 차이 0, `pixelfx` `0.3.1` 고정, `--dev-start-view=medium`·`medium-start` 스모크 신설, 데이터 **14/14** + 시뮬레이션 **344/344** = **358/358 PASS** · Godot 스모크 **5/5 PASS** · 빌드 경고 0, AI 로그 59번 · 리서치 원문 `docs/ai-log/assets/companion-retention-research/research.md`)

## 1. 새 환경 준비
| 항목 | 방법 | 확인 |
|---|---|---|
| .NET SDK | 8 이상(이전 환경: 9.0, 10.0) | `dotnet --list-sdks` |
| Godot 4.7.2 .NET | `winget install --id GodotEngine.GodotEngine.Mono -e` | 실행 파일은 `%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_*\Godot_v4.7.2-stable_mono_win64\` |
| Python 3 | 경제 시뮬레이터용(표준 라이브러리만 씀) | `python tools/economy_sim.py` |
| Godot MCP | [GoPeak (`HaD0Yun/Doyunha-Gopeak`)](https://github.com/HaD0Yun/Doyunha-Gopeak) (Bun 1.3.3+ 설치 후 `gopeak-2.4.1.tgz` 글로벌 설치, 선택 애드온은 `game/addons/` 포함) | 기본 CLI는 에디터 없이 동작(`compact` 프로파일). 브리지·스크린샷 시 에디터 플러그인 활성화 |
| Orca + Antigravity | 이미지 생성·위임 작업용 워커(`--agent antigravity`) | `orca agent installed`에 `antigravity`가 보여야 한다 |

설치 뒤 확인: `.\tools\run_checks.ps1` → 5줄 모두 PASS (Godot 실기 스모크는 `.\tools\run_checks.ps1 -Tier godot`)
- ① 데이터 20개 + ② 시뮬레이션 558개 = 578개 통과 + ③ Godot 스모크 6개 통과(로컬 `project.godot`에 MCP 오토로드가 켜져 있으면 종료 시 리소스 경고로 실패할 수 있음)
- 게임 빌드 경고 0, KeyProbe `--selftest` PASS(백그라운드 비포커스 실행 시 환경 제약으로 실패할 수 있음), 경제 시뮬레이터 출력 = `tools/economy_sim.expected.txt`(GDD 4.4.11의 근거 출력)

## 2. 이전 환경에만 있던 것
- **사용자 메모리**(`~/.claude/projects/.../memory/`)는 옮겨지지 않는다. 핵심은 `AGENTS.md`와 아래 3절에 옮겨 두었다.
- **Orca 워커 기록**(Run·Dispatch ID)은 이어지지 않는다. 새로 띄우면 된다.
- **태엽 소녀 헤어스타일 참고 그림**은 사용자가 채팅에 붙인 것이고, 다른 사람의 작품일 수 있어 저장소에 넣지 않았다. 특징은 무드보드 4절과 부록 4번에 글로 남겼다. 다시 필요하면 사용자에게 요청한다.

## 3. 사용자와 일하는 방식 (메모리에서 옮김)
- 사용자는 1인 개발자이고 결정은 본인이 내린다. 선택지를 줄 때는 권장안을 먼저 두고 이유를 붙인다. 사용자는 권장안을 고르거나 두 안을 섞어 답한다.
- 커밋·푸시는 작업 단위가 끝나면 묻지 않고 한다(`AGENTS.md` Git 절).
- 위임과 모델 배정, 비용-효율 예외, 교차 검토, Fable 사용 제한은 `AGENTS.md` "작업 위임과 모델 배정" 절을 따른다. 메인 에이전트는 사용자가 직접 지시를 내리는 세션이며 특정 모델에 고정되지 않는다.
- Antigravity 워커 보고는 그대로 믿지 않는다. 이미지 검수에서 "충족"이라 했는데 실제와 다른 적이 두 번 있었다. 작업 지시에 "확인 못 했으면 '불확실'로 쓰라"고 넣은 뒤로는 정확해졌다.
- 이미지 생성은 할당량 초과(HTTP 429)가 자주 난다. 오류에 리셋까지 남은 시간이 나오니 그만큼 기다렸다가 같은 워커에 다시 보낸다. 생성 도구는 레퍼런스 이미지를 한 번에 3장까지만 받는다.
- **사용자 마우스·키보드**: 자동 시험에서는 가상 키 F13만 쓰고 마우스는 건드리지 않는다. 2-1은 사람 확인으로 정상 판정돼 커서를 옮기는 시험 요청은 더 필요 없다. 마우스 시험은 허락 없이 하지 않는다.

## 4. 진행 상태
### Phase 0 — 기획·비주얼
| 영역 | 상태 | 문서 |
|---|---|---|
| GDD 경제 | 열린 질문 대부분 정리. 남은 두 개(연료 부족 정지 빈도, 3·5구간 업그레이드 공백)는 플레이테스트로 정하기로 함 | GDD 4.4.10 |
| 키보드 버프 규칙 | 무작위 1/4 분배, 게이지당 40타, 어느 키든 마지막 입력 뒤 5초 공용 유지 + 3초 감소, 오디오 스펙트럼 표시, 세지 않는 키 규칙 | GDD 4.1, 4.4.5, PHASE3E_TECH 4절 |
| 확장 바이옴 시안 | 무드보드 2번(noir) 레퍼런스 버전으로 확정, 사막·시계도시는 다리를 고친 v2 | BIOME_PROPOSALS.md |
| 캐릭터 | **v3 확정 완료** — 초상화 `char_3_portraits_v3g.jpg`, 전신 `char_3_fullbody_v3j.jpg`(안경 있음) · `char_3_fullbody_v3j_noglasses.jpg`(안경 없음) 확정(과학자 `v3h` 체형 + 소녀 `v3i` 기반 1:1 합성). 실제 스프라이트 제작 시 격자 통일(`3px`/`2.5px`) 및 안경 표시 게임 옵션 검토가 남은 과제 | MOODBOARD 4절·부록 9·12번, GDD 5.2 |
| 열차 내부 | 4칸 전체 분위기 + 공방·객차 확대 단면 (v1 인물·회색 차체 기준 — 확정된 v3 인물·칸별 차체 색으로 재생성 예정) | MOODBOARD 5절 |
| 차체 색 | 칸마다 다르게 두기로 결정 | GDD 6.1, MOODBOARD 5-1 |

### Phase 1 — 데스크탑 오버레이 프로토타입
구현과 자동 검증은 끝났고, 사람 확인에서 나온 문제를 고치는 중이다. 상세는 `docs/PHASE1_TECH.md` 9절.

| 사람 확인 항목 | 상태 |
|---|---|
| 1-3 게이지 상승량 | 해결(5초 유지·3초 감소, 상한 20·20·20·10타 + 오디오 스펙트럼 반영) |
| 1-5 실행 도중 키 감지 끊김 | **해결 확인** (2026-11-25, 창 상태 전환 반복·감소 중/0 후 재입력 모두 정상) |
| 2-1 투명 부분 클릭이 뒤 앱에 안 닿음 | **정상 확인 (오해 해소)** — 자원 창 바깥 투명 영역은 뒤 앱으로 클릭 통과됨. 단일 창 `LAYERED \| TRANSPARENT` 토글 방식 확정 |
| 3-1 손잡이 클릭 | **해결 확인** (40dp 판정으로 확장·복귀·접기 정상) |
| 4-4 입력 기록 파일 | **해결 확인** (2026-11-28 통합 실기 B-3 OK) |
| 5-2 배율 변경 시 글자 흐림 | Godot DPI 인식이 "시스템" 수준이라 생기는 한계로 기록 |
| 5-3 자동 숨김 작업표시줄 | 다른 앱도 같아 보류 |
| 4-1~4-3 트레이 메뉴, 5-1 중복 실행, 5-4 잠금·절전 복귀 | **해결 확인** (2026-11-28 통합 실기 B-1·B-2·B-4 전부 OK) |

### Phase 2 · Phase 3 — 수직 슬라이스 (첫 감정 「기쁨」)
| 단계 | 상태 | 주요 내용 및 문서 |
|---|---|---|
| **Phase 2** | 구현 완료 | 실시간 경제·운행 엔진, 외부 주행 뷰, 구역 상세 뷰 (`docs/PHASE2_TECH.md`) |
| **Phase 3A** | 구현·교차 검토 완료 | Core Phase 3 API(`GameSession`, `StoryEngine`, 스냅샷, 승무원) + `game/data/story_ch0.json` Gemini 대본 채택 (`docs/PHASE3_TECH.md`) |
| **Phase 3B** | 구현·교차 검토 완료 | 서사 UI(`CutsceneOverlay`, `DialogueBubble`, `JournalView`, `CrewView`), `SessionFrameGuard`, xUnit 92개 통과 (`docs/PHASE3_TECH.md` 7.3절) |
| **Phase 3B-2** | **완료 — 오너 실기 피드백 2회 반영 후 `main` 병합**(`72d67c6`) | Phase 3B 플레이테스트 피드백 10건 + 설계 교차 검토 19건 + 구현 교차 검토 10건 반영: 확장 뷰 5탭 개편·외부 주행 버그 수정·게이지 뷰 숨김 & 확장 창 높이 40~60%(기본 45%) 공용화·접힘 미니 탭 알림 UI·자원/구역 설명 UI·업그레이드 Before/After·도감(Codex + Step 8 감상문 대본)·선로 동기화 2단계 정차 연출(`StationApproachMath`)·이벤트 정류장 정차 연장('B 변형')·`.\run.cmd story` 테스트 단축 (`docs/PHASE3B2_TECH.md`) |
| **뷰 렌더링 개편** | **완료 — `main` 병합**(`5661fcd`) | 레일 기준 하늘·6층 패럴랙스, B2 리사이즈(섬광 20/31 → 1/31), 1배속 120초 도착 시퀀스(Core 도착 판정과 동기화), 최소화 뷰 개편. B4(창 고정 + `SetWindowRgn`)는 보류 (`docs/VIEW_RENDER_STUDY.md`) |
| **Phase 3C** | **완료 — Gemini 구현 교차 검토 13건 반영 후 `main` 병합**(`b24bc2e`) | 공방 감정 조율 장치 카드(`EmotionTunerPanel`, 28정차 대화 확인 뒤 조율), 「기쁨」 해금 파티 무대(양옆 무대 클릭 차단) (`docs/PHASE3_TECH.md` 4.2절, `docs/ai-log/2026-11-26_phase-3c-감정-조율-장치와-기쁨-해금.md`) |
| **코드 구조 분석·테스트 정리** | **완료 — `main` 병합**(`6ccac15`, `5462dfd`, `1ace131`) | OOP·SOLID 분석 보고서(`docs/ai-log/assets/oop-analysis/oop_solid_analysis.md`), 테스트 검토 보고서 1부 적용으로 241 → 234개. 2부(Godot 스모크 러너)는 3D와 함께 |
| **Phase 3E ⓪** | **완료**(`cd58238`) | `TrainSimulation` 파일 분리 1143 → 584줄(미리보기·승무원은 별도 클래스, 스냅샷·오프라인 정산은 partial, 타입 선언 분리), `TransitionTo`. 테스트 234개 무수정 (`docs/PHASE3D_TECH.md` 2절) |
| **Phase 3E ①** | **완료** | 사연 분리: 스토리 정차 연장 제거, 사연은 읽어야 다음 단계·효과는 읽는 순간, 루카 만남(2정차)→읽은 다음 정류장 합류(합류 대사 작성 완료), 클라라는 사연 2를 읽은 다음 정류장, 안 읽은 핵심 대화가 있으면 다음 핵심 대화 대기(D7), 최소화 뷰 좌클릭은 뷰만 전환. 제때 읽기 0구간 30정차, 조율 톱니 140, 평균 「기쁨」 6.0h. 테스트 243 (`docs/PHASE3E_TECH.md` 3·11절) |
| **Phase 3E ②** | **완료** | 무작위 버프: 세는 키마다 4게이지 중 1/4 무작위 분배, 게이지당 40타(D6), 네 게이지 공용 5초 유지+3초 감소(A2), 실제 분배 `dealt` 시각화 연동, `ResourceView`·`ui_glossary.json`·시뮬레이터·GDD 4.4.11 갱신(평균 버프 ×1.13, 0구간 조율 톱니 150, 평균 「기쁨」 6.3h). 테스트 246 (`docs/PHASE3E_TECH.md` 4절) |
| **Phase 3E ③** | **완료** | 선실 개수: `TrainCar` → `ZoneState`(효율 L + 선실 C + 승무원), 그림 칸 `V = 1 + min(3, ⌊C/5⌋)`(A4), 승무원 연속 분모 `D = 1 + (C-1)/5`(A6), 선실 증설 정차 중 제한, 연속 하중 `k_C = 0.04`, 구역 단위 스냅샷·UI(`InteriorView`·`CrewView`·`ExteriorView`·`ResourceView`)·시뮬레이터(임시 수치, 평균 「기쁨」 6.3h). 테스트 247 (`docs/PHASE3E_TECH.md` 5절) |
| **Phase 3E ④** | **완료** | 경제 재보정 + D8 C-1: 첫 감정 「기쁨」 빠른 기준 ~2시간 목표에 맞춰 0구간 사연 2개(클라라·마르타, 베르너·미노는 git 히스토리 보관·1구간 재활용 가능)·`BaseStopMinutes=12`·`GearsPerMin=0.28`·`StoreHours=3`·`TunerHours=0.5`·업그레이드/선실/상한 확정. 적극 「기쁨」 2.0~2.2h·평균 2.8~2.9h·0구간 구매 간격 7.8분·톱니 대기 25~26%·연료 정지 0회. 테스트 247 (`docs/PHASE3E_TECH.md` 6절, `docs/GDD.md` 4.4절) |
| **Phase 3D** | **완료 — 5단위 전부 구현 완료(11-28, 실기 확인 대기)** | `TrainSimulation` 분해·`ZonePresentation`·`user://save.json` 원자적 저장·오프라인 정산 배지·Godot 스모크 4종·3채널 오디오·최소화 뷰 우클릭 메뉴·슬라이더 패널 (`docs/PHASE3D_TECH.md`) |
| **Core 정리 (C4·C6)** | **완료(11-28, Claude 교차 검토 9건 중 8건 반영)** | `IStoryHost` 12멤버 도입(`StoryEngine`·`EmotionTunerPanel`에서 `TrainSimulation` 의존 0건), `EconomyRules.SectionDefinition` 단일 표 + 불변 파생 `ImmutableArray<T>`(문서 예시 대비 `BiomeId`·역 이름 JSON 이동은 보류하고 `EmotionId` 추가), `CoreCleanupTests` 5개 추가(테스트 280→285, `docs/ai-log/2026-11-28_core-cleanup-c4-c6.md`) |
| **V1·V2 (중간 뷰 + 최소화 뷰 확장)** | **완료(11-28, Claude 설계 교차 검토 22건 반영·실기 확인 대기)** | 휠클릭 4단계 순환(`ViewCycle`), 중간 뷰 `320×136dp`(기관차 앞부분 `0.72w` 프레이밍·기차 앞쪽 여백 말풍선 알림·컷신 종료 후 중간 뷰 복귀·드래그/위치 저장 `MediumViewX/Y`·배경 짧은 좌클릭 무시 D-V1-1 B), 최소화 뷰 `208×64dp` 2분할(진행 막대 + 금화/톱니/연료 압축 표기), `MiniTabPlacement` 직사각형·보조 모니터 튐 방지, `WindowSmokeScenario` 갱신, 단위 테스트 285→302·Godot 스모크 4/4 PASS (`docs/V1_V2_TECH.md`) |
| **아트·비용 및 Control UI 체크리스트** | **완료(11-28)** | 0구간·본편 도트 에셋 명세·규격·3방식 예상 비용 + 남아 있는 즉시 그리기 UI 13항목(`UI-01~UI-13`) Control 장면(`.tscn`) 전환 전수 체크리스트 (`docs/ART_AND_CONTROL_UI_PLAN.md`) |

## 5. 다음에 할 일 (2026-11-28 오너 확정 순서)
> **프로토타입 완성 목표 (2026-11-25 결정)**: 우선 **오프닝 → 0구간 → 첫 감정 「기쁨」 해금까지**의 스토리를 담은 수직 슬라이스 완성에 집중한다. 전체 밸런스·플레이타임·후반 확장은 그 이후에 다룬다.

~~0. **희귀 날씨·풍경 실기 재확인 (12-09)**: `.\run.cmd --dev-time=21:30 --no-save --dev-weather=meteor`, `--dev-sighting=fireworks`, `.\run.cmd --dev-time=19:00 --no-save --dev-sighting=birds`.~~ **완료**(12-09 오너 실기 확인 OK. 후속 희귀 효과 순수 레이아웃 개편 및 `--dev-start-view=medium`·`medium-start` 스모크 추가 완료 — 다음 테스트부터 `--dev-start-view=medium` 바로 사용 가능. 지속 콘텐츠 리서치 `docs/ai-log/assets/companion-retention-research/research.md` 기반 후속 방향은 아래 `0-b. 동반자 v2`로 확정)
0-b. **동반자 v2 (`docs/COMPANION_V2_TECH.md`)**:
   - **현재 단계**: **동반자 v2 4개 단위 전체 구현 완료**(설계서 v0.2 확정 → **단위 ① 완료**(12-09, 세이브 v3·메모·선택지 대화 12·스탬프 9/14, AI 로그 61번) → **단위 ② 완료**(12-09, 90분 주기·조율기 3종·포모도로 보상·5채널 ASMR, 511 PASS·Godot 6/6, 15절, AI 로그 62번) → **단위 ③ 완료**(12-09, 승객 의뢰 5유형·팝업·3뷰 배지·12/14 스탬프, 537 PASS·Godot 6/6, 16절, AI 로그 63번) → **단위 ④ 완료**(12-09, `tunde02/companion-v2-unit4` 4커밋 `3d4011e`·`742023c`·`aacff7e`·`3024bb5` 병합 `32a0b88` + Claude 19회차 13건·Gemini 13회차 3건 `3c00b72` + 테스트 `6bda600`: 신규 `pixelfx` 4종·팔레트 변종 7시트(총 28시트)·조율기 6종·3조건 복합 유인·도감 단서·관찰 대화 9종·스탬프 **14/14** 전체 개방, 데이터 **20** + 시뮬레이션 **558** = **578 PASS**·Godot **6/6**·경고 0, 설계서 17절, AI 로그 64번)). **다음**: 아래 `0-c` 동반자 v2 단위 ①~④ 오너 실기 점검 및 `1. 수직 슬라이스 최종 실기 점검` → `2. 본편 확장 진입 (1구간 「호기심」)`.
   - **구현 순서(의존성 재정렬 4단위, `--model claude-opus-5-5 --effort high`)**: ①~④ 모두 완료(`docs/COMPANION_V2_TECH.md` 13~17절).
0-c. **동반자 v2 단위 ①~④ 실기 확인 (`owner-check`, 4개 단위 전체 구현 완료 — 1구간 진입과 병행 가능)**:
   - **실행 명령·확인표**: [docs/OWNER_CHECK_COMPANION_V2.md](OWNER_CHECK_COMPANION_V2.md) (`owner-check` 절차 형식)
   - **단위 ①**: ① 메모 입력칸에서 한글 조합 중 Enter·`[추가]`·바깥 클릭 → 마지막 음절 보존과 직전 앱 포커스 복귀, ② 입력칸을 누를 때마다 실제로 키가 들어오는지(스모크 2회차는 Windows 포그라운드 잠금으로 거부됨, 불확실), ③ 입력 중 일반 바 위쪽 투명 여백 클릭 투과, ④ 실제 720p·125% 표시, ⑤ 새 대사 톤(특히 검토 뒤 소재를 바꿔 메인이 다시 쓴 `chat_daily_wallclock_joy`·`chat_daily_windvane_joy`). 상세 `docs/COMPANION_V2_TECH.md` 13.5·14절. 메모·대화 전용 도트 아이콘(지금은 임시 아이콘)은 Gemini 이미지 작업으로 남김.
   - **단위 ②**: ① 임시 환경음 3종(`asmr_firebox_loop.wav`, `asmr_clocktower_loop.wav`, `asmr_night_wind_loop.wav`)·냉각 정차음(`sfx_weather_tuner_cool.wav`) 음질/루프 청취, ② 720p·125% 기상 탭 스크롤·사운드 믹서 조작감, ③ 60초 예열 → 냉각 정차·해제 체감, ④ 90분 하루 주기 색온도 흐름, ⑤ 0구간 재가동 주기(`1~1.5h` vs `~8h` 의도) 확인. 상세 `docs/COMPANION_V2_TECH.md` 15.4절.
   - **단위 ③**: ① 실제 마우스 조작(제안 수락·거절·완료, 3뷰 배지 클릭, 접힌 카드 툴팁)과 이야기 `[승객 의뢰]` 4줄 완독 → 완료 토스트 흐름, ② 실제 720p 모니터 가독성, ③ 열린 의문 2건(동종 대기 의뢰의 기한 일시정지 여부, 확장 5탭에서 기상 감상 누적 중지 여부) 결정. 상세 `docs/COMPANION_V2_TECH.md` 16.5절.
   - **단위 ④**: ① 신규 `pixelfx` 4종(서리눈·황금 증기 안개·여우비·에테르 오로라) 실시간 루프 이음매 및 재생 중 눈부심 확인, ② 여우비 빗소리·6종 조율기 스크롤·다른 기상 전환 시 풍경 단축 체감, ③ 도감 9종 단서·관찰 대화 톤, ④ 열린 의문 2건(일반 뷰 오로라 `SkyFront` 지붕선 겹침 유지 여부, 심야/기본 급행열차 플레이어 열차 겹침 유지 여부) 결정. 상세 `docs/COMPANION_V2_TECH.md` 17.5절.
1. **수직 슬라이스 최종 실기 점검 (`.\run.cmd story` / `.\run.cmd fast`)**:
   - 새 0구간 3×3 스토리(클라라·테오·마르타, B'안 소녀 말투, `브람` 초상화), 5분 정차·1.5h 컷신 리듬 체감 확인.
   - `TrackProjection` 출발·도착 감속, 일반↔중간 뷰 뒷배경 일치, 6프레임 증기 v2(v1 4프레임 복귀 여부), 고속 주행 역 접근 연출 비중, 기존 세이브 로드 직후 패럴랙스 점프 여부 확인.
2. **본편 확장 진입 (1구간 「호기심」)**:
   - `game/data/story_ch1.json` · `codex_ch1.json` 작성 및 0→1구간 다장 전환 실기 검증.
   - `docs/BIOME_PROPOSALS.md` v2 기반 1구간 바이옴 아트 제작 후 `game/BiomeTheme.cs` 등록.
   - `docs/AUDIO_SFX_CHECKLIST.md`(`AUD-01~20`) 기준 임시 합성 WAV → 최종 음원 교체 및 구간별 BGM 추가.
3. **남은 선택 `owner-check` 항목 (기회 될 때)**:
   - B-5 로그오프 1회 저장 실측, C-1 1280×720·125% 표시, C-2 다중 모니터 이동·복구, 5~10분 장기 방치 시 RAM(Working Set) GC 회수 확인.
4. **보류·후속 항목**:
   - **객실 클릭 → 인터랙티브 내부 뷰(후순위)**: [interior_2_workshop.jpg](moodboard/interior_2_workshop.jpg) · [interior_3_inn.jpg](moodboard/interior_3_inn.jpg) 시안처럼 기차 객실을 클릭하면 내부 공간 뷰로 들어가 인물·소품에 커서를 올렸을 때 테두리 하이라이트로 직접 상호작용(현재 버튼 기반 태엽 소녀 대화를 자연스럽게 대체). 전용 내부 아트, 배경과 자연스럽게 녹아드는 인물 배치, 멈춰 보이지 않게 하는 미세 아이들 애니메이션/효과 확보 시점에 착수.
   - 열차 내부 시안(`interior_1~3`) v3 인물·칸별 차체 색 재생성, 안경 on/off 옵션, 신규 승객(테오 등) 초상화 추가 여부.
   - 기능 확장 시점 기술 부채: `IPanelTab`(새 탭 추가 시), `StoryEffects` 레지스트리(효과 6종+ 시), `NarrativeInbox` 분리, GDD 4.4.10 열린 질문 2건(플레이테스트), 증기 v1 에셋 정리(v2 확정 시). *(희귀 효과 순수 레이아웃·컬링·시간 기준·반전·상류 버전 고정 7건은 12-09 해소 완료)*

## 6. 참고: 이번 세션에서 배운 것
- Godot `WindowSetMousePassthrough`는 Windows에서 영역 밖을 그리지 않는다. `ScreenGetScale`은 Windows에서 늘 1.0이다. `StatusIndicator`에 메뉴를 붙이면 `Pressed`가 오지 않는다(모두 Godot 문서로 확인).
- Godot는 실행 도중 키보드 Raw Input을 다시 등록할 수 있다. 같은 프로세스에서 Raw Input을 쓰면 등록을 주기적으로 확인해야 한다.
- 자동 시험은 사람이 하는 조작(클릭, 메뉴, 오래 쉬기)을 빠뜨리기 쉽다. 사람 확인에서 문제가 나오면 Godot 로그 파일부터 본다.
