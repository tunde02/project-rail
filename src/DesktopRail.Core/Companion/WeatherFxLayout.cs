namespace DesktopRail.Core.Companion;

/// <summary>
/// 희귀 날씨 배치 계산(순수 함수). "시각 → (시트, 프레임, 위치, 알파) 목록"만 만들고 그리기는 게임 계층이 한다.
/// - 좌표는 railY(레일 기준선) + worldOriginX(cameraShiftX 포함) + refW(기준 폭)에 고정해 뷰 전환 때 튀지 않는다.
/// - 가랑비: 가로·세로로 이어지는 빗줄기 타일을 레일 위 하늘 전체에 깔고, 레일 위 물보라 띠를 따로 깐다.
/// - 반딧불이: 한 마리 시트(깊이 3종)를 110개체가 각자 경로·위상·잔상으로 레일 근처부터 하늘 높이까지 떠다닌다.
/// - 유성우: 단발 유성 시트 2종을 10초 주기 일정표로 하늘 전체 폭·2단 고도에 띄운다.
/// - 단위 ④ 조율 기상: 서리눈·여우비는 가랑비 타일처럼 하늘 전체에, 황금 증기 안개는 물보라 띠처럼 레일 위에 가로로 깐다.
/// 화면 밖(가로·세로) 스프라이트는 넣지 않는다.
/// </summary>
public static class WeatherFxLayout
{
    /// <summary>이 세기 이하면 그리지 않는다(페이드 끝자락).</summary>
    public const float MinVisibleIntensity = 0.01f;

    /// <summary>
    /// 날씨 하나의 그리기 목록을 tiledOut·spritesOut 뒤에 덧붙인다(호출부가 비운다). layer는 그릴 층.
    /// metrics는 시트 메타를 돌려주고, 없는 시트는 null이라 그 효과를 건너뛴다.
    /// </summary>
    public static void Collect(
        WeatherKind weather,
        float intensity,
        double animTime,
        in FxViewport vp,
        Func<string, FxSheetMetrics?> metrics,
        List<FxTiledDraw> tiledOut,
        List<FxSpriteDraw> spritesOut,
        out FxLayer layer)
    {
        layer = weather == WeatherKind.MeteorShower ? RareFxMath.SkyLayerFor(vp) : FxLayer.Foreground;
        if (intensity <= MinVisibleIntensity) return;
        switch (weather)
        {
            case WeatherKind.LightRain:
                CollectLightRain(intensity, animTime, vp, metrics, tiledOut);
                break;
            case WeatherKind.Fireflies:
                CollectFireflies(intensity, animTime, vp, metrics, spritesOut);
                break;
            case WeatherKind.MeteorShower:
                CollectMeteorShower(intensity, animTime, vp, metrics, spritesOut);
                break;
            case WeatherKind.FrostSnow:
                CollectSkyTile(RareFxSheets.FrostSnowTile, intensity, animTime, vp, metrics, tiledOut);
                break;
            case WeatherKind.SunshowerSparkle:
                CollectSkyTile(RareFxSheets.SunshowerTile, intensity, animTime, vp, metrics, tiledOut);
                break;
            case WeatherKind.GoldenSteamMist:
                CollectRailBand(RareFxSheets.SteamMistBand, intensity, animTime, vp, metrics, tiledOut);
                break;
        }
    }

    // -------------------------------------------------------------------------
    // 가랑비
    // -------------------------------------------------------------------------
    private static void CollectLightRain(float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxTiledDraw> tiledOut)
    {
        CollectSkyTile(RareFxSheets.RainTile, intensity, animTime, vp, metrics, tiledOut);
        // 레일 위 물보라·옅은 물안개 띠(효과의 y=0이 레일 윗면)
        CollectRailBand(RareFxSheets.RainGround, intensity, animTime, vp, metrics, tiledOut);
    }

