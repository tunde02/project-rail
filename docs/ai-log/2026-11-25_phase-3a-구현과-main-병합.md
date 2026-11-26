# Phase 3A — 구현(Core API·StoryEngine·대본 초안)과 main 병합

> 복원 기록(원자료: Antigravity CLI 대화 `06292309`(phase-3a 워커)·`6b1d17f4`(rail 봇), Orca ACP 워커 `67c41846`(병합), rail 봇 작업 파일 `phase3a-impl-spec.md`·`item2-impl-done.md`·`item2-final-done.md`·`merge-phase3a-spec.md`, 커밋 `35a6dd7`)

## 작업 범위
- 만든 것:
  - `src/DesktopRail.Core/`: `EconomyRules`(단일 권위 상수), `CrewMember`(`IsPlacementSettled`), `TrainSimulation` 확장(`SectionStops`, `MaxUnlockedSection`, `AdvanceSection`, `AddCrew`/`TryAssignCrew`, `SpendGears`, 해석적 `ApplyOffline`/`ClaimOfflineRewards`), `Snapshots`(`SaveGameSnapshot`, `SnapshotJson`), `GameSession` 파사드, `Story/StoryModels`·`StoryScriptLoader`·`StoryEngine`
  - `game/data/story_ch0.json`: `[초안]` 0구간 대본(사연 4개 × 4정차, 사연 승객 영입, 앰비언트 18줄)
  - `tests/`: Phase 3A 테스트, `tools/economy_sim.py`·GDD 4.4.11 재보정
- 기간: 2026-11-25 04:40 전후 ~ 08:14 (KST). 구현 → 3회차 검토 → 반영·커밋 `35a6dd7`(08:03) → `main` 병합·푸시(08:13~08:14)
- 관련 브랜치·커밋: `tunde02/phase-3a` `35a6dd7` → `main` fast-forward, `origin/main` 푸시
- 관련 문서: `docs/PHASE3_TECH.md`, `docs/GDD.md` 4.4.11, `docs/HANDOFF.md`, `docs/PHASE2_TECH.md` 3절

## 의도
- 설계 검토 26건과 오너 결정 5건을 **한 지시에 모두 담아** 구현 워커에 넘겼다. 워커가 기획 판단을 하지 않게, 결정은 "반드시 반영"으로 못 박았다.
- 구현 후에도 커밋하지 않고 Claude 구현 검토를 한 번 더 거친 뒤 커밋하게 했다(→ [교차 검토 3회차](2026-11-25_교차-검토-3-phase-3a-구현.md)).
- 병합·푸시는 별도 워커에 맡기되 "main이 dirty면 덮어쓰지 말고 중단"을 걸어 되돌리기 어려운 작업을 보호했다.

## 방식
- rail 봇(Antigravity) → 같은 phase-3a 워커(Antigravity `gemini-4-neon`, effort high)에 2차 지시.
- 워커: 문서 개정 → Core 구현 → JSON 대본 → 테스트 → `dotnet test`·`dotnet build`·`economy_sim.py` 실행 → `worker_done`.
- 시뮬레이터는 `AGENTS.md` 규칙대로 새 기능을 끈 상태에서 기존 표와 같은지 확인한 뒤 켜서 GDD 4.4.11을 갱신.
- 병합: rail 봇 → Orca ACP 워커(Antigravity)에 `--ff-only` 병합, 테스트·빌드 재확인 후 푸시.

## 지시문 — 원문
<details><summary>rail 봇 → phase-3a 워커 (설계 개정 + 구현)</summary>

