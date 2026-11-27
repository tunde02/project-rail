using System;
using System.Linq;
using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 정류장 도착 연출 시퀀스(docs/VIEW_RENDER_STUDY.md 17·19절): 예고 → 느린 접근 → 7초 감속의 약 2분 1배속 화면 움직임,
/// 남은 도착 시간 연동 진행도, 속도와 무관한 화면 연출, 가장자리 경우(예고 앞부분 생략·속도 변화·연료 정지·큰 dt),
/// 예고 요소 배치, 최고 속도에서도 구간 시간이 시퀀스보다 긴지.
/// </summary>
public sealed class ArrivalSequenceTests
{
    private const double Frame = 1.0 / 30.0;

    private static ArrivalSequence.Profile Profile1080 => ArrivalSequence.CreateProfile(1.0, 0, 1920, 320);

    [Fact]
    public void Profile_TwoMinutes_PreviewThenSlowApproachThenBrake()
    {
        var p = Profile1080;
        Assert.Equal(ArrivalSequence.SequenceSeconds, p.TotalSeconds, precision: 6);
        Assert.Equal(120.0, ArrivalSequence.SequenceSeconds, precision: 9);
        // 1080p 100%: 예고 약 90초 + 느린 접근 약 23초 + 감속 7초
        Assert.InRange(p.PreviewSeconds, 85, 95);
        Assert.InRange(p.SlowSeconds, 19, 27);
        Assert.Equal(7.0, p.BrakeDurationSeconds, precision: 9);
        Assert.InRange(p.SlowEndSpeed, p.V0 * 0.3, p.V0 * ArrivalSequence.SlowSpeedRatio);
    }

    [Fact]
    public void ShorterBrake_AddsFreedSecondToSlowApproach_KeepsPreviewAndTotal()
    {
        // 감속 8초 기준 구성과 비교: 감속이 1초 짧아진 만큼 느린 접근이 1초 길어지고 예고·전체 길이는 같다.
        var p = Profile1080;
        double v0 = p.V0, vRef = v0 * ArrivalSequence.SlowSpeedRatio;
        double length = p.EntryX - p.CenterX;
        double refBrakeDist = vRef * ArrivalSequence.ApproachReferenceBrakeSeconds / 3.0;
        double refSlow = 2.0 * (length - refBrakeDist) / (v0 + vRef);
        double refPreview = ArrivalSequence.SequenceSeconds - refSlow - ArrivalSequence.ApproachReferenceBrakeSeconds;
        Assert.Equal(refSlow + (ArrivalSequence.ApproachReferenceBrakeSeconds - p.BrakeDurationSeconds), p.SlowSeconds, precision: 6);
        Assert.Equal(refPreview, p.PreviewSeconds, precision: 6);
        Assert.Equal(ArrivalSequence.SequenceSeconds, p.TotalSeconds, precision: 6);
    }

    [Fact]
    public void Profile_StationOffscreenDuringPreview_EntersAtApproach_StopsCentered()
    {
        var p = Profile1080;
        Assert.True(p.StationX(0) > 1920);
        Assert.True(p.StationX(p.PreviewSeconds * 0.99) >= 1920, "예고 중 정류장은 화면 밖");
        Assert.Equal(p.EntryX, p.StationX(p.ApproachStartSeconds), precision: 6);
        Assert.Equal(800, p.StationX(p.TotalSeconds), precision: 6);
        Assert.Equal(0, p.Speed(p.TotalSeconds), precision: 9);
    }

    [Fact]
    public void Profile_SpeedIsContinuousAndMatchesPosition()
    {
        var p = Profile1080;
        Assert.Equal(p.V0, p.Speed(p.PreviewSeconds), precision: 6);
        Assert.Equal(p.SlowEndSpeed, p.Speed(p.BrakeStartSeconds - 1e-9), precision: 4);
        Assert.Equal(p.SlowEndSpeed, p.Speed(p.BrakeStartSeconds + 1e-9), precision: 4);
        for (double t = 0.05; t < p.TotalSeconds; t += 0.71)
        {
            double numeric = (p.Traveled(t + 1e-4) - p.Traveled(t - 1e-4)) / 2e-4;
            Assert.Equal(p.Speed(t), numeric, precision: 2);
        }
        // 접근 구간에서 화면 속도는 v0에서 서서히 줄어든다(늘지 않음)
        for (double t = p.PreviewSeconds; t < p.TotalSeconds - 0.1; t += 0.5)
            Assert.True(p.Speed(t + 0.5) <= p.Speed(t) + 1e-9);
    }

