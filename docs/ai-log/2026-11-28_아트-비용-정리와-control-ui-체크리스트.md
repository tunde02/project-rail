# 아트 에셋 명세·예상 비용 및 Control UI 전환 체크리스트

## 작업 범위
- 만든 것:
  - `docs/ART_AND_CONTROL_UI_PLAN.md`: 0구간 수직 슬라이스·본편 전체 도트 에셋 목록/규격/수량, 3방식(100% 외주·하이브리드·최소 예산) 예상 비용표, 남아 있는 즉시 그리기(`_Draw`) UI 13항목(`UI-01~UI-13`)의 Control 장면(`game/ui/*.tscn`) 전환 전수 체크리스트와 4단계 점진 전환 순서·DoD
  - `AGENTS.md` 문서 지도에 `docs/ART_AND_CONTROL_UI_PLAN.md` 및 신규 UI Control 장면 필수 규칙 등록
  - `docs/HANDOFF.md` 진행 상태·다음 할 일 갱신

## 의도
- V1·V2 구현 직후 오너가 "V1·V2를 Control 노드로 작성하지 않은 이유"를 질문했고, 기존 즉시 그리기 UI를 아트 투입 시점에 Control 노드로 전환할 때 AI가 누락하지 않도록 전수 체크리스트로 고정하라고 지시함.

## 방식
- Antigravity(Gemini 4 Neon Medium) 메인 세션이 `game/` 내 모든 `.cs`/`.tscn` 파일과 `story_ch0.json`·`codex_ch0.json` 실측 수치를 조사해 문서화. 코드 변경 없음.

## 지시문 — 원문
<details><summary>오너 지시 원문 (2026-11-28 02:45~02:46 KST)</summary>

- `02:45`: `지금 V1,V2 Control 노드로 작성하지 않은 이유가 뭐야?`
- `02:46`: `3번 작업에 포함하도록 해. 대신, Control 노드로 변환해야 하는 UI를 모두 체크리스트화 하여, AI가 까먹지 않고 이를 반드시 완수할 수 있도록 작성해.`

</details>

## 지시문 — 요지
- V1·V2의 Control 전환을 3번 작업(아트 정보·예상 비용 정리)에 통합하고, 전환 대상 UI 전수를 체크리스트로 관리해 AI가 누락하지 않도록 문서화.

## 결과
- `docs/ART_AND_CONTROL_UI_PLAN.md` 작성:
  - 0구간 수직 슬라이스 에셋 명세 및 외주/하이브리드/최소 예산 3방식 비용표
  - 이미 완료된 Control 장면 2종(`OfflineReportBadge.tscn`, `SoundPanel.tscn`), 2D 씬 유지 3종(`ExteriorView`/`SkyLayerRenderer`, `CelebrationStage`, `InteriorView` 단면 캔버스), 전환 대상 전수 **13항목(`UI-01~UI-13`)** 과 4단계 점진 전환 순서·완료 기준(DoD) 확정

## 사람의 판단
- V1·V2를 지금 당장 리팩터링하지 않고 3번 작업(아트·Control 전환 계획)에 묶되, AI가 잊어버리지 않도록 전수 체크리스트와 규칙으로 강제하도록 지시함.

## 클라이언트 개발 관점 포인트
1. **렌더링 경계 분리**: 2D 게임 월드(`ExteriorView`, `CelebrationStage`, `InteriorView` 단면)는 2D 스프라이트 교체로 유지하고, 그 위의 모든 HUD·알림·대화·컷신·5탭 UI(13항목)만 Godot Control 장면 + `Theme`(9-Slice)으로 분리해 에디터 편집성과 DPI 대응을 확보하는 로드맵을 확정함.
