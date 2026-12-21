using System.Collections.Immutable;
using DesktopRail.Core.Companion;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 동반자 v2 단위 ④: 풍경 팔레트 변종·오로라의 3조건 복합 유인, 조율 에지 1회 쿨다운 단축,
/// 신규 배치(풍경 5종·기상 3종), 첫 목격 관찰 대화 카탈로그 검증(COMPANION_V2_TECH 3.1~3.4절).
/// </summary>
public class RareSightingVariantTests
{
    private static readonly string[] None = Array.Empty<string>();

    private static SightingUpdateContext Ctx(double dt, double now, WeatherKind weather = WeatherKind.Clear, bool tuned = false,
        DayPhase phase = DayPhase.Night, IReadOnlyCollection<string>? discovered = null, string? track = null) =>
        new(dt, now, true, false, false, false, false, false, true, phase, discovered ?? None, weather, tuned, track);

    // ---------------------------------------------------------------- 3조건 복합 매칭

    [Fact]
    public void Matches_RequiresPhaseWeatherAndTrackTogether()
    {
        var gold = PostcardCatalog.FindById(PostcardCatalog.AirshipFleetGoldId)!;
        Assert.True(gold.IsConditionalVariant);
        Assert.True(gold.Matches(DayPhase.Twilight, WeatherKind.SunshowerSparkle, MusicBoxCatalog.TwilightWaltzId));
        Assert.True(gold.Matches(DayPhase.Twilight, WeatherKind.GoldenSteamMist, MusicBoxCatalog.TwilightWaltzId));
        Assert.False(gold.Matches(DayPhase.Night, WeatherKind.SunshowerSparkle, MusicBoxCatalog.TwilightWaltzId));   // 시간대
        Assert.False(gold.Matches(DayPhase.Twilight, WeatherKind.LightRain, MusicBoxCatalog.TwilightWaltzId));       // 기상
        Assert.False(gold.Matches(DayPhase.Twilight, WeatherKind.SunshowerSparkle, MusicBoxCatalog.NightRailId));    // 오르골
        Assert.False(gold.Matches(DayPhase.Twilight, WeatherKind.SunshowerSparkle, null));

        var ether = PostcardCatalog.FindById(PostcardCatalog.ClocktowerFireworksEtherId)!;
        Assert.True(ether.Matches(DayPhase.Night, WeatherKind.MeteorShower, MusicBoxCatalog.NightRailId));
        Assert.False(ether.Matches(DayPhase.Night, WeatherKind.FrostSnow, MusicBoxCatalog.NightRailId));

        // 오르골 조건이 없는 변종은 곡과 무관, 기본 4종은 기상과도 무관하다.
        var aurora = PostcardCatalog.FindById(PostcardCatalog.EtherAuroraId)!;
        Assert.True(aurora.Matches(DayPhase.Night, WeatherKind.FrostSnow, null));
        Assert.True(aurora.Matches(DayPhase.Night, WeatherKind.MeteorShower, MusicBoxCatalog.TwilightWaltzId));
        Assert.False(aurora.Matches(DayPhase.Night, WeatherKind.Clear, null));
        var express = PostcardCatalog.FindById(PostcardCatalog.ExpressPassId)!;
        Assert.False(express.IsConditionalVariant);
        Assert.True(express.Matches(DayPhase.Night, WeatherKind.Clear, null));
    }

