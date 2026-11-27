using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>휠클릭 4단계 순환 결정 로직과 최소화 뷰 숫자 압축 포맷 검증(docs/V1_V2_TECH.md 2.2·4.1절).</summary>
public sealed class ViewCycleTests
{
    [Fact]
    public void Next_CyclesThroughAllFourStages()
    {
        Assert.Equal(ViewCycleStage.Expanded, ViewCycle.Next(ViewCycleStage.Normal));
        Assert.Equal(ViewCycleStage.Collapsed, ViewCycle.Next(ViewCycleStage.Expanded));
        Assert.Equal(ViewCycleStage.Medium, ViewCycle.Next(ViewCycleStage.Collapsed));
        Assert.Equal(ViewCycleStage.Normal, ViewCycle.Next(ViewCycleStage.Medium));
    }

    [Fact]
    public void ResolveMiddleClick_RestoresLastExpandedTarget()
    {
        var toPanel = ViewCycle.ResolveMiddleClick(ViewCycleStage.Normal, ExpandedViewTarget.Panel, false, false, false);
        Assert.False(toPanel.Ignore);
        Assert.Equal(ViewCycleStage.Expanded, toPanel.TargetStage);
        Assert.Equal(ExpandedViewTarget.Panel, toPanel.TargetExpanded);

        var toExt = ViewCycle.ResolveMiddleClick(ViewCycleStage.Normal, ExpandedViewTarget.Exterior, false, false, false);
        Assert.Equal(ViewCycleStage.Expanded, toExt.TargetStage);
        Assert.Equal(ExpandedViewTarget.Exterior, toExt.TargetExpanded);
    }

    [Fact]
    public void ResolveMiddleClick_IgnoresWhileDragging_AndCancelsSimplePress()
    {
        var dragging = ViewCycle.ResolveMiddleClick(ViewCycleStage.Collapsed, ExpandedViewTarget.Panel, isDraggingCompact: true, isCompactPressed: true, isCutsceneActive: false);
        Assert.True(dragging.Ignore);
        Assert.Equal(ViewCycleStage.Collapsed, dragging.TargetStage);

        var pressed = ViewCycle.ResolveMiddleClick(ViewCycleStage.Collapsed, ExpandedViewTarget.Panel, isDraggingCompact: false, isCompactPressed: true, isCutsceneActive: false);
        Assert.False(pressed.Ignore);
        Assert.True(pressed.CancelPendingPress);
        Assert.Equal(ViewCycleStage.Medium, pressed.TargetStage);
    }

    [Fact]
    public void ResolveMiddleClick_ClosesCutsceneWithoutComplete_WhenCollapsing()
    {
        var d = ViewCycle.ResolveMiddleClick(ViewCycleStage.Expanded, ExpandedViewTarget.Panel, false, false, isCutsceneActive: true);
        Assert.False(d.Ignore);
        Assert.Equal(ViewCycleStage.Collapsed, d.TargetStage);
        Assert.True(d.CloseCutsceneWithoutComplete);
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(1000, "1천")]
    [InlineData(1250, "1.2천")]
    [InlineData(9999, "9.9천")]
    [InlineData(10000, "1만")]
    [InlineData(12345, "1.2만")]
    [InlineData(1234567, "123만")]
    [InlineData(-5, "0")]
    [InlineData(double.NaN, "0")]
    public void FormatCompactNumber_FormatsExpectedShortStrings(double input, string expected)
    {
        Assert.Equal(expected, ViewCycle.FormatCompactNumber(input));
    }
}
