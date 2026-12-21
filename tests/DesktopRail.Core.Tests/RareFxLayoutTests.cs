using System.Collections.Immutable;
using DesktopRail.Core.Companion;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 희귀 날씨·풍경 배치 순수 함수(RareFxTypes·WeatherFxLayout·SightingFxLayout) 시뮬레이션 테스트.
/// 시트 메타는 game/assets/fx/*.json과 같은 값을 여기 적어 게임 파일 없이 돈다(파일 일치는 RareFxAssetDataTests).
/// </summary>
public class RareFxLayoutTests
{
    internal static readonly Dictionary<string, FxSheetMetrics> Sheets = new(StringComparer.Ordinal)
    {
        [RareFxSheets.RainTile] = new(256, 160, 7, 60, 30f, true, 0f, 0f),
        [RareFxSheets.RainGround] = new(256, 24, 3, 60, 30f, true, 0f, 18f),
        [RareFxSheets.FireflyFar] = new(32, 32, 8, 60, 15f, true, 16f, 16f),
        [RareFxSheets.FireflyMid] = new(32, 32, 8, 60, 15f, true, 16f, 16f),
        [RareFxSheets.FireflyNear] = new(32, 32, 8, 60, 15f, true, 16f, 16f),
        [RareFxSheets.FireflyNear2] = new(32, 32, 8, 60, 15f, true, 16f, 16f),
        [RareFxSheets.MeteorA] = new(220, 120, 6, 49, 20f, false, 212f, 6f),
        [RareFxSheets.MeteorB] = new(220, 120, 6, 49, 20f, false, 212f, 6f),
        [RareFxSheets.FireworkMagenta] = new(240, 248, 8, 55, 15f, false, 120f, 100f),
        [RareFxSheets.FireworkCyan] = new(240, 248, 8, 55, 15f, false, 120f, 100f),
        [RareFxSheets.FireworkRose] = new(240, 248, 8, 55, 15f, false, 120f, 100f),
        [RareFxSheets.FireworkPalm] = new(300, 300, 8, 58, 15f, false, 150f, 288f),
        [RareFxSheets.SunsetBird] = new(48, 40, 4, 18, 15f, true, 24f, 20f),
        [RareFxSheets.Airship] = new(150, 90, 5, 30, 15f, true, 84f, 40f),
        [RareFxSheets.AirshipSmall] = new(150, 90, 5, 30, 15f, true, 84f, 40f),
        [RareFxSheets.ExpressLoco] = new(136, 58, 3, 12, 15f, true, 16f, 55f),
        [RareFxSheets.ExpressCoach] = new(64, 30, 3, 12, 15f, true, 0f, 28f),
        // 단위 ④ 신규 4종 + 팔레트 변종 7종
        [RareFxSheets.FrostSnowTile] = new(256, 160, 7, 60, 15f, true, 0f, 0f),
        [RareFxSheets.SteamMistBand] = new(256, 96, 5, 48, 12f, true, 0f, 88f),
        [RareFxSheets.SteamMistSky] = new(256, 160, 6, 48, 12f, true, 0f, 0f),
        [RareFxSheets.SunshowerTile] = new(256, 160, 7, 60, 30f, true, 0f, 0f),
        [RareFxSheets.EtherAurora] = new(320, 112, 5, 48, 12f, true, 160f, 96f),
        [RareFxSheets.AirshipGold] = new(150, 90, 5, 30, 15f, true, 84f, 40f),
        [RareFxSheets.AirshipSmallGold] = new(150, 90, 5, 30, 15f, true, 84f, 40f),
        [RareFxSheets.SunsetBirdFrost] = new(48, 40, 4, 18, 15f, true, 24f, 20f),
        [RareFxSheets.FireworkEtherA] = new(240, 248, 8, 55, 15f, false, 120f, 100f),
        [RareFxSheets.FireworkEtherB] = new(240, 248, 8, 55, 15f, false, 120f, 100f),
        [RareFxSheets.ExpressLocoMidnight] = new(136, 58, 3, 12, 15f, true, 16f, 55f),
        [RareFxSheets.ExpressCoachMidnight] = new(64, 30, 3, 12, 15f, true, 0f, 28f),
    };

