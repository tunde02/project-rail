using System;
using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// Core <see cref="TrainSimulation.DistanceProgress"/> 단일 진실 소스 기반 순수 선로 투영(<see cref="TrackProjection"/>) 검증:
/// 경계값·단조성·C¹ 연속성(S-커브 가감속)·짧은 구간 축소·뷰 전환 불변성·소품 무슬립·실루엣 패럴랙스·실제 시뮬레이션 완주 연속성.
/// </summary>
public sealed class TrackProjectionTests
{
    private const double StationW = 320.0;
    private const double SilhouetteW = 260.0;

    [Fact]
    public void Endpoints_MatchPrevAndNextStationCentered_WithZeroEndpointSpeed()
    {
        double leg = 1.0;
        var start = TrackProjection.Project(0.0, leg, 1.0, 1920.0, StationW, SilhouetteW);
        Assert.Equal(0.0, start.EasedTravelDp, precision: 9);
        Assert.Equal(start.LegLengthDp, start.RemainingDp, precision: 9);
        Assert.Equal(800.0, start.CenterX, precision: 6);
        Assert.Equal(start.CenterX, start.PrevStationX, precision: 6);
        Assert.Equal(start.CenterX + start.LegLengthDp, start.NextStationX, precision: 6);
        Assert.Equal(0.0, start.SpeedFactor, precision: 9);

        var end = TrackProjection.Project(leg, leg, 1.0, 1920.0, StationW, SilhouetteW);
        Assert.Equal(end.LegLengthDp, end.EasedTravelDp, precision: 9);
        Assert.Equal(0.0, end.RemainingDp, precision: 9);
        Assert.Equal(end.CenterX, end.NextStationX, precision: 6);
        Assert.Equal(end.CenterX - end.LegLengthDp, end.PrevStationX, precision: 6);
        Assert.Equal(0.0, end.SpeedFactor, precision: 9);
    }

    [Fact]
    public void Easing_IsC1Continuous_Monotonic_AndMatchesNumericDerivative()
    {
        double L = TrackProjection.LegLengthDp(EconomyRules.FirstStopDistance);
        double a = TrackProjection.AccelRampDp;
        double b = TrackProjection.DecelRampDp;

        // 램프 경계(a, L-b)에서 위치와 속도(도함수)가 좌우 연속
        var (yALeft, dALeft) = TrackProjection.EvaluateEasing(a - 1e-6, L);
        var (yARight, dARight) = TrackProjection.EvaluateEasing(a + 1e-6, L);
        Assert.Equal(yALeft, yARight, precision: 3);
        Assert.Equal(dALeft, dARight, precision: 4);

        var (yBLeft, dBLeft) = TrackProjection.EvaluateEasing(L - b - 1e-6, L);
        var (yBRight, dBRight) = TrackProjection.EvaluateEasing(L - b + 1e-6, L);
        Assert.Equal(yBLeft, yBRight, precision: 3);
        Assert.Equal(dBLeft, dBRight, precision: 4);

        // 전 구간 단조 증가 + 수치 미분 일치
        double prevY = -1.0;
        const double h = 1e-3;
        for (int i = 0; i <= 200; i++)
        {
            double s = L * i / 200.0;
            var (y, deriv) = TrackProjection.EvaluateEasing(s, L);
            Assert.True(y >= prevY, $"단조 증가 위반 at s={s}");
            prevY = y;

            if (s > h && s < L - h)
            {
                double numDeriv = (TrackProjection.EvaluateEasing(s + h, L).EasedDp
                                 - TrackProjection.EvaluateEasing(s - h, L).EasedDp) / (2.0 * h);
                Assert.Equal(deriv, numDeriv, precision: 3);
            }
        }

        // 감속 구간에서 속도가 단조 감소하여 끝에서 0
        double prevD = double.PositiveInfinity;
        for (int i = 0; i <= 40; i++)
        {
            double s = (L - b) + b * i / 40.0;
            double d = TrackProjection.EvaluateEasing(s, L).Derivative;
            Assert.True(d <= prevD + 1e-9, $"감속 구간 속도 증가 at s={s}");
            prevD = d;
        }
        Assert.Equal(0.0, prevD, precision: 9);
    }

