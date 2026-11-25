using System.Collections.Generic;
using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>뷰 전환 깜빡임 판정(검토 6번): 섬광(A→B→A)만 세고 정상 변화(A→B 유지)·스크롤은 세지 않는다.</summary>
public sealed class FlickerAnalysisTests
{
    private const int Pixels = 64;

    private static byte[] Solid(byte v)
    {
        var a = new byte[Pixels];
        for (int i = 0; i < a.Length; i++) a[i] = v;
        return a;
    }

    /// <summary>스크롤 흉내: 값이 조금씩 흐르는 패턴.</summary>
    private static byte[] Scrolling(int phase, byte level)
    {
        var a = new byte[Pixels];
        for (int i = 0; i < a.Length; i++) a[i] = (byte)(level + ((i + phase) % 8 < 4 ? 2 : 0));
        return a;
    }

    private static List<FlickerAnalysis.ProbeFrame> Sequence(params (double T, byte[] L)[] items)
    {
        var list = new List<FlickerAnalysis.ProbeFrame>();
        foreach (var (t, l) in items) list.Add(new FlickerAnalysis.ProbeFrame(t, l));
        return list;
    }

    [Fact]
    public void BlankFrameBetweenSameContent_CountsAsOneFlash()
    {
        var frames = Sequence(
            (0, Solid(100)), (8, Solid(100)), (16, Solid(100)),
            (24, Solid(100)), (32, Solid(0)), (40, Solid(0)), (48, Solid(100)), (56, Solid(100)));
        var r = FlickerAnalysis.Analyze(frames, transitionMs: 20);
        Assert.Equal(1, r.FlashCount);
        Assert.Equal(8, r.LongestFlashMs, precision: 6);
    }

    [Fact]
    public void PersistentContentChange_IsNotFlash()
    {
        var frames = Sequence(
            (0, Solid(100)), (8, Solid(100)), (16, Solid(100)),
            (24, Solid(160)), (32, Solid(160)), (40, Solid(160)), (200, Solid(160)));
        var r = FlickerAnalysis.Analyze(frames, transitionMs: 20);
        Assert.Equal(0, r.FlashCount);
        Assert.True(r.SettleMs > 0);
    }

    [Fact]
    public void ScrollingWithoutTransitionArtifacts_HasNoFlash()
    {
        var items = new List<(double, byte[])>();
        for (int i = 0; i < 40; i++) items.Add((i * 8.0, Scrolling(i, 90)));
        var r = FlickerAnalysis.Analyze(Sequence(items.ToArray()), transitionMs: 100);
        Assert.Equal(0, r.FlashCount);
        Assert.True(r.Threshold >= 6.0);
    }

    [Fact]
    public void LongDeviation_BeyondMaxFlashMs_IsTreatedAsContentChange()
    {
        var frames = Sequence(
            (0, Solid(100)), (10, Solid(100)), (20, Solid(0)), (100, Solid(0)), (200, Solid(0)), (300, Solid(100)));
        var r = FlickerAnalysis.Analyze(frames, transitionMs: 15);
        Assert.Equal(0, r.FlashCount);
    }

    [Fact]
    public void TransientBetweenDifferentStates_CountsAsFlash()
    {
        // A(100) → 섬광(250) → B(104): B가 A와 조금 달라도(안내 문구 등) 섬광은 센다.
        var frames = Sequence(
            (0, Solid(100)), (16, Solid(100)), (32, Solid(250)), (48, Solid(250)),
            (64, Solid(104)), (80, Solid(104)), (300, Solid(104)), (500, Solid(104)));
        var r = FlickerAnalysis.Analyze(frames, transitionMs: 20);
        Assert.Equal(1, r.FlashCount);
        Assert.Equal(16, r.LongestFlashMs, precision: 6);
    }

    [Fact]
    public void LargeLegitimateChange_WithoutTransient_IsNotFlash()
    {
        var frames = Sequence(
            (0, Solid(40)), (16, Solid(40)), (32, Solid(180)), (48, Solid(180)), (300, Solid(180)));
        Assert.Equal(0, FlickerAnalysis.Analyze(frames, transitionMs: 20).FlashCount);
    }

    [Fact]
    public void GradualFade_IsNotFlash()
    {
        // 프레임마다 3씩 밝아졌다가 되돌아오는 페이드: 누적 차는 문턱을 넘어도 급변이 없으면 섬광이 아니다.
        var items = new List<(double, byte[])> { (0, Solid(100)), (16, Solid(100)) };
        byte v = 100;
        for (int i = 0; i < 4; i++) { v += 3; items.Add((32 + i * 16, Solid(v))); }
        for (int i = 0; i < 4; i++) { v -= 3; items.Add((96 + i * 16, Solid(v))); }
        items.Add((400, Solid(100)));
        Assert.Equal(0, FlickerAnalysis.Analyze(Sequence(items.ToArray()), transitionMs: 20).FlashCount);
    }

    [Fact]
    public void Percentile_UsesNearestRank()
    {
        var v = new List<double> { 5, 1, 4, 2, 3 };
        Assert.Equal(3, PerfStats.Mean(v), precision: 9);
        Assert.Equal(5, PerfStats.Percentile(v, 95));
        Assert.Equal(3, PerfStats.Percentile(v, 50));
        Assert.Equal(0, PerfStats.Percentile(new List<double>(), 95));
    }
}
