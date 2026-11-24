using DesktopRail.Core;

namespace DesktopRail.Core.Tests;

public class InputPipelineTests
{
    [Fact]
    public void RepeatFilter_CountsOnlyFirstPressUntilRelease()
    {
        var f = new KeyRepeatFilter();
        Assert.True(f.Accept(0x10, false, isBreak: false));  // Q 누름
        Assert.False(f.Accept(0x10, false, isBreak: false)); // 자동 반복
        Assert.False(f.Accept(0x10, false, isBreak: false));
        Assert.False(f.Accept(0x10, false, isBreak: true));  // 뗌
        Assert.True(f.Accept(0x10, false, isBreak: false));  // 다시 누름
    }

    [Fact]
    public void RepeatFilter_TreatsE0KeysSeparately()
    {
        var f = new KeyRepeatFilter();
        Assert.True(f.Accept(0x48, e0: false, isBreak: false)); // 키패드 8
        Assert.True(f.Accept(0x48, e0: true, isBreak: false));  // ↑ (다른 키)
    }

    [Fact]
    public void StrokeCounter_DrainsAndResets()
    {
        var c = new StrokeCounter();
        c.Increment(KeyGroup.Fuel);
        c.Increment(KeyGroup.Fuel);
        c.Increment(KeyGroup.Workshop);
        c.Increment(KeyGroup.None);
        Assert.Equal(new[] { 2, 0, 0, 1 }, c.Drain());
        Assert.Equal(new[] { 0, 0, 0, 0 }, c.Drain());
    }

    [Fact]
    public void StrokeCounter_IsSafeAcrossThreads()
    {
        var c = new StrokeCounter();
        Parallel.For(0, 100_000, _ => c.Increment(KeyGroup.Inn));
        Assert.Equal(100_000, c.Drain()[2]);
    }

    [Fact]
    public void MinuteLog_EmitsPreviousMinuteWhenMinuteChanges()
    {
        var log = new InputMinuteLog();
        var t0 = new DateTime(2026, 11, 24, 10, 0, 5);
        Assert.Null(log.Add(new[] { 3, 1, 0, 0 }, t0));
        Assert.Null(log.Add(new[] { 2, 0, 1, 0 }, t0.AddSeconds(50)));
        var done = log.Add(new[] { 1, 0, 0, 0 }, t0.AddSeconds(60)); // 10:01
        Assert.NotNull(done);
        Assert.Equal("2026-11-24T10:00,5,1,1,0", done!.Value.ToCsv());
        Assert.Equal("2026-11-24T10:01,1,0,0,0", log.Flush()!.Value.ToCsv());
    }

    [Fact]
    public void MinuteLog_SkipsMinutesWithoutInput()
    {
        var log = new InputMinuteLog();
        var t0 = new DateTime(2026, 11, 24, 10, 0, 0);
        log.Add(new[] { 0, 0, 0, 0 }, t0);
        Assert.Null(log.Add(new[] { 1, 0, 0, 0 }, t0.AddMinutes(1))); // 10:00은 입력이 없어 기록하지 않음
        Assert.Equal("2026-11-24T10:01,1,0,0,0", log.Flush()!.Value.ToCsv());
        Assert.Null(log.Flush()); // 이미 비웠으면 null
    }
}
