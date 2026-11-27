namespace DesktopRail.Core;

/// <summary>열차의 칸 하나. 구역별 레벨 트랙과 승무원 슬롯을 독립 보유한다(GDD 4.4.6).</summary>
public sealed class TrainCar
{
    public TrainCar(ZoneType zone, int level = 1)
    {
        Zone = zone;
        Level = level;
    }

    public ZoneType Zone { get; }
    public int Level { get; internal set; }
    public int StoryCrew { get; internal set; }
    public int GeneralCrew { get; internal set; }

    public double CrewMultiplier =>
        1.0 + EconomyRules.StoryCrewBonus * StoryCrew + EconomyRules.GeneralCrewBonus * GeneralCrew;
}

/// <summary>정류장 도착 정산 요약.</summary>
public sealed record StationArrivalSummary(
    string StationName,
    double FareEarned,
    double FuelSoldCoins,
    double OccupancyRate,
    double AverageInnBuff)
{
    public double TotalCoins => FareEarned + FuelSoldCoins;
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
    bool WasCapped);

/// <summary>밤사이 정산 수령함 수령 결과.</summary>
public readonly record struct OfflineClaimResult(
    double OfflineSeconds,
    double FuelToTank,
    double FuelToSurplus,
    double GearsClaimed,
    bool RestartedFromStall);
