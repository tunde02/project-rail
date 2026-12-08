using System;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// pixelfx 픽셀 아트 원칙(하드 램프 스텝, 좌상단 하이라이트/우하단 음영, 2겹 글로우, 2차 모션 파티클)을 적용한
/// 희귀 풍경 4종 렌더러(COMPANION_CONTENT_TECH.md 2.5절).
/// - 모든 좌표는 railY(레일 기준선) + worldOriginX(cameraShiftX 포함) + refW(기준 폭)에 고정되어
///   일반 뷰 ↔ 확대 뷰 ↔ 중간 뷰 전환 시 위치가 전혀 튀지 않는다.
/// </summary>
public sealed partial class ExteriorView
{
    public Rect2 RareSightingBounds { get; private set; }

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

    private void DrawAirshipFleet(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        float w = MathF.Max(320f * scale, refW);
        float fleetW = 160f * scale;
        float leadX = worldOriginX - fleetW * 0.35f + (w + fleetW * 1.35f) * t;
        // 레일 기준선 위 96dp 고정(일반 뷰 18%에서도 보이고 확대 뷰 전환 시 안 움직임)
        float baseY = railY - 96f * scale;

        ReadOnlySpan<(float dx, float dy, float sm)> offsets = stackalloc (float, float, float)[]
        {
            (0f, 0f, 1.0f),
            (-54f * scale, -18f * scale, 0.78f),
            (-62f * scale, 18f * scale, 0.84f),
        };

        // 5단계 스팀펑크 황동 팔레트 (하드 램프 스텝: 외곽 → 음영 → 본체 → 하이라이트 → 금속 광택)
        Color cOutline = TintNear(0.22f, 0.14f, 0.12f, 0.96f);
        Color cShadow = TintNear(0.46f, 0.30f, 0.17f, 0.98f);
        Color cMid = TintNear(0.74f, 0.53f, 0.25f, 0.98f);
        Color cLight = TintNear(0.92f, 0.75f, 0.42f, 0.98f);
        Color cSpec = TintNear(1.00f, 0.93f, 0.72f, 0.95f);
        Color cRedStripe = TintNear(0.76f, 0.22f, 0.20f, 0.96f);
        Color cLantern = new(1.00f, 0.88f, 0.54f, 0.95f);

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < offsets.Length; i++)
        {
            var (dx, dy, sm) = offsets[i];
            float p = MathF.Max(1.5f, Mathf.Round(2f * scale * sm));
            float bob = MathF.Sin(_animTime * 1.5f + i * 1.4f) * 2.5f * scale;
            float cx = Mathf.Floor(leadX + dx);
            float cy = Mathf.Floor(baseY + dy + bob);
            float hw = 24f * scale * sm;
            float hh = 9f * scale * sm;

            // 꼬리 지느러미 (상/하)
            canvas.DrawRect(new Rect2(cx - hw - p * 2f, cy - hh * 0.95f, p * 4f, hh * 0.7f), cRedStripe);
            canvas.DrawRect(new Rect2(cx - hw - p * 2f, cy + hh * 0.25f, p * 4f, hh * 0.7f), cShadow);

            // 픽셀 스텝 타원형 기낭 (외곽 + 음영 + 본체 + 좌상단 하이라이트 + 금속 광택)
            canvas.DrawRect(new Rect2(cx - hw + p, cy - hh - p, (hw - p) * 2f, (hh + p) * 2f), cOutline);
            canvas.DrawRect(new Rect2(cx - hw - p, cy - hh + p, (hw + p) * 2f, (hh - p) * 2f), cOutline);
            canvas.DrawRect(new Rect2(cx - hw, cy - hh, hw * 2f, hh * 2f), cShadow);
            canvas.DrawRect(new Rect2(cx - hw + p, cy - hh, (hw - p) * 2f, hh * 1.35f), cMid);
            canvas.DrawRect(new Rect2(cx - hw * 0.82f, cy - hh + p * 0.5f, hw * 1.50f, hh * 0.65f), cLight);
            canvas.DrawRect(new Rect2(cx - hw * 0.55f, cy - hh + p, hw * 0.90f, p), cSpec);

            // 중앙 붉은 축제 띠 + 세로 리브
            canvas.DrawRect(new Rect2(cx - hw, cy - p * 0.6f, hw * 2f, p * 1.3f), cRedStripe);
            for (int rib = -1; rib <= 1; rib++)
            {
                float rx = Mathf.Floor(cx + rib * hw * 0.42f);
                canvas.DrawRect(new Rect2(rx, cy - hh + p, p * 0.7f, hh * 2f - p * 2f), new Color(cOutline.R, cOutline.G, cOutline.B, 0.35f));
            }

            // 하부 곤돌라 + 따뜻한 조타실 창문 + 소프트 글로우
            float gw = hw * 0.78f;
            float gh = p * 2.5f;
            float gy = cy + hh + p * 1.5f;
            canvas.DrawLine(new Vector2(cx - gw * 0.4f, cy + hh), new Vector2(cx - gw * 0.35f, gy), cOutline, MathF.Max(1f, p * 0.5f));
            canvas.DrawLine(new Vector2(cx + gw * 0.4f, cy + hh), new Vector2(cx + gw * 0.35f, gy), cOutline, MathF.Max(1f, p * 0.5f));
            canvas.DrawRect(new Rect2(cx - gw * 0.5f, gy, gw, gh), cOutline);
            canvas.DrawRect(new Rect2(cx - gw * 0.42f, gy + p * 0.4f, gw * 0.84f, gh - p * 0.8f), cShadow);
            // 조타실 창문 3개 + 글로우
            canvas.DrawCircle(new Vector2(cx + gw * 0.1f, gy + gh * 0.5f), 7f * scale * sm, new Color(1f, 0.82f, 0.38f, 0.22f));
            for (int wi = -1; wi <= 1; wi++)
                canvas.DrawRect(new Rect2(cx + wi * p * 2.2f - p * 0.5f, gy + p * 0.6f, p * 1.2f, p * 1.1f), cLantern);

            // 꼬리 2줄 축제 깃발 (파동 도트 세그먼트)
            for (int seg = 0; seg < 4; seg++)
            {
                float sx = cx - hw - p * (3.2f + seg * 1.8f);
                float wave = MathF.Sin(_animTime * 7.0f + i * 2.1f - seg * 0.85f) * p * 1.1f;
                canvas.DrawRect(new Rect2(Mathf.Floor(sx), Mathf.Floor(cy - p * 1.2f + wave), p * 1.6f, p * 0.9f), new Color(0.96f, 0.30f, 0.24f, 0.94f));
                canvas.DrawRect(new Rect2(Mathf.Floor(sx), Mathf.Floor(cy + p * 0.8f - wave * 0.8f), p * 1.5f, p * 0.9f), new Color(1.00f, 0.84f, 0.34f, 0.94f));
            }

            // 후방 소형 증기 방울 2개 (2차 모션)
            for (int sp = 0; sp < 2; sp++)
            {
                float pu = ((_animTime * 1.4f + i * 0.37f + sp * 0.5f) % 1f);
                float px2 = Mathf.Floor(cx - gw * 0.6f - pu * 14f * scale * sm);
                float py2 = Mathf.Floor(gy + p - pu * 5f * scale * sm);
                float pa = (1f - pu) * 0.55f;
                canvas.DrawRect(new Rect2(px2, py2, p * (1.2f + pu), p * (1.2f + pu)), new Color(0.95f, 0.92f, 0.86f, pa));
            }

            minX = MathF.Min(minX, cx - hw - p * 10f);
            minY = MathF.Min(minY, cy - hh - p * 2f);
            maxX = MathF.Max(maxX, cx + hw + p * 2f);
            maxY = MathF.Max(maxY, gy + gh + p * 2f);
        }

