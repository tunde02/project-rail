using System;
using System.Collections.Generic;

namespace DesktopRail.Core;

public static class SkyLayout
{
     public const double RailOffsetDp = 36.0;

     public const double BandDp = 14.0;

     public const int RailOverlapArtPixels = 2;

    public readonly record struct Rgb(float R, float G, float B)
    {
             public double Luma => 0.2126 * R + 0.7152 * G + 0.0722 * B;
    }

     public readonly record struct SkyBand(int Top, int Bottom, Rgb Color);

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

        public static int ArtPixel(double scale) =>
        Math.Max(1, (int)Math.Round(scale, MidpointRounding.AwayFromZero));

     public static int DpToSnappedPx(double dp, double scale)
    {
        int p = ArtPixel(scale);
        int cells = (int)Math.Round(dp * scale / p, MidpointRounding.AwayFromZero);
        return Math.Max(1, cells) * p;
    }

     public static int RailBaselineY(int windowHeight, double scale) =>
        windowHeight - (int)Math.Round(RailOffsetDp * scale, MidpointRounding.AwayFromZero);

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

     public static long SnapScroll(double offsetPx, int artPixel)
    {
        int p = Math.Max(1, artPixel);
        return (long)Math.Floor(offsetPx / p) * p;
    }

     public static int WrapScroll(double offsetPx, int tileWidthPx, int artPixel)
    {
        long snapped = SnapScroll(offsetPx, artPixel);
        long w = Math.Max(1, tileWidthPx);
        return (int)(((snapped % w) + w) % w);
    }
}
