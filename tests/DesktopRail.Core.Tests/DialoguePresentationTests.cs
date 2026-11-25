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
    public void AwayArrival_QueuesStoryDialogueWithoutHold_SoIdleProgressContinues()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        session.SetAway(true);

        AdvanceUntilNextStop(session); // 잠금 중 1정차(사연 1 step 1)
        Assert.False(session.Simulation.IsEventHoldActive);
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);

        // 잠금 중에는 정차 연장 없이 계속 운행한다
        session.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);

        // 복귀 뒤에도 대화는 알림(대기열)으로 남아 있고, 확인하면 일지가 읽음 처리된다
        session.SetAway(false);
        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.Equal("ch0_story_1#step1", bubble!.EntryId);
        Assert.False(bubble.PlayAlertSound);
        Assert.True(session.Story.AcknowledgeBubble(bubble.EntryId));
        Assert.True(session.Story.Journal.Single(j => j.EntryId == bubble.EntryId).IsRead);
    }

    [Fact]
    public void OfflineSettlement_IsNeverBlockedByPendingStoryDialogue()
    {
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();
        AdvanceUntilNextStop(session);
        session.Advance(90.0, NoBuff);
        Assert.True(session.Simulation.IsEventHoldActive);

        session.EnterOffline(t0);
        Assert.False(session.Simulation.IsEventHoldActive);
        var settlement = session.SettleOffline(t0.AddHours(3));
        Assert.Equal(3 * 3600.0, settlement.AppliedSeconds, 1e-6);
        Assert.True(session.Simulation.HasPendingOfflineRewards);

        // 홀드는 풀려 다음 틱에 출발하지만, 확인하지 않은 대화 알림은 그대로 남는다
        session.Advance(1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);
    }

    [Fact]
    public void SaveRestore_RevivesHoldAndPendingDialogueNotifications()
    {
        var ch0 = LoadStoryCh0();
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        // A. 잠금 중 도착해 홀드 없이 쌓인 대화 알림(주행 중) → 복원 후에도 대기열에 남는다
        var away = GameSession.CreateNew(ch0, autoHoldOnEventStation: true);
        away.Start();
        away.Story.CompleteCutscene("ch0_opening");
        away.SetAway(true);
        AdvanceUntilNextStop(away);
        away.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        away.SetAway(false);
        var awaySnap = SnapshotJson.Deserialize(SnapshotJson.Serialize(away.CaptureSnapshot(t0)));
        Assert.Equal(new[] { "ch0_story_1#step1" }, awaySnap.Story.PendingStoryDialogueIds);

        var awayRestored = GameSession.FromSnapshot(awaySnap, new[] { ch0 }, autoHoldOnEventStation: true);
        Assert.False(awayRestored.Simulation.IsEventHoldActive);
        Assert.Equal(1, awayRestored.Story.PendingStoryDialogueCount);
        Assert.True(awayRestored.Story.TryPeekBubble(out var revived));
        Assert.Equal("ch0_story_1#step1", revived!.EntryId);

        // B. 정류장 확인 대기 중 저장 → 복원 후 홀드와 알림이 함께 되살아나고, 확인 전까지 출발하지 않는다
        var held = GameSession.CreateNew(ch0, autoHoldOnEventStation: true);
        held.Start();
        AdvanceUntilNextStop(held);
        held.Advance(90.0, NoBuff);
        var heldSnap = SnapshotJson.Deserialize(SnapshotJson.Serialize(held.CaptureSnapshot(t0)));

        var heldRestored = GameSession.FromSnapshot(heldSnap, new[] { ch0 }, autoHoldOnEventStation: true);
        Assert.True(heldRestored.Simulation.IsEventHoldActive);
        Assert.Equal(1, heldRestored.Story.PendingStoryDialogueCount); // 저장 목록과 홀드 재수화가 겹쳐도 중복되지 않음
        heldRestored.Advance(600.0, NoBuff);
        Assert.Equal(TrainMotionState.DockedAtStation, heldRestored.Simulation.MotionState);
        Assert.True(heldRestored.Story.TryPeekBubble(out var heldBubble));
        Assert.True(heldRestored.Story.AcknowledgeBubble(heldBubble!.EntryId));
        Assert.Equal(TrainMotionState.Running, heldRestored.Simulation.MotionState);

        // C. 이미 읽은 항목·고아 ID는 대기열로 되살리지 않는다(구 세이브·손상 방어)
        var readSnap = awaySnap with
        {
            Story = awaySnap.Story with
            {
                Journal = awaySnap.Story.Journal.Select(j => j with { IsRead = true }).ToList(),
                PendingStoryDialogueIds = new List<string> { "ch0_story_1#step1", "ghost_entry" },
            },
        };
        var readRestored = GameSession.FromSnapshot(readSnap, new[] { ch0 }, autoHoldOnEventStation: true);
        Assert.Equal(0, readRestored.Story.PendingStoryDialogueCount);
    }
}
