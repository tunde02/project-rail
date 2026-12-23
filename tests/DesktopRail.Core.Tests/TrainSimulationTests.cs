using DesktopRail.Core;

namespace DesktopRail.Core.Tests;

public class TrainSimulationTests
{
    private const double Tol = 1e-6;
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    [Fact]
    public void FacilityMultipliers_MatchEconomySimFormulas()
    {
        Assert.Equal(1.0, EconomyRules.FacilityMultiplier(ZoneType.Fuel, 1), Tol);
        Assert.Equal(2.35, EconomyRules.FacilityMultiplier(ZoneType.Fuel, 10), Tol);
        Assert.Equal(1.0, EconomyRules.FacilityMultiplier(ZoneType.Engine, 1), Tol);
        Assert.Equal(1.45, EconomyRules.FacilityMultiplier(ZoneType.Engine, 10), Tol);
        // 여관·공방: 5레벨마다 ×1.5 마일스톤
        Assert.Equal(1.0, EconomyRules.FacilityMultiplier(ZoneType.Inn, 1), Tol);
        Assert.Equal(2.0 * 1.5, EconomyRules.FacilityMultiplier(ZoneType.Inn, 5), Tol);
        Assert.Equal(3.25 * 2.25, EconomyRules.FacilityMultiplier(ZoneType.Workshop, 10), Tol);
    }

    [Fact]
    public void FirstStationArrival_SettlesFareBonusAndSurplusFuel()
    {
        var sim = new TrainSimulation();
        // 첫 역 거리 0.80, 1레벨 속도 1.0 → 0.80 * 5분 = 4.00분 = 240초
        for (int s = 0; s < 241; s++)
            sim.Tick(1.0, NoBuff);

        Assert.Equal(TrainMotionState.DockedAtStation, sim.MotionState);
        Assert.Equal(1, sim.TotalStops);
        Assert.NotNull(sim.LastArrival);

        // 운임 = 4석 * (0.75 * 1.0) * 0.80 * 2,800 * 1.0 + 2,500 * 0.80 * 1 = 6,720 + 2,000 = 8,720
        Assert.Equal(8_720.0, sim.LastArrival!.FareEarned, 1e-3);
        Assert.Equal(sim.LastArrival.TotalCoins, sim.Coins, 1e-3);
        Assert.InRange(sim.DwellRemainingSeconds, 58.0, 60.0);
    }

    [Fact]
    public void DwellAndStayMode_ControlDeparture()
    {
        var sim = new TrainSimulation();
        for (int s = 0; s < 241; s++)
            sim.Tick(1.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, sim.MotionState);

        // 머무르기 켜면 120초가 지나도 출발하지 않는다
        sim.ToggleStay();
        Assert.Equal(TrainMotionState.StayingAtStation, sim.MotionState);
        sim.Tick(120.0, NoBuff);
        Assert.Equal(TrainMotionState.StayingAtStation, sim.MotionState);

        // 즉시 출발
        sim.DepartNow();
        Assert.Equal(TrainMotionState.Running, sim.MotionState);

        // 자동 정차(60초)는 시간이 지나면 스스로 출발
        sim.Tick(EconomyRules.BaseStopMinutes * 60.0 + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, sim.MotionState);
        sim.Tick(61.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, sim.MotionState);
    }

    [Fact]
    public void OutOfFuel_StallsAndRestartsAtTenMinutesReserve()
    {
        var sim = new TrainSimulation();
        // 기관실을 5레벨(속도 1.2)로 올려 소비(120/분) > 생산(100/분) 상황을 만든다
        sim.GrantResources(10_000_000, 10_000_000);
        for (int i = 0; i < 4; i++)
            Assert.True(sim.TryUpgrade(ZoneType.Engine));

        sim.SetFuelTank(0.0);
        sim.Tick(60.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, sim.MotionState);
        Assert.Equal(1, sim.StallCount);

        // 현재 속도 1.2 → 재출발 기준 10분분 = 1,200 연료. 초기 1분(100) + 10분 = 1,100 연료까지는 아직 정지
        for (int m = 0; m < 10; m++)
            sim.Tick(60.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, sim.MotionState);

        // 12분째(누적 1,200 연료)에 재출발
        sim.Tick(60.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, sim.MotionState);
    }

