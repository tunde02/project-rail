using System.Collections.Immutable;

namespace DesktopRail.Core.Companion;

public static class SightingFxLayout
{
     public static ImmutableArray<string> FireworkPrewarmSheets { get; } = ImmutableArray.Create(
        RareFxSheets.FireworkMagenta, RareFxSheets.FireworkCyan, RareFxSheets.FireworkRose, RareFxSheets.FireworkPalm);

     public static ImmutableArray<string> EtherFireworkPrewarmSheets { get; } = ImmutableArray.Create(
        RareFxSheets.FireworkEtherA, RareFxSheets.FireworkEtherB);

        public static void Collect(
        PostcardDefinition? sighting,
        double progress,
        in FxViewport vp,
        Func<string, FxSheetMetrics?> metrics,
        List<FxSpriteDraw> spritesOut,
        out FxBounds bounds,
        out FxLayer layer,
        out ImmutableArray<string> prewarmSheets)
    {
        bounds = FxBounds.Empty;
        layer = FxLayer.Foreground;
        prewarmSheets = ImmutableArray<string>.Empty;
        if (sighting is null) return;

        float t = (float)Math.Clamp(progress, 0.0, 1.0);
        double elapsed = Math.Clamp(progress, 0.0, 1.0) * sighting.DurationSeconds;
        switch (sighting.Id)
        {
            case PostcardCatalog.AirshipFleetId:
                bounds = CollectAirshipFleet(t, elapsed, vp, metrics, spritesOut, RareFxSheets.Airship, RareFxSheets.AirshipSmall, escortNearTint: true);
                break;
            case PostcardCatalog.AirshipFleetGoldId:
                bounds = CollectAirshipFleet(t, elapsed, vp, metrics, spritesOut, RareFxSheets.AirshipGold, RareFxSheets.AirshipSmallGold, escortNearTint: false);
                break;
            case PostcardCatalog.SunsetBirdsId:
                bounds = CollectSunsetBirds(t, elapsed, vp, metrics, spritesOut, RareFxSheets.SunsetBird, useNearTint: true);
                break;
            case PostcardCatalog.SunsetBirdsFrostId:
                bounds = CollectSunsetBirds(t, elapsed, vp, metrics, spritesOut, RareFxSheets.SunsetBirdFrost, useNearTint: false);
                break;
            case PostcardCatalog.ClocktowerFireworksId:
                layer = RareFxMath.SkyLayerFor(vp);
                prewarmSheets = FireworkPrewarmSheets;
                bounds = CollectClocktowerFireworks(elapsed, vp, metrics, spritesOut, ether: false);
                break;
            case PostcardCatalog.ClocktowerFireworksEtherId:
                layer = RareFxMath.SkyLayerFor(vp);
                prewarmSheets = EtherFireworkPrewarmSheets;
                bounds = CollectClocktowerFireworks(elapsed, vp, metrics, spritesOut, ether: true);
                break;
            case PostcardCatalog.ExpressPassId:
                bounds = CollectExpressPass(elapsed, sighting.DurationSeconds, vp, metrics, spritesOut,
                    RareFxSheets.ExpressLoco, RareFxSheets.ExpressCoach, useNearTint: true);
                break;
            case PostcardCatalog.ExpressPassMidnightId:
                bounds = CollectExpressPass(elapsed, sighting.DurationSeconds, vp, metrics, spritesOut,
                    RareFxSheets.ExpressLocoMidnight, RareFxSheets.ExpressCoachMidnight, useNearTint: false);
                break;
            case PostcardCatalog.EtherAuroraId:
                layer = RareFxMath.SkyLayerFor(vp);
                bounds = CollectEtherAurora(t, elapsed, vp, metrics, spritesOut);
                break;
        }
    }

     private struct BoundsAccumulator
    {
        private float _minX, _minY, _maxX, _maxY;
        private bool _any;

        public void Add(float left, float top, float right, float bottom)
        {
            if (!_any)
            {
                (_minX, _minY, _maxX, _maxY, _any) = (left, top, right, bottom, true);
                return;
            }
            _minX = MathF.Min(_minX, left);
            _minY = MathF.Min(_minY, top);
            _maxX = MathF.Max(_maxX, right);
            _maxY = MathF.Max(_maxY, bottom);
        }

