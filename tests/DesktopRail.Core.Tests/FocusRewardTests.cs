using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

/// <summary>포모도로 5분 단위 점진 보상과 95% 실경과 검증(COMPANION_V2_TECH 4절, D-V2-2).</summary>
public class FocusRewardTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);

    private static GameSession NewSession() =>
        new(new TrainSimulation(), new StoryEngine(Array.Empty<StoryChapterData>()), initialUtcNow: T0);

    /// <summary>집중 1회를 프레임 단위(5초)로 돌린다. activeRatio로 실경과 누적 비율을 바꾼다.</summary>
    private static FocusTimerEvent RunFocus(GameSession s, int minutes, double activeRatio = 1.0)
    {
        s.FocusTimer.StartFocus(T0, minutes);
        int steps = minutes * 60 / 5;
        var last = FocusTimerEvent.None;
        for (int i = 1; i <= steps; i++)
        {
            last = s.UpdateFocusTimer(T0.AddSeconds(i * 5), 5.0 * activeRatio);
            if (last == FocusTimerEvent.FocusCompleted) break;
        }
        return last;
    }

    [Theory]
    [InlineData(4, 0, 0.0, 0.0)]
    [InlineData(5, 1, 1.5, 0.025)]
    [InlineData(10, 2, 3.75, 0.0625)]
    [InlineData(15, 3, 6.75, 0.1125)]
    [InlineData(20, 4, 10.5, 0.175)]
    [InlineData(25, 5, 15.0, 0.25)]
    [InlineData(30, 6, 18.0, 0.30)]
    [InlineData(50, 10, 30.0, 0.50)]
    [InlineData(90, 10, 30.0, 0.50)]
    public void Calculate_FollowsTriangularThenLinearBlocks(int minutes, int blocks, double coinMinutes, double fuelRatio)
    {
        var tier = FocusRewardCalculator.Calculate(minutes);
        Assert.Equal(blocks, tier.Blocks);
        Assert.Equal(coinMinutes, tier.CoinMinutes, 6);
        Assert.Equal(fuelRatio, tier.FuelRatio, 6);
        Assert.Equal(blocks > 0, tier.Eligible);
    }

    [Fact]
    public void Calculate_IsMonotonicInMinutes()
    {
        double prev = 0.0;
        for (int m = 0; m <= 60; m++)
        {
            double coin = FocusRewardCalculator.Calculate(m).CoinMinutes;
            Assert.True(coin + 1e-9 >= prev, $"{m}분에서 보상이 줄었습니다.");
            prev = coin;
        }
    }

    [Fact]
    public void PassesActiveTimeCheck_RequiresNinetyFivePercent()
    {
        Assert.True(FocusRewardCalculator.PassesActiveTimeCheck(25 * 60 * 0.95, 25));
        Assert.False(FocusRewardCalculator.PassesActiveTimeCheck(25 * 60 * 0.94, 25));
    }

    [Fact]
    public void Completion_GrantsImmediatelyEvenBeforeCompanionUnlock()
    {
        var s = NewSession();
        Assert.False(s.IsCompanionUnlocked);
        s.Simulation.SetFuelTank(0.0);
        double coinsBefore = s.Simulation.Coins;

        Assert.Equal(FocusTimerEvent.FocusCompleted, RunFocus(s, 25));

        var reward = Assert.IsType<FocusRewardResult>(s.LastFocusReward);
        Assert.True(reward.Granted);
        Assert.Equal(15.0 * s.Simulation.BaseCoinIncomePerMin(), reward.Coins, 6);
        Assert.Equal(s.Simulation.TankCapacity * 0.25, reward.FuelAdded, 6);
        Assert.Equal(coinsBefore + reward.Coins, s.Simulation.Coins, 6);
        Assert.Equal(reward.FuelAdded, s.Simulation.FuelTank, 6);
    }

    [Fact]
    public void Completion_FuelRefillIsClampedToTankRoomWithoutSurplus()
    {
        var s = NewSession();
        s.Simulation.SetFuelTank(s.Simulation.TankCapacity - 1.0);
        double surplusBefore = s.Simulation.SurplusFuel;

        RunFocus(s, 50);

        Assert.Equal(1.0, s.LastFocusReward!.FuelAdded, 6);
        Assert.Equal(s.Simulation.TankCapacity, s.Simulation.FuelTank, 6);
        Assert.Equal(surplusBefore, s.Simulation.SurplusFuel, 6);
    }

    [Fact]
    public void Completion_UnderFiveMinutes_GrantsNothing()
    {
        var s = NewSession();
        double coinsBefore = s.Simulation.Coins;
        RunFocus(s, 4);
        Assert.False(s.LastFocusReward!.Granted);
        Assert.Equal(coinsBefore, s.Simulation.Coins, 6);
    }

    [Fact]
    public void Completion_WithClockJumpAndLowActiveTime_GrantsNothingButStillCompletes()
    {
        var s = NewSession();
        double coinsBefore = s.Simulation.Coins;
        s.FocusTimer.StartFocus(T0, 25);
        // 시스템 시계를 앞당겨 1프레임 만에 마감을 넘긴다(실경과는 1초뿐)
        var ev = s.UpdateFocusTimer(T0.AddMinutes(25), 1.0);

        Assert.Equal(FocusTimerEvent.FocusCompleted, ev);
        Assert.False(s.FocusTimer.LastCompletionRewardEligible);
        Assert.False(s.LastFocusReward!.TimeCheckPassed);
        Assert.False(s.LastFocusReward.Granted);
        Assert.Equal(coinsBefore, s.Simulation.Coins, 6);
    }

    [Fact]
    public void ActiveFocusedSeconds_ClampsHugeFrameDelta()
    {
        var s = NewSession();
        s.FocusTimer.StartFocus(T0, 25);
        s.UpdateFocusTimer(T0.AddSeconds(1), 600.0);
        Assert.True(s.FocusTimer.ActiveFocusedSeconds <= 5.0 + 1e-9);
    }

    [Fact]
    public void SessionLength_IsFixedAtStartEvenIfPresetChanges()
    {
        var s = NewSession();
        s.FocusTimer.StartFocus(T0, 25);
        s.UpdateCompanionSettings(s.CompanionSettings with { FocusWorkMinutes = 50 });
        Assert.Equal(25, s.FocusTimer.SessionWorkMinutes);
        Assert.Equal(50, s.FocusTimer.WorkMinutes);

        FocusTimerEvent last = FocusTimerEvent.None;
        for (int i = 1; i <= 25 * 12 && last != FocusTimerEvent.FocusCompleted; i++)
            last = s.UpdateFocusTimer(T0.AddSeconds(i * 5), 5.0);

        Assert.Equal(FocusTimerEvent.FocusCompleted, last);
        Assert.Equal(25, s.LastFocusReward!.SessionWorkMinutes);
        Assert.Equal(5, s.LastFocusReward.Blocks);
    }

    [Fact]
    public void AwayTime_DoesNotCountAsActiveFocus()
    {
        var s = NewSession();
        s.FocusTimer.StartFocus(T0, 25);
        s.SetAway(true);
        s.UpdateFocusTimer(T0.AddSeconds(5), 5.0);
        Assert.Equal(0.0, s.FocusTimer.ActiveFocusedSeconds, 6);
    }
}
