# Claude 교차 검토 — Phase 3E ③·④ + Phase 3D ②·③ + D5·D9·D10

- **검토일**: 2026-11-28
- **검토자**: Claude (Opus 5.5), 읽기 전용
- **범위**: `9dfc4a8..34d772a` (커밋 7개: `d463524`, `b1abeb7`, `ea95613`, `7a1700c`, `85757ad`, `15cc0d5`, `34d772a`)
- **기준 문서**: `AGENTS.md`, `docs/PHASE3E_TECH.md`(1·5·6절), `docs/PHASE3D_TECH.md`(3·4·7절), `docs/GDD.md`(4.4.5~4.4.11)
- **검증 상태**: 테스트·시뮬레이터는 다시 돌리지 않았다. 요청서의 PASS 상태(데이터 9/9, 시뮬레이션 259/259, 빌드 경고 0, `economy_sim.expected.txt` 일치)를 전제로 했다.

## 요약

높음은 없다. 가장 시급한 것은 중간 5건이다.

- 정차 중에는 선실 증설 예약을 취소할 수 없다(1번).
- 톱니 자동 판매 단가가 C#과 시뮬레이터에서 다르게 계산된다(2번).
- 저장이 실패하면 매 프레임 다시 시도한다(3번).
- GDD 4.4.5 운임식과 4.4.11 결과표가 현재 공식·시뮬레이터 출력과 어긋난다(4·5번).

## 지적 사항

