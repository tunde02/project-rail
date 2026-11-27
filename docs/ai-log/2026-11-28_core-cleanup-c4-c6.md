# Core 정리 — IStoryHost(C6 1단계)와 SectionDefinition(C4)

## 작업 범위
- 만든 것:
  - `src/DesktopRail.Core/Story/IStoryHost.cs`: `StoryEngine`·`EmotionTunerPanel`이 열차 시뮬레이션에서 실제로 사용하는 12멤버(읽기 8 + 메서드 4) 최소 인터페이스
  - `src/DesktopRail.Core/TrainSimulation.cs`: `IStoryHost` 암시적 구현 선언
  - `src/DesktopRail.Core/Story/StoryEngine.cs`, `StoryEngine.Progress.cs`, `StoryEngine.Snapshot.cs`, `EmotionTunerPanel.cs`: `TrainSimulation` 직접 의존 완전 제거(코드 참조 0건)
  - `src/DesktopRail.Core/EconomyRules.cs`: `SectionDefinition` 레코드·`Sections` 단일 표(구간 0~6)·`Section(int)` Clamp 헬퍼 도입, 기존 호환용 6개 배열은 `ImmutableArray<T>` 불변 파생 필드로 전환
  - `tests/DesktopRail.Core.Tests/CoreCleanupTests.cs`: GDD 4.4.11 7행 리터럴·불변식·파생 투영·Clamp 테스트 2개 + `FakeStoryHost` 경량 주입 테스트 3개(총 5개)
- 관련 문서: `docs/ai-log/assets/oop-analysis/oop_solid_analysis.md`(3절 C4·C6, 5.2절), `docs/PHASE3_TECH.md`(2.1절), `docs/ai-log/assets/core-cleanup-c4-c6/review_report.md`

## 의도
- Phase 3D 완료 직후, 다음 기능 작업(V1·V2) 전에 OOP·SOLID 분석 보고서 5.2절에서 권장한 Core 정리 2건(C6 1단계 `IStoryHost`, C4 `SectionDefinition`)을 동작 변경 없이 마무리하기 위함.
- 커밋 전 다른 계열 AI(Claude)에게 읽기 전용 교차 검토를 맡겨 전사 오기·불변성·테스트 사각지대를 점검.

## 방식
- **구현**: Antigravity(Gemini 4 Neon Medium) 메인 세션이 직접 구현.
- **교차 검토**: 메인 에이전트가 `docs/procedures/ai-handoff.md` B절 규칙(결론 비제시, 파일 보고서 지정)에 맞춰 프롬프트를 작성 → 오너가 다른 계열 AI(Claude)에서 실행해 `docs/ai-log/assets/core-cleanup-c4-c6/review_report.md` 생성 → 메인 에이전트가 9건을 코드로 확인하고 8건 반영, 1건 후속 보류.

## 지시문 — 원문
<details><summary>오너 지시 원문 (2026-11-28 01:46~02:01 KST)</summary>

- `01:46`: `다음 작업 시작`
- `01:55`: `아니. 내가 직접 테스트하니 keyprobe도 통과했어. 다음 작업으로 넘어가기 전에 다른 ai에게 검토를 시키기 위한 프롬프트를 작성해줘. 보고서는 파일 형태로 작성하도록.`
- `02:01`: `docs\ai-log\assets\core-cleanup-c4-c6\review_report.md`

</details>

## 지시문 — 요지
- `HANDOFF.md`에 확정된 1번 작업(Core 정리: `IStoryHost` + `SectionDefinition`)을 즉시 수행.
- 다음 작업(V1·V2)으로 넘어가기 전, 다른 AI가 파일 형태로 교차 검토 보고서를 작성하도록 프롬프트 제공 및 지적 반영.

## 교차 검토 반영표 (Claude 8회차, 9건 → 반영 8·보류 1)
원본 보고서: [review_report.md](assets/core-cleanup-c4-c6/review_report.md)

