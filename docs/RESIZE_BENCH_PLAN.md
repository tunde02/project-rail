# 뷰 전환 렌더링 방식 4종 정량 비교 측정 시스템 구축 계획서 (v2)

> 작성일: 2026-11-29 (v1 초안 → Claude Opus 5.5 교차 검토 및 오너 방향 반영)  
> 검토 보고서: `docs/ai-log/assets/resize-bench-review/review_report.md`

---

## 1. 핵심 원칙: "우리 게임에서 가장 중요한 지표가 뭔데?"

`DesktopRail`은 **하루 종일 바탕화면에 켜두는 방치형 오버레이**다.  
모호하거나 환경 잡음·오차가 큰 지표(예: 1초 샘플 `GPU Utilization %`, 엔진별 % 임의 합산, 모드마다 기준 시각이 어긋나는 `settle_ms`)는 모두 배제하고, 플레이어 체감과 직결되는 **3가지 질문 · 6개 핵심 숫자**로만 판정한다.

| 핵심 질문 | 최종 비교 지표 (저오차·직관적) | 측정 방식 | 왜 중요한가 |
|---|---|---|---|
| **① 평상시 켜둬도 PC가 안 무거운가?** *(최우선)* | **1. 총 CPU 소비 (`ms/s`, 앱 + `dwm.exe` 분리 및 합계)**<br>**2. GPU 작업 시간 (앱 `render_gpu_ms` 평균 + 가능 시 `GPU Running Time` 누적 차분)**<br>**3. Dedicated VRAM (`MB`)**<br>**4. 프레임 처리 시간 (`process_ms` + `present_ms`, ms/프레임)** | **Track B-1 (Idle)**<br>일반 바 60초 + 확장 뷰 60초<br>(탐침 OFF, 컷신 억제) | 방치형 게임의 본질. 1초 % 평균 대신 **시작·끝 누적 시간 차분**을 써서 오차를 없앤다. |
| **② 뷰를 바꿀 때 화면이 번쩍이지 않는가?** | **5. 전체 창 섬광 발생률 (`발생 / 논리 높이 변경 100회+`, 커짐·줄어듦 분리)** | **Track A (Flicker)**<br>고대비 단색 배경 위, 60Hz 고정, `full` 탐침, 약 400초 | 31회 표본으로는 0건과 1건(3%)을 구분 못 한다. 100회 이상 + 배경 통제로 신뢰도를 확보한다. |
| **③ 뷰를 바꿀 때 버벅이지 않는가?** | **6. 전환 스파이크 (`apply_ms` p95/max, 직후 3프레임 `post1~3_ms` p95/max)** | **Track B-2 (Cycle Perf)**<br>2초 순환 60초 (탐침 OFF, sysmon OFF) | `DwmFlush` 대기(최대 16ms)나 리사이즈 렉을 잡는다. |

> **배제한 지표와 이유**:
> - PDH `GPU Utilization %` (1초 샘플): `VIEW_RENDER_STUDY.md` 11절 합의대로 변동이 너무 크고, 현재 뷰포트 GPU 시간(0.4ms)이 잡음에 묻힌다.
> - `PresentMon` 필수화: `UpdateLayeredWindow`는 Present 호출이 아니므로 4모드 공통 지표가 될 수 없다(필요 시 참고용으로만 사용).
> - `settle_ms`: 모드별 커밋 시각 정의 차이에 민감하고 섬광률과 중복되므로 주 비교표에서 뺀다.
> - `--dev-anim`, 클릭 통과 오판률, `report.json`, 순서 교차: 아직 없는 기능을 위한 과잉 설계이므로 해당 모드 구현 단계로 미룬다.

---

## 2. 비교 대상 4종과 단계별 추진 전략

포트폴리오 및 실제 채택 판단을 위해 아래 4가지 방식을 비교한다. 현재 코드에는 1·2번만 구현되어 있고, 3·4번은 아직 없다(`game/Main.Window.cs:17`).

