# 교차 검토 요청: 뷰 전환 렌더링 방식 4종 정량 비교 측정 시스템 구축 계획서

- **검토 대상 문서**: `docs/RESIZE_BENCH_PLAN.md`
- **참고 기존 코드/문서** (필요한 경우에만 최대 5개까지 확인):
  - `game/Main.Perf.cs`
  - `game/PerfRecorder.cs`
  - `game/Main.Window.cs`
  - `src/DesktopRail.Windows/ScreenStripProbe.cs`
  - `docs/VIEW_RENDER_STUDY.md` (11절)
- **규칙**:
  - 새 세션에서 시작한다.
  - 기존 코드나 계획서 파일은 수정하지 않는다(읽기 전용 검토). **단, 검토 보고서 파일 작성만 허용한다.**
  - 위 목록 밖의 파일은 근거가 꼭 필요할 때만 최대 5개까지 읽고, 읽은 파일 목록을 보고서 끝에 적는다.

## 검토 과제
`docs/RESIZE_BENCH_PLAN.md`의 측정 시스템 구축 계획을 검토하고, 틀린 가정·빠진 파급·측정 편향·더 나은 대안·과잉 설계를 찾아 지적해 달라.

### 이번 작업 맞춤 점검 항목
1. **GPU 지표 신뢰성**: Windows PDH `\GPU Engine` 카운터만으로 `fixed-canvas`(투명 필레이트)와 `ulw`(GPU→CPU Readback)의 GPU 부하 차이를 공정하게 구분할 수 있는가? `PresentMon`(`GPU Busy`)을 필수로 넣어야 하는가?
2. **`ulw` 모드의 `PerfRecorder` 호환성**: `UpdateLayeredWindow` 경로에서는 `render_gpu_ms` 외에 Readback(`GetImage`) + `UpdateLayeredWindow` 호출 시간(ms)을 별도 컬럼으로 분리해야 공정한가?
3. **`ScreenStripProbe`와 `ulw`의 상호작용**: GDI `BitBlt(CAPTUREBLT)`가 `UpdateLayeredWindow` 기반 창에서도 DWM 합성 결과를 동일하게 캡처하는지, 놓치기 쉬운 엣지 케이스가 있는가?
4. **공정성 및 과잉 설계 여부**: 3트랙(`flicker` / `idle` / `cycle-perf`) × 4모드 구조가 1인 프로젝트/포트폴리오 측정 도구로서 적절한지, 단순화하거나 보강해야 할 지점이 있는가?

## 보고서 출력 형식 (필수)
- **검토 보고서는 반드시 파일로 작성한다**: `docs/ai-log/assets/resize-bench-review/review_report.md`
- 보고서 본문 형식:
  - 지적마다 **번호 / 심각도(높음·중간·낮음) / 위치 / 근거(`경로:줄`) / 문제 / 제안**을 표 또는 항목으로 정리한다.
  - 마지막에 계획서의 핵심 결정에 대한 **동의/반대 한 줄 요약**과 **목록 밖에서 읽은 파일 목록**을 적는다.
  - 코드나 문서로 확인하지 못한 항목은 추측하지 말고 **`불확실`**로 표기한다.
- **채팅 응답에는 전체 보고서를 반복하지 말고**, 생성한 보고서 파일 경로와 심각도별 지적 건수·핵심 요점 3줄 이내만 짧게 돌려준다.
