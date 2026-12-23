using System.Collections.Immutable;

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
/// 정지 사유(COMPANION_V2_TECH 2.2절). 단위 ①에서는 세이브 v3 필드로 저장·복원만 하고 동작은 단위 ②에서 붙인다.
/// 세이브에서는 LenientEnumConverter로 읽어 모르는 값이 와도 None으로 떨어지게 한다(1.4절 1항 위험 회피).
/// </summary>
public enum StallReason
{
    None = 0,
    OutOfFuel = 1,
    WeatherTuner = 2,
}

/// <summary>
/// 구간 k(0~6)의 경제·운행·서사 정준 정의(GDD 4.4절, tools/economy_sim.py 단일 권위 표, OOP 분석 C4).
/// </summary>
public sealed record SectionDefinition(
    int Index,
    double Distance,
    int StationCount,
    int CoreStoryCount,
    int StoryLength,
    string EmotionId,
    double TunerGears);

/// <summary>
/// GDD 4.4절 및 tools/economy_sim.py와 동일한 경제·운행 규칙 상수와 공식.
/// 수치가 바뀌면 economy_sim.py와 GDD 4.4.11을 함께 맞춘다.
/// </summary>
public static class EconomyRules
{
    public const double BaseStopMinutes = 5.0;      // 1레벨 속도로 거리 1.0 주행 시간(분, 2026-11-29 결정 2-A: 0구간 5분 정차)
    public const double FirstStopDistance = 0.80;   // 오프닝 첫 역 거리(약 4분)
    public const double DwellSeconds = 60.0;        // 정류장 자동 정차 시간(1분)

    public const int StoryCycleMultiplier = 2;

    /// <summary>
    /// 구간 0~6의 단일 권위 정의 표(tools/economy_sim.py, GDD 4.4.1·4.4.6~4.4.8·4.4.11).
    /// 핵심 사연 총 62개(0구간 결정 1-A·2-A: 3×3=정준 15정차, 브람 만남·합류에 밀려 제때 읽으면 17정차).
    /// 조율 톱니는 0구간 고정(35), 1~6구간 economy_sim.py 보정 기준.
    /// </summary>
    public static readonly IReadOnlyList<SectionDefinition> Sections = Array.AsReadOnly(new SectionDefinition[]
    {
        new(0, 1.00, 3,  3, 3, "joy",            3_500.0),
        new(1, 2.40, 4,  7, 5, "curiosity",    177_200.0),
        new(2, 3.00, 4,  9, 5, "delight",      478_000.0),
        new(3, 3.60, 5,  9, 6, "sadness",      702_780.0),
        new(4, 4.20, 5, 12, 6, "anger",      1_444_700.0),
        new(5, 4.80, 6, 11, 7, "fear",       2_833_380.0),
        new(6, 5.40, 6, 11, 8, "love",       3_667_760.0),
    });

    /// <summary>구간 k(0~6)의 정의를 범위 보정(Clamp)해 반환한다.</summary>
    public static SectionDefinition Section(int section) =>
        Sections[Math.Clamp(section, 0, Sections.Count - 1)];

    // 기존 호출부·테스트 호환용 불변 파생 배열(단일 출처: Sections, 외부 변조 차단)
    public static readonly ImmutableArray<double> SectionDistances = [.. Sections.Select(s => s.Distance)];
    public static readonly ImmutableArray<int> SectionStationCounts = [.. Sections.Select(s => s.StationCount)];
    public static readonly ImmutableArray<int> SectionCoreStoryCounts = [.. Sections.Select(s => s.CoreStoryCount)];
    public static readonly ImmutableArray<int> SectionStoryLengths = [.. Sections.Select(s => s.StoryLength)];
    public static readonly ImmutableArray<string> EmotionIds = [.. Sections.Select(s => s.EmotionId)];
    public static readonly ImmutableArray<double> EmotionTunerGears = [.. Sections.Select(s => s.TunerGears)];

    public const int MaxStoryCrewPerCar = 2;
    public const int MaxGeneralCrewPerCar = 1;
    public const double CrewBaseCoinCost = 100_000.0;
    public const double CrewCostGrowth = 1.6;
    public const int FirstCrewSectionStop = 3; // 0구간 2번째 정류장에서 만나고, 만남 대화를 읽은 다음 정류장(제때 읽으면 3번째)에서 합류(GDD 4.4.6, 2026-11-27 오너 실기 피드백. 이전: 2번째 정류장 도착 즉시)
    public static readonly ZoneType[] DefaultCrewZoneOrder = { ZoneType.Engine, ZoneType.Inn, ZoneType.Workshop, ZoneType.Fuel };

