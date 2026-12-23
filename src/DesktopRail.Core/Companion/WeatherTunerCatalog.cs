namespace DesktopRail.Core.Companion;

/// <summary>기상 조율기 모듈 하나(COMPANION_V2_TECH 2.3절 표).</summary>
public sealed record WeatherTunerModule(
    WeatherKind Kind,
    string Id,
    string DisplayName,
    string WeatherName,
    double UnlockGears);

/// <summary>
/// 기상 조율기 모듈 목록과 가동 비용(COMPANION_V2_TECH 2.3절).
/// 1회 해금 톱니는 1레벨 공방 창고 상한(50.4) 이하로 둔다. 초반에는 톱니가, 중후반에는 탱크 80% 연료가 주 소모원이 된다(오너 합의 2026-12-09).
/// 단위 ②가 기존 3종을, 단위 ④가 그림과 함께 신규 3종(40/45/50톱니)을 연다.
/// </summary>
public static class WeatherTunerCatalog
{
    /// <summary>1회 가동 정비 톱니 (×100 정수 스케일).</summary>
    public const double MaintenanceGears = 1_000.0;

    /// <summary>가동 조건이자 즉시 차감 비율(탱크 용량 대비).</summary>
    public const double FuelRatio = 0.80;

    /// <summary>즉시 차감 뒤 남은 연료를 선형으로 태우는 예열 시간(초).</summary>
    public const double WarmupSeconds = 60.0;

    /// <summary>조율한 기상의 지속 시간(초).</summary>
    public const double DurationSeconds = 1800.0;

    public static readonly IReadOnlyList<WeatherTunerModule> All = new WeatherTunerModule[]
    {
        new(WeatherKind.LightRain, "tuner_light_rain", "가랑비 응축 코일", "가랑비", 2_000.0),
        new(WeatherKind.Fireflies, "tuner_fireflies", "반딧불이 유인 등불", "반딧불이", 2_500.0),
        new(WeatherKind.MeteorShower, "tuner_meteor_shower", "별똥별 관측 프리즘", "별똥별", 3_000.0),
        new(WeatherKind.FrostSnow, "tuner_frost_snow", "은빛 서리눈 결정판", "은빛 서리눈", 4_000.0),
        new(WeatherKind.GoldenSteamMist, "tuner_golden_steam_mist", "황금 증기 분사 밸브", "황금 증기 안개", 4_500.0),
        new(WeatherKind.SunshowerSparkle, "tuner_sunshower_sparkle", "여우비 프리즘 거울", "여우비", 5_000.0),
    };

    public static WeatherTunerModule? FindByKind(WeatherKind kind)
    {
        foreach (var m in All)
            if (m.Kind == kind) return m;
        return null;
    }

    public static WeatherTunerModule? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        foreach (var m in All)
            if (string.Equals(m.Id, id, StringComparison.Ordinal)) return m;
        return null;
    }

    /// <summary>저장 문자열(TunedWeatherKind)을 WeatherKind로 읽는다. 모르는 이름·Clear는 false.</summary>
    public static bool TryParseKind(string? text, out WeatherKind kind)
    {
        kind = WeatherKind.Clear;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!Enum.TryParse(text.Trim(), ignoreCase: true, out WeatherKind parsed)) return false;
        // 숫자 문자열("2")은 받지 않는다(저장은 늘 이름).
        if (!Enum.IsDefined(parsed) || parsed == WeatherKind.Clear || char.IsDigit(text.Trim()[0])) return false;
        kind = parsed;
        return true;
    }

    /// <summary>저장용 문자열. 단위 ①의 세이브 견본("fireflies")과 같은 소문자 이름을 쓴다.</summary>
    public static string ToSaveName(WeatherKind kind) => kind.ToString().ToLowerInvariant();
}