| # | 심각도 | 지적 요지 | 처리 | 이유·위치 |
|---|---|---|---|---|
| 1 | 중간 | 파생 배열 6개가 가변 `T[]`라 외부 변조 시 단일 출처 깨짐 | **반영** | `EconomyRules.cs`에서 `ImmutableArray<T>`로 교체(기존 호출부·테스트 무수정 컴파일, 할당 0) |
| 2 | 중간 | 구간 1~6 수치 리터럴 검증 테스트 부재(기존 테스트는 배열 자체 참조) | **반영** | `CoreCleanupTests.SectionDefinitions_MatchGddTableAndInvariants` 추가(GDD 4.4.11 7행 리터럴·합계 54/33·파생 투영 단언) |
| 3 | 중간 | `docs/PHASE3_TECH.md` 2.1절이 옛 병렬 배열·옛 수치 그대로 | **반영** | `docs/PHASE3_TECH.md` 2.1절을 `SectionDefinition` 표·불변 파생 배열·최신 수치로 갱신 |
| 4 | 낮음 | `Section(k).Index`가 행 위치와 중복 정보 | **반영** | `CoreCleanupTests`에 `Sections[i].Index == i` 불변식 및 `Section(-1)`/`Section(99)` Clamp 테스트 추가 |
| 5 | 낮음 | `Story/EmotionTunerPanel.cs`에 `TrainSimulation` 직접 의존 2곳 잔존 | **반영** | `Evaluate`·`UnlockedState`를 `IStoryHost`로 전환(`Story/` 내 코드 의존 0건 달성) |
| 6 | 낮음 | `IStoryHost.AddCrew` 기본 매개변수가 `TrainSimulation`과 중복 | **반영** | 암시적 구현 호환 유지를 위해 시그니처는 유지하고 `IStoryHost.cs`에 동기화 주의 주석 추가 |
| 7 | 낮음 | OOP 보고서 C4·C6 예시와 구현의 차이(`BiomeId` 보류, `EmotionId` 추가 등) 미기록 | **반영** | `HANDOFF.md` 및 본 로그에 결정 차이 명시(C4는 수치 표만, `BiomeId`·역 이름 JSON 이동 보류, `EmotionId` 추가, 파생은 불변 필드; C6는 실사용 12멤버) |
| 8 | 낮음 | `ArrivalPreview`·`TrainSimulation` 등 호출부의 `SectionDistances.Length` 잔존 | **미반영(후속)** | 검토자 제안대로 동작 변경 없는 이번 커밋 범위에서는 호출부 무수정 유지, `HANDOFF.md` 후속 목록에 기록 |
| 9 | 낮음 | `IStoryHost` 경량 구현 주입 테스트 부재 | **반영** | `CoreCleanupTests`에 `FakeStoryHost` 테스트 3개 추가(해금 호출 순서, 톱니 부족 차단, 연료 정지 트리거) |

## 결과
- **단위 테스트**: 280개 → **285개** (① 데이터 9/9 + ② 시뮬레이션 276/276, 기존 280개 무수정 통과 + 신규 `CoreCleanupTests` 5개)
- **게임 빌드**: 경고 0, 오류 0
- **경제 시뮬레이터**: `tools/economy_sim.expected.txt`와 일치
- **KeyProbe**: 에이전트 백그라운드 세션에서는 UIPI 환경 제약으로 0,0,0,0 실패했으나, 오너 직접 실행(`.checks/checks-20261128-015425.log`)에서 PASS 확인(`KeyProbe`·`DesktopRail.Windows` 무변경)

## 사람의 판단
- 백그라운드 셸에서 `KeyProbe --selftest`가 실패하자 오너가 직접 실행해 정상 통과를 확인하고, 커밋·다음 작업 전에 다른 계열 AI 교차 검토를 거치도록 지시함.
- 검토 9건 중 AI끼리 의견이 갈린 지점은 0건으로, 별도 결정 카드 없이 8건 반영·1건 후속 보류.

## 클라이언트 개발 관점 포인트
1. **소비자 소유 최소 인터페이스(ISP/DIP)**: `StoryEngine`과 `EmotionTunerPanel`이 거대한 `TrainSimulation` 전체 대신 `IStoryHost`(12멤버)만 보도록 경계를 그어, `Story/` 네임스페이스의 시뮬레이션 직접 의존을 0건으로 만들고 `FakeStoryHost` 단위 테스트를 가능하게 함.
2. **불변 파생 컬렉션으로 호환성과 안전성 동시 확보**: 병렬 배열 6개를 `SectionDefinition` 단일 표로 모으되, 기존 호출부·테스트를 깨지 않고 `Tick` 경로의 힙 할당을 피하기 위해 `ImmutableArray<T>` 정적 필드로 노출해 외부 변조까지 원천 차단함.
