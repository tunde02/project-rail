namespace DesktopRail.Core;

/// <summary>TrainSimulation의 업그레이드·칸 증설 미리보기 계산(읽기 전용, 상태를 바꾸지 않는다).</summary>
internal static class TrainPreviewCalculator
{
    internal static UpgradePreview GetUpgradePreview(TrainSimulation sim, ZoneType zone, int carIndex, double zoneBuff = 1.0)
    {
        if (!Enum.IsDefined(zone))
            throw new ArgumentOutOfRangeException(nameof(zone));
        if (double.IsNaN(zoneBuff) || double.IsInfinity(zoneBuff) || zoneBuff < 0.0)
            throw new ArgumentOutOfRangeException(nameof(zoneBuff), "zoneBuff must be a non-negative finite number.");

        var list = sim.CarsOf(zone);
        if (carIndex < 0 || carIndex >= list.Count)
            throw new ArgumentOutOfRangeException(nameof(carIndex));

        var car = list[carIndex];
        int currentLevel = car.Level;
        int maxLevel = EconomyRules.MaxLevel(zone, sim.MaxUnlockedSection);
        bool isAtMaxLevel = currentLevel >= maxLevel;
        int nextLevel = isAtMaxLevel ? currentLevel : currentLevel + 1;
        bool isMilestone = !isAtMaxLevel && zone is ZoneType.Inn or ZoneType.Workshop && nextLevel % 5 == 0;

        var (coinCost, gearCost) = isAtMaxLevel
            ? (0.0, 0.0)
            : EconomyRules.UpgradeCost(zone, carIndex, currentLevel);
        bool canAfford = !isAtMaxLevel && sim.Coins + 1e-9 >= coinCost && sim.Gears + 1e-9 >= gearCost;

        double curCarEff = EconomyRules.FacilityMultiplier(zone, currentLevel) * car.CrewMultiplier;
        double nextCarEff = EconomyRules.FacilityMultiplier(zone, nextLevel) * car.CrewMultiplier;
        double curSum = sim.SumZone(zone);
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
                double load = sim.LoadMultiplier;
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

    internal static AddCarPreview GetAddCarPreview(TrainSimulation sim, ZoneType zone, double zoneBuff = 1.0, double engineBuff = 1.0)
    {
        if (!Enum.IsDefined(zone))
            throw new ArgumentOutOfRangeException(nameof(zone));
        if (double.IsNaN(zoneBuff) || double.IsInfinity(zoneBuff) || zoneBuff < 0.0)
            throw new ArgumentOutOfRangeException(nameof(zoneBuff), "zoneBuff must be a non-negative finite number.");
        if (double.IsNaN(engineBuff) || double.IsInfinity(engineBuff) || engineBuff < 0.0)
            throw new ArgumentOutOfRangeException(nameof(engineBuff), "engineBuff must be a non-negative finite number.");

        if (zone == ZoneType.Engine)
        {
            double speed = sim.SpeedMultiplier(engineBuff);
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

        var list = sim.CarsOf(zone);
        int curCount = list.Count;
        int maxCars = EconomyRules.MaxCars(zone, sim.MaxUnlockedSection);
        bool isAtMaxCars = curCount >= maxCars;
        bool isLevelUnlocked = list.Any(c => c.Level >= EconomyRules.CarUnlockLevel);
        int nextCount = isAtMaxCars ? curCount : curCount + 1;
        int deltaCars = nextCount - curCount;

        var (coinCost, gearCost) = isAtMaxCars
            ? (0.0, 0.0)
            : EconomyRules.AddCarCost(curCount);
        bool canAfford = !isAtMaxCars && isLevelUnlocked && sim.Coins + 1e-9 >= coinCost && sim.Gears + 1e-9 >= gearCost;

        double curSum = sim.SumZone(zone);
        double nextSum = curSum + deltaCars * EconomyRules.FacilityMultiplier(zone, 1);

        int nonEngine = sim.CarsOf(ZoneType.Fuel).Count + sim.CarsOf(ZoneType.Inn).Count + sim.CarsOf(ZoneType.Workshop).Count;
        double curLoad = 1.0 + EconomyRules.LoadPerExtraCar * Math.Max(0, nonEngine - 3);
        double nextLoad = 1.0 + EconomyRules.LoadPerExtraCar * Math.Max(0, nonEngine + deltaCars - 3);

        double engineSpeed = sim.SpeedMultiplier(engineBuff);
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
}
