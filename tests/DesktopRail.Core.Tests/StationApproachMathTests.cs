using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// H-1 / M2: 1× 정차 접근 공식 및 감속 정차(BrakingToStop)의 선로 스크롤 속도 동기화 검증.
/// </summary>
public sealed class StationApproachMathTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(1.25, 1.0)]
    [InlineData(1.5, 1.3)]
    public void Approach1x_StationVelocityMatchesRailScrollSpeed_AcrossFirstStopAndSections(double scale, double engineBuff)
    {
        var sim = new TrainSimulation();
        double[] buffs = { 1.0, engineBuff, 1.0, 1.0 };
        const double dt = 1.0;
        const double brakeStartX = 480.0;

        // 1) 첫 역 (CurrentLegDistance == FirstStopDistance = 0.67 ≈ 10.05분)
        Assert.Equal(EconomyRules.FirstStopDistance, sim.CurrentLegDistance, precision: 9);
        VerifySingleStepMatchesRailSpeed(sim, buffs, dt, brakeStartX, scale);

        // 첫 역 도착·출발 후 0구간 일반 역 (CurrentLegDistance == 1.0 = 15분)
        AdvanceToRunningAfterNextStop(sim);
        Assert.Equal(EconomyRules.SectionDistances[0], sim.CurrentLegDistance, precision: 9);
        VerifySingleStepMatchesRailSpeed(sim, buffs, dt, brakeStartX, scale);

        // 1구간 개통 후 (CurrentLegDistance == 1.25 = 18.75분)
        Assert.True(sim.AdvanceSection());
        Assert.Equal(EconomyRules.SectionDistances[1], sim.CurrentLegDistance, precision: 9);
        VerifySingleStepMatchesRailSpeed(sim, buffs, dt, brakeStartX, scale);
    }

    [Fact]
    public void BrakingToStop_VelocityMatchesDerivativeOfPosition_AndIsContinuousAtArrival()
    {
        const double scale = 1.25;
        const double speedMult = 1.35;
        const double centerX = 320.0;
        const double brakeDuration = 2.8;

        // 도착 순간 속도 v0와 D_brake = v0 * T / 3 공식의 C¹ 연속성 확인
        double v0 = StationApproachMath.BaseScrollSpeed * speedMult * scale;
        double dBrake = v0 * brakeDuration / 3.0;
        double vAtStart = StationApproachMath.ComputeBrakingSpeedPx(dBrake, brakeDuration, u: 0.0);
        Assert.Equal(v0, vAtStart, precision: 6);

        // 끝점 u = 1에서 위치가 정확히 centerX, 속도는 0
        Assert.Equal(centerX, StationApproachMath.ComputeBrakingStationX(centerX, dBrake, 1.0), precision: 9);
        Assert.Equal(0.0, StationApproachMath.ComputeBrakingSpeedPx(dBrake, brakeDuration, 1.0), precision: 9);

        // 중간 지점 u ∈ {0.1, 0.35, 0.7, 0.9}에서 -dx/dt == ComputeBrakingSpeedPx(u) 수치 미분 일치
        const double epsT = 1e-4;
        double epsU = epsT / brakeDuration;
        foreach (double u in new[] { 0.1, 0.35, 0.7, 0.9 })
        {
            double xBefore = StationApproachMath.ComputeBrakingStationX(centerX, dBrake, u - epsU);
            double xAfter = StationApproachMath.ComputeBrakingStationX(centerX, dBrake, u + epsU);
            double numericSpeed = -(xAfter - xBefore) / (2.0 * epsT);
            double analyticSpeed = StationApproachMath.ComputeBrakingSpeedPx(dBrake, brakeDuration, u);
            Assert.Equal(analyticSpeed, numericSpeed, precision: 4);
        }
    }

    private static void VerifySingleStepMatchesRailSpeed(
        TrainSimulation sim,
        double[] buffs,
        double dt,
        double brakeStartX,
        double scale)
    {
        Assert.Equal(TrainMotionState.Running, sim.MotionState);
        double legDist = sim.CurrentLegDistance;

        double x0 = StationApproachMath.Compute1xApproachX(sim.LegProgressRatio, legDist, brakeStartX, scale);
        sim.Tick(dt, buffs);
        double x1 = StationApproachMath.Compute1xApproachX(sim.LegProgressRatio, legDist, brakeStartX, scale);

        double expectedRailSpeedPx = StationApproachMath.BaseScrollSpeed * sim.CurrentSpeedMultiplier * scale;
        double actualStationSpeedPx = -(x1 - x0) / dt;
        Assert.Equal(expectedRailSpeedPx, actualStationSpeedPx, precision: 6);
    }

    private static void AdvanceToRunningAfterNextStop(TrainSimulation sim)
    {
        int startStops = sim.TotalStops;
        int guard = 0;
        while (sim.TotalStops == startStops && guard++ < 2000)
            sim.Tick(10.0, NoBuff);
        Assert.Equal(startStops + 1, sim.TotalStops);
        sim.DepartNow();
        Assert.Equal(TrainMotionState.Running, sim.MotionState);
    }
}
