using System.Collections.Immutable;

namespace DesktopRail.Core.Companion;

/// <summary>
/// 희귀 날씨·풍경 pixelfx 시트 이름(game/assets/fx/&lt;이름&gt;.png + .json). tools/pixelfx/fx.mjs의 SHEETS 표와 1:1이다
/// (RareFxAssetDataTests가 확인). 게임·Core는 이 상수만 쓰고 문자열을 다시 적지 않는다.
/// </summary>
public static class RareFxSheets
{
    public const string Airship = "airship";
    public const string AirshipSmall = "airship_small";
    public const string ExpressCoach = "express_coach";
    public const string ExpressLoco = "express_loco";
    public const string FireflyFar = "firefly_far";
    public const string FireflyMid = "firefly_mid";
    public const string FireflyNear = "firefly_near";
    public const string FireflyNear2 = "firefly_near2";
    public const string FireworkCyan = "firework_cyan";
    public const string FireworkMagenta = "firework_magenta";
    public const string FireworkPalm = "firework_palm";
    public const string FireworkRose = "firework_rose";
    public const string MeteorA = "meteor_a";
    public const string MeteorB = "meteor_b";
    public const string RainGround = "rain_ground";
    public const string RainTile = "rain_tile";
    public const string SunsetBird = "sunset_bird";

    // 동반자 v2 단위 ④: 조율 기상 신규 3종 · 에테르 오로라 · 복합 조건부 풍경 팔레트 변종(COMPANION_V2_TECH 3.1·3.2절)
    public const string FrostSnowTile = "frost_snow_tile";
    public const string SteamMistBand = "steam_mist_band";
    public const string SteamMistSky = "steam_mist_sky";
    public const string SunshowerTile = "sunshower_tile";
    public const string EtherAurora = "ether_aurora";
    public const string AirshipGold = "airship_gold";
    public const string AirshipSmallGold = "airship_small_gold";
    public const string SunsetBirdFrost = "sunset_bird_frost";
    public const string FireworkEtherA = "firework_ether_a";
    public const string FireworkEtherB = "firework_ether_b";
    public const string ExpressLocoMidnight = "express_loco_midnight";
    public const string ExpressCoachMidnight = "express_coach_midnight";

    public static ImmutableArray<string> All { get; } = ImmutableArray.Create(
        Airship, AirshipSmall, ExpressCoach, ExpressLoco,
        FireflyFar, FireflyMid, FireflyNear, FireflyNear2,
        FireworkCyan, FireworkMagenta, FireworkPalm, FireworkRose,
        MeteorA, MeteorB, RainGround, RainTile, SunsetBird,
        FrostSnowTile, SteamMistBand, SteamMistSky, SunshowerTile, EtherAurora,
        AirshipGold, AirshipSmallGold, SunsetBirdFrost, FireworkEtherA, FireworkEtherB,
        ExpressLocoMidnight, ExpressCoachMidnight);
}

/// <summary>
/// 희귀 효과 배치에 쓰는 화면 정보(Godot 비의존). 좌표는 모두 창 로컬 화면 픽셀이다.
/// - Left/Top/Right/Bottom: 그리는 사각형(고정 캔버스에서는 Top이 음수일 수 있다).
/// - VisibleTopY: 실제로 보이는 위 끝(고정 캔버스는 0, 그 밖에는 Top과 같다). 세로 컬링 기준.
/// - WorldOriginX: 일반 뷰 세계의 왼쪽 끝(중간 뷰의 cameraShiftX 포함). RefWidth: 일반 뷰 기준 폭.
/// - Px: 도트 1칸의 화면 픽셀(RareFxMath.FxPx).
/// </summary>
public readonly record struct FxViewport(
    float Left,
    float Top,
    float Right,
    float Bottom,
    float WorldOriginX,
    float RefWidth,
    float RailY,
    float VisibleTopY,
    float Scale,
    float Px)
{
    /// <summary>창 위 끝이 레일 위 몇 도트인지. 1920 폭 일반 뷰 약 78, 확대 뷰 330 이상.</summary>
    public float SkyCeilingArt => (RailY - VisibleTopY) / Px;

    /// <summary>하늘 효과가 가로로 퍼지는 폭(px). 좁은 창에서도 최소 320dp.</summary>
    public float SkyWidth => MathF.Max(RareFxMath.MinSkyWidthDp * Scale, RefWidth);
}

