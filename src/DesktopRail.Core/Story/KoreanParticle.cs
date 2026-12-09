using System.Text.RegularExpressions;

namespace DesktopRail.Core.Story;

/// <summary>낱말 끝소리 종류(조사 선택용).</summary>
public enum KoreanEnding
{
    /// <summary>판별할 수 없음(기호·한자·빈 문자열 등). 조사를 "을(를)"처럼 병기한다.</summary>
    Unknown,
    /// <summary>받침 없음.</summary>
    NoFinal,
    /// <summary>ㄹ 받침.</summary>
    Rieul,
    /// <summary>ㄹ 외 받침.</summary>
    Final,
}

/// <summary>
/// 메모 항목 이름 등 사용자 문자열 뒤 한국어 조사 자동 선택(COMPANION_V2_TECH 5.3절).
/// 대사 템플릿의 {task}, {task|은/는} 같은 토큰을 실제 문자열 + 알맞은 조사로 바꾼다.
/// </summary>
public static class KoreanParticle
{
    public const string TaskPlaceholder = "{task}";

    /// <summary>허용 조사 쌍(받침 있을 때 / 없을 때). "이/"는 받침 있을 때만 "이"를 붙인다.</summary>
    public static readonly IReadOnlyList<string> AllowedPairs = new[]
    {
        "은/는", "이/가", "을/를", "과/와", "으로/로", "아/야", "이/",
    };

    private static readonly Regex TokenRegex = new(@"\{task(?:\|([^{}]*))?\}", RegexOptions.CultureInvariant);

    // 뒤에서 건너뛸 문자: 공백, 닫는 괄호, 따옴표, 문장부호
    private const string TrailingSkipChars = ")]}>」』\"'‘’“”.,!?…~·:;-";

    /// <summary>문자열에 {task 토큰이 들어 있는지.</summary>
    public static bool ContainsTaskToken(string? text) =>
        !string.IsNullOrEmpty(text) && text.Contains("{task", StringComparison.Ordinal);

    /// <summary>
    /// 문자열의 {task 토큰이 모두 허용 형식인지 검사한다. 허용 외 토큰이 있으면 그 토큰을 badToken으로 돌려준다.
    /// </summary>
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

    /// <summary>템플릿의 {task}·{task|조사쌍} 토큰을 task와 알맞은 조사로 바꾼다.</summary>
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

    /// <summary>조사 쌍("을/를")에서 끝소리에 맞는 조사를 고른다. 판별 불가면 병기("을(를)").</summary>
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
            // 으로/로: ㄹ 받침 뒤에는 "로"
            KoreanEnding.Rieul => isEuro ? withoutFinal : withFinal,
            KoreanEnding.NoFinal => withoutFinal,
            _ => isEuro ? "(으)로"
                : withoutFinal.Length == 0 ? $"({withFinal})"
                : $"{withFinal}({withoutFinal})",
        };
    }

    /// <summary>문자열 끝소리를 판별한다(5.3절 규칙).</summary>
    public static KoreanEnding InspectEnding(string? text)
    {
        if (string.IsNullOrEmpty(text)) return KoreanEnding.Unknown;

        int end = text.Length - 1;
        while (end >= 0 && (char.IsWhiteSpace(text[end]) || TrailingSkipChars.IndexOf(text[end]) >= 0))
            end--;
        if (end < 0) return KoreanEnding.Unknown;

        char ch = text[end];

        // 한글 음절
        if (ch >= '가' && ch <= '힣')
        {
            int jong = (ch - 0xAC00) % 28;
            return jong == 0 ? KoreanEnding.NoFinal : jong == 8 ? KoreanEnding.Rieul : KoreanEnding.Final;
        }
        // 한글 호환 자모(ㅋㅋ 등): 자음은 이름 끝 받침, 모음은 받침 없음
        if (ch >= 'ㄱ' && ch <= 'ㅎ')
            return ch == 'ㄹ' ? KoreanEnding.Rieul : KoreanEnding.Final;
        if (ch >= 'ㅏ' && ch <= 'ㅣ')
            return KoreanEnding.NoFinal;

        // 숫자: 영·일·삼·육·칠·팔은 받침(일·칠·팔은 ㄹ), 이·사·오·구는 받침 없음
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
        // 끝에 대문자가 2자 이상 연속이면 약어(PPT, API, iOS의 OS)로 보고 알파벳 이름으로 읽는다(#25).
        int upperRun = 0;
        for (int i = token.Length - 1; i >= 0 && char.IsUpper(token[i]); i--) upperRun++;
        // 한 글자 대문자(예: "B")도 이름으로 읽는 편이 자연스럽다(비를, 엘로).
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