    /// <summary>
    /// 하늘 타일(가랑비·서리눈·여우비)을 레일 위 보이는 하늘 전체에 깐다. 격자는 레일(Bottom)에 맞춰 위로 쌓이므로
    /// 위 끝을 보이는 곳까지만 잡아도 무늬가 그대로다.
    /// </summary>
    private static void CollectSkyTile(string sheetId, float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxTiledDraw> tiledOut)
    {
        if (metrics(sheetId) is { } tile)
            tiledOut.Add(new FxTiledDraw(sheetId, tile.FrameAt(animTime), vp.WorldOriginX,
                vp.Left, vp.Right, vp.VisibleTopY, vp.RailY, intensity));
    }

    /// <summary>레일 위 가로 띠(물보라·황금 증기 안개). 시트의 기준점 y가 레일 윗면에 오도록 한 줄만 가로로 이어 깐다.</summary>
    private static void CollectRailBand(string sheetId, float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxTiledDraw> tiledOut)
    {
        if (metrics(sheetId) is not { } band) return;
        float bottom = vp.RailY + (band.FrameH - band.PivotY) * vp.Px;
        tiledOut.Add(new FxTiledDraw(sheetId, band.FrameAt(animTime), vp.WorldOriginX,
            vp.Left, vp.Right, bottom - band.FrameH * vp.Px, bottom, intensity));
    }

    // -------------------------------------------------------------------------
    // 반딧불이: 타일을 이어 깔면 같은 무늬가 512px마다 되풀이되어, 한 마리 시트를 개체마다 다른 경로·위상으로 띄운다.
    // -------------------------------------------------------------------------
    private const uint FireflyHashKey = 71u;
    private const int FireflyCount = 110;
    private const int FireflyFarCount = 40;     // 0..39 먼 것
    private const int FireflyMidEnd = 80;       // 40..79 중간, 80..109 가까운 것
    private const int FireflyBlink2Every = 3;   // 가까운 것의 1/3은 두 번 깜빡이는 시트
    private const float FireflyAlphaFar = 0.85f;

    // 깊이별 이동 폭·속도 배율(먼 것일수록 작고 느리다)
    private const float FireflyDepthKFar = 0.55f;
    private const float FireflyDepthKMid = 0.8f;
    private const float FireflyDepthKNear = 1f;

    // 고도 분포: 55%는 레일~지붕 높이(4~70도트), 25%는 지붕 위 띠(70~130도트), 20%는 확대 뷰 하늘(130~300도트)
    private const float FireflyLowBandShare = 0.55f;
    private const float FireflyRoofBandShare = 0.80f;
    private const float FireflyLowMinArt = 4f, FireflyLowSpanArt = 66f;
    private const float FireflyRoofMinArt = 70f, FireflyRoofSpanArt = 60f;
    private const float FireflyHighMinArt = 130f, FireflyHighSpanArt = 170f;

    // 경로: 가로 흐름(도트/초), 사인 흔들림 진폭(도트)·주파수(rad/초)
    private const float FireflyDriftArtPerSec = 3f;
    private const float FireflySwayXMinArt = 12f, FireflySwayXSpanArt = 20f;
    private const float FireflySwayYMinArt = 5f, FireflySwayYSpanArt = 9f;
    private const float FireflyFreqXMin = 0.25f, FireflyFreqXSpan = 0.35f;
    private const float FireflyFreqYMin = 0.40f, FireflyFreqYSpan = 0.50f;
    private const float FireflyTimeOffsetLoops = 3f;   // 깜빡임 위상: 시트 길이의 0~3배

    private const float FireflyFacingLookAheadSec = 0.2f;  // 이만큼 뒤 위치로 좌우 방향을 본다
    private const float FireflyTrailStepSec = 0.09f;       // 잔상 간격
    private const float FireflyTrailAlpha = 0.22f;

    private static readonly string[] FireflySheets =
        { RareFxSheets.FireflyFar, RareFxSheets.FireflyMid, RareFxSheets.FireflyNear, RareFxSheets.FireflyNear2 };

    /// <summary>반딧불이 한 개체의 경로 매개변수(해시로 정한다).</summary>
    private readonly record struct FireflyPath(
        float AltArt, float Cx, float Ax, float Ay, float F1, float F2, float Ph1, float Ph2, float K, float WArt);

