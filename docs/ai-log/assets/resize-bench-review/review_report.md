# 교차 검토 보고서: 뷰 전환 렌더링 방식 4종 정량 비교 측정 시스템 구축 계획서

- 검토 대상: `docs/RESIZE_BENCH_PLAN.md` (2026-11-29 초안)
- 검토자: Claude Code (Opus 5.5), 읽기 전용 검토. 코드·계획서는 수정하지 않았다.
- 검토일: 2026-11-29
- 표기: 코드·문서로 확인하지 못한 내용은 **불확실**로 적었다. Win32/DWM 동작 중 문서 지식에 기댄 부분은 실측 확인이 필요하다.

## 요약

계획의 뼈대(관측자 효과를 피하려고 탐침 트랙과 성능 트랙을 나누기, 환경 메타데이터, 자동 집계)는 맞다. 다만 다음 네 가지가 결론을 뒤집을 수 있다.

1. 비교 대상 4종 중 `fixed-canvas`·`ulw` 두 가지가 아직 코드에 없다. 게다가 알 수 없는 `--dev-resize` 값은 조용히 `b2-sync`로 바뀐다.
2. `ulw`는 현재 창 스타일 코드와 충돌한다(`SetLayeredWindowAttributes`를 이미 호출함).
3. 섬광 표본 수(121초에 크기 변경 약 31회)로는 1건과 0건을 구분할 수 없다.
4. 섬광 검출이 창 뒤 배경에 달려 있는데, 배경 통제가 없다.

## 지적 목록