    public const double OfflineProductionRate = 0.5;          // 버프 제외 생산량의 50%
    public const double OfflineMaxHours = 12.0;
    public const double OfflineMaxSeconds = OfflineMaxHours * 3600.0; // 43,200초
    public const double OfflineReportMinSeconds = 300.0;      // 오프라인 정산 비모달 HUD 배지 표시 기준 5분(오너 결정 4)
    public const double LockGraceSeconds = 3600.0;            // 화면 잠금 60분 이하는 실행 중 간주
    public const double AlertCooldownSeconds = 300.0;         // 일반 도착 알림 최소 간격 5분(0구간 5분 정차 맞춰 단축, 이전 600초)

    // 정수 스케일 기준(2026-12-24 오너 결정): 연료 ×100, 톱니 ×100, 금화 ×1000으로 모든 자원·생산량·단가를 정수화.
    public const double FuelPerMin = 100.0;         // 1레벨 연료실 생산량 = 1레벨 빈 열차 소비량 (정수)
    public const double FuelStep = 0.15;            // 연료실 배율 = 1 + 0.15(L-1) → 레벨당 +15/분 정수
    public const double LoadPerExtraCabin = 0.04;   // 기본 3선실 초과 선실당 소비 +4% → 선실당 +4/분 정수
    public const double FuelSellPrice = 5.0;        // 남는 연료 판매가 (5G/연료, 정수)
    public const double FuelBuyBasePrice = 20.0;    // 역 연료 기준 매입가 (역 시세 0.8~1.3 → 16~26G 정수)
    public const double GearSellBasePrice = 20.0;   // 역 톱니 기준 판매가 (역 시세 0.8~1.3 → 16~26G 정수)
    public const double TankHours = 2.0;            // 연료 탱크 용량: 1레벨 소비의 2시간분 × 하중(COMPANION_V2_TECH 2.1절, 이전 8시간분)
    public const double RestartMinutes = 10.0;      // 연료 부족 정지 후 재출발 기준(현재 속도 10분분, 2026-11-28 오너 결정. 이전 30분)
    /// <summary>
    /// 정지(연료 부족·기상 조율기 냉각) 뒤 재출발까지 최소 정차 시간(초, COMPANION_V2_TECH 2.2절).
    /// 이유: 탱크가 2시간분으로 줄어 정지가 잦아질 때 정지→1초 뒤 출발로 연출이 깜빡이는 것을 막는다.
    /// </summary>
    public const double MinStallSeconds = 180.0;

    public const double EngineStep = 0.05;          // 기관실 속도 배율 = 1 + 0.05(L-1)

    public const double BaseSeats = 4.0;
    public const double BaseOccupancy = 0.75;
    public const double UnitFare = 2_800.0;         // 0구간 5분 정차 단축 비례 보정 ×1000 정수화
    public const double StopBonusBase = 2_500.0;    // 거리 1.0당 금화 2,500, 구간마다 ×2

    public const double GearsPerMin = 28.0;         // 1레벨 공방 생산량 28/분 (레벨당 +7/분 정수)
    public const double StoreHours = 3.0;           // 공방 창고: 버프 제외 생산의 3시간분(PHASE3E_TECH 6절 재보정)

    public const double StoryCrewBonus = 0.2;
    public const double GeneralCrewBonus = 0.05;

    public const double UpgradeGrowth = 1.22;
    public const double EngineUpgradeGrowth = 1.42;
    public const double CabinGrowth = 1.32;         // 선실 증설 비용 증가율 (④ 재보정 확정)
    public const double CabinBaseGear = 2_400.0;    // 선실 증설 전용 톱니 기본값 (×100 정수화)
    public const int CabinsPerVisualCar = 5;        // 선실 5개마다 그림 칸 +1 (최대 +3 → 총 4칸, A4)
    public const int MaxExtraVisualCars = 3;

    public static readonly double[] StationPriceMultipliers = { 1.0, 0.8, 1.2, 0.9, 1.3, 1.1 };

    public static KeyGroup ToKeyGroup(ZoneType zone) => (KeyGroup)((int)zone + 1);

    public static double UpgradeBaseCoin(ZoneType zone) => zone switch
    {
        ZoneType.Fuel => 12_000.0,
        ZoneType.Engine => 30_000.0,
        ZoneType.Inn => 15_000.0,
        ZoneType.Workshop => 12_000.0,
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
        int k = Section(section).Index;
        return zone == ZoneType.Engine ? 7 + 3 * k : 15 + 3 * k;
    }

