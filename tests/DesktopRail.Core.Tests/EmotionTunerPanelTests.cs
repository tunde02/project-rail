using DesktopRail.Core;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>Phase 3C 공방 감정 조율 장치 표시 단계 전이(docs/PHASE3_TECH.md 4.2절).</summary>
public sealed class EmotionTunerPanelTests
{
    private static string StoryCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");

    private static StoryChapterData LoadStoryCh0() =>
        StoryScriptLoader.LoadFromJson(File.ReadAllText(StoryCh0Path));

    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    /// <summary>필수 사연을 모두 확인(완료)해 조율 조건을 모두 갖춘 세션(M1·PHASE3E_TECH 3.1절: 사연 완료 = 배웅 대화 확인).</summary>
    private static GameSession ClimaxReadySession(out StoryChapterData ch0) =>
        ClimaxReadySession(out ch0, Array.Empty<StoryChapterData>());

    private static GameSession ClimaxReadySession(out StoryChapterData ch0, IReadOnlyList<StoryChapterData> extraChapters)
    {
        ch0 = LoadStoryCh0();
        var session = GameSession.CreateNew(new[] { ch0 }.Concat(extraChapters).ToList());
        session.Start();
        Assert.True(DevJumps.JumpToSectionClimaxReady(session));
        AcknowledgeAllBubbles(session);
        return session;
    }

    private static void AcknowledgeAllBubbles(GameSession session)
    {
        while (session.Story.TryPeekBubble(out var bubble) && bubble is not null)
            session.AcknowledgeBubble(bubble.EntryId);
    }

    /// <summary>테스트용 최소 장: 1정차에 시작하는 사연 하나(배웅 단계에서 재료 지급)와 수동 클라이맥스 컷신.</summary>
    private static StoryChapterData SyntheticChapter(int section, string emotionId, string emotionName, int? minSectionStops = null) => new()
    {
        SchemaVersion = 1,
        ChapterId = $"test_ch{section}",
        Section = section,
        Title = $"{section}구간 테스트",
        Emotion = new EmotionDef
        {
            Id = emotionId,
            Name = emotionName,
            RequiredStoryIds = new() { $"test_story_{section}" },
            RequiredMaterials = new() { $"test_mat_{section}" },
            MinSectionStops = minSectionStops,
            ClimaxEventId = $"test_climax_{section}",
        },
        Events = new()
        {
            new StoryEventDef
            {
                Id = $"test_climax_{section}",
                Kind = NarrativeKind.Cutscene,
                DisplayMode = CutsceneDisplayMode.Notification,
                Title = $"{emotionName} 해금",
                Trigger = new StoryTriggerDef { Type = StoryTriggerType.ManualOnly },
                Lines = new() { new DialogueLine { Speaker = "girl", Text = "..." } },
            },
        },
        PassengerStories = new()
        {
            new PassengerStoryDef
            {
                Id = $"test_story_{section}",
                Title = "테스트 사연",
                PassengerName = "손님",
                StartAtSectionStop = 1,
                Steps = new()
                {
                    new PassengerStoryStepDef
                    {
                        StepIndex = 1,
                        IsFarewell = true,
                        Lines = new() { new DialogueLine { Speaker = "passenger", Text = "안녕." } },
                        Effects = new() { new StoryEffectDef { Type = StoryEffectType.GrantMaterial, TargetId = $"test_mat_{section}" } },
                    },
                },
            },
        },
    };

    /// <summary>지정 구간에서 시작해 톱니를 넉넉히 가진 세션.</summary>
    private static GameSession SectionSession(StoryChapterData chapter)
    {
        var sim = new TrainSimulation(section: chapter.Section);
        sim.GrantResources(0, EconomyRules.EmotionTunerCost(chapter.Section) + 1_000.0);
        return new GameSession(sim, new StoryEngine(chapter));
    }

    private static void AdvanceUntilStops(GameSession session, int stops)
    {
        for (int guard = 0; session.Simulation.SectionStops < stops && guard < 2000; guard++)
            session.Advance(30.0, NoBuff);
        Assert.True(session.Simulation.SectionStops >= stops);
    }

    [Fact]
    public void NewGame_IsGatheringWithJoyAndClimaxId()
    {
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();

        var state = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);

