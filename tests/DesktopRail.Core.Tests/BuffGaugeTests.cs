using DesktopRail.Core;

namespace DesktopRail.Core.Tests;

public class BuffGaugeTests
{
    private const double Tolerance = 1e-9;

    [Fact]
    public void FillsByStrokes_AndCapsAtOne()
    {
        var g = new BuffGauge(100);
        g.AddStrokes(50, now: 0);
        Assert.Equal(0.5, g.Level(0), Tolerance);
        Assert.Equal(1.25, g.Multiplier(0), Tolerance);
        g.AddStrokes(80, now: 1);
        Assert.Equal(1.0, g.Level(1), Tolerance);
        Assert.Equal(1.5, g.Multiplier(1), Tolerance);
    }

    [Fact]
    public void HoldsFiveSeconds_ThenFadesLinearlyOverThreeSeconds()
    {
        var g = new BuffGauge(15);
        g.AddStrokes(15, now: 0);
        Assert.Equal(1.0, g.Level(5), Tolerance);     // 5초 동안 그대로
        Assert.Equal(0.5, g.Level(6.5), Tolerance);   // 감소 1.5초째: 절반
        Assert.Equal(0.0, g.Level(8), Tolerance);     // 8초에 0
        Assert.Equal(0.0, g.Level(10_000), Tolerance);
    }

    [Fact]
    public void InputDuringFade_ResumesFromCurrentLevel_AndRestartsHold()
    {
        var g = new BuffGauge(100);
        g.AddStrokes(100, now: 0);
        g.AddStrokes(10, now: 6.5); // 감소 중 0.5에서 +0.1
        Assert.Equal(0.6, g.Level(6.5), Tolerance);
        Assert.Equal(0.6, g.Level(11.5), Tolerance);  // 유지 시간(5초)이 다시 시작
        Assert.Equal(0.3, g.Level(13.0), Tolerance);  // 감소 1.5초째: 절반
    }

    [Fact]
    public void InputWithinHold_KeepsGaugeFromDropping()
    {
        var g = new BuffGauge(100);
        g.AddStrokes(100, now: 0);
        for (double t = 4; t <= 60; t += 4) // 4초마다 1타: 유지 시간 안에 계속 입력
            g.AddStrokes(1, now: t);
        Assert.Equal(1.0, g.Level(60 + 5), Tolerance);
    }

    [Fact]
    public void BuffSet_UsesGddStrokeCaps()
    {
        var set = new BuffSet();
        set.Add(new[] { 100, 100, 100, 50 }, now: 0);
        foreach (var group in new[] { KeyGroup.Fuel, KeyGroup.Engine, KeyGroup.Inn, KeyGroup.Workshop })
            Assert.Equal(1.5, set[group].Multiplier(0), Tolerance);
    }
}
