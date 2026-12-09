using System;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 희귀 기상 렌더러. 효과 그림은 pixelfx로 만든 시트(tools/pixelfx/fx/rail/*.js → game/assets/fx/)를 그대로 그리고,
/// 여기서는 어디에·언제 놓을지만 정한다.
/// - 좌표는 railY(레일 기준선) + worldOriginX(cameraShiftX 포함) + refW(기준 폭)에 고정해 뷰 전환 때 튀지 않는다.
/// - 도트 1칸 = FxPx(scale) 화면 픽셀(장면 도트와 같은 2배 정수 배율).
/// - 가랑비: 가로·세로로 이어지는 빗줄기 타일을 레일 위 하늘 전체에 깔고, 레일 위 물보라 띠를 따로 깐다.
/// - 반딧불이: 한 마리 시트(깊이 3종)를 110개체가 각자 경로·위상·잔상으로 레일 근처부터 하늘 높이까지 떠다닌다.
/// - 유성우: 단발 유성 시트 2종을 10초 주기 일정표로 하늘 전체 폭·2단 고도에 띄운다(도시 실루엣 뒤).
/// </summary>
public sealed partial class ExteriorView
{
    private static float FxPx(float scale) => MathF.Max(1f, Mathf.Round(2f * scale));

    /// <summary>창 위 끝이 레일 위 몇 도트인지(Draw마다 갱신). 일반 뷰 약 110, 확대 뷰 330 이상.</summary>
    private float _skyCeilingArt = 400f;

    /// <summary>
    /// 확대 뷰 기준으로 짠 하늘 효과 고도(designLow~designHigh)를 지금 창에 맞춘다.
    /// 천장이 낮은 일반 뷰에서는 [천장+bandLow, 천장+bandHigh] 띠로 비례 압축해 지붕선 위 좁은 하늘에 모두 보이게 하고,
    /// 천장이 높아질수록 원래 고도로 부드럽게 돌아간다(중간 높이 창에서 튀지 않게).
    /// </summary>
    private float FitSkyAlt(float altArt, float designLow, float designHigh, float bandLow, float bandHigh)
    {
        float u = Math.Clamp((altArt - designLow) / (designHigh - designLow), 0f, 1f);
        float squeezed = _skyCeilingArt + bandLow + u * (bandHigh - bandLow);
        float k = Math.Clamp((_skyCeilingArt - 130f) / (designHigh + 20f - 130f), 0f, 1f);
        return squeezed + (altArt - squeezed) * k;
    }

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
            DrawLightRain(canvas, viewport, worldOriginX, railY, scale, intensity);
        else if (weather == WeatherKind.Fireflies)
            DrawFireflies(canvas, viewport, worldOriginX, refW, railY, scale, intensity);
    }

    private void DrawLightRain(CanvasItem canvas, Rect2 viewport, float worldOriginX, float railY, float scale, float intensity)
    {
        float px = FxPx(scale);
        var tile = PixelFxSheet.Get("rain_tile");
        tile?.DrawTiled(canvas, tile.FrameAt(_animTime), worldOriginX, viewport.Position.X, viewport.End.X,
            viewport.Position.Y, railY, px, new Color(1f, 1f, 1f, intensity));

        // 레일 위 물보라·옅은 물안개 띠(효과의 y=0이 레일 윗면)
        var ground = PixelFxSheet.Get("rain_ground");
        if (ground is not null)
        {
            float bottom = railY + (ground.FrameH - ground.Pivot.Y) * px;
            ground.DrawTiled(canvas, ground.FrameAt(_animTime), worldOriginX, viewport.Position.X, viewport.End.X,
                bottom - ground.FrameH * px, bottom, px, new Color(1f, 1f, 1f, intensity));
        }
    }

    private static readonly string[] FireflySheets = { "firefly_far", "firefly_mid", "firefly_near", "firefly_near2" };

    private void DrawFireflies(CanvasItem canvas, Rect2 viewport, float worldOriginX, float refW, float railY, float scale, float intensity)
    {
        // 타일을 이어 깔면 같은 무늬가 512px마다 되풀이되어, 한 마리 시트를 개체마다 다른 경로·위상으로 띄운다.
        const int count = 110;
        float px = FxPx(scale);
        float wArt = MathF.Max(320f * scale, refW) / px;
        for (int i = 0; i < count; i++)
        {
            // 깊이: 먼 것 40, 중간 40, 가까운 것 30. 가까운 것의 1/3은 두 번 깜빡인다.
            int depth = i < 40 ? 0 : (i < 80 ? 1 : 2);
            int sheetIdx = depth == 2 && (i % 3 == 0) ? 3 : depth;
            var sheet = PixelFxSheet.Get(FireflySheets[sheetIdx]);
            if (sheet is null) continue;
            float k = depth == 0 ? 0.55f : (depth == 1 ? 0.8f : 1f);

            // 고도: 55%는 레일~지붕 높이(4~70도트), 25%는 지붕 위 띠(70~130도트), 20%는 확대 뷰 하늘(130~300도트)
            float band = WeatherHash01(71u, (uint)i, 12u);
            float altR = WeatherHash01(71u, (uint)i, 2u);
            float altArt = band < 0.55f ? 4f + altR * 66f : band < 0.80f ? 70f + altR * 60f : 130f + altR * 170f;
            float cx = WeatherHash01(71u, (uint)i, 1u) * wArt;
            float ax = (12f + WeatherHash01(71u, (uint)i, 3u) * 20f) * k;
            float ay = (5f + WeatherHash01(71u, (uint)i, 4u) * 9f) * k;
            float f1 = 0.25f + WeatherHash01(71u, (uint)i, 5u) * 0.35f;
            float f2 = 0.40f + WeatherHash01(71u, (uint)i, 6u) * 0.50f;
            float ph1 = WeatherHash01(71u, (uint)i, 7u) * MathF.Tau;
            float ph2 = WeatherHash01(71u, (uint)i, 8u) * MathF.Tau;
            float timeOffset = WeatherHash01(71u, (uint)i, 9u) * sheet.Duration * 3f;

            Vector2 PosAt(float tt)
            {
                float x = ((cx - tt * 3f * k + ax * MathF.Sin(tt * f1 + ph1)) % wArt + wArt) % wArt;
                float y = altArt + ay * MathF.Sin(tt * f2 + ph2);
                return new Vector2(worldOriginX + MathF.Round(x) * px, railY - MathF.Round(y) * px);
            }

            Vector2 pos = PosAt(_animTime);
            if (pos.X < viewport.Position.X - 32f * px || pos.X > viewport.End.X + 32f * px) continue;
            int frame = sheet.FrameAt(_animTime + timeOffset);
            float a = intensity * (depth == 0 ? 0.85f : 1f);

            // 시트의 가까운 반딧불이는 몸이 등불 오른쪽(오른쪽을 봄)이라 왼쪽으로 갈 때 뒤집는다.
            bool flip = PosAt(_animTime + 0.2f).X < pos.X;

            // 잔상: 같은 프레임을 지나온 자리에 옅게(가까울수록 길게)
            int trail = depth == 0 ? 0 : depth + 1;
            for (int tr = trail; tr >= 1; tr--)
                sheet.Draw(canvas, frame, PosAt(_animTime - tr * 0.09f), px, new Color(1f, 1f, 1f, a * 0.22f * (1f - tr / (trail + 1f))), flip);
            sheet.Draw(canvas, frame, pos, px, new Color(1f, 1f, 1f, a), flip);
        }
    }

    /// <summary>유성우(도시 실루엣 뒤 하늘 층). SkyLayerRenderer의 afterFarRidge 시점에 그린다.</summary>
    private void DrawMeteorShower(CanvasItem canvas, Rect2 viewport, float worldOriginX, float refW, float railY, float scale, float intensity)
    {
        const float cycleD = 10.0f;
        float px = FxPx(scale);
        float w = MathF.Max(320f * scale, refW);
        int cycleIdx = (int)MathF.Floor(_animTime / cycleD);

        // 10초에 10개: (시작 초, 가로 위치 비율, 레일 위 출발 고도[도트], 큰 유성 여부)
        // 확대 뷰에서는 낮은 무리(125~150도트)와 높은 무리로 하늘을 채운다. 일반 뷰는 FitSkyAlt로 모두 지붕선 위 띠에 모은다.
        ReadOnlySpan<(float t0, float xFrac, float altArt, bool big)> meteors =
            stackalloc (float, float, float, bool)[]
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

        var small = PixelFxSheet.Get("meteor_a");
        var big = PixelFxSheet.Get("meteor_b");
        float alpha = MathF.Min(1f, intensity);
        for (int c = -1; c <= 0; c++)
        {
            int ci = cycleIdx + c;
            float local = _animTime - ci * cycleD;
            for (int i = 0; i < meteors.Length; i++)
            {
                var m = meteors[i];
                var sheet = m.big ? big : small;
                if (sheet is null) continue;
                int frame = sheet.FrameAt(local - m.t0);
                if (frame < 0) continue;
                // 주기마다 위치를 조금씩 흔들어 같은 하늘이 되풀이되지 않게 한다.
                float jx = (WeatherHash01((uint)ci, (uint)i, 3u) - 0.5f) * 0.10f;
                float jy = (WeatherHash01((uint)ci, (uint)i, 4u) - 0.5f) * 30f;
                float x = worldOriginX + w * Math.Clamp(m.xFrac + jx, 0.04f, 1.02f);
                // 일반 뷰에서는 10개 모두 창 위 끝 바로 아래~위에서 출발해 지붕선 위 띠를 비스듬히 가로지른다.
                float y = railY - FitSkyAlt(m.altArt + jy, 128f, 300f, -8f, 40f) * px;
                sheet.Draw(canvas, frame, new Vector2(x, y), px, new Color(1f, 1f, 1f, alpha));
            }
        }
    }
}
