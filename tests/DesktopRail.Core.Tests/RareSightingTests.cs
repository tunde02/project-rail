using DesktopRail.Core.Companion;
using Xunit;

namespace DesktopRail.Core.Tests;

public class RareSightingTests
{
    [Fact]
    public void PostcardCatalog_HasNineDistinctEntriesWithCompleteMetadata()
    {
        Assert.Equal(9, PostcardCatalog.All.Length);
        var ids = PostcardCatalog.All.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(9, ids.Count);

        foreach (var p in PostcardCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Title));
            Assert.False(string.IsNullOrWhiteSpace(p.GirlComment));
            Assert.False(string.IsNullOrWhiteSpace(p.GirlNote));
            Assert.True(p.DurationSeconds > 0.0);
            Assert.NotEmpty(p.AllowedPhases);
            Assert.False(string.IsNullOrWhiteSpace(p.UnlockHint));
        }
        // 기본 4종은 조건 없음, 단위 ④ 변종 4종 + 오로라는 기상(또는 오르골) 조건을 단다.
        Assert.Equal(5, PostcardCatalog.All.Count(p => p.IsConditionalVariant));
    }

    /// <summary>기존 테스트가 쓰던 인자 순서를 컨텍스트로 묶는다(기상 맑음·조율 없음·오르골 없음).</summary>
    internal static SightingUpdateContext Ctx(double dt, double now, bool exposed, DayPhase phase,
        IReadOnlyCollection<string> discovered, WeatherKind weather = WeatherKind.Clear, bool tuned = false, string? track = null,
        bool unlocked = true) =>
        new(dt, now, unlocked, false, false, false, false, false, exposed, phase, discovered, weather, tuned, track);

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
            director.Update(Ctx(4.0, now, true, DayPhase.Twilight, discovered), ref lastAmbient, out var cPre);
            now += 4.0;
            Assert.Null(cPre);
        }
        Assert.True(director.IsActive);

        // 4초 추가 노출(51.4%) — 50% 돌파 시 자동 수집!
        director.Update(Ctx(4.0, now, true, DayPhase.Twilight, discovered), ref lastAmbient, out var cCollect);
        now += 4.0;
        Assert.NotNull(cCollect);
        Assert.Equal(PostcardCatalog.ExpressPassId, cCollect!.Id);

        // 남은 시간(36초) 경과 — 중복 수집 없이 종료
        for (int i = 0; i < 9; i++)
        {
            director.Update(Ctx(4.0, now, true, DayPhase.Twilight, discovered), ref lastAmbient, out var cPost);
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
            director.Update(Ctx(4.0, now, false, DayPhase.Twilight, discovered), ref lastAmbient, out var cOff);
            now += 4.0;
            Assert.Null(cOff);
        }
        for (int i = 0; i < 7; i++)
        {
            director.Update(Ctx(4.0, now, true, DayPhase.Twilight, discovered), ref lastAmbient, out var cOn);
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
        director.Update(Ctx(10.0, 100.0, true, DayPhase.Twilight, Array.Empty<string>()), ref lastAmbient, out var auto);
        Assert.Null(auto);
    }
}