        RareSightingBounds = new Rect2(minX, minY, MathF.Max(1f, maxX - minX), MathF.Max(1f, maxY - minY));
    }

    private void DrawSunsetBirds(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        float w = MathF.Max(320f * scale, refW);
        float flockW = 140f * scale;
        float leadX = worldOriginX + w + flockW * 0.3f - (w + flockW * 1.5f) * t;
        // 레일 기준선 위 92dp 고정
        float baseY = railY - 92f * scale;
        float p = MathF.Max(1.5f, Mathf.Round(1.8f * scale));

        Color bodyDark = TintNear(0.18f, 0.13f, 0.22f, 0.96f);
        Color wingMid = TintNear(0.32f, 0.22f, 0.32f, 0.94f);
        Color rimWarm = new(1.00f, 0.74f, 0.44f, 0.88f);

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < 9; i++)
        {
            int rank = (i + 1) / 2;
            int side = (i % 2 == 0) ? 1 : -1;
            float bx = leadX + rank * 15f * scale + (i == 0 ? 0f : side * 2f * scale);
            float by = baseY + (i == 0 ? 0f : side * rank * 7f * scale) + MathF.Sin(_animTime * 2.1f + i * 0.75f) * 3.2f * scale;

            // 2단 꺾임 도트 날개 (어깨 + 날개끝 위상차)
            float flap1 = MathF.Sin(_animTime * 8.2f + i * 0.9f) * 3.5f * scale;
            float flap2 = MathF.Sin(_animTime * 8.2f + i * 0.9f - 0.55f) * 5.2f * scale;

            float sx = Mathf.Floor(bx);
            float sy = Mathf.Floor(by);

            // 몸통 (왼쪽을 향하는 새) + 상단 노을빛 림라이트
            canvas.DrawRect(new Rect2(sx - p * 1.6f, sy, p * 3.4f, p * 1.2f), bodyDark);
            canvas.DrawRect(new Rect2(sx - p * 1.0f, sy - p * 0.5f, p * 2.0f, p * 0.6f), rimWarm);

            // 앞/뒤 날개 2단 픽셀 스텝
            Vector2 shL = new(sx - p * 1.4f, sy - flap1 * 0.5f);
            Vector2 tipL = new(sx - p * 3.4f, sy - flap2);
            Vector2 shR = new(sx + p * 1.6f, sy - flap1 * 0.5f);
            Vector2 tipR = new(sx + p * 3.6f, sy - flap2);

            canvas.DrawLine(new Vector2(sx, sy), shL, wingMid, p * 1.1f);
            canvas.DrawLine(shL, tipL, bodyDark, p * 0.9f);
            canvas.DrawLine(new Vector2(sx, sy), shR, wingMid, p * 1.1f);
            canvas.DrawLine(shR, tipR, bodyDark, p * 0.9f);

            // 2차 모션: 선두 3마리 뒤로 가끔 반짝이며 떨어지는 노을빛 깃털 도트
            if (i < 3)
            {
                float fu = ((_animTime * 0.7f + i * 0.33f) % 1f);
                float fx = Mathf.Floor(sx + fu * 22f * scale + MathF.Sin(fu * 8f + i) * 3f * scale);
                float fy = Mathf.Floor(sy + fu * 16f * scale);
                canvas.DrawRect(new Rect2(fx, fy, p * 0.85f, p * 0.85f), new Color(1f, 0.80f, 0.52f, (1f - fu) * 0.7f));
            }

            minX = MathF.Min(minX, tipL.X - 2f);
            minY = MathF.Min(minY, sy - 7f * scale);
            maxX = MathF.Max(maxX, tipR.X + 2f);
            maxY = MathF.Max(maxY, sy + 7f * scale);
        }

        RareSightingBounds = new Rect2(minX, minY, MathF.Max(1f, maxX - minX), MathF.Max(1f, maxY - minY));
    }

    private void DrawClocktowerFireworks(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        float w = MathF.Max(320f * scale, refW);
        // 레일 기준선 위 96dp 고정
        float centerY = railY - 96f * scale;
        float baseX = worldOriginX + w * 0.65f;
        float p = MathF.Max(2f, Mathf.Round(2.2f * scale));

        // 4발의 불꽃놀이 (각기 다른 색 램프: 금빛 / 코발트 / 장미 / 민트)
        ReadOnlySpan<(float ox, float oy, float startT, Color hot, Color mid, Color cool)> bursts =
            stackalloc (float, float, float, Color, Color, Color)[]
        {
            (-58f * scale, -4f * scale, 0.02f, new Color(1.00f, 0.96f, 0.74f), new Color(1.00f, 0.78f, 0.30f), new Color(0.86f, 0.36f, 0.22f)),
            (4f * scale, -14f * scale, 0.22f, new Color(0.86f, 0.98f, 1.00f), new Color(0.42f, 0.80f, 1.00f), new Color(0.26f, 0.42f, 0.88f)),
            (64f * scale, 2f * scale, 0.44f, new Color(1.00f, 0.88f, 0.92f), new Color(1.00f, 0.50f, 0.58f), new Color(0.64f, 0.24f, 0.52f)),
            (-18f * scale, 6f * scale, 0.64f, new Color(0.92f, 1.00f, 0.84f), new Color(0.56f, 0.94f, 0.66f), new Color(0.24f, 0.62f, 0.56f)),
        };

        for (int b = 0; b < bursts.Length; b++)
        {
            var (ox, oy, startT, hot, mid, cool) = bursts[b];
            if (t < startT) continue;
            float local = ((t - startT) % 0.38f + 0.38f) % 0.38f / 0.38f;
            float cx = baseX + ox;
            float cy = centerY + oy;

            // 1) 상승 로켓 꼬리 (0.00..0.22)
            if (local < 0.22f)
            {
                float ru = local / 0.22f;
                float ry = (railY - 12f * scale) + (cy - (railY - 12f * scale)) * (1f - (1f - ru) * (1f - ru));
                canvas.DrawLine(new Vector2(Mathf.Floor(cx), Mathf.Floor(ry + 10f * scale)), new Vector2(Mathf.Floor(cx), Mathf.Floor(ry)),
                    new Color(mid.R, mid.G, mid.B, 0.78f), MathF.Max(1.2f, 1.5f * scale));
                canvas.DrawRect(new Rect2(Mathf.Floor(cx - p * 0.5f), Mathf.Floor(ry - p * 0.5f), p, p), new Color(1f, 0.98f, 0.88f, 0.95f));
                continue;
            }

            // 2) 정점 히어로 플래시 + 2겹 글로우 (0.22..0.34)
            float bu = (local - 0.22f) / 0.78f;
            if (bu < 0.16f)
            {
                float flash = 1f - bu / 0.16f;
                canvas.DrawCircle(new Vector2(cx, cy), (18f + 12f * bu) * scale, new Color(mid.R, mid.G, mid.B, 0.34f * flash));
                canvas.DrawCircle(new Vector2(cx, cy), 7f * scale, new Color(1f, 1f, 1f, 0.75f * flash));
            }

            // 3) 16방 방사형 불꽃 입자 + 중력 곡선 + 3단계 온도 냉각 + 끝부분 십자 스파클
            float fade = bu < 0.15f ? 1f : MathF.Max(0f, 1f - (bu - 0.15f) / 0.85f);
            if (fade <= 0.04f) continue;

            float easeR = 1f - MathF.Pow(1f - bu, 2.4f);
            float outerR = (6f + 36f * easeR) * scale;
            float gravY = bu * bu * 16f * scale;
            Color curCol = bu < 0.25f ? hot : (bu < 0.62f ? mid : cool);

            for (int k = 0; k < 16; k++)
            {
                float ang = k * (MathF.Tau / 16f) + b * 0.21f;
                float ringMul = (k & 1) == 0 ? 1.0f : 0.64f;
                float rNow = outerR * ringMul;
                float rPrev = MathF.Max(0f, rNow - 6f * scale * (1f - bu * 0.6f));

                float sx = Mathf.Floor(cx + MathF.Cos(ang) * rNow);
                float sy = Mathf.Floor(cy + MathF.Sin(ang) * rNow + gravY);
                float px0 = Mathf.Floor(cx + MathF.Cos(ang) * rPrev);
                float py0 = Mathf.Floor(cy + MathF.Sin(ang) * rPrev + gravY * 0.82f);

                canvas.DrawLine(new Vector2(px0, py0), new Vector2(sx, sy), new Color(cool.R, cool.G, cool.B, 0.45f * fade), MathF.Max(1f, 1.2f * scale));
                canvas.DrawRect(new Rect2(sx, sy, p, p), new Color(curCol.R, curCol.G, curCol.B, 0.95f * fade));

                // 끝부분 반짝임 (twinkle sparkle)
                if (bu > 0.45f && ((k + (int)(_animTime * 16f)) % 5 == 0))
                    canvas.DrawRect(new Rect2(sx - p * 0.5f, sy - p * 0.5f, p * 1.8f, p * 0.7f), new Color(1f, 0.98f, 0.90f, 0.75f * fade));
            }
        }

        RareSightingBounds = new Rect2(baseX - 102f * scale, centerY - 48f * scale, 210f * scale, 96f * scale);
    }

    private void DrawExpressPass(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        float w = MathF.Max(320f * scale, refW);
        float trainW = 290f * scale;
        float trainH = 30f * scale;
        float x = worldOriginX + w + 28f * scale - (w + trainW + 76f * scale) * t;
        float y = Mathf.Floor(railY - trainH - 3f * scale);
        float p = MathF.Max(1.5f, Mathf.Round(2f * scale));

        Color cOutline = TintNear(0.14f, 0.12f, 0.20f, 0.95f);
        Color cBody = TintNear(0.24f, 0.22f, 0.34f, 0.94f);
        Color cRoof = TintNear(0.36f, 0.32f, 0.44f, 0.94f);
        Color cBrass = TintNear(0.90f, 0.72f, 0.36f, 0.96f);
        Color cWheel = TintNear(0.64f, 0.22f, 0.20f, 0.94f);
        Color cWin = new(1.00f, 0.90f, 0.56f, 0.96f);

        // 1) 좌측 선두 전조등 2겹 빛줄기
        canvas.DrawRect(new Rect2(x - 42f * scale, y + 10f * scale, 42f * scale, 10f * scale), new Color(1.0f, 0.90f, 0.58f, 0.16f));
        canvas.DrawRect(new Rect2(x - 18f * scale, y + 12f * scale, 18f * scale, 6f * scale), new Color(1.0f, 0.94f, 0.72f, 0.44f));

        // 2) 선두 스팀펑크 특급 기관차 (보일러 + 연통 + 황동 돔 + 운전실)
        float locoW = 86f * scale;
        canvas.DrawRect(new Rect2(x + 6f * scale, y + 6f * scale, locoW - 6f * scale, trainH - 8f * scale), cOutline);
        canvas.DrawRect(new Rect2(x + 8f * scale, y + 8f * scale, locoW - 10f * scale, trainH - 12f * scale), cBody);
        // 유선형 앞코 + 연통 + 황동 돔
        canvas.DrawRect(new Rect2(x, y + 12f * scale, 10f * scale, 14f * scale), cBody);
        canvas.DrawRect(new Rect2(x + 14f * scale, y - 4f * scale, 8f * scale, 12f * scale), cOutline);
        canvas.DrawRect(new Rect2(x + 32f * scale, y + 2f * scale, 12f * scale, 6f * scale), cBrass);
        // 운전실 창문 + 황동 띠
        canvas.DrawRect(new Rect2(x + 56f * scale, y + 10f * scale, 22f * scale, 9f * scale), cWin);
        canvas.DrawRect(new Rect2(x + 4f * scale, y + trainH * 0.68f, locoW - 4f * scale, 2.5f * scale), cBrass);

        // 3) 객차 2량 (지붕 하이라이트 + 창문 4개 + 소프트 실내등 글로우)
        for (int car = 0; car < 2; car++)
        {
            float cx = Mathf.Floor(x + locoW + 4f * scale + car * 96f * scale);
            float cw = 92f * scale;
            canvas.DrawRect(new Rect2(cx, y + 3f * scale, cw, trainH - 5f * scale), cOutline);
            canvas.DrawRect(new Rect2(cx + p * 0.5f, y + 4f * scale, cw - p, 4f * scale), cRoof);
            canvas.DrawRect(new Rect2(cx + p * 0.5f, y + 8f * scale, cw - p, trainH - 11f * scale), cBody);
            canvas.DrawRect(new Rect2(cx, y + trainH * 0.68f, cw, 2.5f * scale), cBrass);
            for (int wi = 0; wi < 4; wi++)
            {
                float wx = cx + (10f + wi * 20f) * scale;
                float wy = y + 10f * scale;
                canvas.DrawCircle(new Vector2(wx + 6f * scale, wy + 4f * scale), 9f * scale, new Color(1f, 0.84f, 0.42f, 0.14f));
                canvas.DrawRect(new Rect2(wx, wy, 12f * scale, 8f * scale), cWin);
            }
        }

        // 4) 하부 붉은 바퀴 열 + 레일 위 미세 스파크
        for (float wx = x + 12f * scale; wx < x + trainW - 10f * scale; wx += 24f * scale)
            canvas.DrawRect(new Rect2(Mathf.Floor(wx), Mathf.Floor(railY - 5f * scale), 6f * scale, 4f * scale), cWheel);

        // 5) 굴뚝 뒤로 길게 흩날리는 도트 증기 구름 (2차 모션)
        for (int s = 0; s < 6; s++)
        {
            float su = ((_animTime * 2.2f + s * 0.17f) % 1f);
            float sx = Mathf.Floor(x + 18f * scale + su * 130f * scale);
            float sy = Mathf.Floor(y - 6f * scale - su * 14f * scale + MathF.Sin(su * 6f + s) * 2.5f * scale);
            float sz = (4f + su * 7f) * scale;
            canvas.DrawRect(new Rect2(sx, sy, sz, sz * 0.7f), new Color(0.94f, 0.90f, 0.84f, (1f - su) * 0.52f));
        }

        RareSightingBounds = new Rect2(x - 10f * scale, y - 6f * scale, trainW + 16f * scale, trainH + 10f * scale);
    }
}
