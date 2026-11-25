using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

public sealed class UpgradePreviewTests
{
    [Fact]
    public void UpgradePreview_AllFourZones_MatchesActualPostUpgradeValues()
    {
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            var sim = new TrainSimulation(0);
            sim.GrantResources(100_000, 100_000);

            var preview = sim.GetUpgradePreview(zone, 0);
            Assert.Equal(zone, preview.Zone);
            Assert.Equal(0, preview.CarIndex);
            Assert.Equal(1, preview.CurrentLevel);
            Assert.Equal(2, preview.NextLevel);
            Assert.False(preview.IsAtMaxLevel);
            Assert.True(preview.CanAfford);

            Assert.True(sim.TryUpgrade(zone, 0));

            switch (zone)
            {
                case ZoneType.Fuel:
                    Assert.Equal(MetricId.FuelProductionPerMin, preview.Primary.Id);
                    Assert.Equal(sim.FuelProductionPerMin(1.0), preview.Primary.After, precision: 9);
                    var carMult = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.CarProductionMultiplier);
                    Assert.Equal(EconomyRules.FacilityMultiplier(ZoneType.Fuel, 2), carMult.After, precision: 9);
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
                    Assert.Equal(MetricId.CarSeats, preview.Primary.Id);
                    double actualSeats = EconomyRules.BaseSeats * EconomyRules.FacilityMultiplier(ZoneType.Inn, 2);
                    Assert.Equal(actualSeats, preview.Primary.After, precision: 9);
                    var totalSeats = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.TotalSeats);
                    Assert.Equal(actualSeats, totalSeats.After, precision: 9);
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
            sim.GrantResources(100_000, 100_000);

            for (int i = 0; i < 3; i++)
                Assert.True(sim.TryUpgrade(zone, 0)); // Lv.1 -> Lv.4

            var preview = sim.GetUpgradePreview(zone, 0);
            Assert.Equal(4, preview.CurrentLevel);
            Assert.Equal(5, preview.NextLevel);
            Assert.True(preview.IsMilestoneLevel);

