using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>다층 하늘 패럴랙스 정의(docs/VIEW_RENDER_STUDY.md 12절): 속도 순서, 높이 구간 원칙, 타일 덮기.</summary>
public sealed class ParallaxLayersTests
{
    [Fact]
    public void SixLayersIncludingGradient_WithIncreasingSpeedBackToFront()
    {
        Assert.Equal(5, ParallaxLayers.All.Length); // + 0배 그라데이션 = 6층
        double prev = 0;
        foreach (var layer in ParallaxLayers.All)
        {
            Assert.True(layer.Factor > prev, $"{layer.Name} 속도가 뒤 층보다 빠르지 않음");
            Assert.True(layer.Factor < 1.0, $"{layer.Name}가 레일(1.0)보다 빠름");
            prev = layer.Factor;
        }
    }

    [Fact]
    public void UpperZone_HoldsOnlyDecorativeLayers()
    {
        foreach (var layer in ParallaxLayers.All)
        {
            Assert.True(layer.TopDp > layer.BottomDp);
            // 일반 바에서 전혀 보이지 않는 층(아래 끝이 일반 바 높이보다 위)은 장식 층이어야 한다.
            if (layer.BottomDp >= ParallaxLayers.NormalBarVisibleDp)
                Assert.True(layer.Decorative, $"{layer.Name}는 가려지기 쉬운 구간에만 있는데 장식 층이 아님");
            // 장식이 아닌 층은 확장 최소(40%) 높이 안에 있어야 한다(1080p: 432px - 36 ≈ 396dp).
            if (!layer.Decorative)
                Assert.True(layer.TopDp <= 396, $"{layer.Name}가 40% 확장에서 잘림");
        }
    }

    [Fact]
    public void TileWidth_IsWholeMultipleOfSkylineRepeat()
    {
        double ratio = ParallaxLayers.TileDp / ParallaxLayers.SkylineRepeatDp;
        Assert.Equal(System.Math.Round(ratio), ratio, precision: 9);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3440, 1080)]
    [InlineData(1080, 1080)]
    [InlineData(500, 1620)]
    public void TilesNeeded_CoversWidthForAnyOffset(int width, int tileW)
    {
        int n = ParallaxLayers.TilesNeeded(width, tileW);
        for (int offset = 0; offset < tileW; offset += 7)
            Assert.True(-offset + n * tileW >= width, $"offset={offset}에서 오른쪽 빈틈");
    }
}
