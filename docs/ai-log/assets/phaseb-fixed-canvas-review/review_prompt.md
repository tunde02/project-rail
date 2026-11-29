# 교차 검토 요청: Phase B 설계 계획서 (고정 크기 투명 창 + 동적 클릭 통과 + 스르륵 애니메이션)

- **검토 대상 문서**: `docs/PHASEB_FIXED_CANVAS_PLAN.md`
- **참고 기존 코드/문서** (필요한 경우에만 최대 5개까지 확인):
  - `game/Main.Layout.cs`
  - `game/Main.Input.cs`
  - `game/Main.Draw.cs`
  - `game/Main.ControlUi.cs`
  - `game/ExteriorView.cs`
- **규칙**:
  - 새 세션에서 시작한다.
  - 기존 코드나 계획서 파일은 수정하지 않는다(읽기 전용 검토). **단, 검토 보고서 파일 작성만 허용한다.**
  - 위 목록 밖의 파일은 근거가 꼭 필요할 때만 최대 5개까지 읽고, 읽은 파일 목록을 보고서 끝에 적는다.

## 검토 과제
`docs/PHASEB_FIXED_CANVAS_PLAN.md`의 설계를 실제 코드와 대조해 검토하고, 좌표 불일치·클리핑 누락·입력/팝업 버그·성능/DWM 부작용·더 나은 대안을 찾아 지적해 달라.

### 이번 작업 맞춤 점검 항목
1. **`Main.Position` + `_controlLayer.Offset` 좌표계 안전성**: 실제 `Main.Input.cs`, `Main.ControlUi.cs`, `PopupMenu`, `HoverTooltip` 코드 기준으로 `_canvasOffsetY` 적용 시 좌표가 어긋나거나 이중 적용될 지점이 어디인가?
2. **2D 클리핑 구현 방식**: `Main`(Node2D)의 `DrawFrame`에서 위쪽 투명 영역(`y < 0`)으로 삐져나가는 요소(`SkyLayerRenderer`, 증기 입자, 컷신 등)가 있는지 확인하고, 가장 안전하고 저비용인 클리핑 방법을 제안해 달라.
3. **30fps 동적 클릭 통과(`WS_EX_TRANSPARENT`) 리스크**: 마우스 폴링 기반 토글의 첫 클릭 씹힘·채터링 위험과, 이 프로젝트 구조에서 더 나은 대안이나 완화책이 있는지 검토해 달라.
4. **고정 높이 및 상태 전환 범위**: `Docked ↔ Expanded`만 고정하고 `Collapsed`/`Medium`은 `dwm-sync`를 유지하는 설계와, `fixedCanvasH = max(expandedH, cutsceneH)` 결정에 빠진 엣지 케이스(확장 높이 설정 변경, 컷신 종료, 다중 모니터/DPI 등)가 없는지 점검해 달라.

## 보고서 출력 형식 (필수)
- **검토 보고서는 반드시 파일로 작성한다**: `docs/ai-log/assets/phaseb-fixed-canvas-review/review_report.md`
- 보고서 본문 형식:
  - 지적마다 **번호 / 심각도(높음·중간·낮음) / 위치 / 근거(`경로:줄`) / 문제 / 제안**을 표 또는 항목으로 정리한다.
  - 마지막에 계획서의 핵심 결정에 대한 **동의/반대 한 줄 요약**과 **목록 밖에서 읽은 파일 목록**을 적는다.
  - 코드나 문서로 확인하지 못한 항목은 추측하지 말고 **`불확실`**로 표기한다.
- **채팅 응답에는 전체 보고서를 반복하지 말고**, 생성한 보고서 파일 경로와 심각도별 지적 건수·핵심 요점 3줄 이내만 짧게 돌려준다.
