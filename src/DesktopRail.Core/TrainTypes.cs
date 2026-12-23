namespace DesktopRail.Core;

public sealed class ZoneState
{
    public ZoneState(ZoneType zone, int level = 1, int cabins = 1)
    {
        Zone = zone;
        Level = Math.Max(1, level);
        Cabins = zone == ZoneType.Engine ? 1 : Math.Max(1, cabins);
    }

    public ZoneType Zone { get; }
    public int Level { get; internal set; }
    public int Cabins { get; internal set; }
    public int StoryCrew { get; internal set; }
    public int GeneralCrew { get; internal set; }

     public int VisualCarCount => EconomyRules.VisualCarCount(Zone, Cabins);

    public int StoryCrewCapacity => EconomyRules.MaxStoryCrewPerCar * VisualCarCount;
    public int GeneralCrewCapacity => EconomyRules.MaxGeneralCrewPerCar * VisualCarCount;

     public double CrewMultiplier => EconomyRules.CrewMultiplier(Zone, Cabins, StoryCrew, GeneralCrew);

     public double OutputFactor => EconomyRules.FacilityMultiplier(Zone, Level) * Cabins * CrewMultiplier;
}

public sealed record StationArrivalSummary(
    string StationName,
    double FareEarned,
    double FuelSoldCoins,
    double OccupancyRate,
    double AverageInnBuff,
    double GearSoldCoins = 0.0)
{
    public double TotalCoins => FareEarned + FuelSoldCoins + GearSoldCoins;
}

public readonly record struct StationArrivalEventArgs(
    int Section,
    int SectionStops,
    int TotalStops,
    int StationIndex,
    StationArrivalSummary Summary);

public enum SpendFailureReason
{
    None,
    InvalidAmount,
    InsufficientGears,
}

public readonly record struct SpendResult(
    bool Succeeded,
    SpendFailureReason Failure,
    double SpentAmount,
    double RemainingGears);

public readonly record struct OfflineSettlement(
    double RawElapsedSeconds,
    double AppliedSeconds,
    double FuelProduced,
    double GearsProduced,
    bool WasCapped,
    double CoinsProduced = 0.0);

public readonly record struct OfflineClaimResult(
    double OfflineSeconds,
    double FuelToTank,
    double FuelToSurplus,
    double GearsClaimed,
    bool RestartedFromStall,
    double CoinsClaimed = 0.0);
