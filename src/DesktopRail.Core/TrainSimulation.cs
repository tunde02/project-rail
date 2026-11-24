namespace DesktopRail.Core;

/// <summary>열차의 칸 하나. 구역별 레벨 트랙과 승무원 슬롯을 독립 보유한다(GDD 4.4.6).</summary>
public sealed class TrainCar
{
    public TrainCar(ZoneType zone, int level = 1)
    {
        Zone = zone;
        Level = level;
    }

    public ZoneType Zone { get; }
    public int Level { get; internal set; }
    public int StoryCrew { get; internal set; }
    public int GeneralCrew { get; internal set; }

    public double CrewMultiplier =>
        1.0 + EconomyRules.StoryCrewBonus * StoryCrew + EconomyRules.GeneralCrewBonus * GeneralCrew;
}

/// <summary>정류장 도착 정산 요약.</summary>
public sealed record StationArrivalSummary(
    string StationName,
    double FareEarned,
    double FuelSoldCoins,
    double OccupancyRate,
    double AverageInnBuff)
{
    public double TotalCoins => FareEarned + FuelSoldCoins;
}

/// <summary>
/// Phase 2 실시간 경제·운행 코어 시뮬레이션 엔진(Godot/Windows 비의존).
/// GDD 4.4절과 tools/economy_sim.py의 공식을 초 단위 연속 틱으로 실행한다.
/// </summary>
public sealed class TrainSimulation
{
    private readonly Dictionary<ZoneType, List<TrainCar>> _cars = new()
    {
        [ZoneType.Fuel] = new() { new TrainCar(ZoneType.Fuel) },
        [ZoneType.Engine] = new() { new TrainCar(ZoneType.Engine) },
        [ZoneType.Inn] = new() { new TrainCar(ZoneType.Inn) },
        [ZoneType.Workshop] = new() { new TrainCar(ZoneType.Workshop) },
    };

    private double _innBuffWeightedSum;
    private double _innBuffWeightedSeconds;
    private double[] _lastBuffs = { 1.0, 1.0, 1.0, 1.0 };

    public TrainSimulation(int section = 0)
    {
        Section = Math.Clamp(section, 0, EconomyRules.SectionDistances.Length - 1);
        FuelTank = TankCapacity;
    }

    public int Section { get; private set; }
    public int CurrentStationIndex { get; private set; }
    public bool IsFirstStop { get; private set; } = true;
    public int TotalStops { get; private set; }
    public int StallCount { get; private set; }

    public double Coins { get; private set; }
    public double Gears { get; private set; }
    public double FuelTank { get; private set; }
    public double SurplusFuel { get; private set; }
    public double DistanceProgress { get; private set; }

    public TrainMotionState MotionState { get; private set; } = TrainMotionState.Running;
    public double DwellRemainingSeconds { get; private set; }
    public bool StayOnNextStation { get; private set; }

    public StationArrivalSummary? LastArrival { get; private set; }
    public double ElapsedSeconds { get; private set; }

    public IReadOnlyList<TrainCar> CarsOf(ZoneType zone) => _cars[zone];

    /// <summary>외부/내부 뷰 표시 순서(꼬리 → 선두): 공방 → 여관 → 연료실 → 기관실.</summary>
    public IEnumerable<(ZoneType Zone, int IndexInZone, TrainCar Car)> OrderedCars()
    {
        ZoneType[] order = { ZoneType.Workshop, ZoneType.Inn, ZoneType.Fuel, ZoneType.Engine };
        foreach (var zone in order)
        {
            var list = _cars[zone];
            for (int i = 0; i < list.Count; i++)
                yield return (zone, i, list[i]);
        }
    }

    public int TotalCarCount => _cars.Values.Sum(l => l.Count);

    public double CurrentLegDistance => IsFirstStop ? EconomyRules.FirstStopDistance : EconomyRules.SectionDistances[Section];

    public double LegProgressRatio => Math.Clamp(DistanceProgress / CurrentLegDistance, 0.0, 1.0);

    public int NextStationIndex => IsFirstStop
        ? 0
        : (CurrentStationIndex + 1) % EconomyRules.SectionStationCounts[Section];

    public string CurrentStationName => IsFirstStop ? "지하 벙커 출발지" : EconomyRules.StationName(Section, CurrentStationIndex);

    public string NextStationName => EconomyRules.StationName(Section, NextStationIndex);

    public double CurrentFuelBuyPrice => EconomyRules.FuelBuyPrice(CurrentStationIndex);

    /// <summary>하중 배율 = 1 + 0.2 × (기본 3칸 초과 칸 수). 기관차 제외.</summary>
    public double LoadMultiplier
    {
        get
        {
            int nonEngine = _cars[ZoneType.Fuel].Count + _cars[ZoneType.Inn].Count + _cars[ZoneType.Workshop].Count;
            return 1.0 + EconomyRules.LoadPerExtraCar * Math.Max(0, nonEngine - 3);
        }
    }

    public double TankCapacity => EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours * LoadMultiplier;

    public double TankRatio => TankCapacity > 0 ? Math.Clamp(FuelTank / TankCapacity, 0.0, 1.0) : 0.0;

