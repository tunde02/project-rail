using System.Globalization;
using System.Text.RegularExpressions;

namespace DesktopRail.Core;

/// <summary>
/// ui_glossary.json 설명 문구 안의 경제 상수 플레이스홀더({fuelStepPct} 등)를
/// EconomyRules / BuffGauge 단일 원본에서 치환·검증하는 순수 헬퍼(M7·D5).
/// </summary>
public static partial class GlossaryTokens
{
    /// <summary>ui_glossary.json에 반드시 존재해야 하는 필수 설명 키 15종(자원 7 + 구역 4 + 키보드 그룹 4).</summary>
    public static readonly IReadOnlyList<string> RequiredKeys =
    [
        "res_fuel",
        "res_steam",
        "res_distance",
        "res_coins",
        "res_gears",
        "res_memory",
        "res_material",
        "zone_fuel",
        "zone_engine",
        "zone_inn",
        "zone_workshop",
        "key_group_1",
        "key_group_2",
        "key_group_3",
        "key_group_4",
    ];

    private static readonly IReadOnlyDictionary<string, string> TokenValues = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["fuelStepPct"] = FormatNumber(EconomyRules.FuelStep * 100.0),
        ["engineStepPct"] = FormatNumber(EconomyRules.EngineStep * 100.0),
        ["milestoneMult"] = FormatNumber(EconomyRules.MilestoneMultiplier),
        ["restartMinutes"] = FormatNumber(EconomyRules.RestartMinutes),
        ["storeHours"] = FormatNumber(EconomyRules.StoreHours),
        ["loadPerExtraCabinPct"] = FormatNumber(EconomyRules.LoadPerExtraCabin * 100.0),
        ["maxBuffPct"] = FormatNumber(BuffGauge.MaxBonus * 100.0),
    };

    [GeneratedRegex(@"\{([A-Za-z0-9_]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    /// <summary>등록된 경제 상수 토큰을 실제 수치 문자열로 치환한다.</summary>
    public static string Format(string template)
    {
        if (string.IsNullOrEmpty(template))
            return string.Empty;

        return TokenPattern().Replace(template, match =>
        {
            string key = match.Groups[1].Value;
            return TokenValues.TryGetValue(key, out string? value) ? value : match.Value;
        });
    }

    /// <summary>
    /// 템플릿에 미등록 토큰이나 짝이 맞지 않는 중괄호가 없는지 검증한다.
    /// 오류가 없으면 true를 반환하고, 있으면 errors에 사유 목록을 담는다.
    /// </summary>
    public static bool ValidateTemplate(string template, out IReadOnlyList<string> errors)
    {
        var list = new List<string>();
        if (!string.IsNullOrEmpty(template))
        {
            foreach (Match m in TokenPattern().Matches(template))
            {
                string key = m.Groups[1].Value;
                if (!TokenValues.ContainsKey(key))
                    list.Add($"알 수 없는 플레이스홀더: {{{key}}}");
            }

            // 정상 치환 후에도 '{' 또는 '}'가 남아 있으면 문법 오류 또는 미등록 토큰
            string formatted = Format(template);
            if (formatted.Contains('{') || formatted.Contains('}'))
            {
                if (list.Count == 0)
                    list.Add($"치환되지 않은 중괄호가 남아 있습니다: {formatted}");
            }
        }

        errors = list;
        return list.Count == 0;
    }

    private static string FormatNumber(double value)
    {
        double rounded = Math.Round(value);
        if (Math.Abs(value - rounded) < 1e-9)
            return ((long)rounded).ToString(CultureInfo.InvariantCulture);
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
