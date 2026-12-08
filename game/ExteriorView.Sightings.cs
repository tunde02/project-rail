using System;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 희귀 풍경 4종 렌더러(COMPANION_CONTENT_TECH.md 2.5절, 교차 검토 #13).
/// - 현재 노출 영역(visibleTopY ~ railY) 안에 배치해 18% 일반 뷰에서도 온전히 보이도록 한다.
/// - 매 프레임 RareSightingBounds를 갱신해 좌클릭 시 즉시 수집 + 소녀 코멘트(D-C2)와 연동한다.
/// </summary>
public sealed partial class ExteriorView
{
    public Rect2 RareSightingBounds { get; private set; }

    private void DrawRareSighting(
        CanvasItem canvas,
        Rect2 viewport,
        float visibleTopY,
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
                DrawAirshipFleet(canvas, viewport, visibleTopY, railY, scale, t);
                break;
            case PostcardCatalog.SunsetBirdsId:
                DrawSunsetBirds(canvas, viewport, visibleTopY, railY, scale, t);
                break;
            case PostcardCatalog.ClocktowerFireworksId:
                DrawClocktowerFireworks(canvas, viewport, visibleTopY, railY, scale, t);
                break;
            case PostcardCatalog.ExpressPassId:
                DrawExpressPass(canvas, viewport, railY, scale, t);
                break;
        }
    }

    private void DrawAirshipFleet(CanvasItem canvas, Rect2 viewport, float visibleTopY, float railY, float scale, float t)
    {
        float w = viewport.Size.X;
        float fleetW = 148f * scale;
        float fleetH = 54f * scale;
        float leadX = viewport.Position.X - fleetW * 0.4f + (w + fleetW * 1.4f) * t;
        float skyMid = Mathf.Clamp(visibleTopY + (railY - visibleTopY) * 0.34f, visibleTopY + 18f * scale, MathF.Max(visibleTopY + 18f * scale, railY - fleetH - 18f * scale));

        // V자 3척 편대 (선도 1척 + 후방 2척)
        ReadOnlySpan<(float dx, float dy, float s)> offsets = stackalloc (float, float, float)[]
        {
            (0f, 0f, 1.0f),
            (-48f * scale, -14f * scale, 0.78f),
            (-56f * scale, 16f * scale, 0.82f),
        };

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < offsets.Length; i++)
        {
            var (dx, dy, sm) = offsets[i];
            float bob = MathF.Sin(_animTime * 1.6f + i * 1.3f) * 2.5f * scale;
            float cx = Mathf.Floor(leadX + dx);
            float cy = Mathf.Floor(skyMid + dy + bob);
            float bw = 44f * scale * sm;
            float bh = 16f * scale * sm;

            // 황동 선체 + 줄무늬 + 곤돌라 + 붉은/금빛 축제 깃발
            Color hull = new(0.84f * _nearTint.R, 0.66f * _nearTint.G, 0.34f * _nearTint.B, 0.96f);
            Color stripe = new(0.76f * _nearTint.R, 0.24f * _nearTint.G, 0.22f * _nearTint.B, 0.95f);
            Color dark = new(0.24f * _nearTint.R, 0.19f * _nearTint.G, 0.20f * _nearTint.B, 0.95f);

            canvas.DrawRect(new Rect2(cx - bw * 0.5f, cy - bh * 0.5f, bw, bh), hull);
            canvas.DrawRect(new Rect2(cx - bw * 0.42f, cy - bh * 0.12f, bw * 0.84f, bh * 0.24f), stripe);
            canvas.DrawRect(new Rect2(cx - bw * 0.18f, cy + bh * 0.5f, bw * 0.36f, 4f * scale * sm), dark);

            // 꼬리 깃발 2줄 (펄럭임)
            float wave = MathF.Sin(_animTime * 6.5f + i * 2.1f) * 2.2f * scale;
            Vector2 tail = new(cx - bw * 0.5f, cy);
            canvas.DrawLine(tail, tail + new Vector2(-14f * scale * sm, -3f * scale + wave), new Color(0.96f, 0.32f, 0.26f, 0.95f), MathF.Max(1.5f, 2f * scale));
            canvas.DrawLine(tail, tail + new Vector2(-12f * scale * sm, 3f * scale - wave), new Color(0.98f, 0.82f, 0.36f, 0.95f), MathF.Max(1.5f, 2f * scale));

            minX = MathF.Min(minX, cx - bw * 0.8f);
            minY = MathF.Min(minY, cy - bh * 0.7f);
            maxX = MathF.Max(maxX, cx + bw * 0.55f);
            maxY = MathF.Max(maxY, cy + bh * 0.8f);
        }

        RareSightingBounds = new Rect2(minX, minY, MathF.Max(1f, maxX - minX), MathF.Max(1f, maxY - minY));
    }

    private void DrawSunsetBirds(CanvasItem canvas, Rect2 viewport, float visibleTopY, float railY, float scale, float t)
    {
        float w = viewport.Size.X;
        float flockW = 130f * scale;
        float leadX = viewport.Position.X + w + flockW * 0.3f - (w + flockW * 1.5f) * t;
        float baseY = Mathf.Clamp(visibleTopY + (railY - visibleTopY) * 0.38f, visibleTopY + 18f * scale, MathF.Max(visibleTopY + 18f * scale, railY - 40f * scale));
        float wingSpan = 5.5f * scale;

        Color birdCol = new(0.20f, 0.14f, 0.22f, 0.92f);
        Color rimCol = new(0.98f, 0.72f, 0.42f, 0.75f);

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < 9; i++)
        {
            int rank = (i + 1) / 2;
            int side = (i % 2 == 0) ? 1 : -1;
            float bx = leadX + rank * 14f * scale + (i == 0 ? 0f : side * 2f * scale);
            float by = baseY + (i == 0 ? 0f : side * rank * 6.5f * scale) + MathF.Sin(_animTime * 2.2f + i * 0.7f) * 3f * scale;
            float flap = MathF.Sin(_animTime * 8.5f + i * 0.9f) * 3.5f * scale;

            Vector2 center = new(Mathf.Floor(bx), Mathf.Floor(by));
            Vector2 leftTip = center + new Vector2(-wingSpan, -flap);
            Vector2 rightTip = center + new Vector2(wingSpan, -flap);

            canvas.DrawLine(leftTip, center, birdCol, MathF.Max(1.5f, 1.8f * scale));
            canvas.DrawLine(center, rightTip, birdCol, MathF.Max(1.5f, 1.8f * scale));
            canvas.DrawRect(new Rect2(center.X - 1f, center.Y - 1f, 2f * scale, 1.5f * scale), rimCol);

            minX = MathF.Min(minX, leftTip.X - 2f);
            minY = MathF.Min(minY, center.Y - 6f * scale);
            maxX = MathF.Max(maxX, rightTip.X + 2f);
            maxY = MathF.Max(maxY, center.Y + 6f * scale);
        }

        RareSightingBounds = new Rect2(minX, minY, MathF.Max(1f, maxX - minX), MathF.Max(1f, maxY - minY));
    }

    private void DrawClocktowerFireworks(CanvasItem canvas, Rect2 viewport, float visibleTopY, float railY, float scale, float t)
    {
        float w = viewport.Size.X;
        float skySpan = MathF.Max(36f * scale, (railY - 26f * scale) - visibleTopY);
        float centerY = visibleTopY + MathF.Min(skySpan * 0.48f, 64f * scale);
        float baseX = viewport.Position.X + w * 0.64f;
        float px = MathF.Max(2f, Mathf.Round(2.5f * scale));

        ReadOnlySpan<(float ox, float oy, float startT, Color col)> bursts = stackalloc (float, float, float, Color)[]
        {
            (-52f * scale, -4f * scale, 0.05f, new Color(1.00f, 0.84f, 0.36f)),
            (8f * scale, -12f * scale, 0.28f, new Color(0.56f, 0.84f, 1.00f)),
            (62f * scale, 2f * scale, 0.52f, new Color(1.00f, 0.58f, 0.52f)),
        };

        for (int b = 0; b < bursts.Length; b++)
        {
            var (ox, oy, startT, col) = bursts[b];
            float local = ((t - startT) % 0.42f + 0.42f) % 0.42f / 0.42f;
            if (t < startT) continue;

            float fade = local < 0.2f ? local / 0.2f : MathF.Max(0f, 1f - (local - 0.2f) / 0.8f);
            if (fade <= 0.05f) continue;

            float radius = (8f + 34f * MathF.Pow(local, 0.65f)) * scale;
            float cx = baseX + ox;
            float cy = centerY + oy + local * local * 10f * scale;

            for (int k = 0; k < 12; k++)
            {
                float ang = k * (MathF.PI * 2f / 12f) + b * 0.25f;
                float sx = Mathf.Floor(cx + MathF.Cos(ang) * radius);
                float sy = Mathf.Floor(cy + MathF.Sin(ang) * radius);
                canvas.DrawRect(new Rect2(sx, sy, px, px), new Color(col.R, col.G, col.B, fade * 0.95f));
                float innerX = Mathf.Floor(cx + MathF.Cos(ang) * radius * 0.55f);
                float innerY = Mathf.Floor(cy + MathF.Sin(ang) * radius * 0.55f);
                canvas.DrawRect(new Rect2(innerX, innerY, px * 0.8f, px * 0.8f), new Color(1f, 0.97f, 0.88f, fade * 0.7f));
            }
        }

        RareSightingBounds = new Rect2(baseX - 96f * scale, centerY - 46f * scale, 196f * scale, 88f * scale);
    }

    private void DrawExpressPass(CanvasItem canvas, Rect2 viewport, float railY, float scale, float t)
    {
        float w = viewport.Size.X;
        float trainW = 260f * scale;
        float trainH = 26f * scale;
        float x = viewport.Position.X + w + 20f * scale - (w + trainW + 60f * scale) * t;
        float y = Mathf.Floor(railY - trainH - 4f * scale);

        Color body = new(0.28f * _nearTint.R, 0.24f * _nearTint.G, 0.34f * _nearTint.B, 0.88f);
        Color brass = new(0.86f * _nearTint.R, 0.68f * _nearTint.G, 0.34f * _nearTint.B, 0.90f);
        Color win = new(1.0f, 0.88f, 0.52f, 0.92f);

        // 3량 특급 실루엣 + 황동 띠 + 밝은 창문 + 전조등
        for (int car = 0; car < 3; car++)
        {
            float cx = Mathf.Floor(x + car * 86f * scale);
            float cw = 80f * scale;
            canvas.DrawRect(new Rect2(cx, y, cw, trainH), body);
            canvas.DrawRect(new Rect2(cx, y + trainH * 0.62f, cw, 2.5f * scale), brass);
            for (int wi = 0; wi < 4; wi++)
                canvas.DrawRect(new Rect2(cx + (10f + wi * 17f) * scale, y + 6f * scale, 10f * scale, 7f * scale), win);
        }

        // 좌측 선두 전조등 빛줄기
        canvas.DrawRect(new Rect2(x - 16f * scale, y + 10f * scale, 16f * scale, 6f * scale), new Color(1.0f, 0.92f, 0.64f, 0.45f));
        RareSightingBounds = new Rect2(x, y, trainW, trainH);
    }
}
