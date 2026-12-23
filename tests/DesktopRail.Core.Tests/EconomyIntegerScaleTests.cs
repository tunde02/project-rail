using DesktopRail.Core;
using DesktopRail.Core.Companion;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 정수 스케일(2026-12-24 오너 결정: 연료 ×100 · 톱니 ×100 · 금화 ×1000) 불변식 검증.
/// 모든 구역 기본 생산률·소비률·탱크·창고·역 단가·업그레이드/선실 비용·조율 비용이 소수점 없이 정확한 정수인지 전수 확인한다.
/// </summary>
public sealed class EconomyIntegerScaleTests
{
    private static void AssertWholeNumber(double value, string label)
    {
        double rounded = Math.Round(value);
        Assert.True(Math.Abs(value - rounded) < 1e-9, $"{label} must be an integer, got {value:G17}");
    }

    [Fact]
    public void BaseProductionConsumptionAndCapacities_AreExactIntegers()
    {
        var sim = new TrainSimulation(0);
        AssertWholeNumber(EconomyRules.FuelPerMin, "FuelPerMin");
        AssertWholeNumber(EconomyRules.GearsPerMin, "GearsPerMin");
        AssertWholeNumber(EconomyRules.UnitFare, "UnitFare");
        AssertWholeNumber(EconomyRules.StopBonusBase, "StopBonusBase");
        AssertWholeNumber(EconomyRules.FuelSellPrice, "FuelSellPrice");
        AssertWholeNumber(EconomyRules.FuelBuyBasePrice, "FuelBuyBasePrice");
        AssertWholeNumber(EconomyRules.GearSellBasePrice, "GearSellBasePrice");
        AssertWholeNumber(EconomyRules.CabinBaseGear, "CabinBaseGear");
        AssertWholeNumber(sim.FuelProductionPerMin(1.0), "Lv1 FuelProductionPerMin");
        AssertWholeNumber(sim.FuelBurnPerMin(1.0), "Lv1 FuelBurnPerMin");
        AssertWholeNumber(sim.GearProductionPerMin(1.0), "Lv1 GearProductionPerMin");
        AssertWholeNumber(sim.TankCapacity, "Lv1 TankCapacity");
        AssertWholeNumber(sim.GearStorageCapacity, "Lv1 GearStorageCapacity");
        AssertWholeNumber(sim.RestartFuelThreshold, "Lv1 RestartFuelThreshold");
    }

    [Fact]
    public void AllStationPrices_AreExactIntegers()
    {
        for (int i = 0; i < EconomyRules.StationPriceMultipliers.Length; i++)
        {
            AssertWholeNumber(EconomyRules.FuelBuyPrice(i), $"FuelBuyPrice({i})");
            AssertWholeNumber(EconomyRules.GearSellPrice(i), $"GearSellPrice({i})");
        }
    }

    [Fact]
    public void AllUpgradeAndCabinCosts_AcrossAllSections_AreExactIntegers()
    {
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            int maxLv = EconomyRules.MaxLevel(zone, 6);
            for (int lv = 1; lv < maxLv; lv++)
            {
                var (coins, gears) = EconomyRules.UpgradeCost(zone, lv);
                AssertWholeNumber(coins, $"UpgradeCost({zone}, {lv}).Coins");
                AssertWholeNumber(gears, $"UpgradeCost({zone}, {lv}).Gears");
            }

            if (zone == ZoneType.Engine) continue;
            int maxCab = EconomyRules.MaxCabins(zone, 6);
            for (int c = 1; c < maxCab; c++)
            {
                var (coins, gears) = EconomyRules.AddCabinCost(zone, c);
                AssertWholeNumber(coins, $"AddCabinCost({zone}, {c}).Coins");
                AssertWholeNumber(gears, $"AddCabinCost({zone}, {c}).Gears");
            }
        }
    }

    [Fact]
    public void AllSectionTunerAndWeatherTunerCosts_AreExactIntegers()
    {
        foreach (var sec in EconomyRules.Sections)
            AssertWholeNumber(sec.TunerGears, $"Section[{sec.Index}].TunerGears");

        AssertWholeNumber(WeatherTunerCatalog.MaintenanceGears, "WeatherTuner.MaintenanceGears");
        foreach (var mod in WeatherTunerCatalog.All)
            AssertWholeNumber(mod.UnlockGears, $"WeatherTuner[{mod.Id}].UnlockGears");
    }

    [Fact]
    public void FuelAndEngineLevelSteps_ProduceExactIntegerRatesAtBaseLevels()
    {
        // 연료실 레벨당 +15/분, 기관실 레벨당 +5/분, 선실 초과당 +4/분 (1레벨 기준)
        for (int lv = 1; lv <= 15; lv++)
            AssertWholeNumber(EconomyRules.FuelProdPerMin * EconomyRules.FacilityMultiplier(ZoneType.Fuel, lv), $"FuelProd Lv{lv}");
        for (int lv = 1; lv <= 15; lv++)
            AssertWholeNumber(EconomyRules.FuelPerMin * EconomyRules.FacilityMultiplier(ZoneType.Engine, lv), $"FuelBurn Lv{lv}");
        for (int lv = 1; lv <= 4; lv++)
            AssertWholeNumber(EconomyRules.GearsPerMin * EconomyRules.FacilityMultiplier(ZoneType.Workshop, lv), $"GearProd Lv{lv}");
    }
}
