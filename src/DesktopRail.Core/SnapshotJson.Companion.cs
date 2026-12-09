using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

/// <summary>동반자 스냅샷 정규화·v2→v3 이관(COMPANION_V2_TECH 8.2절).</summary>
public static partial class SnapshotJson
{
    private const int MaxIdLength = 64;

    /// <summary>
    /// 동반자 스냅샷을 정규화한다. 반드시 c with { ... } 복사식으로 써서, 앞으로 필드가 늘어도
    /// 여기서 빠뜨린 필드가 기본값으로 초기화되지 않게 한다(8.2절 2항, 교차 검토 #7).
    /// </summary>
    public static CompanionStateSnapshot SanitizeCompanion(CompanionStateSnapshot? c)
    {
        c ??= new CompanionStateSnapshot();

        string skyMode = NormalizeSkyMode(c.SkyTimeMode);

        var unlockedTracks = CleanIdList(c.UnlockedTrackIds, sort: false);

        string? selectedTrack = !string.IsNullOrWhiteSpace(c.SelectedTrackId)
            ? c.SelectedTrackId.Trim()
            : null;
        if (selectedTrack is not null && !unlockedTracks.Contains(selectedTrack, StringComparer.Ordinal))
            selectedTrack = null;

        var ds = c.DailyStats ?? new DailyStatsSnapshot();
        var cleanDaily = ds with
        {
            DateKey = DailyStatsTracker.IsValidDateKey(ds.DateKey) ? ds.DateKey.Trim() : "",
            KeystrokesToday = Math.Max(0, ds.KeystrokesToday),
            FocusSessionsCompleted = Math.Max(0, ds.FocusSessionsCompleted),
            FocusMinutesToday = Math.Max(0, ds.FocusMinutesToday),
            StopsToday = Math.Max(0, ds.StopsToday),
            DistanceUnitsToday = Math.Max(0.0, SanitizeFinite(ds.DistanceUnitsToday, 0.0)),
        };

        var ls = c.LifetimeStats ?? new LifetimeStatsSnapshot();
        var cleanLifetime = ls with
        {
            TotalKeystrokes = Math.Max(0L, ls.TotalKeystrokes),
            TotalFocusSessions = Math.Max(0, ls.TotalFocusSessions),
            TotalFocusMinutes = Math.Max(0, ls.TotalFocusMinutes),
            TotalTodosCompleted = Math.Max(0, ls.TotalTodosCompleted),
            TotalQuestsCompleted = Math.Max(0, ls.TotalQuestsCompleted),
            TotalWeatherTunings = Math.Max(0, ls.TotalWeatherTunings),
        };

        string? tunedKind = string.IsNullOrWhiteSpace(c.TunedWeatherKind) ? null : c.TunedWeatherKind.Trim();
        if (tunedKind is not null && (tunedKind.Length > MaxIdLength || string.Equals(tunedKind, nameof(WeatherKind.Clear), StringComparison.OrdinalIgnoreCase)))
            tunedKind = null;
        double tunedRemaining = tunedKind is null
            ? 0.0
            : Math.Clamp(SanitizeNonNegative(c.TunedWeatherRemainingSec), 0.0, CompanionStateSnapshot.TunedWeatherMaxSeconds);
        if (tunedRemaining <= 0.0) tunedKind = null;

        var milestones = new Dictionary<string, string>(StringComparer.Ordinal);
        if (c.UnlockedMilestones is not null)
        {
            foreach (var (id, date) in c.UnlockedMilestones)
            {
                if (string.IsNullOrWhiteSpace(id) || id.Trim().Length > MaxIdLength) continue;
                if (!DailyStatsTracker.IsValidDateKey(date)) continue;
                milestones[id.Trim()] = date.Trim();
            }
        }
        var unseen = CleanIdList(c.UnseenMilestoneIds, sort: false)
            .Where(milestones.ContainsKey)
            .ToList();

        return c with
        {
            SkyTimeMode = skyMode,
            FocusWorkMinutes = Math.Clamp(c.FocusWorkMinutes, FocusTimer.MinMinutes, FocusTimer.MaxMinutes),
            FocusBreakMinutes = Math.Clamp(c.FocusBreakMinutes, FocusTimer.MinMinutes, FocusTimer.MaxMinutes),
            DailyStats = cleanDaily,
            UnlockedTrackIds = unlockedTracks,
            SelectedTrackId = selectedTrack,
            DiscoveredPostcardIds = CleanIdList(c.DiscoveredPostcardIds, sort: true),
            GameTimeHours = WrapGameHours(c.GameTimeHours),
            TunedWeatherKind = tunedKind,
            TunedWeatherRemainingSec = tunedRemaining,
            LifetimeStats = cleanLifetime,
            TodoItems = TodoMemoStore.SanitizeItems(c.TodoItems),
            OfferedQuests = SanitizeQuests(c.OfferedQuests, isOffered: true),
            ActiveQuests = SanitizeQuests(c.ActiveQuests, isOffered: false),
            QuestSpawnCooldownSec = SanitizeNonNegative(c.QuestSpawnCooldownSec),
            UnlockedWeatherModules = CleanIdList(c.UnlockedWeatherModules, sort: false),
            UnlockedMilestones = milestones,
            UnseenMilestoneIds = unseen,
            ObservedSightingScriptIds = CleanIdList(c.ObservedSightingScriptIds, sort: false),
        };
    }