    /// <summary>구간 k(0~6)에서의 구역당 최대 선실 수(PHASE3E_TECH 5.2절). 기관실은 항상 1 고정.</summary>
    public static int MaxCabins(ZoneType zone, int section)
    {
        if (zone == ZoneType.Engine) return 1;
        int k = Section(section).Index;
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

    /// <summary>효율 업그레이드 비용(금화, 톱니). 구역 단일 레벨 트랙(PHASE3E_TECH 5.2절). 정수 반올림.</summary>
    public static (double Coins, double Gears) UpgradeCost(ZoneType zone, int currentLevel)
    {
        if (currentLevel < 1) throw new ArgumentOutOfRangeException(nameof(currentLevel));
        double growth = zone == ZoneType.Engine ? EngineUpgradeGrowth : UpgradeGrowth;
        double factor = Math.Pow(growth, currentLevel - 1);
        return (Math.Round(UpgradeBaseCoin(zone) * factor), Math.Round(UpgradeBaseGear(zone) * factor));
    }

    /// <summary>선실 증설 비용(금화, 톱니). currentCabins는 현재 해당 구역 선실 수(1 이상). 기본 금화는 효율 기본의 2배, 기본 톱니는 CabinBaseGear(2,400). 정수 반올림.</summary>
    public static (double Coins, double Gears) AddCabinCost(ZoneType zone, int currentCabins)
    {
        if (zone == ZoneType.Engine) throw new ArgumentOutOfRangeException(nameof(zone), "Engine does not support cabins.");
        if (currentCabins < 1) throw new ArgumentOutOfRangeException(nameof(currentCabins));
        double factor = Math.Pow(CabinGrowth, currentCabins - 1);
        return (Math.Round(UpgradeBaseCoin(zone) * 2.0 * factor), Math.Round(CabinBaseGear * factor));
    }

    /// <summary>역별 탑승률 배율(구간 평균 1.0 = 탑승률 75%, GDD 4.4.5).</summary>
    public static double StationOccupancyMultiplier(int section, int stationIndex)
    {
        int count = Section(section).StationCount;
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

    /// <summary>역별 연료 매입 단가(금화/연료 1, 정수).</summary>
    public static double FuelBuyPrice(int stationIndex)
    {
        int idx = ((stationIndex % StationPriceMultipliers.Length) + StationPriceMultipliers.Length) % StationPriceMultipliers.Length;
        return Math.Round(FuelBuyBasePrice * StationPriceMultipliers[idx]);
    }

    /// <summary>역별 톱니 판매 단가(금화/톱니 1, 정수). 정류장 정차 중 톱니를 판매해 금화로 바꿀 때 적용한다.</summary>
    public static double GearSellPrice(int stationIndex)
    {
        int idx = ((stationIndex % StationPriceMultipliers.Length) + StationPriceMultipliers.Length) % StationPriceMultipliers.Length;
        return Math.Round(GearSellBasePrice * StationPriceMultipliers[idx]);
    }

    /// <summary>구간·역 인덱스별 표시 이름(0구간 황혼의 구름 고가선 외 확장 가능).</summary>
    public static string StationName(int section, int stationIndex)
    {
        var def = Section(section);
        int idx = ((stationIndex % def.StationCount) + def.StationCount) % def.StationCount;
        if (def.Index == 0)
        {
            return idx switch
            {
                0 => "노을 고가 진입역",
                1 => "붉은 벽돌 우편소",
                _ => "황동 종탑 광장역",
            };
        }
        return $"{def.Index}구간 {idx + 1}번 정류장";
    }

    /// <summary>
    /// 구간의 마지막 핵심 사연이 끝나는 정차 수(오너 결정: 마지막 사연 뒤 일반 정차 대기 없음).
    /// 공식: (핵심 사연 수 × 2 − 1) × 사연 길이. 0구간(D8 C-1, 2×4) = 정준 12정차.
    /// </summary>
    public static int RequiredSectionStops(int section)
    {
        var def = Section(section);
        return (def.CoreStoryCount * StoryCycleMultiplier - 1) * def.StoryLength;
    }

    /// <summary>
    /// 사연 승무원 일회성 배치 비용 — 2026-11-28 오너 결정으로 전면 무료(0G) 개편.
    /// </summary>
    public static double CrewPlacementCost(int settledStoryCrewCount)
    {
        if (settledStoryCrewCount < 0) throw new ArgumentOutOfRangeException(nameof(settledStoryCrewCount));
        return 0.0;
    }

    /// <summary>구간 k(0~6)의 감정 조율 장치 필요 톱니(GDD 4.4.11).</summary>
    public static double EmotionTunerCost(int section) => Section(section).TunerGears;
}
