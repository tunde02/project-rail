using System.Collections.Immutable;

namespace DesktopRail.Core;

public enum ZoneType
{
    Fuel = 0,
    Engine = 1,
    Inn = 2,
    Workshop = 3,
}

public enum TrainMotionState
{
    Running,
    DockedAtStation,
    StayingAtStation,
    StalledOutOfFuel,
}

public enum StallReason
{
    None = 0,
    OutOfFuel = 1,
    WeatherTuner = 2,
}

public sealed record SectionDefinition(
    int Index,
    double Distance,
    int StationCount,
    int CoreStoryCount,
    int StoryLength,
    string EmotionId,
    double TunerGears);

public static class EconomyRules
{
    public const double BaseStopMinutes = 5.0;       public const double FirstStopDistance = 0.80;    public const double DwellSeconds = 60.0;     
    public const int StoryCycleMultiplier = 2;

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

     public static SectionDefinition Section(int section) =>
        Sections[Math.Clamp(section, 0, Sections.Count - 1)];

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
    public const int FirstCrewSectionStop = 3;
    public static readonly ZoneType[] DefaultCrewZoneOrder = { ZoneType.Engine, ZoneType.Inn, ZoneType.Workshop, ZoneType.Fuel };

    public const double OfflineProductionRate = 0.5;           public const double OfflineMaxHours = 12.0;
    public const double OfflineMaxSeconds = OfflineMaxHours * 3600.0;
    public const double OfflineReportMinSeconds = 300.0;       public const double LockGraceSeconds = 3600.0;             public const double AlertCooldownSeconds = 300.0;      
     public const double FuelPerMin = 100.0;          public const double FuelStep = 0.15;             public const double LoadPerExtraCabin = 0.04;    public const double FuelSellPrice = 5.0;         public const double FuelBuyBasePrice = 20.0;     public const double GearSellBasePrice = 20.0;    public const double TankHours = 2.0;             public const double RestartMinutes = 10.0;           public const double MinStallSeconds = 180.0;

    public const double EngineStep = 0.05;       
    public const double BaseSeats = 4.0;
    public const double BaseOccupancy = 0.75;
    public const double UnitFare = 2_800.0;          public const double StopBonusBase = 2_500.0; 
    public const double GearsPerMin = 28.0;          public const double StoreHours = 3.0;        
    public const double StoryCrewBonus = 0.2;
    public const double GeneralCrewBonus = 0.05;

    public const double UpgradeGrowth = 1.22;
    public const double EngineUpgradeGrowth = 1.42;
    public const double CabinGrowth = 1.32;          public const double CabinBaseGear = 2_400.0;     public const int CabinsPerVisualCar = 5;         public const int MaxExtraVisualCars = 3;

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

     public static double UpgradeBaseGear(ZoneType zone) => zone switch
    {
        ZoneType.Fuel or ZoneType.Engine or ZoneType.Inn or ZoneType.Workshop => 0.0,
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };

    public const double MilestoneMultiplier = 1.5;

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

     public static int MaxLevel(ZoneType zone, int section)
    {
        int k = Section(section).Index;
        return zone == ZoneType.Engine ? 7 + 3 * k : 15 + 3 * k;
    }

     public static int MaxCabins(ZoneType zone, int section)
    {
        if (zone == ZoneType.Engine) return 1;
        int k = Section(section).Index;
        return 5 + 5 * k;
    }

     public static int VisualCarCount(ZoneType zone, int cabins)
    {
        if (zone == ZoneType.Engine) return 1;
        int c = Math.Max(1, cabins);
        return 1 + Math.Min(MaxExtraVisualCars, c / CabinsPerVisualCar);
    }

     public static double CrewDivisor(ZoneType zone, int cabins)
    {
        if (zone == ZoneType.Engine) return 1.0;
        int c = Math.Max(1, cabins);
        return 1.0 + (c - 1) / (double)CabinsPerVisualCar;
    }

     public static double CrewMultiplier(ZoneType zone, int cabins, int storyCrew, int generalCrew) =>
        1.0 + (StoryCrewBonus * storyCrew + GeneralCrewBonus * generalCrew) / CrewDivisor(zone, cabins);

     public static (double Coins, double Gears) UpgradeCost(ZoneType zone, int currentLevel)
    {
        if (currentLevel < 1) throw new ArgumentOutOfRangeException(nameof(currentLevel));
        double growth = zone == ZoneType.Engine ? EngineUpgradeGrowth : UpgradeGrowth;
        double factor = Math.Pow(growth, currentLevel - 1);
        return (Math.Round(UpgradeBaseCoin(zone) * factor), Math.Round(UpgradeBaseGear(zone) * factor));
    }

     public static (double Coins, double Gears) AddCabinCost(ZoneType zone, int currentCabins)
    {
        if (zone == ZoneType.Engine) throw new ArgumentOutOfRangeException(nameof(zone), "Engine does not support cabins.");
        if (currentCabins < 1) throw new ArgumentOutOfRangeException(nameof(currentCabins));
        double factor = Math.Pow(CabinGrowth, currentCabins - 1);
        return (Math.Round(UpgradeBaseCoin(zone) * 2.0 * factor), Math.Round(CabinBaseGear * factor));
    }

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

     public static double FuelBuyPrice(int stationIndex)
    {
        int idx = ((stationIndex % StationPriceMultipliers.Length) + StationPriceMultipliers.Length) % StationPriceMultipliers.Length;
        return Math.Round(FuelBuyBasePrice * StationPriceMultipliers[idx]);
    }

     public static double GearSellPrice(int stationIndex)
    {
        int idx = ((stationIndex % StationPriceMultipliers.Length) + StationPriceMultipliers.Length) % StationPriceMultipliers.Length;
        return Math.Round(GearSellBasePrice * StationPriceMultipliers[idx]);
    }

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

        public static int RequiredSectionStops(int section)
    {
        var def = Section(section);
        return (def.CoreStoryCount * StoryCycleMultiplier - 1) * def.StoryLength;
    }

       public static double CrewPlacementCost(int settledStoryCrewCount)
    {
        if (settledStoryCrewCount < 0) throw new ArgumentOutOfRangeException(nameof(settledStoryCrewCount));
        return 0.0;
    }

     public static double EmotionTunerCost(int section) => Section(section).TunerGears;
}