        Assert.Equal(EmotionTunerPhase.Gathering, state.Phase);
        Assert.Equal("joy", state.EmotionId);
        Assert.Equal("기쁨", state.EmotionName);
        Assert.Equal("ch0_joy_climax", state.ClimaxEventId);
        Assert.NotNull(state.Status);
        Assert.Equal(0, state.Status!.CompletedStories);
        Assert.Equal(EconomyRules.SectionCoreStoryCounts[0], state.Status.RequiredStories);
        Assert.Equal(EconomyRules.EmotionTunerGears[0], state.Status.RequiredGears, 6);
        Assert.Null(EmotionTunerPanel.FindPendingClimax(session.Story, state));
    }

    [Fact]
    public void AllConditionsMet_IsReady_AndLackingGearsFallsBackToGathering()
    {
        var session = ClimaxReadySession(out _);

        var ready = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.Ready, ready.Phase);
        Assert.Null(ready.Status!.BlockReason);

        // 톱니를 모두 쓰면 사연·재료가 갖춰져 있어도 조율할 수 없다.
        Assert.True(session.Simulation.SpendGears(session.Simulation.Gears).Succeeded || session.Simulation.Gears <= 0);
        var lacking = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.Gathering, lacking.Phase);
        Assert.StartsWith("톱니 부족", lacking.Status!.BlockReason);
        Assert.Equal(EmotionUnlockFailure.InsufficientGears, session.TryUnlockCurrentEmotion().Failure);
    }

    [Fact]
    public void Unlock_MovesToAwaitingScene_ThenCompletedAfterCutscene()
    {
        var session = ClimaxReadySession(out _);
        Assert.True(session.TryUnlockCurrentEmotion().Succeeded);

        var awaiting = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.AwaitingScene, awaiting.Phase);
        Assert.Equal("joy", awaiting.EmotionId);
        Assert.Equal(1, awaiting.MaxUnlockedSection);
        Assert.Null(awaiting.Status); // 1구간 대본(story_ch1)이 아직 없다

        var climax = EmotionTunerPanel.FindPendingClimax(session.Story, awaiting);
        Assert.NotNull(climax);
        Assert.Equal("ch0_joy_climax", climax!.SourceId);
        Assert.Equal(CutsceneDisplayMode.Notification, climax.DisplayMode);

        // 조회는 비파괴: 다시 평가해도 그대로 대기 중이다.
        Assert.Equal(EmotionTunerPhase.AwaitingScene, EmotionTunerPanel.Evaluate(session.Story, session.Simulation).Phase);

        Assert.True(session.Story.CompleteCutscene(climax.SourceId));
        var done = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.Completed, done.Phase);
        Assert.Equal("기쁨", done.EmotionName);
        Assert.Null(EmotionTunerPanel.FindPendingClimax(session.Story, done));
    }

    [Fact]
    public void AwaitingScene_SurvivesSnapshotRestore()
    {
        var session = ClimaxReadySession(out var ch0);
        Assert.True(session.TryUnlockCurrentEmotion().Succeeded);

        var restored = GameSession.FromSnapshot(session.CaptureSnapshot(DateTimeOffset.UtcNow), new[] { ch0 });
        var state = EmotionTunerPanel.Evaluate(restored.Story, restored.Simulation);

        Assert.Equal(EmotionTunerPhase.AwaitingScene, state.Phase);
        Assert.NotNull(EmotionTunerPanel.FindPendingClimax(restored.Story, state));
    }

    [Fact]
    public void CelebrationReveal_StartsAtDoorOpeningNarration()
    {
        var climax = LoadStoryCh0().Events.Single(e => e.Id == "ch0_joy_climax");
        int reveal = EmotionTunerPanel.CelebrationRevealLineIndex(climax.Lines);

        Assert.Equal(3, reveal);
        Assert.Equal("narrator", climax.Lines[reveal].Speaker);
        Assert.Contains("객차 문", climax.Lines[reveal].Text);

        // 해설이 하나뿐이면 절반 지점에서 연다.
        var lines = new[]
        {
            new DialogueLine { Speaker = "narrator", Text = "a" },
            new DialogueLine { Speaker = "girl", Text = "b" },
            new DialogueLine { Speaker = "scientist", Text = "c" },
            new DialogueLine { Speaker = "girl", Text = "d" },
        };
        Assert.Equal(2, EmotionTunerPanel.CelebrationRevealLineIndex(lines));
    }

    [Fact]
    public void NoChapters_IsNone_AndClimaxIdsListsLoadedEmotions()
    {
        var empty = GameSession.CreateNew(Array.Empty<StoryChapterData>());
        Assert.Equal(EmotionTunerPhase.None, EmotionTunerPanel.Evaluate(empty.Story, empty.Simulation).Phase);
        Assert.Empty(EmotionTunerPanel.CelebrationEventIds(empty.Story));

        var session = GameSession.CreateNew(LoadStoryCh0());
        Assert.Equal(new[] { "ch0_joy_climax" }, EmotionTunerPanel.CelebrationEventIds(session.Story).ToArray());
    }

    [Fact]
    public void CelebrationEventIds_OnlyJoyChapter()
    {
        // M4: 다른 감정 장의 클라이맥스에는 생일 파티 무대를 붙이지 않는다.
        var session = GameSession.CreateNew(new[] { LoadStoryCh0(), SyntheticChapter(1, "curiosity", "호기심") });
        Assert.Equal(new[] { "ch0_joy_climax" }, EmotionTunerPanel.CelebrationEventIds(session.Story).ToArray());
    }

    [Fact]
    public void MultiChapter_UnlockKeepsAwaitingSceneBeforeNextChapterTuner()
    {
        // H1(테스트 1): 다음 장(1구간)이 로드돼 있어도 「기쁨」 장면을 보기 전까지는 AwaitingScene이다.
        var ch1 = SyntheticChapter(1, "curiosity", "호기심");
        var session = ClimaxReadySession(out var ch0, new[] { ch1 });
        var unlock = session.TryUnlockCurrentEmotion();
        Assert.True(unlock.Succeeded);
        Assert.True(unlock.SectionAdvanced);
        Assert.Equal(1, session.Simulation.Section);

        var awaiting = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.AwaitingScene, awaiting.Phase);
        Assert.Equal("joy", awaiting.EmotionId);
        Assert.Equal("기쁨", awaiting.EmotionName);
        Assert.True(awaiting.OpenedNextSection);
        var climax = EmotionTunerPanel.FindPendingClimax(session.Story, awaiting);
        Assert.Equal("ch0_joy_climax", climax?.SourceId);

        // 저장·복원해도 같다.
        var restored = GameSession.FromSnapshot(session.CaptureSnapshot(DateTimeOffset.UtcNow), new[] { ch0, ch1 });
        Assert.Equal(EmotionTunerPhase.AwaitingScene, EmotionTunerPanel.Evaluate(restored.Story, restored.Simulation).Phase);

        // 장면을 본 뒤에는 1구간 「호기심」 조율 단계로 넘어간다.
        Assert.True(session.Story.CompleteCutscene(climax!.SourceId));
        var next = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.Gathering, next.Phase);
        Assert.Equal("curiosity", next.EmotionId);
        Assert.Equal(0, next.Status!.CollectedMaterials); // M2: 0구간 재료는 1구간 장 수집 수에 들어가지 않는다
    }

    [Fact]
    public void LoadAndSettle_KeepsAwaitingScene_AndOfflineGearsReachReady()
    {
        // 테스트 2-1: 앱 재실행 표준 경로(LoadAndSettle)에서도 AwaitingScene이 유지된다.
        var unlocked = ClimaxReadySession(out var ch0);
        Assert.True(unlocked.TryUnlockCurrentEmotion().Succeeded);
        var saved = DateTimeOffset.UtcNow;
        var (afterUnlock, _) = GameSession.LoadAndSettle(unlocked.CaptureSnapshot(saved), new[] { ch0 }, saved.AddMinutes(30));
        Assert.Equal(EmotionTunerPhase.AwaitingScene, EmotionTunerPanel.Evaluate(afterUnlock.Story, afterUnlock.Simulation).Phase);

        // 테스트 2-2: 톱니가 조금 모자란 채 종료했다가 오프라인 정산으로 요구치를 넘기면 Ready가 된다.
        var lacking = ClimaxReadySession(out _);
        double req = EconomyRules.EmotionTunerGears[0];
        double keep = Math.Max(0.0, req - 50.0);
        Assert.True(lacking.Simulation.SpendGears(lacking.Simulation.Gears - keep).Succeeded);
        Assert.Equal(EmotionTunerPhase.Gathering, EmotionTunerPanel.Evaluate(lacking.Story, lacking.Simulation).Phase);

        var (restored, settlement) = GameSession.LoadAndSettle(lacking.CaptureSnapshot(saved), new[] { ch0 }, saved.AddHours(12));
        Assert.True(settlement.AppliedSeconds > 0);
        restored.ClaimOfflineRewards();
        Assert.True(restored.Simulation.Gears >= EconomyRules.EmotionTunerGears[0], $"gears={restored.Simulation.Gears}");
        Assert.Equal(EmotionTunerPhase.Ready, EmotionTunerPanel.Evaluate(restored.Story, restored.Simulation).Phase);
    }

    [Fact]
    public void FinalSection_UnlockGoesAwaitingToCompleted_WithoutOpeningSection()
    {
        // 테스트 3 + L4: 6구간(마지막)은 구간을 열지 않으므로 OpenedNextSection=false.
        var session = SectionSession(SyntheticChapter(6, "love", "사랑"));
        AdvanceUntilStops(session, 1);
        AcknowledgeAllBubbles(session);
        Assert.Equal(EmotionTunerPhase.Ready, EmotionTunerPanel.Evaluate(session.Story, session.Simulation).Phase);

        var unlock = session.TryUnlockCurrentEmotion();
        Assert.True(unlock.Succeeded);
        Assert.False(unlock.SectionAdvanced);

        var awaiting = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.AwaitingScene, awaiting.Phase);
        Assert.Equal("love", awaiting.EmotionId);
        Assert.False(awaiting.OpenedNextSection);

        Assert.True(session.Story.CompleteCutscene("test_climax_6"));
        var done = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.Completed, done.Phase);
        Assert.Equal("love", done.EmotionId);
        Assert.False(done.OpenedNextSection);
    }

    [Fact]
    public void MinSectionStops_KeepsGatheringUntilStopsReached()
    {
        // 테스트 4: 사연·재료·톱니가 갖춰져도 정차 수가 모자라면 Gathering.
        var session = SectionSession(SyntheticChapter(6, "love", "사랑", minSectionStops: 2));
        AdvanceUntilStops(session, 1);
        AcknowledgeAllBubbles(session);

        var gathering = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.Gathering, gathering.Phase);
        Assert.Equal(1, gathering.Status!.CompletedStories);
        Assert.Equal(1, gathering.Status.CollectedMaterials);
        Assert.Equal("정차 횟수 부족 (1/2)", gathering.Status.BlockReason);
        Assert.Equal(EmotionUnlockFailure.InsufficientSectionStops, session.TryUnlockCurrentEmotion().Failure);

        AdvanceUntilStops(session, 2);
        Assert.Equal(EmotionTunerPhase.Ready, EmotionTunerPanel.Evaluate(session.Story, session.Simulation).Phase);
    }

    [Fact]
    public void FinalStoryDialogueUnread_StoryIncomplete_BlocksTuning_EvenWhenArrivedWhileAway()
    {
        // 테스트 5 + M1(오너 결정)·PHASE3E_TECH 3.1절: 잠금 중 마지막 배웅 단계가 도착해도, 그 대화를 읽기 전에는
        // 사연이 완료되지 않아(보상 재료도 없음) 조율할 수 없다.
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();
        session.Simulation.GrantResources(0, EconomyRules.EmotionTunerGears[0]);
        session.SetAway(true);
        for (int guard = 0; guard < 80 && !session.Story.Journal.Any(j => j.EntryId == "ch0_story_3#step3"); guard++)
        {
            AcknowledgeAllBubbles(session);
            Assert.True(DevJumps.JumpToNextStation(session));
        }
        session.SetAway(false);

        Assert.True(session.Story.IsPendingStoryDialogue("ch0_story_3#step3"));
        var blocked = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        Assert.Equal(EmotionTunerPhase.Gathering, blocked.Phase);
        Assert.Equal(2, blocked.Status!.CompletedStories);
        Assert.Equal(2, blocked.Status.CollectedMaterials);
        Assert.Equal("핵심 사연 진행 중 (2/3)", blocked.Status.BlockReason);
        double gears = session.Simulation.Gears;
        Assert.Equal(EmotionUnlockFailure.StoriesIncomplete, session.TryUnlockCurrentEmotion().Failure);
        Assert.Equal(gears, session.Simulation.Gears);
        Assert.Equal(0, session.Simulation.Section);

        AcknowledgeAllBubbles(session);
        Assert.Equal(EmotionTunerPhase.Ready, EmotionTunerPanel.Evaluate(session.Story, session.Simulation).Phase);
        Assert.True(session.TryUnlockCurrentEmotion().Succeeded);
    }

    [Fact]
    public void InGarage_BlocksTuning()
    {
        // 테스트 5 + M5: 차고 정차(절전·종료 대기) 중에는 톱니를 쓰지 않고 구간도 넘기지 않는다.
        var session = ClimaxReadySession(out _);
        session.EnterOffline(DateTimeOffset.UtcNow);
        Assert.True(session.IsInGarage);
        double gears = session.Simulation.Gears;

        var result = session.TryUnlockCurrentEmotion();
        Assert.False(result.Succeeded);
        Assert.Equal(EmotionUnlockFailure.InGarage, result.Failure);
        Assert.Equal(gears, session.Simulation.Gears);
        Assert.Equal(0, session.Simulation.Section);
        Assert.DoesNotContain("joy", session.Story.UnlockedEmotionIds);

        session.SettleOffline(DateTimeOffset.UtcNow, autoClaim: true);
        Assert.False(session.IsInGarage);
        Assert.True(session.TryUnlockCurrentEmotion().Succeeded);
    }

    [Fact]
    public void FindPendingClimax_IgnoresOtherCutscenes()
    {
        // 테스트 6: 큐에 다른 컷신(오프닝)만 있으면 null.
        var fresh = GameSession.CreateNew(LoadStoryCh0());
        fresh.Start();
        Assert.Contains("ch0_opening", fresh.Story.PendingCutsceneIds);
        var fake = new EmotionTunerPanelState(EmotionTunerPhase.AwaitingScene, "joy", "기쁨", null, "ch0_joy_climax", 1);
        Assert.Null(EmotionTunerPanel.FindPendingClimax(fresh.Story, fake));

        // 강제 컷신(오프닝)과 클라이맥스가 함께 대기 중이면 클라이맥스만 고른다.
        var session = ClimaxReadySession(out _);
        Assert.True(session.TryUnlockCurrentEmotion().Succeeded);
        Assert.Contains("ch0_opening", session.Story.PendingCutsceneIds);
        var state = EmotionTunerPanel.Evaluate(session.Story, session.Simulation);
        var climax = EmotionTunerPanel.FindPendingClimax(session.Story, state);
        Assert.Equal("ch0_joy_climax", climax?.SourceId);
        Assert.Equal(CutsceneDisplayMode.Notification, climax!.DisplayMode);
    }

    [Fact]
    public void CelebrationRevealLineIndex_EdgeInputs()
    {
        // 테스트 7
        static DialogueLine L(string speaker) => new() { Speaker = speaker, Text = "x" };
        Assert.Equal(0, EmotionTunerPanel.CelebrationRevealLineIndex(Array.Empty<DialogueLine>()));
        Assert.Equal(0, EmotionTunerPanel.CelebrationRevealLineIndex(new[] { L("girl") }));
        Assert.Equal(0, EmotionTunerPanel.CelebrationRevealLineIndex(new[] { L("narrator") }));
        // 해설 없음 → 절반 지점
        Assert.Equal(2, EmotionTunerPanel.CelebrationRevealLineIndex(new[] { L("girl"), L("crew"), L("girl"), L("crew"), L("girl") }));
        // 해설 3개 이상 → 두 번째 해설
        Assert.Equal(2, EmotionTunerPanel.CelebrationRevealLineIndex(new[] { L("narrator"), L("girl"), L("narrator"), L("narrator") }));
        // 대소문자 혼용
        Assert.Equal(3, EmotionTunerPanel.CelebrationRevealLineIndex(new[] { L("Narrator"), L("girl"), L("crew"), L("NARRATOR"), L("girl") }));
    }

    [Fact]
    public void StationName_SectionOneAndAboveUseZeroBasedSectionNumber()
    {
        // 테스트 8: 15d9cab 회귀(1구간 이상 정류장 이름은 GDD 구간 번호 그대로).
        Assert.Equal("1구간 1번 정류장", EconomyRules.StationName(1, 0));
        Assert.Equal("6구간 6번 정류장", EconomyRules.StationName(6, 5));
        Assert.Equal("노을 고가 진입역", EconomyRules.StationName(0, 0));
    }

    [Fact]
    public void GearsJustBelowCost_ReadyDisplayAndUnlockAgree()
    {
        // 테스트 9 + L1: 소비 판정 허용 오차(1e-9) 안쪽이면 Ready·해금 성공·표시 130/130(0구간 톱니)이 모두 일치한다.
        var session = ClimaxReadySession(out _);
        var sim = session.Simulation;
        Assert.True(sim.SpendGears(sim.Gears).Succeeded);
        double cost = EconomyRules.EmotionTunerGears[0];
        sim.GrantResources(0, cost - 1e-10);
        Assert.True(sim.Gears < cost);

        var state = EmotionTunerPanel.Evaluate(session.Story, sim);
        Assert.Equal(EmotionTunerPhase.Ready, state.Phase);
        Assert.Equal((int)cost, EmotionTunerPanel.DisplayedGears(state.Status!));
        Assert.True(session.TryUnlockCurrentEmotion().Succeeded);
    }
}
