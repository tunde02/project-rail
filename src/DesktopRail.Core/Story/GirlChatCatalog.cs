using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopRail.Core.Story;

/// <summary>
/// 태엽 소녀 일상 대화 카탈로그 로더 및 상황 반응형 선택기(Godot 비의존).
/// 스토리 진행·일지·세이브 스냅샷에 부작용을 주지 않고, 현재 소녀 상태·운행 상태·승무원·시간대에 맞는
/// 짧은 일상 대화를 최근 중복 없이 골라 준다.
/// </summary>
public sealed class GirlChatCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly HashSet<string> ValidMotionTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "running", "docked", "staying", "stalled",
    };

    private static readonly HashSet<string> ValidTimeBandTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "morning", "afternoon", "evening", "late_night",
    };

    public static readonly HashSet<string> ValidAmbientTriggerTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "interval", "keystrokes_1000", "weather_start", "focus_completed",
    };

    private readonly IReadOnlyList<GirlChatEntry> _entries;
    private readonly Queue<string> _recentIds = new();
    private const int MaxRecentMemory = 6;
    private int _sequence;

    public GirlChatCatalog(IReadOnlyList<GirlChatEntry> entries)
    {
        _entries = entries ?? Array.Empty<GirlChatEntry>();
    }

    public static GirlChatCatalog Empty { get; } = new(Array.Empty<GirlChatEntry>());

    public IReadOnlyList<GirlChatEntry> Entries => _entries;

    public static GirlChatCatalog LoadFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Girl chat JSON is empty.");

        var data = JsonSerializer.Deserialize<GirlChatData>(json, JsonOptions)
            ?? throw new InvalidDataException("Failed to deserialize girl chat JSON.");

        Validate(data);
        return new GirlChatCatalog(data.Entries.AsReadOnly());
    }

    public static GirlChatCatalog LoadFromFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Girl chat file not found: {path}", path);
        return LoadFromJson(File.ReadAllText(path));
    }

    public static GirlChatCatalog LoadAmbientFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Ambient chatter JSON is empty.");

        var data = JsonSerializer.Deserialize<GirlChatData>(json, JsonOptions)
            ?? throw new InvalidDataException("Failed to deserialize ambient chatter JSON.");

        Validate(data, isAmbient: true);
        return new GirlChatCatalog(data.Entries.AsReadOnly());
    }

    public static GirlChatCatalog LoadAmbientFromFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Ambient chatter file not found: {path}", path);
        return LoadAmbientFromJson(File.ReadAllText(path));
    }

    public static void Validate(GirlChatData data, bool isAmbient = false)
    {
        if (data.SchemaVersion != 1)
            throw new InvalidDataException($"Unsupported girl chat schemaVersion: {data.SchemaVersion}");
        if (data.Entries is null || data.Entries.Count == 0)
            throw new InvalidDataException("Girl chat catalog must contain at least one entry.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in data.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Id))
                throw new InvalidDataException("Girl chat entry id is required.");
            if (!ids.Add(entry.Id))
                throw new InvalidDataException($"Duplicate girl chat entry id: '{entry.Id}'.");
            if (entry.Lines is null || entry.Lines.Count == 0)
                throw new InvalidDataException($"Girl chat entry '{entry.Id}' has no lines.");
            if (entry.Weight <= 0)
                throw new InvalidDataException($"Girl chat entry '{entry.Id}' has non-positive weight: {entry.Weight}.");

            if (!string.IsNullOrWhiteSpace(entry.Trigger) && !ValidAmbientTriggerTokens.Contains(entry.Trigger))
                throw new InvalidDataException($"Girl chat entry '{entry.Id}' has unknown trigger '{entry.Trigger}'.");

            if (entry.MaxLines.HasValue)
            {
                if (entry.MaxLines.Value is < 1 or > 2)
                    throw new InvalidDataException($"Girl chat entry '{entry.Id}' has invalid maxLines: {entry.MaxLines.Value}.");
                if (entry.Lines.Count > entry.MaxLines.Value)
                    throw new InvalidDataException($"Girl chat entry '{entry.Id}' has {entry.Lines.Count} lines exceeding maxLines={entry.MaxLines.Value}.");
            }

            if (isAmbient)
            {
                if (entry.Lines.Count > 2)
                    throw new InvalidDataException($"Ambient chatter entry '{entry.Id}' has {entry.Lines.Count} lines (max 2).");
                if (string.IsNullOrWhiteSpace(entry.Trigger))
                    throw new InvalidDataException($"Ambient chatter entry '{entry.Id}' must specify a trigger.");
            }

            bool hasCrewSpeaker = false;
            foreach (var line in entry.Lines)
            {
                if (string.IsNullOrWhiteSpace(line.Speaker) || string.IsNullOrWhiteSpace(line.Text))
                    throw new InvalidDataException($"Girl chat entry '{entry.Id}' has an empty speaker or text.");
                if (string.Equals(line.Speaker, "crew", StringComparison.OrdinalIgnoreCase))
                    hasCrewSpeaker = true;
            }
            if (isAmbient && hasCrewSpeaker && (entry.RequiredCrewIds is null || entry.RequiredCrewIds.Count == 0))
                throw new InvalidDataException($"Ambient chatter entry '{entry.Id}' has a crew speaker but no requiredCrewIds.");

            foreach (var m in entry.MotionStates ?? new())
            {
                if (!ValidMotionTokens.Contains(m))
                    throw new InvalidDataException($"Girl chat entry '{entry.Id}' has unknown motionState '{m}'.");
            }
            foreach (var t in entry.TimeBands ?? new())
            {
                if (!ValidTimeBandTokens.Contains(t))
                    throw new InvalidDataException($"Girl chat entry '{entry.Id}' has unknown timeBand '{t}'.");
            }
        }
    }

    public static string MotionStateToken(TrainMotionState state) => state switch
    {
        TrainMotionState.Running => "running",
        TrainMotionState.DockedAtStation => "docked",
        TrainMotionState.StayingAtStation => "staying",
        TrainMotionState.StalledOutOfFuel => "stalled",
        _ => "running",
    };

    public static string TimeBandToken(int localHour)
    {
        int h = ((localHour % 24) + 24) % 24;
        return h switch
        {
            >= 6 and < 12 => "morning",
            >= 12 and < 18 => "afternoon",
            >= 18 and < 22 => "evening",
            _ => "late_night",
        };
    }

    /// <summary>현재 컨텍스트에 맞는 일상 대화 후보 목록을 반환한다.</summary>
    public List<GirlChatEntry> GetMatchingEntries(GirlChatContext ctx) =>
        GetMatchingEntries(ctx, triggerFilter: null, maxAllowedLines: null);

    /// <summary>트리거·최대 줄 수 필터를 포함해 현재 컨텍스트에 맞는 후보 목록을 반환한다.</summary>
    public List<GirlChatEntry> GetMatchingEntries(GirlChatContext ctx, string? triggerFilter, int? maxAllowedLines)
    {
        string motion = MotionStateToken(ctx.MotionState);
        string timeBand = TimeBandToken(ctx.LocalHour);
        var result = new List<GirlChatEntry>();

        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (triggerFilter is not null
                && !string.Equals(e.Trigger ?? "interval", triggerFilter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (maxAllowedLines.HasValue && e.Lines.Count > maxAllowedLines.Value)
                continue;
            if (e.MinSection.HasValue && ctx.Section < e.MinSection.Value) continue;
            if (e.MaxSection.HasValue && ctx.Section > e.MaxSection.Value) continue;

            if (e.GirlStates.Count > 0 && !ContainsIgnoreCase(e.GirlStates, ctx.GirlMoodState))
                continue;
            if (e.MotionStates.Count > 0 && !ContainsIgnoreCase(e.MotionStates, motion))
                continue;
            if (e.TimeBands.Count > 0 && !ContainsIgnoreCase(e.TimeBands, timeBand))
                continue;

            bool flagsOk = true;
            for (int f = 0; f < e.RequiredFlags.Count; f++)
            {
                if (!ctx.Flags.Contains(e.RequiredFlags[f]))
                {
                    flagsOk = false;
                    break;
                }
            }
            if (!flagsOk) continue;

            bool crewOk = true;
            for (int c = 0; c < e.RequiredCrewIds.Count; c++)
            {
                if (!ctx.CrewIds.Contains(e.RequiredCrewIds[c]))
                {
                    crewOk = false;
                    break;
                }
            }
            if (!crewOk) continue;

            result.Add(e);
        }

        return result;
    }

    /// <summary>현재 컨텍스트에 맞는 일상 대화 하나를 최근 중복을 피해 선택한다.</summary>
    public GirlChatEntry? PickNext(GirlChatContext ctx, Random? rng = null) =>
        PickNext(ctx, rng, triggerFilter: null, maxAllowedLines: null);

    /// <summary>트리거·최대 줄 수 필터를 적용해 최근 중복을 피해 대사 하나를 선택한다.</summary>
    public GirlChatEntry? PickNext(GirlChatContext ctx, Random? rng, string? triggerFilter, int? maxAllowedLines)
    {
        var candidates = GetMatchingEntries(ctx, triggerFilter, maxAllowedLines);
        if (candidates.Count == 0)
            return null;

        int recentLimit = Math.Min(MaxRecentMemory, Math.Max(0, candidates.Count - 1));
        var recentSet = recentLimit > 0
            ? new HashSet<string>(_recentIds.TakeLast(recentLimit), StringComparer.Ordinal)
            : null;

        var pool = new List<GirlChatEntry>(candidates.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            if (recentSet is null || !recentSet.Contains(candidates[i].Id))
                pool.Add(candidates[i]);
        }
        if (pool.Count == 0)
            pool = candidates;

        int totalWeight = 0;
        for (int i = 0; i < pool.Count; i++)
            totalWeight += EffectiveWeight(pool[i]);

        var random = rng ?? Random.Shared;
        int roll = random.Next(Math.Max(1, totalWeight));
        int acc = 0;
        GirlChatEntry chosen = pool[^1];
        for (int i = 0; i < pool.Count; i++)
        {
            acc += EffectiveWeight(pool[i]);
            if (roll < acc)
            {
                chosen = pool[i];
                break;
            }
        }

        _recentIds.Enqueue(chosen.Id);
        while (_recentIds.Count > MaxRecentMemory)
            _recentIds.Dequeue();

        return chosen;
    }

    /// <summary>선택된 일상 대화를 말풍선 UI 표시용 NarrativePresentation으로 감싼다.</summary>
    public NarrativePresentation ToPresentation(GirlChatEntry entry, double elapsedSeconds)
    {
        _sequence++;
        return new NarrativePresentation(
            EntryId: $"casual:{entry.Id}#{_sequence}",
            SourceId: entry.Id,
            Kind: NarrativeKind.Bubble,
            DisplayMode: CutsceneDisplayMode.Notification,
            Title: string.IsNullOrWhiteSpace(entry.Title) ? "태엽 소녀와의 대화" : entry.Title,
            Lines: entry.Lines,
            PlayAlertSound: false,
            OccurredAtElapsedSeconds: elapsedSeconds,
            Priority: 0,
            Presentation: DialoguePresentation.Ambient);
    }

    public static int EffectiveWeight(GirlChatEntry e)
    {
        int w = Math.Max(1, e.Weight);
        // 단일 감정 상태 전용 대사·운행 상태·시간대·승무원 조건이 붙은 대사가 공통 대사보다 조금 더 자주 나오도록 보정
        int specificity = 0;
        if (e.GirlStates.Count == 1) specificity++;
        if (e.MotionStates.Count > 0) specificity++;
        if (e.TimeBands.Count > 0) specificity++;
        if (e.RequiredCrewIds.Count > 0) specificity++;
        return w * (1 + specificity);
    }

    private static bool ContainsIgnoreCase(List<string> list, string target)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