        public readonly FxBounds ToBounds() => _any
            ? new FxBounds(_minX, _minY, MathF.Max(1f, _maxX - _minX), MathF.Max(1f, _maxY - _minY))
            : FxBounds.Empty;
    }

       private const float AirshipFleetWidthArt = 330f;
    private const float AirshipEnterLeadFrac = 0.30f; 
    private const float AirshipLeadAltArt = 84f;        private const float AirshipBobFreq = 0.9f;          private const float AirshipBobArt = 2.5f;
    private const float AirshipEscortTintAlpha = 0.96f;

     private static readonly (float Dx, float Dy, bool Small, float Phase)[] AirshipFormation =
    {
        (-150f, -34f, true, 1.4f),
        (-176f, 30f, true, 2.8f),
        (0f, 0f, false, 0f),
    };

    private static FxBounds CollectAirshipFleet(float t, double elapsed, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut,
        string leadId, string escortId, bool escortNearTint)
    {
        if (metrics(leadId) is not { } lead) return FxBounds.Empty;
        var escort = metrics(escortId);
        float px = vp.Px;
        float w = vp.SkyWidth;
        float fleetW = AirshipFleetWidthArt * px;
        float leadX = vp.WorldOriginX - fleetW * AirshipEnterLeadFrac + (w + fleetW * (1f + AirshipEnterLeadFrac)) * t;

        var acc = new BoundsAccumulator();
        foreach (var s in AirshipFormation)
        {
            bool useEscort = s.Small && escort is not null;
            var sheet = useEscort ? escort!.Value : lead;
            string sheetId = useEscort ? escortId : leadId;
            float bob = MathF.Round((float)Math.Sin(elapsed * AirshipBobFreq + s.Phase) * AirshipBobArt) * px;
            float x = leadX + s.Dx * px;
            float y = vp.RailY - (AirshipLeadAltArt - s.Dy) * px + bob;
                     bool tint = s.Small && escortNearTint;
            var draw = new FxSpriteDraw(sheetId, sheet.FrameAt(elapsed + s.Phase), x, y,
                tint ? AirshipEscortTintAlpha : 1f, UseNearTint: tint, FlipX: false);
            RareFxMath.AddIfVisible(spritesOut, vp, sheet, draw);
            float left = x - sheet.PivotX * px, top = y - sheet.PivotY * px;
            acc.Add(left, top, left + sheet.FrameW * px, top + sheet.FrameH * px);
        }
        return acc.ToBounds();
    }

       private const uint BirdHashKey = 31u;
    private const int BirdCount = 15;
    private const float BirdFlockWidthArt = 240f;
    private const float BirdEnterFrac = 0.2f;      private const float BirdExitFrac = 1.4f;       private const float BirdAltArt = 76f;
    private const float BirdRankSpacingArt = 26f;
    private const float BirdRankDropArt = 5f;      private const float BirdJitterXArt = 6f;
    private const float BirdDriftFreq = 1.1f, BirdDriftPhaseStep = 0.9f, BirdDriftArt = 2f;

    private static FxBounds CollectSunsetBirds(float t, double elapsed, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut,
        string sheetId, bool useNearTint)
    {
        if (metrics(sheetId) is not { } bird) return FxBounds.Empty;
        float px = vp.Px;
        float w = vp.SkyWidth;
        float flockW = BirdFlockWidthArt * px;
        float leadX = vp.WorldOriginX + w + flockW * BirdEnterFrac - (w + flockW * BirdExitFrac) * t;
        float baseY = vp.RailY - BirdAltArt * px;

        var acc = new BoundsAccumulator();
        for (int i = 0; i < BirdCount; i++)
        {
            int rank = (i + 1) / 2;
            int side = (i % 2 == 0) ? 1 : -1;
            float jitterX = (FxHash.Unit01(FxHash.SightingSeed, BirdHashKey, (uint)i, 1u) - 0.5f) * BirdJitterXArt;
            float bx = leadX + (rank * BirdRankSpacingArt + (i == 0 ? 0f : jitterX)) * px;
            float drift = MathF.Round((float)Math.Sin(elapsed * BirdDriftFreq + i * BirdDriftPhaseStep) * BirdDriftArt);
            float by = baseY + ((i == 0 ? 0f : side * rank * BirdRankDropArt) + drift) * px;
            double phase = FxHash.Unit01(FxHash.SightingSeed, BirdHashKey, (uint)i, 2u) * bird.Duration;
            RareFxMath.AddIfVisible(spritesOut, vp, bird,
                new FxSpriteDraw(sheetId, bird.FrameAt(elapsed + phase), bx, by, 1f, UseNearTint: useNearTint, FlipX: false));
            acc.Add(bx - bird.PivotX * px, by - bird.PivotY * px,
                bx + (bird.FrameW - bird.PivotX) * px, by + (bird.FrameH - bird.PivotY) * px);
        }
        return acc.ToBounds();
    }

