"""DesktopRail: Clockwork 경제 시뮬레이터 (GDD 4.4절).

GDD 4.4.5~4.4.8의 공식을 1분 단위로 돌려, 감정 해금 시점(누적 실행 시간)이 4.4.9의
목표에 맞도록 감정별 요구치(핵심 사연 수, 감정 조율 장치 톱니)를 역산하고, 그 요구치로
키보드 사용량 시나리오와 구매 습관별 도달 시간·경제 상태를 검증한다.

    python tools/economy_sim.py            # 보정 후 결과 표 출력
    python tools/economy_sim.py --verbose  # 구간별 세부 지표도 출력
    python tools/economy_sim.py --autobuy  # 연료 자동 구매를 켠 경우
    python tools/economy_sim.py --stress   # 연료실을 미루는 구매 습관도 검증(연료 부족 정지 확인)
    python tools/economy_sim.py --idle-confirm=60  # 방치 사용자가 사연 대화를 확인하기까지 걸리는 시간(분)을 바꿔 본다
    python tools/economy_sim.py --companion  # 동반자 v2: 기상 조율기 하루 N회·포모도로 시간당 1회·조율기 재가동 주기(0구간 효율 빌드)

가정:
- 하루 ONLINE_HOURS 실행 후 나머지는 꺼 둔다(4.4.8 오프라인 정산 포함). 시간은 모두 "누적 실행 시간".
- 역에 도착하면 DWELL_MIN 동안 서 있다(생산은 계속). 스토리 대화가 있어도 정차를 늘리지 않는다(PHASE3E_TECH 3.1절).
- 사연은 단계를 확인(읽음)해야 다음 단계로 간다. 단계가 전달되면 confirm_min분(실행 시간) 뒤 확인하고,
  확인한 뒤 첫 도착에서 다음 단계가 온다. 그 전 도착은 경제 정산만 한다(3.6절). 방치 사용자는 IDLE_CONFIRM_MIN분,
  평균·적극 사용자와 가상 입력 패턴은 화면을 보고 있어 도착한 정차에서 바로 확인한다고 본다.
- 사연 k(k >= 2)는 (사연 k-1 마지막 단계를 확인한 정차 + 사연 길이 + 1) 이후, 정준 시작(2L(k-1) + 1) 이후 첫 도착에서
  시작한다(3.2절). 전조 1은 사연 1 확인 + L정차, 구간 중간 승무원 합류는 사연 ceil(n/2) 확인 다음 정류장(3.3절).
  한 도착에 핵심 대화는 하나(승무원 합류 > 전조 > 그 밖의 정류장 이벤트 > 사연 단계)이고 나머지는 다음 도착으로 미룬다(3.4절).
  앞서 띄운 핵심 대화를 확인하기 전에는 새 핵심 대화를 띄우지 않는다(D7). 그래서 핵심 대화는 확인 지연만큼 직렬로 진행된다.
- 구간 끝(조율 가능)은 마지막 사연의 마지막 단계를 확인한 때다.
- 구매 습관 두 가지: "최저가"(원하는 것 중 가장 싼 것을 살 때까지 모은다),
  "효율"(연료실은 소비를 못 따라갈 때만, 나머지는 기관실·여관·공방 중 가장 싼 것).
- 장식품은 살 업그레이드가 하나도 없을 때만 남는 금화로 가장 싼 것부터 산다.
- 연료 구매는 기본이 수동이라 사지 않는다. --autobuy면 탱크가 AUTO_BUY_BELOW 아래일 때 그 역 시세로 자동 구매한다.
- 연료가 바닥나면 선로 위에 멈추고, 최소 MIN_STALL_MIN분이 지나고 지금 속도로 RESTART_MIN분 달릴 연료가 차면 다시 출발한다.
- 탑승률은 역마다 다르고(OCC_PATTERN, 구간 평균 75%), 운임의 그룹 3 버프는 역 사이 구간의 평균을 쓴다.
- 마지막에 키보드 버프를 상수 대신 가상 입력 패턴(DAY_TEMPLATES)으로 분마다 바꿔 넣은 결과도 출력한다.

수치를 바꿀 때는 아래 상수만 고치고 다시 돌린다. 결과 표를 GDD 4.4.11에 옮긴다.
"""

import math
import random
import sys

# ---- 목표 (GDD 4.4.9, 2026-11-29 결정 1-A·2-A: 0구간 5분 정차 + 첫 감정 ~1.5시간) ----
TARGET_HOURS = [1.5, 10, 20, 34, 52, 74, 100]
EMOTIONS = ["기쁨", "호기심", "즐거움", "슬픔", "분노", "두려움", "사랑"]

# ---- 하루 사용 패턴 (GDD 4.4.8, 4.4.9) ----
ONLINE_HOURS = 6
OFFLINE_HOURS = 18
OFFLINE_RATE = 0.5  # 연료실·공방·여관(금화) 모두 버프 없는 기본 수입의 50% (D5 B안)
OFFLINE_MAX_HOURS = 12

# ---- 노선과 사연 (GDD 4.4.7) ----
BASE_STOP_MIN = 5  # 1레벨 속도로 거리 1.0을 가는 시간(분, 결정 2-A: 0구간 5분 정차)
FIRST_STOP_DIST = 0.80  # 오프닝 첫 역만 소폭 단축(약 4분)
SECTION_DIST = [1.0, 2.4, 3.0, 3.6, 4.2, 4.8, 5.4]  # 본편 7구간(결정 1-A: 0구간만 5분, 1~6구간은 7~9분 유지)
STORY_LEN = [3, 5, 5, 6, 6, 7, 8]  # 핵심 사연 하나의 정차 수
STORY_CYCLE = 2  # 사연 하나 뒤에 같은 길이의 일반 승객 정차가 이어진다
TRAILING_GENERAL_GAP = False  # 마지막 사연 뒤 일반 정차 대기 여부 (False: 마지막 사연 완료 즉시 조율, 0구간 정준 15정차)
LOCKED_STORIES = {0: 3}  # 0구간 확정(2026-11-29): 핵심 사연 3개 × 3정차(2·3정차 브람 만남·합류에 2정차 밀려 제때 읽으면 17정차)
LOCKED_TUNER = {0: 3500}  # 0구간 조율 톱니 고정(×100 정수 스케일)
SECTION_STATIONS = [3, 4, 4, 5, 5, 6, 6]  # 구간별 고유 역 수(총 33)
DWELL_MIN = 1
# 방치 사용자가 사연 단계가 전달된 뒤 그 대화를 확인하기까지의 실행 시간(분). 0이면 도착한 정차에서 바로 확인한다.
# 꺼 둔 시간(오프라인)에는 열차가 원래 움직이지 않으므로 지연도 실행 시간으로만 센다.
IDLE_CONFIRM_MIN = 30
for _arg in sys.argv:
    if _arg.startswith("--idle-confirm="):
        IDLE_CONFIRM_MIN = int(_arg.split("=", 1)[1])


