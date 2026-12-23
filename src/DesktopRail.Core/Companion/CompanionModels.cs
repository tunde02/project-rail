using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

public sealed record DailyStatsSnapshot
{
    public string DateKey { get; init; } = "";
    public int KeystrokesToday { get; init; }
    public int FocusSessionsCompleted { get; init; }
    public int FocusMinutesToday { get; init; }
    public int StopsToday { get; init; }
    public double DistanceUnitsToday { get; init; }
}

public sealed record LifetimeStatsSnapshot
{
    public long TotalKeystrokes { get; init; }
    public int TotalFocusSessions { get; init; }
    public int TotalFocusMinutes { get; init; }
    public int TotalTodosCompleted { get; init; }
     public int TotalQuestsCompleted { get; init; }
     public int TotalWeatherTunings { get; init; }
}

public sealed record TodoItemSnapshot(string Id, string Text, bool IsCompleted, bool WasEverCompleted, DateTimeOffset CreatedAtUtc);

public sealed record QuestInstanceSnapshot(
    string InstanceId,
    string QuestId,
    string Kind,
    string State,
    int Current,
    int Target,
    double RemainingSeconds,
    double OfferRemainingSeconds)
{
     public const double MaxDurationSeconds = 3600.0;
     public const double MaxOfferSeconds = 1200.0;
     public const int MaxOffered = 3;
}

public sealed record CompanionStateSnapshot
{
    public const string SkyModeFixedTwilight = "fixed_twilight";
     public const string SkyModeGameCycle = "game_cycle";
     public const string SkyModeRealTime = "real_time";
    public const double DefaultGameTimeHours = 18.5;
    public const double TunedWeatherMaxSeconds = 1800.0;

    public string SkyTimeMode { get; init; } = SkyModeGameCycle;
    public bool AutonomousChatterEnabled { get; init; } = true;
    public int FocusWorkMinutes { get; init; } = 25;
    public int FocusBreakMinutes { get; init; } = 5;
    public DailyStatsSnapshot DailyStats { get; init; } = new();
    public List<string> UnlockedTrackIds { get; init; } = new();
    public string? SelectedTrackId { get; init; }
    public List<string> DiscoveredPostcardIds { get; init; } = new();

      public double GameTimeHours { get; init; } = DefaultGameTimeHours;
     public string? TunedWeatherKind { get; init; }
    public double TunedWeatherRemainingSec { get; init; }
    public LifetimeStatsSnapshot LifetimeStats { get; init; } = new();
    public List<TodoItemSnapshot> TodoItems { get; init; } = new();
    public List<QuestInstanceSnapshot> OfferedQuests { get; init; } = new();
    public List<QuestInstanceSnapshot> ActiveQuests { get; init; } = new();
    public double QuestSpawnCooldownSec { get; init; }
    public List<string> UnlockedWeatherModules { get; init; } = new();
     public Dictionary<string, string> UnlockedMilestones { get; init; } = new();
     public List<string> UnseenMilestoneIds { get; init; } = new();
    public List<string> ObservedSightingScriptIds { get; init; } = new();

     public static bool IsCyclingSkyMode(string? mode) =>
        string.Equals(mode, SkyModeGameCycle, StringComparison.OrdinalIgnoreCase)
        || string.Equals(mode, SkyModeRealTime, StringComparison.OrdinalIgnoreCase);
}

public enum FocusTimerState
{
    Idle,
    Focusing,
    Break,
    Paused,
}

public enum FocusTimerEvent
{
    None,
    FocusCompleted,
    BreakCompleted,
}

public static class CompanionGate
{
    public const string FirstEmotionId = "joy";

    public static bool IsUnlocked(StoryEngine? story) =>
        story is not null && story.UnlockedEmotionIds.Contains(FirstEmotionId);
}

public static class AmbientEventBudget
{
    public const double MinIntervalSeconds = 90.0;

    public static bool CanStartAmbient(
        double nowSeconds,
        double lastAmbientSeconds,
        bool isAway,
        bool isInGarage,
        bool isCompactOrMinimized,
        bool isCutsceneActive,
        bool isAnyBubbleOpen)
    {
        if (isAway || isInGarage || isCompactOrMinimized || isCutsceneActive || isAnyBubbleOpen)
            return false;

        return (nowSeconds - lastAmbientSeconds) >= MinIntervalSeconds;
    }
}
