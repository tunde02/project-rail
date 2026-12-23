namespace DesktopRail.Core.Companion;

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