    public double FuelProductionPerMin(double fuelBuff = 1.0) =>
        EconomyRules.FuelPerMin * SumZone(ZoneType.Fuel) * fuelBuff;

    public double SpeedMultiplier(double engineBuff = 1.0)
    {
        var engine = _cars[ZoneType.Engine][0];
        return EconomyRules.FacilityMultiplier(ZoneType.Engine, engine.Level) * engine.CrewMultiplier * engineBuff;
    }

    public double FuelBurnPerMin(double engineBuff = 1.0) =>
        EconomyRules.FuelPerMin * SpeedMultiplier(engineBuff) * LoadMultiplier;

    public double GearProductionPerMin(double workshopBuff = 1.0) =>
        EconomyRules.GearsPerMin * SumZone(ZoneType.Workshop) * workshopBuff;

    public double GearStorageCapacity => GearProductionPerMin(1.0) * 60.0 * EconomyRules.StoreHours;

    public double CurrentFuelProdPerMin => FuelProductionPerMin(_lastBuffs[0]);
    public double CurrentSpeedMultiplier => SpeedMultiplier(_lastBuffs[1]);
    public double CurrentFuelBurnPerMin => FuelBurnPerMin(_lastBuffs[1]);
    public double CurrentGearProdPerMin => GearProductionPerMin(_lastBuffs[3]);

    public double RestartFuelThreshold => CurrentFuelBurnPerMin * EconomyRules.RestartMinutes;

    /// <summary>시뮬레이션을 dtSeconds만큼 진행한다. 큰 delta가 들어와도 1초 고정 스텝으로 나눠 정차·이동 유실을 막는다.</summary>
    public void Tick(double dtSeconds, double[] groupMultipliers)
    {
        if (dtSeconds <= 0) return;
        if (groupMultipliers.Length != 4) throw new ArgumentException("groupMultipliers must have length 4.", nameof(groupMultipliers));

        _lastBuffs = (double[])groupMultipliers.Clone();
        const double maxStep = 1.0;
        double remaining = dtSeconds;
        while (remaining > 0)
        {
            double step = Math.Min(remaining, maxStep);
            remaining -= step;
            StepSingle(step, groupMultipliers);
        }
    }

    private void StepSingle(double dtSeconds, double[] groupMultipliers)
    {
        ElapsedSeconds += dtSeconds;

        double dtMin = dtSeconds / 60.0;
        _innBuffWeightedSum += groupMultipliers[2] * dtSeconds;
        _innBuffWeightedSeconds += dtSeconds;

        // 톱니 생산(정차·정지 중에도 계속 생산, 창고 상한까지; 기존 초과분은 보존)
        double gearCap = GearStorageCapacity;
        Gears = Math.Min(Gears + GearProductionPerMin(groupMultipliers[3]) * dtMin, Math.Max(Gears, gearCap));

        // 연료 생산
        double producedFuel = FuelProductionPerMin(groupMultipliers[0]) * dtMin;
        double burnedFuel = 0.0;

        switch (MotionState)
        {
            case TrainMotionState.DockedAtStation:
                DwellRemainingSeconds -= dtSeconds;
                if (DwellRemainingSeconds <= 0)
                {
                    DwellRemainingSeconds = 0;
                    MotionState = TrainMotionState.Running;
                }
                break;

            case TrainMotionState.StayingAtStation:
                break;

            case TrainMotionState.StalledOutOfFuel:
                double restartNeed = FuelBurnPerMin(groupMultipliers[1]) * EconomyRules.RestartMinutes;
                if (FuelTank + producedFuel + 1e-9 >= restartNeed)
                    MotionState = TrainMotionState.Running;
                break;

            case TrainMotionState.Running:
                double speed = SpeedMultiplier(groupMultipliers[1]);
                double need = EconomyRules.FuelPerMin * speed * LoadMultiplier * dtMin;
                if (FuelTank + producedFuel < need)
                {
                    MotionState = TrainMotionState.StalledOutOfFuel;
                    StallCount++;
                }
                else
                {
                    burnedFuel = need;
                    DistanceProgress += speed * (dtMin / EconomyRules.BaseStopMinutes);
                }
                break;
        }

        // 탱크 갱신 및 초과 연료 적립(다음 역 판매)
        FuelTank = Math.Max(0.0, FuelTank + producedFuel - burnedFuel);
        double tankCap = TankCapacity;
        if (FuelTank > tankCap)
        {
            SurplusFuel += FuelTank - tankCap;
            FuelTank = tankCap;
        }

        // 정류장 도착 판정
        if (MotionState == TrainMotionState.Running && DistanceProgress + 1e-9 >= CurrentLegDistance)
            ArriveAtStation();
    }