| # | 심각도 | 위치 | 근거 | 문제 | 제안 |
|---|---|---|---|---|---|
| 1 | 중간 | `src/DesktopRail.Core/TrainSimulation.cs:456-457`, `game/InteriorView.cs:100-113` | 정차 중에는 UI와 `ToggleCabinQueue` 둘 다 `TryAddCabin`만 부른다. 도착 때 자원이 부족해 자동 증설이 실패하면 예약이 그대로 남는다(`TrainSimulation.cs:323-330`). | 정차 중에는 남은 예약을 취소할 수 없다. 정차 중 버튼은 예약 표시(★ 예약됨)도 보여 주지 않는다. 사용자는 예약을 잊고, 다음 역에서 톱니·금화가 조용히 빠져나간다. 자동 증설이 일어나도 알림이 없다. | 정차 중이고 예약이 있으면 예약 상태와 [취소]를 함께 보여 준다. 도착 때 자동 증설 결과(성공·자원 부족)를 이벤트나 토스트로 알린다. |
| 2 | 중간 | `src/DesktopRail.Core/TrainSimulation.cs:289`, `tools/economy_sim.py:572` | C#은 `GearSellPrice(구간 안 역 번호)`라 0구간(역 3개)은 배율 [1.0, 0.8, 1.2]만 돈다. 시뮬레이터는 `STATION_PRICE[(stops-1) % 6]`로 배율 6개를 다 돈다. 연료 매입가는 시뮬레이터도 `% SECTION_STATIONS`를 먼저 한다(`:440`). | 초과 톱니 자동 판매 단가가 C#과 시뮬레이터에서 1:1로 맞지 않는다. 평균 배율이 0구간 1.0 대 1.05, 역 4개 구간 0.975 대 1.05다. | 시뮬레이터를 `(stops-1) % SECTION_STATIONS[k] % 6`으로 맞추고 `expected.txt`를 다시 만든다. |
| 3 | 중간 | `game/Main.Persistence.cs:119-140`, `src/DesktopRail.Core/Persistence/AutosavePolicy.cs:24-36` | 저장 중 예외가 나면 `MarkSaved`가 호출되지 않고 dirty 상태도 남는다. 그러면 `ShouldSave`가 매 프레임 true다. | 디스크 가득 참, `File.Replace` 잠금 같은 실패가 계속되면 초당 약 60회 파일 쓰기와 `GD.PushError`가 반복된다. | 실패 시각을 기록해 재시도 간격(예: 5초에서 시작해 점점 늘림)을 둔다. 연속 실패는 배너 하나로 알린다. |
| 4 | 중간 | `docs/GDD.md:373, 386, 395, 398, 352` | `tools/economy_sim.expected.txt`는 평균 「기쁨」이 최저가 2.9h, 효율 2.6h(`:29`, `:65`)이고, 확인 지연 0분 행이 3.3h(17정차)다(`:89`). 0구간 시간당 구매는 11.4회다. | 4.4.11 표는 D10 이전 값이다(2.7/2.4, 2.8h(15), 8.2회). 4.4.9(`:326` 평균 2.8~2.9)와도 맞지 않는다. `:352`는 여전히 "30분분이 차면 출발"이라고 쓴다. | 4.4.11의 표 3개와 요약 줄을 현재 `expected.txt`로 다시 옮긴다. |
| 5 | 중간 | `docs/GDD.md:207, 211` | 코드의 운임은 `seats = BaseSeats × OutputFactor`이고, 승무원 배율은 `/D`가 붙은 구역 단위다(`src/DesktopRail.Core/TrainTypes.cs:31`). | GDD 운임식이 아직 "Σ칸(좌석 × (1 + 0.2 × 그 칸의 승무원…))"인 칸 단위 예전 식이다. 만족도 1.0~2.1 서술도 예전 모델 기준이다. | 4.4.5 공통식(구역 산출 = 기본값 × L × C × 승무원 배율)으로 다시 쓴다. |
| 6 | 낮음 | `src/DesktopRail.Windows/DesktopListener.cs:238-247`, `src/DesktopRail.Core/Persistence/SessionEndCoordinator.cs:94-99` | 리스너는 `SessionEnding`을 메인 큐에 먼저 넣고 그다음 콜백을 부르며, 콜백 안에서 신호를 Reset한다. | 그 사이 메인 스레드가 저장하고 Set하면 Reset이 이를 지운다. `_savedInCurrentRound = false`가 메인 스레드의 true를 덮어쓴다. 결과는 2초 대기 뒤 같은 JSON을 폴백으로 한 번 더 쓰는 것이다(데이터 유실은 없음). 이전 회차의 `SessionEndingCancelled`가 늦게 처리되면 새 회차를 닫는 경합도 있다. | 회차 번호(generation)를 두어 Set·Notify·Cancel을 회차별로 맞춘다. 또는 콜백을 큐에 넣기 전에 부른다. |
| 7 | 낮음 | `src/DesktopRail.Core/Snapshots.cs:287-294`, `game/ResourceView.cs:377` | `Sanitize`가 `StationArrivalSummary`를 다시 만들면서 `GearSoldCoins`를 빠뜨린다. | 불러온 뒤 `LastArrival.TotalCoins`가 줄어든다. ResourceView의 "직전 역 +N (운임 + 연료)" 내역도 톱니 판매분을 빠뜨려 합계가 맞지 않는다. | `GearSoldCoins`도 정리해서 넘기고, 내역에 "+ 톱니"를 추가한다. |
| 8 | 낮음 | `tests/DesktopRail.Core.Tests/*` | 검색 결과 아래 경우를 다루는 테스트가 없다. | 스냅샷 왕복(`SurplusGears`, `QueuedCabinZones`, `PendingOfflineCoins`, `GearSoldCoins`), 자원 부족으로 예약이 남는 경우, 예약 여러 개와 자원 부족(실행 순서가 `HashSet` 순서에 좌우됨), 선호 구역이 가득 찼을 때 추천 구역으로 넘어가는 경우, 저장 실패 뒤 재시도, 6번 경합. | 위 경우를 xUnit으로 고정한다. 예약 실행 순서는 `DefaultCrewZoneOrder`처럼 정해진 순서로 바꾼다. |
| 9 | 낮음 | `docs/PHASE3D_TECH.md` 4.4~4.6절, `game/Main.cs:219, 247` | 문서 내용과 실제 코드가 다르다. | ① `autoHoldOnEventStation: true`를 "반드시 넘긴다"고 썼지만 그 매개변수가 코드에 없다. ② 4.5절은 `hadReportableOffline` 프레임 비교를 지운다고 했지만 남아 있다. ③ 4.6절의 "대화 대기 역 표시"와 "닫기 = 받기"가 구현되지 않았다. ④ 22줄의 클릭 투과 설명이 현재 규칙(최소화 뷰만 투과)과 다르다. | 문서를 현재 구현에 맞추거나, 빠진 항목을 후속 작업으로 남긴다. |
| 10 | 낮음 | `docs/PHASE3E_TECH.md:234` | "확정 수치"에 효율 톱니(3·6·4·0)와 선실 톱니 기본 24가 적혀 있다. | D9 이후 값(효율 톱니 0, 선실 톱니 34)과 다르다. | 아래에 "D9·D10 이후 변경" 줄을 덧붙인다. |
| 11 | 낮음 | `src/DesktopRail.Core/EconomyRules.cs:57, 163, 222`, `src/DesktopRail.Core/TrainSimulation.cs:81`, `src/DesktopRail.Core/CrewRoster.cs:19`, `tools/economy_sim.py:46, 553`, `tests/DesktopRail.Core.Tests/TrainSimulationTests.cs:67`, `docs/GDD.md:299, 259, 325` | 주석·이름·서술이 예전 값을 쓴다. | "임시값", "톱니 10", "4×4=28정차", "2번째 160G", "연료실·공방만", "30분", 테스트 이름 `ThirtyMinutes`가 남아 있다. GDD는 첫 역 "약 10분"(실제 0.67 × 12 ≈ 8분), 첫 승무원 합류 "약 35분"과 "약 25~30분"이 서로 어긋난다. | 한 번에 정리한다. |
| 12 | 낮음 | `game/InteriorView.cs:538` 대 `:134-137` | 톱니가 1개 미만이면 판매 버튼은 비활성으로 그려진다. | 클릭 처리는 활성 여부를 보지 않아, 비활성 버튼을 눌러도 1개 미만의 톱니가 팔린다. | 클릭할 때도 `canSellGear`를 확인한다. |
| 13 | 낮음 | `game/Main.Persistence.cs:266-267`, `game/ui/OfflineReportBadge.cs:46-56` | 배지가 보이는 동안 `ShowReport`가 매 프레임 `Text`를 바꾸고 `ResetSize`를 부른다. | 매 프레임 문자열을 새로 만들고 레이아웃을 다시 계산한다. | 값이 바뀔 때만 갱신한다. |