    /// <summary>
    /// v2 이하 세이브를 처음 읽을 때의 동반자 이관. v2에는 평생 통계가 없으므로 오늘의 통계를 출발점으로 넣는다.
    /// (이미 충족한 마일스톤은 GameSession 복원 시 알림 없이 일괄 부여된다, 7.2절)
    /// </summary>
    internal static CompanionStateSnapshot MigrateCompanionFromV2(CompanionStateSnapshot c)
    {
        var ls = c.LifetimeStats;
        bool isEmpty = ls.TotalKeystrokes == 0 && ls.TotalFocusSessions == 0 && ls.TotalFocusMinutes == 0;
        if (!isEmpty) return c;
        return c with
        {
            LifetimeStats = ls with
            {
                TotalKeystrokes = c.DailyStats.KeystrokesToday,
                TotalFocusSessions = c.DailyStats.FocusSessionsCompleted,
                TotalFocusMinutes = c.DailyStats.FocusMinutesToday,
            },
        };
    }

    /// <summary>
    /// 하늘 모드 정규화(8.2절 3항 + 단위 ② 기본값 변경): 비어 있으면 기본값 game_cycle, 구 real_time·game_cycle은 game_cycle,
    /// fixed_twilight는 그대로, 그 밖의 손상 문자열은 고정 황혼(fixed_twilight)으로 안전하게 떨어뜨린다.
    /// </summary>
    public static string NormalizeSkyMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) return CompanionStateSnapshot.SkyModeGameCycle;
        string trimmed = mode.Trim();
        if (CompanionStateSnapshot.IsCyclingSkyMode(trimmed)) return CompanionStateSnapshot.SkyModeGameCycle;
        return CompanionStateSnapshot.SkyModeFixedTwilight;
    }

    public static double WrapGameHours(double hours)
    {
        if (double.IsNaN(hours) || double.IsInfinity(hours)) return CompanionStateSnapshot.DefaultGameTimeHours;
        double wrapped = hours % 24.0;
        if (wrapped < 0.0) wrapped += 24.0;
        return wrapped >= 24.0 ? 0.0 : wrapped;
    }

    private static List<string> CleanIdList(List<string>? list, bool sort)
    {
        var q = (list ?? new())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Where(x => x.Length <= MaxIdLength)
            .Distinct(StringComparer.Ordinal);
        if (sort) q = q.OrderBy(x => x, StringComparer.Ordinal);
        return q.ToList();
    }

    private static List<QuestInstanceSnapshot> SanitizeQuests(List<QuestInstanceSnapshot>? list, bool isOffered)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<QuestInstanceSnapshot>();
        foreach (var q in list ?? new())
        {
            if (q is null || string.IsNullOrWhiteSpace(q.InstanceId) || string.IsNullOrWhiteSpace(q.QuestId)) continue;
            string instanceId = q.InstanceId.Trim();
            if (!seen.Add(instanceId)) continue;
            int target = Math.Max(1, q.Target);
            result.Add(q with
            {
                InstanceId = instanceId,
                QuestId = q.QuestId.Trim(),
                Kind = q.Kind?.Trim() ?? "",
                State = q.State?.Trim() ?? "",
                Target = target,
                Current = Math.Clamp(q.Current, 0, target),
                RemainingSeconds = Math.Clamp(SanitizeNonNegative(q.RemainingSeconds), 0.0, QuestInstanceSnapshot.MaxDurationSeconds),
                OfferRemainingSeconds = Math.Clamp(SanitizeNonNegative(q.OfferRemainingSeconds), 0.0, QuestInstanceSnapshot.MaxOfferSeconds),
            });
            if (isOffered && result.Count >= QuestInstanceSnapshot.MaxOffered) break;
        }
        return result;
    }
}
