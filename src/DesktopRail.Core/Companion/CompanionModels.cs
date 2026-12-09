using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

/// <summary>오늘의 타자·집중·운행 통계 스냅샷(키 문자는 저장하지 않고 물리 카운트만 집계).</summary>
public sealed record DailyStatsSnapshot
{
    public string DateKey { get; init; } = "";
    public int KeystrokesToday { get; init; }
    public int FocusSessionsCompleted { get; init; }
    public int FocusMinutesToday { get; init; }
    public int StopsToday { get; init; }
    public double DistanceUnitsToday { get; init; }
}

/// <summary>
/// 평생 누적 동반자 통계(COMPANION_V2_TECH 7.1절). 정차 수·운행 거리는 TrainSimulation(TotalStops·TotalDistanceUnits)에서
/// 파생하므로 여기에 두지 않는다(출처 중복 방지, 교차 검토 #18). 증가는 GameSession 진입점에서만 한다.
/// </summary>
public sealed record LifetimeStatsSnapshot
{
    public long TotalKeystrokes { get; init; }
    public int TotalFocusSessions { get; init; }
    public int TotalFocusMinutes { get; init; }
    public int TotalTodosCompleted { get; init; }
    /// <summary>단위 ③ 단편 승객 퀘스트 완료 수(단위 ①에서는 필드만 정의).</summary>
    public int TotalQuestsCompleted { get; init; }
    /// <summary>단위 ② 기상 조율 가동 수(단위 ①에서는 필드만 정의).</summary>
    public int TotalWeatherTunings { get; init; }
}

/// <summary>간이 메모 한 항목(COMPANION_V2_TECH 5.1절). WasEverCompleted: 한 번이라도 완료된 적이 있는지(토글 농사 차단, #18).</summary>
public sealed record TodoItemSnapshot(string Id, string Text, bool IsCompleted, bool WasEverCompleted, DateTimeOffset CreatedAtUtc);

/// <summary>단편 승객 퀘스트 인스턴스(COMPANION_V2_TECH 6.2·8.1절). 단위 ①에서는 저장·복원·정규화만 정의한다.</summary>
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
    /// <summary>모든 유형의 수락 기한 상한(설계 6.2절 MaxDuration 20~60분의 위쪽 끝).</summary>
    public const double MaxDurationSeconds = 3600.0;
    /// <summary>제안 대기 상한(설계 6.2절 OfferRemainingSeconds = 1200s).</summary>
    public const double MaxOfferSeconds = 1200.0;
    /// <summary>동시에 제안될 수 있는 최대 건수.</summary>
    public const int MaxOffered = 3;
}

/// <summary>장기 동반자 콘텐츠(A-1·A-2·A-3·B-5·C-6 + v2 단위 ①~④) 직렬화 스냅샷(SaveGameSnapshot v3).</summary>
public sealed record CompanionStateSnapshot
{
    public const string SkyModeFixedTwilight = "fixed_twilight";
    /// <summary>게임 내 90분 하루 순환 모드(D-V2-3). 기본값이라 「기쁨」 해금 즉시 주야 순환이 열린다(해금 전에는 고정 황혼).</summary>
    public const string SkyModeGameCycle = "game_cycle";
    /// <summary>v2 이전 세이브의 순환 모드 문자열. SanitizeCompanion이 SkyModeGameCycle로 바꾼다(8.2절 3항).</summary>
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

    // ── v3 (COMPANION_V2_TECH 8.1절, 단위 ①에서 전체 선행 정의) ──
    /// <summary>게임 내 시각(0~24). 실행 중에는 GameSession.GameTimeHours가 기준이고 저장할 때 여기에 담긴다.</summary>
    public double GameTimeHours { get; init; } = DefaultGameTimeHours;
    /// <summary>단위 ② 플레이어가 조율한 기상 종류 이름(WeatherKind 문자열). 하위 빌드가 모르는 이름도 버리지 않도록 문자열로 둔다.</summary>
    public string? TunedWeatherKind { get; init; }
    public double TunedWeatherRemainingSec { get; init; }
    public LifetimeStatsSnapshot LifetimeStats { get; init; } = new();
    public List<TodoItemSnapshot> TodoItems { get; init; } = new();
    public List<QuestInstanceSnapshot> OfferedQuests { get; init; } = new();
    public List<QuestInstanceSnapshot> ActiveQuests { get; init; } = new();
    public double QuestSpawnCooldownSec { get; init; }
    public List<string> UnlockedWeatherModules { get; init; } = new();
    /// <summary>마일스톤 id → 획득 날짜(yyyy-MM-dd, 현실 달력).</summary>
    public Dictionary<string, string> UnlockedMilestones { get; init; } = new();
    /// <summary>아직 일지 스탬프 뷰에서 확인하지 않은 마일스톤 id(UnlockedMilestones의 부분집합).</summary>
    public List<string> UnseenMilestoneIds { get; init; } = new();
    public List<string> ObservedSightingScriptIds { get; init; } = new();

    /// <summary>하늘 순환 모드(구 real_time 포함)인지.</summary>
    public static bool IsCyclingSkyMode(string? mode) =>
        string.Equals(mode, SkyModeGameCycle, StringComparison.OrdinalIgnoreCase)
        || string.Equals(mode, SkyModeRealTime, StringComparison.OrdinalIgnoreCase);
}

/// <summary>포모도로 집중 주행 상태.</summary>
public enum FocusTimerState
{
    Idle,
    Focusing,
    Break,
    Paused,
}

/// <summary>포모도로 타이머 완료 이벤트 종류.</summary>
public enum FocusTimerEvent
{
    None,
    FocusCompleted,
    BreakCompleted,
}

/// <summary>
/// 장기 동반자 콘텐츠 공통 해금 게이트(COMPANION_CONTENT_TECH.md 1절, 교차 검토 #4).
/// 첫 감정 「기쁨」(id="joy") 해금 여부를 단일 진실 소스로 판정한다.
/// </summary>
public static class CompanionGate
{
    public const string FirstEmotionId = "joy";

    public static bool IsUnlocked(StoryEngine? story) =>
        story is not null && story.UnlockedEmotionIds.Contains(FirstEmotionId);
}

/// <summary>
/// 주변 연출(날씨·자율 잡담·희귀 풍경) 겹침 방지 및 유휴/부재 차단 조정자(교차 검토 #10).
/// </summary>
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
