using System.Globalization;

namespace DesktopRail.Core.Companion;

public enum DayPhase
{
    Morning, 
    Day,       Twilight,
    Night, }

public readonly record struct RgbColor(float R, float G, float B)
{
    public static readonly RgbColor White = new(1f, 1f, 1f);

    public float Luminance => 0.2126f * R + 0.7152f * G + 0.0722f * B;

    public static RgbColor Lerp(RgbColor a, RgbColor b, float t)
    {
        float u = Math.Clamp(t, 0f, 1f);
        return new RgbColor(
            a.R + (b.R - a.R) * u,
            a.G + (b.G - a.G) * u,
            a.B + (b.B - a.B) * u);
    }
}

public readonly record struct AtmosphereTint(
    DayPhase Phase,
    RgbColor SkyTop,
    RgbColor SkyLayer,
    RgbColor FarLayer,
    RgbColor MidLayer,
    RgbColor NearLayer,
    float ProceduralSkyBlend,
    RgbColor SkyGradTop,
    RgbColor SkyGradMid,
    RgbColor SkyGradHorizon,
    float StarOpacity,
    bool IsFixedTwilight)
{
    public static readonly AtmosphereTint NeutralTwilight = new(
        Phase: DayPhase.Twilight,
        SkyTop: RgbColor.White,
        SkyLayer: RgbColor.White,
        FarLayer: RgbColor.White,
        MidLayer: RgbColor.White,
        NearLayer: RgbColor.White,
        ProceduralSkyBlend: 0f,
        SkyGradTop: new RgbColor(0.20f, 0.17f, 0.30f),
        SkyGradMid: new RgbColor(0.42f, 0.27f, 0.36f),
        SkyGradHorizon: new RgbColor(0.70f, 0.45f, 0.34f),
        StarOpacity: 0.15f,
        IsFixedTwilight: true);

    public static AtmosphereTint Lerp(AtmosphereTint a, AtmosphereTint b, float t, DayPhase dominantPhase)
    {
        float u = Math.Clamp(t, 0f, 1f);
        return new AtmosphereTint(
            Phase: dominantPhase,
            SkyTop: RgbColor.Lerp(a.SkyTop, b.SkyTop, u),
            SkyLayer: RgbColor.Lerp(a.SkyLayer, b.SkyLayer, u),
            FarLayer: RgbColor.Lerp(a.FarLayer, b.FarLayer, u),
            MidLayer: RgbColor.Lerp(a.MidLayer, b.MidLayer, u),
            NearLayer: RgbColor.Lerp(a.NearLayer, b.NearLayer, u),
            ProceduralSkyBlend: a.ProceduralSkyBlend + (b.ProceduralSkyBlend - a.ProceduralSkyBlend) * u,
            SkyGradTop: RgbColor.Lerp(a.SkyGradTop, b.SkyGradTop, u),
            SkyGradMid: RgbColor.Lerp(a.SkyGradMid, b.SkyGradMid, u),
            SkyGradHorizon: RgbColor.Lerp(a.SkyGradHorizon, b.SkyGradHorizon, u),
            StarOpacity: a.StarOpacity + (b.StarOpacity - a.StarOpacity) * u,
            IsFixedTwilight: false);
    }
}

public static class AtmosphereDirector
{
    public const double TransitionHalfWindowHours = 0.5;

     public const double GameDayRealSeconds = 5400.0;

        public static double AdvanceGameHours(double currentHours, double wallDeltaSeconds) =>
        AdvanceGameHours(currentHours, wallDeltaSeconds, 1.0);

       public static double AdvanceGameHours(double currentHours, double wallDeltaSeconds, double speedScale)
    {
        double start = double.IsNaN(currentHours) || double.IsInfinity(currentHours)
            ? CompanionStateSnapshot.DefaultGameTimeHours
            : currentHours;
        double dt = double.IsNaN(wallDeltaSeconds) || double.IsInfinity(wallDeltaSeconds)
            ? 0.0
            : Math.Clamp(wallDeltaSeconds, 0.0, SessionFrameGuard.MaxRealtimeDeltaSeconds);
        double mul = double.IsNaN(speedScale) || double.IsInfinity(speedScale)
            ? 1.0
            : Math.Clamp(speedScale, 1.0, 100.0);
        double next = start + (dt * mul) / GameDayRealSeconds * 24.0;
        double wrapped = next % 24.0;
        if (wrapped < 0.0) wrapped += 24.0;
        return wrapped >= 24.0 ? 0.0 : wrapped;
    }

    private static readonly AtmosphereTint MorningPreset = new(
        Phase: DayPhase.Morning,
        SkyTop: new RgbColor(0.26f, 0.38f, 0.54f),
        SkyLayer: RgbColor.White,
        FarLayer: new RgbColor(0.94f, 0.96f, 1.00f),
        MidLayer: new RgbColor(0.92f, 0.94f, 0.98f),
        NearLayer: new RgbColor(0.96f, 0.95f, 0.94f),
        ProceduralSkyBlend: 1f,
        SkyGradTop: new RgbColor(0.26f, 0.38f, 0.54f),
        SkyGradMid: new RgbColor(0.45f, 0.55f, 0.65f),
        SkyGradHorizon: new RgbColor(0.74f, 0.62f, 0.52f),
        StarOpacity: 0f,
        IsFixedTwilight: false);

