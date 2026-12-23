namespace DesktopRail.Core;

public enum MetricId
{
    FuelProductionPerMin,
    ZoneProductionMultiplier,
    TrainSpeedMultiplier,
    FuelBurnPerMin,
    RestartFuelThreshold,
    TotalSeats,
    FarePerStop,
    GearProductionPerMin,
    GearStorageCapacity,
    LoadMultiplier,
    FuelTankCapacity,
}

public readonly record struct MetricDelta(
    MetricId Id,
    double Before,
    double After)
{
    public double Delta => After - Before;
}

public sealed record UpgradePreview(
    ZoneType Zone,
    int CurrentLevel,
    int NextLevel,
    int MaxLevel,
    bool IsAtMaxLevel,
    bool CanAfford,
    bool IsMilestoneLevel,
    double CoinCost,
    double GearCost,
    MetricDelta Primary,
    IReadOnlyList<MetricDelta> SecondaryEffects);

public sealed record AddCabinPreview(
    ZoneType Zone,
    int CurrentCabins,
    int NextCabins,
    int MaxCabins,
    int CurrentVisualCars,
    int NextVisualCars,
    bool IsEngineFixed,
    bool IsAtMaxCabins,
    bool IsDocked,
    bool HasEnoughResources,
    bool CanAfford,
    double CoinCost,
    double GearCost,
    MetricDelta Primary,
    IReadOnlyList<MetricDelta> SecondaryEffects);
