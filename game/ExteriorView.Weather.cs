using System;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// pixelfx 기법(rain.js / fireflies.js / shooting-stars.js)을 네이티브 Godot C#으로 포팅한 희귀 기상 렌더러.
/// - 모든 위치는 railY(레일 기준선) + worldOriginX(cameraShiftX 포함) + refW(기준 폭)로 계산해
///   일반 뷰 ↔ 확대 뷰 ↔ 중간 뷰 전환 시 1px도 튀지 않고 세계에 고정된다.
/// - 빗줄기는 깊이별 DrawMultiline 배치 호출 + 레일 물보라(crown splash) + 낮은 안개 띠.
/// - 반딧불이는 3단 깊이 + 비대칭 호흡 펄스 + 궤적 잔상 + 근경 날개/3겹 글로우.
/// - 유성우는 6단계 온도 냉각 램프 + 잔광 트레인 + 대형 유성 플레어(십자 스파클 + 파편).
/// </summary>
public sealed partial class ExteriorView
{
    private const int RainFarCount = 84;
    private const int RainMidCount = 64;
    private const int RainNearCount = 40;
    private readonly Vector2[] _rainFarSegs = new Vector2[RainFarCount * 2];
    private readonly Vector2[] _rainMidSegs = new Vector2[RainMidCount * 2];
    private readonly Vector2[] _rainNearTailSegs = new Vector2[RainNearCount * 2];
    private readonly Vector2[] _rainNearHeadSegs = new Vector2[RainNearCount * 2];

    // pixelfx rain palette (dark -> bright)
    private static readonly Color RainColFar = new(0.32f, 0.45f, 0.68f, 0.28f);
    private static readonly Color RainColMid = new(0.52f, 0.66f, 0.86f, 0.40f);
    private static readonly Color RainColNearTail = new(0.58f, 0.74f, 0.92f, 0.44f);
    private static readonly Color RainColNearHead = new(0.86f, 0.93f, 1.00f, 0.72f);

    // pixelfx firefly palette (warm brass-lime ramp for twilight steampunk)
    private static readonly Color[] FireflyRamp =
    {
        new(0.18f, 0.22f, 0.10f), // 0: dark body
        new(0.42f, 0.52f, 0.16f), // 1: dim
        new(0.72f, 0.84f, 0.26f), // 2: outer glow / trail
        new(0.92f, 0.96f, 0.44f), // 3: mid lantern
        new(0.98f, 0.99f, 0.74f), // 4: bright core
        new(1.00f, 1.00f, 0.95f), // 5: hot white peak
    };

    // pixelfx shooting-stars 6-step cooling ramp (cool -> hot)
    private static readonly Color[] MeteorRamp =
    {
        new(0.23f, 0.12f, 0.35f), // 0: deep violet
        new(0.48f, 0.23f, 0.54f), // 1: purple train
        new(0.88f, 0.38f, 0.48f), // 2: rose
        new(1.00f, 0.66f, 0.42f), // 3: amber
        new(1.00f, 0.90f, 0.66f), // 4: pale gold
        new(1.00f, 1.00f, 1.00f), // 5: white head
    };

    private static float WeatherHash01(uint a, uint b, uint c = 0u)
    {
        uint h = a * 2654435761u ^ b * 2246822519u ^ c * 3266489917u ^ 0x9E3779B9u;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        return (h & 0xFFFFu) / 65535f;
    }

    private void DrawForegroundWeather(
        CanvasItem canvas,
        Rect2 viewport,
        float worldOriginX,
        float refW,
        float railY,
        float scale,
        WeatherKind weather,
        float intensity)
    {
        if (weather == WeatherKind.LightRain)
            DrawLightRain(canvas, viewport, worldOriginX, refW, railY, scale, intensity);
        else if (weather == WeatherKind.Fireflies)
            DrawFireflies(canvas, viewport, worldOriginX, refW, railY, scale, intensity);
    }

