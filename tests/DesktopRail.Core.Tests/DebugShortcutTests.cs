using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public sealed class DebugShortcutTests
{
    private static string StoryCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");
    private static string CodexCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "codex_ch0.json");

    private static StoryChapterData LoadStoryCh0() =>
        StoryScriptLoader.LoadFromJson(File.ReadAllText(StoryCh0Path));

    private static CodexCatalog LoadCodexCh0() =>
        new(CodexLoader.LoadFromJson(File.ReadAllText(CodexCh0Path)));

    [Fact]
    public void DevJumps_JumpToNextStation_ArrivesCleanlyWithArrivalSettlement()
    {
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();

        // 주행 상태에서 1차 점프
        Assert.True(DevJumps.JumpToNextStation(session));
        Assert.Equal(1, session.Simulation.TotalStops);
        Assert.Equal(1, session.Simulation.SectionStops);
        Assert.NotNull(session.Simulation.LastArrival);
        Assert.True(session.Simulation.Coins > 0);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);

        // 정차 상태에서 2차 점프 -> 즉시 출발 후 다음 역 도착
        double coinsAfterFirst = session.Simulation.Coins;
        Assert.True(DevJumps.JumpToNextStation(session));
        Assert.Equal(2, session.Simulation.TotalStops);
        Assert.True(session.Simulation.Coins > coinsAfterFirst);

        // 연료 부족 정지 상태에서 3차 점프 -> 복구 후 다음 역 도착
        Assert.True(DevJumps.TriggerFuelStall(session));
        Assert.Equal(TrainMotionState.StalledOutOfFuel, session.Simulation.MotionState);
        Assert.True(DevJumps.JumpToNextStation(session));
        Assert.Equal(3, session.Simulation.TotalStops);
    }

    [Fact]
    public void DevJumps_JumpToNextStoryStop_ConfirmsPendingAndStopsAtNextCoreDialogue()
    {
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();

        // 대화를 읽지 않고 4정차까지: 1 사연 1 step 1, 2·3·4는 안 읽은 핵심 대화가 있어 일반 정차(D7)
        for (int i = 0; i < 4; i++)
            Assert.True(DevJumps.JumpToNextStation(session));
        Assert.Equal(4, session.Simulation.SectionStops);
        Assert.Equal(new ActiveStoryProgress("ch0_story_1", 1), session.Story.GetActiveStory(0));

        // 점프는 쌓인 대화(사연 1 step 1)를 확인 처리한 뒤 다음 핵심 대화 역(5정차, 브람 만남)에 선다
        Assert.True(DevJumps.JumpToNextStoryStop(session));
        Assert.Equal(5, session.Simulation.SectionStops);
        Assert.Equal("ch0_bram_meet", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.Equal("ch0_bram_meet", bubble!.EntryId);

        // 다음 점프는 브람 합류(6정차), 그다음은 사연 1 step 2(7정차)
        Assert.True(DevJumps.JumpToNextStoryStop(session));
        Assert.Equal(6, session.Simulation.SectionStops);
        Assert.Equal("ch0_first_crew", session.Story.LastStationArrivalResult?.CoreEntryId);
        Assert.True(DevJumps.JumpToNextStoryStop(session));
        Assert.Equal(7, session.Simulation.SectionStops);
        Assert.Equal("ch0_story_1#step2", session.Story.LastStationArrivalResult?.CoreEntryId);
    }

    [Fact]
    public void DevJumps_AdvanceElapsed_AdvancesExactSecondsAndPassesFirstCrewStop()
    {
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();

        double elapsedBefore = session.Simulation.ElapsedSeconds;
        DevJumps.AdvanceElapsed(session, 3600.0);

        Assert.Equal(elapsedBefore + 3600.0, session.Simulation.ElapsedSeconds, precision: 6);
        // 사연 1 단계 1을 읽지 않았으므로(D7) 브람 만남도, 합류도 아직이다
        Assert.Equal(1, session.Story.PendingStoryDialogueCount);
        Assert.DoesNotContain("ch0_bram_meet", session.Story.FiredEventIds);
        Assert.DoesNotContain("ch0_first_crew", session.Story.FiredEventIds);
        Assert.DoesNotContain(session.Simulation.Crew, c => c.Id == "crew_ch0_first");
    }

    [Fact]
    public void DevJumps_TriggerFuelStall_FiresFirstStallTutorialCutscene()
    {
        var session = GameSession.CreateNew(LoadStoryCh0());
        session.Start();

        Assert.True(DevJumps.TriggerFuelStall(session));
        Assert.Equal(TrainMotionState.StalledOutOfFuel, session.Simulation.MotionState);
        Assert.True(session.Simulation.StallCount >= 1);
        Assert.Contains("ch0_first_stall_tutorial", session.Story.PendingCutsceneIds);
        Assert.True(session.Story.TryPeekCutscene(CutsceneDisplayMode.Forced, out var cut));
        Assert.NotNull(cut);
    }

    [Fact]
    public void DevJumps_JumpToSectionClimaxReady_CompletesAllStoriesAt30WithMaterialsAndCodex()
    {
        var catalog = LoadCodexCh0();
        var session = GameSession.CreateNew(LoadStoryCh0(), catalog);
        session.Start();

        // 결정 1-A·2-A (3×3): 점프 중 뜬 대화는 자동 확인하고, 필수 사연 3개가 모두 완료될 때까지(제때 읽으면 17정차) 간다
        Assert.True(DevJumps.JumpToSectionClimaxReady(session));
        Assert.Equal(17, session.Simulation.SectionStops);
        Assert.Equal(3, session.Story.CompletedStoryIds.Count);
        Assert.Equal(3, session.Story.CollectedMaterials.Count);
        Assert.Equal(7, catalog.CountUnlocked(session.Story));
        Assert.Equal(0, session.Story.PendingStoryDialogueCount);

        var tuner = session.Story.GetEmotionTunerStatus(session.Simulation);
        Assert.NotNull(tuner);
        Assert.True(tuner!.CanUnlock, $"Expected emotion tuner unlockable, blockReason={tuner.BlockReason}");
    }

    [Fact]
    public void DevStartViewParser_ParsesAllViewsAndHandlesCmdSplitAndInvalidValues()
    {
        Assert.Equal(DevStartView.Normal, DevStartViewParser.Parse(null));
        Assert.Equal(DevStartView.Normal, DevStartViewParser.Parse(Array.Empty<string>()));
        Assert.Equal(DevStartView.Medium, DevStartViewParser.Parse(new[] { "--dev-start-view=medium" }));
        Assert.Equal(DevStartView.Medium, DevStartViewParser.Parse(new[] { "--dev-start-view=MEDIUM" }));
        Assert.Equal(DevStartView.Medium, DevStartViewParser.Parse(new[] { "--dev-start-view", "medium" }));
        Assert.Equal(DevStartView.Expanded, DevStartViewParser.Parse(new[] { "--dev-start-view=expanded" }));
        Assert.Equal(DevStartView.Collapsed, DevStartViewParser.Parse(new[] { "--dev-start-view=collapsed" }));
        Assert.Equal(DevStartView.Collapsed, DevStartViewParser.Parse(new[] { "--dev-start-view", "mini" }));
        Assert.Equal(DevStartView.Normal, DevStartViewParser.Parse(new[] { "--dev-start-view=normal" }));
        Assert.Equal(DevStartView.Normal, DevStartViewParser.Parse(new[] { "--dev-start-view=unknown" }));
        Assert.Equal(DevStartView.Normal, DevStartViewParser.Parse(new[] { "--dev-start-view", "--no-save" }));
        Assert.Equal(DevStartView.Normal, DevStartViewParser.Parse(new[] { "--dev-start-view=" }));
        Assert.Equal(DevStartView.Medium, DevStartViewParser.Parse(new[] { "--dev-start-view=expanded", "--dev-start-view", "medium" }));
    }
}
