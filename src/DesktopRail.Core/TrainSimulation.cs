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

/// <summary>정류장 도착 도메인 이벤트 인자(큰 dt 분할 루프에서도 매 정차 발행).</summary>
public readonly record struct StationArrivalEventArgs(
    int Section,
    int SectionStops,
    int TotalStops,
    int StationIndex,
    StationArrivalSummary Summary);

/// <summary>톱니 소비 실패 사유.</summary>
public enum SpendFailureReason
{
    None,
    InvalidAmount,
    InsufficientGears,
}

/// <summary>톱니 소비 결과.</summary>
public readonly record struct SpendResult(
    bool Succeeded,
    SpendFailureReason Failure,
    double SpentAmount,
    double RemainingGears);

/// <summary>
/// 차고 정차(오프라인) 정산 결과.
/// StoryHoldStationName·StoryHoldEntryIds: 스토리 대화 확인을 기다리며 그 역에 서 있는 경우의 역 이름과 대화 ID(PHASE3B2_TECH 15.3절, UI 표시는 Phase 3D).
/// </summary>
public readonly record struct OfflineSettlement(
    double RawElapsedSeconds,
    double AppliedSeconds,
    double FuelProduced,
    double GearsProduced,
    bool WasCapped,
    string? StoryHoldStationName = null,
    IReadOnlyList<string>? StoryHoldEntryIds = null)
{
    /// <summary>스토리 대화 확인 대기 때문에 역에 멈춰 있는 상태로 정산되었는지.</summary>
    public bool IsHeldForStoryDialogue => StoryHoldStationName is not null;
}

/// <summary>밤사이 정산 수령함 수령 결과.</summary>
public readonly record struct OfflineClaimResult(
    double OfflineSeconds,
    double FuelToTank,
    double FuelToSurplus,
    double GearsClaimed,
    bool RestartedFromStall);