    private void DrawLightRain(CanvasItem canvas, Rect2 viewport, float worldOriginX, float refW, float railY, float scale, float intensity)
    {
        float w = MathF.Max(320f * scale, refW);
        float px = MathF.Max(1f, Mathf.Round(scale));
        // 고정 세계 높이(레일 위 540dp ~ 레일): 일반 뷰↔확대 뷰 전체 폭·높이를 빈틈없이 덮는다.
        float worldSpanH = 540f * scale;
        float topWorldY = railY - worldSpanH;
        const float slant = -0.22f;

        // 1) 낮은 비 안개 띠(railY 위 16dp)
        float mistH = 14f * scale;
        canvas.DrawRect(new Rect2(viewport.Position.X, Mathf.Floor(railY - mistH), viewport.Size.X, mistH),
            new Color(0.56f, 0.68f, 0.84f, 0.08f * intensity));
        canvas.DrawRect(new Rect2(viewport.Position.X, Mathf.Floor(railY - mistH * 0.45f), viewport.Size.X, mistH * 0.5f),
            new Color(0.70f, 0.82f, 0.94f, 0.10f * intensity));

        // 2) 원경 빗줄기 (어둡고 짧음)
        FillRainLayer(_rainFarSegs, RainFarCount, seed: 11u, worldOriginX, w, topWorldY, worldSpanH, railY - 24f * scale,
            speedPx: 220f * scale, lenPx: 5f * scale, slant: slant, scale: scale);
        canvas.DrawMultiline(_rainFarSegs, new Color(RainColFar.R, RainColFar.G, RainColFar.B, RainColFar.A * intensity), px);

        // 3) 중경 빗줄기
        FillRainLayer(_rainMidSegs, RainMidCount, seed: 29u, worldOriginX, w, topWorldY, worldSpanH, railY - 6f * scale,
            speedPx: 310f * scale, lenPx: 9f * scale, slant: slant, scale: scale);
        canvas.DrawMultiline(_rainMidSegs, new Color(RainColMid.R, RainColMid.G, RainColMid.B, RainColMid.A * intensity), px);

        // 4) 근경 2톤 빗줄기(어두운 꼬리 + 밝은 머리) + 레일 위 물보라(crown splash)
        float nearSpeed = 420f * scale;
        float nearLen = 15f * scale;
        float cycleSpan = worldSpanH + nearLen;
        for (int i = 0; i < RainNearCount; i++)
        {
            float sx0 = WeatherHash01(47u, (uint)i, 1u) * w;
            float sy0 = WeatherHash01(47u, (uint)i, 2u) * cycleSpan;
            float spMul = 0.88f + WeatherHash01(47u, (uint)i, 3u) * 0.24f;
            float travel = (_animTime * nearSpeed * spMul + sy0) % cycleSpan;
            float headY = topWorldY + travel;
            float headX = worldOriginX + ((sx0 + travel * slant) % w + w) % w;

            float midX = headX - nearLen * 0.35f * slant;
            float midY = headY - nearLen * 0.35f;
            float tailX = headX - nearLen * slant;
            float tailY = headY - nearLen;

            _rainNearTailSegs[i * 2] = new Vector2(Mathf.Floor(tailX), Mathf.Floor(tailY));
            _rainNearTailSegs[i * 2 + 1] = new Vector2(Mathf.Floor(midX), Mathf.Floor(midY));
            _rainNearHeadSegs[i * 2] = new Vector2(Mathf.Floor(midX), Mathf.Floor(midY));
            _rainNearHeadSegs[i * 2 + 1] = new Vector2(Mathf.Floor(headX), Mathf.Floor(headY));

            // 레일 착탄 물보라 (pixelfx crown splash: 착탄 직후 0.16초간 좌우로 튀어 오르는 도트)
            float splashAge = (travel / (nearSpeed * spMul));
            if (splashAge < 0.16f && headX >= viewport.Position.X - 8f && headX <= viewport.End.X + 8f)
            {
                float u = splashAge / 0.16f;
                float hitX = worldOriginX + ((sx0 + worldSpanH * slant) % w + w) % w;
                float spread = (1.5f + 5.5f * u) * scale;
                float arcY = MathF.Sin(u * MathF.PI) * 4.5f * scale;
                float sa = (1f - u) * intensity;
                Color sc = u < 0.35f ? new Color(0.95f, 0.98f, 1.0f, 0.85f * sa) : new Color(0.72f, 0.86f, 0.98f, 0.65f * sa);
                float spx = MathF.Max(1.5f, 1.8f * scale);
                canvas.DrawRect(new Rect2(Mathf.Floor(hitX - spread), Mathf.Floor(railY - arcY - spx), spx, spx), sc);
                canvas.DrawRect(new Rect2(Mathf.Floor(hitX + spread), Mathf.Floor(railY - arcY - spx), spx, spx), sc);
                if (u < 0.45f)
                    canvas.DrawRect(new Rect2(Mathf.Floor(hitX), Mathf.Floor(railY - spx), spx * 1.4f, spx), new Color(1f, 1f, 1f, 0.75f * sa));
            }
        }

        canvas.DrawMultiline(_rainNearTailSegs, new Color(RainColNearTail.R, RainColNearTail.G, RainColNearTail.B, RainColNearTail.A * intensity), MathF.Max(1f, 1.2f * scale));
        canvas.DrawMultiline(_rainNearHeadSegs, new Color(RainColNearHead.R, RainColNearHead.G, RainColNearHead.B, RainColNearHead.A * intensity), MathF.Max(1f, 1.5f * scale));
    }

