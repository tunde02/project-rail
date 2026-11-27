namespace DesktopRail.Core;

/// <summary>
/// 열차의 구역 하나. 효율 레벨 L, 선실 수 C(기관실은 항상 1), 배치된 승무원 수를 보유한다(PHASE3E_TECH 5.1절).
/// </summary>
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

    /// <summary>그리기·승무원 자리 수에 쓰는 그림 칸 수 V = 1 + min(3, floor(C / 5)) (A4).</summary>
    public int VisualCarCount => EconomyRules.VisualCarCount(Zone, Cabins);

    public int StoryCrewCapacity => EconomyRules.MaxStoryCrewPerCar * VisualCarCount;
    public int GeneralCrewCapacity => EconomyRules.MaxGeneralCrewPerCar * VisualCarCount;

    /// <summary>승무원 배율 = 1 + (0.2 × 사연 + 0.05 × 일반) / (1 + (C - 1) / 5) (A6).</summary>
    public double CrewMultiplier => EconomyRules.CrewMultiplier(Zone, Cabins, StoryCrew, GeneralCrew);

    /// <summary>구역 산출 계수 = 시설 배율(L) × 선실 수(C) × 승무원 배율.</summary>
    public double OutputFactor => EconomyRules.FacilityMultiplier(Zone, Level) * Cabins * CrewMultiplier;
}

/// <summary>정류장 도착 정산 요약.</summary>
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

/// <summary>정류장 도착 도메인 이벤트 인자(큰 dt 분할 루프에서도 매 정차 발행).</summary>
public readonly record struct StationArrivalEventArgs(
    int Section,
    int SectionStops,
    int TotalStops,
    int StationIndex,
    StationArrivalSummary Summary);

/// <summary>톱니 소비 실패 사유.</summary>
public enum SpendFailureReason
{
    None,
    InvalidAmount,
    InsufficientGears,
}

/// <summary>톱니 소비 결과.</summary>
public readonly record struct SpendResult(
    bool Succeeded,
    SpendFailureReason Failure,
    double SpentAmount,
    double RemainingGears);

/// <summary>차고 정차(오프라인) 정산 결과.</summary>
public readonly record struct OfflineSettlement(
    double RawElapsedSeconds,
    double AppliedSeconds,
    double FuelProduced,
    double GearsProduced,
    bool WasCapped,
    double CoinsProduced = 0.0);

/// <summary>밤사이 정산 수령함 수령 결과.</summary>
public readonly record struct OfflineClaimResult(
    double OfflineSeconds,
    double FuelToTank,
    double FuelToSurplus,
    double GearsClaimed,
    bool RestartedFromStall,
    double CoinsClaimed = 0.0);
