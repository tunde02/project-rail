namespace DesktopRail.Core;

/// <summary>
/// 실시간 경제·운행 코어 시뮬레이션 엔진(Godot/Windows 비의존).
/// GDD 4.4절과 tools/economy_sim.py의 공식을 초 단위 연속 틱으로 실행한다.
/// Phase 3A 확장: SectionStops, MaxUnlockedSection, AdvanceSection, CrewMember/AddCrew,
/// SpendGears, 해석적 ApplyOffline/수령함, TrainStateSnapshot 직렬화 및 도메인 이벤트.
/// </summary>
public sealed partial class TrainSimulation
{
    internal readonly Dictionary<ZoneType, List<TrainCar>> _cars = new()
    {
        [ZoneType.Fuel] = new() { new TrainCar(ZoneType.Fuel) },
        [ZoneType.Engine] = new() { new TrainCar(ZoneType.Engine) },
        [ZoneType.Inn] = new() { new TrainCar(ZoneType.Inn) },
        [ZoneType.Workshop] = new() { new TrainCar(ZoneType.Workshop) },
    };

    private readonly CrewRoster _roster;
    internal double _innBuffWeightedSum;
    internal double _innBuffWeightedSeconds;
    private double[] _lastBuffs = { 1.0, 1.0, 1.0, 1.0 };

    public TrainSimulation(int section = 0)
    {
        _roster = new CrewRoster(_cars);
        Section = Math.Clamp(section, 0, EconomyRules.SectionDistances.Length - 1);
        MaxUnlockedSection = Section;
        FuelTank = TankCapacity;
    }

    public int Section { get; private set; }
    public int MaxUnlockedSection { get; internal set; }
    public int CurrentStationIndex { get; internal set; }
    public bool IsFirstStop { get; internal set; } = true;
    public int TotalStops { get; internal set; }
    public int SectionStops { get; internal set; }
    public int StallCount { get; internal set; }

    public double Coins { get; internal set; }
    public double Gears { get; internal set; }
    public double FuelTank { get; internal set; }
    public double SurplusFuel { get; internal set; }
    public double DistanceProgress { get; internal set; }

    public TrainMotionState MotionState { get; internal set; } = TrainMotionState.Running;
    public double DwellRemainingSeconds { get; internal set; }
    public bool StayOnNextStation { get; internal set; }
    public bool IsEventHoldActive { get; private set; }

    public StationArrivalSummary? LastArrival { get; internal set; }
    public double ElapsedSeconds { get; internal set; }

    // 오프라인(차고 정차) 별도 수령함 (GDD 4.4.8)
    public double PendingOfflineFuel { get; internal set; }
    public double PendingOfflineGears { get; internal set; }
    public double PendingOfflineSeconds { get; internal set; }
    public bool HasPendingOfflineRewards => PendingOfflineFuel > 1e-9 || PendingOfflineGears > 1e-9;

    // 도메인 이벤트 (GameSession / StoryEngine 구독용)
    public event Action<double>? StepElapsed;
    public event Action<StationArrivalEventArgs>? StationArrived;
    public event Action<int>? FuelStalled;
    public event Action<int>? SectionAdvanced;
    public event Action? StateMutated;

    public IReadOnlyList<TrainCar> CarsOf(ZoneType zone) => _cars[zone];
    public IReadOnlyList<CrewMember> Crew => _roster.Members;

    internal CrewRoster Roster => _roster;

