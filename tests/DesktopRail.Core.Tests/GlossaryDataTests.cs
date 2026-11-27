using System.Text.Json;
using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

public class GlossaryDataTests
{
    private static string LoadGlossaryJson()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "ui_glossary.json");
        Assert.True(File.Exists(path), $"ui_glossary.json이 출력 경로에 없습니다: {path}");
        return File.ReadAllText(path);
    }

    [Trait("Category", "Data")]
    [Fact]
    public void UiGlossaryJson_ContainsAllRequiredKeysAndValidPlaceholders()
    {
        string json = LoadGlossaryJson();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        var entries = root.GetProperty("entries");

        foreach (string requiredKey in GlossaryTokens.RequiredKeys)
        {
            Assert.True(entries.TryGetProperty(requiredKey, out var entry), $"필수 설명 키 누락: {requiredKey}");

            string title = entry.GetProperty("title").GetString() ?? "";
            string tag = entry.GetProperty("tag").GetString() ?? "";
            string body = entry.GetProperty("body").GetString() ?? "";
            string meta = entry.GetProperty("meta").GetString() ?? "";

            Assert.False(string.IsNullOrWhiteSpace(title), $"{requiredKey}.title이 비어 있습니다.");
            Assert.False(string.IsNullOrWhiteSpace(tag), $"{requiredKey}.tag가 비어 있습니다.");
            Assert.False(string.IsNullOrWhiteSpace(body), $"{requiredKey}.body가 비어 있습니다.");

            Assert.True(GlossaryTokens.ValidateTemplate(title, out var titleErrors), string.Join("; ", titleErrors));
            Assert.True(GlossaryTokens.ValidateTemplate(tag, out var tagErrors), string.Join("; ", tagErrors));
            Assert.True(GlossaryTokens.ValidateTemplate(body, out var bodyErrors), string.Join("; ", bodyErrors));
            Assert.True(GlossaryTokens.ValidateTemplate(meta, out var metaErrors), string.Join("; ", metaErrors));

            string formattedBody = GlossaryTokens.Format(body);
            string formattedMeta = GlossaryTokens.Format(meta);
            Assert.DoesNotContain('{', formattedBody);
            Assert.DoesNotContain('}', formattedBody);
            Assert.DoesNotContain('{', formattedMeta);
            Assert.DoesNotContain('}', formattedMeta);
        }

        // 대표 치환 결과 확인(EconomyRules 단일 원본 연동 검증)
        string fuelBody = GlossaryTokens.Format(entries.GetProperty("res_fuel").GetProperty("body").GetString()!);
        Assert.Contains($"{EconomyRules.RestartMinutes:0}분치", fuelBody);
        string engineMeta = GlossaryTokens.Format(entries.GetProperty("zone_engine").GetProperty("meta").GetString()!);
        Assert.Contains("+5%", engineMeta);
    }

    [Trait("Category", "Data")]
    [Fact]
    public void GlossaryTokens_UnknownPlaceholder_FailsValidation()
    {
        Assert.False(GlossaryTokens.ValidateTemplate("속도 +{unknownStepPct}% 증가", out var errors));
        Assert.NotEmpty(errors);
        Assert.Contains(errors, e => e.Contains("unknownStepPct"));

        Assert.False(GlossaryTokens.ValidateTemplate("닫히지 않은 {fuelStepPct 토큰", out var unclosedErrors));
        Assert.NotEmpty(unclosedErrors);
    }
}