    [Fact]
    public void Profile_WideScreen_PreviewAbsorbsWidthDifference()
    {
        var wide = ArrivalSequence.CreateProfile(1.0, 0, 3440, 320);
        Assert.Equal(ArrivalSequence.SequenceSeconds, wide.TotalSeconds, precision: 6);
        Assert.True(wide.PreviewSeconds < Profile1080.PreviewSeconds);
        Assert.True(wide.SlowSeconds > Profile1080.SlowSeconds);
    }

    [Fact]
    public void Profile_NarrowViewport_StillEndsCentered()
    {
        var p = ArrivalSequence.CreateProfile(1.0, 0, 120, 100); // 정차~등장 거리 76px < 감속 거리 72.5px 근처
        Assert.Equal(p.CenterX, p.StationX(p.TotalSeconds), precision: 6);
        Assert.Equal(ArrivalSequence.SequenceSeconds, p.TotalSeconds, precision: 6);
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
        double perSecond = speedMult * simScale / (EconomyRules.BaseStopMinutes * 60.0);
        double dist = total * 1.5 * perSecond; // 시퀀스보다 넉넉히 먼 곳에서 출발
        var tr = new ArrivalSequenceTracker();
        double startT = -1, t = 0;
        while (dist > 0)
        {
            double r = ArrivalSequence.RemainingRealSeconds(dist, speedMult, simScale, true);
            tr.Step(Frame, total, r, maxSkipSeconds: p.PreviewSeconds);
            if (tr.Active && startT < 0) startT = t;
            if (tr.Active && r > 1.0)
                Assert.InRange(tr.Rate, 0.995, 1.005); // 속도와 무관하게 실시간 진행 = 같은 화면 연출
            dist -= perSecond * Frame;
            t += Frame;
        }
        Assert.InRange(tr.StartTau, 0, 2 * Frame); // 처음부터 재생(예고 생략 없음)
        Assert.InRange(t - startT, total - 2 * Frame, total + 2 * Frame);
        Assert.InRange(tr.Tau, total - 2 * Frame, total);
    }

    [Fact]
    public void FasterSpeed_StationAppearsEarlierInDistance()
    {
        double total = Profile1080.TotalSeconds;
        double DistanceAtStart(double m, double s) => total * m * s / (EconomyRules.BaseStopMinutes * 60.0);
        Assert.Equal(total, ArrivalSequence.RemainingRealSeconds(DistanceAtStart(1.5, 20.0), 1.5, 20.0, true), precision: 9);
    }

    [Fact]
    public void SpeedChangeMidSequence_NoJump_AndStillEndsAtArrival()
    {
        var p = Profile1080;
        double total = p.TotalSeconds;
        var tr = new ArrivalSequenceTracker();
        double r = total;
        double prevX = p.StationX(0);
        double maxStepPx = 0, elapsed = 0;
        bool buffed = false;
        while (r > 0)
        {
            // 예고 도중 버프로 1.8배: Core 공식(R = 남은 거리 / 속도)대로 그 순간 R이 1/1.8로 줄고, 이후 1초에 1씩 준다.
            if (!buffed && elapsed > total * 0.4) { r /= 1.8; buffed = true; }
            tr.Step(Frame, total, r, maxSkipSeconds: p.PreviewSeconds);
            double x = p.StationX(tr.Tau);
            maxStepPx = Math.Max(maxStepPx, Math.Abs(prevX - x));
            prevX = x;
            r -= Frame;
            elapsed += Frame;
        }
        Assert.True(maxStepPx < p.V0 * Frame * 3, $"최대 프레임 이동 {maxStepPx:0.00}px");
        Assert.InRange(total - tr.Tau, 0, 0.5);
        Assert.True(p.StationX(tr.Tau) - p.CenterX < 0.5, "도착 순간 정차 위치와 0.5px 이내");
    }

