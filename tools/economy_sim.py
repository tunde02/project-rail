"""DesktopRail: Clockwork 경제 시뮬레이터 (GDD 4.4절).

GDD 4.4.5~4.4.8의 공식을 1분 단위로 돌려, 감정 해금 시점(누적 실행 시간)이 4.4.9의
목표에 맞도록 감정별 요구치(핵심 사연 수, 감정 조율 장치 톱니)를 역산하고, 그 요구치로
키보드 사용량 시나리오와 구매 습관별 도달 시간·경제 상태를 검증한다.

    python tools/economy_sim.py            # 보정 후 결과 표 출력
    python tools/economy_sim.py --verbose  # 구간별 세부 지표도 출력

가정:
- 하루 ONLINE_HOURS 실행 후 나머지는 꺼 둔다(4.4.8 오프라인 정산 포함). 시간은 모두 "누적 실행 시간".
- 역에 도착하면 DWELL_MIN 동안 서 있다(생산은 계속).
- 구매 습관 두 가지: "최저가"(원하는 것 중 가장 싼 것을 살 때까지 모은다),
  "효율"(연료실은 소비를 못 따라갈 때만, 나머지는 기관실·여관·공방 중 가장 싼 것).

수치를 바꿀 때는 아래 상수만 고치고 다시 돌린다. 결과 표를 GDD 4.4.11에 옮긴다.
"""

import math
import sys

# ---- 목표 (GDD 4.4.9) ----
TARGET_HOURS = [7, 18, 32, 50, 70, 95, 120]
EMOTIONS = ["기쁨", "호기심", "즐거움", "슬픔", "분노", "두려움", "사랑"]

# ---- 하루 사용 패턴 (GDD 4.4.8, 4.4.9) ----
ONLINE_HOURS = 6
OFFLINE_HOURS = 18
OFFLINE_RATE = 0.5  # 연료실·공방만, 버프 없는 생산량의 50%
OFFLINE_MAX_HOURS = 12

# ---- 노선과 사연 (GDD 4.4.7) ----
BASE_STOP_MIN = 15  # 1레벨 속도로 거리 1.0을 가는 시간(분)
FIRST_STOP_DIST = 0.67  # 오프닝 첫 역만 짧게(약 10분)
SECTION_DIST = [1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5]  # 본편 7구간(k = 0~6)
STORY_LEN = [4, 5, 5, 6, 6, 7, 8]  # 핵심 사연 하나의 정차 수
STORY_CYCLE = 2  # 사연 하나 뒤에 같은 길이의 일반 승객 정차가 이어진다
SECTION_STATIONS = [3, 4, 4, 5, 5, 6, 6]  # 구간별 고유 역 수(총 33)
DWELL_MIN = 1

# ---- 생산 (GDD 4.4.5) ----
FUEL_PER_MIN = 1.0  # 1레벨 연료실 = 1레벨 기관실의 빈 열차 소비량
FUEL_STEP = 0.15  # 연료실 배율 = 1 + 0.15(L-1)
LOAD_PER_CAR = 0.2  # 기본 3칸(연료·여관·공방)을 넘는 칸마다 연료 소비 +20%
FUEL_PRICE = 0.5
TANK_HOURS = 8
ENGINE_STEP = 0.05  # 기관실 속도 배율 = 1 + 0.05(L-1)
SEATS = 4
OCCUPANCY = 0.75
FARE = 5
STOP_BONUS = 5  # 거리 1.0당, 구간마다 x2
GEARS_PER_MIN = 0.5
STORE_HOURS = 24  # 공방 창고: 버프 없는 생산량의 24시간분
CREW_BONUS = 0.2
CREW_PER_CAR = 2
CREW_COST = 100  # n번째 승무원 = 100 x 1.6^(n-1)
CREW_COST_GROWTH = 1.6
CREW_ORDER = ["engine", "inn", "workshop", "fuel"]

# ---- 비용 (GDD 4.4.6) ----
COST_GROWTH = 1.2
ENGINE_COST_GROWTH = 1.45
UPGRADE_COIN = {"fuel": 30, "engine": 60, "inn": 40, "workshop": 30}
UPGRADE_GEAR = {"fuel": 5, "engine": 10, "inn": 5, "workshop": 0}
CAR_COIN = 2000
CAR_GEAR = 300
CAR_GROWTH = 3.5
CAR_UNLOCK_LEVEL = 10
TUNER_HOURS_OF_GEARS = 1.0
ENGINE_CAP = lambda k: 7 + 3 * k  # 7 → 25
ZONE_CAP = lambda k: 13 + 2 * k  # 13 → 25
CARS_CAP = lambda k: 2 + k // 2  # 2 → 5