| 번호 | 심각도 | 위치(계획서) | 근거 | 문제 | 제안 |
|---|---|---|---|---|---|
| 1 | 높음 | 1절, 4절 단계 3 (`-Modes legacy,b2-sync,fixed-canvas,ulw`) | `game/Main.Window.cs:17`, `game/Main.Window.cs:34-41` | `ResizeMode`는 `Legacy, B2, B2NoCopy, B2Force, B2Sync`뿐이고 `fixed-canvas`·`ulw`는 없다. 알 수 없는 값은 `_ => ResizeMode.B2Sync`로 **경고 없이** 바뀐다. 러너가 `--dev-resize=ulw`를 넘기면 b2-sync를 재고, 결과 파일 라벨도 `b2-sync`가 되어 집계가 깨지거나 엉뚱한 값이 섞인다. 계획서에는 두 모드의 구현 단계가 없어서, 실제로 가장 큰 작업(신규 모드 구현)이 범위 밖에 숨어 있다. | ① 알 수 없는 모드면 실패 처리(종료 코드 ≠ 0)한다. ② 계획을 "A. 하네스 + 기존 2모드(legacy·b2-sync)"와 "B. 신규 모드 구현 스파이크"로 나눈다. ③ 러너는 시작 로그의 `resize=` 값이 요청한 모드와 같은지 검사한다(`game/Main.Perf.cs:67`). |
| 2 | 높음 | 1절 4번 `ulw`, 6절 질문 2 | `src/DesktopRail.Windows/WindowStyles.cs:24-25` | 오버레이 스타일을 붙일 때 `SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA)`를 호출한다. Win32 문서상 이 함수를 부른 레이어드 창에서는 `WS_EX_LAYERED`를 뗐다 다시 붙이기 전까지 `UpdateLayeredWindow`가 실패한다(문서 지식, 이 프로젝트에서 실측하지 않음). 또 `SetClickThrough`가 스타일이 빠졌다고 보면 `ApplyOverlayStyle`을 다시 불러(`WindowStyles.cs:42-45`) ULW 상태를 깰 수 있다. Godot GL 스왑체인이 같은 HWND에 계속 Present하면 이중 비용이 생기거나 화면이 섞인다(**불확실**). 구현 방식에 따라 "무엇을 재는지"가 달라지는데, 계획서는 이를 정의하지 않는다. | ① `ulw`의 구현 정의(오프스크린 렌더 대상, 메인 창 스왑체인 처리, 스타일 재적용 경로 차단)를 측정 계획 앞에 적는다. ② **더 나은 대안**: 전체 통합 전에 마이크로벤치 스파이크를 먼저 돌린다. 목표 크기(예: 3440×650)에서 `GetImage`(readback) + premultiplied BGRA 변환 + `UpdateLayeredWindow`의 프레임당 시간을 30fps로 60초 잰다. 상주 비용 예산(예: 프레임당 수 ms)을 넘으면 `ulw`는 그 자리에서 탈락시킨다. 1인 프로젝트에서 가장 비용이 큰 모드를 싸게 걸러낸다. |
| 3 | 높음 | 4절 단계 3 Track A(121초), 단계 3 `-Runs` 중앙값 | `docs/VIEW_RENDER_STUDY.md:465-471`, `docs/VIEW_RENDER_STUDY.md:482`, `game/Main.Perf.cs:157-163` | 순환 4단계 중 크기(논리 높이)가 바뀌는 전환은 일반 바↔외부 뷰 2개뿐이라, 121초에 약 31회다. b2-sync는 이미 1/31이다. 0/31이 나와도 95% 상한은 약 9.7%(3/n 규칙)라서, b2-sync(≈3%)와 신규 모드를 통계적으로 구분할 수 없다. 기존 B4 기준 2("5% 초과")도 이 표본으로는 판정할 수 없다. 3회 반복의 "중앙값"은 0~2 같은 작은 정수 횟수에 쓰면 정보를 버린다. | ① Track A를 크기 변경 전환 **100회 이상**(약 400초)으로 늘린다. 연구 문서 6.4의 "전환 100회"와도 맞는다. ② 비율과 함께 Wilson 95% 구간을 보고한다. ③ 섬광 횟수는 반복 실행을 **합산**하고, 연속 지표(`apply_ms` 등)만 중앙값을 쓴다. ④ 커짐/줄어듦은 원인이 달라서(`docs/VIEW_RENDER_STUDY.md:453-454`) 방향별로 따로 센다. |
| 4 | 높음 | 5절 통제 조건(배경 항목 없음) | `docs/VIEW_RENDER_STUDY.md:453-454`, `src/DesktopRail.Windows/ScreenStripProbe.cs:77` | 섬광의 실체는 "창 뒤 화면이 비치는 1프레임"이고(흰 창 뒤에서 휘도 245~250), 탐침은 그 휘도 변화로 판정한다. 그래서 검출률이 **창 뒤 배경에 달려 있다**. 배경이 하늘과 비슷한 어두운 색이면 섬광을 놓치고, 배경에서 영상·시계 같은 움직임이 있으면 오탐한다. `fixed-canvas`·`ulw`는 투명 영역이 항상 배경을 보여 주므로 이 영향이 모드마다 다르게 들어온다. | Track A 동안 게임 창 뒤에 **고대비 단색 전체 화면 창**(예: 흰색 또는 마젠타, 움직임 없음)을 띄우는 통제 조건을 넣는다. 러너가 직접 띄우거나 확인 항목으로 둔다. `meta.json`에 배경 조건을 기록한다. |
| 5 | 중간 | 3절 ① 시각적 안정성, 4절 단계 2 `meta.json`(주사율) | `src/DesktopRail.Windows/ScreenStripProbe.cs:75-95`, `game/Main.Perf.cs:181`, `docs/VIEW_RENDER_STUDY.md:409`, `docs/VIEW_RENDER_STUDY.md:413` | 탐침은 `BitBlt`를 쉬지 않고 반복할 뿐 합성 프레임과 동기되지 않는다. `full` 영역(창 폭 × 확장 높이)은 BitBlt 한 번이 무겁고(`step`은 휘도 계산만 줄일 뿐 복사 크기는 그대로다), 문서상 주기도 약 16ms다. 60Hz에서 1프레임(16.7ms) 섬광은 놓칠 수 있고, 144Hz에서는 1프레임이 약 7ms라 더 자주 놓친다. 모드마다 섬광 길이가 다르면 검출률도 모드마다 달라진다. 주사율을 메타로 남기는 것만으로는 이 편향을 보정할 수 없다. | ① 전환마다 샘플 간격(평균·최대)을 `_flicker.csv`에 추가하고, 보고서에서 "샘플 간격 > 화면 주기"인 전환을 경고로 표시한다. ② 포트폴리오 수치는 60Hz 고정 환경에서 잰다. ③ 대안: DXGI Desktop Duplication(`AcquireNextFrame`)은 합성 프레임마다 결과와 시각을 주므로 프레임 단위로 빠짐없이 셀 수 있다(연구 문서 6.3 원안 `docs/VIEW_RENDER_STUDY.md:305`). 지금 수준에서 필수는 아니고, 신규 모드 결과가 0~1건으로 엇갈릴 때 검증용으로 쓴다. |
| 6 | 중간 | 6절 질문 2 (`ulw` 비용 분리) | `game/Main.Perf.cs:131-143`, `game/PerfRecorder.cs:65`, `game/PerfRecorder.cs:100-116` | **질문 2의 답: 분리해야 한다. 그리고 그것만으로는 부족하다.** `apply_ms`는 `ApplyState` 구간 시간이다. `ulw`의 실제 화면 반영(readback → 변환 → `UpdateLayeredWindow`)은 프레임 끝에 일어나므로 `apply_ms`가 실제보다 작게 나와 ulw에 유리해진다. 탐침 기준 시각 `t0 = NowMs() - applyMs`(`Main.Perf.cs:141`)도 실제 반영보다 1~2프레임 이르게 잡혀 `settle_ms`가 ulw에 불리해진다. readback은 전환 때만이 아니라 **매 프레임** 드는 비용이라 전환 CSV만으로는 상주 비용을 잡지 못한다. `render_gpu_ms`는 뷰포트 GPU 타임스탬프 시간이라 readback 대기와 CPU 변환을 포함하지 않을 것으로 본다(**불확실**: Godot Compatibility 구현 확인 안 함). | ① `_frames.csv`에 모드 공통 컬럼 `present_ms`를 추가한다(b2-sync·legacy는 0 또는 해당 없음, ulw는 `readback_ms + convert_ms + ulw_ms`). ulw는 세부 3컬럼도 함께 남긴다. ② `_transitions.csv`에 모드 공통 `commit_t`(화면에 반영하는 호출이 끝난 시각)를 추가해, 탐침 기준 시각과 `settle_ms`를 모두 이 시각 기준으로 계산한다. ③ premultiplied 변환을 C#에서 픽셀마다 돌리면 30fps × 수백만 픽셀이라 CPU가 크게 들 수 있다. 셰이더에서 premultiply한 결과를 읽어 오는 식으로 설계 단계에서 줄인다. |
| 7 | 중간 | 4절 단계 2 GPU 카운터, 6절 질문 1 | `docs/VIEW_RENDER_STUDY.md:415`, `docs/VIEW_RENDER_STUDY.md:296-297` | **질문 1의 답: PDH `Utilization Percentage`만으로는 공정하게 구분하기 어렵다. 그렇다고 PresentMon을 필수로 넣을 근거도 약하다.** ① 연구 문서 11절은 "GPU 사용률(%)은 변동이 커서 쓰지 않는다"고 이미 정했는데, 계획서는 이를 주 지표로 되살렸다. 결정과 충돌한다. 현재 뷰포트 GPU 시간이 프레임당 약 0.4ms(33ms 중 약 1%)라, 모드 간 차이가 1초 샘플 % 해상도와 잡음 안에 묻힌다. ② "3D/Copy 합산"은 엔진별 사용률을 더하는 것이라 의미가 불분명하다(작업 관리자는 엔진별 값 중 최댓값을 보여 주는 것으로 안다, **불확실**). ③ 두 모드의 비용은 서로 다른 곳에 나타난다. `fixed-canvas`는 주로 **dwm.exe 합성**에, `ulw`는 **앱 CPU(readback 정지 + 변환)와 dwm 업로드**에 나타난다. GPU % 한 축으로는 둘을 같은 저울에 올릴 수 없다. ④ PresentMon은 앱의 Present 호출을 추적한다. ULW는 Present가 아니라서 ulw 프레임을 잡지 못할 가능성이 높다(**불확실**, 실측 확인 필요). Godot GL 경로에서 `GPU Busy`가 나오는지도 확인하지 않았다(**불확실**). 그러면 4모드 공통 지표가 될 수 없다. | ① 주 지표는 **누적값 차분**으로 바꾼다. CPU는 측정 구간 시작·끝의 프로세스 누적 CPU 시간 차(`Get-Process`의 `TotalProcessorTime`), GPU는 `\GPU Engine(*)\Running Time` 누적 차(카운터 이름은 **불확실**, 확인 필요)를 엔진 종류별로 **따로** 보고한다(합산 금지). 1초 % 평균보다 정밀하고 구현도 단순하다. ② 앱과 dwm을 더한 "총 CPU ms/s"와 "총 GPU ms/s"를 공정 비교의 대표값으로 쓴다. ③ PresentMon은 선택으로 두고, legacy/b2-sync/fixed-canvas의 표시 경로(`PresentMode`) 확인용으로만 쓴다. ④ 가능하면 전력(외장 GPU면 `nvidia-smi` 보드 전력, 노트북이면 패키지 전력)을 보조 지표로 남긴다. 상주 비용 판단의 최종 근거로 가장 해석하기 쉽다. |
| 8 | 중간 | 1절 3번 `fixed-canvas` 정의 | `docs/VIEW_RENDER_STUDY.md:241-249`, `docs/VIEW_RENDER_STUDY.md:336`, `docs/VIEW_RENDER_STUDY.md:342` | `fixed-canvas`의 비용은 ① 띠 밖 층 건너뛰기·가위 사각형 같은 최적화(5.2절)를 넣었는지, ② region(B4)을 쓰는지, ③ 고정 높이 설정(40~60%)에 따라 크게 달라진다. 계획서 정의는 사실상 B3(고정 + 투명, region 없음)이라 DWM이 투명 영역 전체를 합성한다. 연구 문서의 1순위 권장안 B4(고정 + region)는 비교에서 빠졌는데, 이유가 적혀 있지 않다. 최적화 없는 B3를 재면 "고정 창은 비싸다"는 결론이 구현 수준 탓으로 나올 수 있다. | ① `fixed-canvas`의 구현 수준(최적화 적용 여부, region 사용 여부)과 고정 높이를 계획서에 명시하고 `meta.json`에 기록한다. ② B4를 넣지 않는다면 이유(보류 결정, `docs/VIEW_RENDER_STUDY.md:478`)를 1절에 한 줄 남긴다. |
| 9 | 중간 | 2절 부족 요소 3번, 4절 단계 1 `logical_bounds_changed` | `game/PerfRecorder.cs:104-110`, `game/PerfRecorder.cs:136-145`, `game/PerfRecorder.cs:182-184` | "분모가 0이 된다"는 진단은 일부만 맞다. `transitions`, `probed_transitions`, `transitions_with_flash`는 이미 크기 변화와 무관하게 센다. 0이 되는 것은 `_transitionResized`에 묶인 `flicker_resize_moving/stopped` 줄과 `resizes`뿐이다. 또 순환의 외부 뷰↔구역 상세 전환은 논리 높이도 바뀌지 않는다. "논리 전환 수(예: 31회)로 통일"이라는 표현이 무엇을 세는지 모호하다. | ① `logical_bounds_changed`를 "보이는 영역의 높이(또는 사각형)가 바뀐 전환"으로 정의하고, 섬광률 분모와 `_resizeProbedBy` 집계를 이 값 기준으로 바꾼다. `size_changed`는 OS 창 크기 그대로 둔다. ② 기존 B4 기준 2(`transitions_with_flash / resizes`)와 숫자가 이어지도록, 기존 모드에서는 두 분모가 같다는 것을 보고서에 검사 항목으로 넣는다. |
| 10 | 중간 | 4절 단계 1 Idle 모드, 단계 3 Track B-1 | `game/Main.Perf.cs:60`, `game/Main.cs:338` | `--dev-perf`만 주고 순환을 켜지 않으면 이미 idle 측정이 된다(`--dev-perf-seconds`로 자동 종료). 새 `idle` 창 모드는 필요 없다. 정작 빠진 것은 **강제 컷신 억제**다. 이 억제가 `_devWindowCycle`에만 묶여 있어서, idle 중에 컷신이 뜨면 창 상태가 바뀌어 상주 측정이 오염된다. 또 idle을 일반 바 상태만 재면, 창 크기·보이는 면적에 따라 비용이 달라지는 `ulw`와 상태와 무관하게 큰 `fixed-canvas`의 차이 중 절반만 보인다. | ① `idle` 모드 대신 컷신 억제 플래그(예: `--dev-suppress-cutscene`) 하나를 추가하거나, 억제 조건을 "dev-perf 측정 중"으로 넓힌다. ② Track B-1을 일반 바 60초 + 확장 외부 뷰 30~60초 두 구간으로 나눈다(같은 실행 안에서 한 번 전환해도 된다). |
| 11 | 중간 | 5절 통제 2 ("`--dev-motion=stopped` **또는** 동일 시드") | `game/PerfRecorder.cs:39-42`, `docs/VIEW_RENDER_STUDY.md:513` | 주행/정차는 섬광 결과에 영향을 주는 변수다(16절 주행 중 깜빡임 조사, `PerfRecorder`도 둘을 나눠 센다). "또는"으로 두면 모드마다 조건이 달라질 수 있다. `--no-save`는 시드가 아니라 저장 격리 옵션이다. | 모든 트랙을 `--dev-motion=stopped --no-save`로 고정한다. 주행 조건은 필요할 때 별도 세트로 잰다. |
| 12 | 중간 | 4절 단계 3 결과 저장, 단계 5 워밍업 제외 | `game/PerfRecorder.cs:55-58`, `game/Main.Perf.cs:96` | 결과는 `user://perf/perf_<초 단위 시각>_<모드>_*`에 쌓인다. 트랙명·실행 번호가 없어서 러너가 "가장 새 파일"을 추측해 옮겨야 하고, 같은 초에 시작하면 이름이 겹칠 수 있다. 앱의 `t_s`는 앱 내부 시계(`_clock`, 앱 시작 기준)이고 sysmon은 벽시계 기준이라, "처음 5초 제외"가 두 자료에서 서로 다른 구간을 자른다. | ① `--dev-perf-out=<폴더>`와 `--dev-perf-label=<트랙>` 옵션을 추가해 러너가 경로를 정한다. ② 앱이 측정 시작 시각(벽시계 epoch ms)을 `_summary.txt`나 별도 파일에 남기고, sysmon도 같은 기준으로 자른다. |
| 13 | 중간 | 6절 질문 3 (`ScreenStripProbe` × `ulw`) | `src/DesktopRail.Windows/ScreenStripProbe.cs:59`, `src/DesktopRail.Windows/ScreenStripProbe.cs:77`, `docs/VIEW_RENDER_STUDY.md:409`, `docs/VIEW_RENDER_STUDY.md:476` | **질문 3의 답: 원리상 같게 잡힐 것으로 보지만, 실측 확인이 필요하다(불확실).** DWM이 켜진 Windows 8 이후에는 화면 DC의 `BitBlt`가 DWM 합성 결과를 읽는다. ULW 창도 LWA 레이어드 창처럼 DWM이 합성하므로 캡처 대상이 된다. 이 프로젝트는 이미 LAYERED 창(`ex=0x8080098`)의 섬광을 이 방식으로 잡았다. 놓치기 쉬운 경우: ① 반영 시각이 어긋난다(6번). ② 투명 픽셀이 배경을 보여 배경에 따라 결과가 달라진다(4번). ③ premultiplied 알파를 잘못 만들면 가장자리 휘도가 달라져 '내용 변화'나 오탐으로 잡힌다. ④ 화면 캡처 자체가 DWM에 읽기 부하를 주어 합성 타이밍을 흔들 수 있다(Track A 분리가 필요한 또 다른 이유). ⑤ `SetWindowDisplayAffinity`는 코드에서 쓰지 않는다(grep 0건). ⑥ 다중 모니터·DPI 가상 화면 좌표에서의 캡처 좌표는 **불확실**하다. | ① ulw 구현 직후, 정적 상태에서 탐침 캡처와 Godot 렌더 결과(같은 영역)의 휘도 차가 문턱보다 충분히 작은지 확인하는 스모크를 하나 둔다. ② 큰 화면 정지 상태에서 Track A를 30초 돌려 섬광 0건·`baseline_diff`가 안정적인지 확인하는 "탐침 자체 검증"을 모든 모드에 먼저 돌린다. |
| 14 | 낮음 | 4절 단계 1 탐침 영역 절대 좌표 고정 | `game/Main.Perf.cs:170-181` | `full` 영역은 이미 "창 하단 기준, 높이 max(일반 바, 확장), 폭 = 창 폭"이다. 하단 기준이 같은 기존 모드에서는 사실상 고정되어 있다. 다만 `GetWindowRect`를 탐침을 켤 때 읽으므로, 창 폭·위치가 다른 신규 모드에서는 어긋날 수 있다. | 작업 영역과 설정 높이로 계산한 절대 사각형을 한 번 구해 모든 전환에 쓰도록 바꾸는 정도로 충분하다. 별도 단계로 둘 만한 일은 아니다. |
| 15 | 낮음 | 4절 단계 1 `--dev-anim=off\|on` | `game/Main.Perf.cs` 전체(관련 옵션 없음), grep 결과 0건 | 스르륵 애니메이션은 아직 없어서 지금은 항상 "off"다. 미리 만드는 것은 과잉이다. | 애니메이션을 구현하는 단계에서 함께 추가한다. 계획서에는 "애니메이션 구현 시 off 스위치 필수"라는 한 줄만 남긴다. |
| 16 | 낮음 | 4절 단계 4 클릭 통과 단위 테스트 | `src/DesktopRail.Windows/WindowStyles.cs:36-53`, `game/Main.DevShot.cs:308-388`(grep으로 위치만 확인) | 판정 대상인 `fixed-canvas`의 동적 클릭 통과 로직이 아직 없다. 기존 클릭 투과 토글과 DevShot 검증 경로가 있지만, 재사용할 수 있는 판정 함수가 Core에 있는지는 확인하지 않았다(**불확실**). 오판률·채터링 지표는 로직 설계가 정해져야 의미가 있다. | 단계 4를 `fixed-canvas` 구현 단계의 완료 조건으로 옮긴다. 측정 시스템 계획에서는 뺀다. |
| 17 | 낮음 | 4절 단계 2 `perf_sysmon.ps1` 구현 | `docs/VIEW_RENDER_STUDY.md:295-296` | `Get-Counter`에 `*pid_N*` 와일드카드를 매 샘플 넘기면 인스턴스 해석 비용이 크다(GPU Engine 인스턴스는 수백 개이고 생겼다 사라진다). `\Process(<이름>)`는 같은 이름 프로세스가 있으면 `#1` 접미사로 바뀐다. PowerShell 샘플러 자체도 CPU를 쓴다. | 시작 때 인스턴스 경로를 한 번 확정한다. 누적값 차분(7번)을 쓰면 샘플링은 처음·끝 두 번과 중간 진단용 저빈도로 줄일 수 있다. 프로세스는 이름 대신 PID로 고정한다(`Get-Process -Id`). |
| 18 | 낮음 | 4절 단계 5 `bench_report.py`, 단계 3 `-Runs` 순서 교차, `report.json` | (프로젝트 도구 언어 구성은 확인하지 않음, **불확실**) | 첫 결과가 나오기 전에 반복·순서 교차·JSON 원자료까지 갖추는 것은 1인 프로젝트에 비해 무겁다. 프로젝트가 C#/PowerShell 중심이면 Python 의존을 하나 더 들이는 것이다(**불확실**). | 1차는 `report.md` 하나만 만든다. 순서 교차와 `report.json`은 신규 모드 2종이 측정 가능해진 뒤에 붙인다. 집계를 PowerShell이나 C# 콘솔로 하면 의존이 줄어든다. |

