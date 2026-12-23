namespace DesktopRail.Core.Companion;

public static class WeatherFxLayout
{
     public const float MinVisibleIntensity = 0.01f;

        public static void Collect(
        WeatherKind weather,
        float intensity,
        double animTime,
        in FxViewport vp,
        Func<string, FxSheetMetrics?> metrics,
        List<FxTiledDraw> tiledOut,
        List<FxSpriteDraw> spritesOut,
        out FxLayer layer)
    {
        layer = weather == WeatherKind.MeteorShower ? RareFxMath.SkyLayerFor(vp) : FxLayer.Foreground;
        if (intensity <= MinVisibleIntensity) return;
        switch (weather)
        {
            case WeatherKind.LightRain:
                CollectLightRain(intensity, animTime, vp, metrics, tiledOut);
                break;
            case WeatherKind.Fireflies:
                CollectFireflies(intensity, animTime, vp, metrics, spritesOut);
                break;
            case WeatherKind.MeteorShower:
                CollectMeteorShower(intensity, animTime, vp, metrics, spritesOut);
                break;
            case WeatherKind.FrostSnow:
                CollectSkyTile(RareFxSheets.FrostSnowTile, intensity, animTime, vp, metrics, tiledOut);
                break;
            case WeatherKind.SunshowerSparkle:
                CollectSkyTile(RareFxSheets.SunshowerTile, intensity, animTime, vp, metrics, tiledOut);
                break;
            case WeatherKind.GoldenSteamMist:
                CollectSkyTile(RareFxSheets.SteamMistSky, intensity, animTime, vp, metrics, tiledOut);
                CollectRailBand(RareFxSheets.SteamMistBand, intensity, animTime, vp, metrics, tiledOut);
                break;
        }
    }

       private static void CollectLightRain(float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxTiledDraw> tiledOut)
    {
        CollectSkyTile(RareFxSheets.RainTile, intensity, animTime, vp, metrics, tiledOut);
             CollectRailBand(RareFxSheets.RainGround, intensity, animTime, vp, metrics, tiledOut);
    }

        private static void CollectSkyTile(string sheetId, float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxTiledDraw> tiledOut)
    {
        if (metrics(sheetId) is { } tile)
            tiledOut.Add(new FxTiledDraw(sheetId, tile.FrameAt(animTime), vp.WorldOriginX,
                vp.Left, vp.Right, vp.VisibleTopY, vp.RailY, intensity));
    }

     private static void CollectRailBand(string sheetId, float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxTiledDraw> tiledOut)
    {
        if (metrics(sheetId) is not { } band) return;
        float bottom = vp.RailY + (band.FrameH - band.PivotY) * vp.Px;
        tiledOut.Add(new FxTiledDraw(sheetId, band.FrameAt(animTime), vp.WorldOriginX,
            vp.Left, vp.Right, bottom - band.FrameH * vp.Px, bottom, intensity));
    }

       private const uint FireflyHashKey = 71u;
    private const int FireflyCount = 110;
    private const int FireflyFarCount = 40;      private const int FireflyMidEnd = 80;        private const int FireflyBlink2Every = 3;    private const float FireflyAlphaFar = 0.85f;

     private const float FireflyDepthKFar = 0.55f;
    private const float FireflyDepthKMid = 0.8f;
    private const float FireflyDepthKNear = 1f;

     private const float FireflyLowBandShare = 0.55f;
    private const float FireflyRoofBandShare = 0.80f;
    private const float FireflyLowMinArt = 4f, FireflyLowSpanArt = 66f;
    private const float FireflyRoofMinArt = 70f, FireflyRoofSpanArt = 60f;
    private const float FireflyHighMinArt = 130f, FireflyHighSpanArt = 170f;

     private const float FireflyDriftArtPerSec = 3f;
    private const float FireflySwayXMinArt = 12f, FireflySwayXSpanArt = 20f;
    private const float FireflySwayYMinArt = 5f, FireflySwayYSpanArt = 9f;
    private const float FireflyFreqXMin = 0.25f, FireflyFreqXSpan = 0.35f;
    private const float FireflyFreqYMin = 0.40f, FireflyFreqYSpan = 0.50f;
    private const float FireflyTimeOffsetLoops = 3f;
    private const float FireflyFacingLookAheadSec = 0.2f; 
    private const float FireflyTrailStepSec = 0.09f;        private const float FireflyTrailAlpha = 0.22f;

    private static readonly string[] FireflySheets =
        { RareFxSheets.FireflyFar, RareFxSheets.FireflyMid, RareFxSheets.FireflyNear, RareFxSheets.FireflyNear2 };

     private readonly record struct FireflyPath(
        float AltArt, float Cx, float Ax, float Ay, float F1, float F2, float Ph1, float Ph2, float K, float WArt);