    private void ArriveAtStation()
    {
        double legDist = CurrentLegDistance;
        int arrivalStation = NextStationIndex;

        double seats = SumZone(ZoneType.Inn) * EconomyRules.BaseSeats;
        double occRate = EconomyRules.BaseOccupancy * EconomyRules.StationOccupancyMultiplier(Section, arrivalStation);
        double avgInnBuff = _innBuffWeightedSeconds > 0 ? _innBuffWeightedSum / _innBuffWeightedSeconds : _lastBuffs[2];
        double fare = seats * occRate * legDist * EconomyRules.UnitFare * avgInnBuff
                    + EconomyRules.StopBonusBase * legDist * Math.Pow(2.0, Section);
        double fuelCoins = SurplusFuel * EconomyRules.FuelSellPrice;

        Coins += fare + fuelCoins;
        SurplusFuel = 0.0;
        _innBuffWeightedSum = 0.0;
        _innBuffWeightedSeconds = 0.0;

        DistanceProgress = 0.0;
        IsFirstStop = false;
        CurrentStationIndex = arrivalStation;
        TotalStops++;

        LastArrival = new StationArrivalSummary(
            EconomyRules.StationName(Section, arrivalStation),
            fare,
            fuelCoins,
            occRate,
            avgInnBuff);

        if (StayOnNextStation)
        {
            MotionState = TrainMotionState.StayingAtStation;
            DwellRemainingSeconds = 0;
        }
        else
        {
            MotionState = TrainMotionState.DockedAtStation;
            DwellRemainingSeconds = EconomyRules.DwellSeconds;
        }
    }

    /// <summary>머무르기 토글. 정차 중이면 즉시 정차 유지/자동 정차 전환, 주행 중이면 다음 역 머무르기 예약.</summary>
    public void ToggleStay()
    {
        if (MotionState == TrainMotionState.DockedAtStation)
        {
            StayOnNextStation = true;
            MotionState = TrainMotionState.StayingAtStation;
            DwellRemainingSeconds = 0;
        }
        else if (MotionState == TrainMotionState.StayingAtStation)
        {
            StayOnNextStation = false;
            MotionState = TrainMotionState.Running;
        }
        else
        {
            StayOnNextStation = !StayOnNextStation;
        }
    }

    /// <summary>정차·머무르기 중 즉시 출발한다.</summary>
    public void DepartNow()
    {
        if (MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)
        {
            StayOnNextStation = false;
            DwellRemainingSeconds = 0;
            MotionState = TrainMotionState.Running;
        }
    }

    public bool CanUpgrade(ZoneType zone, int carIndex)
    {
        var list = _cars[zone];
        if (carIndex < 0 || carIndex >= list.Count) return false;
        var car = list[carIndex];
        if (car.Level >= EconomyRules.MaxLevel(zone, Section)) return false;
        var (c, g) = EconomyRules.UpgradeCost(zone, carIndex, car.Level);
        return Coins + 1e-9 >= c && Gears + 1e-9 >= g;
    }

    public bool TryUpgrade(ZoneType zone, int carIndex)
    {
        if (!CanUpgrade(zone, carIndex)) return false;
        var car = _cars[zone][carIndex];
        var (c, g) = EconomyRules.UpgradeCost(zone, carIndex, car.Level);
        Coins = Math.Max(0.0, Coins - c);
        Gears = Math.Max(0.0, Gears - g);
        car.Level++;
        return true;
    }

    public bool CanAddCar(ZoneType zone)
    {
        if (zone == ZoneType.Engine) return false;
        var list = _cars[zone];
        if (list.Count >= EconomyRules.MaxCars(zone, Section)) return false;
        if (!list.Any(c => c.Level >= EconomyRules.CarUnlockLevel)) return false;
        var (c, g) = EconomyRules.AddCarCost(list.Count);
        return Coins + 1e-9 >= c && Gears + 1e-9 >= g;
    }

    public bool TryAddCar(ZoneType zone)
    {
        if (!CanAddCar(zone)) return false;
        var list = _cars[zone];
        var (c, g) = EconomyRules.AddCarCost(list.Count);
        Coins = Math.Max(0.0, Coins - c);
        Gears = Math.Max(0.0, Gears - g);
        list.Add(new TrainCar(zone));
        return true;
    }

    /// <summary>역 정차 중 연료를 수동 구매한다. 실제 구매된 연료량을 반환한다.</summary>
    public double TryBuyFuel(double requestedAmount)
    {
        if (requestedAmount <= 0) return 0.0;
        if (MotionState is not (TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)) return 0.0;
        double room = Math.Max(0.0, TankCapacity - FuelTank);
        if (room <= 0) return 0.0;
        double price = CurrentFuelBuyPrice;
        double affordable = Coins / price;
        double bought = Math.Min(requestedAmount, Math.Min(room, affordable));
        if (bought <= 0) return 0.0;
        FuelTank += bought;
        Coins = Math.Max(0.0, Coins - bought * price);
        return bought;
    }

    /// <summary>테스트·개발용 자원 지급.</summary>
    public void GrantResources(double coins, double gears)
    {
        if (coins > 0) Coins += coins;
        if (gears > 0) Gears += gears;
    }

    /// <summary>테스트용 탱크 설정.</summary>
    public void SetFuelTank(double amount) => FuelTank = Math.Clamp(amount, 0.0, TankCapacity);

    private double SumZone(ZoneType zone) =>
        _cars[zone].Sum(c => EconomyRules.FacilityMultiplier(zone, c.Level) * c.CrewMultiplier);
}