    internal static FxSheetMetrics? Lookup(string name) => Sheets.TryGetValue(name, out var m) ? m : null;

    // 1920 폭 일반 뷰: 창 천장이 레일 위 78도트(px 2 → 156px).
    internal static readonly FxViewport NormalView = new(0f, 0f, 1920f, 200f, 0f, 1920f, 156f, 0f, 1f, 2f);
    // 1920 폭 확대 뷰: 천장 350도트.
    internal static readonly FxViewport ExpandedView = new(0f, 0f, 1920f, 792f, 0f, 1920f, 700f, 0f, 1f, 2f);

    // ---------------------------------------------------------------- 공통 수식

    [Fact]
    public void FxPx_IsRoundedTwiceScaleWithMinimumOne()
    {
        Assert.Equal(2f, RareFxMath.FxPx(1f));
        Assert.Equal(1f, RareFxMath.FxPx(0.2f));
        Assert.Equal(3f, RareFxMath.FxPx(1.5f));
        Assert.Equal(2f, RareFxMath.FxPx(1.25f)); // 2.5 → 짝수 쪽(Godot Mathf.Round와 같다)
    }

    [Fact]
    public void FitSkyAlt_SqueezesIntoBandOnLowCeilingAndRestoresOnHighCeiling()
    {
        // 일반 뷰(천장 78): 설계 고도 82~250이 [천장-26, 천장-6] 띠로 압축된다.
        Assert.Equal(78f - 26f, RareFxMath.FitSkyAlt(82f, 78f, 82f, 250f, -26f, -6f), 3);
        Assert.Equal(78f - 6f, RareFxMath.FitSkyAlt(250f, 78f, 82f, 250f, -26f, -6f), 3);
        Assert.Equal(78f - 16f, RareFxMath.FitSkyAlt(166f, 78f, 82f, 250f, -26f, -6f), 3);
        // 확대 뷰(천장 ≥ designHigh + 20): 원래 고도 그대로.
        Assert.Equal(190f, RareFxMath.FitSkyAlt(190f, 350f, 82f, 250f, -26f, -6f), 3);
        Assert.Equal(300f, RareFxMath.FitSkyAlt(300f, 320f, 128f, 300f, -8f, 40f), 3);
        // 중간 천장(200): 압축값과 원래 고도 사이.
        float squeezed = 200f - 6f;
        float mid = RareFxMath.FitSkyAlt(250f, 200f, 82f, 250f, -26f, -6f);
        Assert.InRange(mid, squeezed, 250f);
    }

    [Fact]
    public void FitSkyAlt_IsMonotonicInAltitudeAndContinuousInCeiling()
    {
        for (float ceiling = 40f; ceiling <= 500f; ceiling += 7f)
        {
            float prev = float.MinValue;
            for (float alt = 82f; alt <= 250f; alt += 2f)
            {
                float y = RareFxMath.FitSkyAlt(alt, ceiling, 82f, 250f, -26f, -6f);
                Assert.True(y >= prev - 1e-3f, $"고도가 거꾸로 간다: ceiling={ceiling}, alt={alt}");
                prev = y;
            }
        }

        // 천장을 0.5도트씩 올릴 때 결과가 튀지 않는다(뷰 전환·창 높이 애니메이션 중 연속).
        foreach (float alt in new[] { 82f, 140f, 250f })
        {
            float last = RareFxMath.FitSkyAlt(alt, 40f, 82f, 250f, -26f, -6f);
            for (float ceiling = 40.5f; ceiling <= 500f; ceiling += 0.5f)
            {
                float y = RareFxMath.FitSkyAlt(alt, ceiling, 82f, 250f, -26f, -6f);
                Assert.True(MathF.Abs(y - last) <= 1.5f, $"불연속: alt={alt}, ceiling={ceiling}, {last} → {y}");
                last = y;
            }
        }
    }

