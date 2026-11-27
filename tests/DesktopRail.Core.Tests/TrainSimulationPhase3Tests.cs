using DesktopRail.Core;

namespace DesktopRail.Core.Tests;

public class TrainSimulationPhase3Tests
{
    private const double Tol = 1e-6;
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    [Fact]
    public void LargeDeltaTick_EmitsStationArrivedForEveryStopAndIncrementsSectionStops()
    {
        var sim = new TrainSimulation();
        var arrivals = new List<StationArrivalEventArgs>();
        sim.StationArrived += arrivals.Add;

        // 1시간(3600초) 동안 3회 정차 발생
        sim.Tick(3600.0, NoBuff);

        Assert.Equal(sim.TotalStops, arrivals.Count);
        Assert.Equal(sim.TotalStops, sim.SectionStops);
        Assert.True(arrivals.Count >= 3);
        Assert.Equal(new[] { 1, 2, 3 }, arrivals.Take(3).Select(a => a.SectionStops).ToArray());
        Assert.Equal(new[] { 0, 1, 2 }, arrivals.Take(3).Select(a => a.StationIndex).ToArray());
    }

    [Fact]
    public void AdvanceSection_UpdatesCapsResetsProgressAndTargetsStationZero()
    {
        var sim = new TrainSimulation();
        sim.GrantResources(1_000_000, 1_000_000);

        // 0구간 첫 역 도착 후 1구간으로 전환
        sim.Tick(483.0, NoBuff);
        Assert.Equal(1, sim.SectionStops);
        Assert.Equal(TrainMotionState.DockedAtStation, sim.MotionState);

        int prevEngineCap = EconomyRules.MaxLevel(ZoneType.Engine, sim.MaxUnlockedSection);
        Assert.True(sim.AdvanceSection());

        Assert.Equal(1, sim.Section);
        Assert.Equal(1, sim.MaxUnlockedSection);
        Assert.Equal(0, sim.SectionStops);
        Assert.Equal(0.0, sim.DistanceProgress, Tol);
        Assert.False(sim.IsFirstStop);
        Assert.Equal(TrainMotionState.Running, sim.MotionState);
        // L1: 새 구간 첫 도착 역은 0번 역이어야 한다
        Assert.Equal(0, sim.NextStationIndex);
        Assert.True(EconomyRules.MaxLevel(ZoneType.Engine, sim.MaxUnlockedSection) > prevEngineCap);

        // 실제 주행 후 첫 도착 역이 0번 역인지 확인
        int arrivedStation = -1;
        sim.StationArrived += a => arrivedStation = a.StationIndex;
        sim.Tick(EconomyRules.SectionDistances[1] * EconomyRules.BaseStopMinutes * 60.0 + 5.0, NoBuff);
        Assert.Equal(0, arrivedStation);
        Assert.Equal(1, sim.SectionStops);
    }

