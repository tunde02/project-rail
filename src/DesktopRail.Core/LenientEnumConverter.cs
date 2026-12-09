using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopRail.Core;

/// <summary>
/// 세이브 v3에 새로 들어간 열거형 필드 전용 관대한 문자열 변환기(COMPANION_V2_TECH 1.4절 1항 보강).
/// 기본 JsonStringEnumConverter는 모르는 문자열을 만나면 JsonException을 던져 세이브 전체를 손상 격리하므로,
/// 뒤 단위 빌드가 멤버를 늘린 세이브를 앞 단위 빌드가 읽어도 그 필드만 기본값으로 떨어지게 한다.
/// 쓰기는 기존과 같은 camelCase 문자열이다.
/// </summary>
public sealed class LenientEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        LenientEnumParsing.TryRead<T>(ref reader, out var value) ? value : default;

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(LenientEnumParsing.ToCamel(value.ToString()));
}

/// <summary>널 허용 열거형용 관대한 변환기. 모르는 값·null은 null.</summary>
public sealed class LenientNullableEnumConverter<T> : JsonConverter<T?> where T : struct, Enum
{
    public override bool HandleNull => true;

    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        return LenientEnumParsing.TryRead<T>(ref reader, out var value) ? value : null;
    }

    public override void Write(Utf8JsonWriter writer, T? value, JsonSerializerOptions options)
    {
        if (value is { } v) writer.WriteStringValue(LenientEnumParsing.ToCamel(v.ToString()));
        else writer.WriteNullValue();
    }
}

internal static class LenientEnumParsing
{
    public static bool TryRead<T>(ref Utf8JsonReader reader, out T value) where T : struct, Enum
    {
        value = default;
        if (reader.TokenType == JsonTokenType.String)
        {
            string? s = reader.GetString();
            // 숫자 문자열은 정의되지 않은 값이 들어올 수 있어 받지 않는다
            if (!string.IsNullOrWhiteSpace(s) && !char.IsDigit(s.Trim()[0]) && s.Trim()[0] != '-'
                && Enum.TryParse(s.Trim(), ignoreCase: true, out T parsed) && Enum.IsDefined(parsed))
            {
                value = parsed;
                return true;
            }
            return false;
        }
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int n))
        {
            var candidate = (T)Enum.ToObject(typeof(T), n);
            if (Enum.IsDefined(candidate))
            {
                value = candidate;
                return true;
            }
            return false;
        }
        // 객체·배열 등 엉뚱한 토큰은 건너뛰고 기본값
        reader.Skip();
        return false;
    }

    public static string ToCamel(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