    private void FillRainLayer(
        Vector2[] segs,
        int count,
        uint seed,
        float worldOriginX,
        float worldW,
        float topWorldY,
        float worldSpanH,
        float maxEndY,
        float speedPx,
        float lenPx,
        float slant,
        float scale)
    {
        float span = MathF.Max(40f * scale, maxEndY - topWorldY + lenPx);
        for (int i = 0; i < count; i++)
        {
            float sx0 = WeatherHash01(seed, (uint)i, 1u) * worldW;
            float sy0 = WeatherHash01(seed, (uint)i, 2u) * span;
            float spMul = 0.85f + WeatherHash01(seed, (uint)i, 3u) * 0.30f;
            float travel = (_animTime * speedPx * spMul + sy0) % span;
            float y1 = topWorldY + travel;
            float x1 = worldOriginX + ((sx0 + travel * slant) % worldW + worldW) % worldW;
            float x0 = x1 - lenPx * slant;
            float y0 = y1 - lenPx;
            segs[i * 2] = new Vector2(Mathf.Floor(x0), Mathf.Floor(y0));
            segs[i * 2 + 1] = new Vector2(Mathf.Floor(x1), Mathf.Floor(y1));
        }
    }

    private void DrawFireflies(CanvasItem canvas, Rect2 viewport, float worldOriginX, float refW, float railY, float scale, float intensity)
    {
        const int count = 44;
        float w = MathF.Max(320f * scale, refW);
        float px = MathF.Max(2f, Mathf.Round(2f * scale));

        for (int i = 0; i < count; i++)
        {
            int depth = i < 18 ? 0 : (i < 34 ? 1 : 2);
            float k = depth == 0 ? 0.55f : (depth == 1 ? 0.82f : 1.0f);

            float cx = WeatherHash01(71u, (uint)i, 1u) * w;
            // 하위 60%는 일반 뷰 대역(8~135dp), 상위 40%는 확대 뷰 상단 하늘(135~290dp)까지 넓게 분포
            float altDp = (i % 5 < 3)
                ? (depth == 2 ? 10f + WeatherHash01(71u, (uint)i, 2u) * 85f : 12f + WeatherHash01(71u, (uint)i, 2u) * 125f)
                : (130f + WeatherHash01(71u, (uint)i, 2u) * 175f);
            float ax = (18f + WeatherHash01(71u, (uint)i, 3u) * 34f) * k * scale;
            float ay = (9f + WeatherHash01(71u, (uint)i, 4u) * 18f) * k * scale;
            float f1 = 0.45f + WeatherHash01(71u, (uint)i, 5u) * 0.55f;
            float f2 = 0.65f + WeatherHash01(71u, (uint)i, 6u) * 0.75f;
            float ph1 = WeatherHash01(71u, (uint)i, 7u) * MathF.Tau;
            float ph2 = WeatherHash01(71u, (uint)i, 8u) * MathF.Tau;

            // pixelfx 비대칭 호흡 펄스 (빠른 점등 → 유지 → 느린 소등 → 어둠, 35%는 2회 깜빡임)
            float period = 2.6f + WeatherHash01(71u, (uint)i, 9u) * 2.4f;
            float u = ((_animTime / period + WeatherHash01(71u, (uint)i, 10u)) % 1f + 1f) % 1f;
            bool doubleFlash = WeatherHash01(71u, (uint)i, 11u) < 0.35f;
            static float Pulse(float v) => v < 0f ? 0f : v < 0.07f ? v / 0.07f : v < 0.18f ? 1f : v < 0.48f ? 1f - (v - 0.18f) / 0.30f : 0f;
            float g = MathF.Max(Pulse(u), doubleFlash ? Pulse(u - 0.24f) * 0.82f : 0f) * intensity;
            if (g < 0.06f && depth < 2) continue;

            Vector2 PosAt(float tt)
            {
                float wx = ((cx - tt * 8f * k * scale + ax * MathF.Sin(tt * f1 + ph1)) % w + w) % w;
                float wy = railY - altDp * scale + ay * MathF.Sin(tt * f2 + ph2);
                return new Vector2(worldOriginX + wx, wy);
            }

            Vector2 pos = PosAt(_animTime);
            if (pos.X < viewport.Position.X - 24f || pos.X > viewport.End.X + 24f) continue;

            float sx = Mathf.Floor(pos.X);
            float sy = Mathf.Floor(pos.Y);

            if (depth == 0)
            {
                // 원경: 작은 점 + 부드러운 외곽 글로우
                canvas.DrawCircle(new Vector2(sx + px * 0.5f, sy + px * 0.5f), 5f * scale, new Color(FireflyRamp[2].R, FireflyRamp[2].G, FireflyRamp[2].B, 0.22f * g));
                Color c = g > 0.6f ? FireflyRamp[4] : FireflyRamp[3];
                canvas.DrawRect(new Rect2(sx, sy, px * 0.8f, px * 0.8f), new Color(c.R, c.G, c.B, MathF.Min(1f, g * 1.4f)));
                continue;
            }

            // 중·근경 빛 잔상 꼬리(trail)
            if (g > 0.28f)
            {
                for (int tr = 1; tr <= 3; tr++)
                {
                    Vector2 tp = PosAt(_animTime - tr * 0.06f);
                    float ta = (g - 0.28f) * (1f - tr / 4f) * 0.75f;
                    canvas.DrawRect(new Rect2(Mathf.Floor(tp.X), Mathf.Floor(tp.Y), px * 0.75f, px * 0.75f),
                        new Color(FireflyRamp[2].R, FireflyRamp[2].G, FireflyRamp[2].B, ta));
                }
            }

            if (depth == 1)
            {
                canvas.DrawCircle(new Vector2(sx + px * 0.5f, sy + px * 0.5f), 8f * scale, new Color(FireflyRamp[2].R, FireflyRamp[2].G, FireflyRamp[2].B, 0.20f * g));
                canvas.DrawCircle(new Vector2(sx + px * 0.5f, sy + px * 0.5f), 3.5f * scale, new Color(FireflyRamp[4].R, FireflyRamp[4].G, FireflyRamp[4].B, 0.35f * g));
                Color core = g > 0.55f ? FireflyRamp[5] : g > 0.20f ? FireflyRamp[3] : FireflyRamp[1];
                canvas.DrawRect(new Rect2(sx, sy, px, px), new Color(core.R, core.G, core.B, MathF.Min(1f, g * 1.2f)));
                continue;
            }

            // 근경: 어두운 몸통 + 파닥이는 날개 + 꼬리 랜턴 + 3겹 글로우 + 피크 십자 스파클
            Vector2 nextPos = PosAt(_animTime + 0.05f);
            float dir = nextPos.X >= pos.X ? 1f : -1f;
            float beat = ((int)(_animTime * 24f) & 1) == 0 ? 0f : px * 0.8f;

            if (g > 0.08f)
            {
                canvas.DrawCircle(new Vector2(sx, sy), 14f * scale, new Color(FireflyRamp[2].R, FireflyRamp[2].G, FireflyRamp[2].B, 0.16f * g));
                canvas.DrawCircle(new Vector2(sx, sy), 6.5f * scale, new Color(FireflyRamp[4].R, FireflyRamp[4].G, FireflyRamp[4].B, 0.28f * g));
                canvas.DrawCircle(new Vector2(sx, sy), 3f * scale, new Color(FireflyRamp[5].R, FireflyRamp[5].G, FireflyRamp[5].B, 0.45f * g));
            }
            // 몸통 & 날개
            canvas.DrawRect(new Rect2(sx + dir * px, sy, px * 1.4f, px), new Color(FireflyRamp[0].R, FireflyRamp[0].G, FireflyRamp[0].B, 0.92f * intensity));
            canvas.DrawRect(new Rect2(sx + dir * px * 0.5f, sy - px - beat, px * 1.3f, px * 0.7f), new Color(0.84f, 0.90f, 0.78f, 0.55f * intensity));
            // 꼬리 랜턴
            Color tailCol = g > 0.45f ? FireflyRamp[5] : (g > 0.15f ? FireflyRamp[3] : FireflyRamp[1]);
            canvas.DrawRect(new Rect2(sx - dir * px * 0.4f, sy, px * 1.2f, px * 1.1f), new Color(tailCol.R, tailCol.G, tailCol.B, MathF.Max(0.4f * intensity, g)));
            // 피크 십자 반짝임
            if (g > 0.72f)
            {
                float spA = (g - 0.72f) / 0.28f * 0.85f;
                Color spC = new(FireflyRamp[4].R, FireflyRamp[4].G, FireflyRamp[4].B, spA);
                canvas.DrawRect(new Rect2(sx - px * 2f, sy, px * 5f, px * 0.6f), spC);
                canvas.DrawRect(new Rect2(sx, sy - px * 2f, px * 0.6f, px * 5f), spC);
            }
        }
    }