## 점검 항목별 답

1. **GPU 지표 신뢰성**: PDH `Utilization Percentage`만으로는 부족하다. PresentMon 필수화는 반대한다(ulw를 잡지 못할 가능성, **불확실**). 대신 앱+dwm의 **누적 CPU 시간·GPU Running Time 차분**을 엔진별로 보고하고, 가능하면 전력을 보조로 쓴다(7번).
2. **`ulw`의 `PerfRecorder` 호환성**: 분리해야 한다. 매 프레임 `present_ms`(readback·변환·ULW)와, 모든 모드 공통의 전환 `commit_t` 기준 시각까지 넣어야 공정하다(6번).
3. **`ScreenStripProbe` × `ulw`**: 원리상 DWM 합성 결과로 같게 잡힐 것으로 보지만 **불확실**하다. 배경 의존, 반영 시각 어긋남, 알파 오류, 캡처 주기가 편향 원인이다(4·5·6·13번).
4. **공정성·과잉 설계**: 3트랙 분리는 맞다. 과잉인 것은 트랙 구조가 아니라 **아직 없는 모드를 위한 부속 기능**(`--dev-anim`, 단계 4, 순서 교차, `report.json`)이다. 반대로 부족한 것은 **섬광 표본 수, 배경 통제, ulw 비용 컬럼, 확장 상태 idle**이다. Track B-2에서는 sysmon을 빼도 된다(전환 비용은 앱 내부 지표로 충분하다).

