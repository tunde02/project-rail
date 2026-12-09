using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

/// <summary>승차권 스탬프(마일스톤) 하나의 정의(game/data/milestones.json, COMPANION_V2_TECH 7.2절).</summary>
public sealed record MilestoneDef
{
    public string Id { get; init; } = "";
    /// <summary>개방 단위: core(①) · weather(②) · quest(③) · variant(④).</summary>
    public string FeatureGate { get; init; } = "";
    public string Title { get; init; } = "";
    /// <summary>스탬프 아래 한 줄 설명(조건 요약).</summary>
    public string Description { get; init; } = "";
    /// <summary>스탬프 상세에 조건 설명 아래 보여 줄 한 줄 소개(선택, 대사 작업 담당 작성).</summary>
    public string StampText { get; init; } = "";
    public string Metric { get; init; } = "";
    public long Threshold { get; init; }
    /// <summary>스탬프를 열었을 때 재생하는 짧은 에피소드 대사(3~6줄, Gemini 작성·Claude 교차 검토).</summary>
    public List<DialogueLine> Episode { get; init; } = new();
    /// <summary>
    /// 「기쁨」 해금 전에 달성했을 때 보여 줄 무표정 말투판(선택, core 게이트만, 3~6줄).
    /// 없으면 해금 전에도 Episode를 쓴다. 저장(UnlockedMilestones)과는 무관한 표시 전용.
    /// </summary>
    public List<DialogueLine>? EpisodeBeforeJoy { get; init; }

    /// <summary>지금 보여 줄 에피소드: 해금 전이고 해금 전 말투판이 있으면 그것, 아니면 기본 에피소드.</summary>
    public IReadOnlyList<DialogueLine> EpisodeFor(bool joyUnlocked) =>
        !joyUnlocked && EpisodeBeforeJoy is { Count: > 0 } ? EpisodeBeforeJoy : Episode;
}

/// <summary>milestones.json 루트.</summary>
public sealed record MilestoneData
{
    public int SchemaVersion { get; init; } = 1;
    public List<MilestoneDef> Milestones { get; init; } = new();
}

/// <summary>마일스톤 판정에 쓰는 진행 수치 묶음.</summary>
public readonly record struct MilestoneProgress(LifetimeStatsSnapshot Lifetime, int PostcardsCollected);

/// <summary>
/// 승차권 스탬프 카탈로그(7.2절). 14종 전체를 정의하되, 아직 구현되지 않은 단위의 featureGate는 닫아 두어
/// 달성 판정에서 빼고 일지에는 잠긴 스탬프로 보여 준다(#5·#18). 단위 ④부터 네 게이트가 모두 열려 14/14를 판정한다.
/// </summary>
public sealed class MilestoneCatalog
{
    public const string GateCore = "core";
    public const string GateWeather = "weather";
    public const string GateQuest = "quest";
    public const string GateVariant = "variant";

    public const string MetricFocusSessions = "focus_sessions";
    public const string MetricKeystrokes = "keystrokes";
    public const string MetricTodosCompleted = "todos_completed";
    public const string MetricWeatherTunings = "weather_tunings";
    public const string MetricQuestsCompleted = "quests_completed";
    public const string MetricPostcardsCollected = "postcards_collected";

    public static readonly IReadOnlySet<string> ValidGates = new HashSet<string>(StringComparer.Ordinal)
    {
        GateCore, GateWeather, GateQuest, GateVariant,
    };

    /// <summary>현재 빌드에서 달성 판정을 여는 단위. 단위 ②~④가 구현될 때 하나씩 추가했다(② 기상 조율기 → weather, ③ 승객 퀘스트 → quest, ④ 풍경 변종 → variant).</summary>
    public static readonly IReadOnlySet<string> OpenFeatureGates = new HashSet<string>(StringComparer.Ordinal)
    {
        GateCore,
        GateWeather,
        GateQuest,
        GateVariant,
    };

    public static readonly IReadOnlySet<string> ValidMetrics = new HashSet<string>(StringComparer.Ordinal)
    {
        MetricFocusSessions, MetricKeystrokes, MetricTodosCompleted,
        MetricWeatherTunings, MetricQuestsCompleted, MetricPostcardsCollected,
    };

    public const int MaxEpisodeLines = 6;
    public const int MinEpisodeBeforeJoyLines = 3;