    private void DrawMeteorShower(CanvasItem canvas, Rect2 viewport, float worldOriginX, float refW, float railY, float scale, float intensity)
    {
        // pixelfx shooting-stars.js: 10개 유성이 화면 전체 폭(0.10..0.95)과 상·하단 고도(115~320dp)에 넓게 교차 낙하
        const float cycleD = 10.0f;
        const float trainLife = 1.45f;
        float w = MathF.Max(320f * scale, refW);
        float px = MathF.Max(1.5f, Mathf.Round(2f * scale));

        ReadOnlySpan<(float t0, float xFrac, float altDp, float angle, float speedDp, float life, float size, bool flare)> meteors =
            stackalloc (float, float, float, float, float, float, float, bool)[]
        {
            (0.3f, 0.20f, 130f, 2.52f, 230f, 0.62f, 0.80f, false),
            (1.3f, 0.52f, 240f, 2.44f, 245f, 0.82f, 1.00f, false),
            (2.2f, 0.78f, 134f, 2.46f, 215f, 0.72f, 0.92f, false),
            (3.2f, 0.36f, 295f, 2.56f, 260f, 0.90f, 1.15f, true),
            (4.1f, 0.92f, 122f, 2.58f, 250f, 0.55f, 0.72f, false),
            (5.0f, 0.66f, 140f, 2.46f, 225f, 0.96f, 1.32f, true),
            (6.1f, 0.14f, 220f, 2.40f, 210f, 0.70f, 0.85f, false),
            (7.0f, 0.44f, 126f, 2.42f, 205f, 0.65f, 0.82f, false),
            (8.1f, 0.86f, 275f, 2.50f, 240f, 0.88f, 1.15f, true),
            (9.1f, 0.28f, 136f, 2.48f, 220f, 0.76f, 0.95f, false),
        };

        for (int i = 0; i < meteors.Length; i++)
        {
            var m = meteors[i];
            float age = ((_animTime - m.t0) % cycleD + cycleD) % cycleD;
            float flareExtra = m.flare ? 0.45f : 0f;
            float totalEnd = m.life + flareExtra + trainLife;
            if (age > totalEnd) continue;

            float ca = MathF.Cos(m.angle);
            float sa = MathF.Sin(m.angle);
            float startX = worldOriginX + w * m.xFrac;
            float startY = railY - m.altDp * scale;
            float vPx = m.speedDp * scale;
            float burn = MathF.Min(age, m.life);
            float hx = startX + ca * vPx * burn;
            float hy = startY + sa * vPx * burn;

            // 1) 잔광 트레인 (유성이 지나간 궤적이 장미→보라빛으로 천천히 흔들리며 사라짐)
            float trainK = age < m.life ? 1f : MathF.Max(0f, 1f - (age - m.life) / (trainLife + flareExtra));
            if (trainK > 0.02f)
            {
                float pathLen = vPx * burn;
                float step = 6f * scale;
                float nx = -sa, ny = ca;
                for (float d = 0f; d < pathLen; d += step)
                {
                    float passed = age - d / MathF.Max(1f, vPx);
                    if (passed < 0.08f) continue;
                    float g = trainK * MathF.Min(1f, (passed - 0.08f) * 4f) * (0.35f + 0.65f * MathF.Sin(MathF.PI * d / MathF.Max(1f, pathLen))) * m.size * intensity;
                    float twist = MathF.Sin(d * 0.08f + passed * 2.0f) * MathF.Min(3.5f * scale, passed * 2.5f * scale);
                    float tx = Mathf.Floor(startX + ca * d + nx * twist + passed * 3f * scale);
                    float ty = Mathf.Floor(startY + sa * d + ny * twist);
                    Color tc = passed < 0.55f ? MeteorRamp[2] : MeteorRamp[1];
                    canvas.DrawRect(new Rect2(tx, ty, px * 0.85f, px * 0.85f), new Color(tc.R, tc.G, tc.B, 0.55f * g));
                }
            }

            // 2) 유성 본체 + 6단계 온도 냉각 꼬리
            if (age < m.life)
            {
                float u = age / m.life;
                float k = MathF.Min(1f, u * 6f) * (u > 0.76f ? MathF.Max(0f, 1f - (u - 0.76f) / 0.24f) : 1f) * intensity;
                if (k > 0.02f)
                {
                    float tailLen = (24f + 38f * m.size) * scale * MathF.Min(1f, u * 3f);
                    const int segs = 10;
                    for (int s = 0; s < segs; s++)
                    {
                        float v0 = (float)s / segs;
                        float v1 = (float)(s + 1) / segs;
                        int rampIdx = Math.Clamp((int)((1f - v0) * (MeteorRamp.Length - 1)), 0, MeteorRamp.Length - 1);
                        Color rc = MeteorRamp[rampIdx];
                        float segA = k * (v0 < 0.55f ? 1f : MathF.Max(0f, (1f - v0) / 0.45f));
                        canvas.DrawLine(
                            new Vector2(Mathf.Floor(hx - ca * tailLen * v0), Mathf.Floor(hy - sa * tailLen * v0)),
                            new Vector2(Mathf.Floor(hx - ca * tailLen * v1), Mathf.Floor(hy - sa * tailLen * v1)),
                            new Color(rc.R, rc.G, rc.B, segA),
                            MathF.Max(1f, (1.4f + (1f - v0) * 1.2f * m.size) * scale));
                    }
                    // 2겹 소프트 글로우 + 흰 코어
                    canvas.DrawCircle(new Vector2(hx, hy), (7f + 7f * m.size) * scale, new Color(MeteorRamp[4].R, MeteorRamp[4].G, MeteorRamp[4].B, 0.26f * k));
                    canvas.DrawCircle(new Vector2(hx - ca * tailLen * 0.25f, hy - sa * tailLen * 0.25f), (6f + 5f * m.size) * scale, new Color(MeteorRamp[3].R, MeteorRamp[3].G, MeteorRamp[3].B, 0.16f * k));
                    canvas.DrawRect(new Rect2(Mathf.Floor(hx - px * 0.5f), Mathf.Floor(hy - px * 0.5f), px * 1.3f, px * 1.3f), new Color(1f, 1f, 1f, k));
                }
            }

            // 3) 대형 유성 플레어(소멸 직전 십자 스파클 + 4개 파편)
            if (m.flare && age >= m.life * 0.82f && age <= m.life + flareExtra)
            {
                float f = (age - m.life * 0.82f) / (m.life * 0.18f + flareExtra);
                float fx = startX + ca * vPx * (m.life * 0.86f);
                float fy = startY + sa * vPx * (m.life * 0.86f);
                if (f < 0.42f)
                {
                    float flash = MathF.Sin(MathF.PI * f / 0.42f) * intensity;
                    float arm = (4f + 10f * flash) * scale;
                    canvas.DrawCircle(new Vector2(fx, fy), 16f * scale * (1f - f * 0.8f), new Color(MeteorRamp[3].R, MeteorRamp[3].G, MeteorRamp[3].B, 0.30f * flash));
                    canvas.DrawLine(new Vector2(fx - arm, fy), new Vector2(fx + arm, fy), new Color(1f, 0.96f, 0.82f, 0.92f * flash), MathF.Max(1.2f, 1.6f * scale));
                    canvas.DrawLine(new Vector2(fx, fy - arm), new Vector2(fx, fy + arm), new Color(1f, 0.96f, 0.82f, 0.92f * flash), MathF.Max(1.2f, 1.6f * scale));
                }
                for (int j = 0; j < 4; j++)
                {
                    float da = (WeatherHash01(91u, (uint)i, (uint)j) - 0.5f) * 0.55f;
                    float sp = vPx * (0.45f + WeatherHash01(97u, (uint)i, (uint)j) * 0.4f);
                    float tt = f * (m.life * 0.18f + flareExtra);
                    float fg = MathF.Max(0f, 1f - f) * intensity;
                    float px2 = Mathf.Floor(fx + MathF.Cos(m.angle + da) * sp * tt);
                    float py2 = Mathf.Floor(fy + MathF.Sin(m.angle + da) * sp * tt);
                    Color fc = fg > 0.5f ? MeteorRamp[5] : MeteorRamp[4];
                    canvas.DrawRect(new Rect2(px2, py2, px, px), new Color(fc.R, fc.G, fc.B, fg));
                }
            }
        }
    }
}
