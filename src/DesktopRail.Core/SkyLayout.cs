using System;
using System.Collections.Generic;

namespace DesktopRail.Core;

/// <summary>
/// 외부 주행 풍경의 하단(레일) 기준 좌표 계산(docs/VIEW_RENDER_STUDY.md 3.1·10절, B1).
/// 하늘 색과 배경 층 위치를 "창 높이"가 아니라 "레일 위로의 거리"로 정해, 창 높이가 바뀌어도
/// 같은 화면 위치에 같은 색이 보이게 한다. 모든 경계는 정수 물리 픽셀이며 레일 기준선에서 아트 픽셀 단위로 쌓는다.
/// </summary>
public static class SkyLayout
{
    /// <summary>창 아래에서 레일 윗면까지의 거리(dp).</summary>
    public const double RailOffsetDp = 36.0;

    /// <summary>하늘 띠 한 칸의 높이(dp). 도트 느낌의 계단식 그라데이션을 만든다.</summary>
    public const double BandDp = 14.0;

    /// <summary>배경 층이 레일 아래로 겹쳐 내려가는 아트 픽셀 수. 소수 배율에서 배경과 고가선 사이 틈을 막는다.</summary>
    public const int RailOverlapArtPixels = 2;

    public readonly record struct Rgb(float R, float G, float B)
    {
        /// <summary>Rec.709 상대 휘도(0~1). 일반 바 눈부심 비교에 쓴다.</summary>
        public double Luma => 0.2126 * R + 0.7152 * G + 0.0722 * B;
    }

    /// <summary>창 로컬 y 기준 [Top, Bottom) 구간을 칠하는 하늘 띠.</summary>
    public readonly record struct SkyBand(int Top, int Bottom, Rgb Color);

    /// <summary>
    /// 레일 위 거리(dp)별 하늘 색 정지점. 모든 창 상태가 같은 팔레트를 쓴다(상태별 색 분기 없음).
    /// 지평선은 데우되 일반 바 구간(약 0~160dp)의 평균 휘도가 이전 압축 그라데이션 이하가 되도록 빨리 어두워진다.
    /// </summary>
    public static readonly (double Dp, Rgb Color)[] Stops =
    {
        (0, new Rgb(0.72f, 0.45f, 0.34f)),
        (30, new Rgb(0.56f, 0.32f, 0.33f)),
        (80, new Rgb(0.38f, 0.23f, 0.34f)),
        (140, new Rgb(0.26f, 0.18f, 0.31f)),
        (240, new Rgb(0.18f, 0.14f, 0.28f)),
        (380, new Rgb(0.13f, 0.12f, 0.23f)),
        (560, new Rgb(0.10f, 0.10f, 0.19f)),
    };

    /// <summary>
    /// 아트 픽셀 1칸의 물리 픽셀 수. 배율을 가장 가까운 정수로 반올림한다(1.25→1, 1.5→2, 2.0→2).
    /// 소수 배율에서도 도트 한 칸의 크기가 고르게 유지된다.
    /// </summary>
    public static int ArtPixel(double scale) =>
        Math.Max(1, (int)Math.Round(scale, MidpointRounding.AwayFromZero));

    /// <summary>dp 길이를 아트 픽셀 배수의 정수 물리 픽셀로 바꾼다(최소 아트 픽셀 1칸).</summary>
    public static int DpToSnappedPx(double dp, double scale)
    {
        int p = ArtPixel(scale);
        int cells = (int)Math.Round(dp * scale / p, MidpointRounding.AwayFromZero);
        return Math.Max(1, cells) * p;
    }

    /// <summary>창 로컬 레일 기준선(정수). 배경·고가선·열차가 모두 이 선을 공유한다.</summary>
    public static int RailBaselineY(int windowHeight, double scale) =>
        windowHeight - (int)Math.Round(RailOffsetDp * scale, MidpointRounding.AwayFromZero);

    /// <summary>레일 위 거리(dp)의 하늘 색. 정지점 사이는 선형 보간, 마지막 정지점 위로는 마지막 색.</summary>
    public static Rgb ColorAtDistanceDp(double dp)
    {
        if (dp <= Stops[0].Dp) return Stops[0].Color;
        for (int i = 1; i < Stops.Length; i++)
        {
            if (dp <= Stops[i].Dp)
            {
                var (d0, c0) = Stops[i - 1];
                var (d1, c1) = Stops[i];
                float t = (float)((dp - d0) / (d1 - d0));
                return new Rgb(c0.R + (c1.R - c0.R) * t, c0.G + (c1.G - c0.G) * t, c0.B + (c1.B - c0.B) * t);
            }
        }
        return Stops[^1].Color;
    }

    /// <summary>
    /// 레일 기준선에서 위로 topY까지 하늘 띠를 만든다. 띠 i는 레일 위 [i*bandPx, (i+1)*bandPx) 구간이고,
    /// 색은 띠 가운데의 거리로 정한다. 마지막 정지점 위로 같은 색이 이어지는 띠는 하나로 합친다.
    /// </summary>
    public static void ComputeBands(int railY, int topY, double scale, List<SkyBand> into)
    {
        into.Clear();
        if (railY <= topY) return;
        int bandPx = DpToSnappedPx(BandDp, scale);
        double safeScale = Math.Max(0.01, scale);
        for (int i = 0; ; i++)
        {
            int bottom = railY - i * bandPx;
            if (bottom <= topY) break;
            int top = Math.Max(topY, bottom - bandPx);
            double midDp = (i + 0.5) * bandPx / safeScale;
            var color = ColorAtDistanceDp(midDp);
            if (into.Count > 0 && into[^1].Color == color)
                into[^1] = into[^1] with { Top = top };
            else
                into.Add(new SkyBand(top, bottom, color));
        }
    }

    /// <summary>패럴랙스 층의 스크롤 오프셋을 아트 픽셀 격자에 맞춰 내린다(소수 위치로 그리지 않는다).</summary>
    public static long SnapScroll(double offsetPx, int artPixel)
    {
        int p = Math.Max(1, artPixel);
        return (long)Math.Floor(offsetPx / p) * p;
    }

    /// <summary>반복 타일의 시작 x 이동량(0 이상 tileWidthPx 미만, 아트 픽셀 배수).</summary>
    public static int WrapScroll(double offsetPx, int tileWidthPx, int artPixel)
    {
        long snapped = SnapScroll(offsetPx, artPixel);
        long w = Math.Max(1, tileWidthPx);
        return (int)(((snapped % w) + w) % w);
    }
}
