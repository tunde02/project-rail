using System.Globalization;

namespace DesktopRail.Core.Companion;

/// <summary>
/// 오늘의 타자 수 · 집중 완료 횟수 · 정차 · 운행 거리 추적기(COMPANION_CONTENT_TECH.md 2.2절, 교차 검토 #14).
/// 로컬 날짜(yyyy-MM-dd)가 바뀌면(앞/뒤 방향 무관) 자동으로 0으로 롤오버한다.
/// </summary>
public sealed class DailyStatsTracker
{
    public string DateKey { get; private set; } = "";
    public int KeystrokesToday { get; private set; }
    public int FocusSessionsCompleted { get; private set; }
    public int FocusMinutesToday { get; private set; }
    public int StopsToday { get; private set; }
    public double DistanceUnitsToday { get; private set; }

    public DailyStatsTracker(DateTimeOffset initialUtcNow)
    {
        DateKey = FormatDateKey(initialUtcNow);
    }

    public static string FormatDateKey(DateTimeOffset utcNow) =>
        utcNow.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static bool IsValidDateKey(string? key) =>
        !string.IsNullOrWhiteSpace(key)
        && DateOnly.TryParseExact(key.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>날짜가 바뀌었으면 롤오버하고 true를 반환한다.</summary>
    public bool EnsureCurrentDate(DateTimeOffset utcNow)
    {
        string today = FormatDateKey(utcNow);
        if (string.Equals(DateKey, today, StringComparison.Ordinal))
            return false;

        DateKey = today;
        KeystrokesToday = 0;
        FocusSessionsCompleted = 0;
        FocusMinutesToday = 0;
        StopsToday = 0;
        DistanceUnitsToday = 0.0;
        return true;
    }

    public void RecordKeystrokes(int count, DateTimeOffset utcNow)
    {
        EnsureCurrentDate(utcNow);
        if (count > 0)
            KeystrokesToday = Math.Min(int.MaxValue - 1000, KeystrokesToday + count);
    }

    public void RecordFocusCompleted(int focusMinutes, DateTimeOffset utcNow)
    {
        EnsureCurrentDate(utcNow);
        FocusSessionsCompleted++;
        if (focusMinutes > 0)
            FocusMinutesToday += focusMinutes;
    }

    public void RecordStationStop(DateTimeOffset utcNow)
    {
        EnsureCurrentDate(utcNow);
        StopsToday++;
    }

    public void RecordDistance(double distanceUnits, DateTimeOffset utcNow)
    {
        EnsureCurrentDate(utcNow);
        if (distanceUnits > 0.0 && double.IsFinite(distanceUnits))
            DistanceUnitsToday += distanceUnits;
    }

    public DailyStatsSnapshot ToSnapshot(DateTimeOffset utcNow)
    {
        EnsureCurrentDate(utcNow);
        return new DailyStatsSnapshot
        {
            DateKey = DateKey,
            KeystrokesToday = KeystrokesToday,
            FocusSessionsCompleted = FocusSessionsCompleted,
            FocusMinutesToday = FocusMinutesToday,
            StopsToday = StopsToday,
            DistanceUnitsToday = DistanceUnitsToday,
        };
    }

    public void Restore(DailyStatsSnapshot? snapshot, DateTimeOffset utcNow)
    {
        string today = FormatDateKey(utcNow);
        if (snapshot is null || !string.Equals(snapshot.DateKey, today, StringComparison.Ordinal))
        {
            DateKey = today;
            KeystrokesToday = 0;
            FocusSessionsCompleted = 0;
            FocusMinutesToday = 0;
            StopsToday = 0;
            DistanceUnitsToday = 0.0;
            return;
        }

        DateKey = today;
        KeystrokesToday = Math.Max(0, snapshot.KeystrokesToday);
        FocusSessionsCompleted = Math.Max(0, snapshot.FocusSessionsCompleted);
        FocusMinutesToday = Math.Max(0, snapshot.FocusMinutesToday);
        StopsToday = Math.Max(0, snapshot.StopsToday);
        DistanceUnitsToday = snapshot.DistanceUnitsToday >= 0.0 && double.IsFinite(snapshot.DistanceUnitsToday)
            ? snapshot.DistanceUnitsToday
            : 0.0;
    }
}