         private const double FireworkCycleSec = 20.0;
    private const float FireworkCycleShiftFrac = 0.05f; 
    private const float FireworkMinXFrac = 0.06f, FireworkMaxXFrac = 0.94f;
    private const float FireworkDesignLowArt = 62f, FireworkDesignHighArt = 215f;
    private const float PalmBurstArt = 192f;
     private const float FireworkBoundsBelowArt = 10f, FireworkBoundsAboveArt = 80f;
    private const float FireworkBoundsXFrac = 0.04f, FireworkBoundsWidthFrac = 0.92f;

    private static readonly string[] FireworkShellSheets =
        { RareFxSheets.FireworkMagenta, RareFxSheets.FireworkCyan, RareFxSheets.FireworkRose };

     private static readonly (float T0, float XFrac, float AltArt, int Shell)[] FireworkSchedule =
    {
        (0.2f,  0.18f,  68f, 0),
        (1.6f,  0.74f, 198f, 1),
        (2.9f,  0.46f,  66f, -1),
        (4.4f,  0.88f,  72f, 2),
        (5.6f,  0.30f, 182f, 1),
        (7.0f,  0.62f,  64f, 0),
        (8.5f,  0.08f,  74f, 1),
        (9.6f,  0.12f, 168f, -1),
        (11.0f, 0.36f,  70f, 2),
        (12.6f, 0.80f, 155f, 2),
        (14.0f, 0.70f,  62f, -1),
        (15.2f, 0.52f, 215f, 0),
        (15.7f, 0.24f,  72f, 1),
    };

    private static FxBounds CollectClocktowerFireworks(double elapsed, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut, bool ether)
    {
        float px = vp.Px;
        float w = vp.SkyWidth;
        int cycleIdx = (int)(elapsed / FireworkCycleSec);
        double curSec = elapsed % FireworkCycleSec;
        float cycleShift = ((cycleIdx % 3) - 1) * FireworkCycleShiftFrac;

        for (int i = 0; i < FireworkSchedule.Length; i++)
        {
            var s = FireworkSchedule[i];
            double age = curSec - s.T0;
            if (age < 0.0) continue;            float x = vp.WorldOriginX + w * Math.Clamp(s.XFrac + cycleShift, FireworkMinXFrac, FireworkMaxXFrac);
            bool flip = ((cycleIdx + i) & 1) == 1;
            float alt = s.AltArt;
            if (ether)
            {
                             string etherId = s.Shell < 0 || (i + cycleIdx) % 2 != 0 ? RareFxSheets.FireworkEtherB : RareFxSheets.FireworkEtherA;
                if (metrics(etherId) is not { } etherShell) continue;
                RareFxMath.AddIfVisible(spritesOut, vp, etherShell, new FxSpriteDraw(etherId, etherShell.FrameAt(age),
                    x, vp.RailY - alt * px, 1f, false, flip));
                continue;
            }
            if (s.Shell < 0)
            {
                if (metrics(RareFxSheets.FireworkPalm) is not { } palm) continue;
                                          RareFxMath.AddIfVisible(spritesOut, vp, palm, new FxSpriteDraw(RareFxSheets.FireworkPalm, palm.FrameAt(age),
                    x, vp.RailY - (alt - PalmBurstArt) * px, 1f, false, flip));
                continue;
            }
            string shellId = FireworkShellSheets[(s.Shell + cycleIdx) % FireworkShellSheets.Length];
            if (metrics(shellId) is not { } shell) continue;
            RareFxMath.AddIfVisible(spritesOut, vp, shell, new FxSpriteDraw(shellId, shell.FrameAt(age),
                x, vp.RailY - alt * px, 1f, false, flip));
        }

             float lowAlt = FireworkDesignLowArt - FireworkBoundsBelowArt;
        float highAlt = FireworkDesignHighArt + FireworkBoundsAboveArt;
        return new FxBounds(vp.WorldOriginX + w * FireworkBoundsXFrac, vp.RailY - highAlt * px,
            w * FireworkBoundsWidthFrac, (highAlt - lowAlt) * px);
    }

