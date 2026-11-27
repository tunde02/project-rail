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
        set.Add(new[] { 39, 39, 39, 39 }, now: 0);
        foreach (var group in new[] { KeyGroup.Fuel, KeyGroup.Engine, KeyGroup.Inn, KeyGroup.Workshop })
            Assert.True(set[group].Multiplier(0) < 1.5);

        set.Add(new[] { 1, 1, 1, 1 }, now: 0);
        foreach (var group in new[] { KeyGroup.Fuel, KeyGroup.Engine, KeyGroup.Inn, KeyGroup.Workshop })
            Assert.Equal(1.5, set[group].Multiplier(0), Tolerance);
    }

    [Fact]
    public void Touch_HoldsCurrentLevelAndRestartsHoldTimer()
    {
        var g = new BuffGauge(40);
        g.AddStrokes(40, now: 0);
        // 6.5초(감소 절반 = 0.5)에 Touch → 0.5로 고정되고 5초 더 유지
        g.Touch(6.5);
        Assert.Equal(0.5, g.Level(6.5), Tolerance);
        Assert.Equal(0.5, g.Level(11.5), Tolerance);
        Assert.Equal(0.25, g.Level(13.0), Tolerance);
        Assert.Equal(0.0, g.Level(14.5), Tolerance);

        // 이미 0인 게이지에 Touch해도 0 유지
        g.Touch(20.0);
        Assert.Equal(0.0, g.Level(20.0), Tolerance);
    }

    [Fact]
    public void AddRandom_ZeroStrokes_DoesNotTouchOrPreventFade()
    {
        var set = new BuffSet(rng: new Random(42));
        set.Add(new[] { 40, 0, 0, 0 }, now: 0);

        for (double t = 1; t <= 8; t += 1)
        {
            int[] dealt = set.AddRandom(0, now: t);
            Assert.Equal(new[] { 0, 0, 0, 0 }, dealt);
        }

        // 0타 호출이 Touch하지 않았으므로 8초에 0으로 감소
        Assert.Equal(0.0, set[KeyGroup.Fuel].Level(8.0), Tolerance);
    }

    [Fact]
    public void AddRandom_FixedSeed_DistributesSumAndSharesHoldAcrossAllGauges()
    {
        var set = new BuffSet(rng: new Random(12345));
        int[] dealt = set.AddRandom(40, now: 0);

        Assert.Equal(40, dealt.Sum());
        for (int g = 0; g < 4; g++)
        {
            var group = (KeyGroup)(g + 1);
            Assert.Equal(dealt[g] / 40.0, set[group].Level(0), Tolerance);
        }

        // 4초 뒤 단 1타 입력: 타수가 들어가지 않은 나머지 3개 게이지도 공용 유지(A2)로 5초 연장된다
        double[] before = Enumerable.Range(1, 4).Select(g => set[(KeyGroup)g].Level(4.0)).ToArray();
        int[] one = set.AddRandom(1, now: 4.0);
        Assert.Equal(1, one.Sum());

        for (int g = 0; g < 4; g++)
        {
            var group = (KeyGroup)(g + 1);
            double expected = Math.Min(1.0, before[g] + one[g] / 40.0);
            Assert.Equal(expected, set[group].Level(9.0), Tolerance); // 4 + 5 = 9초까지 모두 유지
        }
    }
}