    private static void CollectFireflies(float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        float px = vp.Px;
        float wArt = vp.SkyWidth / px;
        for (int i = 0; i < FireflyCount; i++)
        {
            int depth = i < FireflyFarCount ? 0 : (i < FireflyMidEnd ? 1 : 2);
            int sheetIdx = depth == 2 && (i % FireflyBlink2Every == 0) ? 3 : depth;
            string sheetId = FireflySheets[sheetIdx];
            if (metrics(sheetId) is not { } sheet) continue;
            float k = depth == 0 ? FireflyDepthKFar : (depth == 1 ? FireflyDepthKMid : FireflyDepthKNear);

            uint id = (uint)i;
            float band = H(id, 12u);
            float altR = H(id, 2u);
            float altArt = band < FireflyLowBandShare ? FireflyLowMinArt + altR * FireflyLowSpanArt
                : band < FireflyRoofBandShare ? FireflyRoofMinArt + altR * FireflyRoofSpanArt
                : FireflyHighMinArt + altR * FireflyHighSpanArt;
            var path = new FireflyPath(
                AltArt: altArt,
                Cx: H(id, 1u) * wArt,
                Ax: (FireflySwayXMinArt + H(id, 3u) * FireflySwayXSpanArt) * k,
                Ay: (FireflySwayYMinArt + H(id, 4u) * FireflySwayYSpanArt) * k,
                F1: FireflyFreqXMin + H(id, 5u) * FireflyFreqXSpan,
                F2: FireflyFreqYMin + H(id, 6u) * FireflyFreqYSpan,
                Ph1: H(id, 7u) * MathF.Tau,
                Ph2: H(id, 8u) * MathF.Tau,
                K: k,
                WArt: wArt);
            double timeOffset = H(id, 9u) * sheet.Duration * FireflyTimeOffsetLoops;

            var pos = ComputeFireflyPos(path, animTime, vp);
            int frame = sheet.FrameAt(animTime + timeOffset);
            float a = intensity * (depth == 0 ? FireflyAlphaFar : 1f);

            // 시트의 가까운 반딧불이는 몸이 등불 오른쪽(오른쪽을 봄)이라 왼쪽으로 갈 때 뒤집는다.
            bool flip = ComputeFireflyPos(path, animTime + FireflyFacingLookAheadSec, vp).X < pos.X;

            // 잔상: 같은 프레임을 지나온 자리에 옅게(가까울수록 길게)
            int trail = depth == 0 ? 0 : depth + 1;
            for (int tr = trail; tr >= 1; tr--)
            {
                var tp = ComputeFireflyPos(path, animTime - tr * FireflyTrailStepSec, vp);
                float ta = a * FireflyTrailAlpha * (1f - tr / (trail + 1f));
                RareFxMath.AddIfVisible(spritesOut, vp, sheet, new FxSpriteDraw(sheetId, frame, tp.X, tp.Y, ta, false, flip));
            }
            RareFxMath.AddIfVisible(spritesOut, vp, sheet, new FxSpriteDraw(sheetId, frame, pos.X, pos.Y, a, false, flip));
        }
    }

    private static float H(uint id, uint salt) => FxHash.Unit01(FxHash.WeatherSeed, FireflyHashKey, id, salt);

    /// <summary>반딧불이의 t초 화면 위치(가로는 하늘 폭으로 감는다, 도트 격자에 맞춘다).</summary>
    private static (float X, float Y) ComputeFireflyPos(in FireflyPath p, double t, in FxViewport vp)
    {
        // 큰 t에서도 위상이 뭉개지지 않게 double로 계산한 뒤 감은 값만 float로 쓴다.
        double x = ((p.Cx - t * FireflyDriftArtPerSec * p.K + p.Ax * Math.Sin(t * p.F1 + p.Ph1)) % p.WArt + p.WArt) % p.WArt;
        double y = p.AltArt + p.Ay * Math.Sin(t * p.F2 + p.Ph2);
        return (vp.WorldOriginX + MathF.Round((float)x) * vp.Px, vp.RailY - MathF.Round((float)y) * vp.Px);
    }

