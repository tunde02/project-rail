using DesktopRail.Core;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public sealed class EventStationHoldTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static string StoryCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");

    private static StoryChapterData LoadStoryCh0() =>
        StoryScriptLoader.LoadFromJson(File.ReadAllText(StoryCh0Path));

    private static void AdvanceUntilNextStop(GameSession session)
    {
        int startStops = session.Simulation.TotalStops;
        int guard = 0;
        while (session.Simulation.TotalStops == startStops && guard++ < 2000)
            session.Advance(10.0, NoBuff);
        Assert.Equal(startStops + 1, session.Simulation.TotalStops);
    }

    [Fact]
    public void EventStation_ExtendsDwellUntilDialogueConsumed_ThenAutoDeparts()
    {
        // 케이스 A: 대화가 60초 이전에 끝나면 남은 기본 정차(60초)를 다 채운 뒤 자동 출발(1x 경제 편차 0, H1)
        var sessionA = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        sessionA.Start();

        AdvanceUntilNextStop(sessionA); // 1정차 = 베르너 사연 1 step 1
        Assert.Equal(TrainMotionState.DockedAtStation, sessionA.Simulation.MotionState);
        Assert.True(sessionA.Simulation.IsEventHoldActive);
        Assert.True(sessionA.Story.HasActiveStationHoldEntries);
        Assert.True(sessionA.Story.TryPeekBubble(out var bubbleA));

        // 10초 뒤 대화 소비 완료 -> 아직 기본 정차 50초 남았으므로 DockedAtStation 유지
        sessionA.Advance(10.0, NoBuff);
        Assert.True(sessionA.Story.AcknowledgeBubble(bubbleA!.EntryId));
        Assert.False(sessionA.Simulation.IsEventHoldActive);
        Assert.Equal(TrainMotionState.DockedAtStation, sessionA.Simulation.MotionState);
        Assert.True(sessionA.Simulation.DwellRemainingSeconds > 0);

        // 남은 정차 시간 소진 -> Running으로 자동 출발
        sessionA.Advance(60.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, sessionA.Simulation.MotionState);

        // 케이스 B: 대화가 60초 이후까지 끝나지 않으면 정차가 연장되어 대기하다가, 소비 즉시 Running으로 자동 출발
        var sessionB = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        sessionB.Start();

        AdvanceUntilNextStop(sessionB); // 1정차 = 사연 1 step 1
        Assert.True(sessionB.Simulation.IsEventHoldActive);
        Assert.True(sessionB.Story.TryPeekBubble(out var bubbleB));

        // 120초 흘러도 대화 미소비이므로 DockedAtStation 유지(DwellRemainingSeconds == 0)
        sessionB.Advance(120.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, sessionB.Simulation.MotionState);
        Assert.Equal(0.0, sessionB.Simulation.DwellRemainingSeconds, precision: 9);
        Assert.True(sessionB.Simulation.IsEventHoldActive);

        // 대화 소비 완료 즉시 Running 자동 출발
        Assert.True(sessionB.Story.AcknowledgeBubble(bubbleB!.EntryId));
        Assert.False(sessionB.Simulation.IsEventHoldActive);
        Assert.Equal(TrainMotionState.Running, sessionB.Simulation.MotionState);
    }

    [Fact]
    public void EventStation_ToggleStayDuringDialogue_KeepsStayingAfterDialogueEnds()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        AdvanceUntilNextStop(session); // 1정차 = 사연 1 step 1
        Assert.True(session.Simulation.IsEventHoldActive);
        Assert.False(session.Simulation.StayOnNextStation);
        Assert.True(session.Story.TryPeekBubble(out var bubble));

        // 대화 중 ToggleStay() 호출 -> 출발하지 않고 StayOnNextStation 예약만 토글
        session.Simulation.ToggleStay();
        Assert.True(session.Simulation.StayOnNextStation);
        Assert.True(session.Simulation.IsEventHoldActive);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);

        // 정차 타이머 만료 후 대화 종료 -> Running이 아니라 StayingAtStation 유지
        session.Advance(90.0, NoBuff);
        Assert.True(session.Story.AcknowledgeBubble(bubble!.EntryId));
        Assert.False(session.Simulation.IsEventHoldActive);
        Assert.Equal(TrainMotionState.StayingAtStation, session.Simulation.MotionState);
        Assert.True(session.Simulation.StayOnNextStation);
    }

    [Fact]
    public void AmbientStation_DoesNotTriggerEventHold()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        // 1~4정차는 사연 1(베르너), 5정차는 일반 앰비언트 역
        for (int stop = 1; stop <= 4; stop++)
        {
            AdvanceUntilNextStop(session);
            session.DepartNow();
        }

        AdvanceUntilNextStop(session); // 5정차 = 일반 앰비언트
        Assert.Equal(5, session.Simulation.SectionStops);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.False(session.Simulation.IsEventHoldActive);
        Assert.False(session.Story.HasActiveStationHoldEntries);

        // 60초 정차 후 말풍선 소비 없이도 정상 자동 출발
        session.Advance(65.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
    }

    [Fact]
    public void NotificationCutscene_DoesNotTriggerEventHold()
    {
        // M5: OnStationArrival에 Notification 모드 컷신이 발동해도 이벤트 홀드 대상에서 제외
        var chapter = new StoryChapterData
        {
            SchemaVersion = 1,
            ChapterId = "test_notif",
            Section = 0,
            Title = "테스트 장",
            Events = new List<StoryEventDef>
            {
                new()
                {
                    Id = "ev_notif_cutscene",
                    Kind = NarrativeKind.Cutscene,
                    DisplayMode = CutsceneDisplayMode.Notification,
                    Title = "비강제 알림 컷신",
                    Priority = 80,
                    Trigger = new StoryTriggerDef
                    {
                        Type = StoryTriggerType.OnStationArrival,
                        Section = 0,
                        MinSectionStops = 1,
                    },
                    Lines = new List<DialogueLine>
                    {
                        new() { Speaker = "narrator", Text = "비강제 알림 컷신입니다." },
                    },
                },
            },
        };

        var session = GameSession.CreateNew(chapter, autoHoldOnEventStation: true);
        AdvanceUntilNextStop(session);

        Assert.Contains("ev_notif_cutscene", session.Story.PendingCutsceneIds);
        Assert.False(session.Simulation.IsEventHoldActive);
        Assert.False(session.Story.HasActiveStationHoldEntries);

        // 컷신을 열지 않아도 60초 기본 정차 후 자동 출발
        session.Advance(65.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
    }

    [Fact]
    public void DepartNowAndAdvanceSection_ClearHoldAndTracking_ReleaseNoOpWhenInactive()
    {
        // 1. GameSession.DepartNow(): 홀드 + 스토리 추적 원자 정리
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        AdvanceUntilNextStop(session);
        Assert.True(session.Simulation.IsEventHoldActive);
        Assert.True(session.Story.HasActiveStationHoldEntries);

        session.DepartNow();
        Assert.False(session.Simulation.IsEventHoldActive);
        Assert.False(session.Story.HasActiveStationHoldEntries);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);

        // M4: 이미 해제된 상태에서 ReleaseEventHold 호출 시 no-op (상태 무변경, StateMutated 미발행)
        session.ClearDirty();
        session.Simulation.ReleaseEventHold();
        Assert.False(session.IsDirty);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);

        // 2. AdvanceSection(): 홀드 + 스토리 추적 함께 정리
        AdvanceUntilNextStop(session); // 2정차 = 사연 1 step 2
        Assert.True(session.Simulation.IsEventHoldActive);
        Assert.True(session.Story.HasActiveStationHoldEntries);

        Assert.True(session.Simulation.AdvanceSection());
        Assert.False(session.Simulation.IsEventHoldActive);
        Assert.False(session.Story.HasActiveStationHoldEntries);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
    }

    [Fact]
    public void AwayOrOffline_BypassAndReleaseEventHold()
    {
        // 1. 부재 모드(IsAway == true) 중 이벤트 역 도착 -> 홀드 미발동
        var sessionAway = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        sessionAway.Start();
        sessionAway.SetAway(true);

        AdvanceUntilNextStop(sessionAway);
        Assert.False(sessionAway.Simulation.IsEventHoldActive);
        Assert.False(sessionAway.Story.HasActiveStationHoldEntries);

        // 2. 홀드 중 SetAway(true) 호출 -> 즉시 홀드·추적 해제
        var sessionMidAway = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        sessionMidAway.Start();
        AdvanceUntilNextStop(sessionMidAway);
        sessionMidAway.Advance(90.0, NoBuff); // 기본 60초 소진 후 홀드 대기 중
        Assert.True(sessionMidAway.Simulation.IsEventHoldActive);

        sessionMidAway.SetAway(true);
        Assert.False(sessionMidAway.Simulation.IsEventHoldActive);
        Assert.False(sessionMidAway.Story.HasActiveStationHoldEntries);
        Assert.Equal(TrainMotionState.Running, sessionMidAway.Simulation.MotionState);

        // 3. 홀드 중 EnterOffline() 호출 -> 즉시 홀드·추적 해제
        var sessionOffline = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        sessionOffline.Start();
        AdvanceUntilNextStop(sessionOffline);
        Assert.True(sessionOffline.Simulation.IsEventHoldActive);

        sessionOffline.EnterOffline(new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero));
        Assert.False(sessionOffline.Simulation.IsEventHoldActive);
        Assert.False(sessionOffline.Story.HasActiveStationHoldEntries);
    }

    [Fact]
    public void SnapshotRestore_WithUnreadPendingHoldAtDockedStation_RehydratesAndHoldsSafely()
    {
        var ch0 = LoadStoryCh0();
        var session = GameSession.CreateNew(ch0, autoHoldOnEventStation: true);
        session.Start();

        AdvanceUntilNextStop(session); // 1정차 = 사연 1 step 1
        session.Advance(90.0, NoBuff); // 기본 60초 만료 후 접힘 대기 상태 가정
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.Equal(0.0, session.Simulation.DwellRemainingSeconds, precision: 9);
        Assert.True(session.Simulation.IsEventHoldActive);

        var savedAt = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var snap = session.CaptureSnapshot(savedAt);
        Assert.Contains("ch0_story_1#step1", snap.Story.PendingStationHoldEntryIds);

        string json = SnapshotJson.Serialize(snap);
        var loadedSnap = SnapshotJson.Deserialize(json);

        // LoadAndSettle(10분 뒤 재실행) + autoHoldOnEventStation=true 로 복원 -> 재수화 후 홀드 유지
        var (restored, _) = GameSession.LoadAndSettle(
            loadedSnap,
            new[] { ch0 },
            savedAt.AddMinutes(10),
            autoClaimIfBelowReportThreshold: true,
            codex: null,
            autoHoldOnEventStation: true);

        Assert.Equal(TrainMotionState.DockedAtStation, restored.Simulation.MotionState);
        Assert.True(restored.Simulation.IsEventHoldActive);
        Assert.True(restored.Story.HasActiveStationHoldEntries);
        Assert.True(restored.Story.TryPeekBubble(out var rehydratedBubble));
        Assert.Equal("ch0_story_1#step1", rehydratedBubble!.EntryId);

        // 대화를 확인하지 않으면 계속 대기
        restored.Advance(30.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, restored.Simulation.MotionState);

        // 사용자가 창을 펼쳐 말풍선을 소비하면 즉시 Running 자동 출발
        Assert.True(restored.Story.AcknowledgeBubble(rehydratedBubble.EntryId));
        Assert.False(restored.Simulation.IsEventHoldActive);
        Assert.Equal(TrainMotionState.Running, restored.Simulation.MotionState);
    }

    [Fact]
    public void SnapshotRestore_WhenAlreadyReadOrNotDocked_NeverDeadlocksEventHold()
    {
        var ch0 = LoadStoryCh0();
        var session = GameSession.CreateNew(ch0, autoHoldOnEventStation: true);
        session.Start();
        AdvanceUntilNextStop(session);
        session.Advance(90.0, NoBuff);

        var now = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var baseSnap = session.CaptureSnapshot(now);

        // 케이스 1: 일지 항목이 이미 읽음(IsRead=true)인 손상/구 스냅샷 -> 홀드 재무장 금지
        var allReadJournal = baseSnap.Story.Journal.Select(j => j with { IsRead = true }).ToList();
        var readSnap = baseSnap with
        {
            Story = baseSnap.Story with
            {
                Journal = allReadJournal,
                PendingStationHoldEntryIds = new List<string> { "ch0_story_1#step1" },
            },
        };
        var restoredRead = GameSession.FromSnapshot(readSnap, new[] { ch0 }, autoHoldOnEventStation: true);
        Assert.False(restoredRead.Simulation.IsEventHoldActive);
        Assert.False(restoredRead.Story.HasActiveStationHoldEntries);
        restoredRead.Advance(1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, restoredRead.Simulation.MotionState);

        // 케이스 2: Running 상태인데 PendingStationHoldEntryIds가 남아 있는 스냅샷 -> 홀드 금지
        var runningSnap = baseSnap with
        {
            Train = baseSnap.Train with { MotionState = TrainMotionState.Running },
            Story = baseSnap.Story with { PendingStationHoldEntryIds = new List<string> { "ch0_story_1#step1" } },
        };
        var restoredRunning = GameSession.FromSnapshot(runningSnap, new[] { ch0 }, autoHoldOnEventStation: true);
        Assert.False(restoredRunning.Simulation.IsEventHoldActive);
        Assert.False(restoredRunning.Story.HasActiveStationHoldEntries);

        // 케이스 3: 존재하지 않는 고아 ID만 들어 있는 스냅샷 -> 홀드 금지
        var orphanSnap = baseSnap with
        {
            Story = baseSnap.Story with { PendingStationHoldEntryIds = new List<string> { "ghost_entry_id" } },
        };
        var restoredOrphan = GameSession.FromSnapshot(orphanSnap, new[] { ch0 }, autoHoldOnEventStation: true);
        Assert.False(restoredOrphan.Simulation.IsEventHoldActive);
        restoredOrphan.Advance(1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, restoredOrphan.Simulation.MotionState);
    }

    [Fact]
    public void EventHoldDisabledByDefault_PreservesHeadlessMultiStopAdvance()
    {
        var session = GameSession.CreateNew(LoadStoryCh0());
        Assert.False(session.AutoHoldOnEventStation);
        session.Start();

        // 말풍선을 전혀 소비하지 않고 큰 dt를 진행해도 여러 역을 막힘 없이 통과
        session.Advance(10_000.0, NoBuff);
        Assert.True(session.Simulation.SectionStops >= 8);
        Assert.False(session.Simulation.IsEventHoldActive);
    }
}