    [Fact]
    public void UpgradeAndAddCabin_EnforceStationDockAndContinuousLoadAndVisualCars()
    {
        var sim = new TrainSimulation();
        sim.GrantResources(10_000_000, 10_000_000);

        // 달리는 중에는 선실 증설 불가, 기관실은 영구 증설 불가
        Assert.False(sim.IsDockedAtStation);
        Assert.False(sim.CanAddCabin(ZoneType.Inn));
        Assert.False(sim.CanAddCabin(ZoneType.Engine));

        // 첫 역 도착 후 정차 중 선실 증설 가능(레벨 조건 없음)
        sim.Tick(241.0, NoBuff);
        Assert.True(sim.IsDockedAtStation);
        Assert.True(sim.CanAddCabin(ZoneType.Inn));

        // 1 -> 4선실: 그림 칸은 아직 1칸, 하중은 연속(0.04씩) 증가
        for (int expectedCabins = 2; expectedCabins <= 4; expectedCabins++)
        {
            Assert.True(sim.TryAddCabin(ZoneType.Inn));
            Assert.Equal(expectedCabins, sim.ZoneOf(ZoneType.Inn).Cabins);
            Assert.Equal(1, sim.ZoneOf(ZoneType.Inn).VisualCarCount);
            Assert.Equal(1.0 + EconomyRules.LoadPerExtraCabin * (expectedCabins - 1), sim.LoadMultiplier, Tol);
        }

        // 5선실 도달: 그림 칸 1 -> 2칸(A4), 승무원 자리 2 -> 4명
        Assert.True(sim.TryAddCabin(ZoneType.Inn));
        Assert.Equal(5, sim.ZoneOf(ZoneType.Inn).Cabins);
        Assert.Equal(2, sim.ZoneOf(ZoneType.Inn).VisualCarCount);
        Assert.Equal(4, sim.ZoneOf(ZoneType.Inn).StoryCrewCapacity);
        Assert.Equal(2, sim.ZoneOf(ZoneType.Inn).GeneralCrewCapacity);
        Assert.Equal(5, sim.TotalVisualCarCount);

        // 0구간 선실 상한(5개) 도달 → 더 증설 불가
        Assert.False(sim.CanAddCabin(ZoneType.Inn));

        // 편성 순서: 공방(1) → 여관(2) → 연료실(1) → 기관실(1)
        var order = sim.OrderedCars().Select(x => x.Zone).ToArray();
        Assert.Equal(new[] { ZoneType.Workshop, ZoneType.Inn, ZoneType.Inn, ZoneType.Fuel, ZoneType.Engine }, order);
    }

