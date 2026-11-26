using DesktopRail.Core;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

public class StoryEngineTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static string StoryCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");

    private static StoryChapterData LoadChapter0() =>
        StoryScriptLoader.LoadFromJson(File.ReadAllText(StoryCh0Path));

    [Trait("Category", "Data")]
    [Fact]
    public void StoryCh0Json_LoadsCleanlyAndMatchesEconomyRulesCanonicalSchedule()
    {
        Assert.True(File.Exists(StoryCh0Path), $"Expected copied script at {StoryCh0Path}");
        var ch0 = LoadChapter0();

        Assert.Equal("ch0", ch0.ChapterId);
        Assert.Equal(0, ch0.Section);
        Assert.True(ch0.IsDraft);
        Assert.Contains("[초안]", ch0.Title);

        // M-3 / 테스트 공백 #6: EconomyRules 단일 권위 일정 정합 단언
        Assert.Equal(EconomyRules.SectionCoreStoryCounts[0], ch0.PassengerStories.Count);
        Assert.All(ch0.PassengerStories, s => Assert.Equal(EconomyRules.SectionStoryLengths[0], s.Steps.Count));
        Assert.Equal(new[] { 1, 9, 17, 25 }, ch0.PassengerStories.Select(s => s.StartAtSectionStop).ToArray());
        var lastStory = ch0.PassengerStories[^1];
        Assert.Equal(EconomyRules.RequiredSectionStops(0), lastStory.StartAtSectionStop + lastStory.Steps.Count - 1);
        Assert.Contains(ch0.Events, e => e.Kind == NarrativeKind.Foreshadow && e.Trigger.MinSectionStops == EconomyRules.MidSectionForeshadowStop(0));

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

        // M-3: 사연 수 축소(3개) 검출
        var fewerStories = valid with
        {
            PassengerStories = valid.PassengerStories.Take(3).ToList(),
        };
        Assert.Contains(StoryScriptLoader.Validate(fewerStories), e => e.Contains("SectionCoreStoryCounts"));

        // M-3: 전조 16정차 누락 검출
        var noMidForeshadow = valid with
        {
            Events = valid.Events.Where(e => e.Id != "ch0_foreshadow_2").ToList(),
        };
        Assert.Contains(StoryScriptLoader.Validate(noMidForeshadow), e => e.Contains("MidSectionForeshadowStop"));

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

        // L8: 전조 이벤트 정차와 사연 구간 충돌 검출
        var events = valid.Events.ToList();
        int fIdx = events.FindIndex(e => e.Id == "ch0_foreshadow_1");
        events[fIdx] = events[fIdx] with { Trigger = events[fIdx].Trigger with { MinSectionStops = 2 } };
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
        for (int i = 0; i < 4; i++) Assert.True(restored.Simulation.TryUpgrade(ZoneType.Engine, 0));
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
        Assert.True(session.Story.AcknowledgeBubble(awayBubble.EntryId));

        // 부재 해제 후 600초 쿨다운 창 안(t=605+300=905s, 부재 중 소비했더라면 무음이었을 시점)에 비바이패스 정차 발생 → 소리 정상 재생
        session.SetAway(false);
        session.Advance(300.0, NoBuff);
        var syntheticArrival = new StationArrivalEventArgs(
            0, 2, 2, 1, new StationArrivalSummary("노을빛 아치 정류장", 10, 0, 0.6, 1.0));
        session.Story.OnStationArrived(session.Simulation, syntheticArrival);

        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.True(bubble!.PlayAlertSound);
        Assert.Equal(session.Simulation.ElapsedSeconds, session.Story.CaptureSnapshot().LastAlertElapsedSeconds, 1e-6);
        Assert.True(session.Story.AcknowledgeBubble(bubble.EntryId));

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
        // H-1 / 테스트 공백 #1: 큰 dt(36,000초) 단일 호출에서도 3600초 루카가 16정차 클라라보다 먼저 무료 자동 배치
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");

        session.Advance(36_000.0, NoBuff);

        var luka = session.Simulation.Crew.Single(c => c.Id == "crew_ch0_first");
        var clara = session.Simulation.Crew.Single(c => c.Id == "crew_ch0_mid");
        Assert.True(luka.IsAssigned);
        Assert.True(luka.IsPlacementSettled);
        Assert.False(clara.IsAssigned);
        Assert.False(clara.IsPlacementSettled);
        Assert.Equal(160.0, session.Simulation.NextStoryCrewPlacementCost, 1e-6);

        // H-1 실증 2 회귀: 1시간 전 구간 이동(0→1)이 일어나도 3600초 경과 시 루카가 영구 누락되지 않고 합류
        var earlyJump = GameSession.CreateNew(ch0);
        earlyJump.Start();
        earlyJump.Story.CompleteCutscene("ch0_opening");
        Assert.True(earlyJump.Simulation.AdvanceSection());
        Assert.Equal(1, earlyJump.Simulation.Section);
        earlyJump.Advance(3650.0, NoBuff);
        Assert.Contains(earlyJump.Simulation.Crew, c => c.Id == "crew_ch0_first" && c.IsAssigned);
    }

    [Fact]
    public void MidStorySaveRestore_ResumesExactNextStepAndRecoversZeroStepCorruption()
    {
        // 테스트 공백 #2: 원본 대본에서 사연 1 step 2 저장 → 복원 → step 3 → step 4 배웅 + 보상 정확 지급
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();
        session.Story.CompleteCutscene("ch0_opening");

        while (session.Simulation.SectionStops < 2)
            session.Advance(60.0, NoBuff);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 2), session.Story.GetActiveStory(0));

        string json = SnapshotJson.Serialize(session.CaptureSnapshot(DateTimeOffset.UtcNow));
        var restored = GameSession.FromSnapshot(SnapshotJson.Deserialize(json), new[] { ch0 });
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 2), restored.Story.GetActiveStory(0));

        while (restored.Simulation.SectionStops < 3)
            restored.Advance(60.0, NoBuff);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 3), restored.Story.GetActiveStory(0));

        while (restored.Simulation.SectionStops < 4)
            restored.Advance(60.0, NoBuff);
        Assert.Contains("ch0_story_1", restored.Story.CompletedStoryIds);
        Assert.Contains("mat_joy_spark", restored.Story.CollectedMaterials);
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

        // 사연 1 진행 중(step 3)까지 도달 후 스냅샷 저장
        while (session.Simulation.SectionStops < 3)
            session.Advance(60.0, NoBuff);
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
        var editedCh0 = ch0 with { PassengerStories = editedStories };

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
        Assert.Contains("mat_joy_spark", restored.Story.CollectedMaterials); // 재료 보전 확인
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

        // 2. 0구간 28정차(사연 4개 완료)까지 시뮬레이션 진행
        int guard = 0;
        while (session.Simulation.SectionStops < 28 && guard++ < 600)
        {
            session.Advance(60.0, NoBuff);
            while (session.Story.TryPeekBubble(out var b))
                session.Story.AcknowledgeBubble(b!.EntryId);
        }

        Assert.Equal(28, session.Simulation.SectionStops);
        Assert.Equal(4, session.Story.CompletedStoryIds.Count);
        Assert.Equal(4, session.Story.CollectedMaterials.Count);
        Assert.Equal(10, session.Story.MemoryFragments); // 2 + 2 + 3 + 3
        Assert.Contains("ch0_foreshadow_1", session.Story.FiredEventIds);
        Assert.Contains("ch0_foreshadow_2", session.Story.FiredEventIds);
        Assert.Equal("stirring", session.Story.GirlMoodState);

        // 1시간 첫 승무원 루카(무료 즉시 배치) + 16정차 클라라(합류 대기) 확인
        Assert.Contains(session.Simulation.Crew, c => c.Id == "crew_ch0_first" && c.IsAssigned && c.IsPlacementSettled);
        Assert.Contains(session.Simulation.Crew, c => c.Id == "crew_ch0_mid");

        // 3. 오너 결정 1: 28정차 사연 4 완료 즉시(톱니 120 충족) 조율 가능
        var tunerStatus = session.Story.GetEmotionTunerStatus(session.Simulation)!;
        Assert.Equal("joy", tunerStatus.EmotionId);
        Assert.Equal(120.0, tunerStatus.RequiredGears, 1e-6);
        Assert.True(tunerStatus.CanUnlock);

        double gearsBefore = session.Simulation.Gears;
        var unlock = session.TryUnlockCurrentEmotion();
        Assert.True(unlock.Succeeded);
        Assert.True(unlock.SectionAdvanced);
        Assert.Equal(gearsBefore - 120.0, session.Simulation.Gears, 1e-4);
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
        sim.GrantResources(0, 10_000);
        var story = new StoryEngine(ch6);
        var session = new GameSession(sim, story);

        // 1정차 완료
        session.Advance(EconomyRules.SectionDistances[6] * EconomyRules.BaseStopMinutes * 60.0 + 10.0, NoBuff);
        // M1: 마지막 사연 대화를 확인한 뒤에만 조율할 수 있다.
        Assert.Equal(EmotionUnlockFailure.StoryDialoguePending, session.TryUnlockCurrentEmotion().Failure);
        while (story.TryPeekBubble(out var bubble) && bubble is not null)
            story.AcknowledgeBubble(bubble.EntryId);
        var res = session.TryUnlockCurrentEmotion();
        Assert.True(res.Succeeded);
        Assert.False(res.SectionAdvanced);
        Assert.Equal(6, sim.Section);
        Assert.Contains("love", story.UnlockedEmotionIds);
    }
}