    [Fact]
    public void AdvanceSection_AtFinalSectionReturnsFalseAndPreservesStall()
    {
        var sim = new TrainSimulation(section: 6);
        Assert.False(sim.CanAdvanceSection);
        Assert.False(sim.AdvanceSection());
        Assert.Equal(6, sim.Section);

        // 연료 부족 정지 상태에서 구간 전환 시 StalledOutOfFuel 유지
        var stalled = new TrainSimulation(section: 0);
        stalled.GrantResources(100_000, 100_000);
        for (int i = 0; i < 4; i++) Assert.True(stalled.TryUpgrade(ZoneType.Engine));
        stalled.SetFuelTank(0.0);
        stalled.Tick(60.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, stalled.MotionState);

        Assert.True(stalled.AdvanceSection());
        Assert.Equal(1, stalled.Section);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, stalled.MotionState);
    }

    [Fact]
    public void CrewPlacement_FirstCrewIsFreeSettledAndSubsequentFollowCostOrder()
    {
        var sim = new TrainSimulation();

        // 1번째 승무원: 금화 0G여도 무료(0G) 즉시 배치 + IsPlacementSettled = true (M2)
        Assert.Equal(0.0, sim.NextStoryCrewPlacementCost, Tol);
        Assert.True(sim.AddCrew("c1", "루카"));
        Assert.False(sim.AddCrew("c1", "중복")); // 중복 ID 차단

        var c1 = Assert.Single(sim.Crew);
        Assert.True(c1.IsAssigned);
        Assert.True(c1.IsPlacementSettled);
        Assert.Equal(ZoneType.Engine, c1.AssignedZone);
        Assert.Equal(1, sim.SettledStoryCrewCount);
        Assert.Equal(1, sim.ZoneOf(ZoneType.Engine).StoryCrew);
        Assert.Equal(1.2, sim.SpeedMultiplier(1.0), Tol);

        // 1번째 승무원 무료 재배치 (M2: 비용 0, 순번 유지)
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("c1", ZoneType.Inn));
        Assert.Equal(0, sim.ZoneOf(ZoneType.Engine).StoryCrew);
        Assert.Equal(1, sim.ZoneOf(ZoneType.Inn).StoryCrew);
        Assert.Equal(1, sim.SettledStoryCrewCount);

        // 2번째 승무원: 정상 순번(n=2) = 100 * 1.6^1 = 160G
        Assert.Equal(160.0, sim.NextStoryCrewPlacementCost, Tol);
        Assert.True(sim.AddCrew("c2", "클라라"));
        var c2 = sim.Crew.Single(c => c.Id == "c2");
        Assert.False(c2.IsAssigned); // 유료라 대기실 등록

        // 금화 부족 시 실패
        Assert.Equal(CrewAssignResult.InsufficientCoins, sim.TryAssignCrew("c2", ZoneType.Workshop));
        Assert.False(c2.IsPlacementSettled);

        // 160G 지급 후 배치 성공 → 공방 생산·창고 용량 +20%
        double baseWorkshopCap = sim.GearStorageCapacity;
        sim.GrantResources(160.0, 0.0);
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("c2", ZoneType.Workshop));
        Assert.Equal(0.0, sim.Coins, Tol);
        Assert.True(c2.IsPlacementSettled);
        Assert.Equal(baseWorkshopCap * 1.2, sim.GearStorageCapacity, Tol);

        // 3번째 승무원: 정상 순번(n=3) = 100 * 1.6^2 = 256G
        Assert.Equal(256.0, sim.NextStoryCrewPlacementCost, Tol);
        Assert.True(sim.AddCrew("c3", "마르타"));
        sim.GrantResources(256.0, 0.0);
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("c3", ZoneType.Fuel));
        Assert.Equal(1.2, sim.FuelProductionPerMin(1.0), Tol);

        // 구역 승무원 자리 상한(1칸 = 사연 승무원 최대 2명) 검증
        Assert.True(sim.AddCrew("c4", "테스트4"));
        sim.GrantResources(1000.0, 0.0);
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("c4", ZoneType.Fuel));
        Assert.Equal(CrewAssignResult.ZoneSlotFull, sim.TryAssignCrew("c1", ZoneType.Fuel));

        // 배치 해제 후 재할당은 무료(IsPlacementSettled 유지)
        double coinsBefore = sim.Coins;
        Assert.True(sim.UnassignCrew("c2"));
        Assert.Equal(CrewAssignResult.Success, sim.TryAssignCrew("c2", ZoneType.Engine));
        Assert.Equal(coinsBefore, sim.Coins, Tol);
    }

    [Fact]
    public void SpendGears_ValidatesBoundaryAndRejectsInvalidAmounts()
    {
        var sim = new TrainSimulation();
        sim.GrantResources(0, 120.0);

        Assert.Equal(SpendFailureReason.InvalidAmount, sim.SpendGears(0).Failure);
        Assert.Equal(SpendFailureReason.InvalidAmount, sim.SpendGears(-5).Failure);
        Assert.Equal(SpendFailureReason.InvalidAmount, sim.SpendGears(double.NaN).Failure);
        Assert.Equal(SpendFailureReason.InvalidAmount, sim.SpendGears(double.PositiveInfinity).Failure);
        Assert.Equal(SpendFailureReason.InsufficientGears, sim.SpendGears(121.0).Failure);
        Assert.Equal(120.0, sim.Gears, Tol);

        var ok = sim.SpendGears(120.0);
        Assert.True(ok.Succeeded);
        Assert.Equal(SpendFailureReason.None, ok.Failure);
        Assert.Equal(0.0, sim.Gears, Tol);
    }

    [Fact]
    public void ApplyOfflineAndClaim_RespectsCapOverflowGearsSurplusFuelAndStallRestart()
    {
        var sim = new TrainSimulation();
        sim.SetFuelTank(sim.TankCapacity - 50.0); // 빈 공간 50
        sim.GrantResources(0, sim.GearStorageCapacity); // 공방 창고 가득 찬 상태

        // 비정상 음수·NaN 방어
        Assert.Equal(0.0, sim.ApplyOffline(-100).AppliedSeconds, Tol);
        Assert.Equal(0.0, sim.ApplyOffline(double.NaN).AppliedSeconds, Tol);

        // 18시간 오프라인 → 12시간(43,200초) 상한 클램프, ElapsedSeconds·Coins·Stops 불변(L4)
        var s1 = sim.ApplyOffline(18 * 3600.0);
        Assert.True(s1.WasCapped);
        Assert.Equal(12 * 3600.0, s1.AppliedSeconds, Tol);
        Assert.Equal(0.0, sim.ElapsedSeconds, Tol);
        Assert.Equal(0, sim.TotalStops);
        Assert.Equal(0.0, sim.Coins, Tol);
        // 1레벨 연료 1/분 × 720분 × 0.5 = 360, 톱니 GearsPerMin × 720분 × 0.5
        double expectedOfflineGears = EconomyRules.GearsPerMin * 720.0 * EconomyRules.OfflineProductionRate;
        Assert.Equal(360.0, s1.FuelProduced, Tol);
        Assert.Equal(expectedOfflineGears, s1.GearsProduced, Tol);

        // 미수령 상태에서 추가 호출해도 누적 12시간 상한 초과 불가
        var s2 = sim.ApplyOffline(3600.0);
        Assert.True(s2.WasCapped);
        Assert.Equal(0.0, s2.AppliedSeconds, Tol);

        // 수령: 톱니 창고 상한 초과 지급 + 연료 탱크(50) → SurplusFuel(310) + PendingOfflineSeconds=0
        double gearCapBefore = sim.GearStorageCapacity;
        var claim = sim.ClaimOfflineRewards();
        Assert.Equal(50.0, claim.FuelToTank, Tol);
        Assert.Equal(310.0, claim.FuelToSurplus, Tol);
        Assert.Equal(expectedOfflineGears, claim.GearsClaimed, Tol);
        Assert.Equal(gearCapBefore + expectedOfflineGears, sim.Gears, Tol);
        Assert.Equal(0.0, sim.PendingOfflineSeconds, Tol);
        Assert.False(sim.HasPendingOfflineRewards);

        // 다음 Tick에서도 창고 초과 톱니가 깎이지 않고 보존되며, 첫 역에서 SurplusFuel 판매됨
        sim.Tick(483.0, NoBuff);
        Assert.True(sim.Gears >= gearCapBefore + expectedOfflineGears - 1e-6);
        Assert.True(sim.LastArrival!.FuelSoldCoins >= 310.0 * EconomyRules.FuelSellPrice - 1e-3);

        // 연료 정지 상태에서 오프라인 수령으로 30분분 이상 채워지면 즉시 Running 복구
        var stalled = new TrainSimulation();
        stalled.GrantResources(100_000, 100_000);
        for (int i = 0; i < 4; i++) Assert.True(stalled.TryUpgrade(ZoneType.Engine));
        stalled.SetFuelTank(0.0);
        stalled.Tick(60.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, stalled.MotionState);

        stalled.ApplyOffline(4 * 3600.0); // 120 연료 생산 (> 36 재출발 기준)
        var stallClaim = stalled.ClaimOfflineRewards();
        Assert.True(stallClaim.RestartedFromStall);
        Assert.Equal(TrainMotionState.Running, stalled.MotionState);
    }

    [Fact]
    public void Tick_RejectsNonFiniteOrNegativeBuffMultipliers()
    {
        var sim = new TrainSimulation();
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.Tick(10.0, new[] { double.NaN, 1.0, 1.0, 1.0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.Tick(10.0, new[] { 1.0, double.PositiveInfinity, 1.0, 1.0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => sim.Tick(10.0, new[] { 1.0, 1.0, -0.5, 1.0 }));
    }

    [Fact]
    public void AddCrew_EmitsStateMutatedEvenWhenAutoAssignDisabled()
    {
        var sim = new TrainSimulation();
        int mutations = 0;
        sim.StateMutated += () => mutations++;

        Assert.True(sim.AddCrew("c1", "루카", CrewKind.Story, autoAssignIfFree: false));
        Assert.Equal(1, mutations);
    }
}