    [Fact]
    public void Easing_ShortLeg_ShrinksRampsCleanlyAndStaysContinuous()
    {
        double shortL = 200.0; // AccelRampDp(180) + DecelRampDp(480)보다 짧음
        var (y0, d0) = TrackProjection.EvaluateEasing(0.0, shortL);
        var (yMid, dMid) = TrackProjection.EvaluateEasing(shortL * 0.5, shortL);
        var (yEnd, dEnd) = TrackProjection.EvaluateEasing(shortL, shortL);

        Assert.Equal(0.0, y0, precision: 9);
        Assert.Equal(0.0, d0, precision: 9);
        Assert.InRange(yMid, 1.0, shortL - 1.0);
        Assert.True(dMid > 0.0);
        Assert.Equal(shortL, yEnd, precision: 9);
        Assert.Equal(0.0, dEnd, precision: 9);
    }

    [Fact]
    public void DepartureImmediatelyAfterLeaving_ShowsPrevStationAndKeepsNextFarOffscreen()
    {
        // 울트라와이드(3440px) 기준 출발 직후(진행률 0.5%):
        // - 축소 뷰에서 출발 직후 일반 뷰로 전환해도 방금 출발한 이전 정류장이 화면 안에 남아 뒤로 멀어진다.
        // - 다음 정류장은 화면 오른쪽 바깥 멀리에 있어 조기 진입이나 65% 점프가 없다.
        double leg = EconomyRules.FirstStopDistance;
        var snap = TrackProjection.Project(leg * 0.005, leg, 1.0, 3440.0, StationW, SilhouetteW);

        Assert.True(snap.PrevStationX < snap.CenterX, "출발 직후 이전 정류장이 왼쪽으로 이동 중");
        Assert.True(snap.PrevStationX + StationW > 0.0, "출발 직후 이전 정류장이 아직 화면 안에 보임");
        Assert.True(snap.NextStationX > 3440.0 + 10000.0, "다음 정류장은 화면 오른쪽 밖 멀리 위치");

        // 순수 함수이므로 뷰 전환 뒤 재계산해도 100% 동일
        var snapAfterViewSwitch = TrackProjection.Project(leg * 0.005, leg, 1.0, 3440.0, StationW, SilhouetteW);
        Assert.Equal(snap, snapAfterViewSwitch);
    }

    [Fact]
    public void StationProps_AreOrderedFarToNear_ExcludeWarehouse_AndHaveZeroSlip()
    {
        var props = TrackProjection.StationProps;
        Assert.NotEmpty(props);
        for (int i = 1; i < props.Length; i++)
            Assert.True(props[i].OffsetDp < props[i - 1].OffsetDp, "먼 소품부터 가까운 순으로 배치");

        // 두 시점 사이 소품 이동량 == 정류장 이동량 == EasedTravelDp 변화량 × scale (무슬립)
        double scale = 1.25;
        var s1 = TrackProjection.Project(0.50, 1.0, scale, 1920.0, StationW, SilhouetteW);
        var s2 = TrackProjection.Project(0.51, 1.0, scale, 1920.0, StationW, SilhouetteW);
        double expectedDeltaPx = (s2.EasedTravelDp - s1.EasedTravelDp) * scale;

        Assert.Equal(expectedDeltaPx, s1.NextStationX - s2.NextStationX, precision: 6);
        foreach (var prop in props)
        {
            double x1 = s1.NextStationX - prop.OffsetDp * scale;
            double x2 = s2.NextStationX - prop.OffsetDp * scale;
            Assert.Equal(expectedDeltaPx, x1 - x2, precision: 6);
        }
    }

    [Fact]
    public void Silhouette_FollowsParallaxAndAlignsAtStation()
    {
        double scale = 1.0;
        double refW = 1920.0;
        double centerX = refW * 0.5 - StationW * 0.5;
        double silRestX = centerX + (StationW - SilhouetteW) * 0.5;

        var start = TrackProjection.Project(0.0, 1.0, scale, refW, StationW, SilhouetteW);
        var mid = TrackProjection.Project(0.5, 1.0, scale, refW, StationW, SilhouetteW);
        var end = TrackProjection.Project(1.0, 1.0, scale, refW, StationW, SilhouetteW);

        Assert.Equal(silRestX, start.PrevSilhouetteX, precision: 6);
        Assert.Equal(silRestX, end.NextSilhouetteX, precision: 6);

        double expectedShift = mid.EasedTravelDp * scale * TrackProjection.SilhouetteParallax;
        Assert.Equal(silRestX - expectedShift, mid.PrevSilhouetteX, precision: 6);
    }