## 확인하지 못한 항목(불확실)

- **불확실**: `NOACTIVATE` 창에서 Ctrl·Shift+클릭의 수정키가 `InputEventMouseButton`에 제대로 담기는지. 실기 확인이 필요하다.
- **불확실**: `LoadAndSettle`이나 `Story.RestoreSnapshot`이 예외를 던지면 어떻게 되는지. `game/Main.Persistence.cs:75`는 예외를 잡지 않으므로, 손상은 아니지만 의미가 맞지 않는 세이브라면 실행할 때마다 멈출 수 있다. `RestoreSnapshot`이 실제로 던지는지는 확인하지 못했다.
- `Cars`가 `Zones`로 바뀌었는데 SchemaVersion은 1 그대로다. 디스크 저장은 `85757ad`부터라 기존 세이브에는 영향이 없다고 보지만, 개발 중에 `Cars` 형식으로 만든 파일이 있다면 레벨이 1로 초기화된다.

## 맞는 것으로 확인한 것

- 오프라인 금화 정산식이 C#(`BaseCoinIncomePerMin`)과 시뮬레이터에서 1:1로 같다.
- 재출발 10분, 선실 톱니 34와 증가율 1.32, 효율 업그레이드 톱니 0, 승무원 비용 0이 C#·시뮬레이터·GDD에서 같다.
- 스냅샷을 복원할 때 예약·선실 상한·승무원 자리를 다시 점검한다.
- `UserDirSaveStore`는 lock으로 쓰기를 직렬화하고, `File.Replace`와 `File.Move`를 분기해 쓴다.

## 주요 구현 판단에 대한 의견

- **동의**: 구역 단위 `ZoneState`와 연속 분모 D·연속 하중. 경계에서 산출이 거꾸로 떨어지거나 연료 소비가 계단처럼 뛰는 문제를 막는다.
- **동의**: 효율 업그레이드는 금화만, 선실 증설은 금화와 톱니로 역할을 나눈 것. 톱니를 쓰는 곳이 분명해졌다.
- **동의**: 초과 톱니를 다음 역에서 자동 판매하는 것. 다만 판매가 역 번호를 시뮬레이터와 맞춰야 한다(2번).
- **조건부 동의**: 주행 중 선실 증설 예약. 정차 중 취소와 실행 결과 알림이 있어야 한다(1번).
- **동의**: 승무원 전원 무료와 선호 구역 자동 배치. 0구간 선호 구역(기관실·여관·공방)이 시뮬레이터의 추천 순서와 같아 경제 결과도 같다.
- **동의**: 오프라인 금화 50% 정산(D5 B안)과 재출발 10분.
- **동의**: 저장을 Core `SaveRepository`와 게임의 `UserDirSaveStore`로 나누고 `InMemorySaveStore`로 테스트하는 구조.
- **조건부 동의**: `SessionEndCoordinator`. 상태가 회차 하나라서 6번 경합이 생긴다. 회차 번호를 두는 쪽을 권한다.
- **동의**: 오프라인 정산 배지를 첫 Control 장면으로 만든 것. 실기 확인도 통과했다. 다만 매 프레임 갱신(13번)과 문서 계약과의 차이(9번)는 정리가 필요하다.
- **반대**: 저장 실패 시 재시도 간격이 없는 것(3번).
