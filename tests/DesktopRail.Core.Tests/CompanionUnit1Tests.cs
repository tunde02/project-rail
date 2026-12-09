using DesktopRail.Core;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public class CompanionUnit1Tests
{
    [Fact]
    public void FocusTimer_TransitionsThroughFocusBreakAndAutoPausesOnAway()
    {
        var timer = new FocusTimer();
        var t0 = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

        timer.StartFocus(t0, 25, 5);
        Assert.Equal(FocusTimerState.Focusing, timer.State);
        Assert.Equal(TimeSpan.FromMinutes(25), timer.GetRemaining(t0));

        // 10분 경과 후 잠금/절전 진입 → 자동 일시정지 + 남은 15분 보존
        var t10 = t0.AddMinutes(10);
        Assert.Equal(FocusTimerEvent.None, timer.Update(t10, isAwayOrGarage: true));
        Assert.Equal(FocusTimerState.Paused, timer.State);
        Assert.Equal(TimeSpan.FromMinutes(15), timer.GetRemaining(t10.AddHours(2)));

        // 복귀 후 재개 → 15분 뒤 집중 완료 → 자동 휴식 진입
        var tResume = t10.AddHours(2);
        timer.Resume(tResume);
        Assert.Equal(FocusTimerState.Focusing, timer.State);
        Assert.Equal(FocusTimerEvent.None, timer.Update(tResume.AddMinutes(14), isAwayOrGarage: false));
        Assert.Equal(FocusTimerEvent.FocusCompleted, timer.Update(tResume.AddMinutes(15), isAwayOrGarage: false));
        Assert.Equal(FocusTimerState.Break, timer.State);

        // 5분 휴식 완료 → Idle
        Assert.Equal(FocusTimerEvent.BreakCompleted, timer.Update(tResume.AddMinutes(20), isAwayOrGarage: false));
        Assert.Equal(FocusTimerState.Idle, timer.State);
    }

    [Fact]
    public void FocusTimer_ClampsRemainingOnBackwardClockJump()
    {
        var timer = new FocusTimer();
        var t0 = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
        timer.StartFocus(t0, 25, 5);

        // 시스템 시계가 2시간 과거로 이동해도 남은 시간이 25분을 넘지 않아야 한다
        var tPast = t0.AddHours(-2);
        Assert.Equal(FocusTimerEvent.None, timer.Update(tPast, isAwayOrGarage: false));
        Assert.Equal(TimeSpan.FromMinutes(25), timer.GetRemaining(tPast));
    }

    [Fact]
    public void DailyStatsTracker_RollsOverOnDateChangeInEitherDirectionAndRestore()
    {
        var day1 = new DateTimeOffset(2026, 12, 8, 23, 50, 0, TimeSpan.FromHours(9));
        var tracker = new DailyStatsTracker(day1);
        tracker.RecordKeystrokes(350, day1);
        tracker.RecordFocusCompleted(25, day1);
        tracker.RecordStationStop(day1);

        Assert.Equal(350, tracker.KeystrokesToday);
        Assert.Equal(1, tracker.FocusSessionsCompleted);

        // 자정 통과 → 0으로 롤오버
        var day2 = day1.AddMinutes(20);
        Assert.True(tracker.EnsureCurrentDate(day2));
        Assert.Equal(0, tracker.KeystrokesToday);
        Assert.Equal(0, tracker.FocusSessionsCompleted);
        Assert.Equal(0, tracker.StopsToday);

        // 시계가 과거 날짜로 돌아가도 롤오버
        tracker.RecordKeystrokes(120, day2);
        Assert.True(tracker.EnsureCurrentDate(day1));
        Assert.Equal(0, tracker.KeystrokesToday);

        // 다른 날짜 스냅샷 복원 시 0으로 초기화
        var oldSnap = new DailyStatsSnapshot { DateKey = "2020-01-01", KeystrokesToday = 9999 };
        tracker.Restore(oldSnap, day2);
        Assert.Equal(0, tracker.KeystrokesToday);
    }

    [Fact]
    public void AmbientEventBudget_EnforcesIntervalAndBlocksAwayOrBusyStates()
    {
        Assert.False(AmbientEventBudget.CanStartAmbient(100, 50, false, false, false, false, false)); // 50s < 90s
        Assert.True(AmbientEventBudget.CanStartAmbient(200, 100, false, false, false, false, false)); // 100s >= 90s
        Assert.False(AmbientEventBudget.CanStartAmbient(200, 100, isAway: true, false, false, false, false));
        Assert.False(AmbientEventBudget.CanStartAmbient(200, 100, false, isInGarage: true, false, false, false));
        Assert.False(AmbientEventBudget.CanStartAmbient(200, 100, false, false, isCompactOrMinimized: true, false, false));
        Assert.False(AmbientEventBudget.CanStartAmbient(200, 100, false, false, false, isCutsceneActive: true, false));
        Assert.False(AmbientEventBudget.CanStartAmbient(200, 100, false, false, false, false, isAnyBubbleOpen: true));
    }

    [Fact]
    public void SnapshotJson_UpgradesV1ToV2AndSanitizesCorruptCompanion()
    {
        // 1) v1 구 세이브(companion 키 없음) 로드 → v2 기본값으로 정상 복원
        string v1Json = """{ "schemaVersion": 1, "savedAtUtc": "2026-12-01T00:00:00Z" }""";
        var loaded = SnapshotJson.Deserialize(v1Json);
        Assert.Equal(SaveGameSnapshot.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.NotNull(loaded.Companion);
        // 단위 ②: 하늘 기본값은 게임 내 90분 하루(해금 전에는 AtmosphereDirector가 고정 황혼을 돌려준다)
        Assert.Equal(CompanionStateSnapshot.SkyModeGameCycle, loaded.Companion!.SkyTimeMode);
        Assert.Equal(25, loaded.Companion.FocusWorkMinutes);

        // 2) 미래 스키마 차단(v3 도입 뒤에는 v4부터 미래)
        string v4Json = """{ "schemaVersion": 4 }""";
        Assert.Throws<NotSupportedException>(() => SnapshotJson.Deserialize(v4Json));

        // 3) 손상된 Companion 필드 정규화(음수 분·미해금 트랙·중복·깨진 DateKey)
        var dirty = new CompanionStateSnapshot
        {
            SkyTimeMode = "invalid_mode",
            FocusWorkMinutes = -10,
            FocusBreakMinutes = 999,
            UnlockedTrackIds = new() { "bgm_a", " ", "bgm_a" },
            SelectedTrackId = "bgm_not_unlocked",
            DiscoveredPostcardIds = new() { "p2", "p1", "p1" },
            DailyStats = new DailyStatsSnapshot { DateKey = "not-a-date", KeystrokesToday = -50 },
        };
        var clean = SnapshotJson.SanitizeCompanion(dirty);
        Assert.Equal(CompanionStateSnapshot.SkyModeFixedTwilight, clean.SkyTimeMode);
        Assert.Equal(FocusTimer.MinMinutes, clean.FocusWorkMinutes);
        Assert.Equal(FocusTimer.MaxMinutes, clean.FocusBreakMinutes);
        Assert.Single(clean.UnlockedTrackIds);
        Assert.Null(clean.SelectedTrackId);
        Assert.Equal(new[] { "p1", "p2" }, clean.DiscoveredPostcardIds);
        Assert.Equal("", clean.DailyStats.DateKey);
        Assert.Equal(0, clean.DailyStats.KeystrokesToday);
    }

    [Fact]
    public void CompanionGate_ReflectsJoyUnlockState()
    {
        var ch = new StoryChapterData { ChapterId = "ch0", Section = 0, Title = "t" };
        var engine = new StoryEngine(ch);
        Assert.False(CompanionGate.IsUnlocked(engine));

        var sim = new TrainSimulation();
        engine.RestoreSnapshot(new StoryStateSnapshot { UnlockedEmotionIds = new() { "joy" } }, sim);
        Assert.True(CompanionGate.IsUnlocked(engine));
    }
}
