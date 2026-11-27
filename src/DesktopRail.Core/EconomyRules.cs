namespace DesktopRail.Core;

/// <summary>열차의 4대 핵심 구역. 키보드 그룹(1~4)과 1:1 대응한다(GDD 4.1).</summary>
public enum ZoneType
{
    Fuel = 0,
    Engine = 1,
    Inn = 2,
    Workshop = 3,
}

/// <summary>열차 운행 상태(GDD 4.2, 4.4.5).</summary>
public enum TrainMotionState
{
    Running,
    DockedAtStation,
    StayingAtStation,
    StalledOutOfFuel,
}

/// <summary>
/// GDD 4.4절 및 tools/economy_sim.py와 동일한 경제·운행 규칙 상수와 공식.
/// 수치가 바뀌면 economy_sim.py와 GDD 4.4.11을 함께 맞춘다.
/// </summary>
public static class EconomyRules
{
    public const double BaseStopMinutes = 12.0;     // 1레벨 속도로 거리 1.0 주행 시간(분, 2026-11-27 D8·④ 재보정)
    public const double FirstStopDistance = 0.67;   // 오프닝 첫 역 거리(약 8분)
    public const double DwellSeconds = 60.0;        // 정류장 자동 정차 시간(1분)

    public static readonly double[] SectionDistances = { 1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5 };
    public static readonly int[] SectionStationCounts = { 3, 4, 4, 5, 5, 6, 6 };

    // Phase 3: 구간별 핵심 사연·감정 조율·승무원·오프라인·알림 규칙 (tools/economy_sim.py, GDD 4.4.1·4.4.6~4.4.8·4.4.11 단일 권위 출처)
    public static readonly int[] SectionCoreStoryCounts = { 2, 5, 8, 8, 11, 10, 10 }; // 총 54개 (0구간 C-1: 2×4=정준 12정차, 루카 만남·합류에 밀려 제때 읽으면 14정차)
    public static readonly int[] SectionStoryLengths = { 4, 5, 5, 6, 6, 7, 8 };
    public const int StoryCycleMultiplier = 2;
    public static readonly string[] EmotionIds = { "joy", "curiosity", "delight", "sadness", "anger", "fear", "love" };
    public static readonly double[] EmotionTunerGears = { 70.0, 1890.0, 4780.0, 7300.0, 15380.0, 29910.0, 38420.0 }; // economy_sim.py 재보정(효율 금화 전용·선실 톱니 34)

    public const int MaxStoryCrewPerCar = 2;
    public const int MaxGeneralCrewPerCar = 1;
    public const double CrewBaseCoinCost = 100.0;
    public const double CrewCostGrowth = 1.6;
    public const int FirstCrewSectionStop = 3; // 0구간 2번째 정류장에서 만나고, 만남 대화를 읽은 다음 정류장(제때 읽으면 3번째)에서 합류(GDD 4.4.6, 2026-11-27 오너 실기 피드백. 이전: 2번째 정류장 도착 즉시)
    public static readonly ZoneType[] DefaultCrewZoneOrder = { ZoneType.Engine, ZoneType.Inn, ZoneType.Workshop, ZoneType.Fuel };

    public const double OfflineProductionRate = 0.5;          // 버프 제외 생산량의 50%
    public const double OfflineMaxHours = 12.0;
    public const double OfflineMaxSeconds = OfflineMaxHours * 3600.0; // 43,200초
    public const double OfflineReportMinSeconds = 300.0;      // 오프라인 정산 비모달 HUD 배지 표시 기준 5분(오너 결정 4)
    public const double LockGraceSeconds = 3600.0;            // 화면 잠금 60분 이하는 실행 중 간주
    public const double AlertCooldownSeconds = 600.0;         // 일반 도착 알림 최소 간격 10분(GDD 4.4.1)

    public const double FuelPerMin = 1.0;           // 1레벨 연료실 생산량 = 1레벨 빈 열차 소비량
    public const double FuelStep = 0.15;            // 연료실 배율 = 1 + 0.15(L-1)
    public const double LoadPerExtraCabin = 0.04;   // 기본 3선실(연료·여관·공방 각 1) 초과 선실당 소비 +4% (임시값, ④에서 확정, PHASE3E_TECH 5.1절)
    public const double FuelSellPrice = 0.5;        // 남는 연료 판매가
    public const double FuelBuyBasePrice = 2.0;     // 역 연료 기준 매입가
    public const double GearSellBasePrice = 2.0;    // 역 톱니 기준 판매가 (역 시세 배율 적용, 2026-11-27 오너 피드백)
    public const double TankHours = 8.0;            // 연료 탱크 용량: 1레벨 소비의 8시간분 × 하중
    public const double RestartMinutes = 30.0;      // 연료 부족 정지 후 재출발 기준(현재 속도 30분분)

    public const double EngineStep = 0.05;          // 기관실 속도 배율 = 1 + 0.05(L-1)

