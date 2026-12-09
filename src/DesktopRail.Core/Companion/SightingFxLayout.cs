using System.Collections.Immutable;

namespace DesktopRail.Core.Companion;

/// <summary>
/// 희귀 풍경 4종 배치 계산(순수 함수, COMPANION_CONTENT_TECH.md 2.5·2.6절). 편대 배치·이동 경로·불꽃 일정표만 정하고
/// 그리기는 게임 계층이 한다.
/// - 좌표는 railY + worldOriginX + refW에 고정해 일반 뷰 ↔ 확대 뷰 ↔ 중간 뷰 전환 때 튀지 않는다.
/// - 시간 기준은 하나다: elapsed = clamp(progress, 0, 1) * 엽서 DurationSeconds. 위치·출렁임·날갯짓·프레임 모두 이것으로
///   계산해, 같은 진행률이면 언제 그려도 같은 그림이다(접혔다 돌아와도 어긋나지 않는다).
/// - 클릭 영역(bounds)은 화면 밖으로 잘라 내기 전 편대·효과 전체로 잡고, 그리기 목록에는 보이는 스프라이트만 넣는다.
/// </summary>
public static class SightingFxLayout
{
    /// <summary>불꽃놀이가 풍경 시작 직후 미리 올릴 시트(셸 3색 + 황금 야자수).</summary>
    public static ImmutableArray<string> FireworkPrewarmSheets { get; } = ImmutableArray.Create(
        RareFxSheets.FireworkMagenta, RareFxSheets.FireworkCyan, RareFxSheets.FireworkRose, RareFxSheets.FireworkPalm);

    /// <summary>
    /// 풍경 하나의 그리기 목록을 spritesOut 뒤에 덧붙인다(호출부가 비운다).
    /// 알 수 없는 ID·null·필수 시트가 없으면 bounds = Empty이고 아무것도 넣지 않는다.
    /// </summary>
    public static void Collect(
        PostcardDefinition? sighting,
        double progress,
        in FxViewport vp,
        Func<string, FxSheetMetrics?> metrics,
        List<FxSpriteDraw> spritesOut,
        out FxBounds bounds,
        out FxLayer layer,
        out ImmutableArray<string> prewarmSheets)
    {
        bounds = FxBounds.Empty;
        layer = FxLayer.Foreground;
        prewarmSheets = ImmutableArray<string>.Empty;
        if (sighting is null) return;

        float t = (float)Math.Clamp(progress, 0.0, 1.0);
        double elapsed = Math.Clamp(progress, 0.0, 1.0) * sighting.DurationSeconds;
        switch (sighting.Id)
        {
            case PostcardCatalog.AirshipFleetId:
                bounds = CollectAirshipFleet(t, elapsed, vp, metrics, spritesOut);
                break;
            case PostcardCatalog.SunsetBirdsId:
                bounds = CollectSunsetBirds(t, elapsed, vp, metrics, spritesOut);
                break;
            case PostcardCatalog.ClocktowerFireworksId:
                layer = RareFxMath.SkyLayerFor(vp);
                prewarmSheets = FireworkPrewarmSheets;
                bounds = CollectClocktowerFireworks(elapsed, vp, metrics, spritesOut);
                break;
            case PostcardCatalog.ExpressPassId:
                bounds = CollectExpressPass(elapsed, sighting.DurationSeconds, vp, metrics, spritesOut);
                break;
        }
    }

    /// <summary>클릭 영역을 모으는 누적기(컬링 전 전체 기준).</summary>
    private struct BoundsAccumulator
    {
        private float _minX, _minY, _maxX, _maxY;
        private bool _any;

        public void Add(float left, float top, float right, float bottom)
        {
            if (!_any)
            {
                (_minX, _minY, _maxX, _maxY, _any) = (left, top, right, bottom, true);
                return;
            }
            _minX = MathF.Min(_minX, left);
            _minY = MathF.Min(_minY, top);
            _maxX = MathF.Max(_maxX, right);
            _maxY = MathF.Max(_maxY, bottom);
        }

        public readonly FxBounds ToBounds() => _any
            ? new FxBounds(_minX, _minY, MathF.Max(1f, _maxX - _minX), MathF.Max(1f, _maxY - _minY))
            : FxBounds.Empty;
    }

