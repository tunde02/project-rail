namespace DesktopRail.Core;

/// <summary>효율 업그레이드·선실 증설 프리뷰에서 노출하는 수치 지표 식별자(L1: Core에 UI 문자열 미포함).</summary>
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

/// <summary>단일 지표의 변경 전후 수치.</summary>
public readonly record struct MetricDelta(
    MetricId Id,
    double Before,
    double After)
{
    public double Delta => After - Before;
}

/// <summary>구역 효율 업그레이드 1회 실행 시 비용 및 전후 수치 프리뷰(읽기 전용).</summary>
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

/// <summary>선실 증설 1회 실행 시 비용 및 전후 수치 프리뷰(읽기 전용, PHASE3E_TECH 5.2절).</summary>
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