    [Theory]
    [InlineData(DayPhase.Twilight, WeatherKind.SunshowerSparkle, MusicBoxCatalog.TwilightWaltzId, PostcardCatalog.AirshipFleetGoldId)]
    [InlineData(DayPhase.Morning, WeatherKind.FrostSnow, null, PostcardCatalog.SunsetBirdsFrostId)]
    [InlineData(DayPhase.Night, WeatherKind.MeteorShower, MusicBoxCatalog.NightRailId, PostcardCatalog.ClocktowerFireworksEtherId)]
    [InlineData(DayPhase.Night, WeatherKind.LightRain, null, PostcardCatalog.ExpressPassMidnightId)]
    [InlineData(DayPhase.Night, WeatherKind.FrostSnow, null, PostcardCatalog.EtherAuroraId)]
    public void PickForContext_OnlyPicksMatchingPostcards(DayPhase phase, WeatherKind weather, string? track, string expectedVariant)
    {
        var rng = new Random(7);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 400; i++)
        {
            var p = RareSightingDirector.PickForContext(phase, weather, track, None, rng);
            Assert.NotNull(p);
            Assert.True(p!.Matches(phase, weather, track), $"{p.Id}가 조건 밖에서 뽑혔다");
            seen.Add(p.Id);
        }
        Assert.Contains(expectedVariant, seen);
    }

    [Fact]
    public void PickForContext_PrefersUndiscoveredVariantsAbout85Percent()
    {
        // 밤 + 별똥별 + 「별밤의 선로」: 밤에 뜨는 기본 풍경 + 에테르 불꽃·오로라 변종 2종이 후보.
        const DayPhase phase = DayPhase.Night;
        const WeatherKind weather = WeatherKind.MeteorShower;
        const string track = MusicBoxCatalog.NightRailId;
        var eligible = PostcardCatalog.All.Where(p => p.Matches(phase, weather, track)).ToList();
        int variantCount = eligible.Count(p => p.IsConditionalVariant);
        Assert.Equal(2, variantCount);
        double e = eligible.Count;

        var rng = new Random(2026);
        const int n = 20_000;
        int variants = 0;
        for (int i = 0; i < n; i++)
            if (RareSightingDirector.PickForContext(phase, weather, track, None, rng)!.IsConditionalVariant) variants++;
        // 85%는 미수집 변종 풀, 나머지 15%는 (미수집 = 전체) 풀에서 고르게 → 0.85 + 0.15 × 변종/전체.
        Assert.InRange(variants / (double)n, 0.85 + 0.15 * variantCount / e - 0.02, 0.85 + 0.15 * variantCount / e + 0.02);

        // 변종을 모두 모았으면 우선 규칙이 사라지고 남은 미수집 기본 풍경을 75% 우선한다 → 0.75 + 0.25 × 기본/전체.
        var gotVariants = eligible.Where(p => p.IsConditionalVariant).Select(p => p.Id).ToArray();
        int baseCount = eligible.Count - variantCount;
        int undiscoveredBase = 0;
        for (int i = 0; i < n; i++)
            if (!RareSightingDirector.PickForContext(phase, weather, track, gotVariants, rng)!.IsConditionalVariant) undiscoveredBase++;
        Assert.InRange(undiscoveredBase / (double)n, 0.75 + 0.25 * baseCount / e - 0.02, 0.75 + 0.25 * baseCount / e + 0.02);
    }

    [Fact]
    public void PickForContext_ReturnsNullWhenNothingMatches()
    {
        // 기본 4종은 모두 시간대 조건이 있고, 낮에는 철새·비행선만 맞는다. 맞는 게 없는 조합을 찾는다.
        foreach (DayPhase phase in Enum.GetValues<DayPhase>())
        {
            bool any = PostcardCatalog.All.Any(p => p.Matches(phase, WeatherKind.Clear, null));
            var picked = RareSightingDirector.PickForContext(phase, WeatherKind.Clear, null, None, new Random(1));
            Assert.Equal(any, picked is not null);
            Assert.True(picked is null || !picked.IsConditionalVariant, "맑은 하늘에서는 변종이 나오지 않는다");
        }
    }

    // ---------------------------------------------------------------- 조율 에지 쿨다운

    [Fact]
    public void OnPlayerWeatherTuned_OnceRollsFiveToTwelveMinutes()
    {
        var samples = new List<double>();
        for (int seed = 0; seed < 300; seed++)
        {
            var d = new RareSightingDirector(new Random(seed));
            Assert.InRange(d.CooldownSeconds, RareSightingDirector.CooldownMinSec, RareSightingDirector.CooldownMaxSec);
            d.OnPlayerWeatherTuned(new Random(seed + 1000));
            samples.Add(d.CooldownSeconds);
        }
        Assert.All(samples, c => Assert.InRange(c, 300.0, 720.0));
        // 분포가 한쪽으로 몰리지 않는다(평균이 가운데 근처).
        Assert.InRange(samples.Average(), 450.0, 570.0);
    }

    [Fact]
    public void TunedWeatherEachFrame_DoesNotCollapseCooldownTo300()
    {
        var samples = new List<double>();
        for (int seed = 0; seed < 200; seed++)
        {
            var d = new RareSightingDirector(new Random(seed));
            double last = -1000.0;
            var rng = new Random(seed + 500);
            // 조율 기상이 켜진 채로 10초 동안 매 프레임(0.1초) 갱신한다.
            for (int f = 0; f < 100; f++)
                d.Update(Ctx(0.1, 10.0 + f * 0.1, WeatherKind.FrostSnow, tuned: true), ref last, out _, rng);
            // 에지에서 한 번 굴린 값에서 경과 시간(10초)만 빠진다.
            samples.Add(d.CooldownSeconds + 10.0);
            // 추가로 OnPlayerWeatherTuned를 불러도 같은 에지에서는 다시 굴리지 않는다.
            double before = d.CooldownSeconds;
            d.OnPlayerWeatherTuned(new Random(1));
            Assert.Equal(before, d.CooldownSeconds);
        }
        Assert.All(samples, c => Assert.InRange(c, 300.0 - 1e-6, 720.0 + 1e-6));
        Assert.True(samples.Max() - samples.Min() > 200.0, "매 프레임 Min이면 300초로 몰린다");
    }

    [Fact]
    public void TunedEdge_RearmsAfterWeatherEndsAndRestoredWeatherDoesNotShorten()
    {
        var d = new RareSightingDirector(new Random(3));
        double last = -1000.0;
        double initial = d.CooldownSeconds;
        Assert.True(initial >= RareSightingDirector.CooldownMinSec);

        // 저장에서 복원한 조율 기상: 에지로 치지 않는다.
        d.MarkTunedWeatherRestored();
        d.Update(Ctx(1.0, 10.0, WeatherKind.MeteorShower, tuned: true), ref last, out _, new Random(1));
        Assert.Equal(initial - 1.0, d.CooldownSeconds, 6);

        // 조율이 끝나면(자연 기상) 에지가 다시 장전되고, 다음 조율에서 한 번 줄어든다.
        d.Update(Ctx(1.0, 11.0, WeatherKind.LightRain, tuned: false), ref last, out _, new Random(1));
        d.Update(Ctx(1.0, 12.0, WeatherKind.FrostSnow, tuned: true), ref last, out _, new Random(1));
        Assert.InRange(d.CooldownSeconds, 299.0, 720.0);

        // 조율이라도 맑음이면 에지가 아니다.
        var clear = new RareSightingDirector(new Random(4));
        double c0 = clear.CooldownSeconds;
        clear.Update(Ctx(1.0, 10.0, WeatherKind.Clear, tuned: true), ref last, out _, new Random(1));
        Assert.Equal(c0 - 1.0, clear.CooldownSeconds, 6);
    }

    [Fact]
    public void TunedEdge_DifferentWeatherShortensAgainButSameWeatherDoesNot()
    {
        var d = new RareSightingDirector(new Random(10));
        double last = -1000.0;
        double now = 1000.0;

        // 첫 조율(LightRain) 후 풍경이 한 번 지나가며 쿨다운이 35~70분으로 돌아간 상황을 만든다.
        d.OnPlayerWeatherTuned(WeatherKind.LightRain, new Random(1));
        bool spawned = false;
        for (int i = 0; i < 200 && !spawned; i++)
        {
            spawned = d.Update(Ctx(5.0, now, WeatherKind.LightRain, tuned: true, phase: DayPhase.Night), ref last, out _, new Random(2 + i));
            now += 5.0;
        }
        Assert.True(spawned);
        for (int i = 0; i < 60 && d.IsActive; i++)
        {
            d.Update(Ctx(5.0, now, WeatherKind.LightRain, tuned: true, phase: DayPhase.Night), ref last, out _, new Random(300 + i));
            now += 5.0;
        }
        Assert.False(d.IsActive);
        double resetCooldown = d.CooldownSeconds;
        Assert.InRange(resetCooldown, RareSightingDirector.CooldownMinSec, RareSightingDirector.CooldownMaxSec);

        // 같은 LightRain을 다시 걸어도(예: 연장/중복 호출) 쿨다운을 또 줄이지 않는다.
        d.OnPlayerWeatherTuned(WeatherKind.LightRain, new Random(4));
        Assert.Equal(resetCooldown, d.CooldownSeconds, 6);

        // 다른 기상(FrostSnow)으로 바꾸면 새 에지로 인정해 300~720초로 한 번 줄인다.
        d.Update(Ctx(1.0, now + 10.0, WeatherKind.FrostSnow, tuned: true, phase: DayPhase.Night), ref last, out _, new Random(5));
        double shortened = d.CooldownSeconds;
        Assert.InRange(shortened, 299.0, 720.0);

        // 같은 FrostSnow가 계속 유지되는 동안에는 다시 줄이지 않는다.
        d.OnPlayerWeatherTuned(WeatherKind.FrostSnow, new Random(6));
        Assert.Equal(shortened, d.CooldownSeconds, 6);
    }

    [Fact]
    public void Update_SpawnsVariantFromContextWhenCooldownEnds()
    {
        var d = new RareSightingDirector(new Random(5));
        double last = -1000.0;
        d.OnPlayerWeatherTuned(new Random(6));
        double now = 1000.0;
        bool started = false;
        for (int i = 0; i < 200 && !started; i++)
        {
            started = d.Update(Ctx(5.0, now, WeatherKind.FrostSnow, tuned: true, phase: DayPhase.Night), ref last, out _, new Random(i));
            now += 5.0;
        }
        Assert.True(started);
        Assert.NotNull(d.Active);
        Assert.True(d.Active!.Matches(DayPhase.Night, WeatherKind.FrostSnow, null));
    }

    // ---------------------------------------------------------------- 신규 배치

    private static (List<FxSpriteDraw> Sprites, FxBounds Bounds, FxLayer Layer, ImmutableArray<string> Prewarm) Sighting(
        string id, double progress, in FxViewport vp)
    {
        var sprites = new List<FxSpriteDraw>();
        SightingFxLayout.Collect(PostcardCatalog.FindById(id), progress, vp, RareFxLayoutTests.Lookup, sprites,
            out var bounds, out var layer, out var prewarm);
        return (sprites, bounds, layer, prewarm);
    }

    [Theory]
    [InlineData(PostcardCatalog.AirshipFleetGoldId, new[] { RareFxSheets.AirshipGold, RareFxSheets.AirshipSmallGold })]
    [InlineData(PostcardCatalog.SunsetBirdsFrostId, new[] { RareFxSheets.SunsetBirdFrost })]
    [InlineData(PostcardCatalog.ExpressPassMidnightId, new[] { RareFxSheets.ExpressLocoMidnight, RareFxSheets.ExpressCoachMidnight })]
    public void PaletteVariants_UseOnlyVariantSheetsWithoutNearTint(string id, string[] sheets)
    {
        var (sprites, bounds, layer, prewarm) = Sighting(id, 0.5, RareFxLayoutTests.ExpandedView);
        Assert.NotEmpty(sprites);
        Assert.All(sprites, s => Assert.Contains(s.SheetId, sheets));
        Assert.All(sprites, s => Assert.False(s.UseNearTint));
        Assert.True(bounds.Width > 1f && bounds.Height > 1f);
        // 원본과 같은 층에 그린다(경로·일정표 공유).
        string baseId = id.Replace("_gold", "").Replace("_frost", "").Replace("_midnight", "");
        Assert.Equal(Sighting(baseId, 0.5, RareFxLayoutTests.ExpandedView).Layer, layer);
        Assert.True(prewarm.IsDefaultOrEmpty);
    }

    [Fact]
    public void EtherFireworks_AlternateTwoEtherShellsWithoutPalmRocket()
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (double p in new[] { 0.05, 0.12, 0.2, 0.33, 0.5, 0.71, 0.9 })
        {
            var (sprites, bounds, layer, prewarm) = Sighting(PostcardCatalog.ClocktowerFireworksEtherId, p, RareFxLayoutTests.ExpandedView);
            Assert.Equal(RareFxMath.SkyLayerFor(RareFxLayoutTests.ExpandedView), layer);
            Assert.Equal(new[] { RareFxSheets.FireworkEtherA, RareFxSheets.FireworkEtherB }, prewarm.ToArray());
            Assert.True(bounds.Width > 1f);
            foreach (var s in sprites) used.Add(s.SheetId);
        }
        Assert.Equal(new[] { RareFxSheets.FireworkEtherA, RareFxSheets.FireworkEtherB }, used.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public void EtherAurora_FadesInAndOutAndStaysInNarrowSky()
    {
        var (start, _, _, _) = Sighting(PostcardCatalog.EtherAuroraId, 0.0, RareFxLayoutTests.ExpandedView);
        Assert.Empty(start); // 처음에는 완전히 투명

        var (mid, bounds, layer, _) = Sighting(PostcardCatalog.EtherAuroraId, 0.5, RareFxLayoutTests.ExpandedView);
        Assert.Equal(3, mid.Count);
        Assert.All(mid, s => Assert.Equal(1f, s.Alpha));
        Assert.All(mid, s => Assert.Equal(RareFxSheets.EtherAurora, s.SheetId));
        Assert.Contains(mid, s => s.FlipX);
        Assert.Equal(FxLayer.SkyBackdrop, layer);
        Assert.True(bounds.Width > 600f);

        var (fadeIn, _, _, _) = Sighting(PostcardCatalog.EtherAuroraId, 0.05, RareFxLayoutTests.ExpandedView);
        Assert.All(fadeIn, s => Assert.InRange(s.Alpha, 0.45f, 0.55f));
        var (fadeOut, _, _, _) = Sighting(PostcardCatalog.EtherAuroraId, 0.95, RareFxLayoutTests.ExpandedView);
        Assert.All(fadeOut, s => Assert.InRange(s.Alpha, 0.45f, 0.55f));

        // 일반 뷰(천장 78도트): 하늘 앞층에서 커튼 밑단(기준점)이 창 안 하늘 띠에 들어온다.
        var vp = RareFxLayoutTests.NormalView;
        var (normal, _, normalLayer, _) = Sighting(PostcardCatalog.EtherAuroraId, 0.5, vp);
        Assert.Equal(FxLayer.SkyFront, normalLayer);
        Assert.Equal(3, normal.Count);
        Assert.All(normal, s => Assert.InRange(s.PivotY, vp.VisibleTopY + 20f, vp.RailY - 20f));

        // 일반 뷰(천장 낮음)와 확대 뷰(천장 224도트)에서 오로라 커튼은 레일 기준 동일한 고정 고도에 머문다(뷰 전환 시 창을 따라 올라가지 않음).
        var mid224 = RareFxLayoutTests.ExpandedView with { VisibleTopY = 700f - 224f * 2f };
        var (midSky, _, _, _) = Sighting(PostcardCatalog.EtherAuroraId, 0.5, mid224);
        Assert.Equal(3, midSky.Count);
        for (int i = 0; i < 3; i++)
            Assert.Equal(vp.RailY - normal[i].PivotY, mid224.RailY - midSky[i].PivotY, 1);

        // 창 천장 높이가 바뀌어도 AuroraAltArt는 고정 고도를 유지한다.
        for (float ceiling = 60f; ceiling <= 400f; ceiling += 20f)
            Assert.Equal(62f, SightingFxLayout.AuroraAltArt(62f, ceiling), 3);
    }

    [Theory]
    [InlineData(WeatherKind.FrostSnow, RareFxSheets.FrostSnowTile)]
    [InlineData(WeatherKind.SunshowerSparkle, RareFxSheets.SunshowerTile)]
    public void Unit4Weather_EmitsOneForegroundTile(WeatherKind kind, string sheet)
    {
        var tiled = new List<FxTiledDraw>();
        var sprites = new List<FxSpriteDraw>();
        var vp = RareFxLayoutTests.ExpandedView;
        WeatherFxLayout.Collect(kind, 1f, 3.3, vp, RareFxLayoutTests.Lookup, tiled, sprites, out var layer);
        Assert.Equal(FxLayer.Foreground, layer);
        Assert.Empty(sprites);
        var t = Assert.Single(tiled);
        Assert.Equal(sheet, t.SheetId);
        Assert.Equal(1f, t.Alpha);
        Assert.True(t.Right > t.Left && t.Bottom > t.Top);
        Assert.True(t.Top <= vp.VisibleTopY, "눈·여우비 타일은 하늘 전체를 덮는다");

        // 세기 0이면 아무것도 그리지 않는다.
        tiled.Clear();
        WeatherFxLayout.Collect(kind, 0f, 3.3, vp, RareFxLayoutTests.Lookup, tiled, sprites, out _);
        Assert.Empty(tiled);
    }

    [Fact]
    public void GoldenSteamMist_EmitsWholeSkyTileAndRailBand()
    {
        var tiled = new List<FxTiledDraw>();
        var sprites = new List<FxSpriteDraw>();
        var vp = RareFxLayoutTests.ExpandedView;
        WeatherFxLayout.Collect(WeatherKind.GoldenSteamMist, 1f, 3.3, vp, RareFxLayoutTests.Lookup, tiled, sprites, out var layer);
        Assert.Equal(FxLayer.Foreground, layer);
        Assert.Empty(sprites);
        Assert.Equal(2, tiled.Count);
        Assert.Equal(RareFxSheets.SteamMistSky, tiled[0].SheetId);
        Assert.Equal(vp.VisibleTopY, tiled[0].Top);
        Assert.Equal(vp.RailY, tiled[0].Bottom);
        Assert.Equal(RareFxSheets.SteamMistBand, tiled[1].SheetId);
        Assert.True(tiled[1].Bottom - tiled[1].Top < vp.RailY - vp.VisibleTopY, "하단 증기 띠는 레일 위 띠다");

        tiled.Clear();
        WeatherFxLayout.Collect(WeatherKind.GoldenSteamMist, 0f, 3.3, vp, RareFxLayoutTests.Lookup, tiled, sprites, out _);
        Assert.Empty(tiled);
    }

    // ---------------------------------------------------------------- 관찰 대화 카탈로그

    private static string Line(string speaker, string mood, string text = "[초안] 관찰") =>
        $"{{ \"speaker\": \"{speaker}\", \"mood\": \"{mood}\", \"text\": \"{text}\" }}";

    private static string ValidJson(Func<int, string>? linesFor = null, int? count = null, int schema = 1)
    {
        var all = PostcardCatalog.All;
        int n = count ?? all.Length;
        var scripts = new List<string>();
        for (int i = 0; i < n; i++)
        {
            string lines = linesFor?.Invoke(i)
                ?? string.Join(", ", Line("girl", "smile"), Line("scientist", "warm"), Line("girl", "neutral"));
            scripts.Add($"{{ \"id\": \"obs_{i}\", \"postcardId\": \"{all[i % all.Length].Id}\", \"title\": \"관찰 {i}\", \"lines\": [ {lines} ] }}");
        }
        return $"{{ \"schemaVersion\": {schema}, \"scripts\": [ {string.Join(", ", scripts)} ] }}";
    }

    [Fact]
    public void SightingScriptCatalog_LoadsValidAndFindsByIdAndPostcard()
    {
        var c = SightingScriptCatalog.LoadFromJson(ValidJson());
        Assert.Equal(PostcardCatalog.All.Length, c.Scripts.Count);
        var s = c.FindByPostcardId(PostcardCatalog.EtherAuroraId);
        Assert.NotNull(s);
        Assert.Same(s, c.FindById(s!.Id));
        Assert.Null(c.FindById("nope"));
        Assert.Null(SightingScriptCatalog.Empty.FindByPostcardId(PostcardCatalog.EtherAuroraId));
    }

    [Fact]
    public void SightingScriptCatalog_RejectsViolations()
    {
        void Rejected(string json) => Assert.Throws<InvalidDataException>(() => SightingScriptCatalog.LoadFromJson(json));
        string two = string.Join(", ", Line("girl", "smile"), Line("scientist", "warm"));
        string six = string.Join(", ", Enumerable.Repeat(Line("girl", "smile"), 6));

        Rejected("");
        Rejected("{ broken");
        Rejected(ValidJson(schema: 2));
        Rejected(ValidJson(count: PostcardCatalog.All.Length - 1));               // 9종 미만
        Rejected(ValidJson(count: PostcardCatalog.All.Length + 1));               // 엽서 중복
        Rejected(ValidJson(i => i == 0 ? two : null!));                            // 3줄 미만
        Rejected(ValidJson(i => i == 0 ? six : null!));                            // 5줄 초과
        Rejected(ValidJson(i => i == 0 ? string.Join(", ", Line("narrator", "neutral"), Line("girl", "smile"), Line("girl", "smile")) : null!));
        Rejected(ValidJson(i => i == 0 ? string.Join(", ", Line("girl", "warm"), Line("girl", "smile"), Line("girl", "smile")) : null!));
        Rejected(ValidJson(i => i == 0 ? string.Join(", ", Line("scientist", "smile"), Line("girl", "smile"), Line("girl", "smile")) : null!));
        Rejected(ValidJson(i => i == 0 ? string.Join(", ", Line("girl", "smile", "  "), Line("girl", "smile"), Line("girl", "smile")) : null!));
        Rejected(ValidJson(i => i == 0 ? string.Join(", ", Line("girl", "smile", new string('가', 59)), Line("girl", "smile"), Line("girl", "smile")) : null!));
        Rejected(ValidJson().Replace(PostcardCatalog.EtherAuroraId, "postcard_unknown"));
        Rejected(ValidJson().Replace("\"id\": \"obs_1\"", "\"id\": \"obs_0\""));

        // 58자 정확히는 통과한다.
        SightingScriptCatalog.LoadFromJson(ValidJson(i => i == 0
            ? string.Join(", ", Line("girl", "smile", new string('가', 58)), Line("girl", "smile"), Line("girl", "smile")) : null!));
    }

    [Fact]
    public void Session_MarksObservedScriptOnceAndSavesIt()
    {
        var baseSession = new GameSession(new TrainSimulation(), new DesktopRail.Core.Story.StoryEngine(Array.Empty<DesktopRail.Core.Story.StoryChapterData>()));
        baseSession.AttachSightingScripts(SightingScriptCatalog.LoadFromJson(ValidJson()));
        baseSession.ClearDirty();
        Assert.False(baseSession.HasObservedSightingScript("obs_0"));
        Assert.True(baseSession.MarkSightingScriptObserved("obs_0"));
        Assert.True(baseSession.IsDirty);
        Assert.False(baseSession.MarkSightingScriptObserved("obs_0"));
        Assert.True(baseSession.HasObservedSightingScript("obs_0"));

        var snap = baseSession.CaptureSnapshot(DateTimeOffset.UtcNow);
        Assert.Equal(new[] { "obs_0" }, snap.Companion!.ObservedSightingScriptIds);
        var restored = GameSession.FromSnapshot(snap, Array.Empty<DesktopRail.Core.Story.StoryChapterData>());
        Assert.True(restored.HasObservedSightingScript("obs_0"));
    }
}