    public const double BaseSeats = 4.0;
    public const double BaseOccupancy = 0.75;
    public const double UnitFare = 5.0;
    public const double StopBonusBase = 5.0;        // 거리 1.0당 금화 5, 구간마다 ×2

    public const double GearsPerMin = 0.28;
    public const double StoreHours = 3.0;           // 공방 창고: 버프 제외 생산의 3시간분(PHASE3E_TECH 6절 재보정)

    public const double StoryCrewBonus = 0.2;
    public const double GeneralCrewBonus = 0.05;

    public const double UpgradeGrowth = 1.22;
    public const double EngineUpgradeGrowth = 1.42;
    public const double CabinGrowth = 1.32;         // 선실 증설 비용 증가율 (④ 재보정 확정)
    public const double CabinBaseGear = 34.0;       // 선실 증설 전용 톱니 기본값 (효율 업그레이드 톱니 0 전환 반영)
    public const int CabinsPerVisualCar = 5;        // 선실 5개마다 그림 칸 +1 (최대 +3 → 총 4칸, A4)
    public const int MaxExtraVisualCars = 3;

    public static readonly double[] StationPriceMultipliers = { 1.0, 0.8, 1.2, 0.9, 1.3, 1.1 };

    public static KeyGroup ToKeyGroup(ZoneType zone) => (KeyGroup)((int)zone + 1);

    public static double UpgradeBaseCoin(ZoneType zone) => zone switch
    {
        ZoneType.Fuel => 12.0,
        ZoneType.Engine => 30.0,
        ZoneType.Inn => 15.0,
        ZoneType.Workshop => 12.0,
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };

    /// <summary>효율 업그레이드는 금화만 소비한다(2026-11-27 오너 결정: 톱니는 선실 증설·감정 조율 전용).</summary>
    public static double UpgradeBaseGear(ZoneType zone) => zone switch
    {
        ZoneType.Fuel or ZoneType.Engine or ZoneType.Inn or ZoneType.Workshop => 0.0,
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };

    public const double MilestoneMultiplier = 1.5;

    /// <summary>구역별 시설 배율(GDD 4.4.5). 여관·공방은 5레벨마다 ×1.5 마일스톤.</summary>
    public static double FacilityMultiplier(ZoneType zone, int level)
    {
        if (level < 1) throw new ArgumentOutOfRangeException(nameof(level));
        return zone switch
        {
            ZoneType.Fuel => 1.0 + FuelStep * (level - 1),
            ZoneType.Engine => 1.0 + EngineStep * (level - 1),
            ZoneType.Inn or ZoneType.Workshop => (1.0 + 0.25 * (level - 1)) * Math.Pow(MilestoneMultiplier, level / 5),
            _ => throw new ArgumentOutOfRangeException(nameof(zone)),
        };
    }

    /// <summary>구간 k(0~6)에서의 구역별 최대 레벨(GDD 4.4.6).</summary>
    public static int MaxLevel(ZoneType zone, int section)
    {
        int k = Math.Clamp(section, 0, SectionDistances.Length - 1);
        return zone == ZoneType.Engine ? 7 + 3 * k : 15 + 3 * k;
    }

    /// <summary>구간 k(0~6)에서의 구역당 최대 선실 수(PHASE3E_TECH 5.2절). 기관실은 항상 1 고정.</summary>
    public static int MaxCabins(ZoneType zone, int section)
    {
        if (zone == ZoneType.Engine) return 1;
        int k = Math.Clamp(section, 0, SectionDistances.Length - 1);
        return 5 + 5 * k;
    }

    /// <summary>선실 수 C에 따른 그림 칸 수 V = 1 + min(3, floor(C / 5)) (PHASE3E_TECH 5.1절, A4). 기관실은 항상 1.</summary>
    public static int VisualCarCount(ZoneType zone, int cabins)
    {
        if (zone == ZoneType.Engine) return 1;
        int c = Math.Max(1, cabins);
        return 1 + Math.Min(MaxExtraVisualCars, c / CabinsPerVisualCar);
    }

    /// <summary>승무원 배율의 연속 분모 D = 1 + (C - 1) / 5 (PHASE3E_TECH 5.1절, A6). 기관실은 1.</summary>
    public static double CrewDivisor(ZoneType zone, int cabins)
    {
        if (zone == ZoneType.Engine) return 1.0;
        int c = Math.Max(1, cabins);
        return 1.0 + (c - 1) / (double)CabinsPerVisualCar;
    }

    /// <summary>구역 승무원 배율 = 1 + (0.2 × 사연 + 0.05 × 일반) / D (PHASE3E_TECH 5.1절, A6).</summary>
    public static double CrewMultiplier(ZoneType zone, int cabins, int storyCrew, int generalCrew) =>
        1.0 + (StoryCrewBonus * storyCrew + GeneralCrewBonus * generalCrew) / CrewDivisor(zone, cabins);

