using DesktopRail.Core.Companion;
using Xunit;

namespace DesktopRail.Core.Tests;

public class RareSightingTests
{
    [Fact]
    public void PostcardCatalog_HasFourDistinctEntriesWithCompleteMetadata()
    {
        Assert.Equal(4, PostcardCatalog.All.Length);
        var ids = PostcardCatalog.All.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(4, ids.Count);

        foreach (var p in PostcardCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Title));
            Assert.False(string.IsNullOrWhiteSpace(p.GirlComment));
            Assert.False(string.IsNullOrWhiteSpace(p.GirlNote));
            Assert.True(p.DurationSeconds > 0.0);
            Assert.NotEmpty(p.AllowedPhases);
        }
    }

    [Fact]
    public void RareSightingDirector_AutoCollectsAt50PercentExposureAndNotBefore()
    {
        var director = new RareSightingDirector(new Random(1));
        Assert.True(director.ForceSpawn(PostcardCatalog.ExpressPassId)); // Duration = 70s
        double lastAmbient = 0.0;
        var discovered = Array.Empty<string>();
        double now = 100.0;

        // 32초 노출(45.7% < 50%) — 아직 미수집
        for (int i = 0; i < 8; i++)
        {
            director.Update(4.0, now, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var cPre);
            now += 4.0;
            Assert.Null(cPre);
        }
        Assert.True(director.IsActive);

        // 4초 추가 노출(51.4%) — 50% 돌파 시 자동 수집!
        director.Update(4.0, now, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var cCollect);
        now += 4.0;
        Assert.NotNull(cCollect);
        Assert.Equal(PostcardCatalog.ExpressPassId, cCollect!.Id);

        // 남은 시간(36초) 경과 — 중복 수집 없이 종료
        for (int i = 0; i < 9; i++)
        {
            director.Update(4.0, now, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var cPost);
            now += 4.0;
            Assert.Null(cPost);
        }
        Assert.False(director.IsActive);
    }

    [Fact]
    public void RareSightingDirector_NotCollectedIfNotExposed()
    {
        var director = new RareSightingDirector(new Random(2));
        Assert.True(director.ForceSpawn(PostcardCatalog.ExpressPassId)); // 70s
        double lastAmbient = 0.0;
        var discovered = Array.Empty<string>();
        double now = 100.0;

        // 44초 비노출(4s×11) + 28초 노출(4s×7, 40% < 50%) → 수집 안 됨
        for (int i = 0; i < 11; i++)
        {
            director.Update(4.0, now, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: false, DayPhase.Twilight, discovered, out var cOff);
            now += 4.0;
            Assert.Null(cOff);
        }
        for (int i = 0; i < 7; i++)
        {
            director.Update(4.0, now, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var cOn);
            now += 4.0;
            Assert.Null(cOn);
        }
        Assert.False(director.IsActive);
    }

    [Fact]
    public void RareSightingDirector_ClickMarksCollectedAndReturnsPostcard()
    {
        var director = new RareSightingDirector(new Random(3));
        Assert.True(director.ForceSpawn(PostcardCatalog.AirshipFleetId));
        double lastAmbient = 0.0;

        var clicked = director.TryClickActive();
        Assert.NotNull(clicked);
        Assert.Equal(PostcardCatalog.AirshipFleetId, clicked!.Id);

        // 클릭 후 50% 노출을 넘겨도 중복 자동 수집 이벤트는 발생하지 않음
        director.Update(10.0, 100.0, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, Array.Empty<string>(), out var auto);
        Assert.Null(auto);
    }
}
