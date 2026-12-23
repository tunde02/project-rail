using System.Collections.Immutable;

namespace DesktopRail.Core.Companion;

public static class RareFxSheets
{
    public const string Airship = "airship";
    public const string AirshipSmall = "airship_small";
    public const string ExpressCoach = "express_coach";
    public const string ExpressLoco = "express_loco";
    public const string FireflyFar = "firefly_far";
    public const string FireflyMid = "firefly_mid";
    public const string FireflyNear = "firefly_near";
    public const string FireflyNear2 = "firefly_near2";
    public const string FireworkCyan = "firework_cyan";
    public const string FireworkMagenta = "firework_magenta";
    public const string FireworkPalm = "firework_palm";
    public const string FireworkRose = "firework_rose";
    public const string MeteorA = "meteor_a";
    public const string MeteorB = "meteor_b";
    public const string RainGround = "rain_ground";
    public const string RainTile = "rain_tile";
    public const string SunsetBird = "sunset_bird";

     public const string FrostSnowTile = "frost_snow_tile";
    public const string SteamMistBand = "steam_mist_band";
    public const string SteamMistSky = "steam_mist_sky";
    public const string SunshowerTile = "sunshower_tile";
    public const string EtherAurora = "ether_aurora";
    public const string AirshipGold = "airship_gold";
    public const string AirshipSmallGold = "airship_small_gold";
    public const string SunsetBirdFrost = "sunset_bird_frost";
    public const string FireworkEtherA = "firework_ether_a";
    public const string FireworkEtherB = "firework_ether_b";
    public const string ExpressLocoMidnight = "express_loco_midnight";
    public const string ExpressCoachMidnight = "express_coach_midnight";

    public static ImmutableArray<string> All { get; } = ImmutableArray.Create(
        Airship, AirshipSmall, ExpressCoach, ExpressLoco,
        FireflyFar, FireflyMid, FireflyNear, FireflyNear2,
        FireworkCyan, FireworkMagenta, FireworkPalm, FireworkRose,
        MeteorA, MeteorB, RainGround, RainTile, SunsetBird,
        FrostSnowTile, SteamMistBand, SteamMistSky, SunshowerTile, EtherAurora,
        AirshipGold, AirshipSmallGold, SunsetBirdFrost, FireworkEtherA, FireworkEtherB,
        ExpressLocoMidnight, ExpressCoachMidnight);
}

public readonly record struct FxViewport(
    float Left,
    float Top,
    float Right,
    float Bottom,
    float WorldOriginX,
    float RefWidth,
    float RailY,
    float VisibleTopY,
    float Scale,
    float Px)
{
     public float SkyCeilingArt => (RailY - VisibleTopY) / Px;

     public float SkyWidth => MathF.Max(RareFxMath.MinSkyWidthDp * Scale, RefWidth);
}

public readonly struct FxSheetMetrics
{
    private const float DefaultFps = 15f;

    public FxSheetMetrics(int frameW, int frameH, int columns, int frames, float fps, bool loop, float pivotX, float pivotY)
    {
        FrameW = frameW;
        FrameH = frameH;
        Columns = Math.Max(1, columns);
        Frames = Math.Max(1, frames);
        Fps = fps > 0f ? fps : DefaultFps;
        Loop = loop;
        PivotX = pivotX;
        PivotY = pivotY;
    }

    public int FrameW { get; }
    public int FrameH { get; }
    public int Columns { get; }
    public int Frames { get; }
    public float Fps { get; }
    public bool Loop { get; }
    public float PivotX { get; }
    public float PivotY { get; }
    public float Duration => Frames / Fps;

        public int FrameAt(double seconds)
    {
        long f = (long)Math.Floor(seconds * Fps);
        if (Loop)
            return (int)(((f % Frames) + Frames) % Frames);
        return f < 0 || f >= Frames ? -1 : (int)f;
    }
}

public enum FxLayer
{
     SkyBackdrop,
     SkyFront,
       Foreground,
}

public readonly record struct FxSpriteDraw(
    string SheetId,
    int Frame,
    float PivotX,
    float PivotY,
    float Alpha,
    bool UseNearTint,
    bool FlipX);

public readonly record struct FxTiledDraw(
    string SheetId,
    int Frame,
    float AnchorX,
    float Left,
    float Right,
    float Top,
    float Bottom,
    float Alpha);

public readonly record struct FxBounds(float X, float Y, float Width, float Height)
{
    public static FxBounds Empty => default;
    public bool IsEmpty => Width <= 0f || Height <= 0f;
}

public static class FxHash
{
     public const uint WeatherSeed = 0x9E3779B9u;
     public const uint SightingSeed = 0x5BD1E995u;

    public static float Unit01(uint seed, uint a, uint b, uint c = 0u)
    {
        uint h = a * 2654435761u ^ b * 2246822519u ^ c * 3266489917u ^ seed;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        return (h & 0xFFFFu) / 65535f;
    }
}

public static class RareFxMath
{
     public const float SkyFxFrontCeilingArt = 160f;

     public const float MinSkyWidthDp = 320f;

     private const float FitReleaseStartArt = 130f;

     private const float FitReleaseMarginArt = 20f;

     public static float FxPx(float scale) => MathF.Max(1f, MathF.Round(2f * scale));

         public static float FitSkyAlt(float altArt, float skyCeilingArt, float designLow, float designHigh, float bandLow, float bandHigh)
    {
        float u = Math.Clamp((altArt - designLow) / (designHigh - designLow), 0f, 1f);
        float squeezed = skyCeilingArt + bandLow + u * (bandHigh - bandLow);
        float k = Math.Clamp((skyCeilingArt - FitReleaseStartArt) / (designHigh + FitReleaseMarginArt - FitReleaseStartArt), 0f, 1f);
        return squeezed + (altArt - squeezed) * k;
    }

     public static FxLayer SkyLayerFor(in FxViewport vp) =>
        vp.SkyCeilingArt < SkyFxFrontCeilingArt ? FxLayer.SkyFront : FxLayer.SkyBackdrop;

     public static bool IsSpriteVisible(in FxViewport vp, in FxSheetMetrics m, float pivotX, float pivotY, bool flipX = false)
    {
        float pivotOffsetX = flipX ? (m.FrameW - m.PivotX) : m.PivotX;
        float left = MathF.Floor(pivotX) - pivotOffsetX * vp.Px;
        float top = MathF.Floor(pivotY) - m.PivotY * vp.Px;
        return left + m.FrameW * vp.Px >= vp.Left && left <= vp.Right
            && top + m.FrameH * vp.Px >= vp.VisibleTopY && top <= vp.Bottom;
    }

     public static void AddIfVisible(List<FxSpriteDraw> output, in FxViewport vp, in FxSheetMetrics m, in FxSpriteDraw draw)
    {
        if (draw.Frame < 0 || !IsSpriteVisible(vp, m, draw.PivotX, draw.PivotY, draw.FlipX)) return;
        output.Add(draw);
    }
}
