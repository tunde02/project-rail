using DesktopRail.Core;
using DesktopRail.Core.Story;
using DesktopRail.Windows;

namespace DesktopRail.Core.Tests;

public class SessionFrameGuardTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static string StoryCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");

    private static StoryChapterData LoadChapter0() =>
        StoryScriptLoader.LoadFromJson(File.ReadAllText(StoryCh0Path));

    [Fact]
    public void NormalFrame_ClampsRealtimeDeltaAt5Seconds_AndDoesNotTriggerOfflineBelow30Seconds()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        var guard = new SessionFrameGuard(t0);

        // 창 드래그·짧은 멈춤(12초): 벽시계 30초 이하이므로 오프라인 정산 없이 delta만 5초 상한 적용(H1, L-13)
        var outcome = guard.ProcessFrame(session, rawDeltaSeconds: 12.0, speedScale: 1.0, NoBuff, t0.AddSeconds(12));

        Assert.False(outcome.SettledOffline);
        Assert.Equal(5.0, outcome.AppliedRealtimeDelta, 1e-6);
        Assert.Equal(5.0, session.Simulation.ElapsedSeconds, 1e-6);
        Assert.False(session.IsInGarage);
    }

    [Fact]
    public void WallClockGap_Exact30SecondsBoundary_DoesNotTriggerOffline_Over30Does()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        var guard = new SessionFrameGuard(t0);

        // 정확히 30.0초: > 30.0 조건에 해당하지 않으므로 오프라인 미발동 + 5초 상한 실시간 틱
        var exact = guard.ProcessFrame(session, rawDeltaSeconds: 30.0, speedScale: 1.0, NoBuff, t0.AddSeconds(30.0));
        Assert.False(exact.SettledOffline);
        Assert.Equal(5.0, exact.AppliedRealtimeDelta, 1e-6);
        Assert.Equal(5.0, session.Simulation.ElapsedSeconds, 1e-6);

        // 30.001초: > 30.0 초과이므로 오프라인 정산 발동, 실시간 틱 생략
        var over = guard.ProcessFrame(session, rawDeltaSeconds: 30.001, speedScale: 1.0, NoBuff, t0.AddSeconds(60.001));
        Assert.True(over.SettledOffline);
        Assert.True(over.AutoClaimedOffline); // 30.001s < 300s
        Assert.Equal(30.001, over.Settlement.AppliedSeconds, 1e-6);
        Assert.Equal(0.0, over.AppliedRealtimeDelta, 1e-6);
        Assert.Equal(5.0, session.Simulation.ElapsedSeconds, 1e-6);
    }

    [Fact]
    public void WallClockGapOver30Seconds_SettlesOfflineWithoutRealtimeDoubleTick()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        var guard = new SessionFrameGuard(t0);

        // OS 이벤트 없이(_listener == null 가정) 10분(600초) 벽시계 공백 + 거대한 rawDelta(600초)
        var outcome = guard.ProcessFrame(session, rawDeltaSeconds: 600.0, speedScale: 1.0, NoBuff, t0.AddSeconds(600));

        Assert.True(outcome.SettledOffline);
        Assert.False(outcome.AutoClaimedOffline); // 600초 >= 300초(5분) → 비모달 수령 배지 대기
        Assert.Equal(600.0, outcome.Settlement.AppliedSeconds, 1e-6);
        Assert.Equal(0.0, outcome.AppliedRealtimeDelta, 1e-6);
        Assert.Equal(0.0, session.Simulation.ElapsedSeconds, 1e-6); // 실시간 이중 정산 차단(H1)
        Assert.True(session.Simulation.HasPendingOfflineRewards);
        Assert.False(session.IsInGarage);
    }

    [Fact]
    public void ShortWallClockOfflineBelow5Minutes_AutoClaimsSilently()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        var guard = new SessionFrameGuard(t0);

        double gearsBefore = session.Simulation.Gears;
        var outcome = guard.ProcessFrame(session, rawDeltaSeconds: 120.0, speedScale: 1.0, NoBuff, t0.AddSeconds(120));

        Assert.True(outcome.SettledOffline);
        Assert.True(outcome.AutoClaimedOffline);
        Assert.False(session.Simulation.HasPendingOfflineRewards);
        Assert.True(session.Simulation.Gears > gearsBefore);
    }

    [Fact]
    public void NonFiniteOrNegativeDeltaAndSpeedScale_AreSafelyIgnored()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        var guard = new SessionFrameGuard(t0);

        var cases = new (double RawDelta, double SpeedScale)[]
        {
            (double.NaN, 1.0),
            (double.PositiveInfinity, 1.0),
            (double.NegativeInfinity, 1.0),
            (-5.0, 1.0),
            (1.0, -2.0),
            (1.0, double.NaN),
            (1.0, double.PositiveInfinity),
        };

        var now = t0;
        foreach (var (rawDelta, speedScale) in cases)
        {
            now = now.AddSeconds(1);
            var outcome = guard.ProcessFrame(session, rawDelta, speedScale, NoBuff, now);
            Assert.False(outcome.SettledOffline);
            Assert.Equal(0.0, outcome.AppliedRealtimeDelta, 1e-6);
        }

        Assert.Equal(0.0, session.Simulation.ElapsedSeconds, 1e-6);
        Assert.False(session.IsInGarage);
    }

    [Fact]
    public void ClockRolledBackwards_DoesNotTriggerOfflineOrCorruptState()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        var guard = new SessionFrameGuard(t0);

        // 시스템 시계가 5분 뒤로 돌아간 경우: 오프라인 미발동, 크래시 없이 정상 1초 틱 진행
        var past = t0.AddMinutes(-5);
        var outcome = guard.ProcessFrame(session, rawDeltaSeconds: 1.0, speedScale: 1.0, NoBuff, past);

        Assert.False(outcome.SettledOffline);
        Assert.False(session.IsInGarage);
        Assert.Equal(1.0, outcome.AppliedRealtimeDelta, 1e-6);
        Assert.Equal(1.0, session.Simulation.ElapsedSeconds, 1e-6);
        Assert.Equal(past, guard.LastFrameUtc);
    }

    [Fact]
    public void SessionLockWithFrameFreeze_KeepsRealtimeUnder60Min_AndSettlesOnlyOverflowOnUnlock()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        var guard = new SessionFrameGuard(t0);

        // 잠금 시작(t0+1s): IsAway = true, 60분 미만은 차고 진입 없이 실시간 진행
        guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(1), new[] { DesktopSystemEvent.SessionLocked });
        Assert.True(session.IsAway);
        Assert.True(guard.IsSessionLocked);
        Assert.False(session.IsInGarage);
        Assert.Equal(1.0, session.Simulation.ElapsedSeconds, 1e-6);

        // DWM/vsync 멈춤으로 59분(3540초) 시점에 프레임이 깨어난 경우(M-B):
        // 잠금 60분 이내(t0+1s ~ t0+59m = 3539초)는 오프라인이 아니라 실시간(IsAway) 보정한다.
        var at59Min = guard.ProcessFrame(session, 3539.0, 1.0, NoBuff, t0.AddMinutes(59));
        Assert.False(at59Min.SettledOffline);
        Assert.True(session.IsAway);
        Assert.False(session.IsInGarage);
        Assert.Equal(3539.0, at59Min.AppliedRealtimeDelta, 1e-6);
        Assert.Equal(59 * 60.0, session.Simulation.ElapsedSeconds, 1e-6);

        // 75분 시점 잠금 해제: 59m~60m(61초 중 60분 경계 = t0+1s+3600s = t0+60m1s → 61초) 실시간 보정 후,
        // 60분 경계 이후(t0+60m1s ~ t0+75m = 899초)만 오프라인(50%)으로 정확히 1회 정산!
        var unlockOutcome = guard.ProcessFrame(
            session,
            rawDeltaSeconds: 1.0,
            speedScale: 1.0,
            NoBuff,
            t0.AddMinutes(75),
            new[] { DesktopSystemEvent.SessionUnlocked });

        Assert.False(session.IsAway);
        Assert.False(guard.IsSessionLocked);
        Assert.False(session.IsInGarage);
        Assert.True(unlockOutcome.SettledOffline);
        Assert.Equal(61.0, unlockOutcome.AppliedRealtimeDelta, 1e-6); // 59m00s → 60m01s
        Assert.Equal(3601.0, session.Simulation.ElapsedSeconds, 1e-6); // 잠금 전 1s + 잠금 유예 3600s
        Assert.Equal(899.0, unlockOutcome.Settlement.AppliedSeconds, 1e-6); // 60m01s → 75m00s
    }

    [Fact]
    public void LockUnder60MinWithFrameFreeze_CatchesUpRealtimeAndSkipsOffline()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        var guard = new SessionFrameGuard(t0);

        guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0, new[] { DesktopSystemEvent.SessionLocked });
        Assert.True(session.IsAway);

        // 30분 잠금 중 DWM 멈춤 후 바로 잠금 해제: 60분 이내이므로 오프라인 정산 없이 30분 실시간 보정(IsAway)
        var unlocked = guard.ProcessFrame(
            session,
            rawDeltaSeconds: 1800.0,
            speedScale: 1.0,
            NoBuff,
            t0.AddMinutes(30),
            new[] { DesktopSystemEvent.SessionUnlocked });

        Assert.False(session.IsAway);
        Assert.False(session.IsInGarage);
        Assert.False(unlocked.SettledOffline);
        Assert.Equal(1800.0, unlocked.AppliedRealtimeDelta, 1e-6);
        Assert.Equal(1801.0, session.Simulation.ElapsedSeconds, 1e-6);
        Assert.False(session.Simulation.HasPendingOfflineRewards);
    }

    [Fact]
    public void AwakeLockPast60Minutes_StaysRealtimeAt3590s_EntersGarageAt3600s_AndSettlesRemainingOnUnlock()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        var guard = new SessionFrameGuard(t0);

        // 10초 간격으로 깨어 있는 잠금 60분 시뮬레이션(벽시계 30초 미만 유지)
        var now = t0;
        guard.ProcessFrame(session, 1.0, 1.0, NoBuff, now, new[] { DesktopSystemEvent.SessionLocked });

        // 3590초(59분 50초)까지는 아직 차고 미진입 & ElapsedSeconds 계속 증가(M-E 경계 단언)
        for (int i = 1; i <= 359; i++)
        {
            now = now.AddSeconds(10);
            var step = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, now);
            Assert.False(session.IsInGarage);
            Assert.Equal(1.0, step.AppliedRealtimeDelta, 1e-6);
        }
        Assert.Equal(360.0, session.Simulation.ElapsedSeconds, 1e-6);

        // 정확히 3600초(60분) 도달 프레임에 차고 진입 & 실시간 Tick 중단
        now = now.AddSeconds(10);
        var at60Min = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, now);
        Assert.True(session.IsInGarage);
        Assert.Equal(0.0, at60Min.AppliedRealtimeDelta, 1e-6);
        double elapsedAtGarage = session.Simulation.ElapsedSeconds;
        Assert.Equal(360.0, elapsedAtGarage, 1e-6);

        // 차고 진입 후 추가 10분 동안은 실시간 Tick이 멈춰 있어야 함
        for (int i = 0; i < 60; i++)
        {
            now = now.AddSeconds(10);
            var step = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, now);
            Assert.Equal(0.0, step.AppliedRealtimeDelta, 1e-6);
        }
        Assert.Equal(elapsedAtGarage, session.Simulation.ElapsedSeconds, 1e-6);

        // 잠금 해제 시 60분 이후 10분 1초(601초)만 오프라인 정산
        now = now.AddSeconds(1);
        var unlocked = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, now, new[] { DesktopSystemEvent.SessionUnlocked });
        Assert.True(unlocked.SettledOffline);
        Assert.Equal(601.0, unlocked.Settlement.AppliedSeconds, 1e-6);
        Assert.False(session.IsInGarage);
    }

    [Fact]
    public void PowerSuspendWithoutResume_RecoversViaSafetyNetAfterNormalFrames()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        var guard = new SessionFrameGuard(t0);

        // PowerSuspend만 수신하고 PowerResume/30초 공백이 오지 않는 상황(M-A)
        var s0 = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(1), new[] { DesktopSystemEvent.PowerSuspend });
        Assert.True(session.IsInGarage);
        Assert.False(s0.SettledOffline);
        Assert.Equal(0.0, s0.AppliedRealtimeDelta, 1e-6);

        // 1번째 정상 프레임: 일시적 지연/다음 프레임 Resume 대기 중
        var s1 = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(2));
        Assert.True(session.IsInGarage);
        Assert.False(s1.SettledOffline);

        // 2번째 연속 정상 프레임(SuspendSafetyResumeFrames): 안전망 발동으로 차고 해제·정산
        var s2 = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(3));
        Assert.False(session.IsInGarage);
        Assert.True(s2.SettledOffline);
        Assert.True(s2.AutoClaimedOffline);
        Assert.Equal(2.0, s2.Settlement.AppliedSeconds, 1e-6);

        // 다음 프레임부터 실시간 주행 정상 재개
        var s3 = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(4));
        Assert.False(s3.SettledOffline);
        Assert.Equal(1.0, s3.AppliedRealtimeDelta, 1e-6);
        Assert.Equal(1.0, session.Simulation.ElapsedSeconds, 1e-6);
    }

    [Fact]
    public void PowerResumeWhileLocked_DefersSettlementUntilSessionUnlock()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        var guard = new SessionFrameGuard(t0);

        // 잠금 + 절전 진입
        guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(1),
            new[] { DesktopSystemEvent.SessionLocked, DesktopSystemEvent.PowerSuspend });
        Assert.True(session.IsInGarage);
        Assert.True(guard.IsSessionLocked);

        // 10분 절전 후 로그인 화면에서 PowerResume만 수신(잠금 유지): 정산 보류·차고 유지(L-A, M-E)
        var resumedLocked = guard.ProcessFrame(session, 600.0, 1.0, NoBuff, t0.AddSeconds(601),
            new[] { DesktopSystemEvent.PowerResume });
        Assert.False(resumedLocked.SettledOffline);
        Assert.True(session.IsInGarage);
        Assert.Equal(0.0, resumedLocked.AppliedRealtimeDelta, 1e-6);

        // 5분 더 로그인 화면 대기 후 잠금 해제 → 총 15분(900초) 1회 합산 정산
        var unlocked = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(901),
            new[] { DesktopSystemEvent.SessionUnlocked });
        Assert.True(unlocked.SettledOffline);
        Assert.False(session.IsInGarage);
        Assert.Equal(900.0, unlocked.Settlement.AppliedSeconds, 1e-6);
        Assert.Equal(0.0, unlocked.AppliedRealtimeDelta, 1e-6);
    }

    [Fact]
    public void PowerSuspendResumeAndUnlockInSameFrame_SettlesExactlyOnce()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        var guard = new SessionFrameGuard(t0);

        guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(1),
            new[] { DesktopSystemEvent.SessionLocked, DesktopSystemEvent.PowerSuspend });
        Assert.True(session.IsInGarage);

        // 20분 절전 후 복귀 + 잠금 해제가 같은 프레임에 들어와도 정산은 1회(1200초)만 실행
        var outcome = guard.ProcessFrame(
            session,
            rawDeltaSeconds: 1200.0,
            speedScale: 1.0,
            NoBuff,
            t0.AddSeconds(1201),
            new[] { DesktopSystemEvent.PowerResume, DesktopSystemEvent.SessionUnlocked });

        Assert.True(outcome.SettledOffline);
        Assert.Equal(1200.0, outcome.Settlement.AppliedSeconds, 1e-6);
        Assert.Equal(1200.0, session.Simulation.PendingOfflineSeconds, 1e-6);
        Assert.False(session.IsInGarage);
    }

    [Fact]
    public void SessionEnding_KeepsGarageAcrossSubsequentFrames_AndRecoversIfCancelled()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadChapter0());
        session.Start();
        var guard = new SessionFrameGuard(t0);

        // WM_QUERYENDSESSION → SessionEnding: 차고 진입, 실시간 틱 생략
        var ending = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(1),
            new[] { DesktopSystemEvent.SessionEnding });
        Assert.True(ending.SessionEndingRequested);
        Assert.True(guard.IsSessionEndingPending);
        Assert.True(session.IsInGarage);
        Assert.Equal(0.0, ending.AppliedRealtimeDelta, 1e-6);

        // 종료 대기 중 후속 프레임이 와도 안전망이 차고를 풀지 않아야 함(M-C, M-E)
        for (int i = 2; i <= 5; i++)
        {
            var waitFrame = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(i));
            Assert.False(waitFrame.SettledOffline);
            Assert.True(session.IsInGarage);
            Assert.True(guard.IsSessionEndingPending);
            Assert.Equal(0.0, waitFrame.AppliedRealtimeDelta, 1e-6);
        }

        // 다른 앱이 종료를 취소해 WM_ENDSESSION(wParam=FALSE) 수신 → 차고 해제·정산 복귀
        var cancelled = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(6),
            new[] { DesktopSystemEvent.SessionEndingCancelled });
        Assert.False(cancelled.SessionEndingRequested);
        Assert.False(guard.IsSessionEndingPending);
        Assert.False(session.IsInGarage);
        Assert.True(cancelled.SettledOffline);
        Assert.Equal(5.0, cancelled.Settlement.AppliedSeconds, 1e-6);

        // 이후 정상 주행 재개
        var resumed = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(7));
        Assert.Equal(1.0, resumed.AppliedRealtimeDelta, 1e-6);
    }

    [Fact]
    public void StoryEngine_TryPeekCutsceneByDisplayMode_DoesNotStarveForcedBehindNotification_AndReadOnlyCollectionsCannotBeMutated()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");

        // 사연 4개 완료 → 기쁨 해금(Notification 컷신 Priority=200 큐 적재)
        int guard = 0;
        while (session.Simulation.SectionStops < 28 && guard++ < 600)
        {
            session.Advance(60.0, NoBuff);
            while (session.Story.TryPeekBubble(out var b))
                session.Story.AcknowledgeBubble(b!.EntryId);
        }
        Assert.True(session.TryUnlockCurrentEmotion().Succeeded);
        Assert.Equal(1, session.Story.CountPendingCutscenes(CutsceneDisplayMode.Notification));
        Assert.Equal(0, session.Story.CountPendingCutscenes(CutsceneDisplayMode.Forced));

        // Notification(Priority=200)과 Forced(Priority=90)가 동시에 큐에 있을 때 Forced가 굶지 않아야 함
        var snap = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        snap = snap with
        {
            Story = snap.Story with
            {
                PendingCutsceneIds = new() { "ch0_joy_climax", "ch0_first_stall_tutorial" },
            },
        };
        var restored = GameSession.FromSnapshot(snap, new[] { ch0 });
        Assert.Equal(2, restored.Story.PendingCutsceneCount);
        Assert.Equal(1, restored.Story.CountPendingCutscenes(CutsceneDisplayMode.Notification));
        Assert.Equal(1, restored.Story.CountPendingCutscenes(CutsceneDisplayMode.Forced));

        Assert.True(restored.Story.TryPeekCutscene(out var top));
        Assert.Equal("ch0_joy_climax", top!.SourceId);
        Assert.True(restored.Story.TryPeekCutscene(CutsceneDisplayMode.Forced, out var forced));
        Assert.Equal("ch0_first_stall_tutorial", forced!.SourceId);
        Assert.True(restored.Story.TryPeekCutscene(CutsceneDisplayMode.Notification, out var notif));
        Assert.Equal("ch0_joy_climax", notif!.SourceId);

        // L-F: 읽기 전용 컬렉션 래핑(내부 List 다운캐스트 불가) 및 GetLoadedChapters 참조 캐싱 확인
        Assert.False(restored.Story.PendingCutscenes is List<NarrativePresentation>);
        Assert.False(restored.Story.PendingCutsceneIds is List<string>);
        Assert.False(restored.Story.Journal is List<JournalEntry>);
        Assert.Same(restored.Story.GetLoadedChapters(), restored.Story.GetLoadedChapters());

        // 메타데이터 조회 헬퍼 확인
        var lukaDef = restored.Story.GetCrewDef("crew_ch0_first");
        Assert.NotNull(lukaDef);
        Assert.Equal("루카", lukaDef!.Name);
        Assert.Equal(ZoneType.Engine, lukaDef.PreferredZone);

        var story1 = restored.Story.GetStoryDef("ch0_story_1");
        Assert.NotNull(story1);
        Assert.Equal("베르너", story1!.PassengerName);

        Assert.Single(restored.Story.GetLoadedChapters());
    }

    [Fact]
    public void DesktopListener_ClassifySystemMessage_MapsPowerLockAndSessionEndingMessages()
    {
        if (!OperatingSystem.IsWindows()) return;

        const uint WM_QUERYENDSESSION = 0x0011;
        const uint WM_ENDSESSION = 0x0016;
        const uint WM_SETTINGCHANGE = 0x001A;
        const uint WM_DISPLAYCHANGE = 0x007E;
        const uint WM_POWERBROADCAST = 0x0218;
        const uint WM_WTSSESSION_CHANGE = 0x02B1;
        const int SPI_SETWORKAREA = 0x002F;
        const int PBT_APMSUSPEND = 0x0004;
        const int PBT_APMRESUMEAUTOMATIC = 0x0012;
        const int WTS_SESSION_LOCK = 0x7;
        const int WTS_SESSION_UNLOCK = 0x8;

        var suspend = DesktopListener.ClassifySystemMessage(WM_POWERBROADCAST, new IntPtr(PBT_APMSUSPEND));
        Assert.Equal(DesktopSystemEvent.PowerSuspend, suspend.SystemEvent);
        Assert.True(suspend.ResetKeyFilter);
        Assert.False(suspend.MarkLayoutChanged);

        var resume = DesktopListener.ClassifySystemMessage(WM_POWERBROADCAST, new IntPtr(PBT_APMRESUMEAUTOMATIC));
        Assert.Equal(DesktopSystemEvent.PowerResume, resume.SystemEvent);
        Assert.True(resume.ResetKeyFilter);
        Assert.True(resume.MarkLayoutChanged);

        var locked = DesktopListener.ClassifySystemMessage(WM_WTSSESSION_CHANGE, new IntPtr(WTS_SESSION_LOCK));
        Assert.Equal(DesktopSystemEvent.SessionLocked, locked.SystemEvent);
        Assert.True(locked.ResetKeyFilter);
        Assert.True(locked.MarkLayoutChanged);

        var unlocked = DesktopListener.ClassifySystemMessage(WM_WTSSESSION_CHANGE, new IntPtr(WTS_SESSION_UNLOCK));
        Assert.Equal(DesktopSystemEvent.SessionUnlocked, unlocked.SystemEvent);
        Assert.True(unlocked.ResetKeyFilter);
        Assert.True(unlocked.MarkLayoutChanged);

        var queryEnd = DesktopListener.ClassifySystemMessage(WM_QUERYENDSESSION, IntPtr.Zero);
        Assert.Equal(DesktopSystemEvent.SessionEnding, queryEnd.SystemEvent);
        Assert.True(queryEnd.InvokeSessionEndingSync);
        Assert.False(queryEnd.IsFinalEndSession);
        Assert.Equal(new IntPtr(1), queryEnd.OverrideReturnValue);

        var endTrue = DesktopListener.ClassifySystemMessage(WM_ENDSESSION, new IntPtr(1));
        Assert.Equal(DesktopSystemEvent.SessionEnding, endTrue.SystemEvent);
        Assert.True(endTrue.InvokeSessionEndingSync);
        Assert.True(endTrue.IsFinalEndSession);
        Assert.Equal(IntPtr.Zero, endTrue.OverrideReturnValue);

        var endFalse = DesktopListener.ClassifySystemMessage(WM_ENDSESSION, IntPtr.Zero);
        Assert.Equal(DesktopSystemEvent.SessionEndingCancelled, endFalse.SystemEvent);
        Assert.False(endFalse.InvokeSessionEndingSync);
        Assert.Equal(IntPtr.Zero, endFalse.OverrideReturnValue);

        var disp = DesktopListener.ClassifySystemMessage(WM_DISPLAYCHANGE, IntPtr.Zero);
        Assert.Null(disp.SystemEvent);
        Assert.True(disp.MarkLayoutChanged);

        var workArea = DesktopListener.ClassifySystemMessage(WM_SETTINGCHANGE, new IntPtr(SPI_SETWORKAREA));
        Assert.Null(workArea.SystemEvent);
        Assert.True(workArea.MarkLayoutChanged);

        var unrelated = DesktopListener.ClassifySystemMessage(0x000F, IntPtr.Zero);
        Assert.Null(unrelated.SystemEvent);
        Assert.False(unrelated.MarkLayoutChanged);
        Assert.Null(unrelated.OverrideReturnValue);
    }
}