    private static readonly AtmosphereTint DayPreset = new(
        Phase: DayPhase.Day,
        SkyTop: new RgbColor(0.22f, 0.38f, 0.58f),
        SkyLayer: RgbColor.White,
        FarLayer: new RgbColor(0.92f, 0.96f, 1.00f),
        MidLayer: new RgbColor(0.90f, 0.94f, 0.99f),
        NearLayer: new RgbColor(0.95f, 0.96f, 0.98f),
        ProceduralSkyBlend: 1f,
        SkyGradTop: new RgbColor(0.22f, 0.38f, 0.58f),
        SkyGradMid: new RgbColor(0.36f, 0.53f, 0.70f),
        SkyGradHorizon: new RgbColor(0.56f, 0.66f, 0.74f),
        StarOpacity: 0f,
        IsFixedTwilight: false);

    private static readonly AtmosphereTint TwilightPreset = AtmosphereTint.NeutralTwilight with
    {
        IsFixedTwilight = false,
    };

    private static readonly AtmosphereTint NightPreset = new(
        Phase: DayPhase.Night,
        SkyTop: new RgbColor(0.28f, 0.34f, 0.56f),
        SkyLayer: new RgbColor(0.34f, 0.40f, 0.64f),
        FarLayer: new RgbColor(0.48f, 0.54f, 0.76f),
        MidLayer: new RgbColor(0.54f, 0.58f, 0.78f),
        NearLayer: new RgbColor(0.66f, 0.70f, 0.86f),
        ProceduralSkyBlend: 0f,
        SkyGradTop: new RgbColor(0.08f, 0.10f, 0.20f),
        SkyGradMid: new RgbColor(0.13f, 0.16f, 0.28f),
        SkyGradHorizon: new RgbColor(0.20f, 0.22f, 0.34f),
        StarOpacity: 1f,
        IsFixedTwilight: false);

    public static DayPhase ClassifyPhase(int localHour)
    {
        int h = ((localHour % 24) + 24) % 24;
        return h switch
        {
            >= 6 and < 12 => DayPhase.Morning,
            >= 12 and < 18 => DayPhase.Day,
            >= 18 and < 22 => DayPhase.Twilight,
            _ => DayPhase.Night,
        };
    }

    public static AtmosphereTint GetPreset(DayPhase phase) => phase switch
    {
        DayPhase.Morning => MorningPreset,
        DayPhase.Day => DayPreset,
        DayPhase.Twilight => TwilightPreset,
        DayPhase.Night => NightPreset,
        _ => TwilightPreset,
    };

    public static AtmosphereTint Evaluate(string skyTimeMode, double localHours, bool isCompanionUnlocked)
    {
        if (!isCompanionUnlocked
            || !CompanionStateSnapshot.IsCyclingSkyMode(skyTimeMode))
        {
            return AtmosphereTint.NeutralTwilight;
        }

        double h = ((localHours % 24.0) + 24.0) % 24.0;
        DayPhase dominant = ClassifyPhase((int)Math.Floor(h));

             if (TryBlendBoundary(h, 6.0, NightPreset, MorningPreset, dominant, out var blended)) return blended;
        if (TryBlendBoundary(h, 12.0, MorningPreset, DayPreset, dominant, out blended)) return blended;
        if (TryBlendBoundary(h, 18.0, DayPreset, TwilightPreset, dominant, out blended)) return blended;
        if (TryBlendBoundary(h, 22.0, TwilightPreset, NightPreset, dominant, out blended)) return blended;

        return GetPreset(dominant);
    }

     public static bool TryParseDevTime(string? text, out double localHours)
    {
        localHours = 0.0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string trimmed = text.Trim();
        string[] parts = trimmed.Split(':');
        if (parts.Length is < 1 or > 2) return false;
        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hh))
            return false;
        int mm = 0;
        if (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out mm))
            return false;
        if (hh is < 0 or > 23 || mm is < 0 or > 59)
            return false;
        localHours = hh + mm / 60.0;
        return true;
    }

    private static bool TryBlendBoundary(
        double h,
        double boundaryHour,
        AtmosphereTint before,
        AtmosphereTint after,
        DayPhase dominant,
        out AtmosphereTint result)
    {
        double start = boundaryHour - TransitionHalfWindowHours;
        double end = boundaryHour + TransitionHalfWindowHours;
        if (h >= start && h <= end)
        {
            float t = (float)((h - start) / (TransitionHalfWindowHours * 2.0));
            result = AtmosphereTint.Lerp(before, after, t, dominant);
            return true;
        }
        result = default;
        return false;
    }
}