    /// <summary>해금 전 말투판에 허용하는 화자별 mood(girl은 무표정·미소, scientist는 따뜻함·냉소).</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> EpisodeBeforeJoyMoods =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            ["girl"] = new HashSet<string>(StringComparer.Ordinal) { "neutral", "smile" },
            ["scientist"] = new HashSet<string>(StringComparer.Ordinal) { "warm", "cynical" },
        };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly Dictionary<string, MilestoneDef> _byId;

    public MilestoneCatalog(IReadOnlyList<MilestoneDef> entries)
    {
        Entries = entries ?? Array.Empty<MilestoneDef>();
        _byId = Entries.ToDictionary(x => x.Id, StringComparer.Ordinal);
    }

    public static MilestoneCatalog Empty { get; } = new(Array.Empty<MilestoneDef>());

    public IReadOnlyList<MilestoneDef> Entries { get; }

    public MilestoneDef? FindById(string? id) =>
        id is not null && _byId.TryGetValue(id, out var d) ? d : null;

    public static bool IsGateOpen(MilestoneDef def) => OpenFeatureGates.Contains(def.FeatureGate);

    public static MilestoneCatalog LoadFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Milestone JSON is empty.");
        var data = JsonSerializer.Deserialize<MilestoneData>(json, JsonOptions)
            ?? throw new InvalidDataException("Failed to deserialize milestone JSON.");
        Validate(data);
        return new MilestoneCatalog(data.Milestones.AsReadOnly());
    }

    public static MilestoneCatalog LoadFromFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Milestone file not found: {path}", path);
        return LoadFromJson(File.ReadAllText(path));
    }

    public static void Validate(MilestoneData data)
    {
        if (data.SchemaVersion != 1)
            throw new InvalidDataException($"Unsupported milestone schemaVersion: {data.SchemaVersion}");
        if (data.Milestones is null || data.Milestones.Count == 0)
            throw new InvalidDataException("Milestone catalog must contain at least one entry.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in data.Milestones)
        {
            if (m is null || string.IsNullOrWhiteSpace(m.Id))
                throw new InvalidDataException("Milestone id is required.");
            if (!ids.Add(m.Id))
                throw new InvalidDataException($"Duplicate milestone id: '{m.Id}'.");
            if (!ValidGates.Contains(m.FeatureGate))
                throw new InvalidDataException($"Milestone '{m.Id}' has unknown featureGate '{m.FeatureGate}'.");
            if (!ValidMetrics.Contains(m.Metric))
                throw new InvalidDataException($"Milestone '{m.Id}' has unknown metric '{m.Metric}'.");
            if (m.Threshold <= 0)
                throw new InvalidDataException($"Milestone '{m.Id}' has non-positive threshold.");
            if (string.IsNullOrWhiteSpace(m.Title))
                throw new InvalidDataException($"Milestone '{m.Id}' has no title.");
            if (m.Episode is null || m.Episode.Count == 0 || m.Episode.Count > MaxEpisodeLines)
                throw new InvalidDataException($"Milestone '{m.Id}' episode must have 1~{MaxEpisodeLines} lines.");
            foreach (var line in m.Episode)
            {
                if (line is null || string.IsNullOrWhiteSpace(line.Speaker) || string.IsNullOrWhiteSpace(line.Text))
                    throw new InvalidDataException($"Milestone '{m.Id}' has an empty episode speaker or text.");
            }
            if (m.EpisodeBeforeJoy is not null)
                ValidateEpisodeBeforeJoy(m);
        }
    }

    private static void ValidateEpisodeBeforeJoy(MilestoneDef m)
    {
        var lines = m.EpisodeBeforeJoy!;
        if (m.FeatureGate != GateCore)
            throw new InvalidDataException($"Milestone '{m.Id}' episodeBeforeJoy is only allowed for the core gate.");
        if (lines.Count < MinEpisodeBeforeJoyLines || lines.Count > MaxEpisodeLines)
            throw new InvalidDataException($"Milestone '{m.Id}' episodeBeforeJoy must have {MinEpisodeBeforeJoyLines}~{MaxEpisodeLines} lines.");
        foreach (var line in lines)
        {
            if (line is null || string.IsNullOrWhiteSpace(line.Text))
                throw new InvalidDataException($"Milestone '{m.Id}' has an empty episodeBeforeJoy line.");
            if (!EpisodeBeforeJoyMoods.TryGetValue(line.Speaker ?? "", out var moods))
                throw new InvalidDataException($"Milestone '{m.Id}' episodeBeforeJoy speaker '{line.Speaker}' must be girl or scientist.");
            if (line.Mood is null || !moods.Contains(line.Mood))
                throw new InvalidDataException($"Milestone '{m.Id}' episodeBeforeJoy mood '{line.Mood}' is not allowed for '{line.Speaker}'.");
        }
    }

    public static long MetricValue(string metric, in MilestoneProgress p) => metric switch
    {
        MetricFocusSessions => p.Lifetime.TotalFocusSessions,
        MetricKeystrokes => p.Lifetime.TotalKeystrokes,
        MetricTodosCompleted => p.Lifetime.TotalTodosCompleted,
        MetricWeatherTunings => p.Lifetime.TotalWeatherTunings,
        MetricQuestsCompleted => p.Lifetime.TotalQuestsCompleted,
        MetricPostcardsCollected => p.PostcardsCollected,
        _ => 0,
    };

    /// <summary>개방된 단위 중 아직 받지 않았고 조건을 채운 마일스톤(카탈로그 순서).</summary>
    public List<MilestoneDef> FindNewlySatisfied(in MilestoneProgress progress, IReadOnlyDictionary<string, string> unlocked)
    {
        var result = new List<MilestoneDef>();
        foreach (var m in Entries)
        {
            if (!IsGateOpen(m) || unlocked.ContainsKey(m.Id)) continue;
            if (MetricValue(m.Metric, progress) >= m.Threshold)
                result.Add(m);
        }
        return result;
    }
}
