using System.Text.Json;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

/// <summary>첫 목격 관찰 대화 한 편(엽서 1장당 1편).</summary>
public sealed record SightingScriptDef(string Id, string PostcardId, string Title, List<DialogueLine> Lines);

/// <summary>sighting_scripts.json 루트.</summary>
public sealed record SightingScriptData(int SchemaVersion, List<SightingScriptDef> Scripts);

/// <summary>
/// 희귀 풍경 첫 목격 관찰 대화 카탈로그(game/data/sighting_scripts.json, COMPANION_V2_TECH 3.4절) 로드·검증.
/// - 엽서 카탈로그의 모든 풍경과 1:1로 짝지어야 하며, 대화는 소녀·과학자 3~5줄이다.
/// - 일지 기록은 새 NarrativeKind 없이 Ambient + SourceId "sighting:{id}"로 남기고,
///   중복 재생은 CompanionStateSnapshot.ObservedSightingScriptIds로만 막는다(1.4절 계약).
/// </summary>
public sealed class SightingScriptCatalog
{
    public const int SupportedSchemaVersion = 1;
    public const int MinLines = 3;
    public const int MaxLines = 5;
    /// <summary>대사 한 줄 상한(일반 바 말풍선 폭 기준, 승객 의뢰와 같다).</summary>
    public const int MaxLineLength = PassengerQuestCatalog.MaxLineLength;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly string[] GirlMoods = { "neutral", "smile" };
    private static readonly string[] ScientistMoods = { "warm", "cynical" };

    private readonly Dictionary<string, SightingScriptDef> _byId;
    private readonly Dictionary<string, SightingScriptDef> _byPostcardId;

    public SightingScriptCatalog(IReadOnlyList<SightingScriptDef> scripts)
    {
        Scripts = scripts ?? Array.Empty<SightingScriptDef>();
        _byId = Scripts.ToDictionary(x => x.Id, StringComparer.Ordinal);
        _byPostcardId = Scripts.ToDictionary(x => x.PostcardId, StringComparer.Ordinal);
    }

    public static SightingScriptCatalog Empty { get; } = new(Array.Empty<SightingScriptDef>());

    public IReadOnlyList<SightingScriptDef> Scripts { get; }

    public SightingScriptDef? FindById(string? id) =>
        id is not null && _byId.TryGetValue(id, out var d) ? d : null;

    public SightingScriptDef? FindByPostcardId(string? postcardId) =>
        postcardId is not null && _byPostcardId.TryGetValue(postcardId, out var d) ? d : null;

    public static SightingScriptCatalog LoadFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Sighting script JSON is empty.");
        SightingScriptData data;
        try
        {
            data = JsonSerializer.Deserialize<SightingScriptData>(json, JsonOptions)
                ?? throw new InvalidDataException("Failed to deserialize sighting script JSON.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"Invalid sighting script JSON: {e.Message}", e);
        }
        Validate(data);
        return new SightingScriptCatalog(data.Scripts.AsReadOnly());
    }

    public static SightingScriptCatalog LoadFromFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Sighting script file not found: {path}", path);
        return LoadFromJson(File.ReadAllText(path));
    }

    public static void Validate(SightingScriptData data)
    {
        if (data is null)
            throw new InvalidDataException("Sighting script data is null.");
        if (data.SchemaVersion != SupportedSchemaVersion)
            throw new InvalidDataException($"Sighting script schemaVersion must be {SupportedSchemaVersion} (got {data.SchemaVersion}).");
        var scripts = data.Scripts ?? new List<SightingScriptDef>();
        if (scripts.Count != PostcardCatalog.All.Length)
            throw new InvalidDataException($"Sighting scripts must cover all {PostcardCatalog.All.Length} postcards (got {scripts.Count}).");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var postcards = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in scripts)
        {
            if (s is null || string.IsNullOrWhiteSpace(s.Id) || !ids.Add(s.Id))
                throw new InvalidDataException("Sighting script has an empty or duplicate id.");
            if (string.IsNullOrWhiteSpace(s.PostcardId) || PostcardCatalog.FindById(s.PostcardId) is null)
                throw new InvalidDataException($"Sighting script '{s.Id}' references unknown postcard '{s.PostcardId}'.");
            if (!postcards.Add(s.PostcardId))
                throw new InvalidDataException($"Sighting script '{s.Id}' duplicates postcard '{s.PostcardId}'.");
            if (string.IsNullOrWhiteSpace(s.Title))
                throw new InvalidDataException($"Sighting script '{s.Id}' title is required.");
            if (s.Lines is null || s.Lines.Count < MinLines || s.Lines.Count > MaxLines)
                throw new InvalidDataException($"Sighting script '{s.Id}' needs {MinLines}~{MaxLines} lines (got {s.Lines?.Count ?? 0}).");
            foreach (var line in s.Lines)
                ValidateLine(s.Id, line);
        }
    }

    private static void ValidateLine(string id, DialogueLine? line)
    {
        if (line is null)
            throw new InvalidDataException($"Sighting script '{id}' has a null line.");
        string[]? moods = line.Speaker switch
        {
            "girl" => GirlMoods,
            "scientist" => ScientistMoods,
            _ => null,
        };
        if (moods is null)
            throw new InvalidDataException($"Sighting script '{id}' speaker must be girl or scientist (got '{line.Speaker}').");
        if (line.Mood is null || Array.IndexOf(moods, line.Mood) < 0)
            throw new InvalidDataException($"Sighting script '{id}' {line.Speaker} mood '{line.Mood}' is not allowed.");
        if (string.IsNullOrWhiteSpace(line.Text))
            throw new InvalidDataException($"Sighting script '{id}' has an empty line.");
        if (line.Text.Length > MaxLineLength)
            throw new InvalidDataException($"Sighting script '{id}' line exceeds {MaxLineLength} chars ({line.Text.Length}).");
        if (PassengerQuestCatalog.ContainsEmoji(line.Text))
            throw new InvalidDataException($"Sighting script '{id}' line must not contain color emoji.");
    }
}
