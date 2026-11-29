using DesktopRail.Core;

namespace DesktopRail.Core.Tests;

public class FixedCanvasPolicyTests
{
    [Fact]
    public void ComputeFixedCanvasHeight_IsIndependentOfCurrentViewState()
    {
        // 1080p, 컷신 55%(594), 설정 45%(486), 패널 하한 340, 최소 도킹 130 -> 594
        int h45 = FixedCanvasPolicy.ComputeFixedCanvasHeight(1040, 1080, 0.55f, 45, 340, 130);
        Assert.Equal(594, h45);

        // 설정 60%(648) -> 648
        int h60 = FixedCanvasPolicy.ComputeFixedCanvasHeight(1040, 1080, 0.55f, 60, 340, 130);
        Assert.Equal(648, h60);

        // 작은 usableHeight(500)에서는 usableHeight로 클램프
        int hClamped = FixedCanvasPolicy.ComputeFixedCanvasHeight(500, 1080, 0.55f, 60, 340, 130);
        Assert.Equal(500, hClamped);
    }

    [Theory]
    [InlineData(100, 10, true)]    // 위쪽 투명 여백 -> 투과
    [InlineData(100, 419.9f, true)]// 경계 0.1px 위 -> 즉시 투과
    [InlineData(100, 420f, false)] // 보이는 영역 상단 경계 -> 클릭 수신
    [InlineData(100, 599f, false)] // 보이는 영역 내부 -> 클릭 수신
    [InlineData(-1, 500f, true)]   // 좌측 바깥(다중 모니터 음수 좌표) -> 투과
    [InlineData(1920, 500f, true)] // 우측 바깥 -> 투과
    public void ShouldPassClickThrough_RespectsVisibleRectBoundary(float mx, float my, bool expected)
    {
        // OS 창 1920x600, 현재 보이는 높이 180 -> visibleTopY = 420
        bool result = FixedCanvasPolicy.ShouldPassClickThrough(
            isFixedCanvasActive: true,
            isDragging: false,
            osMouseX: mx,
            osMouseY: my,
            osWidth: 1920,
            osHeight: 600,
            currentVisibleHeight: 180f);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void ShouldPassClickThrough_DisabledWhenDraggingOrInactive()
    {
        Assert.False(FixedCanvasPolicy.ShouldPassClickThrough(true, isDragging: true, 100, 10, 1920, 600, 180));
        Assert.False(FixedCanvasPolicy.ShouldPassClickThrough(false, isDragging: false, 100, 10, 1920, 600, 180));
    }

    [Fact]
    public void HeightRevealAnimator_AnimOffSnapsImmediately()
    {
        var anim = new HeightRevealAnimator(0.16f);
        anim.Snap(180f);
        anim.SetTarget(500f, animate: false);

        Assert.False(anim.IsAnimating);
        Assert.Equal(500f, anim.CurrentHeight);
        Assert.Equal(1f, anim.ExpandedPanelAlpha);
    }

    [Fact]
    public void HeightRevealAnimator_MonotonicGrowAndSmoothReentry()
    {
        var anim = new HeightRevealAnimator(0.16f);
        anim.Snap(180f);
        anim.SetTarget(500f, animate: true);

        Assert.True(anim.IsAnimating);
        Assert.True(anim.IsGrowing);

        // 같은 목표로 재호출해도 재시작하지 않음(#13)
        anim.Update(0.08f);
        float mid = anim.CurrentHeight;
        Assert.InRange(mid, 300f, 499f);
        anim.SetTarget(500f, animate: true);
        Assert.Equal(mid, anim.CurrentHeight);

        // 도중 축소 재진입 시 현재 높이(mid)에서 연속적으로 내려감(#13), 확장 패널은 즉시 숨김(#2)
        anim.SetTarget(180f, animate: true);
        Assert.True(anim.IsShrinking);
        Assert.Equal(0f, anim.ExpandedPanelAlpha);
        Assert.Equal(mid, anim.CurrentHeight);

        anim.Update(0.20f);
        Assert.False(anim.IsAnimating);
        Assert.Equal(180f, anim.CurrentHeight);
        Assert.Equal(1f, anim.ExpandedPanelAlpha);
    }
}
