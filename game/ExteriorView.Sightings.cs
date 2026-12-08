using System;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// pixelfx 기법(firework-burst.js / firework-rocket.js / feather-burst.js / sparkle)을 네이티브 Godot C#으로 구현한
/// 희귀 풍경 4종 렌더러(COMPANION_CONTENT_TECH.md 2.5절).
/// - 모든 좌표는 railY(레일 기준선) + worldOriginX(cameraShiftX 포함) + refW(기준 폭)에 고정되어
///   일반 뷰 ↔ 확대 뷰 ↔ 중간 뷰 전환 시 1px도 튀지 않는다.
/// </summary>
public sealed partial class ExteriorView
{
    public Rect2 RareSightingBounds { get; private set; }

    // pixelfx firework-burst.js 황금 코어 램프 (dark -> hot white)
    private static readonly Color[] FwGoldRamp =
    {
        new(0.29f, 0.17f, 0.03f), // 0
        new(0.53f, 0.32f, 0.05f), // 1
        new(0.77f, 0.52f, 0.07f), // 2
        new(0.94f, 0.71f, 0.14f), // 3
        new(1.00f, 0.88f, 0.40f), // 4
        new(1.00f, 0.96f, 0.77f), // 5
        new(1.00f, 1.00f, 1.00f), // 6
    };

    // 4종 불꽃놀이 컬러 램프 (magenta / cyan / rose-gold / emerald)
    private static readonly Color[][] FwColorRamps =
    {
        new Color[] { new(0.24f, 0.04f, 0.20f), new(0.44f, 0.08f, 0.38f), new(0.69f, 0.13f, 0.56f), new(0.96f, 0.24f, 0.82f), new(1.00f, 0.53f, 0.90f), new(1.00f, 0.82f, 0.96f), Colors.White },
        new Color[] { new(0.05f, 0.16f, 0.23f), new(0.10f, 0.35f, 0.47f), new(0.21f, 0.64f, 0.78f), new(0.40f, 0.82f, 0.96f), new(0.68f, 0.93f, 1.00f), new(0.86f, 0.98f, 1.00f), Colors.White },
        new Color[] { new(0.32f, 0.07f, 0.11f), new(0.58f, 0.14f, 0.20f), new(0.86f, 0.26f, 0.32f), new(1.00f, 0.48f, 0.46f), new(1.00f, 0.74f, 0.66f), new(1.00f, 0.90f, 0.84f), Colors.White },
        new Color[] { new(0.06f, 0.22f, 0.16f), new(0.12f, 0.44f, 0.32f), new(0.22f, 0.72f, 0.52f), new(0.44f, 0.92f, 0.66f), new(0.72f, 1.00f, 0.82f), new(0.90f, 1.00f, 0.92f), Colors.White },
    };

    private static float SightHash01(uint a, uint b, uint c = 0u)
    {
        uint h = a * 2654435761u ^ b * 2246822519u ^ c * 3266489917u ^ 0x5BD1E995u;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        return (h & 0xFFFFu) / 65535f;
    }

    private void DrawRareSighting(
        CanvasItem canvas,
        Rect2 viewport,
        float worldOriginX,
        float refW,
        float railY,
        float scale,
        PostcardDefinition? sighting,
        double progress)
    {
        RareSightingBounds = new Rect2();
        if (sighting is null) return;

        float t = (float)Math.Clamp(progress, 0.0, 1.0);
        switch (sighting.Id)
        {
            case PostcardCatalog.AirshipFleetId:
                DrawAirshipFleet(canvas, worldOriginX, refW, railY, scale, t);
                break;
            case PostcardCatalog.SunsetBirdsId:
                DrawSunsetBirds(canvas, worldOriginX, refW, railY, scale, t);
                break;
            case PostcardCatalog.ClocktowerFireworksId:
                DrawClocktowerFireworks(canvas, worldOriginX, refW, railY, scale, t);
                break;
            case PostcardCatalog.ExpressPassId:
                DrawExpressPass(canvas, worldOriginX, refW, railY, scale, t);
                break;
        }
    }

    private Color TintNear(float r, float g, float b, float a = 1f) =>
        new(r * _nearTint.R, g * _nearTint.G, b * _nearTint.B, a);