1. **기본 리사이즈** *(코드 옵션: `default`)*: Godot 기본 호출(`WindowSetSize` → `WindowSetPosition` 분리 호출, 다음 프레임 렌더링)
2. **합성 동기화 리사이즈** *(코드 옵션: `dwm-sync`)*: `DwmFlush`로 DWM 합성 직후까지 대기 → `SetWindowPos` 단일 호출 → `ForceDraw` 즉시 렌더링
3. **고정 크기 투명 창** *(코드 옵션: `fixed-canvas`)*: OS 창을 최대 확장 크기로 고정 + 투명 영역 동적 클릭 통과(`WS_EX_TRANSPARENT` 토글)
4. **비트맵 원자 교체(ULW)** *(코드 옵션: `ulw`)*: 오프스크린 렌더링 후 Win32 `UpdateLayeredWindow`로 크기·위치·비트맵·알파 클릭 통과를 한 번에 교체

비용이 큰 구현에 바로 들어가지 않고, **채택 확률이 가장 높은 "고정 크기 투명 창"을 먼저 구현·비교하는 3단계**로 진행한다.

| 단계 | 대상 | 목표 및 판단 기준 |
|---|---|---|
| **Phase A** *(선행)* | 측정 하네스 + 기존 2종 (**기본 리사이즈**, **합성 동기화 리사이즈**) | 공정한 측정 파이프라인 구축 및 기준선(Baseline) 수치 확정. |
| **Phase B** *(우선 구현·3종 비교)* | **고정 크기 투명 창** (+ 스르륵 애니메이션) | 채택 확률이 가장 높으므로 먼저 구현(영역 밖 레이어 스킵 최적화 여부 및 고정 높이를 `meta.json`에 명시). 정량 비교 트랙 A에서는 애니메이션 OFF로 **기본 리사이즈 · 합성 동기화 리사이즈 · 고정 크기 투명 창 3종**을 동일 조건 비교하고, 통과 시 스르륵 애니메이션을 적용한다. *(창 크기 고정 + `SetWindowRgn` 방식은 좌표 수정 비용으로 보류 중 — `VIEW_RENDER_STUDY.md:478`)* |
| **Phase C** *(선택·후속)* | **비트맵 원자 교체(ULW)** 마이크로벤치 스파이크 | Phase B의 3종 비교에서 고정 크기 투명 창의 상주 비용·클릭 통과에 문제가 있거나, 포트폴리오에 4종 비교 근거를 보강할 때 실행. 전체 통합 전 목표 크기(예: 3440×650)에서 30fps × 60초 동안 **`GetImage`(Readback) + premultiply + `UpdateLayeredWindow`** 단독 비용을 측정해 채택/조기 탈락을 판정한다. *(참고: `WindowStyles.cs:24`의 `SetLayeredWindowAttributes`와 충돌하므로 별도 테스트 창으로 검증)* |

---

## 3. 측정 시스템 구축 상세 (Phase A)

### 3-1. 게임 내 최소 확장 (`game/Main.Window.cs`, `Main.Perf.cs`, `PerfRecorder.cs`)
1. **잘못된 모드 조용한 폴백 차단**: `--dev-resize`에 알 수 없는 값이 들어오면 **합성 동기화 리사이즈**로 덮어쓰지 않고 오류 로그 후 비정상 종료(`ExitCode != 0`).
2. **출력 경로·라벨 외부 지정**: `--dev-perf-out=<폴더>`와 `--dev-perf-label=<트랙>` 추가. 러너가 파일을 추측하지 않도록 고정.
3. **강제 컷신 억제 확대**: `--dev-perf` 실행 중에는 순환 모드가 아니어도(Idle 측정 포함) 강제 컷신을 억제한다(`--dev-window-mode=idle` 신설 불필요).
4. **논리 높이 변경 분모 통일**: `PerfRecorder`에 `logical_bounds_changed`(보이는 영역 높이가 바뀐 전환) 및 전환 방향(`grow` / `shrink`)을 기록해 **고정 크기 투명 창**에서도 기존 모드와 동일한 분모(100회+)로 섬광률을 집계한다. (기존 2종에서는 `size_changed == logical_bounds_changed`임을 보고서에서 자동 검증.)
5. **모드 공통 `present_ms` 컬럼**: `_frames.csv`에 `present_ms` 추가(기존 2종·고정 크기 투명 창은 `0`, 비트맵 원자 교체 통과 시 `readback + convert + ulw` 합산).
6. **탐침 신뢰성 체크**: `_flicker.csv`에 전환별 실제 캡처 간격(평균·최대 ms)을 남겨, 화면 주기(60Hz = 16.7ms)를 넘긴 샘플이 있으면 경고 표시. 시작 시각(벽시계 epoch ms)을 `_summary.txt`에 기록해 외부 모니터와 워밍업 구간(초기 5초)을 일치시킨다.