```text
(…Orca 머리말 생략…)
=== TASK ===
Claude(`claude-opus-5-5`) 교차 검토 결과와 오너 결정을 반영해 **`docs/PHASE3_TECH.md` 개정 + Phase 3A 구현 및 검증**을 진행해 주세요.

## 1. 필독 자료
- Claude 교차 검토 원문: `C:\Users\JSH\AppData\Roaming\orca\agent-session-attachments\9b52ea2d-8c63-4641-80fb-739c711f15a4\PHASE3_TECH_review.md`
- 저장소의 `AGENTS.md`, `docs/GDD.md`, `docs/PHASE2_TECH.md`, `docs/PHASE3_TECH.md`

## 2. 오너 확정 결정 4건 (반드시 반영)
1. **첫 감정 「기쁨」 해금 시점**: **28정차 사연 4개 완료 즉시 조율 허용** (32정차 대기 없음).
2. **첫 승무원 배치 비용**: **첫 승무원만 무료(0G) 즉시 배치**.
   - Claude M2 지적 반드시 반영: `IsPlacementSettled = true`로 처리해 첫 승무원이 1번째 배치로 카운트되고, 이후 무료 재배치되며, 2번째 승무원부터 정상 비용 순번이 유지되도록 구현.
3. **`story_ch0.json` 대본**: **`[초안]` 표시를 붙인 0구간 임시 대본 초안 선채움**.
   - GDD 4.3에 맞춰 고정 승무원은 **사연 승객 중 영입** 구조로 반영하고, Claude L14(직업 중복) 해소 및 0구간 앰비언트 대사를 반복 없이 돌 수 있는 분량(최소 14줄 이상 또는 역/시간대 태그)으로 구성.
4. **컷신 표시 규칙 (H3·M7 반영)**:
   - **게임을 처음 플레이할 때 나오는 오프닝과 튜토리얼만** 기본 바(18%)에서 비포커스(`NOACTIVATE`) 자동 확장 등으로 **강제 표시**.
   - **클라이맥스를 포함한 나머지 대부분의 이벤트**는 컷신이 있다는 알림(우체통/알림 UI 배지)만 따로 보여 주고 일반 게임 흐름은 방해 없이 계속 진행.
   - 모든 컷신은 `PendingCutsceneIds` + 비파괴 Peek/Ack(또는 종류별 큐)로 유실·이중 재생 방지.
5. *(참고 — 결정 4번 '차고 오프라인 정산 UI 표시 방식'은 오너 최종 확인 대기 중)*: `docs/PHASE3_TECH.md` 4.3 UI 표시 방식에만 오너 확인 대기 메모를 남기고, Core `ApplyOffline`과 `OfflineSinceUtc` 단일화·`AppliedSeconds` 반환 계약은 그대로 구현하세요.

## 3. Claude 교차 검토 기술 보완 반영 (H1~H3, M1~M9, L1~L14)
- **H1**: `Main` 연동 계약에 실시간 `delta` 상한(5초) + 벽시계 간격 1차 오프라인 감지 + 프레임 순서(이벤트 드레인 → 오프라인 판정 → `Tick`) 명시.
- **H2**: 스냅샷에 `OfflineSinceUtc` 단일 필드 도입(차고 진입·절전·종료 통합, 정산 후 null 초기화, `WM_QUERYENDSESSION/WM_ENDSESSION` 계약 포함).
- **H3 & M7**: 강제 컷신(오프닝/튜토리얼) vs 알림형 컷신(클라이맥스 등) 구분, `PendingCutsceneIds` 일반화, 비파괴 Peek/Ack 또는 큐 분리.
- **M1**: `EconomyRules`를 경제 수치 단일 권위 출처로 통일 + `StoryScriptLoader.Validate` 교차 검증.
- **M2**: `IsPlacementSettled` 도입.
- **M3**: 대본 수정 후 복원 정합 규칙(없는 ID 폐기, 스텝 클램프, 완료 사연 보상 보전, 소급 발동 방지) + 단위 테스트.
- **M4**: 부재 모드(잠금 중 말풍선 일지 전용 적재, 실제 재생 알림에만 쿨다운 갱신).
- **M5**: `SnapshotJson.Options`(문자열 enum, camelCase 등) 단일 정의, 비유한값 쓰기 방어, 최상위 단일 `SchemaVersion`.
- **M6**: Core에 `GameSession` 파사드 도입(`TrainSimulation` + `StoryEngine` + `OfflineSinceUtc` + `Capture/Restore` + `Advance` + 저장 dirty 플래그).
- **M8**: `StoryEngine` 다장(`IReadOnlyList<StoryChapterData>`) 지원 및 스냅샷 전역/장별 상태 분리.
- **M9**: 일지·승무원 탭 창 높이(55%)·패널 밖 투과 규칙을 `PHASE3_TECH.md`(필요 시 `PHASE2_TECH.md` 3절 표)에 명시.
- **L1~L14**: `AdvanceSection` 첫 도착 역 `CurrentStationIndex = count - 1` 일치(L1), `MaxUnlockedSection`·알림 예외 GDD 문구 동기화(L2, L9), 6구간 엔딩 처리(L3), `ApplyOffline` 부수 규칙(L4), 스키마 세부·`Validate` 보강(L7, L8), 테스트 JSON 경로 해결(L10), `HANDOFF.md` 54개 테스트 갱신(L13) 등 실익 있는 항목 모두 반영.

## 4. 구현 및 검증 범위 (Phase 3A)
1. `docs/PHASE3_TECH.md` 개정 (교차 검토 반영 이력 포함) 및 관련 `docs/GDD.md`·`docs/HANDOFF.md` 정합성 동기화.
   - 28정차 즉시 조율 + 첫 승무원 무료(0G)가 `tools/economy_sim.py`와 `GDD.md` 4.4.11 표에 영향을 주므로, 필요하면 `economy_sim.py`도 반영하고 실제 실행 출력을 확인해 기록하세요.
2. `src/DesktopRail.Core/` Phase 3A 구현 (Core API 확장, `GameSession`, `StoryEngine`, `StoryScriptLoader`, `SaveGameSnapshot`, `SnapshotJson`).
3. `game/data/story_ch0.json` 작성 (`[초안]` 0구간 전체 대본).
4. `tests/DesktopRail.Core.Tests/` Phase 3A xUnit 테스트 추가 및 전체 통과.
5. **검증 명령 실행**:
   - `dotnet test DesktopRail.slnx` (전체 통과)
   - `dotnet build game/DesktopRail.Game.csproj` (경고 0 · 오류 0)
   - `python tools/economy_sim.py` (변경 시 기본 + `--verbose --stress --autobuy`)

## 제약사항
- **커밋하거나 푸시하지 마세요.** 구현 완료 후 타 계열(Claude) 구현 교차 검토를 1회 더 진행한 뒤 커밋·푸시합니다.
- 완료 후 변경 파일 목록, 테스트 통과 개수, 빌드 결과, 시뮬레이터 실측 요약(변경 시)을 `worker_done`으로 보고해 주세요.
```
</details>