## 핵심 결정에 대한 동의/반대 한 줄 요약

- 탐침 ON/OFF 트랙 분리(관측자 효과 분리): **동의**.
- `logical_bounds_changed`로 분모 통일: **조건부 동의**. "보이는 영역 높이 변화"로 정의하고 기존 분모와 이어지는지 검사해야 한다.
- Track A 121초로 섬광 비교: **반대**. 크기 변경 100회 이상과 신뢰구간이 필요하다.
- GPU를 PDH `Utilization Percentage`로 수집: **반대**. 누적값 차분 + 엔진별 분리를 쓴다.
- PresentMon 필수화: **반대**. 선택·보조로 둔다.
- `--dev-window-mode=idle` 신설: **반대**. 이미 가능하고, 컷신 억제 플래그만 필요하다.
- `ulw`를 4종 비교에 바로 포함: **반대**. 마이크로벤치 스파이크로 먼저 걸러낸다.
- 4모드 × 3트랙 구조 자체: **동의**. 단, 신규 모드 구현을 앞 단계로 분리한다.

## 심각도별 건수

- 높음 4건 (1~4)
- 중간 9건 (5~13)
- 낮음 5건 (14~18)

## 목록 밖에서 읽은 파일

- `src/DesktopRail.Windows/WindowStyles.cs` (1~60줄 읽음, 2·16번 근거)

grep으로 한 줄씩만 확인한 위치(파일 전체는 읽지 않음): `game/Main.cs:338`, `game/Main.DevShot.cs:308-388`, `src/DesktopRail.Windows/Native.cs`(API 선언 존재 여부), `run.cmd:22-23`.
