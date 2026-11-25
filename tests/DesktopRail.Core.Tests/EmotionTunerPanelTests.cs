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

    private static GameSession ClimaxReadySession(out StoryChapterData ch0)
    {
        ch0 = LoadStoryCh0();
        var session = GameSession.CreateNew(ch0, autoHoldOnEventStation: true);
        session.Start();
        Assert.True(DevJumps.JumpToSectionClimaxReady(session));
        return session;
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
        Assert.Equal(4, state.Status.RequiredStories);
        Assert.Equal(120.0, state.Status.RequiredGears, 6);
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
        Assert.Contains("케이크", climax.Lines[reveal].Text);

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
        Assert.Empty(EmotionTunerPanel.ClimaxEventIds(empty.Story));

        var session = GameSession.CreateNew(LoadStoryCh0());
        Assert.Equal(new[] { "ch0_joy_climax" }, EmotionTunerPanel.ClimaxEventIds(session.Story).ToArray());
    }
}
