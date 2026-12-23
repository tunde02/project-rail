using DesktopRail.Core.Story;

namespace DesktopRail.Core;

/// <summary>
/// 실시간 경제·운행 코어 시뮬레이션 엔진(Godot/Windows 비의존).
/// GDD 4.4절과 tools/economy_sim.py의 공식을 초 단위 연속 틱으로 실행한다.
/// Phase 3A 확장: SectionStops, MaxUnlockedSection, AdvanceSection, CrewMember/AddCrew,
/// SpendGears, 해석적 ApplyOffline/수령함, TrainStateSnapshot 직렬화 및 도메인 이벤트.
/// </summary>
public sealed partial class TrainSimulation : IStoryHost
{
    private readonly Dictionary<ZoneType, ZoneState> _zones = new()
    {
        [ZoneType.Fuel] = new ZoneState(ZoneType.Fuel),
        [ZoneType.Engine] = new ZoneState(ZoneType.Engine),
        [ZoneType.Inn] = new ZoneState(ZoneType.Inn),
        [ZoneType.Workshop] = new ZoneState(ZoneType.Workshop),
    };

    private readonly CrewRoster _roster;
    private double _innBuffWeightedSum;
    private double _innBuffWeightedSeconds;
    private double[] _lastBuffs = { 1.0, 1.0, 1.0, 1.0 };

