using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

public sealed class UpgradePreviewTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    [Fact]
    public void UpgradePreview_AllFourZones_MatchesActualPostUpgradeValues()
    {
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            var sim = new TrainSimulation(0);
            sim.GrantResources(100_000, 100_000);

            var preview = sim.GetUpgradePreview(zone);
            Assert.Equal(zone, preview.Zone);
            Assert.Equal(1, preview.CurrentLevel);
            Assert.Equal(2, preview.NextLevel);
            Assert.False(preview.IsAtMaxLevel);
            Assert.True(preview.CanAfford);

            Assert.True(sim.TryUpgrade(zone));

            switch (zone)
            {
                case ZoneType.Fuel:
                    Assert.Equal(MetricId.FuelProductionPerMin, preview.Primary.Id);
                    Assert.Equal(sim.FuelProductionPerMin(1.0), preview.Primary.After, precision: 9);
                    var zoneMult = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.ZoneProductionMultiplier);
                    Assert.Equal(EconomyRules.FacilityMultiplier(ZoneType.Fuel, 2), zoneMult.After, precision: 9);
                    break;

                case ZoneType.Engine:
                    Assert.Equal(MetricId.TrainSpeedMultiplier, preview.Primary.Id);
                    Assert.Equal(sim.SpeedMultiplier(1.0), preview.Primary.After, precision: 9);
                    var burn = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.FuelBurnPerMin);
                    Assert.Equal(sim.FuelBurnPerMin(1.0), burn.After, precision: 9);
                    var restart = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.RestartFuelThreshold);
                    Assert.Equal(sim.FuelBurnPerMin(1.0) * EconomyRules.RestartMinutes, restart.After, precision: 9);
                    break;

                case ZoneType.Inn:
                    Assert.Equal(MetricId.FarePerStop, preview.Primary.Id);
                    double fareUnit = EconomyRules.BaseSeats * EconomyRules.BaseOccupancy * sim.CurrentLegDistance * EconomyRules.UnitFare;
                    double actualFare = fareUnit * EconomyRules.FacilityMultiplier(ZoneType.Inn, 2);
                    Assert.Equal(actualFare, preview.Primary.After, precision: 9);
                    break;

                case ZoneType.Workshop:
                    Assert.Equal(MetricId.GearProductionPerMin, preview.Primary.Id);
                    Assert.Equal(sim.GearProductionPerMin(1.0), preview.Primary.After, precision: 9);
                    var cap = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.GearStorageCapacity);
                    Assert.Equal(sim.GearStorageCapacity, cap.After, precision: 9);
                    break;
            }
        }
    }

    [Fact]
    public void UpgradePreview_InnAndWorkshop_FlagsMilestoneAtLevel5()
    {
        foreach (var zone in new[] { ZoneType.Inn, ZoneType.Workshop })
        {
            var sim = new TrainSimulation(0);
            sim.GrantResources(10_000_000, 10_000_000);

            for (int i = 0; i < 3; i++)
                Assert.True(sim.TryUpgrade(zone)); // Lv.1 -> Lv.4

            var preview = sim.GetUpgradePreview(zone);
            Assert.Equal(4, preview.CurrentLevel);
            Assert.Equal(5, preview.NextLevel);
            Assert.True(preview.IsMilestoneLevel);

            double expectedMult5 = (1.0 + 0.25 * 4) * 1.5; // 3.0
            double innFareUnit = EconomyRules.BaseSeats * EconomyRules.BaseOccupancy * sim.CurrentLegDistance * EconomyRules.UnitFare;
            double expectedBase = zone == ZoneType.Inn ? innFareUnit : EconomyRules.GearsPerMin;
            Assert.Equal(expectedBase * expectedMult5, preview.Primary.After, precision: 9);
            Assert.True(preview.Primary.Delta > 0);
        }

        // 연료실·기관실은 5레벨 마일스톤이 아님
        var fuelSim = new TrainSimulation(0);
        fuelSim.GrantResources(10_000_000, 10_000_000);
        for (int i = 0; i < 3; i++)
        {
            Assert.True(fuelSim.TryUpgrade(ZoneType.Fuel));
            Assert.True(fuelSim.TryUpgrade(ZoneType.Engine));
        }
        Assert.False(fuelSim.GetUpgradePreview(ZoneType.Fuel).IsMilestoneLevel);
        Assert.False(fuelSim.GetUpgradePreview(ZoneType.Engine).IsMilestoneLevel);
    }

    [Fact]
    public void UpgradePreview_Engine_IncludesFuelBurnAndRestartThresholdDelta()
    {
        var sim = new TrainSimulation(0);
        var preview = sim.GetUpgradePreview(ZoneType.Engine);

        Assert.Equal(MetricId.TrainSpeedMultiplier, preview.Primary.Id);
        Assert.Equal(1.0, preview.Primary.Before, precision: 9);
        Assert.Equal(1.05, preview.Primary.After, precision: 9);

        var burn = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.FuelBurnPerMin);
        Assert.Equal(EconomyRules.FuelPerMin, burn.Before, precision: 9);
        Assert.Equal(EconomyRules.FuelPerMin * 1.05, burn.After, precision: 9);
        Assert.Equal(EconomyRules.FuelPerMin * 0.05, burn.Delta, precision: 9);

        var restart = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.RestartFuelThreshold);
        Assert.Equal(EconomyRules.FuelPerMin * EconomyRules.RestartMinutes, restart.Before, precision: 9);
        Assert.Equal(EconomyRules.FuelPerMin * EconomyRules.RestartMinutes * 1.05, restart.After, precision: 9);
        Assert.Equal(EconomyRules.FuelPerMin * EconomyRules.RestartMinutes * 0.05, restart.Delta, precision: 9);
    }

    [Fact]
    public void UpgradePreview_Workshop_IncludesGearStorageCapacityDelta()
    {
        var sim = new TrainSimulation(0);
        var preview = sim.GetUpgradePreview(ZoneType.Workshop);

        Assert.Equal(MetricId.GearProductionPerMin, preview.Primary.Id);
        Assert.Equal(EconomyRules.GearsPerMin, preview.Primary.Before, precision: 9);
        Assert.Equal(EconomyRules.GearsPerMin * 1.25, preview.Primary.After, precision: 9);

        var cap = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.GearStorageCapacity);
        Assert.Equal(EconomyRules.GearsPerMin * 60.0 * EconomyRules.StoreHours, cap.Before, precision: 9);
        Assert.Equal(EconomyRules.GearsPerMin * 1.25 * 60.0 * EconomyRules.StoreHours, cap.After, precision: 9);
        Assert.True(cap.Delta > 0);
    }

    [Fact]
    public void UpgradePreview_WithCrewAndBuff_AppliesBothCorrectly()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(100_000, 100_000);
        Assert.True(sim.AddCrew("crew_1", "베르너", CrewKind.Story, autoAssignIfFree: false));
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("crew_1", ZoneType.Fuel));

        var basePreview = sim.GetUpgradePreview(ZoneType.Fuel, zoneBuff: 1.0);
        var buffedPreview = sim.GetUpgradePreview(ZoneType.Fuel, zoneBuff: 1.3);

        double crewMult = 1.0 + EconomyRules.StoryCrewBonus;
        Assert.Equal(EconomyRules.FuelProdPerMin * crewMult, basePreview.Primary.Before, precision: 9);
        Assert.Equal(EconomyRules.FuelProdPerMin * (1.0 + EconomyRules.FuelStep) * crewMult, basePreview.Primary.After, precision: 9);

        Assert.Equal(EconomyRules.FuelProdPerMin * crewMult * 1.3, buffedPreview.Primary.Before, precision: 9);
        Assert.Equal(EconomyRules.FuelProdPerMin * (1.0 + EconomyRules.FuelStep) * crewMult * 1.3, buffedPreview.Primary.After, precision: 9);

        Assert.True(sim.TryUpgrade(ZoneType.Fuel));
        Assert.Equal(sim.FuelProductionPerMin(1.0), basePreview.Primary.After, precision: 9);
        Assert.Equal(sim.FuelProductionPerMin(1.3), buffedPreview.Primary.After, precision: 9);
    }

    [Fact]
    public void UpgradePreview_AtMaxLevel_ReturnsZeroCostAndNoDelta()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(10_000_000, 10_000_000);

        int maxEngineLv = EconomyRules.MaxLevel(ZoneType.Engine, 0);
        while (sim.ZoneOf(ZoneType.Engine).Level < maxEngineLv)
            Assert.True(sim.TryUpgrade(ZoneType.Engine));

        var preview = sim.GetUpgradePreview(ZoneType.Engine);
        Assert.True(preview.IsAtMaxLevel);
        Assert.False(preview.CanAfford);
        Assert.False(preview.IsMilestoneLevel);
        Assert.Equal(maxEngineLv, preview.CurrentLevel);
        Assert.Equal(maxEngineLv, preview.NextLevel);
        Assert.Equal(maxEngineLv, preview.MaxLevel);
        Assert.Equal(0.0, preview.CoinCost, precision: 9);
        Assert.Equal(0.0, preview.GearCost, precision: 9);
        Assert.Equal(0.0, preview.Primary.Delta, precision: 9);
        Assert.All(preview.SecondaryEffects, s => Assert.Equal(0.0, s.Delta, precision: 9));
    }

    [Fact]
    public void UpgradePreview_DoesNotMutateSimulationState()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(500, 50);

        double coinsBefore = sim.Coins;
        double gearsBefore = sim.Gears;
        double elapsedBefore = sim.ElapsedSeconds;
        int fuelLvBefore = sim.ZoneOf(ZoneType.Fuel).Level;

        _ = sim.GetUpgradePreview(ZoneType.Fuel, zoneBuff: 1.25);
        _ = sim.GetAddCabinPreview(ZoneType.Inn, zoneBuff: 1.1, engineBuff: 1.2);

        Assert.Equal(coinsBefore, sim.Coins, precision: 9);
        Assert.Equal(gearsBefore, sim.Gears, precision: 9);
        Assert.Equal(elapsedBefore, sim.ElapsedSeconds, precision: 9);
        Assert.Equal(fuelLvBefore, sim.ZoneOf(ZoneType.Fuel).Level);
    }

    [Fact]
    public void UpgradePreview_InvalidZoneOrBuff_Throws()
    {
        var sim = new TrainSimulation(0);

        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview((ZoneType)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview(ZoneType.Fuel, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview(ZoneType.Fuel, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview(ZoneType.Fuel, -0.1));

        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetAddCabinPreview(ZoneType.Fuel, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetAddCabinPreview(ZoneType.Fuel, 1.0, -1.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetAddCabinPreview(ZoneType.Fuel, 1.0, double.PositiveInfinity));
    }

    [Fact]
    public void AddCabinPreview_NonEngine_MatchesActualPostAddCabinAndLoadDelta()
    {
        foreach (var zone in new[] { ZoneType.Fuel, ZoneType.Inn, ZoneType.Workshop })
        {
            var sim = new TrainSimulation(0);
            sim.GrantResources(10_000_000, 10_000_000);
            sim.Tick(241.0, NoBuff); // 정차 중

            var preview = sim.GetAddCabinPreview(zone, zoneBuff: 1.0, engineBuff: 1.0);
            Assert.False(preview.IsEngineFixed);
            Assert.False(preview.IsAtMaxCabins);
            Assert.True(preview.IsDocked);
            Assert.True(preview.HasEnoughResources);
            Assert.True(preview.CanAfford);
            Assert.Equal(1, preview.CurrentCabins);
            Assert.Equal(2, preview.NextCabins);

            var load = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.LoadMultiplier);
            Assert.Equal(1.0, load.Before, precision: 9);
            Assert.Equal(1.0 + EconomyRules.LoadPerExtraCabin, load.After, precision: 9);
            Assert.Equal(EconomyRules.LoadPerExtraCabin, load.Delta, precision: 9);

            Assert.True(sim.TryAddCabin(zone));

            Assert.Equal(sim.LoadMultiplier, load.After, precision: 9);

            var burn = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.FuelBurnPerMin);
            Assert.Equal(sim.FuelBurnPerMin(1.0), burn.After, precision: 9);

            var tank = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.FuelTankCapacity);
            Assert.Equal(sim.TankCapacity, tank.After, precision: 9);

            switch (zone)
            {
                case ZoneType.Fuel:
                    Assert.Equal(MetricId.FuelProductionPerMin, preview.Primary.Id);
                    Assert.Equal(sim.FuelProductionPerMin(1.0), preview.Primary.After, precision: 9);
                    break;
                case ZoneType.Inn:
                    Assert.Equal(MetricId.FarePerStop, preview.Primary.Id);
                    double innUnit = EconomyRules.BaseSeats * EconomyRules.BaseOccupancy * sim.CurrentLegDistance * EconomyRules.UnitFare;
                    Assert.Equal(innUnit * sim.ZoneOf(ZoneType.Inn).OutputFactor, preview.Primary.After, precision: 9);
                    break;
                case ZoneType.Workshop:
                    Assert.Equal(MetricId.GearProductionPerMin, preview.Primary.Id);
                    Assert.Equal(sim.GearProductionPerMin(1.0), preview.Primary.After, precision: 9);
                    var gearCap = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.GearStorageCapacity);
                    Assert.Equal(sim.GearStorageCapacity, gearCap.After, precision: 9);
                    break;
            }
        }
    }

    [Fact]
    public void AddCabinPreview_Engine_MarksEngineFixed()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(100_000, 100_000);

        var preview = sim.GetAddCabinPreview(ZoneType.Engine);
        Assert.True(preview.IsEngineFixed);
        Assert.True(preview.IsAtMaxCabins);
        Assert.False(preview.CanAfford);
        Assert.Equal(1, preview.CurrentCabins);
        Assert.Equal(1, preview.NextCabins);
        Assert.Equal(1, preview.MaxCabins);
        Assert.Equal(0.0, preview.CoinCost, precision: 9);
        Assert.Equal(0.0, preview.GearCost, precision: 9);
        Assert.Empty(preview.SecondaryEffects);
    }

    [Fact]
    public void AddCabinPreview_WhileRunning_ShowsNotDockedAndCannotAfford()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(100_000, 100_000);

        var preview = sim.GetAddCabinPreview(ZoneType.Inn);
        Assert.False(preview.IsEngineFixed);
        Assert.False(preview.IsAtMaxCabins);
        Assert.False(preview.IsDocked);
        Assert.True(preview.HasEnoughResources);
        Assert.False(preview.CanAfford);
        Assert.Equal(1, preview.CurrentCabins);
        Assert.Equal(2, preview.NextCabins);
        Assert.Equal(EconomyRules.UpgradeBaseCoin(ZoneType.Inn) * 2.0, preview.CoinCost, precision: 9);
        Assert.Equal(EconomyRules.CabinBaseGear, preview.GearCost, precision: 9);

        Assert.Equal(MetricId.FarePerStop, preview.Primary.Id);
        double expectedBefore = EconomyRules.BaseSeats * EconomyRules.BaseOccupancy * sim.CurrentLegDistance * EconomyRules.UnitFare;
        Assert.Equal(expectedBefore, preview.Primary.Before, precision: 9);
        Assert.Equal(expectedBefore * 2.0, preview.Primary.After, precision: 9);
    }
}