    [Fact]
    public void FuelStallMidSequence_FreezesThenResumes()
    {
        var p = Profile1080;
        double total = p.TotalSeconds;
        var tr = new ArrivalSequenceTracker();
        double r = total;
        for (int i = 0; i < 900; i++) { tr.Step(Frame, total, r, maxSkipSeconds: p.PreviewSeconds); r -= Frame; }
        double tauAtStall = tr.Tau;
        for (int i = 0; i < 300; i++) tr.Step(Frame, total, double.PositiveInfinity);
        Assert.InRange(tr.Tau - tauAtStall, 0, ArrivalSequence.RateSmoothingSeconds * 1.05);
        Assert.True(tr.Rate < 0.01);
        while (r > 0) { tr.Step(Frame, total, r); r -= Frame; }
        Assert.InRange(total - tr.Tau, 0, 0.3);
    }

    [Fact]
    public void RemainingShorterThanSequence_SkipsPreviewFromFront_PlaysRealtime()
    {
        var p = Profile1080;
        double total = p.TotalSeconds;
        double r = 60; // 첫 역·고배속·출발 직후: 2분보다 짧지만 접근·감속(약 30초)보다 길다
        var tr = new ArrivalSequenceTracker();
        tr.Step(Frame, total, r, maxSkipSeconds: p.PreviewSeconds);
        Assert.Equal(total - 60, tr.StartTau, precision: 6); // 예고 앞 60초를 건너뜀
        for (int i = 0; i < 300; i++) { r -= Frame; tr.Step(Frame, total, r, maxSkipSeconds: p.PreviewSeconds); }
        Assert.InRange(tr.Rate, 0.99, 1.01); // 남은 부분은 실시간
    }

    [Theory]
    [InlineData(0.15)]
    [InlineData(0.05)]
    public void RemainingShorterThanApproach_SkipsWholePreview_CompressesApproach(double fraction)
    {
        var p = Profile1080;
        double total = p.TotalSeconds;
        double r = total * fraction;
        var tr = new ArrivalSequenceTracker();
        tr.Step(Frame, total, r, initialRate: 0.0, maxSkipSeconds: p.PreviewSeconds);
        Assert.Equal(p.PreviewSeconds, tr.StartTau, precision: 6); // 정류장이 오른쪽 밖에서 들어오는 곳부터
        while (r > 0) { r -= Frame; tr.Step(Frame, total, Math.Max(0, r), maxSkipSeconds: p.PreviewSeconds); }
        Assert.True(tr.Rate <= ArrivalSequence.MaxRate + 1e-9);
        tr.CompleteOnArrival(total);
        Assert.Equal(total, tr.Tau, precision: 9);
    }

    [Fact]
    public void SnapTo_UsesRemainingTime()
    {
        var tr = new ArrivalSequenceTracker();
        tr.SnapTo(120, 5);
        Assert.True(tr.Active);
        Assert.Equal(115, tr.Tau, precision: 9);
        tr.SnapTo(120, 500);
        Assert.False(tr.Active);
    }

    [Fact]
    public void RemainingRealSeconds_MatchesCoreDistanceFormula()
    {
        double baseSec = EconomyRules.BaseStopMinutes * 60.0;
        Assert.Equal(baseSec, ArrivalSequence.RemainingRealSeconds(1.0, 1.0, 1.0, true), precision: 9);
        Assert.Equal(baseSec / 40.0, ArrivalSequence.RemainingRealSeconds(1.0, 1.0, 40.0, true), precision: 9);
        Assert.True(double.IsPositiveInfinity(ArrivalSequence.RemainingRealSeconds(1.0, 1.0, 1.0, running: false)));
        Assert.True(double.IsPositiveInfinity(ArrivalSequence.RemainingRealSeconds(1.0, 0.0, 1.0, true)));
    }

    [Fact]
    public void PreRoll_BlendsBuffSpeedToBaseBeforeSequence()
    {
        double total = 120;
        Assert.Equal(1.5, ArrivalSequence.PreRollSpeedFactor(1.5, total + ArrivalSequence.PreRollSeconds + 1, total), precision: 9);
        Assert.Equal(1.0, ArrivalSequence.PreRollSpeedFactor(1.5, total, total), precision: 9);
        Assert.Equal(1.25, ArrivalSequence.PreRollSpeedFactor(1.5, total + ArrivalSequence.PreRollSeconds / 2, total), precision: 9);
    }

