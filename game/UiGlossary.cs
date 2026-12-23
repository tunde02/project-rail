using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

public sealed class UiGlossary
{
    private const string GlossaryResPath = "res://data/ui_glossary.json";
    private const string FallbackBody = "설명을 불러오지 못했습니다.";

    private readonly Dictionary<string, GlossaryItem> _entries;

    public bool IsLoaded { get; }

    private UiGlossary(Dictionary<string, GlossaryItem> entries, bool isLoaded)
    {
        _entries = entries;
        IsLoaded = isLoaded;
    }

    public static UiGlossary Load()
    {
        try
        {
            string? json = ReadResourceText(GlossaryResPath);
            if (string.IsNullOrWhiteSpace(json))
            {
                GD.PushWarning($"UiGlossary: '{GlossaryResPath}' 파일을 찾지 못했습니다. 단문 폴백으로 동작합니다.");
                return new UiGlossary(new Dictionary<string, GlossaryItem>(StringComparer.Ordinal), isLoaded: false);
            }

            var doc = JsonSerializer.Deserialize<GlossaryDocument>(json, JsonOptions);
            if (doc?.Entries is null || doc.Entries.Count == 0)
            {
                GD.PushWarning($"UiGlossary: '{GlossaryResPath}' 항목이 비어 있습니다. 단문 폴백으로 동작합니다.");
                return new UiGlossary(new Dictionary<string, GlossaryItem>(StringComparer.Ordinal), isLoaded: false);
            }

            var resolved = new Dictionary<string, GlossaryItem>(doc.Entries.Count, StringComparer.Ordinal);
            foreach (var (key, raw) in doc.Entries)
            {
                if (string.IsNullOrWhiteSpace(key) || raw is null) continue;
                resolved[key] = new GlossaryItem(
                    GlossaryTokens.Format(raw.Title ?? key),
                    GlossaryTokens.Format(raw.Tag ?? ""),
                    GlossaryTokens.Format(raw.Body ?? FallbackBody),
                    string.IsNullOrWhiteSpace(raw.Meta) ? null : GlossaryTokens.Format(raw.Meta));
            }

            return new UiGlossary(resolved, isLoaded: true);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"UiGlossary: '{GlossaryResPath}' 로드 실패({ex.Message}). 단문 폴백으로 동작합니다.");
            return new UiGlossary(new Dictionary<string, GlossaryItem>(StringComparer.Ordinal), isLoaded: false);
        }
    }

     public TooltipContent GetTooltip(string key, string? liveLine = null, string? fallbackTitle = null)
    {
        if (_entries.TryGetValue(key, out var item))
            return new TooltipContent(key, item.Title, item.Tag, item.Body, item.Meta, liveLine);

        return new TooltipContent(
            key,
            string.IsNullOrWhiteSpace(fallbackTitle) ? key : fallbackTitle,
            "안내",
            FallbackBody,
            Meta: null,
            LiveLine: liveLine);
    }

    private static string? ReadResourceText(string resPath)
    {
        if (Godot.FileAccess.FileExists(resPath))
        {
            using var file = Godot.FileAccess.Open(resPath, Godot.FileAccess.ModeFlags.Read);
            if (file is not null)
                return file.GetAsText();
        }

        string globalPath = ProjectSettings.GlobalizePath(resPath);
        if (File.Exists(globalPath))
            return File.ReadAllText(globalPath);

        string exeDir = OS.GetExecutablePath().GetBaseDir();
        string fallback = Path.Combine(exeDir, "data", Path.GetFileName(resPath));
        if (File.Exists(fallback))
            return File.ReadAllText(fallback);

        return null;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private sealed record GlossaryItem(string Title, string Tag, string Body, string? Meta);

    private sealed class GlossaryDocument
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = 1;

        [JsonPropertyName("entries")]
        public Dictionary<string, RawEntry>? Entries { get; set; }
    }

    private sealed class RawEntry
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("tag")]
        public string? Tag { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("meta")]
        public string? Meta { get; set; }
    }
}
