using System.Globalization;

namespace DesktopRail.Core.Companion;

/// <summary>현실 시각 하늘 4구간(GirlChatCatalog.TimeBandToken 06/12/18/22 경계와 단일화, 교차 검토 #6).</summary>
public enum DayPhase
{
    Morning,  // 06:00 ~ 11:59
    Day,      // 12:00 ~ 17:59
    Twilight, // 18:00 ~ 21:59
    Night,    // 22:00 ~ 05:59
}

/// <summary>Godot 비의존 선형 RGB 색.</summary>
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

/// <summary>
/// 하늘 0층부터 근경(열차·고가교·정류장)까지 일괄 전달하는 대기 조명 틴트(교차 검토 #2).
/// </summary>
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

/// <summary>
/// 4구간 하늘·조명 계산기(COMPANION_CONTENT_TECH.md 2.1절, D-C1).
/// - 경계(06/12/18/22시) ±30분 선형 보간(자정 넘는 Night 구간 포함).
/// - Morning/Day는 하늘 0층을 저휘도 코드 그라데이션으로 교체하고 나머지 층은 15% 이하 중성 보간.
/// - v2 단위 ②(D-V2-3): 현실 시계 연동을 없애고 게임 내 하루(24시간) = 실시간 90분으로 흐른다(16배속).
///   시간대 실시간 길이: 아침·낮 22.5분, 황혼 15분, 밤 30분, 경계 보간 3.75분.
/// </summary>
public static class AtmosphereDirector
{
    public const double TransitionHalfWindowHours = 0.5; // ±30분

    /// <summary>게임 내 하루 24시간이 흐르는 실시간 길이(초). 오너 범위 1~2시간의 가운데(90분).</summary>
    public const double GameDayRealSeconds = 5400.0;

    /// <summary>
    /// 배속 미적용 실경과(wallDeltaSeconds, 0~5초 클램프)만큼 게임 시각을 흘리고 [0, 24)로 감는다.
    /// 부재·차고·해금 전 정지 여부는 호출 쪽(GameSession.AdvanceGameTime)이 판단한다.
    /// </summary>
    public static double AdvanceGameHours(double currentHours, double wallDeltaSeconds) =>
        AdvanceGameHours(currentHours, wallDeltaSeconds, 1.0);

    /// <summary>
    /// 개발 배속(speedScale, 1~100)을 반영해 게임 시각을 흘린다. 실경과를 먼저 0~5초로 클램프한 뒤 배속을 곱한다.
    /// </summary>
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

        // 4개 경계(06:00, 12:00, 18:00, 22:00) 전후 ±30분 선형 보간
        if (TryBlendBoundary(h, 6.0, NightPreset, MorningPreset, dominant, out var blended)) return blended;
        if (TryBlendBoundary(h, 12.0, MorningPreset, DayPreset, dominant, out blended)) return blended;
        if (TryBlendBoundary(h, 18.0, DayPreset, TwilightPreset, dominant, out blended)) return blended;
        if (TryBlendBoundary(h, 22.0, TwilightPreset, NightPreset, dominant, out blended)) return blended;

        return GetPreset(dominant);
    }

    /// <summary>--dev-time=HH:mm 형식 문자열을 로컬 시각(0..24 실수)으로 파싱한다.</summary>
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