class StoryProgress:
    """한 구간의 사연 진행(PHASE3E_TECH 3.1~3.4절). 정차 수와 따로 세고, 확인 시점을 기준으로 다음 단계·사연·이벤트를 정한다."""

    def __init__(self, count, length, first_crew):
        self.n, self.L = count, length
        self.done = 0  # 완료(마지막 단계 확인)한 사연 수
        self.step = 0  # 진행 중인 사연의 전달된 단계(0이면 진행 중인 사연 없음)
        self.confirmed = True
        self.confirm_at = 0
        self.confirmed_stop = []  # 사연별 마지막 단계를 확인한 정차 번호
        self.event_confirm = {}  # 이벤트 이름 -> [확인 시각, 확인 정차 번호(아직이면 None)]
        self.core_confirm_at = 0  # D7: 마지막으로 띄운 핵심 대화를 확인하는 시각. 그 전 도착에는 새 핵심 대화를 띄우지 않는다
        # 정류장 핵심 대화 이벤트: [등급(작을수록 먼저), 준비 조건, 승무원 합류 여부, 이름]
        mid = math.ceil(count / 2) - 1
        self.events = []
        if first_crew:
            # 0구간 첫 승무원: FIRST_CREW_MEET_STOP에서 만나고(등급 2, 그 밖의 정류장 이벤트),
            # 만남 대화를 확인한 다음 정류장에서 합류(등급 0, afterEventConfirmed)
            self.events.append([2, lambda st: st >= FIRST_CREW_MEET_STOP, False, "bram_meet"])
            self.events.append([0, lambda st: self.event_stop("bram_meet") is not None
                                and st >= self.event_stop("bram_meet") + 1, True, "bram_join"])
        self.events.append([0, lambda st: len(self.confirmed_stop) > mid and st >= self.confirmed_stop[mid] + 1, True, "crew_mid"])
        if count >= 2:
            self.events.append([1, lambda st: len(self.confirmed_stop) > 0 and st >= self.confirmed_stop[0] + self.L, False, "foreshadow_1"])

    def event_stop(self, name):
        rec = self.event_confirm.get(name)
        return rec[1] if rec else None

    @property
    def complete(self):
        return self.done >= self.n

    def tick(self, online, stops):
        """확인 지연이 지났으면 지금 단계·이벤트 대화를 확인한다. 확인 정차 번호는 마지막으로 도착한 정차."""
        for rec in self.event_confirm.values():
            if rec[1] is None and online >= rec[0]:
                rec[1] = stops
        if self.step and not self.confirmed and online >= self.confirm_at:
            self.confirmed = True
            if self.step >= self.L:
                self.done += 1
                self.step = 0
                self.confirmed_stop.append(stops)

    def arrive(self, online, stops, confirm_min):
        """도착 처리. 핵심 대화 하나만 띄우고, 승무원 합류면 True를 돌려준다.
        D7: 앞서 띄운 핵심 대화(사연 단계·정류장 이벤트)를 아직 확인하지 않았으면 이 도착은 일반 정차다."""
        if online < self.core_confirm_at:
            return False
        ready = [e for e in self.events if e[1](stops)]
        if ready:
            ev = min(ready, key=lambda e: e[0])
            self.events.remove(ev)
            self.event_confirm[ev[3]] = [online + confirm_min, None]
            self.core_confirm_at = online + confirm_min
            self.tick(online, stops)
            return ev[2]
        if self.step:
            if self.confirmed:
                self.step += 1
            else:
                return False
        elif not self.complete:
            j = self.done
            if stops < j * self.L * STORY_CYCLE + 1:
                return False
            if j > 0 and stops < self.confirmed_stop[j - 1] + self.L + 1:
                return False
            self.step = 1
        else:
            return False
        self.confirmed = False
        self.confirm_at = online + confirm_min
        self.core_confirm_at = self.confirm_at
        self.tick(online, stops)
        return False


def section_stops_needed(story_count, story_len):
    if TRAILING_GENERAL_GAP:
        return story_count * story_len * STORY_CYCLE
    return (story_count * STORY_CYCLE - 1) * story_len

# ---- 생산 (GDD 4.4.5, 정수 스케일: 연료 ×100 · 톱니 ×100 · 금화 ×1000) ----
FUEL_PER_MIN = 100  # 1레벨 연료실 = 1레벨 기관실의 빈 열차 소비량
FUEL_STEP = 0.15  # 연료실 배율 = 1 + 0.15(L-1)
LOAD_PER_CABIN = 0.04  # 기본 3선실(연료·여관·공방 각 1) 초과 선실당 연료 소비 +4% (임시값, ④에서 확정)
FUEL_PRICE = 5
TANK_HOURS = 2  # 동반자 v2 단위 ②: 탱크는 1레벨 소비 2시간분(이전 8시간). 조율기 연료 80% 비용이 중후반 주 소모원이 되게 한다
ENGINE_STEP = 0.05  # 기관실 속도 배율 = 1 + 0.05(L-1)
SEATS = 4
OCCUPANCY = 0.75
FARE = 2800  # 0구간 5분 정차 단축 비례 보정 ×1000 정수화
STOP_BONUS = 2500  # 거리 1.0당, 구간마다 x2 (×1000 정수화)
GEARS_PER_MIN = 28
STORE_HOURS = 3  # 공방 창고: 버프 없는 생산량의 3시간분(PHASE3E_TECH 6절, 목표 2~3시간분)
CREW_BONUS = 0.2
CREW_PER_CAR = 2
CREW_COST = 0  # 2026-11-28 오너 결정: 승무원 배치 전면 무료(합류 시 선호 구역 자동 배치)
CREW_COST_GROWTH = 1.6
FIRST_CREW_FREE = True
FIRST_CREW_STOP = 3  # 보정 모드(사연 없음)의 첫 승무원 합류 정차: 제때 읽으면 2정차 만남 → 3정차 합류
FIRST_CREW_MEET_STOP = 2  # 오너 결정(2026-11-27): 브람는 0구간 2번째 정류장에서 만나고, 만남을 읽은 다음 정류장에서 합류
CREW_ORDER = ["engine", "inn", "workshop", "fuel"]