<details><summary>rail 봇 → 병합 워커 (2026-11-25 08:13)</summary>

```text
(…Orca 머리말 생략…)
=== TASK ===
`main` 워크트리(`C:/Users/JSH/Documents/Workspace/project-rail`)에서 `tunde02/phase-3a` 브랜치(커밋 `35a6dd7`)를 `main`에 fast-forward 병합하고 `origin/main`에 푸시해 주세요.

## 절차
1. `git status`와 `git branch`를 확인해 `main` 브랜치가 깨끗한지 확인합니다(만약 dirty 상태라면 임의로 덮어쓰지 말고 중단 후 보고).
2. `git merge --ff-only tunde02/phase-3a`를 실행합니다.
3. `dotnet test DesktopRail.slnx` (77/77 통과 확인) 및 `dotnet build game/DesktopRail.Game.csproj` (경고 0 · 오류 0 확인)를 실행합니다.
4. 검증 통과 후 `git push origin main`을 실행합니다.
5. 완료 후 최종 `git rev-parse --short HEAD`, 테스트/빌드 결과, 푸시 결과를 `worker_done`으로 간결하게 보고해 주세요.

Placement: this machine (local), existing main worktree of project-rail.
```
</details>

## 지시문 — 요지
- 오너 결정 5건과 설계 검토 26건을 전부 반영해 설계를 개정하고 Phase 3A(Core API, `GameSession`, `StoryEngine`, 스냅샷, `[초안]` 대본, 테스트)를 구현하라.
- 시뮬레이터·GDD 표를 실제 실행 출력으로 동기화하라.
- 커밋은 Claude 구현 검토 뒤에. 병합은 `--ff-only`, dirty면 중단, 테스트·빌드 확인 후 푸시.