/// <summary>
/// 실시간 경제·운행 코어 시뮬레이션 엔진(Godot/Windows 비의존).
/// GDD 4.4절과 tools/economy_sim.py의 공식을 초 단위 연속 틱으로 실행한다.
/// Phase 3A 확장: SectionStops, MaxUnlockedSection, AdvanceSection, CrewMember/AddCrew,
/// SpendGears, 해석적 ApplyOffline/수령함, TrainStateSnapshot 직렬화 및 도메인 이벤트.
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

    private readonly List<CrewMember> _crew = new();
    private double _innBuffWeightedSum;
    private double _innBuffWeightedSeconds;
    private double[] _lastBuffs = { 1.0, 1.0, 1.0, 1.0 };

    public TrainSimulation(int section = 0)
    {
        Section = Math.Clamp(section, 0, EconomyRules.SectionDistances.Length - 1);
        MaxUnlockedSection = Section;
        FuelTank = TankCapacity;
    }

    public int Section { get; private set; }
    public int MaxUnlockedSection { get; private set; }
    public int CurrentStationIndex { get; private set; }
    public bool IsFirstStop { get; private set; } = true;
    public int TotalStops { get; private set; }
    public int SectionStops { get; private set; }
    public int StallCount { get; private set; }

    public double Coins { get; private set; }
    public double Gears { get; private set; }
    public double FuelTank { get; private set; }
    public double SurplusFuel { get; private set; }
    public double DistanceProgress { get; private set; }

    public TrainMotionState MotionState { get; private set; } = TrainMotionState.Running;
    public double DwellRemainingSeconds { get; private set; }
    public bool StayOnNextStation { get; private set; }
    public bool IsEventHoldActive { get; private set; }

    public StationArrivalSummary? LastArrival { get; private set; }
    public double ElapsedSeconds { get; private set; }

    // 오프라인(차고 정차) 별도 수령함 (GDD 4.4.8)
    public double PendingOfflineFuel { get; private set; }
    public double PendingOfflineGears { get; private set; }
    public double PendingOfflineSeconds { get; private set; }
    public bool HasPendingOfflineRewards => PendingOfflineFuel > 1e-9 || PendingOfflineGears > 1e-9;

    // 도메인 이벤트 (GameSession / StoryEngine 구독용)
    public event Action<double>? StepElapsed;
    public event Action<StationArrivalEventArgs>? StationArrived;
    public event Action<int>? FuelStalled;
    public event Action<int>? SectionAdvanced;
    public event Action? StateMutated;

    public IReadOnlyList<TrainCar> CarsOf(ZoneType zone) => _cars[zone];
    public IReadOnlyList<CrewMember> Crew => _crew;

    /// <summary>배치 정산 완료된 사연 승무원 수(무료 첫 승무원 포함, M2).</summary>
    public int SettledStoryCrewCount => _crew.Count(c => c.Kind == CrewKind.Story && c.IsPlacementSettled);

    /// <summary>다음 사연 승무원 최초 배치 비용(첫 승무원 0G, 2번째 160G, 3번째 256G).</summary>
    public double NextStoryCrewPlacementCost => EconomyRules.CrewPlacementCost(SettledStoryCrewCount);

    public int RequiredStopsForCurrentSection => EconomyRules.RequiredSectionStops(Section);
    public bool CanAdvanceSection => MaxUnlockedSection < EconomyRules.SectionDistances.Length - 1;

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
        if (double.IsNaN(dtSeconds) || double.IsInfinity(dtSeconds) || dtSeconds <= 0) return;
        if (groupMultipliers is null || groupMultipliers.Length != 4)
            throw new ArgumentException("groupMultipliers must have length 4.", nameof(groupMultipliers));

        // L-10: NaN/Infinity/음수 버프 유입 차단 (경제 상태 NaN 오염 방지)
        for (int i = 0; i < 4; i++)
        {
            double m = groupMultipliers[i];
            if (double.IsNaN(m) || double.IsInfinity(m) || m < 0.0)
                throw new ArgumentOutOfRangeException(nameof(groupMultipliers), $"groupMultipliers[{i}] must be a non-negative finite number.");
        }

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
        bool stalledNow = false;

        switch (MotionState)
        {
            case TrainMotionState.DockedAtStation:
                if (DwellRemainingSeconds > 0)
                    DwellRemainingSeconds = Math.Max(0.0, DwellRemainingSeconds - dtSeconds);
                if (DwellRemainingSeconds <= 0 && !IsEventHoldActive)
                {
                    DwellRemainingSeconds = 0;
                    MotionState = StayOnNextStation
                        ? TrainMotionState.StayingAtStation
                        : TrainMotionState.Running;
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
                    stalledNow = true;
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

        if (stalledNow)
        {
            FuelStalled?.Invoke(StallCount);
            StateMutated?.Invoke();
        }

        // H-1: 매 1초 스텝 경과 이벤트를 정류장 도착 판정 전에 발행해 큰 dt에서도 시간/정차 순서를 보장
        StepElapsed?.Invoke(ElapsedSeconds);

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
        SectionStops++;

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

        StationArrived?.Invoke(new StationArrivalEventArgs(Section, SectionStops, TotalStops, arrivalStation, LastArrival));
        StateMutated?.Invoke();
    }

    /// <summary>
    /// 다음 구간을 개통하고 새 구간 출발 상태로 전환한다(L1: 첫 도착 역이 0번 역이 되도록 CurrentStationIndex = count - 1 설정).
    /// 이미 마지막 구간(6)이면 false를 반환하며 상태를 바꾸지 않는다.
    /// </summary>
    public bool AdvanceSection()
    {
        if (!CanAdvanceSection) return false;

        MaxUnlockedSection++;
        Section = MaxUnlockedSection;
        SectionStops = 0;
        DistanceProgress = 0.0;
        IsFirstStop = false;
        CurrentStationIndex = EconomyRules.SectionStationCounts[Section] - 1;
        _innBuffWeightedSum = 0.0;
        _innBuffWeightedSeconds = 0.0;

        IsEventHoldActive = false;

        if (MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)
        {
            MotionState = TrainMotionState.Running;
            DwellRemainingSeconds = 0.0;
            StayOnNextStation = false;
        }

        SectionAdvanced?.Invoke(Section);
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>
    /// 이벤트 역 대화 소비가 끝날 때까지 정차를 연장한다(H1 'B 변형': DockedAtStation과 StayOnNextStation 보존).
    /// </summary>
    public void EnterEventHold()
    {
        if (MotionState is not (TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation))
            return;
        if (IsEventHoldActive) return;

        IsEventHoldActive = true;
        StateMutated?.Invoke();
    }

    /// <summary>
    /// 이벤트 역 정차 연장을 해제한다(M4: 비활성 시 no-op).
    /// 정차 타이머가 이미 만료된 상태면 StayOnNextStation에 따라 즉시 StayingAtStation 또는 Running으로 전환한다.
    /// </summary>
    public void ReleaseEventHold()
    {
        if (!IsEventHoldActive) return;

        IsEventHoldActive = false;
        if (MotionState == TrainMotionState.DockedAtStation)
        {
            if (DwellRemainingSeconds <= 0.0)
            {
                DwellRemainingSeconds = 0.0;
                MotionState = StayOnNextStation
                    ? TrainMotionState.StayingAtStation
                    : TrainMotionState.Running;
            }
        }
        else if (MotionState == TrainMotionState.StayingAtStation && !StayOnNextStation)
        {
            MotionState = TrainMotionState.Running;
        }

        StateMutated?.Invoke();
    }

    /// <summary>머무르기 토글. 이벤트 대화 홀드 중에는 출발시키지 않고 대화 후 머무름 예약만 토글한다(11.3절).</summary>
    public void ToggleStay()
    {
        if (IsEventHoldActive)
        {
            StayOnNextStation = !StayOnNextStation;
            StateMutated?.Invoke();
            return;
        }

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
        StateMutated?.Invoke();
    }

    /// <summary>정차·머무르기·이벤트 홀드 중 즉시 출발한다.</summary>
    public void DepartNow()
    {
        if (MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)
        {
            IsEventHoldActive = false;
            StayOnNextStation = false;
            DwellRemainingSeconds = 0;
            MotionState = TrainMotionState.Running;
            StateMutated?.Invoke();
        }
        else if (IsEventHoldActive)
        {
            IsEventHoldActive = false;
            StateMutated?.Invoke();
        }
    }

    public bool CanUpgrade(ZoneType zone, int carIndex)
    {
        var list = _cars[zone];
        if (carIndex < 0 || carIndex >= list.Count) return false;
        var car = list[carIndex];
        if (car.Level >= EconomyRules.MaxLevel(zone, MaxUnlockedSection)) return false;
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
        StateMutated?.Invoke();
        return true;
    }

    public bool CanAddCar(ZoneType zone)
    {
        if (zone == ZoneType.Engine) return false;
        var list = _cars[zone];
        if (list.Count >= EconomyRules.MaxCars(zone, MaxUnlockedSection)) return false;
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
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>시설 업그레이드 1회 실행 시 비용과 전후 수치를 시뮬레이션 상태 변경 없이 계산한다.</summary>
    public UpgradePreview GetUpgradePreview(ZoneType zone, int carIndex, double zoneBuff = 1.0)
    {
        if (!Enum.IsDefined(zone))
            throw new ArgumentOutOfRangeException(nameof(zone));
        if (double.IsNaN(zoneBuff) || double.IsInfinity(zoneBuff) || zoneBuff < 0.0)
            throw new ArgumentOutOfRangeException(nameof(zoneBuff), "zoneBuff must be a non-negative finite number.");

        var list = _cars[zone];
        if (carIndex < 0 || carIndex >= list.Count)
            throw new ArgumentOutOfRangeException(nameof(carIndex));

        var car = list[carIndex];
        int currentLevel = car.Level;
        int maxLevel = EconomyRules.MaxLevel(zone, MaxUnlockedSection);
        bool isAtMaxLevel = currentLevel >= maxLevel;
        int nextLevel = isAtMaxLevel ? currentLevel : currentLevel + 1;
        bool isMilestone = !isAtMaxLevel && zone is ZoneType.Inn or ZoneType.Workshop && nextLevel % 5 == 0;

        var (coinCost, gearCost) = isAtMaxLevel
            ? (0.0, 0.0)
            : EconomyRules.UpgradeCost(zone, carIndex, currentLevel);
        bool canAfford = !isAtMaxLevel && Coins + 1e-9 >= coinCost && Gears + 1e-9 >= gearCost;

        double curCarEff = EconomyRules.FacilityMultiplier(zone, currentLevel) * car.CrewMultiplier;
        double nextCarEff = EconomyRules.FacilityMultiplier(zone, nextLevel) * car.CrewMultiplier;
        double curSum = SumZone(zone);
        double nextSum = curSum + (nextCarEff - curCarEff);

        MetricDelta primary;
        MetricDelta[] secondary;

        switch (zone)
        {
            case ZoneType.Fuel:
                primary = new MetricDelta(
                    MetricId.FuelProductionPerMin,
                    EconomyRules.FuelPerMin * curSum * zoneBuff,
                    EconomyRules.FuelPerMin * nextSum * zoneBuff);
                secondary = new[]
                {
                    new MetricDelta(MetricId.CarProductionMultiplier, curCarEff, nextCarEff),
                };
                break;

            case ZoneType.Engine:
                double beforeSpeed = curCarEff * zoneBuff;
                double afterSpeed = nextCarEff * zoneBuff;
                double load = LoadMultiplier;
                double beforeBurn = EconomyRules.FuelPerMin * beforeSpeed * load;
                double afterBurn = EconomyRules.FuelPerMin * afterSpeed * load;
                primary = new MetricDelta(MetricId.TrainSpeedMultiplier, beforeSpeed, afterSpeed);
                secondary = new[]
                {
                    new MetricDelta(MetricId.FuelBurnPerMin, beforeBurn, afterBurn),
                    new MetricDelta(
                        MetricId.RestartFuelThreshold,
                        beforeBurn * EconomyRules.RestartMinutes,
                        afterBurn * EconomyRules.RestartMinutes),
                };
                break;

            case ZoneType.Inn:
                primary = new MetricDelta(
                    MetricId.CarSeats,
                    EconomyRules.BaseSeats * curCarEff * zoneBuff,
                    EconomyRules.BaseSeats * nextCarEff * zoneBuff);
                secondary = new[]
                {
                    new MetricDelta(
                        MetricId.TotalSeats,
                        EconomyRules.BaseSeats * curSum,
                        EconomyRules.BaseSeats * nextSum),
                };
                break;

            case ZoneType.Workshop:
                primary = new MetricDelta(
                    MetricId.GearProductionPerMin,
                    EconomyRules.GearsPerMin * curSum * zoneBuff,
                    EconomyRules.GearsPerMin * nextSum * zoneBuff);
                secondary = new[]
                {
                    new MetricDelta(
                        MetricId.GearStorageCapacity,
                        EconomyRules.GearsPerMin * curSum * 60.0 * EconomyRules.StoreHours,
                        EconomyRules.GearsPerMin * nextSum * 60.0 * EconomyRules.StoreHours),
                };
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(zone));
        }

        return new UpgradePreview(
            Zone: zone,
            CarIndex: carIndex,
            CurrentLevel: currentLevel,
            NextLevel: nextLevel,
            MaxLevel: maxLevel,
            IsAtMaxLevel: isAtMaxLevel,
            CanAfford: canAfford,
            IsMilestoneLevel: isMilestone,
            CoinCost: coinCost,
            GearCost: gearCost,
            Primary: primary,
            SecondaryEffects: secondary);
    }

    /// <summary>칸 증설 1회 실행 시 비용과 주 산출·하중·연료·저장량 변화를 시뮬레이션 상태 변경 없이 계산한다.</summary>
    public AddCarPreview GetAddCarPreview(ZoneType zone, double zoneBuff = 1.0, double engineBuff = 1.0)
    {
        if (!Enum.IsDefined(zone))
            throw new ArgumentOutOfRangeException(nameof(zone));
        if (double.IsNaN(zoneBuff) || double.IsInfinity(zoneBuff) || zoneBuff < 0.0)
            throw new ArgumentOutOfRangeException(nameof(zoneBuff), "zoneBuff must be a non-negative finite number.");
        if (double.IsNaN(engineBuff) || double.IsInfinity(engineBuff) || engineBuff < 0.0)
            throw new ArgumentOutOfRangeException(nameof(engineBuff), "engineBuff must be a non-negative finite number.");

        if (zone == ZoneType.Engine)
        {
            double speed = SpeedMultiplier(engineBuff);
            return new AddCarPreview(
                Zone: ZoneType.Engine,
                CurrentCarCount: 1,
                NextCarCount: 1,
                MaxCars: 1,
                IsEngineFixed: true,
                IsAtMaxCars: true,
                IsLevelUnlocked: false,
                CanAfford: false,
                CoinCost: 0.0,
                GearCost: 0.0,
                Primary: new MetricDelta(MetricId.TrainSpeedMultiplier, speed, speed),
                SecondaryEffects: Array.Empty<MetricDelta>());
        }

        var list = _cars[zone];
        int curCount = list.Count;
        int maxCars = EconomyRules.MaxCars(zone, MaxUnlockedSection);
        bool isAtMaxCars = curCount >= maxCars;
        bool isLevelUnlocked = list.Any(c => c.Level >= EconomyRules.CarUnlockLevel);
        int nextCount = isAtMaxCars ? curCount : curCount + 1;
        int deltaCars = nextCount - curCount;

        var (coinCost, gearCost) = isAtMaxCars
            ? (0.0, 0.0)
            : EconomyRules.AddCarCost(curCount);
        bool canAfford = !isAtMaxCars && isLevelUnlocked && Coins + 1e-9 >= coinCost && Gears + 1e-9 >= gearCost;

        double curSum = SumZone(zone);
        double nextSum = curSum + deltaCars * EconomyRules.FacilityMultiplier(zone, 1);

        int nonEngine = _cars[ZoneType.Fuel].Count + _cars[ZoneType.Inn].Count + _cars[ZoneType.Workshop].Count;
        double curLoad = 1.0 + EconomyRules.LoadPerExtraCar * Math.Max(0, nonEngine - 3);
        double nextLoad = 1.0 + EconomyRules.LoadPerExtraCar * Math.Max(0, nonEngine + deltaCars - 3);

        double engineSpeed = SpeedMultiplier(engineBuff);
        double curBurn = EconomyRules.FuelPerMin * engineSpeed * curLoad;
        double nextBurn = EconomyRules.FuelPerMin * engineSpeed * nextLoad;
        double curTankCap = EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours * curLoad;
        double nextTankCap = EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours * nextLoad;

        MetricDelta primary = zone switch
        {
            ZoneType.Fuel => new MetricDelta(
                MetricId.FuelProductionPerMin,
                EconomyRules.FuelPerMin * curSum * zoneBuff,
                EconomyRules.FuelPerMin * nextSum * zoneBuff),
            ZoneType.Inn => new MetricDelta(
                MetricId.TotalSeats,
                EconomyRules.BaseSeats * curSum * zoneBuff,
                EconomyRules.BaseSeats * nextSum * zoneBuff),
            ZoneType.Workshop => new MetricDelta(
                MetricId.GearProductionPerMin,
                EconomyRules.GearsPerMin * curSum * zoneBuff,
                EconomyRules.GearsPerMin * nextSum * zoneBuff),
            _ => throw new ArgumentOutOfRangeException(nameof(zone)),
        };

        var secondaryList = new List<MetricDelta>
        {
            new MetricDelta(MetricId.LoadMultiplier, curLoad, nextLoad),
            new MetricDelta(MetricId.FuelBurnPerMin, curBurn, nextBurn),
            new MetricDelta(MetricId.FuelTankCapacity, curTankCap, nextTankCap),
        };

        if (zone == ZoneType.Workshop)
        {
            secondaryList.Add(new MetricDelta(
                MetricId.GearStorageCapacity,
                EconomyRules.GearsPerMin * curSum * 60.0 * EconomyRules.StoreHours,
                EconomyRules.GearsPerMin * nextSum * 60.0 * EconomyRules.StoreHours));
        }

        return new AddCarPreview(
            Zone: zone,
            CurrentCarCount: curCount,
            NextCarCount: nextCount,
            MaxCars: maxCars,
            IsEngineFixed: false,
            IsAtMaxCars: isAtMaxCars,
            IsLevelUnlocked: isLevelUnlocked,
            CanAfford: canAfford,
            CoinCost: coinCost,
            GearCost: gearCost,
            Primary: primary,
            SecondaryEffects: secondaryList);
    }

    /// <summary>역 정차 중 연료를 수동 구매한다. 실제 구매된 연료량을 반환한다.</summary>
    public double TryBuyFuel(double requestedAmount)
    {
        if (requestedAmount <= 0 || double.IsNaN(requestedAmount) || double.IsInfinity(requestedAmount)) return 0.0;
        if (MotionState is not (TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)) return 0.0;
        double room = Math.Max(0.0, TankCapacity - FuelTank);
        if (room <= 0) return 0.0;
        double price = CurrentFuelBuyPrice;
        double affordable = Coins / price;
        double bought = Math.Min(requestedAmount, Math.Min(room, affordable));
        if (bought <= 0) return 0.0;
        FuelTank += bought;
        Coins = Math.Max(0.0, Coins - bought * price);
        StateMutated?.Invoke();
        return bought;
    }

    /// <summary>톱니 소비 가능 여부 검사.</summary>
    public bool CanSpendGears(double amount) =>
        amount > 0.0 && !double.IsNaN(amount) && !double.IsInfinity(amount) && Gears + 1e-9 >= amount;

    /// <summary>감정 조율 장치 등 외부 소비처에서 톱니를 안전하게 차감한다.</summary>
    public SpendResult SpendGears(double amount)
    {
        if (double.IsNaN(amount) || double.IsInfinity(amount) || amount <= 0.0)
            return new SpendResult(false, SpendFailureReason.InvalidAmount, 0.0, Gears);
        if (Gears + 1e-9 < amount)
            return new SpendResult(false, SpendFailureReason.InsufficientGears, 0.0, Gears);

        Gears = Math.Max(0.0, Gears - amount);
        StateMutated?.Invoke();
        return new SpendResult(true, SpendFailureReason.None, amount, Gears);
    }

    /// <summary>
    /// 승무원을 합류시킨다(중복 ID 차단).
    /// 오너 결정 2: 첫 사연 승무원(비용 0G)은 autoAssignIfFree=true일 때 추천 슬롯에 즉시 무료 배치(IsPlacementSettled=true)한다.
    /// </summary>
    public bool AddCrew(string id, string name, CrewKind kind = CrewKind.Story, bool autoAssignIfFree = true)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        if (_crew.Any(c => string.Equals(c.Id, id, StringComparison.Ordinal))) return false;

        var member = new CrewMember(id, name, kind);
        _crew.Add(member);

        bool assigned = false;
        if (autoAssignIfFree && kind == CrewKind.Story && NextStoryCrewPlacementCost <= 0.0)
        {
            if (SuggestCrewSlot(CrewKind.Story) is { } slot)
                assigned = TryAssignCrew(id, slot.Zone, slot.CarIndex) == CrewAssignResult.Success;
        }

        // L-3: 무료 자동 배치가 실패하거나 빈 슬롯이 없어도 승무원 추가 dirty 신호는 반드시 발행
        if (!assigned)
            StateMutated?.Invoke();
        return true;
    }

    /// <summary>승무원을 지정 칸에 배치(또는 재배치)한다. 최초 배치 시 IsPlacementSettled=true로 고정(M2, L-2).</summary>
    public CrewAssignResult TryAssignCrew(string crewId, ZoneType zone, int carIndex)
    {
        var member = _crew.FirstOrDefault(c => string.Equals(c.Id, crewId, StringComparison.Ordinal));
        if (member is null) return CrewAssignResult.NotFound;

        var carList = _cars[zone];
        if (carIndex < 0 || carIndex >= carList.Count) return CrewAssignResult.InvalidCar;
        if (member.AssignedZone == zone && member.AssignedCarIndex == carIndex)
            return CrewAssignResult.AlreadyAssignedHere;

        int maxPerCar = member.Kind == CrewKind.Story ? EconomyRules.MaxStoryCrewPerCar : EconomyRules.MaxGeneralCrewPerCar;
        int currentInCar = _crew.Count(c => c != member && c.Kind == member.Kind && c.AssignedZone == zone && c.AssignedCarIndex == carIndex);
        if (currentInCar >= maxPerCar) return CrewAssignResult.CarSlotFull;

        if (member.Kind == CrewKind.Story && !member.IsPlacementSettled)
        {
            double cost = NextStoryCrewPlacementCost;
            if (cost > 0.0 && Coins + 1e-9 < cost)
                return CrewAssignResult.InsufficientCoins;
            Coins = Math.Max(0.0, Coins - cost);
            member.IsPlacementSettled = true;
        }

        member.AssignedZone = zone;
        member.AssignedCarIndex = carIndex;
        RecalculateCarCrewCounts();
        StateMutated?.Invoke();
        return CrewAssignResult.Success;
    }

    /// <summary>승무원을 칸에서 내려 대기 상태로 돌린다(IsPlacementSettled 유지, 비용 환불 없음).</summary>
    public bool UnassignCrew(string crewId)
    {
        var member = _crew.FirstOrDefault(c => string.Equals(c.Id, crewId, StringComparison.Ordinal));
        if (member is null || !member.IsAssigned) return false;

        member.AssignedZone = null;
        member.AssignedCarIndex = null;
        RecalculateCarCrewCounts();
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>GDD 4.4.6 우선순위(기관실 → 여관 → 공방 → 연료실, 승무원 적은 구역·앞 칸)로 추천 슬롯 반환.</summary>
    public (ZoneType Zone, int CarIndex)? SuggestCrewSlot(CrewKind kind = CrewKind.Story)
    {
        int maxPerCar = kind == CrewKind.Story ? EconomyRules.MaxStoryCrewPerCar : EconomyRules.MaxGeneralCrewPerCar;
        ZoneType? bestZone = null;
        int bestZoneTotal = int.MaxValue;

        foreach (var zone in EconomyRules.DefaultCrewZoneOrder)
        {
            var cars = _cars[zone];
            bool hasOpen = cars.Any(c => (kind == CrewKind.Story ? c.StoryCrew : c.GeneralCrew) < maxPerCar);
            if (!hasOpen) continue;

            int total = cars.Sum(c => kind == CrewKind.Story ? c.StoryCrew : c.GeneralCrew);
            if (total < bestZoneTotal)
            {
                bestZoneTotal = total;
                bestZone = zone;
            }
        }

        if (bestZone is not { } z) return null;
        var list = _cars[z];
        int bestIdx = -1;
        int bestCarCount = int.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            int count = kind == CrewKind.Story ? list[i].StoryCrew : list[i].GeneralCrew;
            if (count < maxPerCar && count < bestCarCount)
            {
                bestCarCount = count;
                bestIdx = i;
            }
        }
        return bestIdx >= 0 ? (z, bestIdx) : null;
    }

    /// <summary>
    /// 차고 정차(오프라인) 경과 시간을 해석적으로 정산해 별도 수령함에 적립한다(GDD 4.4.8, L4).
    /// ElapsedSeconds·TotalStops·SectionStops·Coins는 변경하지 않으며, 누적 12시간 상한을 강제한다.
    /// </summary>
    public OfflineSettlement ApplyOffline(double elapsedSeconds, bool autoClaim = false)
    {
        if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds <= 0.0)
            return new OfflineSettlement(elapsedSeconds, 0.0, 0.0, 0.0, false);

        double remainingCap = Math.Max(0.0, EconomyRules.OfflineMaxSeconds - PendingOfflineSeconds);
        double applied = Math.Min(elapsedSeconds, remainingCap);
        bool wasCapped = elapsedSeconds > remainingCap + 1e-9;

        double mins = applied / 60.0;
        double fuel = FuelProductionPerMin(1.0) * mins * EconomyRules.OfflineProductionRate;
        double gears = GearProductionPerMin(1.0) * mins * EconomyRules.OfflineProductionRate;

        PendingOfflineFuel += fuel;
        PendingOfflineGears += gears;
        PendingOfflineSeconds += applied;

        if (autoClaim)
            ClaimOfflineRewards();
        else if (applied > 0.0)
            StateMutated?.Invoke();

        return new OfflineSettlement(elapsedSeconds, applied, fuel, gears, wasCapped);
    }

    /// <summary>
    /// 수령함에 쌓인 오프라인 보상을 반영하고 수령함(PendingOfflineSeconds 포함)을 0으로 초기화한다(L4).
    /// 톱니는 창고 상한을 무시하고 지급되며, 연료는 탱크 우선 → 초과분 SurplusFuel 적립.
    /// </summary>
    public OfflineClaimResult ClaimOfflineRewards()
    {
        if (!HasPendingOfflineRewards && PendingOfflineSeconds <= 0.0)
            return new OfflineClaimResult(0.0, 0.0, 0.0, 0.0, false);

        double secs = PendingOfflineSeconds;
        double fuel = PendingOfflineFuel;
        double gears = PendingOfflineGears;

        Gears += gears;
        double room = Math.Max(0.0, TankCapacity - FuelTank);
        double toTank = Math.Min(fuel, room);
        double toSurplus = Math.Max(0.0, fuel - toTank);
        FuelTank += toTank;
        SurplusFuel += toSurplus;

        PendingOfflineFuel = 0.0;
        PendingOfflineGears = 0.0;
        PendingOfflineSeconds = 0.0;

        bool restarted = false;
        double baseRestartNeed = FuelBurnPerMin(1.0) * EconomyRules.RestartMinutes;
        if (MotionState == TrainMotionState.StalledOutOfFuel && FuelTank + 1e-9 >= baseRestartNeed)
        {
            MotionState = TrainMotionState.Running;
            restarted = true;
        }

        StateMutated?.Invoke();
        return new OfflineClaimResult(secs, toTank, toSurplus, gears, restarted);
    }

    /// <summary>현재 시뮬레이션 상태를 직렬화 가능한 스냅샷으로 캡처한다.</summary>
    public TrainStateSnapshot CaptureSnapshot()
    {
        var cars = new List<TrainCarSnapshot>();
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            foreach (var car in _cars[zone])
                cars.Add(new TrainCarSnapshot(zone, car.Level));
        }

        var crew = _crew.Select(c => new CrewMemberSnapshot(
            c.Id, c.Name, c.Kind, c.IsPlacementSettled, c.AssignedZone, c.AssignedCarIndex)).ToList();

        return new TrainStateSnapshot
        {
            Section = Section,
            MaxUnlockedSection = MaxUnlockedSection,
            CurrentStationIndex = CurrentStationIndex,
            IsFirstStop = IsFirstStop,
            TotalStops = TotalStops,
            SectionStops = SectionStops,
            StallCount = StallCount,
            Coins = SnapshotJson.SanitizeNonNegative(Coins),
            Gears = SnapshotJson.SanitizeNonNegative(Gears),
            FuelTank = SnapshotJson.SanitizeNonNegative(FuelTank),
            SurplusFuel = SnapshotJson.SanitizeNonNegative(SurplusFuel),
            DistanceProgress = SnapshotJson.SanitizeNonNegative(DistanceProgress),
            MotionState = MotionState,
            DwellRemainingSeconds = SnapshotJson.SanitizeNonNegative(DwellRemainingSeconds),
            StayOnNextStation = StayOnNextStation,
            ElapsedSeconds = SnapshotJson.SanitizeNonNegative(ElapsedSeconds),
            InnBuffWeightedSum = SnapshotJson.SanitizeNonNegative(_innBuffWeightedSum),
            InnBuffWeightedSeconds = SnapshotJson.SanitizeNonNegative(_innBuffWeightedSeconds),
            PendingOfflineFuel = SnapshotJson.SanitizeNonNegative(PendingOfflineFuel),
            PendingOfflineGears = SnapshotJson.SanitizeNonNegative(PendingOfflineGears),
            PendingOfflineSeconds = SnapshotJson.SanitizeNonNegative(PendingOfflineSeconds),
            Cars = cars,
            Crew = crew,
            LastArrival = LastArrival,
        };
    }

    /// <summary>스냅샷으로부터 새 TrainSimulation을 안전하게 복원한다(경계·손상 값 보정 포함).</summary>
    public static TrainSimulation FromSnapshot(TrainStateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        int maxSecIndex = EconomyRules.SectionDistances.Length - 1;
        int maxUnlocked = Math.Clamp(Math.Max(snapshot.MaxUnlockedSection, snapshot.Section), 0, maxSecIndex);
        int section = Math.Clamp(snapshot.Section, 0, maxUnlocked);

        var sim = new TrainSimulation(section)
        {
            MaxUnlockedSection = maxUnlocked,
            IsFirstStop = snapshot.IsFirstStop,
            TotalStops = Math.Max(0, snapshot.TotalStops),
            SectionStops = Math.Max(0, snapshot.SectionStops),
            StallCount = Math.Max(0, snapshot.StallCount),
            Coins = SnapshotJson.SanitizeNonNegative(snapshot.Coins),
            Gears = SnapshotJson.SanitizeNonNegative(snapshot.Gears),
            SurplusFuel = SnapshotJson.SanitizeNonNegative(snapshot.SurplusFuel),
            DistanceProgress = SnapshotJson.SanitizeNonNegative(snapshot.DistanceProgress),
            MotionState = Enum.IsDefined(snapshot.MotionState) ? snapshot.MotionState : TrainMotionState.Running,
            DwellRemainingSeconds = SnapshotJson.SanitizeNonNegative(snapshot.DwellRemainingSeconds),
            StayOnNextStation = snapshot.StayOnNextStation,
            ElapsedSeconds = SnapshotJson.SanitizeNonNegative(snapshot.ElapsedSeconds),
            _innBuffWeightedSum = SnapshotJson.SanitizeNonNegative(snapshot.InnBuffWeightedSum),
            _innBuffWeightedSeconds = SnapshotJson.SanitizeNonNegative(snapshot.InnBuffWeightedSeconds),
            PendingOfflineFuel = SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineFuel),
            PendingOfflineGears = SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineGears),
            PendingOfflineSeconds = Math.Min(EconomyRules.OfflineMaxSeconds, SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineSeconds)),
            LastArrival = snapshot.LastArrival,
        };

        int stationCount = EconomyRules.SectionStationCounts[section];
        sim.CurrentStationIndex = ((snapshot.CurrentStationIndex % stationCount) + stationCount) % stationCount;

        // 칸 복원 (4대 구역 각 최소 1칸, 기관실 정확히 1칸, 레벨 상한 클램프)
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
            sim._cars[zone].Clear();

        if (snapshot.Cars is not null)
        {
            foreach (var c in snapshot.Cars)
            {
                if (c is null || !Enum.IsDefined(c.Zone)) continue;
                var list = sim._cars[c.Zone];
                if (c.Zone == ZoneType.Engine && list.Count >= 1) continue;
                int maxCars = EconomyRules.MaxCars(c.Zone, maxUnlocked);
                if (list.Count >= maxCars) continue;
                int maxLv = EconomyRules.MaxLevel(c.Zone, maxUnlocked);
                list.Add(new TrainCar(c.Zone, Math.Clamp(c.Level, 1, maxLv)));
            }
        }
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            if (sim._cars[zone].Count == 0)
                sim._cars[zone].Add(new TrainCar(zone, 1));
        }

        // 승무원 복원 (null/중복 ID 제외, 범위·슬롯 초과 배치는 미배치로 안전 강등)
        var seenCrew = new HashSet<string>(StringComparer.Ordinal);
        if (snapshot.Crew is not null)
        {
            foreach (var c in snapshot.Crew)
            {
                if (c is null || string.IsNullOrWhiteSpace(c.Id) || !seenCrew.Add(c.Id)) continue;
                var kind = Enum.IsDefined(c.Kind) ? c.Kind : CrewKind.Story;
                var member = new CrewMember(c.Id, c.Name, kind)
                {
                    IsPlacementSettled = c.IsPlacementSettled,
                };

                if (c.AssignedZone is { } az && Enum.IsDefined(az) && c.AssignedCarIndex is { } ai)
                {
                    var carList = sim._cars[az];
                    int maxPerCar = kind == CrewKind.Story ? EconomyRules.MaxStoryCrewPerCar : EconomyRules.MaxGeneralCrewPerCar;
                    int existingInCar = sim._crew.Count(x => x.Kind == kind && x.AssignedZone == az && x.AssignedCarIndex == ai);
                    if (ai >= 0 && ai < carList.Count && existingInCar < maxPerCar)
                    {
                        member.AssignedZone = az;
                        member.AssignedCarIndex = ai;
                    }
                }

                sim._crew.Add(member);
            }
        }

        sim.RecalculateCarCrewCounts();
        sim.FuelTank = Math.Clamp(SnapshotJson.SanitizeNonNegative(snapshot.FuelTank), 0.0, sim.TankCapacity);
        return sim;
    }

    /// <summary>테스트·개발용 자원 지급.</summary>
    public void GrantResources(double coins, double gears)
    {
        if (coins > 0 && !double.IsNaN(coins) && !double.IsInfinity(coins)) Coins += coins;
        if (gears > 0 && !double.IsNaN(gears) && !double.IsInfinity(gears)) Gears += gears;
    }

    /// <summary>테스트용 탱크 설정.</summary>
    public void SetFuelTank(double amount) => FuelTank = Math.Clamp(amount, 0.0, TankCapacity);

    /// <summary>DevJumps 전용 구간 진행률 설정(L2: 프로덕션 공개 API 표면 보호를 위해 internal 제한).</summary>
    internal void SetLegProgressRatioForDev(double ratio)
    {
        if (double.IsNaN(ratio) || double.IsInfinity(ratio))
            throw new ArgumentOutOfRangeException(nameof(ratio));
        double clamped = Math.Clamp(ratio, 0.0, 0.9999);
        DistanceProgress = CurrentLegDistance * clamped;
        StateMutated?.Invoke();
    }

    /// <summary>DevJumps 전용: 정차·머무르기·연료 정지 상태를 주행 가능 상태로 정리한다.</summary>
    internal void EnsureRunningForDev()
    {
        if (MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)
        {
            IsEventHoldActive = false;
            StayOnNextStation = false;
            DwellRemainingSeconds = 0.0;
            MotionState = TrainMotionState.Running;
        }
        else if (MotionState == TrainMotionState.StalledOutOfFuel)
        {
            double minFuel = Math.Max(TankCapacity * 0.5, RestartFuelThreshold + 30.0);
            FuelTank = Math.Clamp(Math.Max(FuelTank, minFuel), 0.0, TankCapacity);
            MotionState = TrainMotionState.Running;
        }
    }

    private void RecalculateCarCrewCounts()
    {
        foreach (var list in _cars.Values)
        {
            foreach (var car in list)
            {
                car.StoryCrew = 0;
                car.GeneralCrew = 0;
            }
        }

        foreach (var member in _crew)
        {
            if (member.AssignedZone is not { } z || member.AssignedCarIndex is not { } idx) continue;
            var list = _cars[z];
            if (idx < 0 || idx >= list.Count) continue;
            if (member.Kind == CrewKind.Story) list[idx].StoryCrew++;
            else list[idx].GeneralCrew++;
        }
    }

    private double SumZone(ZoneType zone) =>
        _cars[zone].Sum(c => EconomyRules.FacilityMultiplier(zone, c.Level) * c.CrewMultiplier);
}