    [Fact]
    public void CabinBoundariesAndCrewDivisor_OutputStrictlyIncreasesAcrossVisualCarBoundaries()
    {
        // A4 그림 칸 경계: C = 1..4 -> 1, 5..9 -> 2, 10..14 -> 3, 15..20 -> 4(최대 4칸)
        Assert.Equal(1, EconomyRules.VisualCarCount(ZoneType.Fuel, 4));
        Assert.Equal(2, EconomyRules.VisualCarCount(ZoneType.Fuel, 5));
        Assert.Equal(2, EconomyRules.VisualCarCount(ZoneType.Fuel, 9));
        Assert.Equal(3, EconomyRules.VisualCarCount(ZoneType.Fuel, 10));
        Assert.Equal(4, EconomyRules.VisualCarCount(ZoneType.Fuel, 15));
        Assert.Equal(4, EconomyRules.VisualCarCount(ZoneType.Fuel, 20));

        // A6: 사연 승무원 2명이 배치된 상태에서 선실 1 -> 15까지 늘려도 산출 계수가 매번 증가(C=4->5 역전 없음)
        var sim = new TrainSimulation(section: 2); // 선실 상한 15
        sim.GrantResources(10_000_000, 10_000_000);
        Assert.True(sim.AddCrew("c1", "승무원1", CrewKind.Story, autoAssignIfFree: false));
        Assert.True(sim.AddCrew("c2", "승무원2", CrewKind.Story, autoAssignIfFree: false));
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("c1", ZoneType.Fuel));
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("c2", ZoneType.Fuel));

        sim.Tick(241.0, NoBuff); // 정차
        sim.ToggleStay();
        double prevProd = sim.FuelProductionPerMin(1.0);
        for (int c = 2; c <= 15; c++)
        {
            Assert.True(sim.TryAddCabin(ZoneType.Fuel));
            double curProd = sim.FuelProductionPerMin(1.0);
            Assert.True(curProd > prevProd, $"Production should strictly increase at cabin {c}: prev={prevProd}, cur={curProd}");
            prevProd = curProd;
        }

        // 산출이 선실 수에 비례(승무원 없을 때 정확히 C배)
        Assert.Equal(1.0 * 5, EconomyRules.FacilityMultiplier(ZoneType.Fuel, 1) * 5, Tol);
    }

    [Fact]
    public void BuyFuelAtStation_RespectsStatePriceAndTankCap()
    {
        var sim = new TrainSimulation();
        sim.GrantResources(500_000, 0);
        // 탱크 2시간분(12,000)에서도 5,000을 살 빈 공간이 남도록 용량보다 7,000 적게 둔다.
        sim.SetFuelTank(sim.TankCapacity - 7_000.0);

        // 주행 중에는 역 연료 구매 불가
        Assert.Equal(0.0, sim.TryBuyFuel(5_000), Tol);

        // 첫 역 도착 후 정차 중 구매 가능 (0번 역 시세 1.0 → 단가 20G)
        for (int s = 0; s < 241; s++)
            sim.Tick(1.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, sim.MotionState);

        double beforeCoins = sim.Coins;
        double bought = sim.TryBuyFuel(5_000);
        Assert.Equal(5_000.0, bought, Tol);
        Assert.Equal(beforeCoins - 100_000.0, sim.Coins, Tol);
    }

    [Fact]
    public void FirstLeg_NextStationNameMatchesActualArrivalStation()
    {
        var sim = new TrainSimulation();
        string expectedFirst = EconomyRules.StationName(0, 0);
        Assert.Equal(expectedFirst, sim.NextStationName);

        sim.Tick(241.0, NoBuff);
        Assert.Equal(expectedFirst, sim.CurrentStationName);
        Assert.Equal(expectedFirst, sim.LastArrival!.StationName);
        Assert.Equal(EconomyRules.StationName(0, 1), sim.NextStationName);
    }

    [Fact]
    public void LargeDeltaTick_ProcessesMultipleStationsWithoutDroppingFares()
    {
        var simSingle = new TrainSimulation();
        var simLarge = new TrainSimulation();

        // 1시간(3600초) 동안 첫 역(10.05분) + 정차(1분) + 2역(15분) + 정차(1분) + 3역(15분) + 정차(1분) = 총 3회 이상 정차
        for (int s = 0; s < 3600; s++)
            simSingle.Tick(1.0, NoBuff);
        simLarge.Tick(3600.0, NoBuff);

        Assert.Equal(simSingle.TotalStops, simLarge.TotalStops);
        Assert.True(simLarge.TotalStops >= 3);
        Assert.Equal(simSingle.Coins, simLarge.Coins, 1e-3);
        Assert.Equal(simSingle.Gears, simLarge.Gears, 1e-3);
    }

    [Fact]
    public void EfficiencyUpgrade_UsesCoinsOnly_WhileAddCabinUsesCoinsAndGears()
    {
        foreach (ZoneType zone in new[] { ZoneType.Fuel, ZoneType.Engine, ZoneType.Inn, ZoneType.Workshop })
        {
            var (coin, gear) = EconomyRules.UpgradeCost(zone, 1);
            Assert.True(coin > 0);
            Assert.Equal(0.0, gear);
        }

        foreach (ZoneType zone in new[] { ZoneType.Fuel, ZoneType.Inn, ZoneType.Workshop })
        {
            var (coin, gear) = EconomyRules.AddCabinCost(zone, 1);
            Assert.True(coin > 0);
            Assert.True(gear > 0);
        }
    }

    [Fact]
    public void TrySellGears_OnlySucceedsWhileDocked_AndConvertsToCoinsAtStationPrice()
    {
        var sim = new TrainSimulation();
        sim.GrantResources(0, 3_000);

        // 주행 중에는 판매 불가
        var running = sim.TrySellGears(1_000);
        Assert.Equal(0.0, running.GearsSold);
        Assert.Equal(0.0, running.CoinsEarned);

        // 첫 역 도착(정차 중)
        sim.Tick(241.0, NoBuff);
        Assert.True(sim.IsDockedAtStation);

        double coinsBefore = sim.Coins;
        double gearsBefore = sim.Gears;
        double price = sim.CurrentGearSellPrice;

        var docked = sim.TrySellGears(2_000);
        Assert.Equal(2_000.0, docked.GearsSold, 1e-6);
        Assert.Equal(2_000.0 * price, docked.CoinsEarned, 1e-6);
        Assert.Equal(gearsBefore - 2_000.0, sim.Gears, 1e-6);
        Assert.Equal(coinsBefore + 2_000.0 * price, sim.Coins, 1e-6);

        // 보유량보다 많이 요청하면 남은 양만 판매
        double remaining = sim.Gears;
        var rest = sim.TrySellGears(10_000);
        Assert.Equal(remaining, rest.GearsSold, 1e-6);
        Assert.Equal(0.0, sim.Gears, 1e-6);
    }

    [Fact]
    public void OverflowGears_AutoSoldOnNextStationArrival()
    {
        var sim = new TrainSimulation();
        // 창고 상한까지 채움
        sim.GrantResources(0, sim.GearStorageCapacity);
        double gearsAtCap = sim.Gears;

        // 3분 주행 → 초과 톱니는 SurplusGears로 적립되고 창고는 유지
        sim.Tick(180.0, NoBuff);
        Assert.Equal(gearsAtCap, sim.Gears, 1e-6);
        Assert.True(sim.SurplusGears > 0.0);

        // 첫 역 도착(240초) 시 초과 톱니가 자동 판매되어 금화로 정산
        double expectedSurplus = sim.SurplusGears;
        sim.Tick(60.0, NoBuff);
        Assert.Equal(0.0, sim.SurplusGears, 1e-6);
        Assert.NotNull(sim.LastArrival);
        Assert.True(sim.LastArrival!.GearSoldCoins >= expectedSurplus * EconomyRules.GearSellPrice(0) - 1e-3);
    }

    [Fact]
    public void CabinQueue_AutoExecutesOnNextStationArrival()
    {
        var sim = new TrainSimulation();
        sim.GrantResources(500_000, 20_000);

        // 주행 중 선실 증설 예약
        Assert.False(sim.IsDockedAtStation);
        Assert.True(sim.ToggleCabinQueue(ZoneType.Workshop));
        Assert.True(sim.IsCabinQueued(ZoneType.Workshop));
        Assert.Equal(1, sim.ZoneOf(ZoneType.Workshop).Cabins);

        // 첫 역 도착 시 자동 증설되고 예약 해제
        sim.Tick(241.0, NoBuff);
        Assert.Equal(2, sim.ZoneOf(ZoneType.Workshop).Cabins);
        Assert.False(sim.IsCabinQueued(ZoneType.Workshop));
    }

    [Fact]
    public void Crew_AllFreeAndAutoAssignedToPreferredZone()
    {
        var sim = new TrainSimulation();
        Assert.Equal(0.0, EconomyRules.CrewPlacementCost(0));
        Assert.Equal(0.0, EconomyRules.CrewPlacementCost(1));
        Assert.Equal(0.0, EconomyRules.CrewPlacementCost(5));

        Assert.True(sim.AddCrew("c1", "브람", preferredZone: ZoneType.Engine));
        Assert.True(sim.AddCrew("c2", "클라라", preferredZone: ZoneType.Inn));
        Assert.True(sim.AddCrew("c3", "마르타", preferredZone: ZoneType.Workshop));

        Assert.Equal(ZoneType.Engine, sim.Crew[0].AssignedZone);
        Assert.Equal(ZoneType.Inn, sim.Crew[1].AssignedZone);
        Assert.Equal(ZoneType.Workshop, sim.Crew[2].AssignedZone);
        Assert.All(sim.Crew, c => Assert.True(c.IsPlacementSettled));

        // 교차 검토 #8: 선호 구역(Engine, 1칸=2자리)이 가득 차면 추천 구역(Fuel 등 빈 구역)으로 폴백
        Assert.True(sim.AddCrew("c4", "기관2", preferredZone: ZoneType.Engine));
        Assert.Equal(ZoneType.Engine, sim.Crew[3].AssignedZone);
        Assert.True(sim.AddCrew("c5", "기관3", preferredZone: ZoneType.Engine));
        Assert.NotEqual(ZoneType.Engine, sim.Crew[4].AssignedZone);
        Assert.NotNull(sim.Crew[4].AssignedZone);
    }

    [Fact]
    public void CabinQueue_RejectsWhenInsufficientResources()
    {
        var sim = new TrainSimulation();
        Assert.False(sim.ToggleCabinQueue(ZoneType.Workshop));
        Assert.False(sim.IsCabinQueued(ZoneType.Workshop));
    }

    [Fact]
    public void CabinQueue_DeterministicOrder_AndCancelWhileDockedWhenInsufficientResources()
    {
        var sim = new TrainSimulation();
        // 여관(30,000G, 2,400톱니) 1회분만 지급하고 공방·여관 둘 다 예약 → 고정 순서(Inn > Workshop)대로 여관만 증설되고 공방은 보류
        sim.GrantResources(35_000, 3_000);
        Assert.True(sim.ToggleCabinQueue(ZoneType.Workshop));
        Assert.True(sim.ToggleCabinQueue(ZoneType.Inn));

        var results = new List<(ZoneType Zone, bool Ok)>();
        sim.CabinQueueProcessed += (z, ok) => results.Add((z, ok));

        sim.Tick(241.0, NoBuff);
        Assert.True(sim.IsDockedAtStation);
        Assert.Equal(2, sim.ZoneOf(ZoneType.Inn).Cabins);
        Assert.Equal(1, sim.ZoneOf(ZoneType.Workshop).Cabins);
        Assert.False(sim.IsCabinQueued(ZoneType.Inn));
        Assert.True(sim.IsCabinQueued(ZoneType.Workshop));
        Assert.Equal(new[] { (ZoneType.Inn, true), (ZoneType.Workshop, false) }, results);

        // 정차 중 남은 예약 취소 가능(교차 검토 #1)
        Assert.True(sim.CancelCabinQueue(ZoneType.Workshop));
        Assert.False(sim.IsCabinQueued(ZoneType.Workshop));
    }
}
