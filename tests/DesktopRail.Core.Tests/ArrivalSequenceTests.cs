using System;
using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 정류장 도착 연출 시퀀스(docs/VIEW_RENDER_STUDY.md 17절): 1배속 화면 움직임 하나, 남은 도착 시간 연동 진행도,
/// 속도와 무관한 화면 연출, 가장자리 경우(짧은 구간·속도 변화·연료 정지·큰 dt).
/// </summary>
public sealed class ArrivalSequenceTests
{
    private const double Frame = 1.0 / 30.0;

    private static ArrivalSequence.Profile Profile1080 => ArrivalSequence.CreateProfile(1.0, 0, 1920, 320);

    [Fact]
    public void Profile_EntersOffscreen_StopsCentered_WithC1BrakeStart()
    {
        var p = Profile1080;
        Assert.True(p.StationX(0) >= 1920, "정류장은 화면 오른쪽 밖에서 나타난다");
        Assert.Equal(800, p.StationX(p.TotalSeconds), precision: 6);
        Assert.Equal(0, p.Speed(p.TotalSeconds), precision: 9);
        Assert.Equal(p.V0, p.Speed(p.CruiseSeconds), precision: 6); // 감속 시작 속도 연속
        Assert.Equal(8.0, p.BrakeDurationSeconds, precision: 9);
        // 화면 위치와 속도가 일치(수치 미분)
        for (double t = 0.05; t < p.TotalSeconds; t += 0.37)
        {
            double numeric = (p.StationX(t - 1e-4) - p.StationX(t + 1e-4)) / 2e-4;
            Assert.Equal(p.Speed(t), numeric, precision: 3);
        }
        // 1080p 100%: 순항 약 14초 + 감속 8초 ≈ 22초
        Assert.InRange(p.TotalSeconds, 21.5, 22.5);
    }