    private static void CollectFireflies(float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        float px = vp.Px;
        float wArt = vp.SkyWidth / px;
        for (int i = 0; i < FireflyCount; i++)
        {
            int depth = i < FireflyFarCount ? 0 : (i < FireflyMidEnd ? 1 : 2);
            int sheetIdx = depth == 2 && (i % FireflyBlink2Every == 0) ? 3 : depth;
            string sheetId = FireflySheets[sheetIdx];
            if (metrics(sheetId) is not { } sheet) continue;
            float k = depth == 0 ? FireflyDepthKFar : (depth == 1 ? FireflyDepthKMid : FireflyDepthKNear);

            uint id = (uint)i;
            float band = H(id, 12u);
            float altR = H(id, 2u);
            float altArt = band < FireflyLowBandShare ? FireflyLowMinArt + altR * FireflyLowSpanArt
                : band < FireflyRoofBandShare ? FireflyRoofMinArt + altR * FireflyRoofSpanArt
                : FireflyHighMinArt + altR * FireflyHighSpanArt;
            var path = new FireflyPath(
                AltArt: altArt,
                Cx: H(id, 1u) * wArt,
                Ax: (FireflySwayXMinArt + H(id, 3u) * FireflySwayXSpanArt) * k,
                Ay: (FireflySwayYMinArt + H(id, 4u) * FireflySwayYSpanArt) * k,
                F1: FireflyFreqXMin + H(id, 5u) * FireflyFreqXSpan,
                F2: FireflyFreqYMin + H(id, 6u) * FireflyFreqYSpan,
                Ph1: H(id, 7u) * MathF.Tau,
                Ph2: H(id, 8u) * MathF.Tau,
                K: k,
                WArt: wArt);
            double timeOffset = H(id, 9u) * sheet.Duration * FireflyTimeOffsetLoops;

            var pos = ComputeFireflyPos(path, animTime, vp);
            int frame = sheet.FrameAt(animTime + timeOffset);
            float a = intensity * (depth == 0 ? FireflyAlphaFar : 1f);

                     bool flip = ComputeFireflyPos(path, animTime + FireflyFacingLookAheadSec, vp).X < pos.X;

                     int trail = depth == 0 ? 0 : depth + 1;
            for (int tr = trail; tr >= 1; tr--)
            {
                var tp = ComputeFireflyPos(path, animTime - tr * FireflyTrailStepSec, vp);
                float ta = a * FireflyTrailAlpha * (1f - tr / (trail + 1f));
                RareFxMath.AddIfVisible(spritesOut, vp, sheet, new FxSpriteDraw(sheetId, frame, tp.X, tp.Y, ta, false, flip));
            }
            RareFxMath.AddIfVisible(spritesOut, vp, sheet, new FxSpriteDraw(sheetId, frame, pos.X, pos.Y, a, false, flip));
        }
    }

    private static float H(uint id, uint salt) => FxHash.Unit01(FxHash.WeatherSeed, FireflyHashKey, id, salt);

     private static (float X, float Y) ComputeFireflyPos(in FireflyPath p, double t, in FxViewport vp)
    {
             double x = ((p.Cx - t * FireflyDriftArtPerSec * p.K + p.Ax * Math.Sin(t * p.F1 + p.Ph1)) % p.WArt + p.WArt) % p.WArt;
        double y = p.AltArt + p.Ay * Math.Sin(t * p.F2 + p.Ph2);
        return (vp.WorldOriginX + MathF.Round((float)x) * vp.Px, vp.RailY - MathF.Round((float)y) * vp.Px);
    }

        private const double MeteorCycleSec = 10.0;
    private const float MeteorJitterXFrac = 0.10f;    private const float MeteorJitterYArt = 14f;       private const float MeteorMinXFrac = 0.04f, MeteorMaxXFrac = 1.02f;

     private static readonly (float T0, float XFrac, float AltArt, bool Big)[] MeteorSchedule =
    {
        (0.3f, 0.22f,  74f, false),
        (1.2f, 0.58f, 195f, false),
        (2.1f, 0.84f,  68f, false),
        (3.1f, 0.40f, 230f, true),
        (4.0f, 0.96f, 155f, false),
        (5.0f, 0.70f,  80f, true),
        (6.0f, 0.16f, 180f, false),
        (6.9f, 0.48f,  66f, false),
        (7.9f, 0.90f, 215f, true),
        (8.9f, 0.32f, 140f, false),
    };

    private static void CollectMeteorShower(float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        float w = vp.SkyWidth;
        int cycleIdx = (int)Math.Floor(animTime / MeteorCycleSec);
        var small = metrics(RareFxSheets.MeteorA);
        var big = metrics(RareFxSheets.MeteorB);
        float alpha = MathF.Min(1f, intensity);
             for (int c = -1; c <= 0; c++)
        {
            int ci = cycleIdx + c;
            double local = animTime - ci * MeteorCycleSec;
            for (int i = 0; i < MeteorSchedule.Length; i++)
            {
                var m = MeteorSchedule[i];
                var sheetN = m.Big ? big : small;
                if (sheetN is not { } sheet) continue;
                int frame = sheet.FrameAt(local - m.T0);
                if (frame < 0) continue;
                             float jx = (FxHash.Unit01(FxHash.WeatherSeed, (uint)ci, (uint)i, 3u) - 0.5f) * MeteorJitterXFrac;
                float jy = (FxHash.Unit01(FxHash.WeatherSeed, (uint)ci, (uint)i, 4u) - 0.5f) * MeteorJitterYArt;
                float x = vp.WorldOriginX + w * Math.Clamp(m.XFrac + jx, MeteorMinXFrac, MeteorMaxXFrac);
                float alt = m.AltArt + jy;
                float y = vp.RailY - alt * vp.Px;
                RareFxMath.AddIfVisible(spritesOut, vp, sheet,
                    new FxSpriteDraw(m.Big ? RareFxSheets.MeteorB : RareFxSheets.MeteorA, frame, x, y, alpha, false, false));
            }
        }
    }
}