    // -------------------------------------------------------------------------
    // 1. 황동 비행선 3척 편대 (장엄한 저속 유영 + 서치라이트 + 축제 제등 + 3줄 깃발 + 반짝이)
    // -------------------------------------------------------------------------
    private void DrawAirshipFleet(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        float w = MathF.Max(320f * scale, refW);
        float fleetW = 190f * scale;
        float leadX = worldOriginX - fleetW * 0.35f + (w + fleetW * 1.35f) * t;
        float baseY = railY - 96f * scale;

        ReadOnlySpan<(float dx, float dy, float sm)> offsets = stackalloc (float, float, float)[]
        {
            (0f, 0f, 1.15f),
            (-92f * scale, -30f * scale, 0.84f),
            (-108f * scale, 26f * scale, 0.90f),
        };

        Color cOutline = TintNear(0.20f, 0.13f, 0.11f, 0.96f);
        Color cShadow = TintNear(0.44f, 0.28f, 0.16f, 0.98f);
        Color cMid = TintNear(0.76f, 0.54f, 0.26f, 0.98f);
        Color cLight = TintNear(0.94f, 0.78f, 0.44f, 0.98f);
        Color cSpec = TintNear(1.00f, 0.95f, 0.78f, 0.96f);
        Color cRedStripe = TintNear(0.80f, 0.22f, 0.20f, 0.96f);
        Color cGoldTrim = new(1.00f, 0.86f, 0.40f, 0.96f);
        Color cLantern = new(1.00f, 0.92f, 0.62f, 0.98f);

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < offsets.Length; i++)
        {
            var (dx, dy, sm) = offsets[i];
            float p = MathF.Max(1.5f, Mathf.Round(2f * scale * sm));
            float bob = MathF.Sin(_animTime * 1.15f + i * 1.4f) * 2.6f * scale;
            float cx = Mathf.Floor(leadX + dx);
            float cy = Mathf.Floor(baseY + dy + bob);
            float hw = 26f * scale * sm;
            float hh = 10f * scale * sm;

            // 선두 서치라이트 원뿔(따뜻한 황금빛 2겹)
            if (i == 0)
            {
                Vector2 nose = new(cx + hw + p, cy + hh * 0.2f);
                var outerCone = new Vector2[]
                {
                    nose,
                    nose + new Vector2(58f * scale, -10f * scale),
                    nose + new Vector2(58f * scale, 22f * scale),
                };
                var innerCone = new Vector2[]
                {
                    nose,
                    nose + new Vector2(32f * scale, -4f * scale),
                    nose + new Vector2(32f * scale, 10f * scale),
                };
                canvas.DrawColoredPolygon(outerCone, new Color(1.00f, 0.88f, 0.52f, 0.11f));
                canvas.DrawColoredPolygon(innerCone, new Color(1.00f, 0.94f, 0.70f, 0.20f));
            }

            // 꼬리 지느러미 (상/하 황동 테두리 + 붉은 날개)
            canvas.DrawRect(new Rect2(cx - hw - p * 2.5f, cy - hh * 1.05f, p * 4.5f, hh * 0.78f), cRedStripe);
            canvas.DrawRect(new Rect2(cx - hw - p * 2.5f, cy + hh * 0.28f, p * 4.5f, hh * 0.78f), cShadow);

            // 5단 픽셀 스텝 타원형 기낭
            canvas.DrawRect(new Rect2(cx - hw + p, cy - hh - p, (hw - p) * 2f, (hh + p) * 2f), cOutline);
            canvas.DrawRect(new Rect2(cx - hw - p, cy - hh + p, (hw + p) * 2f, (hh - p) * 2f), cOutline);
            canvas.DrawRect(new Rect2(cx - hw, cy - hh, hw * 2f, hh * 2f), cShadow);
            canvas.DrawRect(new Rect2(cx - hw + p, cy - hh, (hw - p) * 2f, hh * 1.35f), cMid);
            canvas.DrawRect(new Rect2(cx - hw * 0.84f, cy - hh + p * 0.5f, hw * 1.54f, hh * 0.65f), cLight);
            canvas.DrawRect(new Rect2(cx - hw * 0.55f, cy - hh + p, hw * 0.92f, p), cSpec);

            // 중앙 붉은 띠 + 상하 금빛 몰딩 + 세로 보강 리브
            canvas.DrawRect(new Rect2(cx - hw, cy - p * 0.8f, hw * 2f, p * 1.6f), cRedStripe);
            canvas.DrawRect(new Rect2(cx - hw + p, cy - p * 1.2f, (hw - p) * 2f, p * 0.5f), cGoldTrim);
            canvas.DrawRect(new Rect2(cx - hw + p, cy + p * 0.8f, (hw - p) * 2f, p * 0.5f), cGoldTrim);
            for (int rib = -1; rib <= 1; rib++)
            {
                float rx = Mathf.Floor(cx + rib * hw * 0.42f);
                canvas.DrawRect(new Rect2(rx, cy - hh + p, p * 0.7f, hh * 2f - p * 2f), new Color(cOutline.R, cOutline.G, cOutline.B, 0.32f));
            }

            // 하부 곤돌라 + 조타실 창문 + 회전 프로펠러 + 흔들리는 축제 제등
            float gw = hw * 0.82f;
            float gh = p * 2.6f;
            float gy = cy + hh + p * 1.6f;
            canvas.DrawLine(new Vector2(cx - gw * 0.4f, cy + hh), new Vector2(cx - gw * 0.35f, gy), cOutline, MathF.Max(1f, p * 0.5f));
            canvas.DrawLine(new Vector2(cx + gw * 0.4f, cy + hh), new Vector2(cx + gw * 0.35f, gy), cOutline, MathF.Max(1f, p * 0.5f));
            canvas.DrawRect(new Rect2(cx - gw * 0.5f, gy, gw, gh), cOutline);
            canvas.DrawRect(new Rect2(cx - gw * 0.44f, gy + p * 0.4f, gw * 0.88f, gh - p * 0.8f), cShadow);

            // 조타실 창문 3개 + 따뜻한 2겹 글로우
            canvas.DrawCircle(new Vector2(cx + gw * 0.08f, gy + gh * 0.5f), 10f * scale * sm, new Color(1f, 0.82f, 0.38f, 0.16f));
            canvas.DrawCircle(new Vector2(cx + gw * 0.08f, gy + gh * 0.5f), 5f * scale * sm, new Color(1f, 0.92f, 0.62f, 0.26f));
            for (int wi = -1; wi <= 1; wi++)
                canvas.DrawRect(new Rect2(cx + wi * p * 2.2f - p * 0.5f, gy + p * 0.6f, p * 1.3f, p * 1.2f), cLantern);

            // 후방 프로펠러 회전 블레이드
            float propH = (1.5f + MathF.Abs(MathF.Sin(_animTime * 22f + i))) * p * 1.4f;
            canvas.DrawRect(new Rect2(cx - gw * 0.55f - p, gy + gh * 0.5f - propH * 0.5f, p * 0.9f, propH), cSpec);

            // 곤돌라 아래 흔들리는 황금 축제 제등 2개
            for (int li = 0; li < 2; li++)
            {
                float lx = cx + (li == 0 ? -gw * 0.25f : gw * 0.25f) + MathF.Sin(_animTime * 3.2f + i + li) * p * 0.7f;
                float ly = gy + gh + p * 1.5f;
                canvas.DrawCircle(new Vector2(lx, ly), 5.5f * scale * sm, new Color(1.0f, 0.74f, 0.28f, 0.28f));
                canvas.DrawRect(new Rect2(Mathf.Floor(lx - p * 0.6f), Mathf.Floor(ly - p * 0.6f), p * 1.3f, p * 1.5f), cLantern);
            }

            // 3줄 펄럭이는 축제 깃발(붉은 / 황금 / 크림)
            for (int seg = 0; seg < 5; seg++)
            {
                float sx = cx - hw - p * (3.0f + seg * 1.8f);
                float wave = MathF.Sin(_animTime * 5.8f + i * 2.1f - seg * 0.8f) * p * 1.25f;
                float fadeF = 1f - seg * 0.08f;
                canvas.DrawRect(new Rect2(Mathf.Floor(sx), Mathf.Floor(cy - p * 1.6f + wave), p * 1.7f, p * 0.9f), new Color(0.96f, 0.28f, 0.24f, 0.95f * fadeF));
                canvas.DrawRect(new Rect2(Mathf.Floor(sx), Mathf.Floor(cy + wave * 0.7f), p * 1.7f, p * 0.9f), new Color(1.00f, 0.84f, 0.34f, 0.95f * fadeF));
                canvas.DrawRect(new Rect2(Mathf.Floor(sx), Mathf.Floor(cy + p * 1.5f - wave * 0.7f), p * 1.5f, p * 0.8f), new Color(1.00f, 0.94f, 0.82f, 0.88f * fadeF));
            }

            // 후방 증기 방울 + 금빛 반짝이(pixelfx glitter)
            for (int sp = 0; sp < 3; sp++)
            {
                float pu = ((_animTime * 1.1f + i * 0.33f + sp * 0.33f) % 1f);
                float px2 = Mathf.Floor(cx - gw * 0.65f - pu * 22f * scale * sm);
                float py2 = Mathf.Floor(gy + p - pu * 6f * scale * sm + MathF.Sin(pu * 7f + sp) * 2f * scale);
                float pa = (1f - pu) * 0.55f;
                canvas.DrawRect(new Rect2(px2, py2, p * (1.2f + pu), p * (1.2f + pu)), new Color(0.96f, 0.92f, 0.86f, pa));
                if (sp == 0 && pu > 0.25f && pu < 0.8f)
                    DrawPixelSparkle(canvas, px2 - p * 2f, py2 + p, p * 1.4f * MathF.Sin(pu * MathF.PI), FwGoldRamp[5], FwGoldRamp[3], pa * 1.2f);
            }

            minX = MathF.Min(minX, cx - hw - p * 12f);
            minY = MathF.Min(minY, cy - hh - p * 2f);
            maxX = MathF.Max(maxX, cx + hw + p * 3f);
            maxY = MathF.Max(maxY, gy + gh + p * 4f);
        }