    /// <summary>효율 업그레이드 비용(금화, 톱니). 구역 단일 레벨 트랙(PHASE3E_TECH 5.2절).</summary>
    public static (double Coins, double Gears) UpgradeCost(ZoneType zone, int currentLevel)
    {
        if (currentLevel < 1) throw new ArgumentOutOfRangeException(nameof(currentLevel));
        double growth = zone == ZoneType.Engine ? EngineUpgradeGrowth : UpgradeGrowth;
        double factor = Math.Pow(growth, currentLevel - 1);
        return (UpgradeBaseCoin(zone) * factor, UpgradeBaseGear(zone) * factor);
    }

    /// <summary>선실 증설 비용(금화, 톱니). currentCabins는 현재 해당 구역 선실 수(1 이상). 기본 금화는 효율 업그레이드 기본의 2배, 톱니는 10(임시값).</summary>
    public static (double Coins, double Gears) AddCabinCost(ZoneType zone, int currentCabins)
    {
        if (zone == ZoneType.Engine) throw new ArgumentOutOfRangeException(nameof(zone), "Engine does not support cabins.");
        if (currentCabins < 1) throw new ArgumentOutOfRangeException(nameof(currentCabins));
        double factor = Math.Pow(CabinGrowth, currentCabins - 1);
        return (UpgradeBaseCoin(zone) * 2.0 * factor, CabinBaseGear * factor);
    }

    /// <summary>역별 탑승률 배율(구간 평균 1.0 = 탑승률 75%, GDD 4.4.5).</summary>
    public static double StationOccupancyMultiplier(int section, int stationIndex)
    {
        int k = Math.Clamp(section, 0, SectionStationCounts.Length - 1);
        int count = SectionStationCounts[k];
        double[] pattern = count switch
        {
            3 => new[] { 1.0, 0.8, 1.2 },
            4 => new[] { 1.1, 0.8, 1.2, 0.9 },
            5 => new[] { 1.0, 0.8, 1.2, 0.9, 1.1 },
            _ => new[] { 1.0, 0.8, 1.2, 0.9, 1.15, 0.95 },
        };
        int idx = ((stationIndex % pattern.Length) + pattern.Length) % pattern.Length;
        return pattern[idx];
    }

    /// <summary>역별 연료 매입 단가(금화/연료 1).</summary>
    public static double FuelBuyPrice(int stationIndex)
    {
        int idx = ((stationIndex % StationPriceMultipliers.Length) + StationPriceMultipliers.Length) % StationPriceMultipliers.Length;
        return FuelBuyBasePrice * StationPriceMultipliers[idx];
    }

    /// <summary>역별 톱니 판매 단가(금화/톱니 1). 정류장 정차 중 톱니를 판매해 금화로 바꿀 때 적용한다.</summary>
    public static double GearSellPrice(int stationIndex)
    {
        int idx = ((stationIndex % StationPriceMultipliers.Length) + StationPriceMultipliers.Length) % StationPriceMultipliers.Length;
        return GearSellBasePrice * StationPriceMultipliers[idx];
    }

    /// <summary>구간·역 인덱스별 표시 이름(0구간 황혼의 구름 고가선 외 확장 가능).</summary>
    public static string StationName(int section, int stationIndex)
    {
        int k = Math.Clamp(section, 0, SectionStationCounts.Length - 1);
        int count = SectionStationCounts[k];
        int idx = ((stationIndex % count) + count) % count;
        if (k == 0)
        {
            return idx switch
            {
                0 => "벙커 외곽 간이역",
                1 => "노을빛 아치 정류장",
                _ => "황동 종탑 중앙역",
            };
        }
        return $"{k}구간 {idx + 1}번 정류장";
    }

    /// <summary>
    /// 구간의 마지막 핵심 사연이 끝나는 정차 수(오너 결정: 마지막 사연 뒤 일반 정차 대기 없음).
    /// 공식: (핵심 사연 수 × 2 − 1) × 사연 길이. 0구간(4×4) = 28정차.
    /// </summary>
    public static int RequiredSectionStops(int section)
    {
        int k = Math.Clamp(section, 0, SectionDistances.Length - 1);
        return (SectionCoreStoryCounts[k] * StoryCycleMultiplier - 1) * SectionStoryLengths[k];
    }

    /// <summary>
    /// 사연 승무원 일회성 배치 비용(GDD 4.4.6 + 오너 결정: 첫 승무원 settledCount=0만 0G 무료).
    /// 0(1번째) = 0G, 1(2번째) = 160G, 2(3번째) = 256G.
    /// </summary>
    public static double CrewPlacementCost(int settledStoryCrewCount)
    {
        if (settledStoryCrewCount < 0) throw new ArgumentOutOfRangeException(nameof(settledStoryCrewCount));
        if (settledStoryCrewCount == 0) return 0.0;
        return CrewBaseCoinCost * Math.Pow(CrewCostGrowth, settledStoryCrewCount);
    }

    /// <summary>구간 k(0~6)의 감정 조율 장치 필요 톱니(GDD 4.4.11).</summary>
    public static double EmotionTunerCost(int section)
    {
        int k = Math.Clamp(section, 0, EmotionTunerGears.Length - 1);
        return EmotionTunerGears[k];
    }
}
