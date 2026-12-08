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

/// <summary>장기 동반자 콘텐츠(A-1·A-2·A-3·B-5·C-6) 직렬화 스냅샷(SaveGameSnapshot v2).</summary>
public sealed record CompanionStateSnapshot
{
    public const string SkyModeFixedTwilight = "fixed_twilight";
    public const string SkyModeRealTime = "real_time";

    public string SkyTimeMode { get; init; } = SkyModeFixedTwilight;
    public bool AutonomousChatterEnabled { get; init; } = true;
    public int FocusWorkMinutes { get; init; } = 25;
    public int FocusBreakMinutes { get; init; } = 5;
    public DailyStatsSnapshot DailyStats { get; init; } = new();
    public List<string> UnlockedTrackIds { get; init; } = new();
    public string? SelectedTrackId { get; init; }
    public List<string> DiscoveredPostcardIds { get; init; } = new();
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
