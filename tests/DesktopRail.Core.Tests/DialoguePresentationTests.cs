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

    [Trait("Category", "Data")]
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

    [Trait("Category", "Data")]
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
    public void StoryDialogueAtStation_WaitsInQueueUntilConfirmed_WhileTrainKeepsSchedule()
    {
        // PHASE3E_TECH 3.1절: 스토리 대화는 알림으로 남고 열차는 기본 정차 뒤 출발한다.
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();

        AdvanceUntilNextStop(session); // 1정차 = 사연 1 step 1 (1줄짜리 대화)
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);
        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.Equal(DialoguePresentation.Story, bubble!.Presentation);

        // 확인하지 않아도 30분 동안 열차는 다음 역들로 달리고, 대화는 대기열에 그대로 남는다
        for (int i = 0; i < 180; i++)
            session.Advance(10.0, NoBuff);
        Assert.True(session.Simulation.TotalStops > 1);
        Assert.True(session.Story.IsPendingStoryDialogue(bubble.EntryId));

        // 사용자가 마지막 줄까지 확인하면 일지 읽음 + 대기열에서 빠진다
        Assert.True(session.AcknowledgeBubble(bubble.EntryId));
        Assert.False(session.Story.IsPendingStoryDialogue(bubble.EntryId));
        Assert.True(session.Story.Journal.Single(j => j.EntryId == bubble.EntryId).IsRead);
    }

    [Fact]
    public void AmbientDialogue_IsJournalOnlyAsRead_AndUsesBaseDwell()
    {
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();

        AdvanceUntilNextStop(session); // 1정차 = 사연 1 step 1(읽지 않음)
        AdvanceUntilNextStop(session); // 2정차 = 루카 합류
        AdvanceUntilNextStop(session); // 3정차 = 사연이 멈춰 있어 일반 앰비언트
        Assert.Equal(3, session.Simulation.SectionStops);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.False(session.Story.LastStationArrivalResult!.HasCoreDialogue);

        // 말풍선·알림 없음(대기열에 앰비언트 없음), 일지에는 읽음 상태로만 기록(놓친 대사 배지 비증가)
        Assert.DoesNotContain(session.CaptureSnapshot(DateTimeOffset.UnixEpoch).Story.PendingStoryDialogueIds, id => id.Contains("#ambient#"));
        var ambient = session.Story.Journal.Single(j => j.Kind == NarrativeKind.Ambient);
        Assert.True(ambient.IsRead);
        Assert.Single(ambient.Lines);

        // 기본 정차(60초)만 채우고 출발
        session.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
    }

    [Fact]
    public void ExplicitAmbientPresentationOnArrivalEvent_IsNotCoreDialogue_StoryOverrideOnAmbientPoolQueues()
    {
        var ambientEvent = GameSession.CreateNew(SingleArrivalEventChapter(NarrativeKind.Bubble, DialoguePresentation.Ambient));
        AdvanceUntilNextStop(ambientEvent);
        Assert.False(ambientEvent.Story.LastStationArrivalResult!.HasCoreDialogue);
        Assert.Equal(0, ambientEvent.Story.PendingStoryDialogueCount);
        Assert.True(ambientEvent.Story.Journal.Single(j => j.EntryId == "ev_arrival_dialogue").IsRead);

        var storyEvent = GameSession.CreateNew(SingleArrivalEventChapter(NarrativeKind.Bubble, null));
        AdvanceUntilNextStop(storyEvent);
        Assert.Equal("ev_arrival_dialogue", storyEvent.Story.LastStationArrivalResult!.CoreEntryId);
        Assert.Equal(1, storyEvent.Story.PendingStoryDialogueCount);
        storyEvent.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, storyEvent.Simulation.MotionState);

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
        var storyPool = GameSession.CreateNew(storyPoolChapter);
        AdvanceUntilNextStop(storyPool);
        Assert.Equal(1, storyPool.Story.PendingStoryDialogueCount);
    }

    [Fact]
    public void AwayArrival_TrainKeepsRunning_DialogueWaitsSilentlyForReturn()
    {
        // 3.1절: 잠금 중에도 열차는 달리고(스토리 역에서 서지 않음), 대화는 무음으로 쌓였다가 복귀 뒤 확인받는다.
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        session.SetAway(true);

        AdvanceUntilNextStop(session); // 잠금 중 1정차(사연 1 step 1)
        session.Advance(3000.0, NoBuff);
        Assert.True(session.Simulation.TotalStops > 1);

        session.SetAway(false);
        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.Equal("ch0_story_1#step1", bubble!.EntryId);
        Assert.False(bubble.PlayAlertSound);
        Assert.True(session.AcknowledgeBubble(bubble.EntryId));
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, true), session.Story.GetActiveStory(0));
    }

    [Fact]
    public void FrameGuardLock_ArrivesDuringLock_KeepsRunning_SettlesOverflow_DialogueStillPending()
    {
        // 잠금 60분 이내 실시간 보정(큰 dt) 중 도착 → 60분 초과분 오프라인 정산 → 복귀 뒤 대화는 대기열에 남아 있다
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        var guard = new SessionFrameGuard(t0);

        guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddSeconds(1), new[] { DesktopSystemEvent.SessionLocked });
        guard.ProcessFrame(session, 3539.0, 1.0, NoBuff, t0.AddMinutes(59)); // 59분 멈춤 뒤 1프레임 실시간 보정
        Assert.True(session.Simulation.TotalStops > 1); // 스토리 역에서 서지 않고 계속 달렸다

        var unlock = guard.ProcessFrame(session, 1.0, 1.0, NoBuff, t0.AddHours(3), new[] { DesktopSystemEvent.SessionUnlocked });
        Assert.True(unlock.SettledOffline);

        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.Equal("ch0_story_1#step1", bubble!.EntryId);
        Assert.True(session.AcknowledgeBubble(bubble.EntryId));
    }

    [Fact]
    public void OfflineWithPendingDialogue_SettlesProductionFully_ThenDepartsOnSchedule()
    {
        // 3.1절: 오프라인 정산은 연료·톱니 규칙 그대로이고, 정차 중 읽지 않은 대화가 있어도 대기 기록·정차 연장이 없다.
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();
        AdvanceUntilNextStop(session);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);

        session.EnterOffline(t0);
        var settlement = session.SettleOffline(t0.AddHours(3));
        Assert.Equal(3 * 3600.0, settlement.AppliedSeconds, 1e-6);
        Assert.True(session.Simulation.HasPendingOfflineRewards);

        // 복귀 뒤 남은 기본 정차만 채우고 출발하며, 대화는 대기열에 남아 있다
        session.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.True(session.Story.IsPendingStoryDialogue("ch0_story_1#step1"));
    }

    [Fact]
    public void SaveRestore_RevivesPendingDialogueNotifications()
    {
        var ch0 = LoadStoryCh0();
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        // A. 잠금 중 도착한 대화를 읽지 않고 저장 → LoadAndSettle(2시간 뒤) 후에도 알림이 남아 있고 읽으면 확인된다
        var away = GameSession.CreateNew(ch0);
        away.Start();
        away.Story.CompleteCutscene("ch0_opening");
        away.SetAway(true);
        AdvanceUntilNextStop(away);
        away.Advance(30.0, NoBuff);
        var awaySnap = SnapshotJson.Deserialize(SnapshotJson.Serialize(away.CaptureSnapshot(t0)));
        Assert.Equal(new[] { "ch0_story_1#step1" }, awaySnap.Story.PendingStoryDialogueIds);

        var (awayRestored, _) = GameSession.LoadAndSettle(awaySnap, new[] { ch0 }, t0.AddHours(2));
        Assert.Equal(1, awayRestored.Story.PendingStoryDialogueCount);
        Assert.True(awayRestored.Story.TryPeekBubble(out var revived));
        Assert.True(awayRestored.AcknowledgeBubble(revived!.EntryId));
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, true), awayRestored.Story.GetActiveStory(0));

        // B. 이미 읽은 항목·고아 ID는 대기열로 되살리지 않는다(구 세이브·손상 방어)
        var readSnap = awaySnap with
        {
            Story = awaySnap.Story with
            {
                Journal = awaySnap.Story.Journal.Select(j => j with { IsRead = true }).ToList(),
                PendingStoryDialogueIds = new List<string> { "ch0_story_1#step1", "ghost_entry" },
            },
        };
        var readRestored = GameSession.FromSnapshot(readSnap, new[] { ch0 });
        Assert.Equal(0, readRestored.Story.PendingStoryDialogueCount);
        // 3.1a절 교착 방지: 읽음인데 확인되지 않은 사연 단계는 복원 때 확인 처리해 다음 단계가 막히지 않는다
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, true), readRestored.Story.GetActiveStory(0));
    }
}
