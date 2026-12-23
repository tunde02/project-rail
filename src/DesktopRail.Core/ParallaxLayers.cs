using System;

namespace DesktopRail.Core;

public static class ParallaxLayers
{
        public readonly record struct Layer(string Name, double Factor, double BottomDp, double TopDp, bool Decorative);

     public const double TileDp = 1080.0;

     public const double SkylineRepeatDp = 180.0;

     public const double NormalBarVisibleDp = 155.0;

     public static readonly Layer[] All =
    {
        new("stars_wisps", 0.05, 250, 600, Decorative: true),
        new("cloud_sea", 0.14, 110, 300, Decorative: false),
        new("far_ridge", 0.22, 0, 150, Decorative: false),
        new("city", 0.30, 0, 80, Decorative: false),
        new("near_mist_birds", 0.60, 0, 112, Decorative: false),
    };

       public static int TilesNeeded(int widthPx, int tileWidthPx)
    {
        int t = Math.Max(1, tileWidthPx);
        return (Math.Max(0, widthPx) + t - 1) / t + 1;
    }
}
