namespace DesktopRail.Core;

/// <summary>TrainSimulation의 효율 업그레이드·선실 증설 미리보기 계산(읽기 전용, 상태를 바꾸지 않는다).</summary>
internal static class TrainPreviewCalculator
{
    internal static UpgradePreview GetUpgradePreview(TrainSimulation sim, ZoneType zone, double zoneBuff = 1.0)
    {
        if (!Enum.IsDefined(zone))
            throw new ArgumentOutOfRangeException(nameof(zone));
        if (double.IsNaN(zoneBuff) || double.IsInfinity(zoneBuff) || zoneBuff < 0.0)
            throw new ArgumentOutOfRangeException(nameof(zoneBuff), "zoneBuff must be a non-negative finite number.");

        var zs = sim.ZoneOf(zone);
        int currentLevel = zs.Level;
        int maxLevel = EconomyRules.MaxLevel(zone, sim.MaxUnlockedSection);
        bool isAtMaxLevel = currentLevel >= maxLevel;
        int nextLevel = isAtMaxLevel ? currentLevel : currentLevel + 1;
        bool isMilestone = !isAtMaxLevel && zone is ZoneType.Inn or ZoneType.Workshop && nextLevel % 5 == 0;

        var (coinCost, gearCost) = isAtMaxLevel
            ? (0.0, 0.0)
            : EconomyRules.UpgradeCost(zone, currentLevel);
        bool canAfford = !isAtMaxLevel && sim.Coins + 1e-9 >= coinCost && sim.Gears + 1e-9 >= gearCost;

        double curFac = EconomyRules.FacilityMultiplier(zone, currentLevel);
        double nextFac = EconomyRules.FacilityMultiplier(zone, nextLevel);
        double curSum = curFac * zs.Cabins * zs.CrewMultiplier;
        double nextSum = nextFac * zs.Cabins * zs.CrewMultiplier;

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
                    new MetricDelta(MetricId.ZoneProductionMultiplier, curSum, nextSum),
                };
                break;

            case ZoneType.Engine:
                double beforeSpeed = curSum * zoneBuff;
                double afterSpeed = nextSum * zoneBuff;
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
            {
                double fareUnit = EconomyRules.BaseSeats * EconomyRules.BaseOccupancy * sim.CurrentLegDistance * EconomyRules.UnitFare;
                primary = new MetricDelta(
                    MetricId.FarePerStop,
                    fareUnit * curSum * zoneBuff,
                    fareUnit * nextSum * zoneBuff);
                secondary = new[]
                {
                    new MetricDelta(
                        MetricId.TotalSeats,
                        EconomyRules.BaseSeats * curSum * zoneBuff,
                        EconomyRules.BaseSeats * nextSum * zoneBuff),
                };
                break;
            }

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

    internal static AddCabinPreview GetAddCabinPreview(TrainSimulation sim, ZoneType zone, double zoneBuff = 1.0, double engineBuff = 1.0)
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
            return new AddCabinPreview(
                Zone: ZoneType.Engine,
                CurrentCabins: 1,
                NextCabins: 1,
                MaxCabins: 1,
                CurrentVisualCars: 1,
                NextVisualCars: 1,
                IsEngineFixed: true,
                IsAtMaxCabins: true,
                IsDocked: sim.IsDockedAtStation,
                HasEnoughResources: false,
                CanAfford: false,
                CoinCost: 0.0,
                GearCost: 0.0,
                Primary: new MetricDelta(MetricId.TrainSpeedMultiplier, speed, speed),
                SecondaryEffects: Array.Empty<MetricDelta>());
        }

        var zs = sim.ZoneOf(zone);
        int curCabins = zs.Cabins;
        int maxCabins = EconomyRules.MaxCabins(zone, sim.MaxUnlockedSection);
        bool isAtMax = curCabins >= maxCabins;
        int nextCabins = isAtMax ? curCabins : curCabins + 1;
        int curVisual = EconomyRules.VisualCarCount(zone, curCabins);
        int nextVisual = EconomyRules.VisualCarCount(zone, nextCabins);

        var (coinCost, gearCost) = isAtMax
            ? (0.0, 0.0)
            : EconomyRules.AddCabinCost(zone, curCabins);
        bool hasEnoughResources = !isAtMax && sim.Coins + 1e-9 >= coinCost && sim.Gears + 1e-9 >= gearCost;
        bool isDocked = sim.IsDockedAtStation;
        bool canAfford = hasEnoughResources && isDocked;

        double fac = EconomyRules.FacilityMultiplier(zone, zs.Level);
        double curSum = fac * curCabins * zs.CrewMultiplier;
        double nextCrewMult = EconomyRules.CrewMultiplier(zone, nextCabins, zs.StoryCrew, zs.GeneralCrew);
        double nextSum = fac * nextCabins * nextCrewMult;

        int totalCabins = sim.TotalCabinCount;
        double curLoad = 1.0 + EconomyRules.LoadPerExtraCabin * Math.Max(0, totalCabins - 3);
        double nextLoad = 1.0 + EconomyRules.LoadPerExtraCabin * Math.Max(0, totalCabins + (nextCabins - curCabins) - 3);

        double engineSpeed = sim.SpeedMultiplier(engineBuff);
        double curBurn = EconomyRules.FuelPerMin * engineSpeed * curLoad;
        double nextBurn = EconomyRules.FuelPerMin * engineSpeed * nextLoad;
        double curTankCap = EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours * curLoad;
        double nextTankCap = EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours * nextLoad;

        double fareUnit = EconomyRules.BaseSeats * EconomyRules.BaseOccupancy * sim.CurrentLegDistance * EconomyRules.UnitFare;
        MetricDelta primary = zone switch
        {
            ZoneType.Fuel => new MetricDelta(
                MetricId.FuelProductionPerMin,
                EconomyRules.FuelPerMin * curSum * zoneBuff,
                EconomyRules.FuelPerMin * nextSum * zoneBuff),
            ZoneType.Inn => new MetricDelta(
                MetricId.FarePerStop,
                fareUnit * curSum * zoneBuff,
                fareUnit * nextSum * zoneBuff),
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

        return new AddCabinPreview(
            Zone: zone,
            CurrentCabins: curCabins,
            NextCabins: nextCabins,
            MaxCabins: maxCabins,
            CurrentVisualCars: curVisual,
            NextVisualCars: nextVisual,
            IsEngineFixed: false,
            IsAtMaxCabins: isAtMax,
            IsDocked: isDocked,
            HasEnoughResources: hasEnoughResources,
            CanAfford: canAfford,
            CoinCost: coinCost,
            GearCost: gearCost,
            Primary: primary,
            SecondaryEffects: secondaryList);
    }
}