    [Fact]
    public void PreviewItems_StartOffscreen_InOrder_AndRideTheRail()
    {
        var p = Profile1080;
        var items = ArrivalPreview.Items(p, 1.0);
        Assert.Contains(items, i => i.Kind == ArrivalPreview.Kind.DistanceSign);
        Assert.Contains(items, i => i.Kind == ArrivalPreview.Kind.OuterSignal);
        Assert.Equal(4, items.Count(i => i.Kind == ArrivalPreview.Kind.LampPost));
        Assert.Contains(items, i => i.Kind == ArrivalPreview.Kind.Warehouse);
        Assert.Contains(items, i => i.Kind == ArrivalPreview.Kind.HomeSignal);
        Assert.Contains(items, i => i.Kind == ArrivalPreview.Kind.PlatformFence);
        for (int i = 1; i < items.Count; i++)
            Assert.True(items[i].DistancePx < items[i - 1].DistancePx, "먼 것부터 차례로 지나간다");
        foreach (var it in items)
        {
            // 시퀀스 시작 때 화면 오른쪽 밖(정류장 x − 거리 ≥ 등장 위치)
            Assert.True(p.StationX(0) - it.DistancePx >= p.EntryX - 1e-6, $"{it.Kind}가 시작부터 화면 안");
            // 선로 고정: 화면 이동량 = 선로 이동량
            double dx = (p.StationX(10) - it.DistancePx) - (p.StationX(11) - it.DistancePx);
            Assert.Equal(p.Traveled(11) - p.Traveled(10), dx, precision: 6);
        }
    }

    [Fact]
    public void Silhouette_StartsOffscreenRight_EndsAtRest()
    {
        var p = Profile1080;
        double entry = 1920 + 16, rest = 900;
        double f = ArrivalPreview.SilhouetteFactor(p, entry, rest);
        Assert.InRange(f, 0.05, 0.35); // 원경 층과 비슷한 깊이
        Assert.Equal(entry, ArrivalPreview.SilhouetteX(p, 0, f, rest), precision: 6);
        Assert.Equal(rest, ArrivalPreview.SilhouetteX(p, p.TotalSeconds, f, rest), precision: 6);
    }

    /// <summary>
    /// 최고 속도(기관실 최대 레벨 + 승무원 최대 + 키보드 버프 최대)에서도 1배속 정류장 사이 시간이 2분 시퀀스보다 길다.
    /// 가장 짧은 0구간도 약 318초(5.3분)이므로 정상 플레이에서는 예고가 잘리지 않는다(개발 배속에서만 잘림).
    /// </summary>
    [Fact]
    public void MaxSpeed_LegTimeIsLongerThanSequence_InEverySection()
    {
        for (int k = 0; k < EconomyRules.SectionDistances.Length; k++)
        {
            double sec = ArrivalPreview.MinLegRealSeconds(k);
            Assert.True(sec > ArrivalSequence.SequenceSeconds * 2, $"{k}구간 최고 속도 구간 시간 {sec:0}초");
        }
        // BaseStopMinutes=12분 기준 0구간 최고 속도 구간 시간 약 254.6초(4.2분 > 2분 시퀀스의 2배)
        Assert.InRange(ArrivalPreview.MinLegRealSeconds(0), 253, 256);
        // 첫 역(거리 0.67): 1레벨 기관실 + 버프 최대에서도 약 402초
        double firstStop = EconomyRules.FirstStopDistance * EconomyRules.BaseStopMinutes * 60.0 / (1.0 + BuffGauge.MaxBonus);
        Assert.True(firstStop > ArrivalSequence.SequenceSeconds);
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
            tr.Step(Frame, p.TotalSeconds, r, maxSkipSeconds: p.PreviewSeconds);
            tauBeforeArrival = tr.Tau;
        }
        Assert.Equal(stops + 1, sim.TotalStops);
        Assert.InRange(p.TotalSeconds - tauBeforeArrival, 0, 2 * Frame);
    }
}
