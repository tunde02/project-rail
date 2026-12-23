using DesktopRail.Core;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public class MusicBoxTests
{
    private static GameSession CreateSession(bool unlockJoy)
    {
        string storyPath = Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");
        var chapter = StoryScriptLoader.LoadFromJson(File.ReadAllText(storyPath));
        var session = GameSession.CreateNew(chapter);
        if (unlockJoy)
        {
            var snap = session.CaptureSnapshot(DateTimeOffset.UtcNow);
            snap.Story!.UnlockedEmotionIds.Add(CompanionGate.FirstEmotionId);
            session = GameSession.FromSnapshot(snap, new[] { chapter });
        }
        return session;
    }

    [Fact]
    public void MusicBoxCatalog_AllTracksHavePositiveCoinCostAndUniqueIds()
    {
        Assert.Equal(3, MusicBoxCatalog.All.Length);
        var ids = MusicBoxCatalog.All.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(3, ids.Count);
        foreach (var t in MusicBoxCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Title));
            Assert.True(t.CoinCost >= 1000);
        }
    }

    [Fact]
    public void PurchaseMusicTrack_RequiresCompanionUnlockAndCoinsOnly()
    {
        var locked = CreateSession(unlockJoy: false);
        locked.Simulation.GrantResources(10_000, 0);
        Assert.False(locked.TryPurchaseMusicTrack(MusicBoxCatalog.TwilightWaltzId, out var lockedReason));
        Assert.NotNull(lockedReason);

        var unlocked = CreateSession(unlockJoy: true);
        unlocked.Simulation.GrantResources(1_000_000, 50_000);
        Assert.False(unlocked.TryPurchaseMusicTrack(MusicBoxCatalog.TwilightWaltzId, out var poorReason));
        Assert.NotNull(poorReason);
        Assert.Equal(50_000.0, unlocked.Simulation.Gears, 3); // 톱니 무침해

        unlocked.Simulation.GrantResources(4_000_000, 0); // 총 5,000,000 금화
        Assert.True(unlocked.TryPurchaseMusicTrack(MusicBoxCatalog.TwilightWaltzId, out var okReason));
        Assert.Null(okReason);
        Assert.Equal(2_000_000.0, unlocked.Simulation.Coins, 3);
        Assert.Equal(50_000.0, unlocked.Simulation.Gears, 3); // 톱니 변동 0
        Assert.Contains(MusicBoxCatalog.TwilightWaltzId, unlocked.CompanionSettings.UnlockedTrackIds);
        Assert.Equal(MusicBoxCatalog.TwilightWaltzId, unlocked.CompanionSettings.SelectedTrackId);

        // 중복 구매 차단
        Assert.False(unlocked.TryPurchaseMusicTrack(MusicBoxCatalog.TwilightWaltzId, out _));

        // 구간 기본 BGM으로 복귀 및 재선택
        Assert.True(unlocked.SelectMusicTrack(null));
        Assert.Null(unlocked.CompanionSettings.SelectedTrackId);
        Assert.True(unlocked.SelectMusicTrack(MusicBoxCatalog.TwilightWaltzId));
        Assert.Equal(MusicBoxCatalog.TwilightWaltzId, unlocked.CompanionSettings.SelectedTrackId);
        Assert.False(unlocked.SelectMusicTrack(MusicBoxCatalog.BrassMorningId)); // 미구매 선택 거부
    }
}
