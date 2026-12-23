using System;
using System.Collections.Generic;

namespace DesktopRail.Core.Dev;

public enum DevStartView
{
    Normal,
    Expanded,
    Medium,
    Collapsed,
}

public static class DevStartViewParser
{
    public const string OptionName = "--dev-start-view";
    private const string OptionPrefix = OptionName + "=";

    public static DevStartView Parse(IReadOnlyList<string>? args)
    {
        if (args is null || args.Count == 0)
            return DevStartView.Normal;

        DevStartView result = DevStartView.Normal;
        for (int i = 0; i < args.Count; i++)
        {
            string? arg = args[i];
            if (string.IsNullOrEmpty(arg))
                continue;

            string? raw = null;
            if (arg.StartsWith(OptionPrefix, StringComparison.OrdinalIgnoreCase))
            {
                raw = arg[OptionPrefix.Length..].Trim();
            }
            else if (string.Equals(arg, OptionName, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count)
            {
                string next = args[i + 1]?.Trim() ?? "";
                if (next.Length > 0 && !next.StartsWith("--", StringComparison.Ordinal))
                {
                    raw = next;
                    i++;
                }
            }

            if (string.IsNullOrEmpty(raw))
                continue;

            result = raw.ToLowerInvariant() switch
            {
                "expanded" => DevStartView.Expanded,
                "medium" => DevStartView.Medium,
                "collapsed" or "mini" => DevStartView.Collapsed,
                "normal" or "docked" => DevStartView.Normal,
                _ => DevStartView.Normal,
            };
        }
        return result;
    }
}