### 3-2. 외부 OS 상주 비용 모니터 (`tools/perf_sysmon.ps1`)
Track B-1(Idle)에서만 실행한다. 1초 샘플링 평균 대신 **시작·끝 누적값 차분**을 주 지표로 삼아 오차와 모니터 자체 CPU 부하를 최소화한다.
- **대상 PID 고정**: 게임 PID(`Get-Process -Id`)와 `dwm.exe` PID.
- **수집 항목**:
  - **CPU (`ms/s`)**: 구간 시작·끝 `TotalProcessorTime` 차분 / 경과 초 (앱, `dwm.exe`, 합계).
  - **Dedicated VRAM (`MB`)**: `\GPU Process Memory(*pid_<id>*)\Dedicated Usage` (시작·끝 안정값).
  - **GPU Running Time (`ms/s`, 사전 확인 후 채택)**: Windows PDH `\GPU Engine(*pid_<id>*)\Running Time` 누적 차분을 엔진 종류별(3D / Copy 등)로 **합산하지 않고 분리 기록**. *(Phase A 착수 시 실제 PC에서 카운터 존재 여부·오차를 1분 확인하고, 불안정하면 주 표에서 제외한다.)*
- **환경 메타데이터 (`meta.json`)**: OS 버전, CPU/GPU 모델, 해상도, DPI 배율, 주사율(Hz), Git 커밋 해시, 배경 조건, 실행 시각.

### 3-3. 일괄 실행기 & 마크다운 보고서 (`tools/bench_resize.ps1`)
- 한 번의 실행으로 지정 모드의 3트랙을 순차 실행하고 `.checks/bench/<날짜시각>/`에 결과를 모은다.
  - **Track A (`flicker`)**: `--dev-window-mode=cycle --dev-cycle-seconds=2 --dev-flicker-probe --dev-probe-region=full --dev-motion=stopped --no-save --dev-perf-seconds=405` (논리 높이 변경 100회+, 뒤에 **고대비 단색 창** 배치 필수).
  - **Track B-1 (`idle`)**: 탐침 OFF + `perf_sysmon.ps1`. `--dev-motion=stopped --no-save`로 일반 바 65초 + 확장 뷰 65초(초기 5초 워밍업 제외).
  - **Track B-2 (`cycle-perf`)**: 탐침 OFF, sysmon OFF. 2초 순환 65초로 `apply_ms`·`post1~3_ms` 스파이크만 수집.
- 실행 시작 로그의 `resize=<모드>`가 요청한 모드와 일치하는지 자동 검증.
- PowerShell 집계로 `report.md` 1개만 생성(환경 메타 + 6개 핵심 지표 비교표 + 방향별 섬광률·Wilson 95% 신뢰구간 + 경고 항목).
- 반복 실행(`-Runs N`) 시 섬광 횟수는 **합산**, 연속 지표(`ms/s`, `apply_ms` 등)는 **중앙값** 사용.

---

## 4. 통제 조건 (모든 트랙 공통)
1. **모션·저장 고정**: 모든 트랙은 `--dev-motion=stopped --no-save`로 고정한다(주행 조건은 필요 시 별도 세트로 분리).
2. **주사율·배경 고정**: Track A는 **60Hz 고정** 및 게임 창 뒤 **고대비 단색 창(움직임 없음)** 조건에서 측정한다.
3. **관측자 효과 분리**: Track A의 CPU/GPU 수치는 성능 표에 절대 쓰지 않는다.

---

## 5. 교차 검토 지적 반영표 (`review_report.md` 기준)

