namespace DesktopRail.Core;

/// <summary>업그레이드·칸 증설 프리뷰에서 노출하는 수치 지표 식별자(L1: Core에 UI 문자열 미포함).</summary>
public enum MetricId
{
    FuelProductionPerMin,
    CarProductionMultiplier,
    TrainSpeedMultiplier,
    FuelBurnPerMin,
    RestartFuelThreshold,
    CarSeats,
    TotalSeats,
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

/// <summary>시설 업그레이드 1회 실행 시 비용 및 전후 수치 프리뷰(읽기 전용).</summary>
public sealed record UpgradePreview(
    ZoneType Zone,
    int CarIndex,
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

/// <summary>칸 증설 1회 실행 시 비용 및 전후 수치 프리뷰(읽기 전용).</summary>
public sealed record AddCarPreview(
    ZoneType Zone,
    int CurrentCarCount,
    int NextCarCount,
    int MaxCars,
    bool IsEngineFixed,
    bool IsAtMaxCars,
    bool IsLevelUnlocked,
    bool CanAfford,
    double CoinCost,
    double GearCost,
    MetricDelta Primary,
    IReadOnlyList<MetricDelta> SecondaryEffects);
