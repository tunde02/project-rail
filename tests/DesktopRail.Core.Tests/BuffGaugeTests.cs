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
    public void HoldsFiveMinutes_ThenFadesLinearlyOverOneMinute()
    {
        var g = new BuffGauge(15);
        g.AddStrokes(15, now: 0);
        Assert.Equal(1.0, g.Level(300), Tolerance);  // 5분 동안 그대로
        Assert.Equal(0.5, g.Level(330), Tolerance);  // 감소 30초째: 절반
        Assert.Equal(0.0, g.Level(360), Tolerance);  // 6분에 0
        Assert.Equal(0.0, g.Level(10_000), Tolerance);
    }

    [Fact]
    public void InputDuringFade_ResumesFromCurrentLevel_AndRestartsHold()
    {
        var g = new BuffGauge(100);
        g.AddStrokes(100, now: 0);
        g.AddStrokes(10, now: 330); // 감소 중 0.5에서 +0.1
        Assert.Equal(0.6, g.Level(330), Tolerance);
        Assert.Equal(0.6, g.Level(630), Tolerance); // 유지 시간이 다시 시작
        Assert.Equal(0.3, g.Level(660), Tolerance);
    }

    [Fact]
    public void InputWithinHold_KeepsGaugeFromDropping()
    {
        var g = new BuffGauge(100);
        g.AddStrokes(100, now: 0);
        for (int t = 240; t <= 3600; t += 240) // 4분마다 1타: 생각하며 코딩하는 경우
            g.AddStrokes(1, now: t);
        Assert.Equal(1.0, g.Level(3600 + 300), Tolerance);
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
