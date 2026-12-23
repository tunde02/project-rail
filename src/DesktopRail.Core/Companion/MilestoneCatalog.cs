using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

public sealed record MilestoneDef
{
    public string Id { get; init; } = "";
     public string FeatureGate { get; init; } = "";
    public string Title { get; init; } = "";
     public string Description { get; init; } = "";
     public string StampText { get; init; } = "";
    public string Metric { get; init; } = "";
    public long Threshold { get; init; }
     public List<DialogueLine> Episode { get; init; } = new();
        public List<DialogueLine>? EpisodeBeforeJoy { get; init; }

     public IReadOnlyList<DialogueLine> EpisodeFor(bool joyUnlocked) =>
        !joyUnlocked && EpisodeBeforeJoy is { Count: > 0 } ? EpisodeBeforeJoy : Episode;
}

public sealed record MilestoneData
{
    public int SchemaVersion { get; init; } = 1;
    public List<MilestoneDef> Milestones { get; init; } = new();
}

public readonly record struct MilestoneProgress(LifetimeStatsSnapshot Lifetime, int PostcardsCollected);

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