    [Fact]
    public void FxHash_IsDeterministicInUnitRangeAndMatchesLegacyHashes()
    {
        for (uint a = 0; a < 40; a++)
        for (uint b = 0; b < 40; b++)
        for (uint c = 0; c < 6; c++)
        {
            float w = FxHash.Unit01(FxHash.WeatherSeed, a, b, c);
            Assert.InRange(w, 0f, 1f);
            Assert.Equal(w, FxHash.Unit01(FxHash.WeatherSeed, a, b, c));
            // 예전 WeatherHash01 / SightHash01과 비트 단위로 같아 배치가 그대로다.
            Assert.Equal(LegacyHash(a, b, c, 0x9E3779B9u), w);
            Assert.Equal(LegacyHash(a, b, c, 0x5BD1E995u), FxHash.Unit01(FxHash.SightingSeed, a, b, c));
        }
        Assert.NotEqual(FxHash.Unit01(FxHash.WeatherSeed, 71u, 3u, 1u), FxHash.Unit01(FxHash.SightingSeed, 71u, 3u, 1u));
    }

    private static float LegacyHash(uint a, uint b, uint c, uint salt)
    {
        uint h = a * 2654435761u ^ b * 2246822519u ^ c * 3266489917u ^ salt;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        return (h & 0xFFFFu) / 65535f;
    }

    [Fact]
    public void FrameAt_StaysExactAtLargeTimesAndHandlesNegativeAndOneShotBounds()
    {
        var loop = new FxSheetMetrics(32, 32, 8, 60, 15f, true, 16f, 16f);
        // 1,000,000초(약 11.6일) 뒤에도 프레임 한 칸(1/15초) 단위가 정확하다. float였으면 가수 부족으로 0.0625초 단위로 뭉개진다.
        double t = 1_000_000.0;
        long f0 = (long)Math.Floor(t * 15.0);
        Assert.Equal((int)(f0 % 60), loop.FrameAt(t));
        Assert.Equal((int)((f0 + 1) % 60), loop.FrameAt(t + 1.0 / 15.0 + 1e-9));
        Assert.Equal((int)((f0 + 2) % 60), loop.FrameAt(t + 2.0 / 15.0 + 1e-9));
        Assert.InRange(loop.FrameAt(123_456_789.123), 0, 59);

        // 음수 시간: 반복이면 뒤에서부터 감는다.
        Assert.Equal(59, loop.FrameAt(-0.01));
        Assert.Equal(0, loop.FrameAt(0.0));

        // 단발: 0..frames-1 밖은 -1.
        var once = new FxSheetMetrics(220, 120, 6, 49, 20f, false, 212f, 6f);
        Assert.Equal(-1, once.FrameAt(-0.001));
        Assert.Equal(0, once.FrameAt(0.0));
        Assert.Equal(48, once.FrameAt(once.Duration - 0.001));
        Assert.Equal(-1, once.FrameAt(once.Duration));
        Assert.Equal(-1, once.FrameAt(1_000_000.0));
        Assert.Equal(49 / 20f, once.Duration, 5);
    }

    [Fact]
    public void FxSheetMetrics_NormalizesBrokenMeta()
    {
        var m = new FxSheetMetrics(16, 16, 0, 0, 0f, true, 8f, 8f);
        Assert.Equal(1, m.Columns);
        Assert.Equal(1, m.Frames);
        Assert.Equal(15f, m.Fps);
    }

    // ---------------------------------------------------------------- 날씨

    private static (List<FxTiledDraw> Tiled, List<FxSpriteDraw> Sprites, FxLayer Layer) CollectWeather(
        WeatherKind kind, double time, in FxViewport vp, float intensity = 1f)
    {
        var tiled = new List<FxTiledDraw>();
        var sprites = new List<FxSpriteDraw>();
        WeatherFxLayout.Collect(kind, intensity, time, vp, Lookup, tiled, sprites, out var layer);
        return (tiled, sprites, layer);
    }

