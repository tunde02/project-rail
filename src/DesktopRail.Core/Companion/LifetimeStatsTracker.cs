namespace DesktopRail.Core.Companion;

/// <summary>
/// 평생 누적 동반자 통계의 실행 중 상태(COMPANION_V2_TECH 7.1절). DailyStatsTracker처럼 GameSession이 들고,
/// 저장할 때만 스냅샷으로 만든다(타자처럼 자주 오는 증가마다 레코드를 새로 만들지 않기 위해서).
/// 증가 메서드는 GameSession 진입점에서만 부른다(단일 증가 지점, #18).
/// </summary>
public sealed class LifetimeStatsTracker
{
    public long TotalKeystrokes { get; private set; }
    public int TotalFocusSessions { get; private set; }
    public int TotalFocusMinutes { get; private set; }
    public int TotalTodosCompleted { get; private set; }
    public int TotalQuestsCompleted { get; private set; }
    public int TotalWeatherTunings { get; private set; }

    public void Restore(LifetimeStatsSnapshot? s)
    {
        s ??= new LifetimeStatsSnapshot();
        TotalKeystrokes = Math.Max(0L, s.TotalKeystrokes);
        TotalFocusSessions = Math.Max(0, s.TotalFocusSessions);
        TotalFocusMinutes = Math.Max(0, s.TotalFocusMinutes);
        TotalTodosCompleted = Math.Max(0, s.TotalTodosCompleted);
        TotalQuestsCompleted = Math.Max(0, s.TotalQuestsCompleted);
        TotalWeatherTunings = Math.Max(0, s.TotalWeatherTunings);
    }

    public LifetimeStatsSnapshot ToSnapshot(LifetimeStatsSnapshot? baseline = null) => (baseline ?? new LifetimeStatsSnapshot()) with
    {
        TotalKeystrokes = TotalKeystrokes,
        TotalFocusSessions = TotalFocusSessions,
        TotalFocusMinutes = TotalFocusMinutes,
        TotalTodosCompleted = TotalTodosCompleted,
        TotalQuestsCompleted = TotalQuestsCompleted,
        TotalWeatherTunings = TotalWeatherTunings,
    };

    internal void AddKeystrokes(int count)
    {
        if (count > 0) TotalKeystrokes += count;
    }

    internal void AddFocusSession(int minutes)
    {
        TotalFocusSessions++;
        TotalFocusMinutes += Math.Max(0, minutes);
    }

    internal void AddTodoCompleted() => TotalTodosCompleted++;

    internal void AddWeatherTuning() => TotalWeatherTunings++;

    internal void AddQuestCompleted() => TotalQuestsCompleted++;
}
