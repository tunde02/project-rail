namespace DesktopRail.Core.Companion;

public sealed record WeatherTunerModule(
    WeatherKind Kind,
    string Id,
    string DisplayName,
    string WeatherName,
    double UnlockGears);

public static class WeatherTunerCatalog
{
     public const double MaintenanceGears = 1_000.0;

     public const double FuelRatio = 0.80;

     public const double WarmupSeconds = 60.0;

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

     public static bool TryParseKind(string? text, out WeatherKind kind)
    {
        kind = WeatherKind.Clear;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!Enum.TryParse(text.Trim(), ignoreCase: true, out WeatherKind parsed)) return false;
             if (!Enum.IsDefined(parsed) || parsed == WeatherKind.Clear || char.IsDigit(text.Trim()[0])) return false;
        kind = parsed;
        return true;
    }

     public static string ToSaveName(WeatherKind kind) => kind.ToString().ToLowerInvariant();
}
