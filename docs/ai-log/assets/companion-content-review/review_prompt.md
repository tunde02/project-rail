# 교차 검토 지시문 — 장기 방치 동반자 콘텐츠 5종 설계 (`COMPANION_CONTENT_TECH.md`)

> 이 프롬프트는 다른 계열의 동급 모델(예: Claude Opus 5.5)에 새 세션으로 전달하는 읽기 전용 설계 교차 검토 지시문입니다(`docs/procedures/ai-handoff.md` B절).

---

아래 저장소의 신규 설계 문서(`docs/COMPANION_CONTENT_TECH.md`)에 대해 **구현 착수 전 독립 설계 교차 검토**를 수행해 주세요.

- 저장소: `c:\Users\JSH\Documents\Workspace\project-rail`
- 브랜치: `main`
- 모드: **읽기 전용 검토** (코드 수정·커밋 금지, 단 최종 검토 보고서 파일 1개만 지정 경로에 작성)

## 먼저 읽을 파일
1. `docs/COMPANION_CONTENT_TECH.md` (검토 대상 설계서 전문)

## 참고로 읽어도 되는 파일 (필요 시 최대 5개)
- `src/DesktopRail.Core/Snapshots.cs`
- `src/DesktopRail.Core/Story/GirlChatCatalog.cs`
- `game/BiomeTheme.cs`
- `game/AudioController.cs`
- `game/SkyLayerRenderer.cs`

> **읽기 제한**: 위 목록 밖 파일은 근거 확인이 꼭 필요할 때만 최대 5개까지 읽고, 읽은 파일 목록을 보고서 끝에 적어 주세요.

## 공통 점검 항목
- 기존 코드 구조(`SaveGameSnapshot`, `AudioController`, `SkyLayerRenderer`, `CodexTab`, `SoundPanel`, `ResourceTab`, `DialogueBubble`)와 충돌하거나 누락된 파급
- 과설계·불필요한 추상화 또는 반대로 빠진 핵심 경계 조건(오프라인/절전 복귀, 다중 창 상태, DPI/해상도, 0구간 서사 침해)
- 구현 단위 5개의 의존성 순서와 분할 적정성
- 빠진 테스트 전략

## 이번 설계 특화 점검 항목 (4가지)
1. **A-1 (시간대 틴트 & 희귀 날씨)의 시각·성능·서사 정합성**:
   - 기존 황혼 도트 에셋에 `Modulate` 틴트만 곱할 때 낮/아침 시간대 가독성·눈부심(휘도) 문제나 6층 배경 레이어 간 색 불일치 위험이 없는지.
   - `fixed-canvas` 모드 및 유휴 CPU/GPU 예산(현재 유휴 CPU ~0.13%)에서 빗줄기·반딧불이·유성우 파티클과 보조 빗소리 ASMR 레이어가 부담을 주지 않는지.
2. **A-2 (포모도로 & 일일 타자 리포트)의 경계 조건**:
   - PC 절전·잠금·오프라인 복귀(`SessionFrameGuard`) 중 포모도로 타이머가 어떻게 동작해야 하는지(자동 일시정지 vs 벽시계 경과로 만료).
   - 자정 롤오버와 저장/복원 시점, `--no-save` 모드, `Main.Persistence` 자동 저장 주기와의 상호작용.
3. **A-3 (자율 미니 잡담)과 기존 대화 UI(`DialogueBubble`·`GirlChatCatalog`)의 관계**:
   - `MiniChatterBubble.tscn`(클릭 투과·7초 자동 페이드)을 새로 만드는 것이 좋은지, 기존 UI·데이터(`girl_chat.json` vs `chatter_ch0.json`)와 통합/분리하는 더 나은 구조가 있는지.
   - `fixed-canvas` 클리핑 영역(일반 뷰 18% 높이)에서 열차 위 미니 말풍선이 상단 경계에 잘릴 위험은 없는지.
4. **B-5 (오르골 악보) & C-6 (희귀 풍경 엽서)의 경제·UI·세이브 파급**:
   - 남는 금화·톱니로 악보를 구매할 때 기존 0구간 경제(조율 톱니 150)를 실수로 써버려 감정 해금이 지연되는 함정(가드 조건 필요 여부: 예: 「기쁨」 해금 후 상점 개방).
   - `SaveGameSnapshot` 확장 시 `SchemaVersion` 정책(버전 유지 vs 상승, 구버전 실행 파일에서의 읽기 전용 안전 모드와의 관계).
   - `SoundPanel.tscn`·`CodexTab.tscn`·`ResourceTab.tscn`에 UI를 얹을 때 레이아웃 과밀 여부.

## 보고서 출력 형식 (파일 작성 필수)
- 최종 검토 보고서는 반드시 아래 경로에 **마크다운 파일로 저장**해 주세요:
  - `docs/ai-log/assets/companion-content-review/claude_review.md`
- 보고서 구성:
  1. **지적 목록**: 각 지적마다 `번호 | 심각도(높음/중간/낮음) | 대상 항목(A-1/A-2/A-3/B-5/C-6/공통) | 근거 | 문제 | 제안`
  2. **설계 결정별 의견**: 문서 5절의 열린 결정 4건 및 핵심 설계 구조에 대한 동의/반대/대안
  3. **구현 순서·범위 조정 의견**: 5단위 중 먼저 빼거나 합치면 좋은 것이 있는지
  4. **확인 못 한 항목('불확실') 및 목록 밖에서 읽은 파일 목록**
- 채팅 응답에는 핵심 요약(심각도별 건수, 높음 지적 요지)과 저장한 보고서 파일 경로만 짧게 돌려주세요.
