using System.Collections.Generic;
using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// B1 하단 기준 좌표(docs/VIEW_RENDER_STUDY.md 10절): 창 높이가 바뀌어도 같은 화면 위치에 같은 하늘 색,
/// 정수 아트 배율, 레일 기준 정렬, 일반 바 눈부심 상한을 검증한다.
/// </summary>
public sealed class SkyLayoutTests
{
    [Theory]
    [InlineData(1.0, 1)]
    [InlineData(1.25, 1)]
    [InlineData(1.5, 2)]
    [InlineData(1.75, 2)]
    [InlineData(2.0, 2)]
    [InlineData(2.5, 3)]
    public void ArtPixel_RoundsScaleToNearestInteger(double scale, int expected)
    {
        Assert.Equal(expected, SkyLayout.ArtPixel(scale));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void SameScreenRow_HasSameSkyColor_AcrossWindowHeights(double scale)
    {
        // 사용 영역 하단(화면 y=1032)에 붙은 창: 일반 바 18%, 확장 45%, 컷신 55%, 최대 60%
        const int usableBottom = 1032;
        int[] heights = { 194, 486, 594, 648 };
        var maps = new List<Dictionary<int, SkyLayout.Rgb>>();
        foreach (int h in heights)
        {
            int railY = SkyLayout.RailBaselineY(h, scale);
            var bands = new List<SkyLayout.SkyBand>();
            SkyLayout.ComputeBands(railY, 0, scale, bands);
            int windowTop = usableBottom - h;
            var map = new Dictionary<int, SkyLayout.Rgb>();
            foreach (var b in bands)
                for (int y = b.Top; y < b.Bottom; y++)
                    map[windowTop + y] = b.Color;
            maps.Add(map);
        }

        // 가장 낮은 창(일반 바)에 보이는 모든 행이 다른 높이에서도 같은 색이어야 한다.
        foreach (var (screenY, color) in maps[0])
            for (int k = 1; k < maps.Count; k++)
                Assert.Equal(color, maps[k][screenY]);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void Bands_AreContiguousIntegerCells_StackedFromRail(double scale)
    {
        int railY = SkyLayout.RailBaselineY(648, scale);
        var bands = new List<SkyLayout.SkyBand>();
        SkyLayout.ComputeBands(railY, 0, scale, bands);
        int p = SkyLayout.ArtPixel(scale);

        Assert.Equal(railY, bands[0].Bottom);
        Assert.Equal(0, bands[^1].Top);
        for (int i = 1; i < bands.Count; i++)
            Assert.Equal(bands[i - 1].Top, bands[i].Bottom);
        // 맨 위(창 경계에서 잘린 띠)를 빼면 모든 경계가 레일에서 아트 픽셀 배수만큼 떨어져 있다.
        for (int i = 0; i < bands.Count - 1; i++)
            Assert.Equal(0, (railY - bands[i].Top) % p);
    }

    [Fact]
    public void SkyDarkensUpward()
    {
        double prev = double.MaxValue;
        for (double dp = 0; dp <= 700; dp += 10)
        {
            double luma = SkyLayout.ColorAtDistanceDp(dp).Luma;
            Assert.True(luma <= prev + 1e-9, $"dp={dp}에서 위로 갈수록 밝아짐");
            prev = luma;
        }
    }

    [Fact]
    public void RailBaseline_IsIntegerAndSharedOffset()
    {
        Assert.Equal(194 - 36, SkyLayout.RailBaselineY(194, 1.0));
        Assert.Equal(486 - 45, SkyLayout.RailBaselineY(486, 1.25));
        Assert.Equal(648 - 54, SkyLayout.RailBaselineY(648, 1.5));
    }

    /// <summary>
    /// 공유 팔레트 조건(검토 7번): 일반 바(1080p 100%, 194px)에 보이는 하늘의 평균 휘도와 밝은 화소 비율이
    /// 이전 압축 그라데이션(6색 12띠를 바 전체에 펼친 것)보다 높지 않아야 한다.
    /// </summary>
    [Fact]
    public void NormalBarSky_IsNotBrighterThanLegacyCompressedGradient()
    {
        const int barH = 194;
        int railY = SkyLayout.RailBaselineY(barH, 1.0);

        var bands = new List<SkyLayout.SkyBand>();
        SkyLayout.ComputeBands(railY, 0, 1.0, bands);
        double newSum = 0; int newBright = 0, newCount = 0;
        foreach (var b in bands)
            for (int y = b.Top; y < b.Bottom; y++)
            {
                newSum += b.Color.Luma;
                if (b.Color.Luma > 0.45) newBright++;
                newCount++;
            }

        var legacy = LegacyBarRows(railY);
        double oldSum = 0; int oldBright = 0;
        foreach (double l in legacy)
        {
            oldSum += l;
            if (l > 0.45) oldBright++;
        }

        double newMean = newSum / newCount, oldMean = oldSum / legacy.Count;
        Assert.True(newMean <= oldMean * 1.05, $"평균 휘도 new={newMean:0.000} old={oldMean:0.000}");
        Assert.True((double)newBright / newCount <= (double)oldBright / legacy.Count,
            $"밝은 화소 비율 new={(double)newBright / newCount:0.000} old={(double)oldBright / legacy.Count:0.000}");
    }

    [Theory]
    [InlineData(0.0, 1, 0)]
    [InlineData(3.9, 2, 2)]
    [InlineData(-0.5, 2, -2)]
    [InlineData(10.0, 3, 9)]
    public void SnapScroll_FloorsToArtPixelGrid(double offset, int p, long expected)
    {
        Assert.Equal(expected, SkyLayout.SnapScroll(offset, p));
    }

    [Fact]
    public void WrapScroll_StaysWithinTileAndOnGrid()
    {
        for (double off = -1000; off < 3000; off += 37.3)
        {
            int w = SkyLayout.WrapScroll(off, 640, 2);
            Assert.InRange(w, 0, 639);
            Assert.Equal(0, w % 2);
        }
    }

    /// <summary>이전 구현(ExteriorView.DrawTwilightSky): 창 위~레일을 12띠로 나눠 6색을 펼친 행별 휘도.</summary>
    private static List<double> LegacyBarRows(int railY)
    {
        (float R, float G, float B)[] palette =
        {
            (0.11f, 0.11f, 0.21f), (0.16f, 0.13f, 0.27f), (0.25f, 0.17f, 0.32f),
            (0.43f, 0.25f, 0.35f), (0.68f, 0.38f, 0.33f), (0.84f, 0.55f, 0.37f),
        };
        const int bands = 12;
        double bandH = (double)railY / bands;
        var rows = new List<double>();
        for (int y = 0; y < railY; y++)
        {
            int i = System.Math.Min(bands - 1, (int)(y / bandH));
            float t = (float)i / (bands - 1) * (palette.Length - 1);
            int idx = System.Math.Clamp((int)t, 0, palette.Length - 2);
            float f = t - idx;
            var a = palette[idx];
            var c = palette[idx + 1];
            var col = new SkyLayout.Rgb(a.R + (c.R - a.R) * f, a.G + (c.G - a.G) * f, a.B + (c.B - a.B) * f);
            rows.Add(col.Luma);
        }
        return rows;
    }
}