    /// <summary>배치 정산 완료된 사연 승무원 수(무료 첫 승무원 포함, M2).</summary>
    public int SettledStoryCrewCount => _roster.SettledStoryCrewCount;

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
                    TransitionTo(StayOnNextStation
                        ? TrainMotionState.StayingAtStation
                        : TrainMotionState.Running);
                }
                break;

            case TrainMotionState.StayingAtStation:
                break;

            case TrainMotionState.StalledOutOfFuel:
                double restartNeed = FuelBurnPerMin(groupMultipliers[1]) * EconomyRules.RestartMinutes;
                if (FuelTank + producedFuel + 1e-9 >= restartNeed)
                    TransitionTo(TrainMotionState.Running);
                break;

            case TrainMotionState.Running:
                double speed = SpeedMultiplier(groupMultipliers[1]);
                double need = EconomyRules.FuelPerMin * speed * LoadMultiplier * dtMin;
                if (FuelTank + producedFuel < need)
                {
                    TransitionTo(TrainMotionState.StalledOutOfFuel);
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

    /// <summary>운행 상태를 전환한다(출발 기적 등 전환 시점 훅을 붙일 단일 지점).</summary>
    private void TransitionTo(TrainMotionState next)
    {
        MotionState = next;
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
            TransitionTo(TrainMotionState.StayingAtStation);
            DwellRemainingSeconds = 0;
        }
        else
        {
            TransitionTo(TrainMotionState.DockedAtStation);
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
            TransitionTo(TrainMotionState.Running);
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
                TransitionTo(StayOnNextStation
                    ? TrainMotionState.StayingAtStation
                    : TrainMotionState.Running);
            }
        }
        else if (MotionState == TrainMotionState.StayingAtStation && !StayOnNextStation)
        {
            TransitionTo(TrainMotionState.Running);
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

    /// <summary>정차·머무르기·이벤트 홀드 중 즉시 출발한다.</summary>
    public void DepartNow()
    {
        if (MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)
        {
            IsEventHoldActive = false;
            StayOnNextStation = false;
            DwellRemainingSeconds = 0;
            TransitionTo(TrainMotionState.Running);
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
    public UpgradePreview GetUpgradePreview(ZoneType zone, int carIndex, double zoneBuff = 1.0) =>
        TrainPreviewCalculator.GetUpgradePreview(this, zone, carIndex, zoneBuff);

    /// <summary>칸 증설 1회 실행 시 비용과 주 산출·하중·연료·저장량 변화를 시뮬레이션 상태 변경 없이 계산한다.</summary>
    public AddCarPreview GetAddCarPreview(ZoneType zone, double zoneBuff = 1.0, double engineBuff = 1.0) =>
        TrainPreviewCalculator.GetAddCarPreview(this, zone, zoneBuff, engineBuff);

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
        double coins = Coins;
        if (!_roster.AddCrew(id, name, kind, autoAssignIfFree, ref coins, out _)) return false;
        Coins = coins;

        // L-3: 무료 자동 배치가 실패하거나 빈 슬롯이 없어도 승무원 추가 dirty 신호는 반드시 발행(배치 성공 시에도 1회)
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>승무원을 지정 칸에 배치(또는 재배치)한다. 최초 배치 시 IsPlacementSettled=true로 고정(M2, L-2).</summary>
    public CrewAssignResult TryAssignCrew(string crewId, ZoneType zone, int carIndex)
    {
        double coins = Coins;
        var result = _roster.TryAssign(crewId, zone, carIndex, ref coins);
        if (result != CrewAssignResult.Success) return result;

        Coins = coins;
        StateMutated?.Invoke();
        return result;
    }

    /// <summary>승무원을 칸에서 내려 대기 상태로 돌린다(IsPlacementSettled 유지, 비용 환불 없음).</summary>
    public bool UnassignCrew(string crewId)
    {
        if (!_roster.Unassign(crewId)) return false;

        StateMutated?.Invoke();
        return true;
    }

    /// <summary>GDD 4.4.6 우선순위(기관실 → 여관 → 공방 → 연료실, 승무원 적은 구역·앞 칸)로 추천 슬롯 반환.</summary>
    public (ZoneType Zone, int CarIndex)? SuggestCrewSlot(CrewKind kind = CrewKind.Story) => _roster.SuggestSlot(kind);

    /// <summary>현재 시뮬레이션 상태를 직렬화 가능한 스냅샷으로 캡처한다.</summary>
    public TrainStateSnapshot CaptureSnapshot() => TrainSnapshotMapper.Capture(this);

    /// <summary>스냅샷으로부터 새 TrainSimulation을 안전하게 복원한다(경계·손상 값 보정 포함).</summary>
    public static TrainSimulation FromSnapshot(TrainStateSnapshot snapshot) => TrainSnapshotMapper.FromSnapshot(snapshot);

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
            TransitionTo(TrainMotionState.Running);
        }
        else if (MotionState == TrainMotionState.StalledOutOfFuel)
        {
            double minFuel = Math.Max(TankCapacity * 0.5, RestartFuelThreshold + 30.0);
            FuelTank = Math.Clamp(Math.Max(FuelTank, minFuel), 0.0, TankCapacity);
            TransitionTo(TrainMotionState.Running);
        }
    }

    internal double SumZone(ZoneType zone) =>
        _cars[zone].Sum(c => EconomyRules.FacilityMultiplier(zone, c.Level) * c.CrewMultiplier);
}