| # | 심각도 | 지적 요지 | 처리 | 이유·반영 위치 |
|---|---|---|---|---|
| 1 | 높음 | 신규 모드 미구현 + 알 수 없는 `--dev-resize` 조용한 폴백 | **반영** | Phase A/B/C 단계 분리, 알 수 없는 모드 비정상 종료, 러너 로그 검증(2절, 3-1절, 3-3절) |
| 2 | 높음 | `ulw`와 `SetLayeredWindowAttributes` 충돌 + 통합 전 마이크로벤치 제안 | **반영** | Phase C(후속 선택)로 `ulw` 단독 마이크로벤치 스파이크 배치(2절) |
| 3 | 높음 | Track A 121초(31회) 표본 부족, 정수 중앙값 부적절, 방향 미분리 | **반영** | 논리 높이 변경 100회+(405초), 커짐/줄어듦 분리, 반복 시 합산 + Wilson 95% 구간(1절, 3-3절) |
| 4 | 높음 | 창 뒤 배경 미통제 | **반영** | Track A 고대비 단색 배경 창 필수 조건 + `meta.json` 기록(3-3절, 4절) |
| 5 | 중간 | `BitBlt` 비동기·주사율 편향 | **반영** | 60Hz 고정 + `_flicker.csv` 샘플 간격 기록·경고(3-1절, 4절) |
| 6 | 중간 | `ulw` 비용 분리(`present_ms`) 및 `commit_t` 보정 | **부분 반영** | `_frames.csv`에 `present_ms` 추가(3-1절). `settle_ms`를 주 지표에서 배제했으므로 `commit_t`는 `ulw`가 Phase C를 통과할 때만 도입 |
| 7 | 중간 | PDH `GPU %` 변동성·엔진 합산 오류·PresentMon 한계 | **반영** | `GPU %`·PresentMon 필수화 제거. 시작·끝 누적 차분(`TotalProcessorTime`, `GPU Running Time` 엔진별 분리)으로 교체(1절, 3-2절) |
| 8 | 중간 | `fixed-canvas` 구현 수준·B4 제외 사유 미명시 | **반영** | Phase B에 고정 크기 투명 창 최적화/높이 메타 기록 및 `SetWindowRgn` 보류 사유 명시(2절) |
| 9 | 중간 | `logical_bounds_changed` 정의 모호 및 기존 분모 일관성 | **반영** | "보이는 영역 높이 변경"으로 명확화, 기존 모드에서 `size_changed == logical_bounds_changed` 자동 검증(3-1절) |
| 10 | 중간 | `idle` 모드 불필요, 컷신 억제 누락, 확장 뷰 idle 누락 | **반영** | `idle` 신설 취소, `--dev-perf` 컷신 억제, Track B-1을 일반 바 60초 + 확장 뷰 60초로 구성(3-1절, 3-3절) |
| 11 | 중간 | 통제 2의 "또는" 모호함 | **반영** | `--dev-motion=stopped --no-save` 단일 고정(4절) |
| 12 | 중간 | 결과 경로 추측 및 앱 시계 vs 벽시계 불일치 | **반영** | `--dev-perf-out`/`--dev-perf-label` 및 벽시계 epoch ms 기록(3-1절) |
| 13 | 중간 | `ScreenStripProbe` × `ulw` 엣지 케이스 | **반영** | `ulw`가 Phase C 통과 시 정적 휘도 스모크 선행 검증 |
| 14 | 낮음 | `full` 영역 이미 하단 기준 고정 | **반영** | 별도 단계 제거, 필요 시 절대 Rect 1회 계산으로 단순화 |
| 15 | 낮음 | `--dev-anim` 선행 구현 과잉 | **반영** | 측정 시스템 계획에서 제거(1절) |
| 16 | 낮음 | 클릭 통과 단위 테스트 선행 과잉 | **반영** | `fixed-canvas` 구현 단계로 이관(1절) |
| 17 | 낮음 | `Get-Counter` 와일드카드·프로세스명 `#1` 문제 | **반영** | PID 고정 + 누적 차분으로 샘플링 부하 제거(3-2절) |
| 18 | 낮음 | Python 의존·`report.json`·순서 교차 과잉 | **반영** | PowerShell 단일 집계 + `report.md` 1개만 생성, `report.json`/순서 교차 제거(1절, 3-3절) |
