using System.Text.RegularExpressions;

namespace DesktopRail.Core.Story;

public enum KoreanEnding
{
     Unknown,
     NoFinal,
     Rieul,
     Final,
}

public static class KoreanParticle
{
    public const string TaskPlaceholder = "{task}";

     public static readonly IReadOnlyList<string> AllowedPairs = new[]
    {
        "은/는", "이/가", "을/를", "과/와", "으로/로", "아/야", "이/",
    };

    private static readonly Regex TokenRegex = new(@"\{task(?:\|([^{}]*))?\}", RegexOptions.CultureInvariant);

     private const string TrailingSkipChars = ")]}>」』\"'‘’“”.,!?…~·:;-";

     public static bool ContainsTaskToken(string? text) =>
        !string.IsNullOrEmpty(text) && text.Contains("{task", StringComparison.Ordinal);

       public static bool ValidateTokens(string? text, out string? badToken)
    {
        badToken = null;
        if (string.IsNullOrEmpty(text)) return true;

        int searchFrom = 0;
        while (true)
        {
            int idx = text.IndexOf("{task", searchFrom, StringComparison.Ordinal);
            if (idx < 0) return true;
            var m = TokenRegex.Match(text, idx);
            if (!m.Success || m.Index != idx)
            {
                int close = text.IndexOf('}', idx);
                badToken = close < 0 ? text[idx..] : text[idx..(close + 1)];
                return false;
            }
            if (m.Groups[1].Success && !AllowedPairs.Contains(m.Groups[1].Value, StringComparer.Ordinal))
            {
                badToken = m.Value;
                return false;
            }
            searchFrom = m.Index + m.Length;
        }
    }

     public static string Render(string template, string task)
    {
        if (string.IsNullOrEmpty(template)) return template ?? "";
        task ??= "";
        var ending = InspectEnding(task);
        return TokenRegex.Replace(template, m =>
        {
            if (!m.Groups[1].Success) return task;
            return task + Choose(m.Groups[1].Value, ending);
        });
    }

     public static string Choose(string pair, KoreanEnding ending)
    {
        int slash = pair.IndexOf('/');
        if (slash < 0) return pair;
        string withFinal = pair[..slash];
        string withoutFinal = pair[(slash + 1)..];
        bool isEuro = withFinal == "으로";

        return ending switch
        {
            KoreanEnding.Final => withFinal,
                     KoreanEnding.Rieul => isEuro ? withoutFinal : withFinal,
            KoreanEnding.NoFinal => withoutFinal,
            _ => isEuro ? "(으)로"
                : withoutFinal.Length == 0 ? $"({withFinal})"
                : $"{withFinal}({withoutFinal})",
        };
    }

     public static KoreanEnding InspectEnding(string? text)
    {
        if (string.IsNullOrEmpty(text)) return KoreanEnding.Unknown;

        int end = text.Length - 1;
        while (end >= 0 && (char.IsWhiteSpace(text[end]) || TrailingSkipChars.IndexOf(text[end]) >= 0))
            end--;
        if (end < 0) return KoreanEnding.Unknown;

        char ch = text[end];

             if (ch >= '가' && ch <= '힣')
        {
            int jong = (ch - 0xAC00) % 28;
            return jong == 0 ? KoreanEnding.NoFinal : jong == 8 ? KoreanEnding.Rieul : KoreanEnding.Final;
        }
             if (ch >= 'ㄱ' && ch <= 'ㅎ')
            return ch == 'ㄹ' ? KoreanEnding.Rieul : KoreanEnding.Final;
        if (ch >= 'ㅏ' && ch <= 'ㅣ')
            return KoreanEnding.NoFinal;

             if (ch >= '0' && ch <= '9')
        {
            return ch switch
            {
                '1' or '7' or '8' => KoreanEnding.Rieul,
                '0' or '3' or '6' => KoreanEnding.Final,
                _ => KoreanEnding.NoFinal,
            };
        }

        if (IsAsciiLetter(ch))
        {
            int start = end;
            while (start > 0 && IsAsciiLetter(text[start - 1])) start--;
            string token = text[start..(end + 1)];
            return InspectLatin(token);
        }

        return KoreanEnding.Unknown;
    }

    private static KoreanEnding InspectLatin(string token)
    {
             int upperRun = 0;
        for (int i = token.Length - 1; i >= 0 && char.IsUpper(token[i]); i--) upperRun++;
             bool isAcronym = upperRun >= 2 || (upperRun == 1 && token.Length == 1);
        char last = token[^1];

        if (isAcronym)
        {
            return char.ToUpperInvariant(last) switch
            {
                'L' or 'R' => KoreanEnding.Rieul,
                'M' or 'N' => KoreanEnding.Final,
                _ => KoreanEnding.NoFinal,
            };
        }

        return char.ToLowerInvariant(last) switch
        {
            'a' or 'e' or 'i' or 'o' or 'u' or 'y' or 'h' or 'r' => KoreanEnding.NoFinal,
            'l' => KoreanEnding.Rieul,
            _ => KoreanEnding.Final,
        };
    }

    private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
}