    [Fact]
    public void LightRain_EmitsRainTileAndGroundBandInForeground()
    {
        var (tiled, sprites, layer) = CollectWeather(WeatherKind.LightRain, 12.3, ExpandedView);
        Assert.Equal(FxLayer.Foreground, layer);
        Assert.Empty(sprites);
        Assert.Equal(2, tiled.Count);
        Assert.Equal(RareFxSheets.RainTile, tiled[0].SheetId);
        Assert.Equal(RareFxSheets.RainGround, tiled[1].SheetId);
        // 비 타일은 레일까지, 물보라 띠는 레일 윗면 기준(pivotY 18도트 위 ~ 6도트 아래).
        Assert.Equal(ExpandedView.RailY, tiled[0].Bottom);
        Assert.Equal(ExpandedView.RailY + 6f * 2f, tiled[1].Bottom);
        Assert.Equal(ExpandedView.RailY - 18f * 2f, tiled[1].Top);
        Assert.All(tiled, d => Assert.Equal(ExpandedView.WorldOriginX, d.AnchorX));
    }

    [Fact]
    public void Weather_BelowVisibleIntensityEmitsNothing()
    {
        foreach (var kind in new[] { WeatherKind.LightRain, WeatherKind.Fireflies, WeatherKind.MeteorShower, WeatherKind.Clear })
        {
            var (tiled, sprites, _) = CollectWeather(kind, 5.0, ExpandedView, intensity: 0.005f);
            Assert.Empty(tiled);
            Assert.Empty(sprites);
        }
    }

    [Fact]
    public void Fireflies_CullOffscreenAltitudesSoNormalViewDrawsFewer()
    {
        var normal = CollectWeather(WeatherKind.Fireflies, 42.0, NormalView).Sprites;
        var expanded = CollectWeather(WeatherKind.Fireflies, 42.0, ExpandedView).Sprites;
        Assert.NotEmpty(normal);
        Assert.True(normal.Count < expanded.Count, $"일반 뷰 {normal.Count} < 확대 뷰 {expanded.Count}");
        // 넣은 것은 모두 보이는 영역과 겹친다.
        Assert.All(normal, d => Assert.True(RareFxMath.IsSpriteVisible(NormalView, Sheets[d.SheetId], d.PivotX, d.PivotY)));
        Assert.All(expanded, d => Assert.InRange(d.Alpha, 0f, 1f));

        // 반딧불이 수 x (잔상 포함) 상한: 먼 40(잔상 0) + 중간 40(잔상 2) + 가까운 30(잔상 3) = 40 + 120 + 120.
        Assert.True(expanded.Count <= 280);
    }

    [Fact]
    public void Fireflies_WrapHorizontallyAndStayWithinSkyWidth()
    {
        var shifted = NormalView with { Left = -500f, Right = 2500f, Bottom = 2000f, RailY = 1000f };
        var sprites = CollectWeather(WeatherKind.Fireflies, 1234.5, shifted).Sprites;
        Assert.All(sprites, d => Assert.InRange(d.PivotX, shifted.WorldOriginX, shifted.WorldOriginX + shifted.SkyWidth));
    }

    [Fact]
    public void MeteorShower_SwitchesLayerByCeiling()
    {
        var normal = CollectWeather(WeatherKind.MeteorShower, 5.5, NormalView);
        var expanded = CollectWeather(WeatherKind.MeteorShower, 5.5, ExpandedView);
        Assert.Equal(FxLayer.SkyFront, normal.Layer);
        Assert.Equal(FxLayer.SkyBackdrop, expanded.Layer);
        Assert.NotEmpty(normal.Sprites);
        Assert.NotEmpty(expanded.Sprites);
        Assert.All(expanded.Sprites, d => Assert.True(d.SheetId is RareFxSheets.MeteorA or RareFxSheets.MeteorB));

        // 경계: 천장 160도트 미만이면 앞, 이상이면 뒤.
        var at159 = NormalView with { RailY = 159f * 2f };
        var at160 = NormalView with { RailY = 160f * 2f };
        Assert.Equal(FxLayer.SkyFront, CollectWeather(WeatherKind.MeteorShower, 5.5, at159).Layer);
        Assert.Equal(FxLayer.SkyBackdrop, CollectWeather(WeatherKind.MeteorShower, 5.5, at160).Layer);
    }

