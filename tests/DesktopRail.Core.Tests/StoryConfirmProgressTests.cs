using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// Phase 3E 단위 ① S1 사연 분리(PHASE3E_TECH 3.7절): 스토리 대화는 정차를 늘리지 않고,
/// 사연은 단계를 확인(읽음)해야 다음 단계로 넘어가며, 효과·완료·사연에 묶인 이벤트는 확인 시점을 기준으로 한다.
/// </summary>
public sealed class StoryConfirmProgressTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static string StoryCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");
    private static string CodexCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "codex_ch0.json");

    private static StoryChapterData LoadStoryCh0() =>
        StoryScriptLoader.LoadFromJson(File.ReadAllText(StoryCh0Path));

    private static GameSession StartCh0(CodexCatalog? codex = null)
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), codex);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");
        return session;
    }

    private static void AdvanceUntilNextStop(GameSession session)
    {
        int startStops = session.Simulation.TotalStops;
        int guard = 0;
        while (session.Simulation.TotalStops == startStops && guard++ < 2000)
            session.Advance(10.0, NoBuff);
        Assert.Equal(startStops + 1, session.Simulation.TotalStops);
    }

    private static void ConfirmAll(GameSession session)
    {
        while (session.Story.TryPeekBubble(out var bubble) && bubble is not null)
            Assert.True(session.AcknowledgeBubble(bubble.EntryId));
    }

    /// <summary>도착마다 대화를 바로 읽으며(제때 읽는 사용자) 지정한 항목이 전달된 도착까지 진행한다. 그 항목은 읽지 않고 남긴다.</summary>
    private static void AdvanceReadingUntilDelivered(GameSession session, string entryId, int maxStops = 60)
    {
        for (int i = 0; i < maxStops; i++)
        {
            ConfirmAll(session);
            AdvanceUntilNextStop(session);
            if (session.Story.Journal.Any(j => j.EntryId == entryId))
                return;
        }
        Assert.Fail($"'{entryId}' was not delivered within {maxStops} stops.");
    }

    private static void AdvanceToSectionStopWithoutReading(GameSession session, int sectionStops)
    {
        while (session.Simulation.SectionStops < sectionStops)
            AdvanceUntilNextStop(session);
        Assert.Equal(sectionStops, session.Simulation.SectionStops);
    }

    [Fact]
    public void StoryDialogueStation_DepartsAfterBaseDwell_EvenWhileAwayAndUnread()
    {
        var session = StartCh0();

        AdvanceUntilNextStop(session); // 1정차 = 사연 1 단계 1
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);
        Assert.True(session.Simulation.DwellRemainingSeconds <= EconomyRules.DwellSeconds);

        // 읽지 않아도 기본 정차(60초) 뒤 출발한다
        session.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);

        // 잠금(부재) 중 도착한 대화 역(2정차 브람 만남)도 똑같이 기본 정차 뒤 출발한다(D7: 앞 대화를 읽어야 만남이 뜬다)
        ConfirmAll(session);
        session.SetAway(true);
        AdvanceUntilNextStop(session);
        Assert.Equal("ch0_bram_meet", session.Story.LastStationArrivalResult?.CoreEntryId);
        session.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.True(session.Simulation.LegProgressRatio > 0.0);
    }

    [Fact]
    public void UnreadStep_StaysAcrossArrivals_AndNextStepComesOnFirstArrivalAfterReading()
    {
        var session = StartCh0();

        AdvanceUntilNextStop(session); // 1정차: 단계 1 전달
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, false), session.Story.GetActiveStory(0));

        // 읽지 않은 채 3·4·5정차를 지나도 단계는 그대로다(그 사이 정류장은 일반 정차)
        AdvanceToSectionStopWithoutReading(session, 5);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, false), session.Story.GetActiveStory(0));
        Assert.DoesNotContain(session.Story.Journal, j => j.EntryId == "ch0_story_1#step2");

        // 5정차에서 읽으면 확인 표시만 된다. 그 사이 미뤄진 브람 만남(6)·합류(7)가 먼저 오고(D7·A5), 단계 2는 8정차
        Assert.True(session.AcknowledgeBubble("ch0_story_1#step1"));
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, true), session.Story.GetActiveStory(0));
        AdvanceUntilNextStop(session);
        Assert.Equal("ch0_bram_meet", session.Story.LastStationArrivalResult?.CoreEntryId);
        ConfirmAll(session);
        AdvanceUntilNextStop(session);
        Assert.Equal("ch0_first_crew", session.Story.LastStationArrivalResult?.CoreEntryId);
        ConfirmAll(session);
        AdvanceUntilNextStop(session);
        Assert.Equal(8, session.Simulation.SectionStops);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 2, false), session.Story.GetActiveStory(0));
        Assert.Equal("ch0_story_1#step2", session.Story.LastStationArrivalResult?.CoreEntryId);
    }

    [Fact]
    public void StepEffectsAndCompletion_ApplyOnlyWhenConfirmed()
    {
        var session = StartCh0();
        AdvanceReadingUntilDelivered(session, "ch0_story_1#step3");

        // 배웅 단계가 도착했을 뿐 읽지 않았다: 보상·완료 없음
        Assert.Equal(0, session.Story.MemoryFragments);
        Assert.DoesNotContain("mat_joy_letter", session.Story.CollectedMaterials);
        Assert.DoesNotContain("ch0_story_1", session.Story.CompletedStoryIds);

        int stopsAtRead = session.Simulation.SectionStops;
        Assert.True(session.AcknowledgeBubble("ch0_story_1#step3"));
        Assert.Equal(2, session.Story.MemoryFragments);
        Assert.Contains("mat_joy_letter", session.Story.CollectedMaterials);
        Assert.Contains("ch0_story_1", session.Story.CompletedStoryIds);
        Assert.Null(session.Story.GetActiveStory(0));
        Assert.Equal(stopsAtRead, session.Story.CaptureSnapshot().ChapterProgress["ch0"].StoryConfirmedAtStop["ch0_story_1"]);
    }

    [Fact]
    public void LateConfirmOfStory1_ClaraJoinsNextStop_AndStory2WaitsForGap()
    {
        var session = StartCh0();
        AdvanceReadingUntilDelivered(session, "ch0_story_1#step3");
        Assert.Equal(5, session.Simulation.SectionStops);

        // 12정차까지 읽지 않는다: 클라라는 아직 합류하지 않는다
        AdvanceToSectionStopWithoutReading(session, 12);
        Assert.DoesNotContain(session.Simulation.Crew, c => c.Id == "crew_ch0_mid");
        Assert.True(session.AcknowledgeBubble("ch0_story_1#step3"));

        // 확인한 다음 정류장(13)에서 클라라 합류
        AdvanceUntilNextStop(session);
        Assert.Equal(13, session.Simulation.SectionStops);
        Assert.Equal("ch0_clara_join", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Contains(session.Simulation.Crew, c => c.Id == "crew_ch0_mid");

        // 14 일반, 15 전조 1(12 + 3), 사연 2(테오)는 12 + 3 + 1 = 16정차에 시작(클라라·전조와 겹치지 않음)
        for (int stop = 14; stop <= 15; stop++)
        {
            ConfirmAll(session);
            AdvanceUntilNextStop(session);
            Assert.Null(session.Story.GetActiveStory(0));
        }
        ConfirmAll(session);
        AdvanceUntilNextStop(session);
        Assert.Equal(16, session.Simulation.SectionStops);
        Assert.Equal(new ActiveStoryProgress("ch0_story_2", 1, false), session.Story.GetActiveStory(0));
    }

    [Fact]
    public void Foreshadow1_FiresEvenWhenReadLate_AndAfterSaveRestore()
    {
        var session = StartCh0();
        AdvanceReadingUntilDelivered(session, "ch0_story_1#step3");

        // 예전 정차 상한(15)을 넘긴 16정차에서야 사연 1 배웅을 읽는다
        AdvanceToSectionStopWithoutReading(session, 16);
        Assert.True(session.AcknowledgeBubble("ch0_story_1#step3"));
        Assert.DoesNotContain("ch0_foreshadow_1", session.Story.FiredEventIds);

        // 저장·복원 뒤에도 소급 발동 처리되거나 사라지지 않는다
        var restored = GameSession.FromSnapshot(
            SnapshotJson.Deserialize(SnapshotJson.Serialize(session.CaptureSnapshot(DateTimeOffset.UtcNow))),
            new[] { LoadStoryCh0() });
        Assert.DoesNotContain("ch0_foreshadow_1", restored.Story.FiredEventIds);
        Assert.Equal(16, restored.Story.CaptureSnapshot().ChapterProgress["ch0"].StoryConfirmedAtStop["ch0_story_1"]);

        // 17정차: 클라라 합류(16 + 1)
        AdvanceUntilNextStop(restored);
        Assert.Equal("ch0_clara_join", restored.Story.LastStationArrivalResult?.CoreEntryId);
        ConfirmAll(restored);

        // 18정차: 일반 정차
        AdvanceUntilNextStop(restored);
        Assert.DoesNotContain("ch0_foreshadow_1", restored.Story.FiredEventIds);

        AdvanceUntilNextStop(restored); // 16 + 3 = 19정차
        Assert.Equal(19, restored.Simulation.SectionStops);
        Assert.Equal("ch0_foreshadow_1", restored.Story.LastStationArrivalResult?.CoreEntryId);
        ConfirmAll(restored); // D7: 전조를 읽어야 다음 핵심 대화(사연 2)가 뜬다

        // 사연 2는 16 + 3 + 1 = 20정차
        AdvanceUntilNextStop(restored);
        Assert.Equal(new ActiveStoryProgress("ch0_story_2", 1, false), restored.Story.GetActiveStory(0));
    }

    [Fact]
    public void CrewJoinAndStoryStepOnSameArrival_OnlyCrewJoins_StepComesNextArrival()
    {
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차: 사연 1 단계 1
        ConfirmAll(session);

        AdvanceUntilNextStop(session); // 2정차: 브람 만남(그 밖의 정류장 이벤트)과 사연 1 단계 2가 겹친다 → 만남만
        Assert.Equal("ch0_bram_meet", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, true), session.Story.GetActiveStory(0));
        ConfirmAll(session);

        AdvanceUntilNextStop(session); // 3정차: 브람 합류(승무원 합류 등급)와 사연 1 단계 2가 겹친다 → 합류만
        Assert.Equal("ch0_first_crew", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Contains(session.Simulation.Crew, c => c.Id == "crew_ch0_first");
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, true), session.Story.GetActiveStory(0));
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);

        ConfirmAll(session);
        AdvanceUntilNextStop(session); // 4정차: 사연 1 단계 2
        Assert.Equal("ch0_story_1#step2", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 2, false), session.Story.GetActiveStory(0));
    }

    [Fact]
    public void BramMeetUnread_NoJoinAcrossArrivals_JoinsOnFirstArrivalAfterReading()
    {
        // 2026-11-27 오너 실기 피드백: 만난 다음, 그 만남을 읽은 다음 정류장에서 승무원으로 탑승
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차
        ConfirmAll(session);
        AdvanceUntilNextStop(session); // 2정차: 만남
        Assert.Equal("ch0_bram_meet", session.Story.LastStationArrivalResult?.CoreEntryId);

        AdvanceToSectionStopWithoutReading(session, 5);
        Assert.DoesNotContain("ch0_first_crew", session.Story.FiredEventIds);
        Assert.Empty(session.Simulation.Crew);

        Assert.True(session.MarkJournalRead("ch0_bram_meet")); // 5정차에서 읽음
        AdvanceUntilNextStop(session); // 6정차
        Assert.Equal("ch0_first_crew", session.Story.LastStationArrivalResult?.CoreEntryId);
        var bram = Assert.Single(session.Simulation.Crew);
        Assert.Equal("crew_ch0_first", bram.Id);
        Assert.True(bram.IsAssigned);
    }

    [Fact]
    public void BramMeetUnread_SaveRestore_StillWaitsForReading_ThenJoinsNextStop()
    {
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차: 사연 1 단계 1은 읽는다
        ConfirmAll(session);
        AdvanceToSectionStopWithoutReading(session, 3); // 2정차 만남(안 읽음), 3정차 일반
        Assert.Contains("ch0_bram_meet", session.Story.FiredEventIds);

        var restored = GameSession.FromSnapshot(
            SnapshotJson.Deserialize(SnapshotJson.Serialize(session.CaptureSnapshot(DateTimeOffset.UtcNow))),
            new[] { LoadStoryCh0() });
        Assert.True(restored.Story.IsPendingStoryDialogue("ch0_bram_meet"));
        AdvanceUntilNextStop(restored); // 4정차: 아직 읽지 않아 합류 없음
        Assert.Empty(restored.Simulation.Crew);

        Assert.True(restored.Story.TryPeekBubble(out var head));
        Assert.Equal("ch0_bram_meet", head!.EntryId);
        ConfirmAll(restored); // 4정차에서 만남을 읽음
        Assert.Equal(4, restored.Story.CaptureSnapshot().ChapterProgress["ch0"].EventConfirmedAtStop["ch0_bram_meet"]);

        // 확인 정차도 저장·복원된다
        var restored2 = GameSession.FromSnapshot(
            SnapshotJson.Deserialize(SnapshotJson.Serialize(restored.CaptureSnapshot(DateTimeOffset.UtcNow))),
            new[] { LoadStoryCh0() });
        Assert.Equal(4, restored2.Story.CaptureSnapshot().ChapterProgress["ch0"].EventConfirmedAtStop["ch0_bram_meet"]);
        AdvanceUntilNextStop(restored2); // 5정차: 합류
        Assert.Equal("ch0_first_crew", restored2.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Contains(restored2.Simulation.Crew, c => c.Id == "crew_ch0_first");
    }

    [Fact]
    public void BramMeetFires_CrewCountUnchanged()
    {
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차
        ConfirmAll(session);
        int crewBefore = session.Simulation.Crew.Count;
        AdvanceUntilNextStop(session); // 2정차: 만남 발동
        Assert.Contains("ch0_bram_meet", session.Story.FiredEventIds);
        Assert.Equal(crewBefore, session.Simulation.Crew.Count);
        Assert.Equal(0, crewBefore);
    }

    [Fact]
    public void LargeSingleDelta_PassesManyStations_DeliversOnlyOneUnreadStep()
    {
        var session = StartCh0();

        // 잠금 보정 같은 큰 dt 한 번(2시간)
        session.SetAway(true);
        session.Advance(2 * 3600.0, NoBuff);
        Assert.True(session.Simulation.SectionStops >= 5, $"stops={session.Simulation.SectionStops}");

        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, false), session.Story.GetActiveStory(0));
        Assert.Equal(new[] { "ch0_story_1#step1" },
            session.Story.Journal.Where(j => j.Kind == NarrativeKind.PassengerStory).Select(j => j.EntryId).ToArray());
        // D7: 대기 중인 핵심 대화는 사연 1 단계 1 하나뿐(그것을 읽기 전에는 브람 만남도 뜨지 않는다)
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);
        Assert.DoesNotContain("ch0_bram_meet", session.Story.FiredEventIds);
    }

    [Fact]
    public void UnreadVerner_NoBramMeetAtStops2To4_MeetOnFirstArrivalAfterReading()
    {
        // D7(2026-11-27 오너 결정 "기다리게 해"): 안 읽은 핵심 대화가 있으면 다음 핵심 대화도 기다린다
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차: 베르너(사연 1 단계 1)
        for (int stop = 2; stop <= 4; stop++)
        {
            AdvanceUntilNextStop(session);
            Assert.False(session.Story.LastStationArrivalResult!.HasCoreDialogue);
            Assert.DoesNotContain("ch0_bram_meet", session.Story.FiredEventIds);
        }
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);

        Assert.True(session.AcknowledgeBubble("ch0_story_1#step1")); // 4정차에서 읽음
        AdvanceUntilNextStop(session);
        Assert.Equal(5, session.Simulation.SectionStops);
        Assert.Equal("ch0_bram_meet", session.Story.LastStationArrivalResult?.CoreEntryId);
    }

    [Fact]
    public void UnreadCoreDialogue_SaveRestore_KeepsWaitingJudgement()
    {
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차: 베르너, 안 읽음
        AdvanceUntilNextStop(session); // 2정차: 기다림
        var snap = SnapshotJson.Deserialize(SnapshotJson.Serialize(session.CaptureSnapshot(DateTimeOffset.UtcNow)));
        Assert.Equal("ch0_story_1#step1", snap.Story.ChapterProgress["ch0"].PendingCoreEntryId);

        var restored = GameSession.FromSnapshot(snap, new[] { LoadStoryCh0() });
        AdvanceUntilNextStop(restored); // 3정차: 여전히 기다림
        Assert.False(restored.Story.LastStationArrivalResult!.HasCoreDialogue);
        Assert.DoesNotContain("ch0_bram_meet", restored.Story.FiredEventIds);

        Assert.True(restored.AcknowledgeBubble("ch0_story_1#step1"));
        AdvanceUntilNextStop(restored); // 4정차: 만남
        Assert.Equal("ch0_bram_meet", restored.Story.LastStationArrivalResult?.CoreEntryId);

        // 기록된 항목의 일지가 이미 읽음이면(손상·구 데이터) 확인된 것으로 보아 막히지 않는다
        var readSnap = snap with
        {
            Story = snap.Story with { Journal = snap.Story.Journal.Select(j => j with { IsRead = true }).ToList() },
        };
        var readRestored = GameSession.FromSnapshot(readSnap, new[] { LoadStoryCh0() });
        AdvanceUntilNextStop(readRestored);
        Assert.Equal("ch0_bram_meet", readRestored.Story.LastStationArrivalResult?.CoreEntryId);
    }

    [Fact]
    public void MarkAllJournalRead_ReleasesCoreDialogueWait()
    {
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차: 베르너
        AdvanceUntilNextStop(session); // 2정차: 기다림
        Assert.DoesNotContain("ch0_bram_meet", session.Story.FiredEventIds);

        session.MarkAllJournalRead();
        AdvanceUntilNextStop(session); // 3정차: 만남
        Assert.Equal("ch0_bram_meet", session.Story.LastStationArrivalResult?.CoreEntryId);
    }

    [Fact]
    public void FuelStallTutorial_FiresEvenWhileCoreDialogueUnread()
    {
        // 정류장과 무관한 트리거(연료 정지 튜토리얼)는 D7 예외로 바로 뜬다
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차: 베르너, 안 읽음
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);

        Assert.True(Dev.DevJumps.TriggerFuelStall(session));
        Assert.Contains("ch0_first_stall_tutorial", session.Story.PendingCutsceneIds);
        Assert.True(session.Story.TryPeekCutscene(CutsceneDisplayMode.Forced, out var tutorial));
        Assert.Equal("ch0_first_stall_tutorial", tutorial!.SourceId);
    }

    [Fact]
    public void FinalStepDeliveredButUnread_SaveRestore_StaysIncomplete_CompletesWithRewardOnRead()
    {
        var session = StartCh0();
        AdvanceReadingUntilDelivered(session, "ch0_story_1#step3");
        int stops = session.Simulation.SectionStops;

        var json = SnapshotJson.Serialize(session.CaptureSnapshot(DateTimeOffset.UtcNow));
        var restored = GameSession.FromSnapshot(SnapshotJson.Deserialize(json), new[] { LoadStoryCh0() });

        Assert.DoesNotContain("ch0_story_1", restored.Story.CompletedStoryIds);
        Assert.DoesNotContain("mat_joy_letter", restored.Story.CollectedMaterials);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 3, false), restored.Story.GetActiveStory(0));
        Assert.Equal(1, restored.Story.PendingStoryDialogueCount);

        Assert.True(restored.AcknowledgeBubble("ch0_story_1#step3"));
        Assert.Contains("ch0_story_1", restored.Story.CompletedStoryIds);
        Assert.Contains("mat_joy_letter", restored.Story.CollectedMaterials);
        Assert.Equal(2, restored.Story.MemoryFragments);
        Assert.Equal(stops, restored.Story.CaptureSnapshot().ChapterProgress["ch0"].StoryConfirmedAtStop["ch0_story_1"]);
    }

    [Fact]
    public void MarkAllJournalRead_ConfirmsPendingStoryStep()
    {
        var session = StartCh0();
        AdvanceReadingUntilDelivered(session, "ch0_story_1#step3");
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);

        session.MarkAllJournalRead();
        Assert.Equal(0, session.Story.PendingStoryDialogueCount);
        Assert.Contains("ch0_story_1", session.Story.CompletedStoryIds);
        Assert.Contains("mat_joy_letter", session.Story.CollectedMaterials);

        // 일지에서 항목 하나를 직접 읽어도 확인 경로를 탄다
        var other = StartCh0();
        AdvanceUntilNextStop(other);
        Assert.True(other.MarkJournalRead("ch0_story_1#step1"));
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, true), other.Story.GetActiveStory(0));
        Assert.Equal(0, other.Story.PendingStoryDialogueCount);
    }

    [Fact]
    public void CodexStoryStepCondition_OpensOnlyForReadSteps()
    {
        var catalog = new CodexCatalog(CodexLoader.LoadFromJson(File.ReadAllText(CodexCh0Path)));
        var session = StartCh0(catalog);

        AdvanceUntilNextStop(session); // 1정차: 단계 1 전달, 아직 안 읽음
        Assert.False(session.Story.HasReachedStoryStep("ch0_story_1", 1));
        Assert.False(catalog.IsUnlocked("codex_art_mail_bundle", session.Story)); // 단계 1 조건
        session.AcknowledgeBubble("ch0_story_1#step1");
        Assert.True(session.Story.HasReachedStoryStep("ch0_story_1", 1));
        Assert.True(catalog.IsUnlocked("codex_art_mail_bundle", session.Story));

        AdvanceReadingUntilDelivered(session, "ch0_story_1#step2");
        Assert.False(session.Story.HasReachedStoryStep("ch0_story_1", 2));
        session.AcknowledgeBubble("ch0_story_1#step2");
        Assert.True(session.Story.HasReachedStoryStep("ch0_story_1", 2));
    }

    [Fact]
    public void AmbientTierPassengerStory_ConfirmsAndRewardsOnArrival_WithoutBlockingD7()
    {
        var chapter = new StoryChapterData
        {
            ChapterId = "ch_amb",
            Section = 0,
            Title = "테스트 장",
            Events = new List<StoryEventDef>
            {
                new()
                {
                    Id = "ev_core_1",
                    Kind = NarrativeKind.Bubble,
                    Title = "핵심 대화",
                    Priority = 80,
                    Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnStationArrival, Section = 0, MinSectionStops = 1 },
                    Lines = new List<DialogueLine> { new() { Speaker = "narrator", Text = "핵심" } },
                },
            },
            PassengerStories = new List<PassengerStoryDef>
            {
                new()
                {
                    Id = "st_amb",
                    Title = "일상 사연",
                    PassengerName = "행인",
                    StartAtSectionStop = 1,
                    Presentation = DialoguePresentation.Ambient,
                    Steps = new List<PassengerStoryStepDef>
                    {
                        new()
                        {
                            StepIndex = 1,
                            Lines = new List<DialogueLine> { new() { Speaker = "passenger", Text = "1단계" } },
                        },
                        new()
                        {
                            StepIndex = 2,
                            IsFarewell = true,
                            Lines = new List<DialogueLine> { new() { Speaker = "passenger", Text = "2단계" } },
                            Effects = new List<StoryEffectDef>
                            {
                                new() { Type = StoryEffectType.GrantMemoryFragments, Amount = 2 },
                                new() { Type = StoryEffectType.GrantMaterial, TargetId = "mat_amb" },
                            },
                        },
                    },
                },
            },
        };

        var session = GameSession.CreateNew(chapter);
        session.Start();

        // 1정차: 핵심 대화(ev_core_1)와 일상 등급 사연 1단계가 함께 처리된다. 사연 1단계는 도착 즉시 읽음·확인.
        AdvanceUntilNextStop(session);
        Assert.Equal("ev_core_1", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);
        Assert.Equal(new ActiveStoryProgress("st_amb", 1, true), session.Story.GetActiveStory(0));
        Assert.True(session.Story.Journal.Single(j => j.EntryId == "st_amb#step1").IsRead);

        // ev_core_1을 읽지 않아 D7 대기 중이어도 일상 등급 사연 2단계는 막히지 않고 도착 즉시 완료·보상 지급
        AdvanceUntilNextStop(session);
        Assert.False(session.Story.LastStationArrivalResult!.HasCoreDialogue);
        Assert.Contains("st_amb", session.Story.CompletedStoryIds);
        Assert.Equal(2, session.Story.MemoryFragments);
        Assert.Contains("mat_amb", session.Story.CollectedMaterials);
        Assert.Equal(2, session.Story.CaptureSnapshot().ChapterProgress["ch_amb"].StoryConfirmedAtStop["st_amb"]);
    }

    [Fact]
    public void CutsceneArrivalEvent_BlocksNextCoreDialogueUntilCompleted_AndDevJumpClearsIt()
    {
        static StoryChapterData MakeChapter() => new()
        {
            ChapterId = "ch_cut",
            Section = 0,
            Title = "컷신 D7 테스트",
            Events = new List<StoryEventDef>
            {
                new()
                {
                    Id = "ev_cut",
                    Kind = NarrativeKind.Cutscene,
                    DisplayMode = CutsceneDisplayMode.Notification,
                    Title = "도착 컷신",
                    Priority = 90,
                    Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnStationArrival, Section = 0, MinSectionStops = 1 },
                    Lines = new List<DialogueLine> { new() { Speaker = "narrator", Text = "컷신" } },
                },
                new()
                {
                    Id = "ev_next",
                    Kind = NarrativeKind.Bubble,
                    Title = "다음 핵심 대화",
                    Priority = 80,
                    Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnStationArrival, Section = 0, MinSectionStops = 2 },
                    Lines = new List<DialogueLine> { new() { Speaker = "narrator", Text = "다음" } },
                },
            },
        };

        var session = GameSession.CreateNew(MakeChapter());
        session.Start();

        AdvanceUntilNextStop(session); // 1정차: 컷신 발동 + D7 대기 설정
        Assert.Equal("ev_cut", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Contains("ev_cut", session.Story.PendingCutsceneIds);

        AdvanceUntilNextStop(session); // 2정차: 컷신 미완료라 D7 대기 → ev_next 미발동
        Assert.False(session.Story.LastStationArrivalResult!.HasCoreDialogue);
        Assert.DoesNotContain("ev_next", session.Story.FiredEventIds);

        Assert.True(session.CompleteCutscene("ev_cut"));
        AdvanceUntilNextStop(session); // 3정차: 컷신 완료 뒤 ev_next 발동
        Assert.Equal("ev_next", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Contains("ev_next", session.Story.FiredEventIds);

        // #2 회귀: 개발 점프도 컷신 채널 D7 대기를 풀고 다음 핵심 대화까지 도달한다
        var jumpSession = GameSession.CreateNew(MakeChapter());
        jumpSession.Start();
        AdvanceUntilNextStop(jumpSession); // 1정차: ev_cut 대기
        Assert.True(Dev.DevJumps.JumpToNextStoryStop(jumpSession));
        Assert.Equal("ev_next", jumpSession.Story.LastStationArrivalResult?.CoreEntryId);
    }

    [Fact]
    public void AfterEventConfirmed_WithStopsAfterConfirmAtLeastTwo_WaitsExactGapViaCompleteCutscene()
    {
        var chapter = new StoryChapterData
        {
            ChapterId = "ch_gap",
            Section = 0,
            Title = "간격 테스트",
            Events = new List<StoryEventDef>
            {
                new()
                {
                    Id = "ev_cut",
                    Kind = NarrativeKind.Cutscene,
                    DisplayMode = CutsceneDisplayMode.Notification,
                    Title = "선행 컷신",
                    Priority = 90,
                    Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnStationArrival, Section = 0, MinSectionStops = 1 },
                    Lines = new List<DialogueLine> { new() { Speaker = "narrator", Text = "선행" } },
                },
                new()
                {
                    Id = "ev_follow",
                    Kind = NarrativeKind.Bubble,
                    Title = "후속 이벤트",
                    Priority = 80,
                    Trigger = new StoryTriggerDef
                    {
                        Type = StoryTriggerType.OnStationArrival,
                        Section = 0,
                        AfterEventConfirmed = "ev_cut",
                        StopsAfterConfirm = 3,
                    },
                    Lines = new List<DialogueLine> { new() { Speaker = "narrator", Text = "후속" } },
                },
            },
        };

        var session = GameSession.CreateNew(chapter);
        session.Start();

        AdvanceUntilNextStop(session); // 1정차: ev_cut 발동
        Assert.Equal("ev_cut", session.Story.LastStationArrivalResult?.CoreEntryId);
        AdvanceUntilNextStop(session); // 2정차: 아직 안 읽음
        Assert.Equal(2, session.Simulation.SectionStops);
        Assert.True(session.CompleteCutscene("ev_cut")); // 2정차에서 완료 → EventConfirmedAtStop["ev_cut"] = 2
        Assert.Equal(2, session.Story.CaptureSnapshot().ChapterProgress["ch_gap"].EventConfirmedAtStop["ev_cut"]);

        // 3·4정차는 2 + 3 = 5 미만이라 발동하지 않는다
        AdvanceUntilNextStop(session);
        Assert.DoesNotContain("ev_follow", session.Story.FiredEventIds);
        AdvanceUntilNextStop(session);
        Assert.DoesNotContain("ev_follow", session.Story.FiredEventIds);

        // 5정차에서 정확히 발동
        AdvanceUntilNextStop(session);
        Assert.Equal(5, session.Simulation.SectionStops);
        Assert.Equal("ev_follow", session.Story.LastStationArrivalResult?.CoreEntryId);
    }

    [Fact]
    public void CompletedStoryWithoutConfirmedAtStop_RestoresWithZeroFallback_AndUnblocksNextEvents()
    {
        var session = StartCh0();
        AdvanceReadingUntilDelivered(session, "ch0_story_1#step3");
        ConfirmAll(session);
        Assert.Contains("ch0_story_1", session.Story.CompletedStoryIds);

        // StoryConfirmedAtStop이 비어 있는 구 스냅샷·축소 복원 상태를 시뮬레이션
        var snap = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        var ch0Prog = snap.Story.ChapterProgress["ch0"];
        var clearedSnap = snap with
        {
            Story = snap.Story with
            {
                ChapterProgress = new Dictionary<string, ChapterProgressSnapshot>(snap.Story.ChapterProgress)
                {
                    ["ch0"] = ch0Prog with { StoryConfirmedAtStop = new Dictionary<string, int>() },
                },
            },
        };

        var restored = GameSession.FromSnapshot(clearedSnap, new[] { LoadStoryCh0() });
        // 확인 정차 기록이 없어도 0 폴백으로 ch0_clara_join(클라라 합류, 등급 0)와 ch0_foreshadow_1(전조 1, 등급 1)이 차례로 막히지 않고 발동
        AdvanceUntilNextStop(restored);
        Assert.Equal("ch0_clara_join", restored.Story.LastStationArrivalResult?.CoreEntryId);
        ConfirmAll(restored);
        AdvanceUntilNextStop(restored);
        Assert.Equal("ch0_foreshadow_1", restored.Story.LastStationArrivalResult?.CoreEntryId);
        ConfirmAll(restored);

        // 이어서 사연 2(0 + 3 + 1 <= 현재 정차, 단 startAtSectionStop 7 이후)도 막히지 않고 시작
        while (restored.Simulation.SectionStops < 7 || restored.Story.GetActiveStory(0) is null)
        {
            ConfirmAll(restored);
            AdvanceUntilNextStop(restored);
            if (restored.Simulation.SectionStops > 12) break;
        }
        Assert.Equal(new ActiveStoryProgress("ch0_story_2", 1, false), restored.Story.GetActiveStory(0));
    }

    [Fact]
    public void RestoreSnapshot_Defenses_RecoversMissingPendingCoreBubble_UnblocksNullSim_AndRecordsShrunkStop()
    {
        // (1) PendingCoreEntryId가 미읽음 일반 대화인데 PendingStoryDialogueIds에서 빠진 스냅샷 → 큐 자동 복구
        var session = StartCh0();
        AdvanceUntilNextStop(session); // 1정차: ch0_story_1#step1
        var snap = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        var missingQueueSnap = snap with
        {
            Story = snap.Story with { PendingStoryDialogueIds = new List<string>() },
        };
        var restored = GameSession.FromSnapshot(missingQueueSnap, new[] { LoadStoryCh0() });
        Assert.Equal(1, restored.Story.PendingStoryDialogueCount);
        Assert.True(restored.Story.IsPendingStoryDialogue("ch0_story_1#step1"));

        // (2) sim == null 단독 RestoreSnapshot에서도 일지가 이미 읽음인 미확인 ActiveStory 교착 방지 동작
        var readJournalStorySnap = snap.Story with
        {
            Journal = snap.Story.Journal.Select(j => j with { IsRead = true }).ToList(),
        };
        var standalone = new StoryEngine(new[] { LoadStoryCh0() });
        standalone.RestoreSnapshot(readJournalStorySnap);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1, true), standalone.GetActiveStory(0));

        // (3) 대본 축소(단계 수 4 → 2)로 복원 중 완료될 때 sim이 있으면 StoryConfirmedAtStop에 현재 정차 기록
        var ch0 = LoadStoryCh0();
        AdvanceReadingUntilDelivered(session, "ch0_story_1#step3");
        int stopAtStep3 = session.Simulation.SectionStops;
        var step3Snap = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        var shrunkStory1 = ch0.PassengerStories[0] with { Steps = ch0.PassengerStories[0].Steps.Take(2).ToList() };
        var shrunkChapter = ch0 with
        {
            PassengerStories = new List<PassengerStoryDef> { shrunkStory1 }
                .Concat(ch0.PassengerStories.Skip(1)).ToList(),
        };
        var shrunkRestored = GameSession.FromSnapshot(step3Snap, new[] { shrunkChapter });
        Assert.Contains("ch0_story_1", shrunkRestored.Story.CompletedStoryIds);
        Assert.Equal(stopAtStep3, shrunkRestored.Story.CaptureSnapshot().ChapterProgress["ch0"].StoryConfirmedAtStop["ch0_story_1"]);
    }
}
