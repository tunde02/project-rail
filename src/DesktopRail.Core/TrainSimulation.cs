using DesktopRail.Core.Story;

namespace DesktopRail.Core;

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

     public double TotalDistanceUnits { get; private set; }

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

     public double PendingOfflineFuel { get; private set; }
    public double PendingOfflineGears { get; private set; }
    public double PendingOfflineCoins { get; private set; }
    public double PendingOfflineSeconds { get; private set; }
    public bool HasPendingOfflineRewards => PendingOfflineFuel > 1e-9 || PendingOfflineGears > 1e-9 || PendingOfflineCoins > 1e-9;

     public event Action<double>? StepElapsed;
    public event Action<StationArrivalEventArgs>? StationArrived;
    public event Action? TrainDeparted;
    public event Action<int>? FuelStalled;
    public event Action<int>? SectionAdvanced;
    public event Action<ZoneType, bool>? CabinQueueProcessed;
    public event Action? StateMutated;

     public event Action<DesktopRail.Core.Companion.WeatherKind>? WeatherTunerTriggered;

     public event Action<DesktopRail.Core.Companion.WeatherKind>? WeatherTunerStalled;

    public ZoneState ZoneOf(ZoneType zone) => _zones[zone];
    public IReadOnlyList<CrewMember> Crew => _roster.Members;

     public bool IsDockedAtStation => MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;

     public int SettledStoryCrewCount => _roster.SettledStoryCrewCount;

     public double NextStoryCrewPlacementCost => EconomyRules.CrewPlacementCost(SettledStoryCrewCount);

    public int RequiredStopsForCurrentSection => EconomyRules.RequiredSectionStops(Section);
    public bool CanAdvanceSection => MaxUnlockedSection < EconomyRules.SectionDistances.Length - 1;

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

     public int TotalVisualCarCount => _zones.Values.Sum(z => z.VisualCarCount);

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

     public double LoadMultiplier => 1.0 + EconomyRules.LoadPerExtraCabin * Math.Max(0, TotalCabinCount - 3);

    public double TankCapacity => EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours * LoadMultiplier;

    public double TankRatio => TankCapacity > 0 ? Math.Clamp(FuelTank / TankCapacity, 0.0, 1.0) : 0.0;

    public double FuelProductionPerMin(double fuelBuff = 1.0) =>
        EconomyRules.FuelProdPerMin * SumZone(ZoneType.Fuel) * fuelBuff;

    public double SpeedMultiplier(double engineBuff = 1.0) =>
        SumZone(ZoneType.Engine) * engineBuff;

    public double FuelBurnPerMin(double engineBuff = 1.0) =>
        EconomyRules.FuelPerMin * SpeedMultiplier(engineBuff) * LoadMultiplier;

    public double GearProductionPerMin(double workshopBuff = 1.0) =>
        EconomyRules.GearsPerMin * SumZone(ZoneType.Workshop) * workshopBuff;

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

     public void Tick(double dtSeconds, double[] groupMultipliers)
    {
        if (double.IsNaN(dtSeconds) || double.IsInfinity(dtSeconds) || dtSeconds <= 0) return;
        if (groupMultipliers is null || groupMultipliers.Length != 4)
            throw new ArgumentException("groupMultipliers must have length 4.", nameof(groupMultipliers));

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

             double producedGears = GearProductionPerMin(groupMultipliers[3]) * dtMin;
        double gearCap = GearStorageCapacity;
        double gearRoom = Math.Max(0.0, gearCap - Gears);
        double toStore = Math.Min(producedGears, gearRoom);
        Gears += toStore;
        double overflowGears = producedGears - toStore;
        if (overflowGears > 1e-12)
            SurplusGears += overflowGears;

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

             StepElapsed?.Invoke(ElapsedSeconds);

             if (MotionState == TrainMotionState.Running && DistanceProgress + 1e-9 >= CurrentLegDistance)
            ArriveAtStation();
    }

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

             if (PendingTunedWeather is { } tunedKind)
        {
            OverloadRemainingSeconds = 0.0;
            PendingTunedWeather = null;
            WeatherTunerTriggered?.Invoke(tunedKind);
        }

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

     public bool CancelCabinQueue(ZoneType zone)
    {
        if (!_queuedCabinZones.Remove(zone)) return false;
        StateMutated?.Invoke();
        return true;
    }

     public UpgradePreview GetUpgradePreview(ZoneType zone, double zoneBuff = 1.0) =>
        TrainPreviewCalculator.GetUpgradePreview(this, zone, zoneBuff);

     public AddCabinPreview GetAddCabinPreview(ZoneType zone, double zoneBuff = 1.0, double engineBuff = 1.0) =>
        TrainPreviewCalculator.GetAddCabinPreview(this, zone, zoneBuff, engineBuff);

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

     public bool CanSpendGears(double amount) =>
        amount > 0.0 && !double.IsNaN(amount) && !double.IsInfinity(amount) && Gears + 1e-9 >= amount;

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

     public bool CanSpendCoins(double amount) =>
        amount > 0.0 && !double.IsNaN(amount) && !double.IsInfinity(amount) && Coins + 1e-9 >= amount;

     public bool TrySpendCoins(double amount)
    {
        if (!CanSpendCoins(amount))
            return false;
        Coins = Math.Max(0.0, Coins - amount);
        StateMutated?.Invoke();
        return true;
    }

        public bool AddCrew(string id, string name, CrewKind kind = CrewKind.Story, bool autoAssignIfFree = true, ZoneType? preferredZone = null)
    {
        double coins = Coins;
        if (!_roster.AddCrew(id, name, kind, autoAssignIfFree, ref coins, out _, preferredZone)) return false;
        Coins = coins;

             StateMutated?.Invoke();
        return true;
    }

     public CrewAssignResult TryAssignCrew(string crewId, ZoneType zone)
    {
        double coins = Coins;
        var result = _roster.TryAssign(crewId, zone, ref coins);
        if (result != CrewAssignResult.Success) return result;

        Coins = coins;
        StateMutated?.Invoke();
        return result;
    }

     public bool UnassignCrew(string crewId)
    {
        if (!_roster.Unassign(crewId)) return false;

        StateMutated?.Invoke();
        return true;
    }

     public ZoneType? SuggestCrewSlot(CrewKind kind = CrewKind.Story) => _roster.SuggestZone(kind);

     public void GrantResources(double coins, double gears)
    {
        if (coins > 0 && !double.IsNaN(coins) && !double.IsInfinity(coins)) Coins += coins;
        if (gears > 0 && !double.IsNaN(gears) && !double.IsInfinity(gears)) Gears += gears;
    }

     public void SetFuelTank(double amount) => FuelTank = Math.Clamp(amount, 0.0, TankCapacity);

     internal void SetLegProgressRatioForDev(double ratio)
    {
        if (double.IsNaN(ratio) || double.IsInfinity(ratio))
            throw new ArgumentOutOfRangeException(nameof(ratio));
        double clamped = Math.Clamp(ratio, 0.0, 0.9999);
        DistanceProgress = CurrentLegDistance * clamped;
        StateMutated?.Invoke();
    }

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
                     RestartFromStall(emitDeparted: false);
        }
    }

    internal double SumZone(ZoneType zone) => _zones[zone].OutputFactor;
}