    [Fact]
    public void Weather_SameTimeGivesIdenticalOutput()
    {
        foreach (var kind in new[] { WeatherKind.LightRain, WeatherKind.Fireflies, WeatherKind.MeteorShower })
        {
            var a = CollectWeather(kind, 98765.4321, ExpandedView);
            var b = CollectWeather(kind, 98765.4321, ExpandedView);
            Assert.Equal(a.Tiled, b.Tiled);
            Assert.Equal(a.Sprites, b.Sprites);
        }
    }

    // ---------------------------------------------------------------- 풍경

    private static (List<FxSpriteDraw> Sprites, FxBounds Bounds, FxLayer Layer, ImmutableArray<string> Prewarm) CollectSighting(
        string id, double progress, in FxViewport vp)
    {
        var sprites = new List<FxSpriteDraw>();
        SightingFxLayout.Collect(PostcardCatalog.FindById(id), progress, vp, Lookup, sprites, out var bounds, out var layer, out var prewarm);
        return (sprites, bounds, layer, prewarm);
    }

    public static IEnumerable<object[]> SightingIds() =>
        PostcardCatalog.All.Select(p => new object[] { p.Id });

    [Theory]
    [MemberData(nameof(SightingIds))]
    public void Sighting_SameProgressGivesIdenticalOutput(string id)
    {
        foreach (double p in new[] { 0.0, 0.137, 0.5, 0.91, 1.0 })
        {
            var a = CollectSighting(id, p, ExpandedView);
            var b = CollectSighting(id, p, ExpandedView);
            Assert.Equal(a.Sprites, b.Sprites);
            Assert.Equal(a.Bounds, b.Bounds);
            Assert.Equal(a.Layer, b.Layer);
        }
        // 범위 밖 진행률은 0..1로 자른다.
        Assert.Equal(CollectSighting(id, 1.0, ExpandedView).Sprites, CollectSighting(id, 1.7, ExpandedView).Sprites);
    }

    [Theory]
    [MemberData(nameof(SightingIds))]
    public void Sighting_BoundsAreValidMidway(string id)
    {
        var r = CollectSighting(id, 0.5, ExpandedView);
        Assert.False(r.Bounds.IsEmpty);
        Assert.True(r.Bounds.Width >= 1f && r.Bounds.Height >= 1f);
        // 불꽃(기본·에테르)은 0.5(=60초)가 새 회차 시작이라 아직 쏜 발이 없을 수 있다. 나머지는 편대가 창 안에 있다.
        if (id is not (PostcardCatalog.ClocktowerFireworksId or PostcardCatalog.ClocktowerFireworksEtherId))
            Assert.NotEmpty(r.Sprites);
    }

    [Fact]
    public void AirshipFleet_ThreeShipsLeftToRightWithFullBoundsEvenWhenCulled()
    {
        var mid = CollectSighting(PostcardCatalog.AirshipFleetId, 0.5, ExpandedView);
        Assert.Equal(3, mid.Sprites.Count);
        Assert.Equal(2, mid.Sprites.Count(d => d.SheetId == RareFxSheets.AirshipSmall));
        Assert.Equal(RareFxSheets.Airship, mid.Sprites[^1].SheetId); // 선두는 마지막(위)에
        Assert.Equal(FxLayer.Foreground, mid.Layer);

        float LeadX(double p) => CollectSighting(PostcardCatalog.AirshipFleetId, p, ExpandedView with { Left = -5000f, Right = 9000f })
            .Sprites.Single(d => d.SheetId == RareFxSheets.Airship).PivotX;
        Assert.True(LeadX(0.6) > LeadX(0.3), "비행선은 왼쪽에서 오른쪽으로");

        // 시작 직후: 호위함은 창 왼쪽 밖이라 그리지 않지만, 클릭 영역은 편대 전체(창 밖 포함)다.
        var start = CollectSighting(PostcardCatalog.AirshipFleetId, 0.0, ExpandedView);
        Assert.True(start.Sprites.Count < 3);
        Assert.True(start.Bounds.X < ExpandedView.Left);
        Assert.True(start.Bounds.Width > 330f * 2f * 0.5f);
    }

