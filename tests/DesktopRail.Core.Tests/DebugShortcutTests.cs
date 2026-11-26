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
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        // 주행 상태에서 1차 점프
        Assert.True(DevJumps.JumpToNextStation(session));
        Assert.Equal(1, session.Simulation.TotalStops);
        Assert.Equal(1, session.Simulation.SectionStops);
        Assert.NotNull(session.Simulation.LastArrival);
        Assert.True(session.Simulation.Coins > 0);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.True(session.Simulation.IsEventHoldActive);

        // 정차/홀드 상태에서 2차 점프 -> 기존 홀드 정리 후 다음 역 도착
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
    public void DevJumps_JumpToNextStoryStop_SkipsAmbientAndHoldsAtStoryStation()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        // 1~4정차(베르너 사연 1) 통과
        for (int i = 0; i < 4; i++)
            Assert.True(DevJumps.JumpToNextStation(session));
        Assert.Equal(4, session.Simulation.SectionStops);

        // 5~7정차는 일반 앰비언트, 8정차는 ch0_foreshadow_1(전조) 또는 9정차는 사연 2(클라라)
        Assert.True(DevJumps.JumpToNextStoryStop(session));
        Assert.Contains(session.Simulation.SectionStops, new[] { 8, 9 });
        Assert.True(session.Story.LastStationArrivalResult?.HasBlockingDialogue == true);
        Assert.True(session.Simulation.IsEventHoldActive);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.True(session.Story.TryPeekBubble(out var bubble));
        Assert.NotEqual(NarrativeKind.Ambient, bubble!.Kind);
    }

    [Fact]
    public void DevJumps_AdvanceElapsed_BypassesIntermediateEventHoldsAndRestoresSetting()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        double elapsedBefore = session.Simulation.ElapsedSeconds;
        DevJumps.AdvanceElapsed(session, 3600.0);

        Assert.True(session.AutoHoldOnEventStation);
        Assert.Equal(elapsedBefore + 3600.0, session.Simulation.ElapsedSeconds, precision: 6);
        Assert.False(session.Simulation.IsEventHoldActive);
        Assert.Contains("ch0_first_crew", session.Story.FiredEventIds);
        Assert.Contains(session.Simulation.Crew, c => c.Id == "crew_ch0_first");
    }

    [Fact]
    public void DevJumps_TriggerFuelStall_FiresFirstStallTutorialCutscene()
    {
        var session = GameSession.CreateNew(LoadStoryCh0(), autoHoldOnEventStation: true);
        session.Start();

        Assert.True(DevJumps.TriggerFuelStall(session));
        Assert.Equal(TrainMotionState.StalledOutOfFuel, session.Simulation.MotionState);
        Assert.True(session.Simulation.StallCount >= 1);
        Assert.Contains("ch0_first_stall_tutorial", session.Story.PendingCutsceneIds);
        Assert.True(session.Story.TryPeekCutscene(CutsceneDisplayMode.Forced, out var cut));
        Assert.NotNull(cut);
    }

    [Fact]
    public void DevJumps_JumpToSectionClimaxReady_ReachesStop28WithAllMaterialsAndCodex()
    {
        var catalog = LoadCodexCh0();
        var session = GameSession.CreateNew(LoadStoryCh0(), catalog, autoHoldOnEventStation: true);
        session.Start();

        Assert.True(DevJumps.JumpToSectionClimaxReady(session));
        Assert.Equal(28, session.Simulation.SectionStops);
        Assert.True(session.Simulation.IsEventHoldActive);
        Assert.Equal(4, session.Story.CompletedStoryIds.Count);
        Assert.Equal(4, session.Story.CollectedMaterials.Count);
        Assert.Equal(9, catalog.CountUnlocked(session.Story));

        // 28정차 마르타 배웅 대화를 읽기 전에는 조율할 수 없다(교차 검토 M1, 오너 결정).
        var waiting = session.Story.GetEmotionTunerStatus(session.Simulation);
        Assert.NotNull(waiting);
        Assert.False(waiting!.CanUnlock);
        Assert.Equal("마지막 사연 대화를 먼저 확인하세요", waiting.BlockReason);

        while (session.Story.TryPeekBubble(out var bubble) && bubble is not null)
            session.Story.AcknowledgeBubble(bubble.EntryId);
        var tuner = session.Story.GetEmotionTunerStatus(session.Simulation);
        Assert.NotNull(tuner);
        Assert.True(tuner!.CanUnlock, $"Expected emotion tuner unlockable, blockReason={tuner.BlockReason}");
    }
}
