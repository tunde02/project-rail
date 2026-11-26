# 인수인계 (2026-11-26 갱신, 처음 작성 2026-11-24)

> 실행 환경을 옮기기 전에 남긴 기록이다. 새 환경의 세션은 `AGENTS.md` → 이 문서 → 해당 기준 문서 순서로 읽는다.
> 이 문서는 "지금 어디까지 왔고 다음에 무엇을 하는가"만 다룬다. 설계 결정과 근거는 각 기준 문서에 있다.

## 1. 새 환경 준비
| 항목 | 방법 | 확인 |
|---|---|---|
| .NET SDK | 8 이상(이전 환경: 9.0, 10.0) | `dotnet --list-sdks` |
| Godot 4.7.2 .NET | `winget install --id GodotEngine.GodotEngine.Mono -e` | 실행 파일은 `%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_*\Godot_v4.7.2-stable_mono_win64\` |
| Python 3 | 경제 시뮬레이터용(표준 라이브러리만 씀) | `python tools/economy_sim.py` |
| Orca + Antigravity | 이미지 생성·위임 작업용 워커(`--agent antigravity`) | `orca agent installed`에 `antigravity`가 보여야 한다 |

설치 뒤 확인 순서:
1. `dotnet test DesktopRail.slnx` → 234개 통과 (Phase 3C 교차 검토 반영 뒤 241개에서 테스트 정리로 줄임, `docs/ai-log/SUMMARY.md` 단위 테스트 수)
2. `dotnet build game/DesktopRail.Game.csproj` → 오류 0
3. `dotnet run --project tools/KeyProbe -- --selftest` → `PASS`
4. `python tools/economy_sim.py` → 출력 표가 GDD 4.4.11과 같음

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
| 키보드 버프 규칙 | 5초 유지 + 3초 감소, 상한 20·20·20·10타, 오디오 스펙트럼 표시, 세지 않는 키 규칙 | GDD 4.1, 4.4.5 |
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
| 4-4 입력 기록 파일 | 코드 수정 완료(1-5 해결로 기록 가능). 사용자 최종 확인 대기 |
| 5-2 배율 변경 시 글자 흐림 | Godot DPI 인식이 "시스템" 수준이라 생기는 한계로 기록 |
| 5-3 자동 숨김 작업표시줄 | 다른 앱도 같아 보류 |
| 4-1~4-3 트레이 메뉴, 5-1 중복 실행, 5-4 잠금·절전 복귀 | 아직 결과 못 받음 |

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
| **Phase 3D** | **설계 착수** | `user://save.json` 원자적 저장·오프라인 정산 UI·3채널 오디오 (`docs/PHASE3_TECH.md` 4.3절, 설계 문서 `docs/PHASE3D_TECH.md` 예정) |

## 5. 다음에 할 일 (우선순위 순)
> **프로토타입 완성 목표 (2026-11-25 결정)**: 우선 **오프닝 → 0구간 → 첫 감정 「기쁨」 해금까지**의 스토리를 담은 수직 슬라이스 완성에 집중한다. 전체 밸런스·플레이타임·후반 확장은 그 이후에 다룬다.

1. **Phase 3D 설계 → 교차 검토 → 구현**: `user://save.json` 원자적 저장·복구, 오프라인 정산 UI, 3채널 오디오(`docs/PHASE3_TECH.md` 4.3절).
   - 오프라인 중 스토리 대화 대기는 이미 정했다(`docs/PHASE3B2_TECH.md` 15.3절: 잠금·오프라인·재실행에서도 같은 역에서 기다림). Core(`GameSession.LoadAndSettle`, `OfflineSettlement.StoryHoldStationName`)는 준비돼 있고, 3D는 저장 연결과 정산 배지 표시만 한다.
   - 함께 하기로 한 구조 변경(오너 결정, `docs/ai-log/2026-11-26_코드-구조-분석-solid-테스트-godot.md`): 저장 분리(`ISaveStore` + `SaveRepository`), 오디오·정산 배지는 `GameSession` 도메인 이벤트 구독 클래스로, `ZonePresentation` 표, `TrainSimulation` 분해, 3D 새 UI는 Control 장면. 근거는 OOP 분석 보고서 3·5절.
   - Godot 스모크 러너(테스트 검토 보고서 2부)를 3D와 함께 도입.
   - 설계는 확정 전에 Gemini(`gemini-4-neon-medium`) 교차 검토를 거친다.
2. **3D 직후 동작 변경 없는 정리**(OOP 분석 5.2절): `StoryEngine`의 `IStoryHost`, `SectionDefinition` 표.
3. **밀린 사람 확인**:
   - Phase 3C: 1280×720·125%에서 조율 카드·파티 무대 표시, L5 무대 클릭·L6 휠·L3 토스트 폴백·H2 배지 실조작.
   - Phase 1: 4-1~4-3 트레이 메뉴, 5-1 중복 실행, 5-4 잠금·절전 복귀, 4-4 입력 기록 파일.
   - 뷰 렌더링: 내장 GPU·125%·150%·다중 모니터의 섬광·접합선(`docs/VIEW_RENDER_STUDY.md` 15절).
4. **시안 보완 — 이미지 생성 진행 현황**:
   - **캐릭터 v3 확정 완료**: 초상화 `docs/moodboard/char_3_portraits_v3g.jpg`, 전신 `docs/moodboard/char_3_fullbody_v3j.jpg`(안경 있음) · `docs/moodboard/char_3_fullbody_v3j_noglasses.jpg`(안경 없음) 확정(상세는 `docs/MOODBOARD.md` 4절).
   - 후속 미완료 시안:
     - 열차 내부 시안(`interior_1~3`)을 v3 인물과 칸별 차체 색으로 다시 만들기
     - 연료실·기관실 확대 단면, 시설 레벨별 설비 비교
5. **수직 슬라이스 뒤로 미룬 것**: 대본 `[초안]` 표기 34곳 제거(Gemini 대본 확정 때), `story_ch1` 실제 대본으로 다장 H1 검증, 경제 열린 질문 2개(플레이테스트), B4·`IPanelTab`·`Main` 전체 분리·`NarrativeInbox` 분리, 도트 PNG 에셋 교체.

## 6. 참고: 이번 세션에서 배운 것
- Godot `WindowSetMousePassthrough`는 Windows에서 영역 밖을 그리지 않는다. `ScreenGetScale`은 Windows에서 늘 1.0이다. `StatusIndicator`에 메뉴를 붙이면 `Pressed`가 오지 않는다(모두 Godot 문서로 확인).
- Godot는 실행 도중 키보드 Raw Input을 다시 등록할 수 있다. 같은 프로세스에서 Raw Input을 쓰면 등록을 주기적으로 확인해야 한다.
- 자동 시험은 사람이 하는 조작(클릭, 메뉴, 오래 쉬기)을 빠뜨리기 쉽다. 사람 확인에서 문제가 나오면 Godot 로그 파일부터 본다.
