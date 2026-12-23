using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopRail.Core;

public sealed class LenientEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        LenientEnumParsing.TryRead<T>(ref reader, out var value) ? value : default;

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(LenientEnumParsing.ToCamel(value.ToString()));
}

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
             reader.Skip();
        return false;
    }

    public static string ToCamel(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