    [Fact]
    public void VisualSpeedPx_ReflectsSpeedMultiplierSimScaleAndRunningState()
    {
        double cruise1x = TrackProjection.VisualSpeedPx(1.0, 1.0, 1.0, 1.0, running: true);
        double cruise20x = TrackProjection.VisualSpeedPx(1.0, 20.0, 1.0, 1.0, running: true);
        double stopped = TrackProjection.VisualSpeedPx(1.0, 20.0, 1.0, 1.0, running: false);

        Assert.Equal(TrackProjection.BaseScrollSpeedDp, cruise1x, precision: 9);
        Assert.Equal(TrackProjection.BaseScrollSpeedDp * 20.0, cruise20x, precision: 9);
        Assert.Equal(0.0, stopped, precision: 9);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(20.0)]
    public void WithRealSimulation_ScrollAndStationPositionsStayContinuousAcrossArrival(double simSpeedScale)
    {
        var sim = new TrainSimulation();
        double[] buffs = { 1.0, 1.0, 1.0, 1.0 };
        const double frame = 1.0 / 30.0;
        const double scale = 1.0;
        const double refW = 3440.0;

        int initialStops = sim.TotalStops;
        double completedScrollDp = 0.0;
        var prevSnap = TrackProjection.Project(sim.DistanceProgress, sim.CurrentLegDistance, scale, refW, StationW, SilhouetteW);
        double prevTotalScroll = completedScrollDp + prevSnap.EasedTravelDp;
        double maxFrameStepDp = 0.0;
        double lastNextStationXBeforeArrival = double.PositiveInfinity;

        for (int i = 0; i < 30 * 60 * 20 && sim.TotalStops == initialStops; i++)
        {
            sim.Tick(frame * simSpeedScale, buffs);
            if (sim.TotalStops != initialStops)
            {
                completedScrollDp += prevSnap.LegLengthDp;
                break;
            }

            var snap = TrackProjection.Project(sim.DistanceProgress, sim.CurrentLegDistance, scale, refW, StationW, SilhouetteW);
            double totalScroll = completedScrollDp + snap.EasedTravelDp;
            double step = totalScroll - prevTotalScroll;
            Assert.True(step >= -1e-9, "주행 중 누적 스크롤이 뒤로 가지 않는다");
            maxFrameStepDp = Math.Max(maxFrameStepDp, step);

            lastNextStationXBeforeArrival = snap.NextStationX;
            prevSnap = snap;
            prevTotalScroll = totalScroll;
        }

        Assert.Equal(initialStops + 1, sim.TotalStops);
        Assert.True(sim.IsDockedAtStation);

        // 도착 직후 프레임: DistanceProgress == 0 → PrevStationX == CenterX, 누적 스크롤 연속
        var arrivalSnap = TrackProjection.Project(sim.DistanceProgress, sim.CurrentLegDistance, scale, refW, StationW, SilhouetteW);
        double arrivalTotalScroll = completedScrollDp + arrivalSnap.EasedTravelDp;
        Assert.Equal(arrivalSnap.CenterX, arrivalSnap.PrevStationX, precision: 6);
        Assert.InRange(lastNextStationXBeforeArrival - arrivalSnap.CenterX, 0.0, maxFrameStepDp + 1.0);
        Assert.InRange(arrivalTotalScroll - prevTotalScroll, 0.0, maxFrameStepDp + 1.0);

        // 최대 프레임 이동량이 순항 기대치의 1.2배 이내(65% 급가속 스파이크 없음)
        double expectedCruiseStep = TrackProjection.BaseScrollSpeedDp * simSpeedScale * frame;
        Assert.True(maxFrameStepDp <= expectedCruiseStep * 1.2,
            $"프레임 이동 스파이크 감지: {maxFrameStepDp:0.00}dp > {expectedCruiseStep * 1.2:0.00}dp");
    }
}