            double expectedMult5 = (1.0 + 0.25 * 4) * 1.5; // 3.0
            double expectedBase = zone == ZoneType.Inn ? EconomyRules.BaseSeats : EconomyRules.GearsPerMin;
            Assert.Equal(expectedBase * expectedMult5, preview.Primary.After, precision: 9);
            Assert.True(preview.Primary.Delta > 0);
        }

        // 연료실·기관실은 5레벨 마일스톤이 아님
        var fuelSim = new TrainSimulation(0);
        fuelSim.GrantResources(100_000, 100_000);
        for (int i = 0; i < 3; i++)
        {
            Assert.True(fuelSim.TryUpgrade(ZoneType.Fuel, 0));
            Assert.True(fuelSim.TryUpgrade(ZoneType.Engine, 0));
        }
        Assert.False(fuelSim.GetUpgradePreview(ZoneType.Fuel, 0).IsMilestoneLevel);
        Assert.False(fuelSim.GetUpgradePreview(ZoneType.Engine, 0).IsMilestoneLevel);
    }

    [Fact]
    public void UpgradePreview_Engine_IncludesFuelBurnAndRestartThresholdDelta()
    {
        var sim = new TrainSimulation(0);
        var preview = sim.GetUpgradePreview(ZoneType.Engine, 0);

        Assert.Equal(MetricId.TrainSpeedMultiplier, preview.Primary.Id);
        Assert.Equal(1.0, preview.Primary.Before, precision: 9);
        Assert.Equal(1.05, preview.Primary.After, precision: 9);

        var burn = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.FuelBurnPerMin);
        Assert.Equal(1.0, burn.Before, precision: 9);
        Assert.Equal(1.05, burn.After, precision: 9);
        Assert.Equal(0.05, burn.Delta, precision: 9);

        var restart = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.RestartFuelThreshold);
        Assert.Equal(30.0, restart.Before, precision: 9);
        Assert.Equal(31.5, restart.After, precision: 9);
        Assert.Equal(1.5, restart.Delta, precision: 9);
    }

    [Fact]
    public void UpgradePreview_Workshop_IncludesGearStorageCapacityDelta()
    {
        var sim = new TrainSimulation(0);
        var preview = sim.GetUpgradePreview(ZoneType.Workshop, 0);

        Assert.Equal(MetricId.GearProductionPerMin, preview.Primary.Id);
        Assert.Equal(0.5, preview.Primary.Before, precision: 9);
        Assert.Equal(0.625, preview.Primary.After, precision: 9);

        var cap = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.GearStorageCapacity);
        Assert.Equal(0.5 * 60.0 * 24.0, cap.Before, precision: 9);
        Assert.Equal(0.625 * 60.0 * 24.0, cap.After, precision: 9);
        Assert.True(cap.Delta > 0);
    }

    [Fact]
    public void UpgradePreview_WithCrewAndBuff_AppliesBothCorrectly()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(100_000, 100_000);
        Assert.True(sim.AddCrew("crew_1", "베르너", CrewKind.Story, autoAssignIfFree: false));
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("crew_1", ZoneType.Fuel, 0));

        var basePreview = sim.GetUpgradePreview(ZoneType.Fuel, 0, zoneBuff: 1.0);
        var buffedPreview = sim.GetUpgradePreview(ZoneType.Fuel, 0, zoneBuff: 1.3);

        double crewMult = 1.0 + EconomyRules.StoryCrewBonus; // 1.2
        Assert.Equal(1.0 * crewMult, basePreview.Primary.Before, precision: 9);
        Assert.Equal(1.15 * crewMult, basePreview.Primary.After, precision: 9);

        Assert.Equal(1.0 * crewMult * 1.3, buffedPreview.Primary.Before, precision: 9);
        Assert.Equal(1.15 * crewMult * 1.3, buffedPreview.Primary.After, precision: 9);

        Assert.True(sim.TryUpgrade(ZoneType.Fuel, 0));
        Assert.Equal(sim.FuelProductionPerMin(1.0), basePreview.Primary.After, precision: 9);
        Assert.Equal(sim.FuelProductionPerMin(1.3), buffedPreview.Primary.After, precision: 9);
    }

    [Fact]
    public void UpgradePreview_AtMaxLevel_ReturnsZeroCostAndNoDelta()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(10_000_000, 10_000_000);

        int maxEngineLv = EconomyRules.MaxLevel(ZoneType.Engine, 0);
        while (sim.CarsOf(ZoneType.Engine)[0].Level < maxEngineLv)
            Assert.True(sim.TryUpgrade(ZoneType.Engine, 0));

        var preview = sim.GetUpgradePreview(ZoneType.Engine, 0);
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
        int fuelLvBefore = sim.CarsOf(ZoneType.Fuel)[0].Level;

        _ = sim.GetUpgradePreview(ZoneType.Fuel, 0, zoneBuff: 1.25);
        _ = sim.GetAddCarPreview(ZoneType.Inn, zoneBuff: 1.1, engineBuff: 1.2);

        Assert.Equal(coinsBefore, sim.Coins, precision: 9);
        Assert.Equal(gearsBefore, sim.Gears, precision: 9);
        Assert.Equal(elapsedBefore, sim.ElapsedSeconds, precision: 9);
        Assert.Equal(fuelLvBefore, sim.CarsOf(ZoneType.Fuel)[0].Level);
    }

    [Fact]
    public void UpgradePreview_InvalidCarIndexOrBuff_Throws()
    {
        var sim = new TrainSimulation(0);

        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview(ZoneType.Fuel, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview(ZoneType.Fuel, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview(ZoneType.Fuel, 0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview(ZoneType.Fuel, 0, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetUpgradePreview(ZoneType.Fuel, 0, -0.1));

        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetAddCarPreview(ZoneType.Fuel, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetAddCarPreview(ZoneType.Fuel, 1.0, -1.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.GetAddCarPreview(ZoneType.Fuel, 1.0, double.PositiveInfinity));
    }

    [Fact]
    public void AddCarPreview_NonEngine_MatchesActualPostAddCarAndLoadDelta()
    {
        foreach (var zone in new[] { ZoneType.Fuel, ZoneType.Inn, ZoneType.Workshop })
        {
            var sim = new TrainSimulation(0);
            sim.GrantResources(10_000_000, 10_000_000);

            // Lv.10 도달로 칸 증설 해금
            while (sim.CarsOf(zone)[0].Level < EconomyRules.CarUnlockLevel)
                Assert.True(sim.TryUpgrade(zone, 0));

            var preview = sim.GetAddCarPreview(zone, zoneBuff: 1.0, engineBuff: 1.0);
            Assert.False(preview.IsEngineFixed);
            Assert.False(preview.IsAtMaxCars);
            Assert.True(preview.IsLevelUnlocked);
            Assert.True(preview.CanAfford);
            Assert.Equal(1, preview.CurrentCarCount);
            Assert.Equal(2, preview.NextCarCount);

            var load = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.LoadMultiplier);
            Assert.Equal(1.0, load.Before, precision: 9);
            Assert.Equal(1.2, load.After, precision: 9);
            Assert.Equal(0.2, load.Delta, precision: 9);

            Assert.True(sim.TryAddCar(zone));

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
                    Assert.Equal(MetricId.TotalSeats, preview.Primary.Id);
                    double expectedSeats = sim.CarsOf(ZoneType.Inn)
                        .Sum(c => EconomyRules.FacilityMultiplier(ZoneType.Inn, c.Level) * c.CrewMultiplier) * EconomyRules.BaseSeats;
                    Assert.Equal(expectedSeats, preview.Primary.After, precision: 9);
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
    public void AddCarPreview_Engine_MarksEngineFixed()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(100_000, 100_000);

        var preview = sim.GetAddCarPreview(ZoneType.Engine);
        Assert.True(preview.IsEngineFixed);
        Assert.True(preview.IsAtMaxCars);
        Assert.False(preview.IsLevelUnlocked);
        Assert.False(preview.CanAfford);
        Assert.Equal(1, preview.CurrentCarCount);
        Assert.Equal(1, preview.NextCarCount);
        Assert.Equal(1, preview.MaxCars);
        Assert.Equal(0.0, preview.CoinCost, precision: 9);
        Assert.Equal(0.0, preview.GearCost, precision: 9);
        Assert.Empty(preview.SecondaryEffects);
    }

    [Fact]
    public void AddCarPreview_BeforeUnlockLevel_StillProvidesExpectedDeltas()
    {
        var sim = new TrainSimulation(0);
        sim.GrantResources(100_000, 100_000);

        var preview = sim.GetAddCarPreview(ZoneType.Inn);
        Assert.False(preview.IsEngineFixed);
        Assert.False(preview.IsAtMaxCars);
        Assert.False(preview.IsLevelUnlocked);
        Assert.False(preview.CanAfford);
        Assert.Equal(1, preview.CurrentCarCount);
        Assert.Equal(2, preview.NextCarCount);
        Assert.Equal(EconomyRules.CarBaseCoin, preview.CoinCost, precision: 9);
        Assert.Equal(EconomyRules.CarBaseGear, preview.GearCost, precision: 9);

        Assert.Equal(MetricId.TotalSeats, preview.Primary.Id);
        Assert.Equal(4.0, preview.Primary.Before, precision: 9);
        Assert.Equal(8.0, preview.Primary.After, precision: 9);

        var load = Assert.Single(preview.SecondaryEffects, e => e.Id == MetricId.LoadMultiplier);
        Assert.Equal(1.0, load.Before, precision: 9);
        Assert.Equal(1.2, load.After, precision: 9);
    }
}