# ---- 시나리오 (그룹 1, 2, 3, 4) ----
SCENARIOS = {"방치": (1.0, 1.0, 1.0, 1.0), "평균": (1.25, 1.25, 1.3, 1.25), "적극": (1.5, 1.5, 1.5, 1.5)}
POLICIES = ["최저가", "효율"]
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
        self.b = dict(zip(ZONES, buffs))
        self.policy = policy
        self.cars = {z: [1] for z in ZONES}
        self.crew = {z: [0] for z in ZONES}  # 칸마다 승무원 수
        self.crew_total = self.crew_pending = 0
        self.coins = self.gears = 0.0
        self.tank = FUEL_PER_MIN * 60 * TANK_HOURS
        self.surplus = self.dist = 0.0
        self.purchases = 0
        self.section = 0

    def car_sum(self, z, f):
        return sum(f(l) * (1 + CREW_BONUS * c) for l, c in zip(self.cars[z], self.crew[z]))

    def fuel_prod(self, buff=True):
        return FUEL_PER_MIN * self.car_sum("fuel", fuel_mult) * (self.b["fuel"] if buff else 1)

    def speed(self, level=None):
        l = level or self.cars["engine"][0]
        return (1 + ENGINE_STEP * (l - 1)) * (1 + CREW_BONUS * self.crew["engine"][0]) * self.b["engine"]

    def load(self):
        extra = sum(len(self.cars[z]) for z in ZONES if z != "engine") - 3
        return 1 + LOAD_PER_CAR * extra

    def burn(self, v):
        return FUEL_PER_MIN * v * self.load()

    def gear_rate(self, buff=True):
        return GEARS_PER_MIN * self.car_sum("workshop", mult) * (self.b["workshop"] if buff else 1)

    def store_cap(self):
        return self.gear_rate(buff=False) * 60 * STORE_HOURS

    def tank_cap(self):
        return FUEL_PER_MIN * 60 * TANK_HOURS * self.load()

    def fare(self, d):
        seats = self.car_sum("inn", lambda l: SEATS * mult(l))
        return seats * OCCUPANCY * d * FARE * self.b["inn"] + STOP_BONUS * d * 2 ** self.section

    def options(self, reserve_gears):
        out = []
        need_fuel = self.fuel_prod() < self.burn(self.speed()) * 1.2
        for z in ZONES:
            if self.policy == "효율" and z == "fuel" and not need_fuel:
                continue
            if z == "engine":
                l = self.cars[z][0]
                if l < ENGINE_CAP(self.section) and self.fuel_prod() >= self.burn(self.speed(l + 1)):
                    f = ENGINE_COST_GROWTH ** (l - 1)
                    out.append((UPGRADE_COIN[z] * f, UPGRADE_GEAR[z] * f, z, 0))
                continue
            for i, l in enumerate(self.cars[z]):
                if l < ZONE_CAP(self.section):
                    f = COST_GROWTH ** (l - 1) * CAR_GROWTH ** i
                    out.append((UPGRADE_COIN[z] * f, UPGRADE_GEAR[z] * f, z, i))
            if max(self.cars[z]) >= CAR_UNLOCK_LEVEL and len(self.cars[z]) < CARS_CAP(self.section):
                f = CAR_GROWTH ** (len(self.cars[z]) - 1)
                out.append((CAR_COIN * f, CAR_GEAR * f, z, -1))
        if reserve_gears:
            out = [o for o in out if o[1] == 0]
        if self.policy == "효율":
            rank = {"fuel": 0 if need_fuel else 3, "engine": 1, "inn": 1, "workshop": 1}
            return sorted(out, key=lambda o: (rank[o[2]], o[0], o[1], o[3]))
        return sorted(out, key=lambda o: (o[0], o[1], o[2], o[3]))

    def place_crew(self):
        while self.crew_pending:
            cost = CREW_COST * CREW_COST_GROWTH ** self.crew_total
            open_zones = [z for z in CREW_ORDER if any(c < CREW_PER_CAR for c in self.crew[z])]
            if not open_zones or self.coins < cost:
                return
            z = min(open_zones, key=lambda y: (sum(self.crew[y]), CREW_ORDER.index(y)))  # 구역 간 고르게
            i = min((i for i, c in enumerate(self.crew[z]) if c < CREW_PER_CAR), key=lambda i: self.crew[z][i])
            self.crew[z][i] += 1
            self.coins -= cost
            self.crew_total += 1
            self.crew_pending -= 1

    def shop(self, reserve_gears):
        self.place_crew()
        while True:
            opts = self.options(reserve_gears)
            if not opts:
                return
            c, g, z, i = opts[0]
            if c > self.coins or g > self.gears:
                return  # 가장 원하는 것을 살 때까지 모은다
            self.coins -= c
            self.gears -= g
            if i == -1:
                self.cars[z].append(1)
                self.crew[z].append(0)
            else:
                self.cars[z][i] += 1
            self.purchases += 1


