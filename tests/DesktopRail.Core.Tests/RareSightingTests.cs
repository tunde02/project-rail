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
        Assert.True(director.ForceSpawn(PostcardCatalog.ExpressPassId)); // Duration = 18s
        double lastAmbient = 0.0;
        var discovered = Array.Empty<string>();

        // 8초 노출(44% < 50%) — 아직 미수집
        director.Update(4.0, 100.0, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var c0);
        director.Update(4.0, 104.0, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var c1);
        Assert.Null(c0);
        Assert.Null(c1);
        Assert.True(director.IsActive);

        // 2초 추가 노출(55.5%) — 50% 돌파 시 자동 수집!
        director.Update(2.0, 106.0, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var c2);
        Assert.NotNull(c2);
        Assert.Equal(PostcardCatalog.ExpressPassId, c2!.Id);

        // 남은 시간(8초) 경과 — 중복 수집 없이 종료
        director.Update(4.0, 110.0, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var c3);
        director.Update(4.5, 114.5, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var c4);
        Assert.Null(c3);
        Assert.Null(c4);
        Assert.False(director.IsActive);
    }

    [Fact]
    public void RareSightingDirector_NotCollectedIfNotExposed()
    {
        var director = new RareSightingDirector(new Random(2));
        Assert.True(director.ForceSpawn(PostcardCatalog.ExpressPassId)); // 18s
        double lastAmbient = 0.0;
        var discovered = Array.Empty<string>();

        // 12초 비노출(4s×3) + 6초 노출(3s×2, 33% < 50%) → 수집 안 됨
        for (int i = 0; i < 3; i++)
        {
            director.Update(4.0, 100.0 + i * 4.0, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: false, DayPhase.Twilight, discovered, out var cOff);
            Assert.Null(cOff);
        }
        director.Update(3.0, 112.0, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var cOn1);
        director.Update(3.5, 115.5, ref lastAmbient, true, false, false, false, false, false, isExposedInViewport: true, DayPhase.Twilight, discovered, out var cOn2);
        Assert.Null(cOn1);
        Assert.Null(cOn2);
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
