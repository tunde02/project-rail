using DesktopRail.Core;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 오너 실기 피드백 2차(PHASE3B2_TECH 15절): 대화 등급(스토리/일상) 분리와 스토리 대화 확인 대기 규칙.
/// </summary>
public sealed class DialoguePresentationTests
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

    private static StoryChapterData SingleArrivalEventChapter(NarrativeKind kind, DialoguePresentation? presentation) => new()
    {
        SchemaVersion = 1,
        ChapterId = "test_presentation",
        Section = 0,
        Title = "테스트 장",
        Events = new List<StoryEventDef>
        {
            new()
            {
                Id = "ev_arrival_dialogue",
                Kind = kind,
                Presentation = presentation,
                Title = "정차 대화",
                Priority = 80,
                Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnStationArrival, Section = 0, MinSectionStops = 1 },
                Lines = new List<DialogueLine> { new() { Speaker = "girl", Text = "한 줄짜리 대화." } },
            },
        },
    };

    [Fact]
    public void Chapter0_Classification_StoryAndForeshadowAreStory_AmbientPoolsAreAmbient()
    {
        var ch0 = LoadStoryCh0();

        foreach (var ev in ch0.Events)
            Assert.Equal(DialoguePresentation.Story, DialoguePresentationRules.Resolve(ev.Kind, ev.Presentation));
        foreach (var st in ch0.PassengerStories)
            Assert.Equal(DialoguePresentation.Story, DialoguePresentationRules.Resolve(NarrativeKind.PassengerStory, st.Presentation));
        foreach (var pool in ch0.AmbientPools)
            Assert.Equal(DialoguePresentation.Ambient, DialoguePresentationRules.Resolve(NarrativeKind.Ambient, pool.Presentation));

        // 1~2줄짜리 사연 단계도 줄 수와 무관하게 스토리 대화다
        Assert.Contains(ch0.PassengerStories.SelectMany(s => s.Steps), step => step.Lines.Count == 1);
    }

    [Fact]
    public void Loader_RejectsAmbientPresentationOnCutsceneChannel_AndParsesPresentationField()
    {
        var bad = SingleArrivalEventChapter(NarrativeKind.Cutscene, DialoguePresentation.Ambient);
        Assert.Contains(StoryScriptLoader.Validate(bad, validateEconomySchedule: false), e => e.Contains("presentation"));

        var parsed = System.Text.Json.JsonSerializer.Deserialize<StoryEventDef>(
            "{\"id\":\"x\",\"kind\":\"bubble\",\"presentation\":\"ambient\"}", SnapshotJson.Options);
        Assert.Equal(DialoguePresentation.Ambient, parsed!.Presentation);
    }

    [Fact]
    public void StoryDialogueAtStation_NeverDepartsUntilUserConfirms_ThenAutoDeparts()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        AdvanceUntilNextStop(session); // 1정차 = 사연 1 step 1 (1줄짜리 대화)
        Assert.True(session.Simulation.IsEventHoldActive);
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);
        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.Equal(DialoguePresentation.Story, bubble!.Presentation);

        // 확인하지 않으면 30분이 지나도 정류장에 머문다
        for (int i = 0; i < 180; i++)
            session.Advance(10.0, NoBuff);
        Assert.Equal(1, session.Simulation.TotalStops);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);

        // 사용자가 마지막 줄까지 확인하면 일지 읽음 + 정차 타이머(이미 만료)와 함께 즉시 출발
        Assert.True(session.Story.AcknowledgeBubble(bubble.EntryId));
        Assert.Equal(0, session.Story.PendingStoryDialogueCount);
        Assert.True(session.Story.Journal.Single(j => j.EntryId == bubble.EntryId).IsRead);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
    }

    [Fact]
    public void ReadingPendingStoryDialogueInJournal_CountsAsConfirmation()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();
        AdvanceUntilNextStop(session);
        session.Advance(90.0, NoBuff);
        Assert.True(session.Story.TryPeekBubble(out var bubble));

        Assert.True(session.Story.MarkJournalRead(bubble!.EntryId));
        Assert.Equal(0, session.Story.PendingStoryDialogueCount);
        Assert.False(session.Simulation.IsEventHoldActive);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
    }

    [Fact]
    public void AmbientDialogue_IsJournalOnlyAsRead_AndNeverExtendsDwell()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        for (int stop = 1; stop <= 4; stop++)
        {
            AdvanceUntilNextStop(session);
            session.DepartNow();
        }
        AdvanceUntilNextStop(session); // 5정차 = 일반 앰비언트
        Assert.False(session.Simulation.IsEventHoldActive);

        // 말풍선·알림 없음(대기열에 앰비언트 없음), 일지에는 읽음 상태로만 기록(놓친 대사 배지 비증가)
        Assert.DoesNotContain(session.CaptureSnapshot(DateTimeOffset.UnixEpoch).Story.PendingStoryDialogueIds, id => id.Contains("#ambient#"));
        var ambient = session.Story.Journal.Single(j => j.Kind == NarrativeKind.Ambient);
        Assert.True(ambient.IsRead);
        Assert.Single(ambient.Lines);

        // 기본 정차(60초)만 채우고 출발 — 정차 시간이 늘지 않는다
        session.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
    }

    [Fact]
    public void ExplicitAmbientPresentationOnArrivalEvent_DoesNotHold_StoryOverrideOnAmbientPoolDoes()
    {
        var ambientEvent = GameSession.CreateNew(SingleArrivalEventChapter(NarrativeKind.Bubble, DialoguePresentation.Ambient), autoHoldOnEventStation: true);
        AdvanceUntilNextStop(ambientEvent);
        Assert.False(ambientEvent.Simulation.IsEventHoldActive);
        Assert.Equal(0, ambientEvent.Story.PendingStoryDialogueCount);
        Assert.True(ambientEvent.Story.Journal.Single(j => j.EntryId == "ev_arrival_dialogue").IsRead);

        var storyEvent = GameSession.CreateNew(SingleArrivalEventChapter(NarrativeKind.Bubble, null), autoHoldOnEventStation: true);
        AdvanceUntilNextStop(storyEvent);
        Assert.True(storyEvent.Simulation.IsEventHoldActive);

        var storyPoolChapter = new StoryChapterData
        {
            SchemaVersion = 1,
            ChapterId = "test_story_pool",
            Section = 0,
            Title = "테스트 장",
            AmbientPools = new List<AmbientPoolDef>
            {
                new()
                {
                    Id = "pool_story",
                    Presentation = DialoguePresentation.Story,
                    Entries = new List<AmbientLineDef> { new() { Line = new DialogueLine { Speaker = "girl", Text = "스토리로 지정한 풍경 대사." } } },
                },
            },
        };
        var storyPool = GameSession.CreateNew(storyPoolChapter, autoHoldOnEventStation: true);
        AdvanceUntilNextStop(storyPool);
        Assert.True(storyPool.Simulation.IsEventHoldActive);
        Assert.Equal(1, storyPool.Story.PendingStoryDialogueCount);
    }

    [Fact]
    public void AwayArrival_HoldsAtStoryStation_NoDistanceAccrues_ThenDepartsAfterConfirm()
    {
        // 15.3절(오너 지적으로 수정): 잠금 중 도착해도 그 역에서 멈추고, 남은 시간 동안 주행 거리는 늘지 않는다.
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        session.SetAway(true);

        AdvanceUntilNextStop(session); // 잠금 중 1정차(사연 1 step 1)
        Assert.True(session.Simulation.IsEventHoldActive);
        double gearsAtArrival = session.Simulation.Gears;

        // 잠금 50분: 같은 역에 멈춰 있고(역 수·구간 진행 고정), 정차 중 생산(톱니)은 계속된다
        session.Advance(3000.0, NoBuff);
        Assert.Equal(1, session.Simulation.TotalStops);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.Equal(0.0, session.Simulation.LegProgressRatio, 1e-9);
        Assert.True(session.Simulation.Gears > gearsAtArrival);

        // 복귀 뒤 알림이 떠 있고(무음), 확인하면 즉시 출발한다
        session.SetAway(false);
        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.Equal("ch0_story_1#step1", bubble!.EntryId);
        Assert.False(bubble.PlayAlertSound);
        Assert.True(session.Story.AcknowledgeBubble(bubble.EntryId));
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
    }

    [Fact]
    public void FrameGuardLock_ArrivesDuringLock_WaitsThroughOfflineOverflow_ReportsStation_IsIntendedWaitNotDeadlock()
    {
        // 15.3절: 잠금 60분 이내 실시간 보정(큰 dt) 중 도착 → 60분 초과분 오프라인 정산 → 복귀까지 같은 역 대기
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        var guard = new SessionFrameGuard(t0);

        guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(1), new[] { DesktopSystemEvent.SessionLocked });
        guard.ProcessFrame(session, 3539.0, 1.0, NoBuff, t0.AddMinutes(59)); // 59분 멈춤 뒤 1프레임 실시간 보정
        Assert.Equal(1, session.Simulation.TotalStops);
        Assert.True(session.Simulation.IsEventHoldActive);

        var unlock = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddHours(3), new[] { DesktopSystemEvent.SessionUnlocked });
        Assert.True(unlock.SettledOffline);
        Assert.True(unlock.Settlement.IsHeldForStoryDialogue);
        Assert.Equal(session.Simulation.CurrentStationName, unlock.Settlement.StoryHoldStationName);
        Assert.Equal(new[] { "ch0_story_1#step1" }, unlock.Settlement.StoryHoldEntryIds);

        // 의도된 대기: 몇 프레임을 더 돌려도 같은 역·같은 상태이며, 확인할 대화가 정확히 1건 남아 있다(데드락 아님)
        for (int i = 0; i < 30; i++)
            guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddHours(3).AddSeconds(i + 1));
        Assert.Equal(1, session.Simulation.TotalStops);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.Equal(new[] { "ch0_story_1#step1" }, session.Story.PendingStationHoldEntryIds.ToArray()); // 정차를 붙잡는 대화 1건
        Assert.True(session.Story.PendingStoryDialogueCount >= 1); // 1시간 경과 첫 승무원 대화 알림도 함께 쌓일 수 있음

        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.Equal("ch0_story_1#step1", bubble!.EntryId);
        Assert.True(session.Story.AcknowledgeBubble(bubble.EntryId));
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        guard.ProcessFrame(session, 5.0, 1.0, NoBuff, t0.AddHours(3).AddSeconds(40));
        Assert.True(session.Simulation.LegProgressRatio > 0.0);
    }

    [Fact]
    public void OfflineWhileHeld_SettlesProductionFully_KeepsHold_ReportsStation()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();
        AdvanceUntilNextStop(session);
        session.Advance(90.0, NoBuff);
        Assert.True(session.Simulation.IsEventHoldActive);

        session.EnterOffline(t0);
        Assert.True(session.Simulation.IsEventHoldActive);
        var settlement = session.SettleOffline(t0.AddHours(3));
        Assert.Equal(3 * 3600.0, settlement.AppliedSeconds, 1e-6); // 생산 정산은 그대로 끝까지
        Assert.True(session.Simulation.HasPendingOfflineRewards);
        Assert.True(settlement.IsHeldForStoryDialogue);
        Assert.Equal(session.Simulation.CurrentStationName, settlement.StoryHoldStationName);

        // 복귀 뒤에도 같은 역에서 대기, 확인하면 출발
        session.Advance(60.0, NoBuff);
        Assert.Equal(1, session.Simulation.TotalStops);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.True(session.Story.AcknowledgeBubble(bubble!.EntryId));
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);

        // 대기 중이 아니었으면 보고에 대기 정보가 없다
        var free = session.SettleOffline(t0.AddHours(4));
        Assert.False(free.IsHeldForStoryDialogue);
        session.EnterOffline(t0.AddHours(4));
        var running = session.SettleOffline(t0.AddHours(5));
        Assert.False(running.IsHeldForStoryDialogue);
        Assert.Null(running.StoryHoldEntryIds);
    }

    [Fact]
    public void SaveRestore_RevivesHoldAndPendingDialogueNotifications()
    {
        var ch0 = LoadStoryCh0();
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        // A. 잠금 중 도착해 대기 중 저장 → LoadAndSettle(2시간 뒤) 후에도 같은 역에서 홀드+알림, 보고에 대기 역
        var away = GameSession.CreateNew(ch0, autoHoldOnEventStation: true);
        away.Start();
        away.Story.CompleteCutscene("ch0_opening");
        away.SetAway(true);
        AdvanceUntilNextStop(away);
        away.Advance(600.0, NoBuff);
        Assert.True(away.Simulation.IsEventHoldActive);
        var awaySnap = SnapshotJson.Deserialize(SnapshotJson.Serialize(away.CaptureSnapshot(t0)));
        Assert.Equal(new[] { "ch0_story_1#step1" }, awaySnap.Story.PendingStoryDialogueIds);

        var (awayRestored, report) = GameSession.LoadAndSettle(awaySnap, new[] { ch0 }, t0.AddHours(2), autoHoldOnEventStation: true);
        Assert.True(awayRestored.Simulation.IsEventHoldActive);
        Assert.Equal(1, awayRestored.Story.PendingStoryDialogueCount); // 저장 목록과 홀드 재수화가 겹쳐도 중복 없음
        Assert.True(report.IsHeldForStoryDialogue);
        awayRestored.Advance(600.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, awayRestored.Simulation.MotionState);
        Assert.True(awayRestored.Story.TryPeekBubble(out var revived));
        Assert.True(awayRestored.Story.AcknowledgeBubble(revived!.EntryId));
        Assert.Equal(TrainMotionState.Running, awayRestored.Simulation.MotionState);

        // B. 정류장 밖 대화 알림(주행 중)도 복원된다 — 홀드 없이 대기열만
        var running = GameSession.CreateNew(ch0, autoHoldOnEventStation: true);
        running.Start();
        AdvanceUntilNextStop(running);
        running.Advance(90.0, NoBuff);
        running.DepartNow(); // 비상 출발: 홀드만 정리, 알림은 대기열에 남음
        Assert.Equal(1, running.Story.PendingStoryDialogueCount);
        var runSnap = SnapshotJson.Deserialize(SnapshotJson.Serialize(running.CaptureSnapshot(t0)));
        var runRestored = GameSession.FromSnapshot(runSnap, new[] { ch0 }, autoHoldOnEventStation: true);
        Assert.False(runRestored.Simulation.IsEventHoldActive);
        Assert.Equal(1, runRestored.Story.PendingStoryDialogueCount);

        // C. 이미 읽은 항목·고아 ID는 대기열로 되살리지 않는다(구 세이브·손상 방어)
        var readSnap = runSnap with
        {
            Story = runSnap.Story with
            {
                Journal = runSnap.Story.Journal.Select(j => j with { IsRead = true }).ToList(),
                PendingStoryDialogueIds = new List<string> { "ch0_story_1#step1", "ghost_entry" },
            },
        };
        var readRestored = GameSession.FromSnapshot(readSnap, new[] { ch0 }, autoHoldOnEventStation: true);
        Assert.Equal(0, readRestored.Story.PendingStoryDialogueCount);
    }
}