    // -------------------------------------------------------------------------
    // 1. 황동 비행선 3척 편대: 왼쪽에서 오른쪽으로 천천히 유영(선두 큰 배 + 호위 작은 배 2척, 각자 상하로 출렁임)
    // -------------------------------------------------------------------------
    private const float AirshipFleetWidthArt = 330f;
    private const float AirshipEnterLeadFrac = 0.30f;  // 시작 때 선두가 편대 폭의 30%만큼 창 왼쪽 밖
    private const float AirshipLeadAltArt = 84f;       // 선두 고도(일반 뷰 지붕 위 띠)
    private const float AirshipBobFreq = 0.9f;         // rad/초
    private const float AirshipBobArt = 2.5f;
    private const float AirshipEscortTintAlpha = 0.96f;

    /// <summary>(선두 기준 가로·세로 어긋남[도트], 작은 배 여부, 출렁임 위상). 호위함을 먼저 그려 선두가 위에 온다.</summary>
    private static readonly (float Dx, float Dy, bool Small, float Phase)[] AirshipFormation =
    {
        (-150f, -34f, true, 1.4f),
        (-176f, 30f, true, 2.8f),
        (0f, 0f, false, 0f),
    };

    private static FxBounds CollectAirshipFleet(float t, double elapsed, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        if (metrics(RareFxSheets.Airship) is not { } lead) return FxBounds.Empty;
        var escort = metrics(RareFxSheets.AirshipSmall);
        float px = vp.Px;
        float w = vp.SkyWidth;
        float fleetW = AirshipFleetWidthArt * px;
        float leadX = vp.WorldOriginX - fleetW * AirshipEnterLeadFrac + (w + fleetW * (1f + AirshipEnterLeadFrac)) * t;

        var acc = new BoundsAccumulator();
        foreach (var s in AirshipFormation)
        {
            bool useEscort = s.Small && escort is not null;
            var sheet = useEscort ? escort!.Value : lead;
            string sheetId = useEscort ? RareFxSheets.AirshipSmall : RareFxSheets.Airship;
            float bob = MathF.Round((float)Math.Sin(elapsed * AirshipBobFreq + s.Phase) * AirshipBobArt) * px;
            float x = leadX + s.Dx * px;
            float y = vp.RailY - (AirshipLeadAltArt - s.Dy) * px + bob;
            // 호위함은 한 걸음 뒤 대기층이라 장면 색을 조금 더 받는다.
            var draw = new FxSpriteDraw(sheetId, sheet.FrameAt(elapsed + s.Phase), x, y,
                s.Small ? AirshipEscortTintAlpha : 1f, UseNearTint: s.Small, FlipX: false);
            RareFxMath.AddIfVisible(spritesOut, vp, sheet, draw);
            float left = x - sheet.PivotX * px, top = y - sheet.PivotY * px;
            acc.Add(left, top, left + sheet.FrameW * px, top + sheet.FrameH * px);
        }
        return acc.ToBounds();
    }

    // -------------------------------------------------------------------------
    // 2. 노을빛 철새 떼: 15마리 V자 편대가 오른쪽에서 왼쪽으로(날갯짓 위상과 고도가 조금씩 다름)
    // -------------------------------------------------------------------------
    private const uint BirdHashKey = 31u;
    private const int BirdCount = 15;
    private const float BirdFlockWidthArt = 240f;
    private const float BirdEnterFrac = 0.2f;     // 시작 때 선두가 편대 폭의 20%만큼 창 오른쪽 밖
    private const float BirdExitFrac = 1.4f;      // 끝날 때까지 이동하는 여분(편대 폭 비율)
    private const float BirdAltArt = 76f;
    private const float BirdRankSpacingArt = 26f; // V자 한 줄 뒤로 갈 때마다 가로 간격
    private const float BirdRankDropArt = 5f;     // 한 줄마다 위아래 벌어짐
    private const float BirdJitterXArt = 6f;
    private const float BirdDriftFreq = 1.1f, BirdDriftPhaseStep = 0.9f, BirdDriftArt = 2f;