## 결과
- 1차 구현: 테스트 54 → **71개** 통과(신규 17), `DesktopRail.slnx`·게임 빌드 경고 0·오류 0.
- 시뮬레이터 재보정: 0구간 톱니 120, 「기쁨」 평균 5.7시간, 전체 핵심 사연 52개, 「사랑」 118.7시간.
- 3회차 검토(20건) 반영 후 최종: 테스트 **77개**(기존 54 무수정 + 신규 23), 경고 0·오류 0, 로컬 커밋 `35a6dd7`.
- `main` fast-forward 병합·푸시 완료(병합 워커 보고: `35a6dd7`, 77/77).

## 사람의 판단
- 기획 결정 5건은 오너가 정했다(→ [Phase 3A 설계](2026-11-25_phase-3a-설계.md)). 구현 지시에는 오너 결정이 "반드시 반영"으로 들어갔다.
- 대본은 오너가 쓰지 않고 `[초안]` 표시 임시 대본을 AI가 채우게 했다(나중에 교체할 전제).
> TODO(오너): `35a6dd7`을 `main`에 병합·푸시하라고 승인한 시점과 방식(Orca 항목에서 승인 등)을 적어 주세요. 대화 기록에서 승인 메시지를 찾지 못했습니다.
>
> 답: 중요하지 않으니 생략하겠음
>
> TODO(오너): `[초안]` 대본(클라라·마르타·루카 등)을 읽어 봤다면 유지할 것과 고칠 것을 적어 주세요.
>
> 답: 과학자가 처음부터 소녀의 감정에 대해 너무 자주 언급하고 있음.
>
> ```json
> "기쁨이란다. 네가 비로소 마음을 품고 세상에 태어난 날이지."
> ```
>
> 이 대사가 너무 갑자기 다정하게 느껴짐
>
> ```json
> "생일 축하해."
> ```
>
> 이렇게 직설적으로 말하는 게 아닌, 파티 준비같은 걸 미리 해놓고 신경 안쓴 척 하는 느낌으로

## 클라이언트 개발 관점 포인트
1. **파사드로 엔진 연결 지점 줄이기**: `GameSession`이 시뮬레이션·스토리·오프라인 기준 시각·스냅샷·저장 dirty 플래그를 묶어, Godot 쪽 `Main.cs`가 Core 여러 객체를 직접 만지지 않게 했다. `Tick` 도중 디스크 I/O를 하지 않고 `IsDirty`로 한 번 저장하는 구조.
2. **세이브 데이터의 견고성**: 단일 `SchemaVersion`, 문자열 enum·camelCase, 비유한값(NaN·Infinity) 정화, 대본이 바뀐 뒤 세이브를 복원할 때의 정합 규칙(없는 ID 폐기, 스텝 클램프, 소급 발동 방지)까지 설계·테스트했다.
3. **단일 권위 출처와 교차 검증**: 경제 수치는 `EconomyRules` 한 곳에 두고, JSON 대본을 불러올 때 `Validate`가 그 수치와 어긋나는지 검사한다. 데이터 주도 구조에서 데이터 오류를 로드 시점에 잡는 방식.