/// <summary>pixelfx 시트의 meta.pixelfx(프레임 크기·열 수·프레임 수·fps·반복·기준점).</summary>
public readonly struct FxSheetMetrics
{
    private const float DefaultFps = 15f;

    public FxSheetMetrics(int frameW, int frameH, int columns, int frames, float fps, bool loop, float pivotX, float pivotY)
    {
        FrameW = frameW;
        FrameH = frameH;
        Columns = Math.Max(1, columns);
        Frames = Math.Max(1, frames);
        Fps = fps > 0f ? fps : DefaultFps;
        Loop = loop;
        PivotX = pivotX;
        PivotY = pivotY;
    }

    public int FrameW { get; }
    public int FrameH { get; }
    public int Columns { get; }
    public int Frames { get; }
    public float Fps { get; }
    public bool Loop { get; }
    public float PivotX { get; }
    public float PivotY { get; }
    public float Duration => Frames / Fps;

    /// <summary>
    /// 경과 시간(초)의 프레임. 반복이면 감고, 한 번이면 범위 밖에서 -1.
    /// double로 계산해 앱을 오래 켜 두어도(float 가수 24비트) 프레임이 뭉개지지 않는다.
    /// </summary>
    public int FrameAt(double seconds)
    {
        long f = (long)Math.Floor(seconds * Fps);
        if (Loop)
            return (int)(((f % Frames) + Frames) % Frames);
        return f < 0 || f >= Frames ? -1 : (int)f;
    }
}

/// <summary>효과를 그릴 층.</summary>
public enum FxLayer
{
    /// <summary>도시 실루엣 뒤(SkyLayerRenderer의 afterFarRidge 시점). 하늘이 넓은 확대 뷰.</summary>
    SkyBackdrop,
    /// <summary>하늘 바로 뒤, 실루엣 앞. 천장이 낮은 일반·중간 뷰의 유성·불꽃.</summary>
    SkyFront,
    /// <summary>
    /// 전경. 날씨(비·반딧불이)는 열차·파티클 위, 풍경(비행선·철새·급행열차)은 테두리선 뒤·정류장 앞에 그린다.
    /// </summary>
    Foreground,
}

/// <summary>시트 프레임 하나를 기준점(Pivot)이 화면 (PivotX, PivotY)에 오게 그린다. UseNearTint면 장면 근경 색을 곱한다.</summary>
public readonly record struct FxSpriteDraw(
    string SheetId,
    int Frame,
    float PivotX,
    float PivotY,
    float Alpha,
    bool UseNearTint,
    bool FlipX);

/// <summary>타일 시트를 [Left, Right) x [Top, Bottom)에 anchorX·Bottom 기준 격자로 깐다.</summary>
public readonly record struct FxTiledDraw(
    string SheetId,
    int Frame,
    float AnchorX,
    float Left,
    float Right,
    float Top,
    float Bottom,
    float Alpha);

/// <summary>희귀 풍경 클릭 영역(화면 px). 크기 0이면 없음.</summary>
public readonly record struct FxBounds(float X, float Y, float Width, float Height)
{
    public static FxBounds Empty => default;
    public bool IsEmpty => Width <= 0f || Height <= 0f;
}

/// <summary>결정적 해시(같은 입력 → 같은 [0, 1] 값). 시드로 효과군을 나눈다.</summary>
public static class FxHash
{
    /// <summary>날씨(반딧불이·유성) 해시 시드. 이전 WeatherHash01의 상수와 같아 배치가 그대로다.</summary>
    public const uint WeatherSeed = 0x9E3779B9u;
    /// <summary>풍경(철새) 해시 시드. 이전 SightHash01의 상수와 같다.</summary>
    public const uint SightingSeed = 0x5BD1E995u;