       private const int ExpressPassCount = 2;
    private const int ExpressCarCount = 5;
      private const float ExpressLocoBodyArt = 95f;
    private const float ExpressCoachArt = 62f;
    private const double ExpressCoachPhaseSec = 0.13;

    private static FxBounds CollectExpressPass(double elapsed, double duration, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut,
        string locoId, string coachId, bool useNearTint)
    {
        if (metrics(locoId) is not { } loco || metrics(coachId) is not { } coach)
            return FxBounds.Empty;
        float px = vp.Px;
        float w = vp.SkyWidth;
        float trainW = (ExpressLocoBodyArt + ExpressCarCount * ExpressCoachArt) * px;
        float lead = loco.PivotX * px;
        double passDuration = duration / ExpressPassCount;
        float passT = passDuration > 0.0 ? (float)((elapsed / passDuration) % 1.0) : 0f;
        float x = vp.WorldOriginX + w + lead - (w + trainW + lead * 2f) * passT;

             for (int car = ExpressCarCount - 1; car >= 0; car--)
        {
            float cx = x + (ExpressLocoBodyArt + car * ExpressCoachArt) * px;
            RareFxMath.AddIfVisible(spritesOut, vp, coach, new FxSpriteDraw(coachId,
                coach.FrameAt(elapsed + car * ExpressCoachPhaseSec), cx, vp.RailY, 1f, UseNearTint: useNearTint, FlipX: false));
        }
        RareFxMath.AddIfVisible(spritesOut, vp, loco, new FxSpriteDraw(locoId,
            loco.FrameAt(elapsed), x, vp.RailY, 1f, UseNearTint: useNearTint, FlipX: false));

        float h = MathF.Max(loco.PivotY, coach.PivotY) * px;
        return new FxBounds(x, vp.RailY - h, trainW, h);
    }

           private const float AuroraFadeFrac = 0.10f;

     private static readonly (float XFrac, float AltArt, float PhaseSec, bool Flip)[] AuroraCurtains =
    {
        (0.24f, 56f, 0.0f, false),
        (0.56f, 64f, 1.7f, true),
        (0.84f, 52f, 3.1f, false),
    };

     public static float AuroraAltArt(float designAltArt, float ceilingArt) => designAltArt;

    private static FxBounds CollectEtherAurora(float t, double elapsed, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        if (metrics(RareFxSheets.EtherAurora) is not { } sheet) return FxBounds.Empty;
        float px = vp.Px;
        float w = vp.SkyWidth;
        float alpha = MathF.Min(1f, MathF.Min(t / AuroraFadeFrac, (1f - t) / AuroraFadeFrac));
        alpha = Math.Clamp(alpha, 0f, 1f);

        var acc = new BoundsAccumulator();
        foreach (var c in AuroraCurtains)
        {
            float x = vp.WorldOriginX + w * c.XFrac;
            float alt = AuroraAltArt(c.AltArt, vp.SkyCeilingArt);
            float y = vp.RailY - MathF.Round(alt) * px;
            if (alpha > 0f)
                RareFxMath.AddIfVisible(spritesOut, vp, sheet, new FxSpriteDraw(RareFxSheets.EtherAurora,
                    sheet.FrameAt(elapsed + c.PhaseSec), x, y, alpha, UseNearTint: false, FlipX: c.Flip));
            float pivotOffsetX = c.Flip ? sheet.FrameW - sheet.PivotX : sheet.PivotX;
            float left = x - pivotOffsetX * px, top = y - sheet.PivotY * px;
            acc.Add(left, top, left + sheet.FrameW * px, top + sheet.FrameH * px);
        }
        return acc.ToBounds();
    }
}
