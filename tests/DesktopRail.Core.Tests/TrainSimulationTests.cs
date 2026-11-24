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
        // 첫 역 거리 0.67, 1레벨 속도 1.0 → 0.67 * 15분 = 10.05분 = 603초
        for (int s = 0; s < 604; s++)
            sim.Tick(1.0, NoBuff);

        Assert.Equal(TrainMotionState.DockedAtStation, sim.MotionState);
        Assert.Equal(1, sim.TotalStops);
        Assert.NotNull(sim.LastArrival);

        // 운임 = 4석 * (0.75 * 1.0) * 0.67 * 5 * 1.0 + 5 * 0.67 * 1 = 10.05 + 3.35 = 13.40
        Assert.Equal(13.40, sim.LastArrival!.FareEarned, 1e-3);
        Assert.Equal(sim.LastArrival.TotalCoins, sim.Coins, 1e-3);
        Assert.InRange(sim.DwellRemainingSeconds, 58.0, 60.0);
    }

    [Fact]
    public void DwellAndStayMode_ControlDeparture()
    {
        var sim = new TrainSimulation();
        for (int s = 0; s < 604; s++)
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
        sim.Tick(15.0 * 60.0 + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, sim.MotionState);
        sim.Tick(61.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, sim.MotionState);
    }

    [Fact]
    public void OutOfFuel_StallsAndRestartsAtThirtyMinutesReserve()
    {
        var sim = new TrainSimulation();
        // 기관실을 5레벨(속도 1.2)로 올려 소비(1.2/분) > 생산(1.0/분) 상황을 만든다
        sim.GrantResources(100_000, 100_000);
        for (int i = 0; i < 4; i++)
            Assert.True(sim.TryUpgrade(ZoneType.Engine, 0));

        sim.SetFuelTank(0.0);
        sim.Tick(60.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, sim.MotionState);
        Assert.Equal(1, sim.StallCount);

        // 현재 속도 1.2 → 재출발 기준 30분분 = 36 연료. 초기 1분(1.0) + 34분 = 35 연료까지는 아직 정지
        for (int m = 0; m < 34; m++)
            sim.Tick(60.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, sim.MotionState);

        // 36분째(누적 36 연료)에 재출발
        sim.Tick(60.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, sim.MotionState);
    }

    [Fact]
    public void UpgradeAndAddCar_EnforceRulesAndUpdateLoad()
    {
        var sim = new TrainSimulation();
        sim.GrantResources(100_000, 100_000);

        // 10레벨 전에는 칸 증설 불가, 기관실은 영구 증설 불가
        Assert.False(sim.CanAddCar(ZoneType.Inn));
        Assert.False(sim.CanAddCar(ZoneType.Engine));

        for (int i = 0; i < 9; i++)
            Assert.True(sim.TryUpgrade(ZoneType.Inn, 0));
        Assert.Equal(10, sim.CarsOf(ZoneType.Inn)[0].Level);
        Assert.True(sim.CanAddCar(ZoneType.Inn));

        Assert.True(sim.TryAddCar(ZoneType.Inn));
        Assert.Equal(2, sim.CarsOf(ZoneType.Inn).Count);
        Assert.Equal(1.2, sim.LoadMultiplier, Tol); // 추가 칸 1개 → 하중 ×1.2
        Assert.Equal(5, sim.TotalCarCount);

        // 0구간 칸 상한(2칸) 도달 → 더 증설 불가
        Assert.False(sim.CanAddCar(ZoneType.Inn));

        // 편성 순서: 공방 → 여관(2칸) → 연료실 → 기관실
        var order = sim.OrderedCars().Select(x => x.Zone).ToArray();
        Assert.Equal(new[] { ZoneType.Workshop, ZoneType.Inn, ZoneType.Inn, ZoneType.Fuel, ZoneType.Engine }, order);
    }

    [Fact]
    public void BuyFuelAtStation_RespectsStatePriceAndTankCap()
    {
        var sim = new TrainSimulation();
        sim.GrantResources(500, 0);
        sim.SetFuelTank(100);

        // 주행 중에는 역 연료 구매 불가
        Assert.Equal(0.0, sim.TryBuyFuel(50), Tol);

        // 첫 역 도착 후 정차 중 구매 가능 (0번 역 시세 1.0 → 단가 2.0)
        for (int s = 0; s < 604; s++)
            sim.Tick(1.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, sim.MotionState);

        double beforeCoins = sim.Coins;
        double bought = sim.TryBuyFuel(50);
        Assert.Equal(50.0, bought, Tol);
        Assert.Equal(beforeCoins - 100.0, sim.Coins, Tol);
    }

    [Fact]
    public void FirstLeg_NextStationNameMatchesActualArrivalStation()
    {
        var sim = new TrainSimulation();
        string expectedFirst = EconomyRules.StationName(0, 0);
        Assert.Equal(expectedFirst, sim.NextStationName);

        sim.Tick(604.0, NoBuff);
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
}