    public TrainSimulation(int section = 0)
    {
        _roster = new CrewRoster(_zones);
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
    public double SurplusGears { get; private set; }
    public double DistanceProgress { get; private set; }

    /// <summary>평생 누적 운행 거리(정차 사이 거리 단위). 누적 통계가 이 값을 파생해 쓴다(COMPANION_V2_TECH 7.1절).</summary>
    public double TotalDistanceUnits { get; private set; }

    // 정지 경과·사유와 기상 조율기 예열 상태(COMPANION_V2_TECH 2.2·2.3·8.1절, 단위 ②에서 동작 연결).
    public double StallElapsedSeconds { get; private set; }
    public StallReason CurrentStallReason { get; private set; } = StallReason.None;
    public double OverloadRemainingSeconds { get; private set; }
    public DesktopRail.Core.Companion.WeatherKind? PendingTunedWeather { get; private set; }

    private readonly HashSet<ZoneType> _queuedCabinZones = new();
    public IReadOnlySet<ZoneType> QueuedCabinZones => _queuedCabinZones;
    public bool IsCabinQueued(ZoneType zone) => _queuedCabinZones.Contains(zone);

    public TrainMotionState MotionState { get; private set; } = TrainMotionState.Running;
    public double DwellRemainingSeconds { get; private set; }
    public bool StayOnNextStation { get; private set; }

    public StationArrivalSummary? LastArrival { get; private set; }
    public double ElapsedSeconds { get; private set; }

    // 오프라인(차고 정차) 별도 수령함 (GDD 4.4.8, 2026-11-27 B안: 연료·톱니·금화 모두 50% 정산)
    public double PendingOfflineFuel { get; private set; }
    public double PendingOfflineGears { get; private set; }
    public double PendingOfflineCoins { get; private set; }
    public double PendingOfflineSeconds { get; private set; }
    public bool HasPendingOfflineRewards => PendingOfflineFuel > 1e-9 || PendingOfflineGears > 1e-9 || PendingOfflineCoins > 1e-9;

    // 도메인 이벤트 (GameSession / StoryEngine 구독용)
    public event Action<double>? StepElapsed;
    public event Action<StationArrivalEventArgs>? StationArrived;
    public event Action? TrainDeparted;
    public event Action<int>? FuelStalled;
    public event Action<int>? SectionAdvanced;
    public event Action<ZoneType, bool>? CabinQueueProcessed;
    public event Action? StateMutated;

    /// <summary>기상 조율기 예열이 끝나 조율 기상이 열릴 때(냉각 정차·역 도착·오프라인 확정 공통, COMPANION_V2_TECH 2.3절).</summary>
    public event Action<DesktopRail.Core.Companion.WeatherKind>? WeatherTunerTriggered;

    /// <summary>예열이 주행 중에 끝나 냉각 정차했을 때. FuelStalled와 달리 StallCount를 올리지 않는다(2.3절 4항).</summary>
    public event Action<DesktopRail.Core.Companion.WeatherKind>? WeatherTunerStalled;

    public ZoneState ZoneOf(ZoneType zone) => _zones[zone];
    public IReadOnlyList<CrewMember> Crew => _roster.Members;

    /// <summary>정류장에 정차(자동 정차 또는 머무르기) 중인지. 선실 증설·연료 구매 가능 조건.</summary>
    public bool IsDockedAtStation => MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;

    /// <summary>배치 정산 완료된 사연 승무원 수(무료 첫 승무원 포함, M2).</summary>
    public int SettledStoryCrewCount => _roster.SettledStoryCrewCount;

    /// <summary>다음 사연 승무원 최초 배치 비용(2026-11-28 오너 결정으로 전면 무료 0G).</summary>
    public double NextStoryCrewPlacementCost => EconomyRules.CrewPlacementCost(SettledStoryCrewCount);

    public int RequiredStopsForCurrentSection => EconomyRules.RequiredSectionStops(Section);
    public bool CanAdvanceSection => MaxUnlockedSection < EconomyRules.SectionDistances.Length - 1;

    /// <summary>외부/내부 뷰 표시 순서(꼬리 → 선두): 공방 → 여관 → 연료실 → 기관실. 그림 칸 수 V만큼 반환한다(A4).</summary>
    public IEnumerable<(ZoneType Zone, int VisualIndex, ZoneState State)> OrderedCars()
    {
        ZoneType[] order = { ZoneType.Workshop, ZoneType.Inn, ZoneType.Fuel, ZoneType.Engine };
        foreach (var zone in order)
        {
            var zs = _zones[zone];
            int visual = zs.VisualCarCount;
            for (int i = 0; i < visual; i++)
                yield return (zone, i, zs);
        }
    }

    /// <summary>화면에 그려지는 전체 그림 칸 수(기관실 1 + 3구역 각 1~4칸 = 최대 13칸).</summary>
    public int TotalVisualCarCount => _zones.Values.Sum(z => z.VisualCarCount);

    /// <summary>기관실을 제외한 3구역의 총 선실 수(초기 3).</summary>
    public int TotalCabinCount => _zones[ZoneType.Fuel].Cabins + _zones[ZoneType.Inn].Cabins + _zones[ZoneType.Workshop].Cabins;

    public double CurrentLegDistance => IsFirstStop ? EconomyRules.FirstStopDistance : EconomyRules.SectionDistances[Section];

    public double LegProgressRatio => Math.Clamp(DistanceProgress / CurrentLegDistance, 0.0, 1.0);

    public int NextStationIndex => IsFirstStop
        ? 0
        : (CurrentStationIndex + 1) % EconomyRules.SectionStationCounts[Section];

    internal Func<int, int, string?>? StationNameResolver { get; set; }
    internal Func<int, string?>? StartStationNameResolver { get; set; }

    private string ResolveStationName(int section, int stationIndex) =>
        StationNameResolver?.Invoke(section, stationIndex) ?? EconomyRules.StationName(section, stationIndex);

    public string CurrentStationName => IsFirstStop
        ? (StartStationNameResolver?.Invoke(Section) ?? "공방 차고선")
        : ResolveStationName(Section, CurrentStationIndex);

    public string NextStationName => ResolveStationName(Section, NextStationIndex);

    public double CurrentFuelBuyPrice => EconomyRules.FuelBuyPrice(CurrentStationIndex);

    public double CurrentGearSellPrice => EconomyRules.GearSellPrice(CurrentStationIndex);

    /// <summary>하중 배율 = 1 + k_C × (기본 3선실 초과 선실 수). 선실 수에 연속 비례한다(PHASE3E_TECH 5.1절).</summary>
    public double LoadMultiplier => 1.0 + EconomyRules.LoadPerExtraCabin * Math.Max(0, TotalCabinCount - 3);

    public double TankCapacity => EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours * LoadMultiplier;

    public double TankRatio => TankCapacity > 0 ? Math.Clamp(FuelTank / TankCapacity, 0.0, 1.0) : 0.0;

    public double FuelProductionPerMin(double fuelBuff = 1.0) =>
        EconomyRules.FuelPerMin * SumZone(ZoneType.Fuel) * fuelBuff;

    public double SpeedMultiplier(double engineBuff = 1.0) =>
        SumZone(ZoneType.Engine) * engineBuff;

    public double FuelBurnPerMin(double engineBuff = 1.0) =>
        EconomyRules.FuelPerMin * SpeedMultiplier(engineBuff) * LoadMultiplier;

    public double GearProductionPerMin(double workshopBuff = 1.0) =>
        EconomyRules.GearsPerMin * SumZone(ZoneType.Workshop) * workshopBuff;

    /// <summary>버프 없는 현재 구간 기본 분당 금화 수입(평균 탑승률 75% + 정차 보너스, 오프라인 50% 정산 기준).</summary>
    public double BaseCoinIncomePerMin()
    {
        double dist = EconomyRules.SectionDistances[Section];
        double baseFare = EconomyRules.BaseSeats * SumZone(ZoneType.Inn) * EconomyRules.BaseOccupancy * dist * EconomyRules.UnitFare;
        double stopBonus = EconomyRules.StopBonusBase * dist * Math.Pow(2.0, Section);
        double cycleMins = (dist * EconomyRules.BaseStopMinutes) / SpeedMultiplier(1.0) + (EconomyRules.DwellSeconds / 60.0);
        return cycleMins > 1e-9 ? (baseFare + stopBonus) / cycleMins : 0.0;
    }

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

        // 톱니 생산(정차·정지 중에도 계속 생산; 창고 3시간분 초과분은 SurplusGears에 적립해 다음 역에서 자동 판매, 2026-11-28 오너 결정)
        double producedGears = GearProductionPerMin(groupMultipliers[3]) * dtMin;
        double gearCap = GearStorageCapacity;
        double gearRoom = Math.Max(0.0, gearCap - Gears);
        double toStore = Math.Min(producedGears, gearRoom);
        Gears += toStore;
        double overflowGears = producedGears - toStore;
        if (overflowGears > 1e-12)
            SurplusGears += overflowGears;

        // 연료 생산
        double producedFuel = FuelProductionPerMin(groupMultipliers[0]) * dtMin;
        double burnedFuel = 0.0;
        bool stalledNow = false;
        DesktopRail.Core.Companion.WeatherKind? tunerStallKind = null;

        switch (MotionState)
        {
            case TrainMotionState.DockedAtStation:
                if (DwellRemainingSeconds > 0)
                    DwellRemainingSeconds = Math.Max(0.0, DwellRemainingSeconds - dtSeconds);
                if (DwellRemainingSeconds <= 0)
                {
                    DwellRemainingSeconds = 0;
                    TransitionTo(StayOnNextStation
                        ? TrainMotionState.StayingAtStation
                        : TrainMotionState.Running);
                }
                break;

            case TrainMotionState.StayingAtStation:
                break;

            case TrainMotionState.StalledOutOfFuel:
                // COMPANION_V2_TECH 2.2절: 최소 3분 정차와 재출발 연료(10분분)를 모두 채워야 출발한다.
                StallElapsedSeconds += dtSeconds;
                double restartNeed = FuelBurnPerMin(groupMultipliers[1]) * EconomyRules.RestartMinutes;
                if (StallElapsedSeconds + 1e-9 >= EconomyRules.MinStallSeconds && FuelTank + producedFuel + 1e-9 >= restartNeed)
                    RestartFromStall();
                break;

            case TrainMotionState.Running:
                double speed = SpeedMultiplier(groupMultipliers[1]);
                double need = EconomyRules.FuelPerMin * speed * LoadMultiplier * dtMin;
                bool overloading = IsWeatherTunerWarmingUp;
                if (FuelTank + producedFuel < need)
                {
                    // 예열 중에 연료가 먼저 바닥나도 비용을 낸 조율은 냉각 정차로 끝낸다(일반 연료 정지로 세지 않음).
                    if (overloading)
                        tunerStallKind = EndWeatherTunerWarmup();
                    else
                        stalledNow = true;
                }
                else
                {
                    burnedFuel = need;
                    if (overloading)
                        burnedFuel += StepWeatherTunerOverload(dtSeconds, FuelTank + producedFuel - need, out tunerStallKind);
                    double advanced = speed * (dtMin / EconomyRules.BaseStopMinutes);
                    DistanceProgress += advanced;
                    TotalDistanceUnits += advanced;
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
            TransitionToStalled(StallReason.OutOfFuel);
            FuelStalled?.Invoke(StallCount);
            StateMutated?.Invoke();
        }
        else if (tunerStallKind is { } tunedKind)
        {
            // 예열이 끝난 초에 역에 닿았으면 역 도착이 조율 발동을 맡는다(2차 정지 없음, 2.3절 3항).
            if (DistanceProgress + 1e-9 >= CurrentLegDistance)
            {
                PendingTunedWeather = tunedKind;
                OverloadRemainingSeconds = 0.0;
            }
            else
            {
                TransitionToStalled(StallReason.WeatherTuner);
                WeatherTunerTriggered?.Invoke(tunedKind);
                WeatherTunerStalled?.Invoke(tunedKind);
                StateMutated?.Invoke();
            }
        }

        // H-1: 매 1초 스텝 경과 이벤트를 정류장 도착 판정 전에 발행해 큰 dt에서도 시간/정차 순서를 보장
        StepElapsed?.Invoke(ElapsedSeconds);

        // 정류장 도착 판정
        if (MotionState == TrainMotionState.Running && DistanceProgress + 1e-9 >= CurrentLegDistance)
            ArriveAtStation();
    }

    /// <summary>
    /// 운행 상태를 전환한다(출발 기적 등 전환 시점 훅의 단일 지점, PHASE3D_TECH 6.1절).
    /// 정상 출발(DockedAtStation/StayingAtStation → Running)일 때만 TrainDeparted를 발행한다.
    /// 연료 정지 회복(StalledOutOfFuel → Running)과 개발 점프(emitDeparted: false)에서는 내지 않는다.
    /// </summary>
    private void TransitionTo(TrainMotionState next, bool emitDeparted = true)
    {
        var prev = MotionState;
        MotionState = next;
        if (emitDeparted
            && prev is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation
            && next == TrainMotionState.Running)
        {
            TrainDeparted?.Invoke();
        }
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
        double gearCoins = SurplusGears * EconomyRules.GearSellPrice(arrivalStation);

        Coins += fare + fuelCoins + gearCoins;
        SurplusFuel = 0.0;
        SurplusGears = 0.0;
        _innBuffWeightedSum = 0.0;
        _innBuffWeightedSeconds = 0.0;

        DistanceProgress = 0.0;
        IsFirstStop = false;
        CurrentStationIndex = arrivalStation;
        TotalStops++;
        SectionStops++;

        LastArrival = new StationArrivalSummary(
            ResolveStationName(Section, arrivalStation),
            fare,
            fuelCoins,
            occRate,
            avgInnBuff,
            gearCoins);

        if (StayOnNextStation)
        {
            TransitionTo(TrainMotionState.StayingAtStation);
            DwellRemainingSeconds = 0;
        }
        else
        {
            TransitionTo(TrainMotionState.DockedAtStation);
            DwellRemainingSeconds = EconomyRules.DwellSeconds;
        }

        // COMPANION_V2_TECH 2.3절 3항: 예열 중 역에 닿으면 역 정차를 조율 정차로 인정해 즉시 발동한다(남은 탱크 유지, 2차 정지 없음).
        if (PendingTunedWeather is { } tunedKind)
        {
            OverloadRemainingSeconds = 0.0;
            PendingTunedWeather = null;
            WeatherTunerTriggered?.Invoke(tunedKind);
        }

        // 2026-11-28 오너 결정 + 교차 검토 #1·#8: 고정 순서(DefaultCrewZoneOrder)로 예약 선실 증설을 실행하고 결과를 이벤트로 알린다
        if (_queuedCabinZones.Count > 0)
        {
            foreach (var qz in EconomyRules.DefaultCrewZoneOrder)
            {
                if (!_queuedCabinZones.Contains(qz)) continue;
                bool ok = TryAddCabin(qz);
                CabinQueueProcessed?.Invoke(qz, ok);
            }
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

        if (MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)
        {
            TransitionTo(TrainMotionState.Running);
            DwellRemainingSeconds = 0.0;
            StayOnNextStation = false;
        }

        SectionAdvanced?.Invoke(Section);
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>머무르기 토글. 정차 중이면 그 역에 계속 머물고, 머무는 중이면 출발하며, 달리는 중이면 다음 역 머무름을 예약한다.</summary>
    public void ToggleStay()
    {
        if (MotionState == TrainMotionState.DockedAtStation)
        {
            StayOnNextStation = true;
            TransitionTo(TrainMotionState.StayingAtStation);
            DwellRemainingSeconds = 0;
        }
        else if (MotionState == TrainMotionState.StayingAtStation)
        {
            StayOnNextStation = false;
            TransitionTo(TrainMotionState.Running);
        }
        else
        {
            StayOnNextStation = !StayOnNextStation;
        }
        StateMutated?.Invoke();
    }

    /// <summary>정차·머무르기 중 즉시 출발한다.</summary>
    public void DepartNow()
    {
        if (MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)
        {
            StayOnNextStation = false;
            DwellRemainingSeconds = 0;
            TransitionTo(TrainMotionState.Running);
            StateMutated?.Invoke();
        }
    }

    public bool CanUpgrade(ZoneType zone)
    {
        if (!Enum.IsDefined(zone)) return false;
        var zs = _zones[zone];
        if (zs.Level >= EconomyRules.MaxLevel(zone, MaxUnlockedSection)) return false;
        var (c, g) = EconomyRules.UpgradeCost(zone, zs.Level);
        return Coins + 1e-9 >= c && Gears + 1e-9 >= g;
    }

    public bool TryUpgrade(ZoneType zone)
    {
        if (!CanUpgrade(zone)) return false;
        var zs = _zones[zone];
        var (c, g) = EconomyRules.UpgradeCost(zone, zs.Level);
        Coins = Math.Max(0.0, Coins - c);
        Gears = Math.Max(0.0, Gears - g);
        zs.Level++;
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>선실 증설 가능 여부(기관실 불가, 정차 중에만 가능, 상한·비용 충족, PHASE3E_TECH 5.2절).</summary>
    public bool CanAddCabin(ZoneType zone)
    {
        if (!Enum.IsDefined(zone) || zone == ZoneType.Engine) return false;
        if (!IsDockedAtStation) return false;
        var zs = _zones[zone];
        if (zs.Cabins >= EconomyRules.MaxCabins(zone, MaxUnlockedSection)) return false;
        var (c, g) = EconomyRules.AddCabinCost(zone, zs.Cabins);
        return Coins + 1e-9 >= c && Gears + 1e-9 >= g;
    }

    public bool TryAddCabin(ZoneType zone)
    {
        if (!CanAddCabin(zone)) return false;
        var zs = _zones[zone];
        var (c, g) = EconomyRules.AddCabinCost(zone, zs.Cabins);
        Coins = Math.Max(0.0, Coins - c);
        Gears = Math.Max(0.0, Gears - g);
        zs.Cabins++;
        _queuedCabinZones.Remove(zone);
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>
    /// 주행 중 다음 역 자동 선실 증설 예약을 토글한다(2026-11-28 오너 결정).
    /// 정차 중이면 즉시 증설을 시도하며, 기관실이거나 구간 최대 선실이면 false를 반환한다.
    /// </summary>
    public bool ToggleCabinQueue(ZoneType zone)
    {
        if (!Enum.IsDefined(zone) || zone == ZoneType.Engine) return false;
        var zs = _zones[zone];
        if (zs.Cabins >= EconomyRules.MaxCabins(zone, MaxUnlockedSection))
        {
            _queuedCabinZones.Remove(zone);
            return false;
        }
        if (IsDockedAtStation)
            return TryAddCabin(zone);

        if (!_queuedCabinZones.Remove(zone))
        {
            var (coinCost, gearCost) = EconomyRules.AddCabinCost(zone, zs.Cabins);
            if (Coins + 1e-9 < coinCost || Gears + 1e-9 < gearCost)
                return false;
            _queuedCabinZones.Add(zone);
        }
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>정차 중이든 주행 중이든 남아 있는 선실 증설 예약을 명시적으로 취소한다(교차 검토 #1).</summary>
    public bool CancelCabinQueue(ZoneType zone)
    {
        if (!_queuedCabinZones.Remove(zone)) return false;
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>효율 업그레이드 1회 실행 시 비용과 전후 수치를 시뮬레이션 상태 변경 없이 계산한다.</summary>
    public UpgradePreview GetUpgradePreview(ZoneType zone, double zoneBuff = 1.0) =>
        TrainPreviewCalculator.GetUpgradePreview(this, zone, zoneBuff);

    /// <summary>선실 증설 1회 실행 시 비용과 주 산출·하중·연료·저장량 변화를 시뮬레이션 상태 변경 없이 계산한다.</summary>
    public AddCabinPreview GetAddCabinPreview(ZoneType zone, double zoneBuff = 1.0, double engineBuff = 1.0) =>
        TrainPreviewCalculator.GetAddCabinPreview(this, zone, zoneBuff, engineBuff);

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

    /// <summary>역 정차 중 톱니를 판매해 금화로 바꾼다. (실제 판매된 톱니 수, 획득 금화)를 반환한다.</summary>
    public (double GearsSold, double CoinsEarned) TrySellGears(double requestedAmount)
    {
        if (requestedAmount <= 0 || double.IsNaN(requestedAmount) || double.IsInfinity(requestedAmount))
            return (0.0, 0.0);
        if (MotionState is not (TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation))
            return (0.0, 0.0);
        double sold = Math.Min(requestedAmount, Gears);
        if (sold <= 1e-9)
            return (0.0, 0.0);
        double earned = sold * CurrentGearSellPrice;
        Gears = Math.Max(0.0, Gears - sold);
        Coins += earned;
        StateMutated?.Invoke();
        return (sold, earned);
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

    /// <summary>금화 소비 가능 여부 검사(오르골 악보 등 금화 전용 소비처).</summary>
    public bool CanSpendCoins(double amount) =>
        amount > 0.0 && !double.IsNaN(amount) && !double.IsInfinity(amount) && Coins + 1e-9 >= amount;

    /// <summary>오르골 악보 등 외부 금화 전용 소비처에서 금화를 안전하게 차감한다.</summary>
    public bool TrySpendCoins(double amount)
    {
        if (!CanSpendCoins(amount))
            return false;
        Coins = Math.Max(0.0, Coins - amount);
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>
    /// 승무원을 합류시킨다(중복 ID 차단).
    /// 2026-11-28 오너 결정: 승무원 배치는 전면 무료이며, 합류 시 선호 구역(빈 자리 없으면 추천 구역)에 즉시 자동 배치한다.
    /// </summary>
    public bool AddCrew(string id, string name, CrewKind kind = CrewKind.Story, bool autoAssignIfFree = true, ZoneType? preferredZone = null)
    {
        double coins = Coins;
        if (!_roster.AddCrew(id, name, kind, autoAssignIfFree, ref coins, out _, preferredZone)) return false;
        Coins = coins;

        // L-3: 무료 자동 배치가 실패하거나 빈 슬롯이 없어도 승무원 추가 dirty 신호는 반드시 발행(배치 성공 시에도 1회)
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>승무원을 지정 구역에 배치(또는 재배치)한다. 최초 배치 시 IsPlacementSettled=true로 고정(M2, L-2).</summary>
    public CrewAssignResult TryAssignCrew(string crewId, ZoneType zone)
    {
        double coins = Coins;
        var result = _roster.TryAssign(crewId, zone, ref coins);
        if (result != CrewAssignResult.Success) return result;

        Coins = coins;
        StateMutated?.Invoke();
        return result;
    }

    /// <summary>승무원을 구역에서 내려 대기 상태로 돌린다(IsPlacementSettled 유지, 비용 환불 없음).</summary>
    public bool UnassignCrew(string crewId)
    {
        if (!_roster.Unassign(crewId)) return false;

        StateMutated?.Invoke();
        return true;
    }

    /// <summary>GDD 4.4.6 우선순위(기관실 → 여관 → 공방 → 연료실, 승무원 적은 구역)로 추천 구역 반환.</summary>
    public ZoneType? SuggestCrewSlot(CrewKind kind = CrewKind.Story) => _roster.SuggestZone(kind);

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
            StayOnNextStation = false;
            DwellRemainingSeconds = 0.0;
            TransitionTo(TrainMotionState.Running, emitDeparted: false);
        }
        else if (MotionState == TrainMotionState.StalledOutOfFuel)
        {
            double minFuel = Math.Max(TankCapacity * 0.5, RestartFuelThreshold + 30.0);
            FuelTank = Math.Clamp(Math.Max(FuelTank, minFuel), 0.0, TankCapacity);
            // 개발 점프는 최소 정차(3분)를 기다리지 않고 즉시 복구한다(COMPANION_V2_TECH 2.2절 단일 진입점).
            RestartFromStall(emitDeparted: false);
        }
    }

    internal double SumZone(ZoneType zone) => _zones[zone].OutputFactor;
}