        RareSightingBounds = new Rect2(minX, minY, MathF.Max(1f, maxX - minX), MathF.Max(1f, maxY - minY));
    }

    // -------------------------------------------------------------------------
    // 2. 노을빛 철새 떼 (2단 날갯짓 + 노을 역광 + feather-burst 스타일 낙하 깃털 & 금가루)
    // -------------------------------------------------------------------------
    private void DrawSunsetBirds(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        float w = MathF.Max(320f * scale, refW);
        float flockW = 240f * scale;
        float leadX = worldOriginX + w + flockW * 0.25f - (w + flockW * 1.45f) * t;
        float baseY = railY - 96f * scale;
        float p = MathF.Max(1.5f, Mathf.Round(1.9f * scale));

        // 편대 뒤 은은한 노을빛 역광 글로우
        canvas.DrawCircle(new Vector2(leadX + 76f * scale, baseY), 84f * scale, new Color(1.00f, 0.68f, 0.36f, 0.10f));

        Color bodyDark = TintNear(0.18f, 0.12f, 0.22f, 0.96f);
        Color wingMid = TintNear(0.36f, 0.22f, 0.34f, 0.95f);
        Color rimWarm = new(1.00f, 0.78f, 0.46f, 0.94f);
        Color rimHot = new(1.00f, 0.95f, 0.78f, 0.85f);

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < 15; i++)
        {
            int rank = (i + 1) / 2;
            int side = (i % 2 == 0) ? 1 : -1;
            float bx = leadX + rank * 20f * scale + (i == 0 ? 0f : side * 4f * scale);
            float by = baseY + (i == 0 ? 0f : side * rank * 8.5f * scale) + MathF.Sin(_animTime * 2.0f + i * 0.72f) * 4.0f * scale;

            float flap1 = MathF.Sin(_animTime * 7.8f + i * 0.85f) * 3.8f * scale;
            float flap2 = MathF.Sin(_animTime * 7.8f + i * 0.85f - 0.58f) * 5.8f * scale;

            float sx = Mathf.Floor(bx);
            float sy = Mathf.Floor(by);

            // 몸통 + 부리 + 상단 노을빛 림라이트
            canvas.DrawRect(new Rect2(sx - p * 2.0f, sy, p * 4.0f, p * 1.2f), bodyDark);
            canvas.DrawRect(new Rect2(sx - p * 1.2f, sy - p * 0.5f, p * 2.4f, p * 0.6f), rimWarm);

            Vector2 shL = new(sx - p * 1.5f, sy - flap1 * 0.5f);
            Vector2 tipL = new(sx - p * 3.8f, sy - flap2);
            Vector2 shR = new(sx + p * 1.7f, sy - flap1 * 0.5f);
            Vector2 tipR = new(sx + p * 4.0f, sy - flap2);

            canvas.DrawLine(new Vector2(sx, sy), shL, wingMid, p * 1.2f);
            canvas.DrawLine(shL, tipL, bodyDark, p * 0.95f);
            canvas.DrawLine(new Vector2(sx, sy), shR, wingMid, p * 1.2f);
            canvas.DrawLine(shR, tipR, bodyDark, p * 0.95f);
            // 날개 윗면 노을 반짝임
            if (flap1 > 0.5f * scale)
                canvas.DrawRect(new Rect2(Mathf.Floor(shL.X), Mathf.Floor(shL.Y - p * 0.5f), p * 1.4f, p * 0.6f), rimHot);

            // pixelfx feather-burst.js 스타일: 좌우로 살랑이며 떨어지는 노을빛 깃털 & 빛가루
            if (i < 5)
            {
                float fu = ((_animTime * 0.52f + i * 0.21f) % 1f);
                float rock = MathF.Sin(fu * 10f + i * 1.7f) * 6f * scale;
                float fx = Mathf.Floor(sx + fu * 34f * scale + rock);
                float fy = Mathf.Floor(sy + fu * 26f * scale);
                float fa = MathF.Sin(fu * MathF.PI);
                canvas.DrawLine(new Vector2(fx - p * 1.3f, fy - p * 0.5f), new Vector2(fx + p * 1.3f, fy + p * 0.5f),
                    new Color(1.00f, 0.84f, 0.58f, 0.82f * fa), MathF.Max(1f, p * 0.85f));
                if ((i & 1) == 0 && fa > 0.5f)
                    DrawPixelSparkle(canvas, fx, fy, p * 1.3f * fa, rimHot, rimWarm, 0.75f * fa);
            }

            minX = MathF.Min(minX, tipL.X - 2f);
            minY = MathF.Min(minY, sy - 8f * scale);
            maxX = MathF.Max(maxX, tipR.X + 2f);
            maxY = MathF.Max(maxY, sy + 8f * scale);
        }

        RareSightingBounds = new Rect2(minX, minY, MathF.Max(1f, maxX - minX), MathF.Max(1f, maxY - minY));
    }

    // -------------------------------------------------------------------------
    // 3. 시계탑 너머 불꽃놀이 — pixelfx firework-burst.js & firework-rocket.js 완전 포팅!
    //    - 3D 구면 투영 이중 셸(바깥 36개 컬러 별: 처음 0.22초 금빛 → 자기 색 변색 + 안쪽 14개 황금 코어)
    //    - 해석적 공기 저항(DRAG=2.4) + 중력(G=58) 탄도 곡선 & 5구간 냉각 꼬리
    //    - 회전 8방향 플레어 광선(flareRays) + 대형 하늘 반사광 + 화약 연기 6방울
    //    - 끝부분 깜빡임 + 흰 십자 크래클 팝(sparkle) + 황금 야자수(Palm) 로켓 혼합!
    // -------------------------------------------------------------------------
    private void DrawClocktowerFireworks(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        float w = MathF.Max(320f * scale, refW);
        // 총 120초 동안 20초 9발 피날레 시퀀스를 화면 전체 폭(0.12..0.88) × 2단 고도(95~220dp)에 넓게 퍼뜨려 6회 반복
        const float cycleDur = 20.0f;
        float totalSec = t * 120.0f;
        int cycleIdx = (int)(totalSec / cycleDur);
        float curSec = totalSec % cycleDur;
        float cycleShiftFrac = ((cycleIdx % 3) - 1) * 0.04f;
        uint cycleSeedOffset = (uint)(cycleIdx * 997);

        // 9발 시퀀스: xFrac(화면 전체 폭 분산) × altDp(일반 뷰 대역 92~118dp + 확대 뷰 상단 165~225dp)
        ReadOnlySpan<(float t0, float xFrac, float altDp, int rampIdx, bool isPalm, float sizeMul, uint seed)> shells =
            stackalloc (float, float, float, int, bool, float, uint)[]
        {
            (0.2f,  0.16f, 102f, 0, false, 1.05f, 101u), // 좌측 마젠타 이중 국화
            (2.0f,  0.74f, 195f, 1, false, 1.18f, 202u), // 우상단 시안 이중 국화
            (3.9f,  0.44f, 112f, 0, true,  1.15f, 303u), // 중앙 황금 야자수(Palm) 로켓
            (6.0f,  0.86f,  98f, 2, false, 1.08f, 404u), // 우측 로즈-골드 이중 국화
            (8.0f,  0.28f, 210f, 3, false, 1.16f, 505u), // 좌상단 에메랄드 이중 국화
            (10.1f, 0.60f, 106f, 1, false, 1.10f, 606u), // 중우측 시안 이중 국화
            (12.2f, 0.20f, 104f, 0, true,  1.15f, 707u), // 좌측 황금 야자수 로켓
            (14.3f, 0.80f, 185f, 2, false, 1.22f, 808u), // 우상단 로즈 피날레
            (15.6f, 0.50f, 118f, 0, false, 1.35f, 909u), // 정중앙 피날레 초대형 국화!
        };

        for (int i = 0; i < shells.Length; i++)
        {
            var sh = shells[i];
            float age = curSec - sh.t0;
            if (age < 0f || age > 4.2f) continue;

            float fx = Math.Clamp(sh.xFrac + cycleShiftFrac, 0.08f, 0.92f);
            float cx = worldOriginX + w * fx;
            float cy = railY - sh.altDp * scale;
            int rampIdx = (sh.rampIdx + cycleIdx) % FwColorRamps.Length;
            uint seed = sh.seed + cycleSeedOffset;
            if (sh.isPalm)
                DrawFireworkPalmRocket(canvas, cx, cy, railY, age, scale, sh.sizeMul, seed);
            else
                DrawFireworkSphereBurst(canvas, cx, cy, railY, age, scale, FwColorRamps[rampIdx], sh.sizeMul, seed);
        }

        RareSightingBounds = new Rect2(worldOriginX + w * 0.08f, railY - 240f * scale, w * 0.84f, 210f * scale);
    }

    private void DrawFireworkSphereBurst(
        CanvasItem canvas,
        float cx,
        float cy,
        float railY,
        float age,
        float scale,
        Color[] colorRamp,
        float sizeMul,
        uint seed)
    {
        const float rise = 0.45f;
        const float drag = 2.45f;
        const float grav = 56f;
        const float trailSec = 0.36f;
        const float turnSec = 0.22f;
        float p = MathF.Max(1.5f, Mathf.Round(2f * scale));

        // 1) 상승 로켓 (금빛 불티를 뿌리며 올라감)
        if (age < rise)
        {
            float u = age / rise;
            float easeOut = 1f - MathF.Pow(1f - u, 3f);
            float startY = railY - 10f * scale;
            float ry = startY + (cy - startY) * easeOut;
            float tailLen = (6f + 14f * (1f - u)) * scale;

            canvas.DrawCircle(new Vector2(cx, ry), 9f * scale, new Color(FwGoldRamp[4].R, FwGoldRamp[4].G, FwGoldRamp[4].B, 0.35f));
            canvas.DrawLine(new Vector2(Mathf.Floor(cx), Mathf.Floor(ry)), new Vector2(Mathf.Floor(cx), Mathf.Floor(ry + tailLen)),
                new Color(FwGoldRamp[4].R, FwGoldRamp[4].G, FwGoldRamp[4].B, 0.85f), MathF.Max(1.2f, 1.8f * scale));
            canvas.DrawRect(new Rect2(Mathf.Floor(cx - p * 0.5f), Mathf.Floor(ry - p * 0.5f), p * 1.2f, p * 1.2f), Colors.White);

            // 상승 불티 5개
            for (int k = 0; k < 5; k++)
            {
                float sx = cx + (SightHash01(seed, (uint)k, (uint)(age * 30f)) - 0.5f) * 6f * scale;
                float sy = ry + (2f + SightHash01(seed + 3u, (uint)k, (uint)(age * 30f)) * 12f) * scale;
                canvas.DrawRect(new Rect2(Mathf.Floor(sx), Mathf.Floor(sy), p * 0.7f, p * 0.7f), new Color(FwGoldRamp[5].R, FwGoldRamp[5].G, FwGoldRamp[5].B, 0.8f));
            }
            return;
        }

        float b = age - rise;

        // 2) 폭발 하늘 반사광 + 화약 연기(vapour puffs)
        if (b < 1.6f)
        {
            float skyFade = MathF.Max(0f, 1f - b / 1.6f);
            canvas.DrawCircle(new Vector2(cx, cy), 68f * scale * sizeMul, new Color(colorRamp[4].R, colorRamp[4].G, colorRamp[4].B, 0.16f * skyFade * skyFade));
        }
        if (b < 2.2f)
        {
            float smFade = MathF.Max(0f, 1f - b / 2.2f);
            for (int v = 0; v < 6; v++)
            {
                float va = SightHash01(seed, (uint)v, 91u) * MathF.Tau;
                float vd = (4f + b * 10f) * scale;
                float vr = (5f + b * 4f) * scale;
                canvas.DrawCircle(new Vector2(cx + MathF.Cos(va) * vd, cy + MathF.Sin(va) * vd), vr, new Color(0.32f, 0.28f, 0.38f, 0.12f * smFade));
            }
        }

        // 3) 바깥쪽 3D 구형 컬러 셸(38개) + 안쪽 황금 코어 셸(16개)
        DrawFireworkStarShell(canvas, cx, cy, b, 38, 128f * sizeMul, drag, grav, trailSec, turnSec, 1.35f, 1.95f, colorRamp, FwGoldRamp, scale, p, seed + 10u);
        DrawFireworkStarShell(canvas, cx, cy, b, 16, 68f * sizeMul, drag, grav, trailSec * 0.85f, turnSec, 0.95f, 1.38f, FwGoldRamp, FwGoldRamp, scale, p, seed + 50u);

        // 4) 폭발 직후 회전하는 8방향 플레어 광선(pixelfx flareRays) + 2프레임 흰 코어
        if (b < 0.30f)
        {
            float u = b / 0.30f;
            float L = 28f * sizeMul * scale * MathF.Pow(1f - u, 1.3f);
            DrawFireworkFlareRays(canvas, cx, cy, L, u * 0.65f, colorRamp, FwGoldRamp, scale);
            if (b < 0.08f)
                canvas.DrawCircle(new Vector2(cx, cy), (4.5f - b * 32f) * scale, Colors.White);
        }
    }

    private void DrawFireworkStarShell(
        CanvasItem canvas,
        float cx,
        float cy,
        float b,
        int count,
        float baseSpeedDp,
        float drag,
        float gravDp,
        float trailSec,
        float turnSec,
        float minLife,
        float maxLife,
        Color[] ramp,
        Color[] firstRamp,
        float scale,
        float p,
        uint seed)
    {
        float gPx = gravDp * scale;

        // 해석적 공기저항+중력 위치 함수: v(t) = v0*e^(-Dt) + (g/D)*(1-e^(-Dt))
        static Vector2 BallisticPos(float ox, float oy, float vx, float vy, float t, float d, float g)
        {
            if (t <= 0f) return new Vector2(ox, oy);
            float e = MathF.Exp(-d * t);
            float factor = (1f - e) / d;
            float x = ox + vx * factor;
            float y = oy + vy * factor + (g / d) * (t - factor);
            return new Vector2(x, y);
        }

        for (int i = 0; i < count; i++)
        {
            float life = minLife + SightHash01(seed, (uint)i, 1u) * (maxLife - minLife);
            // 끝부분 크래클 팝(수명 종료 후 0.24초간 흰 십자 스파클)
            if (b > life)
            {
                float popAge = b - life;
                if (popAge < 0.24f && (i % 3 == 0))
                {
                    float zPop = SightHash01(seed, (uint)i, 2u) * 2f - 1f;
                    float aPop = SightHash01(seed, (uint)i, 3u) * MathF.Tau;
                    float sPop = MathF.Sqrt(MathF.Max(0f, 1f - zPop * zPop));
                    float vPop = baseSpeedDp * (0.90f + SightHash01(seed, (uint)i, 4u) * 0.16f) * scale;
                    Vector2 endPos = BallisticPos(cx, cy, MathF.Cos(aPop) * sPop * vPop, MathF.Sin(aPop) * sPop * vPop, life, drag, gPx);
                    float pu = popAge / 0.24f;
                    DrawPixelSparkle(canvas, endPos.X, endPos.Y, (2.6f * MathF.Sin(MathF.PI * pu) + 0.8f) * scale, Colors.White, ramp[4], 0.9f);
                }
                continue;
            }

            // 3D 구면 투영 (pixelfx firework-burst.js)
            float z = SightHash01(seed, (uint)i, 2u) * 2f - 1f;
            float a = SightHash01(seed, (uint)i, 3u) * MathF.Tau;
            float s = MathF.Sqrt(MathF.Max(0f, 1f - z * z));
            float v = baseSpeedDp * (0.90f + SightHash01(seed, (uint)i, 4u) * 0.16f) * scale;
            float vx = MathF.Cos(a) * s * v;
            float vy = MathF.Sin(a) * s * v;
            bool isBig = SightHash01(seed, (uint)i, 5u) < 0.24f;
            float k = b / life;

            // 5구간 곡선 꼬리(금빛 구간은 금빛 유지, 이후 자기 색 램프로 냉각)
            const int segs = 5;
            Vector2 prev = BallisticPos(cx, cy, vx, vy, b, drag, gPx);
            for (int seg = 1; seg <= segs; seg++)
            {
                float dtBack = trailSec * seg / segs;
                float tSample = b - dtBack;
                if (tSample < 0f) break;
                Vector2 cur = BallisticPos(cx, cy, vx, vy, tSample, drag, gPx);
                float uTrail = (float)seg / segs;
                Color[] segRamp = tSample < turnSec ? firstRamp : ramp;
                Color sc = uTrail < 0.35f ? segRamp[5] : (uTrail < 0.70f ? segRamp[4] : segRamp[3]);
                float sa = MathF.Pow(1f - uTrail, 0.85f) * Math.Clamp(1.2f - k * 0.65f, 0f, 1f);
                canvas.DrawLine(
                    new Vector2(Mathf.Floor(prev.X), Mathf.Floor(prev.Y)),
                    new Vector2(Mathf.Floor(cur.X), Mathf.Floor(cur.Y)),
                    new Color(sc.R, sc.G, sc.B, sa),
                    MathF.Max(1f, (isBig ? 1.6f : 1.1f) * scale));
                prev = cur;
            }

            // 수명 72% 이후 파지직 깜빡임
            if (k > 0.72f && MathF.Sin(_animTime * 52f + i * 3.7f) < -0.25f)
                continue;

            Vector2 headPos = BallisticPos(cx, cy, vx, vy, b, drag, gPx);
            Color[] activeRamp = b < turnSec ? firstRamp : ramp;
            Color headCol = b < 0.05f ? Colors.White : (k < 0.55f ? activeRamp[6] : activeRamp[5]);
            float hx = Mathf.Floor(headPos.X);
            float hy = Mathf.Floor(headPos.Y);

            // 소프트 글로우 + 별 코어(큰 별은 5px 십자형)
            float glowA = (isBig ? 0.34f : 0.22f) * (1f - k * 0.6f) * MathF.Min(1f, b / 0.16f);
            canvas.DrawCircle(headPos, (isBig ? 6.5f : 4.2f) * scale, new Color(activeRamp[4].R, activeRamp[4].G, activeRamp[4].B, glowA));
            canvas.DrawRect(new Rect2(hx, hy, p, p), headCol);
            if (isBig && k < 0.65f && b > 0.06f)
            {
                Color crossC = new(activeRamp[5].R, activeRamp[5].G, activeRamp[5].B, 0.9f);
                canvas.DrawRect(new Rect2(hx - p, hy, p * 3f, p), crossC);
                canvas.DrawRect(new Rect2(hx, hy - p, p, p * 3f), crossC);
            }
        }
    }

    // pixelfx firework-rocket.js: 굵은 황금 야자수(Palm) 불꽃 + 시안 크래클 끝점
    private void DrawFireworkPalmRocket(CanvasItem canvas, float cx, float cy, float railY, float age, float scale, float sizeMul, uint seed)
    {
        const float rise = 0.58f;
        const float drag = 1.45f;
        const float grav = 72f;
        const float trailSec = 0.85f;
        float p = MathF.Max(1.5f, Mathf.Round(2f * scale));

        if (age < rise)
        {
            float u = age / rise;
            float startY = railY - 8f * scale;
            float ry = startY + (cy - startY) * (1f - (1f - u) * (1f - u));
            float sway = MathF.Sin(age * 9f) * 2.5f * scale * u;
            float rx = cx + sway;
            canvas.DrawCircle(new Vector2(rx, ry + 3f * scale), 10f * scale, new Color(FwGoldRamp[4].R, FwGoldRamp[4].G, FwGoldRamp[4].B, 0.45f));
            canvas.DrawLine(new Vector2(Mathf.Floor(rx), Mathf.Floor(ry)), new Vector2(Mathf.Floor(rx), Mathf.Floor(ry + 16f * scale)),
                new Color(FwGoldRamp[5].R, FwGoldRamp[5].G, FwGoldRamp[5].B, 0.9f), MathF.Max(1.5f, 2.2f * scale));
            canvas.DrawRect(new Rect2(Mathf.Floor(rx - p * 0.5f), Mathf.Floor(ry - p), p * 1.4f, p * 2f), new Color(0.88f, 0.26f, 0.28f));
            return;
        }

        float b = age - rise;
        if (b < 1.8f)
        {
            float sf = MathF.Max(0f, 1f - b / 1.8f);
            canvas.DrawCircle(new Vector2(cx, cy), 64f * scale * sizeMul, new Color(FwGoldRamp[4].R, FwGoldRamp[4].G, FwGoldRamp[4].B, 0.20f * sf * sf));
        }

        float gPx = grav * scale;
        static Vector2 Pos(float ox, float oy, float vx, float vy, float t, float d, float g)
        {
            if (t <= 0f) return new Vector2(ox, oy);
            float e = MathF.Exp(-d * t);
            float f = (1f - e) / d;
            return new Vector2(ox + vx * f, oy + vy * f + (g / d) * (t - f));
        }

        // 9갈래 굵은 황금 야자수 잎(fronds)
        for (int i = 0; i < 9; i++)
        {
            float life = 1.65f + SightHash01(seed, (uint)i, 1u) * 0.35f;
            float ang = -MathF.PI * 0.5f + ((i - 4f) / 4f) * 1.38f + (SightHash01(seed, (uint)i, 2u) - 0.5f) * 0.16f;
            float sp = (118f + SightHash01(seed, (uint)i, 3u) * 24f) * (1f - 0.10f * MathF.Abs(i - 4f) / 4f) * sizeMul * scale;
            float vx = MathF.Cos(ang) * sp;
            float vy = MathF.Sin(ang) * sp;

            if (b > life)
            {
                float popAge = b - life;
                if (popAge < 0.28f)
                {
                    Vector2 endP = Pos(cx, cy, vx, vy, life, drag, gPx);
                    float pu = popAge / 0.28f;
                    DrawPixelSparkle(canvas, endP.X, endP.Y, 3.4f * MathF.Sin(MathF.PI * pu) * scale, Colors.White, FwColorRamps[1][3], 0.95f);
                }
                continue;
            }

            float k = b / life;
            const int segs = 8;
            Vector2 prev = Pos(cx, cy, vx, vy, b, drag, gPx);
            for (int s = 1; s <= segs; s++)
            {
                float tSample = b - trailSec * s / segs;
                if (tSample < 0f) break;
                Vector2 cur = Pos(cx, cy, vx, vy, tSample, drag, gPx);
                float u = (float)s / segs;
                Color c = u < 0.14f ? FwGoldRamp[6] : u < 0.34f ? FwGoldRamp[5] : u < 0.60f ? FwGoldRamp[4] : FwGoldRamp[3];
                float a = MathF.Pow(1f - u, 0.65f) * Math.Clamp(1.25f - k * 0.45f, 0f, 1f);
                canvas.DrawLine(new Vector2(Mathf.Floor(prev.X), Mathf.Floor(prev.Y)), new Vector2(Mathf.Floor(cur.X), Mathf.Floor(cur.Y)),
                    new Color(c.R, c.G, c.B, a), MathF.Max(1.5f, (2.6f - u * 1.3f) * scale));
                prev = cur;
            }

            Vector2 head = Pos(cx, cy, vx, vy, b, drag, gPx);
            canvas.DrawCircle(head, 8f * scale, new Color(FwGoldRamp[4].R, FwGoldRamp[4].G, FwGoldRamp[4].B, 0.36f * (1f - k * 0.5f)));
            canvas.DrawRect(new Rect2(Mathf.Floor(head.X - p * 0.5f), Mathf.Floor(head.Y - p * 0.5f), p * 1.4f, p * 1.4f), k < 0.5f ? Colors.White : FwGoldRamp[5]);
        }

        if (b < 0.26f)
        {
            float u = b / 0.26f;
            DrawFireworkFlareRays(canvas, cx, cy, 26f * sizeMul * scale * MathF.Pow(1f - u, 1.3f), u * 0.5f, FwGoldRamp, FwGoldRamp, scale);
            if (b < 0.07f)
                canvas.DrawCircle(new Vector2(cx, cy), 4f * scale, Colors.White);
        }
    }

    private static void DrawFireworkFlareRays(CanvasItem canvas, float x, float y, float L, float ang, Color[] C, Color[] K, float scale)
    {
        if (L < 1.5f) return;
        for (int i = 0; i < 8; i++)
        {
            bool diag = (i & 1) == 1;
            float an = ang + i * (MathF.Tau / 8f);
            float len = diag ? L * 0.44f : L;
            float ca = MathF.Cos(an), sa = MathF.Sin(an);
            Color tipCol = diag ? K[4] : C[5];
            canvas.DrawLine(new Vector2(x, y), new Vector2(x + ca * len * 0.45f, y + sa * len * 0.45f), new Color(1f, 1f, 1f, 0.92f), MathF.Max(1.2f, 1.8f * scale));
            canvas.DrawLine(new Vector2(x + ca * len * 0.45f, y + sa * len * 0.45f), new Vector2(x + ca * len, y + sa * len), new Color(tipCol.R, tipCol.G, tipCol.B, 0.72f), MathF.Max(1f, 1.2f * scale));
        }
        canvas.DrawCircle(new Vector2(x, y), L * 0.95f, new Color(C[4].R, C[4].G, C[4].B, 0.22f));
    }

    private static void DrawPixelSparkle(CanvasItem canvas, float x, float y, float armPx, Color core, Color glow, float alpha)
    {
        if (armPx < 0.8f || alpha <= 0.04f) return;
        float sx = Mathf.Floor(x);
        float sy = Mathf.Floor(y);
        canvas.DrawCircle(new Vector2(sx, sy), armPx * 1.4f, new Color(glow.R, glow.G, glow.B, 0.30f * alpha));
        canvas.DrawLine(new Vector2(sx - armPx, sy), new Vector2(sx + armPx, sy), new Color(core.R, core.G, core.B, alpha), 1.5f);
        canvas.DrawLine(new Vector2(sx, sy - armPx), new Vector2(sx, sy + armPx), new Color(core.R, core.G, core.B, alpha), 1.5f);
    }

    // -------------------------------------------------------------------------
    // 4. 반대편 급행열차 교차 (70초 동안 5량 대륙횡단 특급이 2회 여유롭게 교차 통과)
    // -------------------------------------------------------------------------
    private void DrawExpressPass(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        float w = MathF.Max(320f * scale, refW);
        float locoW = 92f * scale;
        float carW = 92f * scale;
        const int carCount = 5;
        float trainW = locoW + carCount * (carW + 4f * scale);
        float trainH = 32f * scale;
        // 70초를 2개 통과 구간(각 35초)으로 나누어 자연스러운 특급 속도로 2편성 교차
        float passT = (t * 2f) % 1f;
        float x = worldOriginX + w + 32f * scale - (w + trainW + 84f * scale) * passT;
        float y = Mathf.Floor(railY - trainH - 3f * scale);
        float p = MathF.Max(1.5f, Mathf.Round(2f * scale));

        Color cOutline = TintNear(0.13f, 0.11f, 0.19f, 0.96f);
        Color cBody = TintNear(0.22f, 0.21f, 0.34f, 0.96f);
        Color cRoof = TintNear(0.38f, 0.34f, 0.46f, 0.96f);
        Color cBrass = TintNear(0.92f, 0.74f, 0.36f, 0.98f);
        Color cBrassHi = TintNear(1.00f, 0.92f, 0.64f, 0.95f);
        Color cWheel = TintNear(0.68f, 0.22f, 0.20f, 0.96f);
        Color cWin = new(1.00f, 0.91f, 0.58f, 0.98f);
        Color cSilhouette = new(0.36f, 0.24f, 0.20f, 0.65f);

        // 1) 좌측 선두 다층 원뿔 전조등
        Vector2 lamp = new(x + 2f * scale, y + 15f * scale);
        canvas.DrawColoredPolygon(new Vector2[] { lamp, lamp + new Vector2(-84f * scale, -14f * scale), lamp + new Vector2(-84f * scale, 16f * scale) },
            new Color(1.00f, 0.88f, 0.52f, 0.12f));
        canvas.DrawColoredPolygon(new Vector2[] { lamp, lamp + new Vector2(-42f * scale, -7f * scale), lamp + new Vector2(-42f * scale, 9f * scale) },
            new Color(1.00f, 0.94f, 0.70f, 0.24f));
        canvas.DrawCircle(lamp, 5f * scale, new Color(1f, 0.98f, 0.86f, 0.85f));

        // 2) 유선형 황동 특급 기관차
        canvas.DrawRect(new Rect2(x + 6f * scale, y + 6f * scale, locoW - 6f * scale, trainH - 8f * scale), cOutline);
        canvas.DrawRect(new Rect2(x + 8f * scale, y + 8f * scale, locoW - 10f * scale, trainH - 12f * scale), cBody);
        canvas.DrawRect(new Rect2(x + 10f * scale, y + 9f * scale, locoW - 18f * scale, 2f * scale), cRoof);
        // 유선형 앞코 + 연통 + 황동 돔 2개
        canvas.DrawRect(new Rect2(x, y + 12f * scale, 10f * scale, 14f * scale), cBody);
        canvas.DrawRect(new Rect2(x + 14f * scale, y - 5f * scale, 9f * scale, 13f * scale), cOutline);
        canvas.DrawRect(new Rect2(x + 13f * scale, y - 6f * scale, 11f * scale, 2.5f * scale), cBrass);
        canvas.DrawRect(new Rect2(x + 32f * scale, y + 1f * scale, 12f * scale, 7f * scale), cBrass);
        canvas.DrawRect(new Rect2(x + 34f * scale, y + 2f * scale, 6f * scale, 2f * scale), cBrassHi);
        canvas.DrawRect(new Rect2(x + 60f * scale, y + 10f * scale, 22f * scale, 10f * scale), cWin);
        canvas.DrawRect(new Rect2(x + 4f * scale, y + trainH * 0.68f, locoW - 4f * scale, 2.6f * scale), cBrass);

        // 3) 특급 객차 5량 (지붕 하이라이트 + 창문 실내등 글로우 + 승객 실루엣)
        for (int car = 0; car < carCount; car++)
        {
            float cx = Mathf.Floor(x + locoW + 4f * scale + car * (carW + 4f * scale));
            canvas.DrawRect(new Rect2(cx, y + 3f * scale, carW, trainH - 5f * scale), cOutline);
            canvas.DrawRect(new Rect2(cx + p * 0.5f, y + 4f * scale, carW - p, 4f * scale), cRoof);
            canvas.DrawRect(new Rect2(cx + p * 0.5f, y + 8f * scale, carW - p, trainH - 11f * scale), cBody);
            canvas.DrawRect(new Rect2(cx, y + trainH * 0.68f, carW, 2.5f * scale), cBrass);
            for (int wi = 0; wi < 4; wi++)
            {
                float wx = cx + (10f + wi * 20f) * scale;
                float wy = y + 10f * scale;
                canvas.DrawCircle(new Vector2(wx + 6f * scale, wy + 4.5f * scale), 10f * scale, new Color(1f, 0.84f, 0.42f, 0.15f));
                canvas.DrawRect(new Rect2(wx, wy, 12f * scale, 9f * scale), cWin);
                // 간헐적 승객 실루엣
                if (((car + wi) % 2) == 0)
                    canvas.DrawRect(new Rect2(wx + 4f * scale, wy + 3f * scale, 4f * scale, 6f * scale), cSilhouette);
            }
        }

        // 4) 하부 붉은 바퀴 열 + 레일 위 미세 금빛 스파크
        for (float wx = x + 12f * scale; wx < x + trainW - 10f * scale; wx += 22f * scale)
            canvas.DrawRect(new Rect2(Mathf.Floor(wx), Mathf.Floor(railY - 5f * scale), 6.5f * scale, 4.5f * scale), cWheel);
        for (int sp = 0; sp < 4; sp++)
        {
            float su = ((_animTime * 4.5f + sp * 0.25f) % 1f);
            float sx = Mathf.Floor(x + 28f * scale + sp * 78f * scale + su * 18f * scale);
            float sy = Mathf.Floor(railY - 2f * scale - MathF.Sin(su * MathF.PI) * 5f * scale);
            canvas.DrawRect(new Rect2(sx, sy, p * 0.8f, p * 0.8f), new Color(1f, 0.86f, 0.42f, (1f - su) * 0.85f));
        }

        // 5) 굴뚝에서 뒤로 피어오르는 다층 증기 띠 + 간헐적 주황 불티
        for (int s = 0; s < 10; s++)
        {
            float su = ((_animTime * 1.6f + s * 0.10f) % 1f);
            float sx = Mathf.Floor(x + 18f * scale + su * 185f * scale);
            float sy = Mathf.Floor(y - 7f * scale - su * 18f * scale + MathF.Sin(su * 7f + s) * 3f * scale);
            float sz = (4.5f + su * 8.5f) * scale;
            float sa = (1f - su) * 0.52f;
            canvas.DrawRect(new Rect2(sx, sy, sz, sz * 0.72f), new Color(0.95f, 0.91f, 0.86f, sa));
            canvas.DrawRect(new Rect2(sx + p * 0.5f, sy, sz * 0.65f, sz * 0.35f), new Color(1.00f, 0.97f, 0.92f, sa * 0.85f));
            if (s < 3 && su < 0.55f)
                canvas.DrawRect(new Rect2(sx + p, sy + p, p * 0.8f, p * 0.8f), new Color(1.00f, 0.64f, 0.26f, (1f - su / 0.55f) * 0.9f));
        }

        RareSightingBounds = new Rect2(x - 14f * scale, y - 8f * scale, trainW + 22f * scale, trainH + 12f * scale);
    }
}
