using System;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 희귀 기상 연출 렌더러(COMPANION_CONTENT_TECH.md 2.1절, 교차 검토 #12).
/// - 빗줄기는 사전 할당 버퍼로 DrawMultiline 단 1회 호출.
/// - 반딧불이·유성우는 픽셀 격자에 맞춰 최소 드로우콜로 렌더링하며 Clear/최소화 시 0 draw calls.
/// </summary>
public sealed partial class ExteriorView
{
    private const int RainDropCount = 56;
    private readonly Vector2[] _rainSegments = new Vector2[RainDropCount * 2];

    private void DrawForegroundWeather(
        CanvasItem canvas,
        Rect2 viewport,
        float visibleTopY,
        float railY,
        float scale,
        WeatherKind weather,
        float intensity)
    {
        if (weather == WeatherKind.LightRain)
            DrawLightRain(canvas, viewport, visibleTopY, scale, intensity);
        else if (weather == WeatherKind.Fireflies)
            DrawFireflies(canvas, viewport, visibleTopY, railY, scale, intensity);
    }

    private void DrawLightRain(CanvasItem canvas, Rect2 viewport, float visibleTopY, float scale, float intensity)
    {
        float x0 = viewport.Position.X;
        float w = MathF.Max(1f, viewport.Size.X);
        float yTop = visibleTopY;
        float spanH = MathF.Max(40f, viewport.End.Y - yTop);
        float dropLen = 14f * scale;
        float slantX = -4.5f * scale;
        float fallSpeed = 340f * scale;

        for (int i = 0; i < RainDropCount; i++)
        {
            uint h = (uint)(i * 2654435761u ^ 0x9E3779B9u);
            float seedX = ((h & 0xFFFF) / 65535f) * w;
            float seedY = (((h >> 16) & 0xFFFF) / 65535f) * spanH;
            float speedMul = 0.85f + ((h >> 8) % 30) / 100f;

            float ry = yTop + ((seedY + _animTime * fallSpeed * speedMul) % (spanH + dropLen)) - dropLen;
            float rx = x0 + ((seedX - _animTime * 95f * scale * speedMul) % w + w) % w;

            float sx = Mathf.Floor(rx);
            float sy = Mathf.Floor(ry);
            _rainSegments[i * 2] = new Vector2(sx, sy);
            _rainSegments[i * 2 + 1] = new Vector2(Mathf.Floor(sx + slantX), Mathf.Floor(sy + dropLen));
        }

        Color rainCol = new(0.76f, 0.86f, 0.98f, 0.34f * intensity);
        canvas.DrawMultiline(_rainSegments, rainCol, MathF.Max(1f, 1.2f * scale));
    }

    private void DrawFireflies(CanvasItem canvas, Rect2 viewport, float visibleTopY, float railY, float scale, float intensity)
    {
        const int count = 18;
        float x0 = viewport.Position.X;
        float w = MathF.Max(1f, viewport.Size.X);
        float bandTop = MathF.Max(visibleTopY + 8f * scale, railY - 120f * scale);
        float bandH = MathF.Max(24f * scale, (railY + 8f * scale) - bandTop);
        float px = MathF.Max(2f, Mathf.Round(2.5f * scale));

        for (int i = 0; i < count; i++)
        {
            uint h = (uint)(i * 73856093u ^ 0x5BD1E995u);
            float baseX = ((h & 0xFFFF) / 65535f) * w;
            float baseY = (((h >> 16) & 0xFF) / 255f) * bandH;
            float phase = (h % 628) / 100f;

            float fx = x0 + ((baseX - _animTime * 12f * scale + MathF.Sin(_animTime * 0.9f + phase) * 18f * scale) % w + w) % w;
            float fy = bandTop + baseY + MathF.Cos(_animTime * 1.3f + phase) * 10f * scale;
            float pulse = 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(_animTime * 2.1f + phase * 1.7f), 2f);
            float a = intensity * pulse;
            if (a <= 0.08f) continue;

            float sx = Mathf.Floor(fx);
            float sy = Mathf.Floor(fy);
            canvas.DrawRect(new Rect2(sx - px * 0.5f, sy - px * 0.5f, px * 2f, px * 2f), new Color(0.95f, 0.92f, 0.45f, 0.22f * a));
            canvas.DrawRect(new Rect2(sx, sy, px, px), new Color(1.0f, 0.96f, 0.62f, 0.92f * a));
        }
    }

    private void DrawMeteorShower(CanvasItem canvas, Rect2 viewport, float visibleTopY, float railY, float scale, float intensity)
    {
        float skyH = MathF.Max(24f, (railY - 40f * scale) - visibleTopY);
        float w = MathF.Max(1f, viewport.Size.X);

        for (int lane = 0; lane < 2; lane++)
        {
            float period = lane == 0 ? 3.8f : 5.3f;
            float cycle = (_animTime + lane * 1.9f) % period;
            if (cycle > 0.72f) continue;

            int seq = (int)((_animTime + lane * 1.9f) / period);
            uint h = (uint)(seq * 2246822519u ^ (uint)(lane * 3266489917u));
            float startX = viewport.Position.X + w * (0.28f + ((h & 0xFF) / 255f) * 0.66f);
            float startY = visibleTopY + 8f * scale + (((h >> 8) & 0xFF) / 255f) * MathF.Min(skyH * 0.45f, 90f * scale);

            float t = cycle / 0.72f;
            float dist = 160f * scale;
            float headX = startX - dist * t;
            float headY = startY + dist * 0.42f * t;
            float tailLen = 36f * scale * (1f - 0.4f * t);
            float tailX = headX + tailLen;
            float tailY = headY - tailLen * 0.42f;

            float fade = MathF.Sin(t * MathF.PI) * intensity;
            canvas.DrawLine(
                new Vector2(Mathf.Floor(tailX), Mathf.Floor(tailY)),
                new Vector2(Mathf.Floor(headX), Mathf.Floor(headY)),
                new Color(0.86f, 0.92f, 1.0f, 0.68f * fade),
                MathF.Max(1f, 1.5f * scale));
            float dot = MathF.Max(2f, 2f * scale);
            canvas.DrawRect(new Rect2(Mathf.Floor(headX), Mathf.Floor(headY), dot, dot), new Color(1f, 0.98f, 0.90f, 0.95f * fade));
        }
    }
}
