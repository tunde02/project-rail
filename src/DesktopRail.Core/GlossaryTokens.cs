using System.Globalization;
using System.Text.RegularExpressions;

namespace DesktopRail.Core;

public static partial class GlossaryTokens
{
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