def run(buffs, policy, stories=None, tuner=None):
    """stories가 없으면 목표 시간에 강제로 해금하며 기록만 한다(보정 모드)."""
    t = Train(buffs, policy)
    k = stops = minute = online = dwell = 0
    first = True
    rec = []

    def new_sec():
        return {"purchases": 0, "income": 0.0, "fuel_income": 0.0, "minutes": 0, "intervals": [],
                "last": online, "start": online, "engine_capped": None}

    sec = new_sec()
    while k < len(TARGET_HOURS) and online < 400 * 60:
        minute += 1
        if minute % (24 * 60) == ONLINE_HOURS * 60:  # 그날 실행 끝: 오프라인 정산 후 다음 날로
            h = min(OFFLINE_HOURS, OFFLINE_MAX_HOURS) * 60 * OFFLINE_RATE
            t.gears += t.gear_rate(buff=False) * h  # 수령함은 창고 용량과 무관
            t.surplus += t.fuel_prod(buff=False) * h  # 남는 연료는 다음 역에서 판다
            minute += OFFLINE_HOURS * 60 - 1
            continue
        online += 1
        if online == 60:
            t.crew_pending += 1  # 첫 승무원
        prod = t.fuel_prod()
        t.gears = min(t.gears + t.gear_rate(), max(t.gears, t.store_cap()))
        if dwell > 0:
            dwell -= 1
            v = need = 0.0
        else:
            v = t.speed()
            need = t.burn(v)
            if t.tank + prod < need:  # 남은 연료만큼만 태우고 감속, 1레벨 기본 속도 아래로는 안 떨어진다
                v = max(1.0, v * (t.tank + prod) / need)
                need = min(t.tank + prod, t.burn(v))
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
            earned = t.fare(d) + fuel_income
            t.surplus = 0.0
            t.coins += earned
            sec["income"] += earned
            sec["fuel_income"] += fuel_income
            sec["intervals"].append(online - sec["last"])
            sec["last"] = online
            if stories is not None and stops == math.ceil(stories[k] / 2) * STORY_LEN[k] * STORY_CYCLE:
                t.crew_pending += 1  # 감정 사이 전조 시점에 사연 승무원 합류
        sec["minutes"] += 1
        before = t.purchases
        if stories is None:
            reserve, ready = False, online >= TARGET_HOURS[k] * 60
        else:
            reserve = stops >= stories[k] * STORY_LEN[k] * STORY_CYCLE
            ready = reserve and t.gears >= tuner[k]
        t.shop(reserve)
        sec["purchases"] += t.purchases - before
        if sec["engine_capped"] is None and t.cars["engine"][0] >= ENGINE_CAP(t.section):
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
                "levels": {z: list(t.cars[z]) for z in ZONES},
                "tuner_h": (tuner[k] / (t.gear_rate() * 60)) if tuner else None,
            })
            if tuner is not None:
                t.gears -= tuner[k]
            k += 1
            t.section = min(k, len(SECTION_DIST) - 1)
            stops = 0
            t.dist = 0.0
            t.crew_pending += 1  # 감정 해금 때 사연 승무원 합류
            sec = new_sec()
    return rec


def calibrate():
    buffs, policy = SCENARIOS[CALIBRATE_ON[0]], CALIBRATE_ON[1]
    forced = run(buffs, policy)
    stories = [max(1, round(r["stops"] / (STORY_LEN[i] * STORY_CYCLE))) for i, r in enumerate(forced)]
    tuner = [round(r["gear_rate_h"] * TUNER_HOURS_OF_GEARS / 10) * 10 for r in forced]
    for _ in range(80):
        rec = run(buffs, policy, stories, tuner)
        if len(rec) < len(stories):
            stories[len(rec)] = max(1, stories[len(rec)] - 1)
            continue
        changed = False
        new_tuner = [round(r["gear_rate_h"] * TUNER_HOURS_OF_GEARS / 10) * 10 for r in rec]
        if any(abs(a - b) > 0.1 * b for a, b in zip(new_tuner, tuner)):
            tuner, changed = new_tuner, True
        for i, r in enumerate(rec):
            err = r["hour"] - TARGET_HOURS[i]
            if abs(err) > 0.75:
                prev = rec[i - 1]["hour"] if i else 0
                per_story = (r["hour"] - prev) / stories[i]
                step = max(1, round(abs(err) / per_story))
                stories[i] = max(1, stories[i] - step if err > 0 else stories[i] + step)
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
    return "\n".join(out)


def main():
    verbose = "--verbose" in sys.argv
    stories, tuner = calibrate()
    print(f"## 보정 결과 (기준: {CALIBRATE_ON[0]} 사용자, {CALIBRATE_ON[1]} 구매)\n")
    print("| 감정 | 목표 | 핵심 사연 수 × 길이 | 구간 정차 수 | 역당 방문 | 감정 조율 장치 톱니 |")
    print("|---|---|---|---|---|---|")
    for i, e in enumerate(EMOTIONS):
        n = stories[i] * STORY_LEN[i] * STORY_CYCLE
        print(f"| {e} | {TARGET_HOURS[i]}h | {stories[i]} × {STORY_LEN[i]} | {n} | {n / SECTION_STATIONS[i]:.0f}회 | {tuner[i]:,} |")
    for policy in POLICIES:
        for name, buffs in SCENARIOS.items():
            rec = run(buffs, policy, stories, tuner)
            print(f"\n## 검증: {name} 사용자, {policy} 구매\n")
            print(table(rec, verbose))
            if len(rec) < len(EMOTIONS):
                print(f"\n※ 400시간 안에 {EMOTIONS[len(rec)]}에 도달하지 못함")


if __name__ == "__main__":
    main()