# ---- 비용 (GDD 4.4.6, PHASE3E_TECH 6절 재보정) ----
COST_GROWTH = 1.22
ENGINE_COST_GROWTH = 1.42
UPGRADE_COIN = {"fuel": 12000, "engine": 30000, "inn": 15000, "workshop": 12000}
UPGRADE_GEAR = {"fuel": 0, "engine": 0, "inn": 0, "workshop": 0}  # 오너 결정(11-27): 효율 업그레이드는 금화만, 선실 증설은 금화+톱니
CABIN_GROWTH = 1.32
CABIN_BASE_GEAR = 2400  # 선실 증설 전용 톱니 비용(×100 정수화)
TUNER_HOURS_OF_GEARS = 0.5
ENGINE_CAP = lambda k: 7 + 3 * k  # 7 → 25
ZONE_CAP = lambda k: 15 + 3 * k  # 15 → 33
CABIN_CAP = lambda k: 5 + 5 * k  # 0구간 5 → 6구간 35
VISUAL_CARS = lambda z, c: 1 if z == "engine" else 1 + min(3, c // 5)
CREW_DIVISOR = lambda z, c: 1.0 if z == "engine" else 1.0 + (c - 1) / 5.0

# ---- 연료 시장 (GDD 4.4.6) ----
FUEL_BUY_PRICE = 20  # 연료 1당 기준 매입가(정수). 판매가(5)보다 높게 두어 사고팔기 차익을 막는다
STATION_PRICE = [1.0, 0.8, 1.2, 0.9, 1.3, 1.1]  # 구간 안 역 순서별 시세 배율
AUTO_BUY_BELOW = 0.25  # 자동 구매: 탱크가 이 비율 아래로 내려가면
AUTO_BUY_TO = 0.5  # 이 비율까지 채운다. 다음 업그레이드에 쓸 금화는 남긴다
AUTO_BUY = "--autobuy" in sys.argv  # 기본은 수동 구매(시뮬레이터에서는 사지 않음). 설정에서 켜는 경우를 따로 검증한다
RESTART_MIN = 10  # 연료가 바닥나 멈추면, 탱크에 지금 속도로 10분 달릴 연료가 찰 때 다시 출발한다(2026-11-28 오너 결정, 이전 30분)
MIN_STALL_MIN = 3  # 동반자 v2 단위 ②: 정지하면 연료가 차도 최소 3분은 서 있는다(정차 풍경·조율 기상 감상 시간)

# ---- 동반자 v2 단위 ② (--companion, COMPANION_V2_TECH 2.3·4절) ----
COMPANION = "--companion" in sys.argv
TUNER_UNLOCK_GEARS = 2000  # 첫 모듈(가랑비) 해금 톱니(×100 정수화). 「기쁨」 해금 뒤에만 쓴다
TUNER_MAINT_GEARS = 1000  # 가동마다 정비 톱니(×100 정수화)
TUNER_FUEL_RATIO = 0.80  # 가동 조건·즉시 비용: 탱크 용량의 80%. 남은 연료도 60초 예열 동안 모두 태우고 냉각 정차한다
TUNINGS_PER_DAY = (1, 2, 3)  # 비교할 하루 조율 횟수
POMODORO_EVERY_MIN = 60  # 실행 시간 1시간마다 25분 집중 1회 완료로 본다
POMODORO_MIN = 25
GEAR_SELL_BASE_PRICE = 20  # 톱니 1개당 기준 판매가(정수, 역 시세 배율 적용)

# ---- 역별 탑승률 (GDD 4.4.5) ----
# 구간 안 역 순서별 탑승률 배율. 구간 평균은 1.0(= 탑승률 75%)이고, 역마다 60~90%가 된다.
OCC_PATTERN = {3: [1.0, 0.8, 1.2], 4: [1.1, 0.8, 1.2, 0.9], 5: [1.0, 0.8, 1.2, 0.9, 1.1],
               6: [1.0, 0.8, 1.2, 0.9, 1.15, 0.95]}

# ---- 일반 승무원 (GDD 4.4.6) ----
GEN_CREW_BONUS = 0.05  # 칸마다 1명, 그 칸 산출 +5%. 장식품 상점에서 지금 구간 장식품과 같은 값에 산다

# ---- 장식품 (GDD 4.4.6 후반 소비처) ----
DECOR_PER_SECTION = 5  # 구간이 열릴 때마다 그 바이옴 장식품이 이만큼 상점에 추가된다
DECOR_COIN = [500000, 3000000, 10000000, 20000000, 40000000, 50000000, 90000000]  # 구간별 장식품 1개 가격(금화, ×1000 정수화)
DECOR_GEAR = [10000, 35000, 70000, 120000, 240000, 280000, 480000]  # 구간별 장식품 1개 가격(톱니, ×100 정수화)

# ---- 가상 입력 패턴 (GDD 4.4.5·PHASE3E_TECH 4절: 무작위 1/4 분배, 게이지당 40타, 공용 유지 5초+3초) ----
CAP_STROKES = (40, 40, 40, 40)  # 게이지별 상한까지 필요한 입력 수 (D6)
BUFF_MAX = 0.5
HOLD_SEC = 5.0  # 어느 키든 마지막 입력 뒤 5초 동안 네 게이지 공용 유지 (A2)
FADE_SEC = 3.0  # 이어서 3초에 걸쳐 0으로 선형 감소
# 활동: (타자 구간 평균 길이(분), 타자 중 분당 타수, 쉼 평균 길이(분))
ACTIVITIES = {
    "코딩": (3, 120, 4),  # 짧게 치고 오래 생각한다
    "문서": (6, 180, 2.5),  # 길게 이어 친다
    "웹": (1, 30, 6),  # 검색어·스크롤 키 정도
    "회의": (0, 0, 0),  # 회의·읽기·자리 비움: 입력 없음
}
DAY_TEMPLATES = {  # 하루 실행 시간 중 활동 비중. 30~90분 덩어리로 섞는다
    "개발자": {"코딩": 0.5, "웹": 0.2, "문서": 0.1, "회의": 0.2},
    "사무직": {"문서": 0.45, "웹": 0.25, "회의": 0.3},
    "가벼운 사용": {"웹": 0.5, "회의": 0.5},
}


def _gauge_level_at(level, idle):
    if idle <= HOLD_SEC:
        return level
    if idle >= HOLD_SEC + FADE_SEC:
        return 0.0
    return level * (1.0 - (idle - HOLD_SEC) / FADE_SEC)


def _gauge_integral(level, idle_start, dt):
    """마지막 입력 시점 게이지(level)와 구간 시작 경과시간(idle_start)에 대해 dt초 동안의 게이지 면적."""
    if level <= 0.0 or dt <= 0.0:
        return 0.0
    t0, t1 = idle_start, idle_start + dt
    area = 0.0
    a0, a1 = max(t0, 0.0), min(t1, HOLD_SEC)
    if a1 > a0:
        area += level * (a1 - a0)
    b0, b1 = max(t0, HOLD_SEC), min(t1, HOLD_SEC + FADE_SEC)
    if b1 > b0:
        v0 = level * (1.0 - (b0 - HOLD_SEC) / FADE_SEC)
        v1 = level * (1.0 - (b1 - HOLD_SEC) / FADE_SEC)
        area += 0.5 * (v0 + v1) * (b1 - b0)
    return area


class InputPattern:
    """하루마다 다른 가상 입력 기록을 만들고, 실제 BuffSet(무작위 1/4·40타·공용 유지 5초+3초)을 분 내 초 단위로 적분해 분당 평균 버프를 돌려준다."""

    def __init__(self, name):
        self.name = name
        self.days = {}

    def day(self, n):
        if n not in self.days:
            rng = random.Random(f"{self.name}-{n}")
            acts, weights = zip(*DAY_TEMPLATES[self.name].items())
            strokes = []
            while len(strokes) < ONLINE_HOURS * 60:
                bout, kpm, pause = ACTIVITIES[rng.choices(acts, weights)[0]]
                end = len(strokes) + rng.randint(30, 90)
                typing = rng.random() < bout / (bout + pause) if bout else False
                while len(strokes) < end:
                    if typing:
                        strokes.append(int(round(kpm * rng.uniform(0.6, 1.4))))
                    else:
                        strokes.append(0)
                    if bout and rng.random() < 1 / (bout if typing else pause):
                        typing = not typing
            lvl, last, t_min, out = [0.0] * 4, -1e9, 0.0, []
            for cnt in strokes[:ONLINE_HOURS * 60]:
                t_end = t_min + 60.0
                if cnt <= 0:
                    areas = [_gauge_integral(lvl[g], t_min - last, 60.0) for g in range(4)]
                else:
                    step = 60.0 / cnt
                    cur_t = t_min
                    areas = [0.0] * 4
                    for i in range(cnt):
                        st = t_min + (i + rng.uniform(0.15, 0.85)) * step
                        idle_cur = cur_t - last
                        dt = st - cur_t
                        idle_st = st - last
                        for g in range(4):
                            if lvl[g] > 0.0:
                                areas[g] += _gauge_integral(lvl[g], idle_cur, dt)
                                lvl[g] = _gauge_level_at(lvl[g], idle_st)
                        picked = rng.randrange(4)
                        lvl[picked] = min(1.0, lvl[picked] + 1.0 / CAP_STROKES[picked])
                        last = st
                        cur_t = st
                    idle_cur = cur_t - last
                    dt_rem = t_end - cur_t
                    for g in range(4):
                        if lvl[g] > 0.0:
                            areas[g] += _gauge_integral(lvl[g], idle_cur, dt_rem)
                out.append(tuple(1.0 + BUFF_MAX * (areas[g] / 60.0) for g in range(4)))
                t_min = t_end
            self.days[n] = out
        return self.days[n]

    def __call__(self, online):
        return self.day((online - 1) // (ONLINE_HOURS * 60))[(online - 1) % (ONLINE_HOURS * 60)]

    def mean(self, days=30):
        rows = [b for n in range(days) for b in self.day(n)]
        return tuple(sum(r[g] for r in rows) / len(rows) for g in range(4))


# ---- 시나리오 (그룹 1, 2, 3, 4) ----
# 평균 사용자 버프는 무작위 1/4·게이지당 40타·공용 유지(5초+3초) 기준 개발자(×1.11)·사무직(×1.15)의 중간값
SCENARIOS = {"방치": (1.0, 1.0, 1.0, 1.0), "평균": (1.13, 1.13, 1.13, 1.13), "적극": (1.5, 1.5, 1.5, 1.5)}
POLICIES = ["최저가", "효율"] + (["연료 미룸"] if "--stress" in sys.argv else [])  # 연료 미룸: 연료실은 살 것이 그것뿐일 때만
CALIBRATE_ON = ("평균", "최저가")
ZONES = ["fuel", "engine", "inn", "workshop"]
EPS = 1e-9


def mult(level):
    """여관·공방 배율: (1 + 0.25(L-1)) x 1.5^floor(L/5)"""
    return (1 + 0.25 * (level - 1)) * 1.5 ** (level // 5)


def fuel_mult(level):
    return 1 + FUEL_STEP * (level - 1)


class Train:
    def __init__(self, buffs, policy):
        self.b = dict(zip(ZONES, buffs(1) if callable(buffs) else buffs))
        self.policy = policy
        self.level = {z: 1 for z in ZONES}
        self.cabins = {z: 1 for z in ZONES}  # 기관실은 항상 1
        self.crew = {z: 0 for z in ZONES}  # 구역당 사연 승무원 수
        self.gcrew = {z: 0 for z in ZONES}  # 구역당 일반 승무원 수
        self.inn_acc = self.inn_n = 0.0  # 이번 역 구간의 여관 버프 누적(운임은 구간 평균을 쓴다)
        self.crew_total = self.crew_pending = 0
        self.coins = self.gears = 0.0
        self.tank = FUEL_PER_MIN * 60 * TANK_HOURS
        self.surplus = self.surplus_gears = self.dist = 0.0
        self.purchases = 0
        self.section = 0
        self.decor = [0] * 7  # 구간별로 산 장식품 수
        self.stalled = False
        self.stall_count = 0
        self.stall_min = 0  # 이번 정지가 이어진 분
        self.gen_crew = 0
        self.decor_coins = self.fuel_bought = self.fuel_spent = 0.0

    def crew_mult(self, z):
        return 1.0 + (CREW_BONUS * self.crew[z] + GEN_CREW_BONUS * self.gcrew[z]) / CREW_DIVISOR(z, self.cabins[z])

    def zone_sum(self, z, f):
        return f(self.level[z]) * self.cabins[z] * self.crew_mult(z)

    def fuel_prod(self, buff=True):
        return FUEL_PER_MIN * self.zone_sum("fuel", fuel_mult) * (self.b["fuel"] if buff else 1)

    def speed(self, level=None):
        l = level or self.level["engine"]
        return (1 + ENGINE_STEP * (l - 1)) * self.crew_mult("engine") * self.b["engine"]

    def load(self):
        extra = sum(self.cabins[z] for z in ZONES if z != "engine") - 3
        return 1 + LOAD_PER_CABIN * max(0, extra)

    def burn(self, v):
        return FUEL_PER_MIN * v * self.load()

    def gear_rate(self, buff=True):
        return GEARS_PER_MIN * self.zone_sum("workshop", mult) * (self.b["workshop"] if buff else 1)

    def store_cap(self):
        return self.gear_rate(buff=False) * 60 * STORE_HOURS

    def tank_cap(self):
        return FUEL_PER_MIN * 60 * TANK_HOURS * self.load()

    def fare(self, d, station=0):
        seats = self.zone_sum("inn", lambda l: SEATS * mult(l))
        pattern = OCC_PATTERN[SECTION_STATIONS[self.section]]
        occ = OCCUPANCY * pattern[station % len(pattern)]
        inn = self.inn_acc / self.inn_n if self.inn_n else self.b["inn"]
        return seats * occ * d * FARE * inn + STOP_BONUS * d * 2 ** self.section

    def options(self, reserve_gears):
        if self.policy == "연료 미룸":  # 최저가 구매와 같되 연료실은 다른 살 것이 없을 때만 산다
            self.policy = "최저가"
            out = self.options(reserve_gears)
            self.policy = "연료 미룸"
            return [o for o in out if o[2] != "fuel"] or out
        out = []
        need_fuel = self.fuel_prod() < self.burn(self.speed()) * 1.2
        for z in ZONES:
            if self.policy == "효율" and z == "fuel" and not need_fuel:
                continue
            if z == "engine":
                l = self.level[z]
                if l < ENGINE_CAP(self.section):
                    f = ENGINE_COST_GROWTH ** (l - 1)
                    out.append((UPGRADE_COIN[z] * f, UPGRADE_GEAR[z] * f, z, 0))
                continue
            l = self.level[z]
            if l < ZONE_CAP(self.section):
                f = COST_GROWTH ** (l - 1)
                out.append((UPGRADE_COIN[z] * f, UPGRADE_GEAR[z] * f, z, 0))
            c = self.cabins[z]
            if c < CABIN_CAP(self.section):
                f = CABIN_GROWTH ** (c - 1)
                out.append((UPGRADE_COIN[z] * 2.0 * f, CABIN_BASE_GEAR * f, z, -1))
        if reserve_gears:
            out = [o for o in out if o[1] == 0]
        if self.policy == "효율":
            rank = {"fuel": 0 if need_fuel else 3, "engine": 1, "inn": 1, "workshop": 1}
            return sorted(out, key=lambda o: (rank[o[2]], o[0], o[1], o[3]))
        return sorted(out, key=lambda o: (o[0], o[1], o[2], o[3]))

    def place_crew(self):
        while self.crew_pending:
            cost = 0.0 if (FIRST_CREW_FREE and self.crew_total == 0) else CREW_COST * CREW_COST_GROWTH ** self.crew_total
            open_zones = [z for z in CREW_ORDER if self.crew[z] < CREW_PER_CAR * VISUAL_CARS(z, self.cabins[z])]
            if not open_zones or self.coins < cost:
                return
            z = min(open_zones, key=lambda y: (self.crew[y], CREW_ORDER.index(y)))  # 구역 간 고르게
            self.crew[z] += 1
            self.coins -= cost
            self.crew_total += 1
            self.crew_pending -= 1

    def buy_fuel(self, station):
        """자동 구매: 탱크가 AUTO_BUY_BELOW 아래면 AUTO_BUY_TO까지, 가장 원하는 업그레이드 비용은 남기고 산다."""
        cap = self.tank_cap()
        if not AUTO_BUY or self.tank >= cap * AUTO_BUY_BELOW:
            return
        price = FUEL_BUY_PRICE * STATION_PRICE[(station % SECTION_STATIONS[self.section]) % len(STATION_PRICE)]
        opts = self.options(False)
        spare = self.coins - (opts[0][0] if opts else 0)
        amount = min(cap * AUTO_BUY_TO - self.tank, max(0.0, spare) / price)
        if amount > 0:
            self.tank += amount
            self.coins -= amount * price
            self.fuel_bought += amount
            self.fuel_spent += amount * price

    def gen_crew_slot(self):
        """일반 승무원 자리가 남은 구역 하나(기관실 → 여관 → 공방 → 연료실 순)."""
        for z in CREW_ORDER:
            if self.gcrew[z] < VISUAL_CARS(z, self.cabins[z]):
                return z
        return None

    def buy_decor(self):
        """살 업그레이드가 하나도 없을 때(구간 상한에 막혔을 때) 남는 금화로 장식품·일반 승무원을 산다. 가장 싼 것부터."""
        while True:
            items = [(DECOR_COIN[k], DECOR_GEAR[k], k) for k in range(self.section + 1) if self.decor[k] < DECOR_PER_SECTION]
            slot = self.gen_crew_slot()
            if slot:
                items.append((DECOR_COIN[self.section], DECOR_GEAR[self.section], -1))
            if not items:
                return
            c, g, k = min(items)
            if c > self.coins or g > self.gears:
                return
            self.coins -= c
            self.gears -= g
            self.decor_coins += c
            if k == -1:
                self.gcrew[slot] += 1
                self.gen_crew += 1
            else:
                self.decor[k] += 1

    def shop(self, reserve_gears, docked=False):
        self.place_crew()
        while True:
            opts = self.options(reserve_gears)
            if not opts:
                if not reserve_gears:  # 감정 조율 장치에 넣을 톱니를 모으는 중에는 장식품을 사지 않는다
                    self.buy_decor()
                return
            c, g, z, kind = opts[0]
            if kind == -1 and not docked:
                return  # 5.3절: 선실 증설은 정차 중에만. 달리는 중이면 다른 것을 사지 않고 금화를 남겨 둔다
            if c > self.coins or g > self.gears:
                return  # 가장 원하는 것을 살 때까지 모은다
            self.coins -= c
            self.gears -= g
            if kind == -1:
                self.cabins[z] += 1
            else:
                self.level[z] += 1
            self.purchases += 1


def pomodoro_reward(blocks):
    """포모도로 5분 단위 점진 보상(COMPANION_V2_TECH 4절): (금화 분 수, 탱크 비율)."""
    b = max(0, min(10, blocks))
    if b <= 5:
        return 0.375 * b * (b + 3), 0.00625 * b * (b + 3)
    return 15 + (b - 5) * 3, 0.25 + (b - 5) * 0.05


def run(buffs, policy, stories=None, tuner=None, confirm_min=0, companion=None, limit_min=400 * 60, hold_section=False, stats=None):
    """stories가 없으면 목표 시간에 강제로 해금하며 기록만 한다(보정 모드).
    confirm_min은 사연 단계가 전달된 뒤 확인까지의 실행 시간(분). 열차는 기다리지 않고 사연 진행만 늦어진다.
    companion: None이면 동반자 v2 활동 없음. {"tunings": 하루 조율 횟수, "pomodoro": bool}이면 「기쁨」 해금 뒤 조율기를
    하루 실행 시간에 고르게 나눠 가동하고(조건이 맞을 때까지 미룸), 포모도로는 0구간부터 실행 1시간마다 1회 보상을 받는다.
    hold_section이면 감정을 해금하지 않고 0구간에 머문다(재가동 주기 측정). stats에 정지·조율·포모도로 집계를 넣는다."""
    t = Train(buffs, policy)
    st = stats if stats is not None else {}
    st.update({"stall_starts": [], "stall_minutes": 0, "tunings": 0, "tuner_gears": 0.0, "tuner_fuel": 0.0,
               "tuner_stall_minutes": 0, "pomodoro_coins": 0.0, "pomodoro_fuel": 0.0, "pomodoros": 0, "online": 0,
               "refill_min": None, "fuel_ratio": None})
    last_tune = None
    tuner_unlocked = False
    tuner_stalled = False
    tuner_done_today = 0
    k = stops = minute = online = dwell = 0
    first = True
    rec = []
    story = StoryProgress(stories[0], STORY_LEN[0], first_crew=True) if stories is not None else None

    def new_sec():
        return {"purchases": 0, "income": 0.0, "fuel_income": 0.0, "minutes": 0, "intervals": [],
                "last": online, "start": online, "engine_capped": None, "capped": 0, "gear_wait": 0,
                "decor": sum(t.decor), "decor_coins": t.decor_coins, "fuel_bought": t.fuel_bought,
                "stalled": 0, "stall_count": t.stall_count}

    sec = new_sec()
    def base_coin_per_min():
        dist = SECTION_DIST[k]
        base_speed = (1 + ENGINE_STEP * (t.level["engine"] - 1)) * t.crew_mult("engine")
        base_fare = SEATS * t.zone_sum("inn", mult) * OCCUPANCY * dist * FARE + STOP_BONUS * dist * (2 ** k)
        base_cycle = (dist * BASE_STOP_MIN) / base_speed + DWELL_MIN
        return base_fare / base_cycle

    while k < len(TARGET_HOURS) and online < limit_min:
        minute += 1
        if minute % (24 * 60) == ONLINE_HOURS * 60:  # 그날 실행 끝: 오프라인 정산 후 다음 날로
            h = min(OFFLINE_HOURS, OFFLINE_MAX_HOURS) * 60 * OFFLINE_RATE
            t.gears += t.gear_rate(buff=False) * h  # 수령함은 창고 용량과 무관
            got = t.fuel_prod(buff=False) * h  # 받은 연료는 탱크부터 채우고, 남는 것은 다음 역에서 판다
            room = max(0.0, t.tank_cap() - t.tank)
            t.tank += min(got, room)
            t.surplus += max(0.0, got - room)
            # 오너 결정(2026-11-27 B안): 오프라인 정산에도 버프 제외 기본 시간당 금화 수입의 50%를 지급
            dist = SECTION_DIST[k]
            base_speed = (1 + ENGINE_STEP * (t.level["engine"] - 1)) * t.crew_mult("engine")
            base_fare = SEATS * t.zone_sum("inn", mult) * OCCUPANCY * dist * FARE + STOP_BONUS * dist * (2 ** k)
            base_cycle = (dist * BASE_STOP_MIN) / base_speed + DWELL_MIN
            t.coins += (base_fare / base_cycle) * h
            minute += OFFLINE_HOURS * 60 - 1
            tuner_done_today = 0
            continue
        online += 1
        if story is not None:
            story.tick(online, stops)
        if callable(buffs):
            t.b = dict(zip(ZONES, buffs(online)))
        t.inn_acc += t.b["inn"]
        t.inn_n += 1
        prod = t.fuel_prod()
        gear_prod = t.gear_rate()
        gear_room = max(0.0, t.store_cap() - t.gears)
        to_store = min(gear_prod, gear_room)
        t.gears += to_store
        t.surplus_gears += max(0.0, gear_prod - to_store)
        if dwell > 0:
            dwell -= 1
            v = need = 0.0
        else:
            v = t.speed()
            need = t.burn(v)
            if t.stalled and t.stall_min >= MIN_STALL_MIN and t.tank + prod >= need * RESTART_MIN:
                t.stalled = False  # 최소 3분이 지났고 10분 달릴 연료가 찼다: 다시 출발
                tuner_stalled = False
            if not t.stalled and t.tank + prod < need:
                t.stalled = True  # 연료가 바닥났다: 선로 위에 멈춰 풍경 감상
                t.stall_min = 0
                t.stall_count += 1
                st["stall_starts"].append(online)
            if t.stalled:
                t.stall_min += 1
                v = need = 0.0
                sec["stalled"] += 1
                st["stall_minutes"] += 1
                if tuner_stalled:
                    st["tuner_stall_minutes"] += 1
        t.tank = max(0.0, t.tank + prod - need)
        if t.tank > t.tank_cap():
            t.surplus += t.tank - t.tank_cap()
            t.tank = t.tank_cap()
        d = FIRST_STOP_DIST if first else SECTION_DIST[k]
        t.dist += v / BASE_STOP_MIN
        if t.dist + EPS >= d:
            t.dist = 0.0
            first = False
            stops += 1
            dwell = DWELL_MIN
            fuel_income = t.surplus * FUEL_PRICE
            station_idx = (stops - 1) % SECTION_STATIONS[k]
            gear_price = GEAR_SELL_BASE_PRICE * STATION_PRICE[station_idx % len(STATION_PRICE)]
            gear_income = t.surplus_gears * gear_price
            earned = t.fare(d, stops - 1) + fuel_income + gear_income
            t.inn_acc = t.inn_n = 0.0
            t.surplus = 0.0
            t.surplus_gears = 0.0
            t.coins += earned
            t.buy_fuel(stops - 1)
            sec["income"] += earned
            sec["fuel_income"] += fuel_income
            sec["intervals"].append(online - sec["last"])
            sec["last"] = online
            if story is not None:
                if story.arrive(online, stops, confirm_min):
                    t.crew_pending += 1  # 0구간 브람 만남 확인 다음 정류장 첫 승무원, 구간 중간 사연 확인 다음 정류장 승무원
            elif k == 0 and stops == FIRST_CREW_STOP:
                t.crew_pending += 1  # 보정 모드(사연 없음)의 첫 승무원
        if companion is not None:
            day_min = (online - 1) % (ONLINE_HOURS * 60) + 1
            if companion.get("pomodoro") and online % POMODORO_EVERY_MIN == 0:
                coin_min, fuel_ratio = pomodoro_reward(POMODORO_MIN // 5)
                coins = coin_min * base_coin_per_min()
                fuel = min(fuel_ratio * t.tank_cap(), max(0.0, t.tank_cap() - t.tank))
                t.coins += coins
                t.tank += fuel
                st["pomodoros"] += 1
                st["pomodoro_coins"] += coins
                st["pomodoro_fuel"] += fuel
            n = companion.get("tunings", 0)
            slot_due = n > 0 and tuner_done_today < n and day_min >= ONLINE_HOURS * 60 * (tuner_done_today + 1) / (n + 1)
            unlock_cost = 0 if tuner_unlocked else TUNER_UNLOCK_GEARS
            forced = companion.get("tune_at") == online  # 재가동 주기 측정: 이 실행 분에 한 번 조율한다(톱니·구간 조건 생략)
            if last_tune is not None and st["refill_min"] is None and t.tank + EPS >= t.tank_cap() * TUNER_FUEL_RATIO:
                st["refill_min"] = online - last_tune  # 탱크가 다시 80%가 되어 조율기를 또 쓸 수 있게 됐다
            if forced or (slot_due and k >= 1 and not t.stalled and dwell == 0
                    and t.tank + EPS >= t.tank_cap() * TUNER_FUEL_RATIO and t.gears + EPS >= TUNER_MAINT_GEARS + unlock_cost):
                if forced:
                    unlock_cost = 0
                    st["fuel_ratio"] = t.fuel_prod() / t.burn(t.speed())
                tuner_unlocked = True
                last_tune = online
                t.gears = max(0.0, t.gears - TUNER_MAINT_GEARS - unlock_cost)
                st["tuner_gears"] += TUNER_MAINT_GEARS + unlock_cost
                st["tuner_fuel"] += t.tank  # 80% 즉시 + 남은 연료 60초 예열로 모두 태운다
                t.tank = 0.0
                t.stalled = tuner_stalled = True  # 냉각 정차(연료 부족 정지 횟수에는 넣지 않는다)
                t.stall_min = 0
                tuner_done_today += 1
                st["tunings"] += 1
        sec["minutes"] += 1
        before = t.purchases
        if hold_section:
            reserve, ready = False, False
        elif stories is None:
            reserve, ready = False, online >= TARGET_HOURS[k] * 60
        else:
            reserve = story.complete  # 마지막 사연의 마지막 단계를 확인함
            ready = reserve and t.gears >= tuner[k]
        t.shop(reserve, docked=(dwell > 0))
        sec["purchases"] += t.purchases - before
        rem_opts = t.options(False)
        if not rem_opts:
            sec["capped"] += 1
        elif t.coins >= rem_opts[0][0] and t.gears < rem_opts[0][1]:
            sec["gear_wait"] += 1
        if sec["engine_capped"] is None and t.level["engine"] >= ENGINE_CAP(t.section):
            sec["engine_capped"] = online - sec["start"]
        if ready:
            iv = sec["intervals"][1:] or sec["intervals"] or [0]
            span = sec["minutes"]
            rec.append({
                "emotion": EMOTIONS[k], "hour": online / 60, "stops": stops,
                "gear_rate_h": t.gear_rate() * 60, "speed": t.speed(), "load": t.load(),
                "interval": sum(iv) / len(iv), "crew": t.crew_total,
                "bank_h": t.coins / (sec["income"] / span * 60) if sec["income"] else 0,
                "buys_h": sec["purchases"] / (span / 60),
                "fuel_share": sec["fuel_income"] / sec["income"] if sec["income"] else 0,
                "fuel_ratio": t.fuel_prod() / t.burn(t.speed()),
                "engine_capped": (sec["engine_capped"] / span) if sec["engine_capped"] is not None else None,
                "levels": {z: (t.level[z], t.cabins[z]) for z in ZONES},
                "gen_crew": t.gen_crew,
                "tuner_h": (tuner[k] / (t.gear_rate() * 60)) if tuner else None,
                "income_h": sec["income"] / span * 60,
                "capped": sec["capped"] / span,
                "gear_wait": sec["gear_wait"] / span,
                "decor": sum(t.decor) - sec["decor"],
                "decor_share": (t.decor_coins - sec["decor_coins"]) / sec["income"] if sec["income"] else 0,
                "fuel_bought": t.fuel_bought - sec["fuel_bought"],
                "stalled": sec["stalled"] / span,
                "stalls": t.stall_count - sec["stall_count"],
            })
            if tuner is not None:
                t.gears -= tuner[k]
            k += 1
            t.section = min(k, len(SECTION_DIST) - 1)
            stops = 0
            t.dist = 0.0
            t.crew_pending += 1  # 감정 해금 때 사연 승무원 합류
            if stories is not None and k < len(stories):
                story = StoryProgress(stories[k], STORY_LEN[k], first_crew=False)
            sec = new_sec()
    st["online"] = online
    return rec


def calibrate():
    buffs, policy = SCENARIOS[CALIBRATE_ON[0]], CALIBRATE_ON[1]
    forced = run(buffs, policy)
    if TRAILING_GENERAL_GAP:
        stories = [max(1, round(r["stops"] / (STORY_LEN[i] * STORY_CYCLE))) for i, r in enumerate(forced)]
    else:
        stories = [max(1, round((r["stops"] / STORY_LEN[i] + 1) / STORY_CYCLE)) for i, r in enumerate(forced)]
    for idx, val in LOCKED_STORIES.items():
        stories[idx] = val
    tuner = [LOCKED_TUNER.get(i, round(r["gear_rate_h"] * TUNER_HOURS_OF_GEARS / 10) * 10) for i, r in enumerate(forced)]
    for _ in range(80):
        rec = run(buffs, policy, stories, tuner)
        if len(rec) < len(stories):
            if len(rec) not in LOCKED_STORIES:
                stories[len(rec)] = max(1, stories[len(rec)] - 1)
                continue
            break
        changed = False
        new_tuner = [LOCKED_TUNER.get(i, round(r["gear_rate_h"] * TUNER_HOURS_OF_GEARS / 10) * 10) for i, r in enumerate(rec)]
        if any(abs(a - b) > 0.1 * b for a, b in zip(new_tuner, tuner)):
            tuner, changed = new_tuner, True
        for i, r in enumerate(rec):
            if i in LOCKED_STORIES:
                continue
            err = r["hour"] - TARGET_HOURS[i]
            if abs(err) > 0.75:
                prev = rec[i - 1]["hour"] if i else 0
                per_story = (r["hour"] - prev) / stories[i]
                step = max(1, round(abs(err) / per_story))
                cand = max(1, stories[i] - step if err > 0 else stories[i] + step)
                if cand == stories[i]:
                    continue
                test_s = list(stories)
                test_s[i] = cand
                test_rec = run(buffs, policy, test_s, tuner)
                if len(test_rec) > i and abs(test_rec[i]["hour"] - TARGET_HOURS[i]) < abs(err):
                    stories[i] = cand
                    changed = True
                    break
        if not changed:
            break
    return stories, tuner


def table(rec, verbose):
    out = ["| 감정 | 도달 | 평균 역 간격 | 속도 | 시간당 구매 | 남은 금화(수입 시간분) | 승무원 |", "|---|---|---|---|---|---|---|"]
    for r in rec:
        out.append(f"| {r['emotion']} | {r['hour']:.1f}h | {r['interval']:.1f}분 | ×{r['speed']:.2f} | {r['buys_h']:.1f} | {r['bank_h']:.1f} | {r['crew']} |")
    if verbose:
        out.append("")
        for r in rec:
            ec = f"{r['engine_capped'] * 100:.0f}%" if r["engine_capped"] is not None else "못 닿음"
            lv = " ".join(f"{z[0].upper()}{'/'.join(map(str, r['levels'][z]))}" for z in ZONES)
            out.append(f"  {r['emotion']}: 정차 {r['stops']}, 하중 ×{r['load']:.2f}, 연료 생산/소비 {r['fuel_ratio']:.2f}, "
                       f"연료 판매 비중 {r['fuel_share'] * 100:.1f}%, 기관실 상한 도달 {ec}, 조율 장치 {r['tuner_h']:.2f}시간분, {lv}")
            out.append(f"    금화 수입 {r['income_h']:,.0f}/시간, 살 업그레이드 없음 {r['capped'] * 100:.0f}%, 톱니 대기 {r['gear_wait'] * 100:.0f}%, "
                       f"장식품 {r['decor']}개(수입의 {r['decor_share'] * 100:.0f}%), 연료 구매 {r['fuel_bought']:,.0f}, "
                       f"연료 부족 정지 {r['stalls']}회(구간 시간의 {r['stalled'] * 100:.1f}%), 일반 승무원 누적 {r['gen_crew']}명")
    return "\n".join(out)


def main():
    verbose = "--verbose" in sys.argv
    stories, tuner = calibrate()
    print(f"## 보정 결과 (기준: {CALIBRATE_ON[0]} 사용자, {CALIBRATE_ON[1]} 구매)\n")
    print("| 감정 | 목표 | 핵심 사연 수 × 길이 | 구간 정차 수 | 역당 방문 | 감정 조율 장치 톱니 |")
    print("|---|---|---|---|---|---|")
    for i, e in enumerate(EMOTIONS):
        n = section_stops_needed(stories[i], STORY_LEN[i])
        print(f"| {e} | {TARGET_HOURS[i]}h | {stories[i]} × {STORY_LEN[i]} | {n} | {n / SECTION_STATIONS[i]:.0f}회 | {tuner[i]:,} |")
    for policy in POLICIES:
        for name, buffs in SCENARIOS.items():
            confirm = IDLE_CONFIRM_MIN if name == "방치" else 0
            rec = run(buffs, policy, stories, tuner, confirm)
            note = f" (사연 확인 {confirm}분 지연)" if confirm else ""
            print(f"\n## 검증: {name} 사용자, {policy} 구매{note}\n")
            print(table(rec, verbose))
            if len(rec) < len(EMOTIONS):
                print(f"\n※ 400시간 안에 {EMOTIONS[len(rec)]}에 도달하지 못함")

    print("\n## 검증: 방치 사용자 사연 확인 지연별 도달 시간·구간 정차 수 (최저가 구매)\n")
    print("| 확인 지연 | " + " | ".join(EMOTIONS) + " |")
    print("|---|" + "---|" * len(EMOTIONS))
    for delay in (0, 10, 30, 60, 120):
        rec = run(SCENARIOS["방치"], "최저가", stories, tuner, delay)
        cells = [f"{r['hour']:.1f}h ({r['stops']})" for r in rec] + ["-"] * (len(EMOTIONS) - len(rec))
        print(f"| {delay}분 | " + " | ".join(cells) + " |")

    print("\n## 검증: 가상 입력 패턴 (최저가 구매)\n")
    print("| 하루 패턴 | 평균 버프(그룹 1/2/3/4) | " + " | ".join(EMOTIONS) + " |")
    print("|---|---|" + "---|" * len(EMOTIONS))
    for name in DAY_TEMPLATES:
        pat = InputPattern(name)
        rec = run(pat, "최저가", stories, tuner)
        mean = "/".join(f"{x:.2f}" for x in pat.mean())
        print(f"| {name} | ×{mean} | " + " | ".join(f"{r['hour']:.1f}h" for r in rec) + " |")

    if COMPANION:
        companion_report(stories, tuner)


def companion_report(stories, tuner):
    """동반자 v2 단위 ②: 기상 조율기·포모도로가 감정 도달 시간과 연료·톱니 흐름에 주는 영향(COMPANION_V2_TECH 2.3·4절)."""
    print(f"\n## 동반자 v2: 기상 조율기 하루 N회 · 포모도로 시간당 1회 (평균 사용자, 최저가 구매, 탱크 {TANK_HOURS}시간분·최소 정지 {MIN_STALL_MIN}분)\n")
    print("| 설정 | " + " | ".join(EMOTIONS) + " | 조율 횟수 | 조율 톱니 | 조율 연료 | 냉각 정차(분) | 포모도로 금화 | 포모도로 연료 |")
    print("|---|" + "---|" * len(EMOTIONS) + "---|---|---|---|---|---|")
    configs = [("기본", None), ("포모도로만", {"pomodoro": True, "tunings": 0})]
    configs += [(f"포모도로 + 조율 {n}회/일", {"pomodoro": True, "tunings": n}) for n in TUNINGS_PER_DAY]
    for label, comp in configs:
        stt = {}
        rec = run(SCENARIOS["평균"], "최저가", stories, tuner, 0, companion=comp, stats=stt)
        cells = [f"{r['hour']:.1f}h" for r in rec] + ["-"] * (len(EMOTIONS) - len(rec))
        print(f"| {label} | " + " | ".join(cells) + f" | {stt['tunings']} | {stt['tuner_gears']:,.0f} | {stt['tuner_fuel']:,.0f} "
              f"| {stt['tuner_stall_minutes']:,} | {stt['pomodoro_coins']:,.0f} | {stt['pomodoro_fuel']:,.0f} |")

    print("\n## 동반자 v2: 조율기 재가동 주기 (평균 사용자, 0구간 유지, 1회 조율 → 탱크가 다시 80%가 될 때까지의 실행 시간)\n")
    print("| 구매 습관 | 조율 시점 | 포모도로 | 연료 생산/소비 | 냉각 정차 | 80% 회복까지 | 포모도로 연료 |")
    print("|---|---|---|---|---|---|---|")
    for policy in ("효율", "최저가"):
        for tune_at in (60, 180):  # 첫날 실행 6시간 안(오프라인 정산이 회복에 섞이지 않게)
            for pomo in (False, True):
                stt = {}
                run(SCENARIOS["평균"], policy, None, None, 0, companion={"pomodoro": pomo, "tunings": 0, "tune_at": tune_at},
                    limit_min=60 * 60, hold_section=True, stats=stt)
                refill = f"{stt['refill_min'] / 60:.1f}h" if stt["refill_min"] is not None else "60h 안에 못 참"
                print(f"| {policy} | 실행 {tune_at // 60}h | {'시간당 1회' if pomo else '없음'} | {stt['fuel_ratio']:.2f} "
                      f"| {stt['tuner_stall_minutes']}분 | {refill} | {stt['pomodoro_fuel']:,.0f} |")

if __name__ == "__main__":
    main()