    // -------------------------------------------------------------------------
    // 유성우: 10초에 10개 일정표. 확대 뷰에서는 낮은 무리(128~150도트)와 높은 무리로 하늘을 채우고,
    // 일반 뷰는 FitSkyAlt로 모두 창 위 끝 바로 아래~위에서 출발해 지붕선 위 띠를 비스듬히 가로지른다.
    // -------------------------------------------------------------------------
    private const double MeteorCycleSec = 10.0;
    private const float MeteorJitterXFrac = 0.10f;   // 회차마다 가로 위치 흔들림(하늘 폭 비율)
    private const float MeteorJitterYArt = 30f;      // 회차마다 고도 흔들림(도트)
    private const float MeteorMinXFrac = 0.04f, MeteorMaxXFrac = 1.02f;
    private const float MeteorDesignLowArt = 128f, MeteorDesignHighArt = 300f;
    private const float MeteorBandLowArt = -8f, MeteorBandHighArt = 40f;

    /// <summary>(시작 초, 가로 위치 비율, 레일 위 출발 고도[도트], 큰 유성 여부)</summary>
    private static readonly (float T0, float XFrac, float AltArt, bool Big)[] MeteorSchedule =
    {
        (0.3f, 0.22f, 140f, false),
        (1.2f, 0.58f, 260f, false),
        (2.1f, 0.84f, 132f, false),
        (3.1f, 0.40f, 300f, true),
        (4.0f, 0.96f, 210f, false),
        (5.0f, 0.70f, 148f, true),
        (6.0f, 0.16f, 240f, false),
        (6.9f, 0.48f, 128f, false),
        (7.9f, 0.90f, 285f, true),
        (8.9f, 0.32f, 190f, false),
    };

    private static void CollectMeteorShower(float intensity, double animTime, in FxViewport vp, Func<string, FxSheetMetrics?> metrics, List<FxSpriteDraw> spritesOut)
    {
        float w = vp.SkyWidth;
        float ceiling = vp.SkyCeilingArt;
        int cycleIdx = (int)Math.Floor(animTime / MeteorCycleSec);
        var small = metrics(RareFxSheets.MeteorA);
        var big = metrics(RareFxSheets.MeteorB);
        float alpha = MathF.Min(1f, intensity);
        // 지난 회차의 늦은 유성이 아직 날고 있을 수 있어 직전 회차도 본다.
        for (int c = -1; c <= 0; c++)
        {
            int ci = cycleIdx + c;
            double local = animTime - ci * MeteorCycleSec;
            for (int i = 0; i < MeteorSchedule.Length; i++)
            {
                var m = MeteorSchedule[i];
                var sheetN = m.Big ? big : small;
                if (sheetN is not { } sheet) continue;
                int frame = sheet.FrameAt(local - m.T0);
                if (frame < 0) continue;
                // 주기마다 위치를 조금씩 흔들어 같은 하늘이 되풀이되지 않게 한다.
                float jx = (FxHash.Unit01(FxHash.WeatherSeed, (uint)ci, (uint)i, 3u) - 0.5f) * MeteorJitterXFrac;
                float jy = (FxHash.Unit01(FxHash.WeatherSeed, (uint)ci, (uint)i, 4u) - 0.5f) * MeteorJitterYArt;
                float x = vp.WorldOriginX + w * Math.Clamp(m.XFrac + jx, MeteorMinXFrac, MeteorMaxXFrac);
                float alt = RareFxMath.FitSkyAlt(m.AltArt + jy, ceiling, MeteorDesignLowArt, MeteorDesignHighArt, MeteorBandLowArt, MeteorBandHighArt);
                float y = vp.RailY - alt * vp.Px;
                RareFxMath.AddIfVisible(spritesOut, vp, sheet,
                    new FxSpriteDraw(m.Big ? RareFxSheets.MeteorB : RareFxSheets.MeteorA, frame, x, y, alpha, false, false));
            }
        }
    }
}