    public static float Unit01(uint seed, uint a, uint b, uint c = 0u)
    {
        uint h = a * 2654435761u ^ b * 2246822519u ^ c * 3266489917u ^ seed;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        return (h & 0xFFFFu) / 65535f;
    }
}

/// <summary>희귀 효과 공통 수식.</summary>
public static class RareFxMath
{
    /// <summary>창 천장(레일 위 도트)이 이보다 낮으면 유성·불꽃을 도시 실루엣 앞(SkyFront)에 그린다(일반·중간 뷰).</summary>
    public const float SkyFxFrontCeilingArt = 160f;

    /// <summary>하늘 효과 가로 폭의 최소값(dp).</summary>
    public const float MinSkyWidthDp = 320f;

    /// <summary>FitSkyAlt가 압축을 풀기 시작하는 천장(도트). 이 아래에서는 띠에 완전히 모은다.</summary>
    private const float FitReleaseStartArt = 130f;

    /// <summary>천장이 designHigh보다 이만큼 높아지면 원래 고도로 완전히 돌아간다.</summary>
    private const float FitReleaseMarginArt = 20f;

    /// <summary>도트 1칸 = 화면 round(2*scale)px(장면 도트와 같은 정수 배율, 최소 1).</summary>
    public static float FxPx(float scale) => MathF.Max(1f, MathF.Round(2f * scale));

    /// <summary>
    /// 확대 뷰 기준으로 짠 하늘 효과 고도(designLow~designHigh)를 지금 창에 맞춘다.
    /// 천장이 낮은 일반 뷰에서는 [천장+bandLow, 천장+bandHigh] 띠로 비례 압축해 지붕선 위 좁은 하늘에 모두 보이게 하고,
    /// 천장이 높아질수록 원래 고도로 부드럽게 돌아간다(중간 높이 창에서 튀지 않게).
    /// </summary>
    public static float FitSkyAlt(float altArt, float skyCeilingArt, float designLow, float designHigh, float bandLow, float bandHigh)
    {
        float u = Math.Clamp((altArt - designLow) / (designHigh - designLow), 0f, 1f);
        float squeezed = skyCeilingArt + bandLow + u * (bandHigh - bandLow);
        float k = Math.Clamp((skyCeilingArt - FitReleaseStartArt) / (designHigh + FitReleaseMarginArt - FitReleaseStartArt), 0f, 1f);
        return squeezed + (altArt - squeezed) * k;
    }

    /// <summary>천장 높이로 하늘 효과(유성·불꽃) 층을 고른다.</summary>
    public static FxLayer SkyLayerFor(in FxViewport vp) =>
        vp.SkyCeilingArt < SkyFxFrontCeilingArt ? FxLayer.SkyFront : FxLayer.SkyBackdrop;

    /// <summary>스프라이트 사각형이 보이는 영역 [Left, Right] x [VisibleTopY, Bottom]과 겹치는지(flipX 시 반전 기준점 반영).</summary>
    public static bool IsSpriteVisible(in FxViewport vp, in FxSheetMetrics m, float pivotX, float pivotY, bool flipX = false)
    {
        float pivotOffsetX = flipX ? (m.FrameW - m.PivotX) : m.PivotX;
        float left = MathF.Floor(pivotX) - pivotOffsetX * vp.Px;
        float top = MathF.Floor(pivotY) - m.PivotY * vp.Px;
        return left + m.FrameW * vp.Px >= vp.Left && left <= vp.Right
            && top + m.FrameH * vp.Px >= vp.VisibleTopY && top <= vp.Bottom;
    }

    /// <summary>보일 때만 넣는다. 프레임이 -1(끝난 단발 효과)이면 넣지 않는다.</summary>
    public static void AddIfVisible(List<FxSpriteDraw> output, in FxViewport vp, in FxSheetMetrics m, in FxSpriteDraw draw)
    {
        if (draw.Frame < 0 || !IsSpriteVisible(vp, m, draw.PivotX, draw.PivotY, draw.FlipX)) return;
        output.Add(draw);
    }
}