    [Fact]
    public void SunsetBirds_FifteenBirdsRightToLeft()
    {
        var wide = ExpandedView with { Left = -5000f, Right = 9000f };
        var mid = CollectSighting(PostcardCatalog.SunsetBirdsId, 0.5, wide);
        Assert.Equal(15, mid.Sprites.Count);
        Assert.All(mid.Sprites, d => Assert.True(d.UseNearTint));
        float lead03 = CollectSighting(PostcardCatalog.SunsetBirdsId, 0.3, wide).Sprites[0].PivotX;
        float lead06 = CollectSighting(PostcardCatalog.SunsetBirdsId, 0.6, wide).Sprites[0].PivotX;
        Assert.True(lead06 < lead03, "철새는 오른쪽에서 왼쪽으로");
        // 클릭 영역은 15마리를 모두 감싼다.
        Assert.All(mid.Sprites, d => Assert.InRange(d.PivotX, mid.Bounds.X, mid.Bounds.X + mid.Bounds.Width));
    }

    [Fact]
    public void ClocktowerFireworks_PrewarmsFourSheetsAndSwitchesSkyLayer()
    {
        var normal = CollectSighting(PostcardCatalog.ClocktowerFireworksId, 6.0 / 120.0, NormalView);
        var expanded = CollectSighting(PostcardCatalog.ClocktowerFireworksId, 6.0 / 120.0, ExpandedView);
        Assert.Equal(FxLayer.SkyFront, normal.Layer);
        Assert.Equal(FxLayer.SkyBackdrop, expanded.Layer);
        Assert.Equal(4, normal.Prewarm.Length);
        Assert.Contains(RareFxSheets.FireworkPalm, normal.Prewarm);
        Assert.Equal(normal.Prewarm.Length, normal.Prewarm.Distinct().Count());
        Assert.NotEmpty(normal.Sprites);
        Assert.NotEmpty(expanded.Sprites);
        Assert.False(normal.Bounds.IsEmpty);
        // 일반 뷰 클릭 영역은 창 위 끝 근처(지붕선 위 띠)를 덮는다.
        Assert.True(normal.Bounds.Y < NormalView.VisibleTopY + 30f * 2f);

        // 풍경 시작 프레임에는 아직 쏜 발이 없다(시트를 찾지 않아 미리 올리기가 먼저 돈다).
        var first = CollectSighting(PostcardCatalog.ClocktowerFireworksId, 0.0, ExpandedView);
        Assert.Empty(first.Sprites);
        Assert.False(first.Bounds.IsEmpty);
    }

    [Fact]
    public void ExpressPass_PassesTwiceRightToLeft()
    {
        var wide = ExpandedView with { Left = -5000f, Right = 9000f };
        var a = CollectSighting(PostcardCatalog.ExpressPassId, 0.25, wide);
        var b = CollectSighting(PostcardCatalog.ExpressPassId, 0.75, wide);
        Assert.Equal(6, a.Sprites.Count); // 객차 5 + 기관차
        Assert.Equal(RareFxSheets.ExpressLoco, a.Sprites[^1].SheetId);
        // 두 번째 통과의 같은 위상 = 같은 위치.
        Assert.Equal(a.Sprites[^1].PivotX, b.Sprites[^1].PivotX, 2);
        float x1 = CollectSighting(PostcardCatalog.ExpressPassId, 0.1, wide).Sprites[^1].PivotX;
        float x2 = CollectSighting(PostcardCatalog.ExpressPassId, 0.4, wide).Sprites[^1].PivotX;
        Assert.True(x2 < x1, "급행열차는 오른쪽에서 왼쪽으로");
        Assert.Equal(a.Bounds.X, a.Sprites[^1].PivotX, 2);
    }