    private static FxBounds CollectSunsetBirds(float t, double elapsed, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        if (metrics(RareFxSheets.SunsetBird) is not { } bird) return FxBounds.Empty;
        float px = vp.Px;
        float w = vp.SkyWidth;
        float flockW = BirdFlockWidthArt * px;
        float leadX = vp.WorldOriginX + w + flockW * BirdEnterFrac - (w + flockW * BirdExitFrac) * t;
        float baseY = vp.RailY - BirdAltArt * px;

        var acc = new BoundsAccumulator();
        for (int i = 0; i < BirdCount; i++)
        {
            int rank = (i + 1) / 2;
            int side = (i % 2 == 0) ? 1 : -1;
            float jitterX = (FxHash.Unit01(FxHash.SightingSeed, BirdHashKey, (uint)i, 1u) - 0.5f) * BirdJitterXArt;
            float bx = leadX + (rank * BirdRankSpacingArt + (i == 0 ? 0f : jitterX)) * px;
            float drift = MathF.Round((float)Math.Sin(elapsed * BirdDriftFreq + i * BirdDriftPhaseStep) * BirdDriftArt);
            float by = baseY + ((i == 0 ? 0f : side * rank * BirdRankDropArt) + drift) * px;
            double phase = FxHash.Unit01(FxHash.SightingSeed, BirdHashKey, (uint)i, 2u) * bird.Duration;
            RareFxMath.AddIfVisible(spritesOut, vp, bird,
                new FxSpriteDraw(RareFxSheets.SunsetBird, bird.FrameAt(elapsed + phase), bx, by, 1f, UseNearTint: true, FlipX: false));
            acc.Add(bx - bird.PivotX * px, by - bird.PivotY * px,
                bx + (bird.FrameW - bird.PivotX) * px, by + (bird.FrameH - bird.PivotY) * px);
        }
        return acc.ToBounds();
    }

    // -------------------------------------------------------------------------
    // 3. 시계탑 너머 불꽃놀이: 20초 13발 일정표를 엽서 표시 시간 동안 반복(회차마다 색·위치·좌우가 바뀜).
    //    확대 뷰에서는 낮은 무리(레일 위 82~92도트)와 높은 무리(190~250도트)로 하늘을 채우고,
    //    하늘이 좁은 일반 뷰에서는 FitSkyAlt로 모두 지붕선 위 띠(창 위 끝 6~26도트 아래)에 모아 터뜨린다.
    // -------------------------------------------------------------------------
    private const double FireworkCycleSec = 20.0;
    private const float FireworkCycleShiftFrac = 0.05f;  // 회차마다 가로로 -5%/0/+5% 옮긴다
    private const float FireworkMinXFrac = 0.06f, FireworkMaxXFrac = 0.94f;
    private const float FireworkDesignLowArt = 82f, FireworkDesignHighArt = 250f;
    private const float FireworkBandLowArt = -26f, FireworkBandHighArt = -6f;
    private const float PalmBurstArt = 192f; // pixelfx explosions/firework-rocket.js의 HIGH
    // 클릭 영역: 가장 낮게 터지는 꽃 중심 아래 10도트 ~ 가장 높은 꽃 위 80도트, 가로는 하늘 폭의 4~96%.
    private const float FireworkBoundsBelowArt = 10f, FireworkBoundsAboveArt = 80f;
    private const float FireworkBoundsXFrac = 0.04f, FireworkBoundsWidthFrac = 0.92f;

    private static readonly string[] FireworkShellSheets =
        { RareFxSheets.FireworkMagenta, RareFxSheets.FireworkCyan, RareFxSheets.FireworkRose };

    /// <summary>(시작 초, 가로 위치 비율, 터지는 고도[도트], 셸 색 번호 또는 -1=황금 야자수)</summary>
    private static readonly (float T0, float XFrac, float AltArt, int Shell)[] FireworkSchedule =
    {
        (0.2f,  0.18f,  86f, 0),
        (1.6f,  0.74f, 236f, 1),
        (2.9f,  0.46f,  84f, -1),
        (4.4f,  0.88f,  90f, 2),
        (5.6f,  0.30f, 218f, 1),
        (7.0f,  0.62f,  82f, 0),
        (8.5f,  0.08f,  92f, 1),
        (9.6f,  0.12f, 200f, -1),
        (11.0f, 0.36f,  88f, 2),
        (12.6f, 0.80f, 190f, 2),
        (14.0f, 0.70f,  84f, -1),
        (15.2f, 0.52f, 250f, 0),
        (15.7f, 0.24f,  90f, 1),
    };

    private static float FitFireworkAlt(float altArt, float ceiling) => RareFxMath.FitSkyAlt(
        altArt, ceiling, FireworkDesignLowArt, FireworkDesignHighArt, FireworkBandLowArt, FireworkBandHighArt);

