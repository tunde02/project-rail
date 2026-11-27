using System.Collections.Generic;
using DesktopRail.Core;
using Xunit;
using R = DesktopRail.Core.MiniTabPlacement.IntRect;

namespace DesktopRail.Core.Tests;

/// <summary>최소화 뷰 위치(docs/VIEW_RENDER_STUDY.md 18절): 기본 위치, 화면 밖 보정, 다중 모니터, 드래그 문턱.</summary>
public sealed class MiniTabPlacementTests
{
    // 기본 모니터 1920x1080(작업 표시줄 48px), 왼쪽에 2560x1440 보조 모니터
    private static readonly R Primary = new(0, 0, 1920, 1032);
    private static readonly R LeftMonitor = new(-2560, -200, 2560, 1400);
    private static readonly List<R> Both = new() { Primary, LeftMonitor };

    [Fact]
    public void NoSavedPosition_UsesPrimaryBottomRight()
    {
        var r = MiniTabPlacement.Resolve(null, null, 64, Both, Primary);
        Assert.Equal(new R(1856, 968, 64, 64), r);
    }

    [Fact]
    public void SavedPositionInside_IsKept_EvenOnSecondaryMonitor()
    {
        Assert.Equal(new R(500, 300, 64, 64), MiniTabPlacement.Resolve(500, 300, 64, Both, Primary));
        Assert.Equal(new R(-2000, 100, 64, 64), MiniTabPlacement.Resolve(-2000, 100, 64, Both, Primary));
    }

    [Fact]
    public void PartlyOffscreen_IsPushedFullyInside()
    {
        // 오른쪽 끝에 걸침 → 기본 모니터 안으로
        Assert.Equal(new R(1856, 500, 64, 64), MiniTabPlacement.Resolve(1900, 500, 64, Both, Primary));
        // 작업 표시줄 쪽으로 내려감 → 사용 영역 위로
        Assert.Equal(new R(800, 968, 64, 64), MiniTabPlacement.Resolve(800, 1050, 64, Both, Primary));
    }

    [Fact]
    public void MonitorRemoved_PullsToNearestMonitor()
    {
        // 보조 모니터에 두었는데 모니터를 뺐다 → 기본 모니터 왼쪽 끝으로
        var only = new List<R> { Primary };
        Assert.Equal(new R(0, 100, 64, 64), MiniTabPlacement.Resolve(-2000, 100, 64, only, Primary));
        // 아주 멀리 아래 → 가장 가까운 아래쪽 모서리
        Assert.Equal(new R(300, 968, 64, 64), MiniTabPlacement.Resolve(300, 5000, 64, only, Primary));
    }

    [Fact]
    public void StraddlingTwoMonitors_GoesToTheOneWithMoreOverlap()
    {
        // x=-20: 왼쪽 모니터에 20px, 기본 모니터에 44px 걸침 → 기본 모니터
        Assert.Equal(new R(0, 300, 64, 64), MiniTabPlacement.Resolve(-20, 300, 64, Both, Primary));
        Assert.Equal(new R(-64, 300, 64, 64), MiniTabPlacement.Resolve(-50, 300, 64, Both, Primary));
    }

    [Theory]
    [InlineData(3, 0, 1.0, false)]
    [InlineData(4, 0, 1.0, true)]
    [InlineData(3, 3, 1.0, true)]
    [InlineData(4, 0, 1.5, false)]
    [InlineData(6, 0, 1.5, true)]
    public void DragThreshold_IsFourDp(double dx, double dy, double scale, bool expected)
    {
        Assert.Equal(expected, MiniTabPlacement.IsDrag(dx, dy, scale));
    }

    [Fact]
    public void Rectangular_DefaultAndClamp_WorksForCollapsedAndMedium()
    {
        // V2 최소화(208×64), V1 중간(320×136) 기본 위치 = 기본 모니터 오른쪽 아래
        Assert.Equal(new R(1712, 968, 208, 64), MiniTabPlacement.Resolve(null, null, 208, 64, Both, Primary));
        Assert.Equal(new R(1600, 896, 320, 136), MiniTabPlacement.Resolve(null, null, 320, 136, Both, Primary));

        // 오른쪽·아래 경계 밖으로 밀린 직사각형 클램핑
        Assert.Equal(new R(1712, 500, 208, 64), MiniTabPlacement.Resolve(1850, 500, 208, 64, Both, Primary));
        Assert.Equal(new R(1600, 896, 320, 136), MiniTabPlacement.Resolve(1800, 990, 320, 136, Both, Primary));
    }

    [Fact]
    public void ExpandingFromLegacySquare_StaysOnSameMonitor_WhenMonitorSelectSizeGiven()
    {
        // 왼쪽 모니터 오른쪽 끝(-64, 300)에 있던 64×64 미니 탭이 208×64로 커져도 기본 모니터로 튀지 않고 왼쪽 모니터 안에 남는다(검토 #7)
        var resolved = MiniTabPlacement.Resolve(-64, 300, 208, 64, Both, Primary, monitorSelectWidth: 64, monitorSelectHeight: 64);
        Assert.Equal(new R(-208, 300, 208, 64), resolved);
    }
}