    [Fact]
    public void Sighting_NullOrUnknownIdGivesEmptyBounds()
    {
        var sprites = new List<FxSpriteDraw> { default };
        SightingFxLayout.Collect(null, 0.5, ExpandedView, Lookup, sprites, out var b1, out var l1, out var p1);
        Assert.True(b1.IsEmpty);
        Assert.Equal(FxBounds.Empty, b1);
        Assert.Single(sprites); // 덧붙이기만 하고 기존 항목은 건드리지 않는다
        Assert.True(p1.IsEmpty);

        var unknown = PostcardCatalog.All[0] with { Id = "postcard_unknown" };
        SightingFxLayout.Collect(unknown, 0.5, ExpandedView, Lookup, sprites, out var b2, out _, out _);
        Assert.Equal(FxBounds.Empty, b2);
        Assert.Single(sprites);

        // 필수 시트가 없으면 클릭 영역도 없다(빈 하늘 클릭 수집 방지).
        SightingFxLayout.Collect(PostcardCatalog.FindById(PostcardCatalog.SunsetBirdsId), 0.5, ExpandedView,
            _ => null, sprites, out var b3, out _, out _);
        Assert.True(b3.IsEmpty);
    }

    [Fact]
    public void Sighting_CulledSpritesAreAllVisible()
    {
        foreach (var p in PostcardCatalog.All)
        foreach (double progress in new[] { 0.02, 0.3, 0.6, 0.98 })
        foreach (var vp in new[] { NormalView, ExpandedView })
        {
            var r = CollectSighting(p.Id, progress, vp);
            Assert.All(r.Sprites, d => Assert.True(RareFxMath.IsSpriteVisible(vp, Sheets[d.SheetId], d.PivotX, d.PivotY, d.FlipX)));
            Assert.All(r.Sprites, d => Assert.True(d.Frame >= 0));
        }
    }

    [Fact]
    public void IsSpriteVisible_RespectsAsymmetricPivotWhenFlipped()
    {
        // 비대칭 시트 ExpressLoco(FrameW=136, PivotX=16, px=2):
        // 정방향 그려짐 [pivotX - 32, pivotX + 240], 좌우 반전 그려짐 [pivotX - 240, pivotX + 32].
        var loco = Sheets[RareFxSheets.ExpressLoco];
        // pivotX=250 → 정방향 [218, 490], 반전 [10, 282]. 뷰포트 Left=300이면 정방향만 겹치고 반전은 밖이다.
        var rightViewport = ExpandedView with { Left = 300f, Right = 1920f };
        Assert.True(RareFxMath.IsSpriteVisible(rightViewport, loco, 250f, 500f, flipX: false));
        Assert.False(RareFxMath.IsSpriteVisible(rightViewport, loco, 250f, 500f, flipX: true));

        // 반대로 pivotX=-100 → 정방향 [-132, 140], 반전 [-340, -68]. 뷰포트 Left=0이면 정방향은 보이고 반전은 왼쪽 밖이다.
        Assert.True(RareFxMath.IsSpriteVisible(ExpandedView, loco, -100f, 500f, flipX: false));
        Assert.False(RareFxMath.IsSpriteVisible(ExpandedView, loco, -100f, 500f, flipX: true));

        // pivotX=100 → 정방향 [68, 340], 반전 [-140, 132]. 뷰포트 Right=50이면 반전만 겹친다.
        var leftViewport = ExpandedView with { Left = -500f, Right = 50f };
        Assert.False(RareFxMath.IsSpriteVisible(leftViewport, loco, 100f, 500f, flipX: false));
        Assert.True(RareFxMath.IsSpriteVisible(leftViewport, loco, 100f, 500f, flipX: true));
    }
}