    private static FxBounds CollectClocktowerFireworks(double elapsed, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        float px = vp.Px;
        float w = vp.SkyWidth;
        float ceiling = vp.SkyCeilingArt;
        int cycleIdx = (int)(elapsed / FireworkCycleSec);
        double curSec = elapsed % FireworkCycleSec;
        float cycleShift = ((cycleIdx % 3) - 1) * FireworkCycleShiftFrac;

        for (int i = 0; i < FireworkSchedule.Length; i++)
        {
            var s = FireworkSchedule[i];
            double age = curSec - s.T0;
            if (age < 0.0) continue;   // 아직 안 쏜 발은 시트를 찾지도 않는다(미리 올리기 순서를 지킨다)
            float x = vp.WorldOriginX + w * Math.Clamp(s.XFrac + cycleShift, FireworkMinXFrac, FireworkMaxXFrac);
            bool flip = ((cycleIdx + i) & 1) == 1;
            float alt = FitFireworkAlt(s.AltArt, ceiling);
            if (s.Shell < 0)
            {
                if (metrics(RareFxSheets.FireworkPalm) is not { } palm) continue;
                // 야자수 시트의 기준점은 발사 지점(바닥)이고 기준점 위 PalmBurstArt에서 터진다.
                // 발사 지점을 '터질 고도 - PalmBurstArt'에 두면 상승 꼬리는 도시 실루엣·고가선 뒤에 가려진다.
                RareFxMath.AddIfVisible(spritesOut, vp, palm, new FxSpriteDraw(RareFxSheets.FireworkPalm, palm.FrameAt(age),
                    x, vp.RailY - (alt - PalmBurstArt) * px, 1f, false, flip));
                continue;
            }
            string shellId = FireworkShellSheets[(s.Shell + cycleIdx) % FireworkShellSheets.Length];
            if (metrics(shellId) is not { } shell) continue;
            RareFxMath.AddIfVisible(spritesOut, vp, shell, new FxSpriteDraw(shellId, shell.FrameAt(age),
                x, vp.RailY - alt * px, 1f, false, flip));
        }

        // 클릭 영역(FitSkyAlt로 창 높이에 맞춘 고도 기준). 시트가 없어도 하늘 영역으로 잡는다.
        float lowAlt = FitFireworkAlt(FireworkDesignLowArt, ceiling) - FireworkBoundsBelowArt;
        float highAlt = FitFireworkAlt(FireworkDesignHighArt, ceiling) + FireworkBoundsAboveArt;
        return new FxBounds(vp.WorldOriginX + w * FireworkBoundsXFrac, vp.RailY - highAlt * px,
            w * FireworkBoundsWidthFrac, (highAlt - lowAlt) * px);
    }

    // -------------------------------------------------------------------------
    // 4. 반대편 급행열차 교차: 표시 시간을 2구간으로 나눠 기관차 + 객차 5량 편성이 오른쪽에서 왼쪽으로 2회 통과
    // -------------------------------------------------------------------------
    private const int ExpressPassCount = 2;
    private const int ExpressCarCount = 5;
    // 기관차 기준점 = 앞코 아래(레일), 객차 기준점 = 왼쪽 아래(레일).
    // 첫 객차는 기준점 +95도트(운전실 뒤 연결판), 객차끼리는 62도트 간격(express-coach.js 차체 외곽선 폭).
    private const float ExpressLocoBodyArt = 95f;
    private const float ExpressCoachArt = 62f;
    private const double ExpressCoachPhaseSec = 0.13;// 객차마다 흔들림 프레임을 조금씩 어긋낸다

    private static FxBounds CollectExpressPass(double elapsed, double duration, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        if (metrics(RareFxSheets.ExpressLoco) is not { } loco || metrics(RareFxSheets.ExpressCoach) is not { } coach)
            return FxBounds.Empty;
        float px = vp.Px;
        float w = vp.SkyWidth;
        float trainW = (ExpressLocoBodyArt + ExpressCarCount * ExpressCoachArt) * px;
        float lead = loco.PivotX * px;
        double passDuration = duration / ExpressPassCount;
        float passT = passDuration > 0.0 ? (float)((elapsed / passDuration) % 1.0) : 0f;
        float x = vp.WorldOriginX + w + lead - (w + trainW + lead * 2f) * passT;

        // 객차를 먼저(뒤에서 앞으로) 넣고 기관차를 마지막에 얹어 증기가 객차 위로 흐르게 한다.
        for (int car = ExpressCarCount - 1; car >= 0; car--)
        {
            float cx = x + (ExpressLocoBodyArt + car * ExpressCoachArt) * px;
            RareFxMath.AddIfVisible(spritesOut, vp, coach, new FxSpriteDraw(RareFxSheets.ExpressCoach,
                coach.FrameAt(elapsed + car * ExpressCoachPhaseSec), cx, vp.RailY, 1f, UseNearTint: true, FlipX: false));
        }
        RareFxMath.AddIfVisible(spritesOut, vp, loco, new FxSpriteDraw(RareFxSheets.ExpressLoco,
            loco.FrameAt(elapsed), x, vp.RailY, 1f, UseNearTint: true, FlipX: false));

        float h = MathF.Max(loco.PivotY, coach.PivotY) * px;
        return new FxBounds(x, vp.RailY - h, trainW, h);
    }
}