    [Fact]
    public void Profile_NarrowViewport_ShortensBrakeButKeepsEntrySpeed()
    {
        var p = ArrivalSequence.CreateProfile(1.0, 0, 200, 100); // 정차 위치~등장 위치 166px < 감속 거리 181px
        Assert.Equal(0, p.CruiseSeconds, precision: 9);
        Assert.Equal(p.V0, p.Speed(0), precision: 6);
        Assert.True(p.BrakeDurationSeconds < 8.0);
        Assert.Equal(p.CenterX, p.StationX(p.TotalSeconds), precision: 6);
    }

    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(1.6, 1.0)]
    [InlineData(1.0, 40.0)]
    [InlineData(1.3, 100.0)]
    public void ConstantSpeed_SequenceLooksIdentical_AndEndsAtArrival(double speedMult, double simScale)
    {
        var p = Profile1080;
        double total = p.TotalSeconds;
        // 남은 거리: 시퀀스보다 넉넉히 긴 곳에서 출발
        double dist = ArrivalSequence.RemainingRealSeconds(1.0, speedMult, simScale, true) > total * 2
            ? 1.0
            : total * 3 * speedMult * simScale / (EconomyRules.BaseStopMinutes * 60.0);
        var tr = new ArrivalSequenceTracker();
        double startT = -1, t = 0;
        double perSecond = speedMult * simScale / (EconomyRules.BaseStopMinutes * 60.0);
        while (dist > 0)
        {
            double r = ArrivalSequence.RemainingRealSeconds(dist, speedMult, simScale, true);
            tr.Step(Frame, total, r);
            if (tr.Active && startT < 0) startT = t;
            if (tr.Active && r > 1.0)
                Assert.InRange(tr.Rate, 0.995, 1.005); // 시작 프레임 경계로 생기는 0.1% 압축 허용 // 속도와 무관하게 실시간 진행 = 같은 화면 연출
            dist -= perSecond * Frame;
            t += Frame;
        }
        Assert.True(startT >= 0);
        Assert.InRange(t - startT, total - 2 * Frame, total + 2 * Frame);
        Assert.InRange(tr.Tau, total - 2 * Frame, total);
    }

    [Fact]
    public void FasterSpeed_StationAppearsEarlierInDistance()
    {
        double total = Profile1080.TotalSeconds;
        double DistanceAtStart(double m, double s) => total * m * s / (EconomyRules.BaseStopMinutes * 60.0);
        Assert.True(DistanceAtStart(2.0, 1.0) > DistanceAtStart(1.0, 1.0));
        Assert.Equal(40.0, DistanceAtStart(1.0, 40.0) / DistanceAtStart(1.0, 1.0), precision: 9);
        Assert.Equal(total, ArrivalSequence.RemainingRealSeconds(DistanceAtStart(1.5, 20.0), 1.5, 20.0, true), precision: 9);
    }

    [Fact]
    public void SpeedChangeMidSequence_NoJump_AndStillEndsAtArrival()
    {
        var p = Profile1080;
        double total = p.TotalSeconds;
        var tr = new ArrivalSequenceTracker();
        double r = total; // 지금 시작
        double prevX = p.StationX(0);
        double maxStepPx = 0;
        double elapsed = 0;
        while (r > 0)
        {
            double speedUp = elapsed > total * 0.4 ? 1.8 : 1.0; // 도중에 버프로 1.8배
            tr.Step(Frame, total, r);
            double x = p.StationX(tr.Tau);
            maxStepPx = Math.Max(maxStepPx, Math.Abs(prevX - x));
            prevX = x;
            r -= Frame * speedUp;
            elapsed += Frame;
        }
        // 한 프레임 이동량이 순항 이동량(v0/30 ≈ 2.3px)의 3배를 넘지 않는다(점프 없음)
        Assert.True(maxStepPx < p.V0 * Frame * 3, $"최대 프레임 이동 {maxStepPx:0.00}px");
        Assert.InRange(total - tr.Tau, 0, 0.5); // 도착 순간 감속 끝 구간에 있다(나머지는 CompleteOnArrival이 맞춤)
        Assert.True(p.StationX(tr.Tau) - p.CenterX < 0.5, "도착 순간 정차 위치와 0.5px 이내");
    }

    [Fact]
    public void FuelStallMidSequence_FreezesThenResumes()
    {
        var p = Profile1080;
        double total = p.TotalSeconds;
        var tr = new ArrivalSequenceTracker();
        double r = total;
        for (int i = 0; i < 150; i++) { tr.Step(Frame, total, r); r -= Frame; }
        double tauAtStall = tr.Tau;
        for (int i = 0; i < 300; i++) tr.Step(Frame, total, double.PositiveInfinity); // 10초 정지
        Assert.InRange(tr.Tau - tauAtStall, 0, ArrivalSequence.RateSmoothingSeconds * 1.05); // 관성으로 조금만 미끄러짐
        Assert.True(tr.Rate < 0.01);
        while (r > 0) { tr.Step(Frame, total, r); r -= Frame; }
        Assert.InRange(total - tr.Tau, 0, 0.3);
    }

    [Theory]
    [InlineData(0.4)]
    [InlineData(0.15)]
    public void RemainingShorterThanSequence_PlaysWholeSequenceCompressed(double fraction)
    {
        var p = Profile1080;
        double total = p.TotalSeconds;
        double r = total * fraction; // 첫 역·고배속·출발 직후
        var tr = new ArrivalSequenceTracker();
        tr.Step(Frame, total, r, initialRate: 0.0);
        Assert.True(tr.Active);
        Assert.True(tr.Tau < 0.1, "처음부터 재생한다(중간에서 튀어나오지 않음)");
        while (r > 0) { r -= Frame; tr.Step(Frame, total, Math.Max(0, r)); }
        Assert.True(tr.Rate <= ArrivalSequence.MaxRate + 1e-9);
        tr.CompleteOnArrival(total);
        Assert.Equal(total, tr.Tau, precision: 9);
    }

    [Fact]
    public void SnapTo_UsesRemainingTime()
    {
        var tr = new ArrivalSequenceTracker();
        tr.SnapTo(22, 5);
        Assert.True(tr.Active);
        Assert.Equal(17, tr.Tau, precision: 9);
        tr.SnapTo(22, 100);
        Assert.False(tr.Active);
    }

    [Fact]
    public void RemainingRealSeconds_MatchesCoreDistanceFormula()
    {
        // 거리 1.0 = 1배속 15분
        Assert.Equal(900, ArrivalSequence.RemainingRealSeconds(1.0, 1.0, 1.0, true), precision: 9);
        Assert.Equal(22.5, ArrivalSequence.RemainingRealSeconds(1.0, 1.0, 40.0, true), precision: 9);
        Assert.True(double.IsPositiveInfinity(ArrivalSequence.RemainingRealSeconds(1.0, 1.0, 1.0, running: false)));
        Assert.True(double.IsPositiveInfinity(ArrivalSequence.RemainingRealSeconds(1.0, 0.0, 1.0, true)));
    }

    [Fact]
    public void PreRoll_BlendsBuffSpeedToBaseBeforeSequence()
    {
        double total = 22;
        Assert.Equal(1.5, ArrivalSequence.PreRollSpeedFactor(1.5, total + ArrivalSequence.PreRollSeconds + 1, total), precision: 9);
        Assert.Equal(1.0, ArrivalSequence.PreRollSpeedFactor(1.5, total, total), precision: 9);
        Assert.Equal(1.25, ArrivalSequence.PreRollSpeedFactor(1.5, total + ArrivalSequence.PreRollSeconds / 2, total), precision: 9);
        Assert.Equal(1.5, ArrivalSequence.PreRollSpeedFactor(1.5, double.PositiveInfinity, total), precision: 9);
    }

    /// <summary>실제 Core로 첫 역(10분)까지 1배속 주행: 시퀀스가 도착 판정 프레임에 정차 위치에 닿는다.</summary>
    [Fact]
    public void WithRealSimulation_SequenceEndsOnArrivalFrame()
    {
        var sim = new TrainSimulation();
        double[] buffs = { 1.0, 1.0, 1.0, 1.0 };
        var p = Profile1080;
        var tr = new ArrivalSequenceTracker();
        int stops = sim.TotalStops;
        double tauBeforeArrival = -1;
        for (int i = 0; i < 30 * 60 * 20 && sim.TotalStops == stops; i++)
        {
            sim.Tick(Frame, buffs);
            if (sim.TotalStops != stops) break;
            double r = ArrivalSequence.RemainingRealSeconds(
                sim.CurrentLegDistance - sim.DistanceProgress, sim.CurrentSpeedMultiplier, 1.0,
                sim.MotionState == TrainMotionState.Running);
            tr.Step(Frame, p.TotalSeconds, r);
            tauBeforeArrival = tr.Tau;
        }
        Assert.Equal(stops + 1, sim.TotalStops);
        // 도착 직전 프레임에 이미 정차 위치 1프레임 이내
        Assert.InRange(p.TotalSeconds - tauBeforeArrival, 0, 2 * Frame);
    }
}
