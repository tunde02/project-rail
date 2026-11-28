using DesktopRail.Core;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

public class StoryEngineTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static string StoryCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");

    private static StoryChapterData LoadChapter0() =>
        StoryScriptLoader.LoadFromJson(File.ReadAllText(StoryCh0Path));

    private static void ConfirmAll(GameSession session)
    {
        while (session.Story.TryPeekBubble(out var bubble) && bubble is not null)
            session.AcknowledgeBubble(bubble.EntryId);
    }

    /// <summary>도착할 때마다 대화를 읽으며(제때 읽는 사용자) 지정한 구간 정차까지 간다. 마지막 도착의 대화는 읽지 않고 남긴다.</summary>
    private static void AdvanceReadingToSectionStop(GameSession session, int sectionStops)
    {
        int guard = 0;
        while (session.Simulation.SectionStops < sectionStops && guard++ < 5000)
        {
            ConfirmAll(session);
            int before = session.Simulation.SectionStops;
            while (session.Simulation.SectionStops == before && guard++ < 5000)
                session.Advance(10.0, NoBuff);
        }
        Assert.Equal(sectionStops, session.Simulation.SectionStops);
    }

    [Trait("Category", "Data")]
    [Fact]
    public void StoryCh0Json_LoadsCleanlyAndMatchesEconomyRulesCanonicalSchedule()
    {
        Assert.True(File.Exists(StoryCh0Path), $"Expected copied script at {StoryCh0Path}");
        var ch0 = LoadChapter0();

        Assert.Equal("ch0", ch0.ChapterId);
        Assert.Equal(0, ch0.Section);
        Assert.False(ch0.IsDraft);
        Assert.DoesNotContain("[초안]", ch0.Title);
        Assert.All(ch0.Events, e => Assert.DoesNotContain("[초안]", e.Title));
        Assert.All(ch0.PassengerStories, s => Assert.DoesNotContain("[초안]", s.Title));

        // M-3 / 테스트 공백 #6: EconomyRules 단일 권위 일정 정합 단언
        Assert.Equal(EconomyRules.SectionCoreStoryCounts[0], ch0.PassengerStories.Count);
        Assert.All(ch0.PassengerStories, s => Assert.Equal(EconomyRules.SectionStoryLengths[0], s.Steps.Count));
        Assert.Equal(new[] { 1, 9 }, ch0.PassengerStories.Select(s => s.StartAtSectionStop).ToArray());
        var lastStory = ch0.PassengerStories[^1];
        Assert.Equal(EconomyRules.RequiredSectionStops(0), lastStory.StartAtSectionStop + lastStory.Steps.Count - 1);
        // PHASE3E_TECH 3.3절 + D8(C-1): 전조 1은 사연 1 확인 + 4정차, 클라라 합류(전조 2)는 사연 1 확인 다음 정류장
        var foreshadow1 = ch0.Events.Single(e => e.Id == "ch0_foreshadow_1");
        Assert.Equal("ch0_story_1", foreshadow1.Trigger.AfterStoryConfirmed);
        Assert.Equal(4, foreshadow1.Trigger.StopsAfterConfirm);
        var claraJoin = ch0.Events.Single(e => e.Id == "ch0_foreshadow_2");
        Assert.Equal("ch0_story_1", claraJoin.Trigger.AfterStoryConfirmed);
        Assert.Equal(1, claraJoin.Trigger.StopsAfterConfirm);
        Assert.Contains(claraJoin.Effects, e => e.Type == StoryEffectType.AddCrew && e.TargetId == "crew_ch0_mid");
        // 2026-11-27 오너 실기 피드백: 루카는 2정차에서 만나고(합류 없음), 만남을 읽은 다음 정류장에서 합류
        var lukaMeet = ch0.Events.Single(e => e.Id == "ch0_luka_meet");
        Assert.Equal(2, lukaMeet.Trigger.MinSectionStops);
        Assert.DoesNotContain(lukaMeet.Effects, e => e.Type == StoryEffectType.AddCrew);
        var lukaJoin = ch0.Events.Single(e => e.Id == "ch0_first_crew");
        Assert.Equal("ch0_luka_meet", lukaJoin.Trigger.AfterEventConfirmed);
        Assert.Equal(1, lukaJoin.Trigger.StopsAfterConfirm);
        Assert.Contains(lukaJoin.Effects, e => e.Type == StoryEffectType.AddCrew && e.TargetId == "crew_ch0_first");
        Assert.All(new[] { foreshadow1, claraJoin }, e =>
        {
            Assert.Null(e.Trigger.MaxSectionStops);
            Assert.False(e.Trigger.SkipRetroactiveOnRestore);
        });

        // L-9: 도달 불가 joy_unlocked 앰비언트 태그 없음
        Assert.DoesNotContain(ch0.AmbientPools.SelectMany(p => p.Entries), e => e.GirlStates.Contains("joy_unlocked"));
        Assert.True(ch0.AmbientPools.Sum(p => p.Entries.Count) >= 14);
        Assert.Empty(StoryScriptLoader.Validate(ch0));
    }

    [Trait("Category", "Data")]
    [Fact]
    public void StoryScriptLoader_DetectsEconomyMismatchScheduleDriftNullFieldsAndOverlap()
    {
        var valid = LoadChapter0();

        // M1: EconomyRules 톱니 비용 불일치 검출
        var badCost = valid with
        {
            Emotion = valid.Emotion! with { TunerGearCost = 999.0 },
        };
        Assert.Contains(StoryScriptLoader.Validate(badCost), e => e.Contains("tunerGearCost"));

        // M-3: 사연 수 축소(1개) 검출
        var fewerStories = valid with
        {
            PassengerStories = valid.PassengerStories.Take(1).ToList(),
        };
        Assert.Contains(StoryScriptLoader.Validate(fewerStories), e => e.Contains("SectionCoreStoryCounts"));

        // 3.3절: 장마다 승무원 합류 이벤트(addCrew 효과)가 하나 이상 있어야 한다
        var noCrewJoin = valid with
        {
            Events = valid.Events.Where(e => !e.Effects.Any(f => f.Type == StoryEffectType.AddCrew)).ToList(),
        };
        Assert.Contains(StoryScriptLoader.Validate(noCrewJoin), e => e.Contains("crew join"));

        // 3.3절: 사연 확인 트리거는 같은 장의 사연을 참조하고 stopsAfterConfirm >= 1이어야 한다
        var confirmEvents = valid.Events.ToList();
        int f2Idx = confirmEvents.FindIndex(e => e.Id == "ch0_foreshadow_2");
        confirmEvents[f2Idx] = confirmEvents[f2Idx] with
        {
            Trigger = confirmEvents[f2Idx].Trigger with { AfterStoryConfirmed = "ghost_story", StopsAfterConfirm = 0 },
        };
        var badConfirm = StoryScriptLoader.Validate(valid with { Events = confirmEvents });
        Assert.Contains(badConfirm, e => e.Contains("afterStoryConfirmed"));
        Assert.Contains(badConfirm, e => e.Contains("stopsAfterConfirm"));

        // 이벤트 확인 트리거: 같은 장의 다른 이벤트를 참조해야 하고, 사연 확인 트리거와 함께 쓸 수 없다
        var eventConfirm = valid.Events.ToList();
        int joinIdx = eventConfirm.FindIndex(e => e.Id == "ch0_first_crew");
        eventConfirm[joinIdx] = eventConfirm[joinIdx] with
        {
            Trigger = eventConfirm[joinIdx].Trigger with { AfterEventConfirmed = "ghost_event" },
        };
        Assert.Contains(StoryScriptLoader.Validate(valid with { Events = eventConfirm }), e => e.Contains("afterEventConfirmed references"));
        eventConfirm[joinIdx] = eventConfirm[joinIdx] with
        {
            Trigger = eventConfirm[joinIdx].Trigger with { AfterEventConfirmed = "ch0_first_crew" },
        };
        Assert.Contains(StoryScriptLoader.Validate(valid with { Events = eventConfirm }), e => e.Contains("itself"));
        eventConfirm[joinIdx] = eventConfirm[joinIdx] with
        {
            Trigger = eventConfirm[joinIdx].Trigger with { AfterEventConfirmed = "ch0_luka_meet", AfterStoryConfirmed = "ch0_story_1" },
        };
        Assert.Contains(StoryScriptLoader.Validate(valid with { Events = eventConfirm }), e => e.Contains("both"));

        // L-6: null trigger JSON도 NRE 대신 검증 오류로 반환
        string nullTriggerJson = """
        {
          "schemaVersion": 1, "chapterId": "bad", "section": 0, "title": "bad",
          "events": [{ "id": "e1", "title": "t", "trigger": null, "lines": [{ "speaker": "girl", "text": "hi" }] }]
        }
        """;
        var ex = Assert.Throws<InvalidDataException>(() => StoryScriptLoader.LoadFromJson(nullTriggerJson, validateEconomySchedule: false));
        Assert.Contains("trigger must not be null", ex.Message);

        // L8: 사연 일정 겹침 검출
        var stories = valid.PassengerStories.ToList();
        stories[1] = stories[1] with { StartAtSectionStop = 4 }; // story_1(1..4)과 겹침
        var overlapping = valid with { PassengerStories = stories };
        Assert.Contains(StoryScriptLoader.Validate(overlapping), e => e.Contains("overlap"));

        // L8: 정차 번호로 묶인 전조 이벤트와 사연 구간 충돌 검출(사연 확인 트리거 전조는 정차 번호가 정해지지 않아 검사하지 않는다)
        var events = valid.Events.ToList();
        int fIdx = events.FindIndex(e => e.Id == "ch0_foreshadow_1");
        events[fIdx] = events[fIdx] with { Trigger = events[fIdx].Trigger with { AfterStoryConfirmed = null, MinSectionStops = 2 } };
        var colliding = valid with { Events = events };
        Assert.Contains(StoryScriptLoader.Validate(colliding), e => e.Contains("collides"));

        // L7: emotion과 climax 이벤트에 girlStateAfter 중복 검출
        var eventsDup = valid.Events.ToList();
        int cIdx = eventsDup.FindIndex(e => e.Id == "ch0_joy_climax");
        eventsDup[cIdx] = eventsDup[cIdx] with { GirlStateAfter = "joy_unlocked" };
        var dupMood = valid with { Events = eventsDup };
        Assert.Contains(StoryScriptLoader.Validate(dupMood), e => e.Contains("girlStateAfter"));
    }

    [Fact]
    public void CutsceneQueues_DistinguishForcedVsNotificationAndPersistPendingAcrossRestore()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();

        // 오프닝은 Forced 컷신, 비파괴 Peek로 여러 번 조회해도 유실 안 됨(H3, M7)
        Assert.True(session.Story.TryPeekCutscene(out var opening1));
        Assert.True(session.Story.TryPeekCutscene(out var opening2));
        Assert.Equal("ch0_opening", opening1!.SourceId);
        Assert.Equal(CutsceneDisplayMode.Forced, opening1.DisplayMode);
        Assert.Equal(opening1.EntryId, opening2!.EntryId);
        Assert.Contains("ch0_opening", session.Story.PendingCutsceneIds);

        // 오프닝 미완료 상태에서 저장→복원해도 PendingCutsceneIds에서 자동 복구(M7)
        var now = DateTimeOffset.UtcNow;
        var snap = session.CaptureSnapshot(now);
        var restored = GameSession.FromSnapshot(snap, new[] { ch0 });
        restored.SettleOffline(now);
        Assert.True(restored.Story.TryPeekCutscene(out var restoredOpening));
        Assert.Equal("ch0_opening", restoredOpening!.SourceId);

        // 완료 처리 시 큐·PendingCutsceneIds 제거 + 일지 읽음 처리
        Assert.True(restored.Story.CompleteCutscene("ch0_opening"));
        Assert.False(restored.Story.TryPeekCutscene(out _));
        Assert.DoesNotContain("ch0_opening", restored.Story.PendingCutsceneIds);
        Assert.Equal(0, restored.Story.UnreadJournalCount);

        // 첫 연료 부족 정지 튜토리얼도 Forced 컷신
        restored.Simulation.GrantResources(100_000, 100_000);
        for (int i = 0; i < 4; i++) Assert.True(restored.Simulation.TryUpgrade(ZoneType.Engine));
        restored.Simulation.SetFuelTank(0);
        restored.Advance(60.0, NoBuff);
        Assert.True(restored.Story.TryPeekCutscene(out var stallTut));
        Assert.Equal("ch0_first_stall_tutorial", stallTut!.SourceId);
        Assert.Equal(NarrativeKind.Tutorial, stallTut.Kind);
        Assert.Equal(CutsceneDisplayMode.Forced, stallTut.DisplayMode);
    }

    [Fact]
    public void AwayMode_LogsToJournalOnlyWithoutConsumingAlertCooldownWithin600sWindow()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");

        // 오프닝 직후 t=0에서 쿨다운 시작
        Assert.Equal(0.0, session.Story.CaptureSnapshot().LastAlertElapsedSeconds, 1e-6);

        // M-4: 부재 모드에서 t=605s 첫 역 도착 + 연료 정지 튜토리얼(L-7)이 발생해도 쿨다운(LastAlertElapsedSeconds=0) 비소비
        session.SetAway(true);
        session.Advance(605.0, NoBuff);
        Assert.Equal(1, session.Simulation.SectionStops);
        // 피드백 2차(15.2절): 부재 중 도착한 스토리 대화는 무음으로 대기열에 쌓였다가 복귀 뒤 알림으로 확인받는다.
        Assert.Equal(1, session.Story.PendingBubbleCount);
        Assert.True(session.Story.TryPeekBubble(out var awayBubble));
        Assert.False(awayBubble!.PlayAlertSound);
        Assert.True(session.Story.UnreadJournalCount >= 1);
        Assert.Equal(0.0, session.Story.CaptureSnapshot().LastAlertElapsedSeconds, 1e-6);

        // 부재 해제 후 사용자가 대기 중이던 대화를 확인
        session.SetAway(false);
        Assert.True(session.AcknowledgeBubble(awayBubble.EntryId));

        // 부재 해제 후 600초 쿨다운 창 안(t=605+300=905s, 부재 중 소비했더라면 무음이었을 시점)에 비바이패스 정차 발생 → 소리 정상 재생
        session.SetAway(false);
        session.Advance(300.0, NoBuff);
        var syntheticArrival = new StationArrivalEventArgs(
            0, 2, 2, 1, new StationArrivalSummary("노을빛 아치 정류장", 10, 0, 0.6, 1.0));
        session.Story.OnStationArrived(session.Simulation, syntheticArrival);

        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.True(bubble!.PlayAlertSound);
        Assert.Equal(session.Simulation.ElapsedSeconds, session.Story.CaptureSnapshot().LastAlertElapsedSeconds, 1e-6);
        Assert.True(session.AcknowledgeBubble(bubble.EntryId));

        // 직후 100초 뒤(600초 창 내부) 비바이패스 도착은 쿨다운 적용되어 무음 확인
        session.Advance(100.0, NoBuff);
        var withinCooldownArrival = new StationArrivalEventArgs(
            0, 3, 3, 2, new StationArrivalSummary("황동 종탑 중앙역", 10, 0, 0.9, 1.0));
        session.Story.OnStationArrived(session.Simulation, withinCooldownArrival);
        Assert.True(session.Story.TryPeekBubble(out var quietBubble));
        Assert.False(quietBubble!.PlayAlertSound);
    }

    [Fact]
    public void LargeSingleAdvance_PreservesLukaFreeFirstCrewOrderAndCarriesOverAcrossSectionAdvance()
    {
        // H-1 / 테스트 공백 #1: 큰 dt(36,000초) 단일 호출에서도 순서가 지켜진다.
        // 루카는 2정차에서 만나고 그 대화를 읽은 다음 정류장에서, 클라라는 사연 2를 읽은 다음 정류장에서 합류하므로
        // 읽지 않고 달리기만 하면 아무도 합류하지 않는다. 만남을 읽으면 다음 도착에서 루카가 무료로 자동 배치된다.
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");

        session.Advance(36_000.0, NoBuff);
        Assert.Empty(session.Simulation.Crew);
        Assert.True(session.Story.IsPendingStoryDialogue("ch0_story_1#step1")); // D7: 이것을 읽기 전엔 만남도 없다

        session.MarkAllJournalRead();
        session.Advance(36_000.0, NoBuff);
        Assert.Empty(session.Simulation.Crew);
        Assert.True(session.Story.IsPendingStoryDialogue("ch0_luka_meet"));

        Assert.True(session.MarkJournalRead("ch0_luka_meet"));
        session.Advance(36_000.0, NoBuff);

        var luka = session.Simulation.Crew.Single(c => c.Id == "crew_ch0_first");
        Assert.True(luka.IsAssigned);
        Assert.True(luka.IsPlacementSettled);
        Assert.DoesNotContain(session.Simulation.Crew, c => c.Id == "crew_ch0_mid");
        Assert.Equal(0.0, session.Simulation.NextStoryCrewPlacementCost, 1e-6);
        // H-1 실증 2(1시간 전 구간 이동 뒤 3600초 합류)는 첫 승무원이 시간 트리거였을 때의 회귀다.
        // 2026-11-27부터 0구간 2정차 도착 트리거라, 정상 플레이에서는 2정차 전에 0구간을 떠날 수 없어 뺐다.
    }

    [Fact]
    public void MidStorySaveRestore_ResumesExactNextStepAndRecoversZeroStepCorruption()
    {
        // 테스트 공백 #2: 원본 대본에서 사연 1 step 2 저장 → 복원 → step 3 → step 4 배웅 + 보상 정확 지급
        // PHASE3E_TECH 3.4절: 2정차 루카 만남, 3정차 루카 합류에 밀려 step 2는 4정차, 확인한 뒤 다음 도착에서 다음 단계
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");

        AdvanceReadingToSectionStop(session, 4);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 2), session.Story.GetActiveStory(0));

        string json = SnapshotJson.Serialize(session.CaptureSnapshot(DateTimeOffset.UtcNow));
        var restored = GameSession.FromSnapshot(SnapshotJson.Deserialize(json), new[] { ch0 });
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 2), restored.Story.GetActiveStory(0));

        AdvanceReadingToSectionStop(restored, 5);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 3), restored.Story.GetActiveStory(0));

        AdvanceReadingToSectionStop(restored, 6);
        ConfirmAll(restored);
        Assert.Contains("ch0_story_1", restored.Story.CompletedStoryIds);
        Assert.Contains("mat_joy_letter", restored.Story.CollectedMaterials);
        Assert.Null(restored.Story.GetActiveStory(0));

        // L-4: CurrentStep=0(손상) 복원 시 1단계를 건너뛰지 않고 ActiveStory=null로 안전 복구
        var corrupt = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        corrupt.Story.ChapterProgress["ch0"] = new ChapterProgressSnapshot
        {
            ActiveStory = new ActiveStoryProgress("ch0_story_1", 0),
        };
        var recovered = GameSession.FromSnapshot(corrupt, new[] { ch0 });
        Assert.Null(recovered.Story.GetActiveStory(0));
    }

    [Fact]
    public void RestoreSnapshot_ReconcilesEditedScriptWithoutSoftLockOrRetroactiveFire()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");

        // 사연 1 진행 중(step 3)까지 도달 후 스냅샷 저장(2·3정차 루카 만남·합류에 밀려 step 3은 5정차)
        AdvanceReadingToSectionStop(session, 5);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 3), session.Story.GetActiveStory(0));
        var snap = session.CaptureSnapshot(DateTimeOffset.UtcNow);

        // 대본 수정 시뮬레이션(M3):
        // (1) 사연 1 스텝을 4→2로 축소 (저장된 CurrentStep=3이 스텝 수를 초과 → 자동 완료 + 재료 보전)
        // (2) 이미 지난 정차(12정차)에 대한 SkipRetroactiveOnRestore 전조 이벤트
        var editedStories = ch0.PassengerStories.ToList();
        var s1 = editedStories[0];
        editedStories[0] = s1 with
        {
            Steps = new()
            {
                s1.Steps[0],
                s1.Steps[1] with { IsFarewell = true, Effects = s1.Steps[3].Effects },
            },
        };
        // 사연 확인 트리거(3.3절)는 소급 방지를 쓰지 않으므로, 소급 방지 규칙은 정차 번호 트리거로 바꾼 전조로 확인한다
        var editedEvents = ch0.Events.ToList();
        int f1 = editedEvents.FindIndex(e => e.Id == "ch0_foreshadow_1");
        editedEvents[f1] = editedEvents[f1] with
        {
            Trigger = new StoryTriggerDef
            {
                Type = StoryTriggerType.OnStationArrival,
                Section = 0,
                MinSectionStops = 8,
                MaxSectionStops = 15,
                RequiredCompletedStories = new() { "ch0_story_1" },
                SkipRetroactiveOnRestore = true,
            },
        };
        var editedCh0 = ch0 with { PassengerStories = editedStories, Events = editedEvents };

        var snapAtStop12 = snap with
        {
            Train = snap.Train with { SectionStops = 12, TotalStops = 12 },
            Story = snap.Story with
            {
                PendingCutsceneIds = new() { "deleted_cutscene_id" },
            },
        };

        var restored = GameSession.FromSnapshot(snapAtStop12, new[] { editedCh0 });
        Assert.Contains("ch0_story_1", restored.Story.CompletedStoryIds);
        Assert.Contains("mat_joy_letter", restored.Story.CollectedMaterials); // 재료 보전 확인
        Assert.Null(restored.Story.GetActiveStory(0));
        Assert.Empty(restored.Story.PendingCutsceneIds); // 삭제된 컷신 ID 안전 폐기
        // SkipRetroactiveOnRestore=true인 ch0_foreshadow_1(minSectionStops=8)은 12정차 복원 시 소급 발동 방지
        Assert.Contains("ch0_foreshadow_1", restored.Story.FiredEventIds);

        // 발동 기록만 남을 뿐 말풍선·일지가 소급해서 생기지 않는다
        int journalBefore = restored.Story.Journal.Count;
        int bubblesBefore = restored.Story.PendingBubbleCount;
        restored.Advance(1.0, NoBuff);
        Assert.Equal(journalBefore, restored.Story.Journal.Count); // ID 문자열과 무관하게 소급 기록이 늘지 않음
        Assert.Equal(bubblesBefore, restored.Story.PendingBubbleCount);
        Assert.DoesNotContain(restored.Story.Journal, j => j.EntryId.Contains("ch0_foreshadow_1"));
        Assert.False(restored.Story.TryPeekBubble(out var retro) && retro!.EntryId.Contains("ch0_foreshadow_1"));
    }

    [Fact]
    public void StoryEngine_TryPeekCutsceneByDisplayMode_DoesNotStarveForcedBehindNotification_AndReadOnlyCollectionsCannotBeMutated()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");

        // 사연 2개 완료 → 기쁨 해금(Notification 컷신 Priority=200 큐 적재)
        int guard = 0;
        while (session.Story.CompletedStoryIds.Count < 2 && guard++ < 600)
        {
            session.Advance(60.0, NoBuff);
            ConfirmAll(session);
        }
        session.Simulation.GrantResources(0, EconomyRules.EmotionTunerCost(0));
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
        Assert.Equal("클라라", story1!.PassengerName);

        Assert.Single(restored.Story.GetLoadedChapters());
    }

    [Trait("Category", "Data")]
    [Fact]
    public void Chapter0VerticalSlice_EndToEndFromOpeningToJoyUnlockAndSection1()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();

        // 1. 오프닝 확인 및 완료
        Assert.True(session.Story.TryPeekCutscene(out var opening));
        Assert.Equal("ch0_opening", opening!.SourceId);
        Assert.True(session.Story.CompleteCutscene("ch0_opening"));
        Assert.Contains("opening_done", session.Story.Flags);

        // 2. 도착마다 대화를 읽으며 사연 2개 완료까지 진행(D8 C-1): 루카 만남 2 → 루카 합류 3 → 사연 1(클라라, 1·4·5·6)
        //    → 클라라 합류 7 → 전조 1 10 → 사연 2(마르타, 11~14). 0구간 14정차
        int guard = 0;
        while (session.Story.CompletedStoryIds.Count < 2 && guard++ < 600)
        {
            session.Advance(60.0, NoBuff);
            ConfirmAll(session);
        }

        Assert.Equal(14, session.Simulation.SectionStops);
        Assert.Equal(2, session.Story.CompletedStoryIds.Count);
        Assert.Equal(2, session.Story.CollectedMaterials.Count);
        Assert.Equal(5, session.Story.MemoryFragments); // 2 + 3
        Assert.Contains("ch0_foreshadow_1", session.Story.FiredEventIds);
        Assert.Contains("ch0_foreshadow_2", session.Story.FiredEventIds);
        Assert.Equal("stirring", session.Story.GirlMoodState); // 7정차 observing → 10정차 stirring

        // 3정차 첫 승무원 루카(무료 즉시 배치) + 7정차 클라라(합류 대기) 확인
        Assert.Contains(session.Simulation.Crew, c => c.Id == "crew_ch0_first" && c.IsAssigned && c.IsPlacementSettled);
        Assert.Contains(session.Simulation.Crew, c => c.Id == "crew_ch0_mid");

        // 3. 오너 결정 1: 14정차 사연 2 완료(배웅 확인) 즉시(조율 톱니 충족 시) 조율 가능
        session.Simulation.GrantResources(0, EconomyRules.EmotionTunerGears[0]);
        var tunerStatus = session.Story.GetEmotionTunerStatus(session.Simulation)!;
        Assert.Equal("joy", tunerStatus.EmotionId);
        Assert.Equal(EconomyRules.EmotionTunerGears[0], tunerStatus.RequiredGears, 1e-6);
        Assert.True(tunerStatus.CanUnlock);

        double gearsBefore = session.Simulation.Gears;
        var unlock = session.TryUnlockCurrentEmotion();
        Assert.True(unlock.Succeeded);
        Assert.True(unlock.SectionAdvanced);
        Assert.Equal(gearsBefore - EconomyRules.EmotionTunerGears[0], session.Simulation.Gears, 1e-4);
        Assert.Contains("joy", session.Story.UnlockedEmotionIds);
        Assert.Equal("joy_unlocked", session.Story.GirlMoodState);
        Assert.Contains(session.Simulation.Crew, c => c.Id == "crew_ch0_joy"); // 마르타 합류

        // 4. 「기쁨」 클라이맥스(작은 생일 파티 연출)는 알림형 컷신으로 컷신 큐 단일 경로에만 1회 등록(H3, M7)
        Assert.Equal(1, session.Story.PendingCutsceneCount);
        Assert.True(session.Story.TryPeekCutscene(out var climax));
        Assert.Equal("ch0_joy_climax", climax!.SourceId);
        Assert.Equal(CutsceneDisplayMode.Notification, climax.DisplayMode);
        Assert.Contains(climax.Lines, l => l.Speaker == "scientist" && l.Text.Contains("기쁨"));
        Assert.Contains(climax.Lines, l => l.Speaker == "crew" && l.SpeakerName == "마르타" && l.Text.Contains("케이크"));
        Assert.Contains(climax.Lines, l => l.Speaker == "girl" && l.Mood == "smile");

        // 중복 해금 차단
        Assert.Equal(EmotionUnlockFailure.AlreadyUnlocked, session.Story.TryUnlockEmotion("joy", session.Simulation).Failure);

        // 5. 1구간 개통 확인 + 1구간 주행 중 0구간 앰비언트가 새어 나오지 않음(M8)
        Assert.Equal(1, session.Simulation.Section);
        Assert.Equal(1, session.Simulation.MaxUnlockedSection);
        Assert.Equal(0, session.Simulation.NextStationIndex);
        Assert.True(session.IsDirty);
        session.ClearDirty();

        session.Advance(2000.0, NoBuff);
        Assert.True(session.Simulation.SectionStops >= 1);
        Assert.Equal(0, session.Story.PendingBubbleCount); // 1구간 장 미로드 → 0구간 앰비언트 무누출
    }

    [Fact]
    public void FinalSectionEmotionUnlock_SucceedsWithoutAdvancingSection()
    {
        // L3: 6구간(사랑)은 CanAdvanceSection=false이므로 AdvanceSection 없이 정상 해금
        var ch6 = new StoryChapterData
        {
            SchemaVersion = 1,
            ChapterId = "ch6",
            Section = 6,
            Title = "에필로그 테스트",
            Emotion = new EmotionDef
            {
                Id = "love",
                Name = "사랑",
                RequiredStoryIds = new() { "s6" },
                RequiredMaterials = new() { "m6" },
                ClimaxEventId = "ev6",
                GirlStateAfter = "love_unlocked",
            },
            Events = new()
            {
                new StoryEventDef
                {
                    Id = "ev6",
                    Kind = NarrativeKind.Cutscene,
                    DisplayMode = CutsceneDisplayMode.Notification,
                    Title = "사랑 해금",
                    Trigger = new StoryTriggerDef { Type = StoryTriggerType.ManualOnly },
                    Lines = new() { new DialogueLine { Speaker = "girl", Text = "사랑을 알았습니다." } },
                },
            },
            PassengerStories = new()
            {
                new PassengerStoryDef
                {
                    Id = "s6",
                    Title = "마지막 사연",
                    PassengerName = "손님",
                    StartAtSectionStop = 1,
                    Steps = new()
                    {
                        new PassengerStoryStepDef
                        {
                            StepIndex = 1,
                            IsFarewell = true,
                            Lines = new() { new DialogueLine { Speaker = "passenger", Text = "안녕." } },
                            Effects = new() { new StoryEffectDef { Type = StoryEffectType.GrantMaterial, TargetId = "m6" } },
                        },
                    },
                },
            },
        };
        Assert.Empty(StoryScriptLoader.Validate(ch6, validateEconomySchedule: false));

        // L-1: 0구간에서 6구간 감정 'love' 해금 시도는 WrongSection으로 차단
        var wrongSecSim = new TrainSimulation(section: 0);
        wrongSecSim.GrantResources(0, 10_000);
        var multiStory = new StoryEngine(new[] { LoadChapter0(), ch6 });
        Assert.Equal(EmotionUnlockFailure.WrongSection, multiStory.TryUnlockEmotion("love", wrongSecSim).Failure);

        var sim = new TrainSimulation(section: 6);
        sim.GrantResources(0, EconomyRules.EmotionTunerCost(6));
        var story = new StoryEngine(ch6);
        var session = new GameSession(sim, story);

        // 1정차 완료
        session.Advance(EconomyRules.SectionDistances[6] * EconomyRules.BaseStopMinutes * 60.0 + 10.0, NoBuff);
        // M1·3.1절: 마지막 사연 대화를 확인해야 사연이 완료되어 조율할 수 있다.
        Assert.Equal(EmotionUnlockFailure.StoriesIncomplete, session.TryUnlockCurrentEmotion().Failure);
        ConfirmAll(session);
        var res = session.TryUnlockCurrentEmotion();
        Assert.True(res.Succeeded);
        Assert.False(res.SectionAdvanced);
        Assert.Equal(6, sim.Section);
        Assert.Contains("love", story.UnlockedEmotionIds);
    }
}
