using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 외부 주행 다층 하늘(docs/VIEW_RENDER_STUDY.md 12절). 하늘 그라데이션 + 5개 패럴랙스 층 = 6층.
/// 각 층은 코드로 도트를 찍어 반복 타일 텍스처로 한 번 굽고(배율이 바뀔 때만 다시), 매 프레임에는
/// 아트 픽셀 격자에 맞춘 정수 위치에 타일을 이어 그리기만 한다. 새 이미지 에셋은 쓰지 않는다.
/// 반복은 Main의 TextureRepeat를 켜지 않고 타일을 여러 장 이어 그려 다른 그림에 영향을 주지 않는다(검토 9번).
/// </summary>
public sealed class SkyLayerRenderer
{
    private sealed class BakedLayer
    {
        public ParallaxLayers.Layer Def;
        public ImageTexture Texture = null!;
        public int HeightPx;
        public int BottomOffsetPx; // 레일 기준선에서 타일 아래 끝까지(아래가 양수)
    }

    /// <summary>아트 픽셀 좌표(아래에서 위로)로 찍는 타일 캔버스. x는 타일 폭으로 감싸 이음새가 없다.</summary>
    private sealed class ArtTile
    {
        public readonly Image Image;
        private readonly int _p, _wArt, _hArt;

        public ArtTile(int wArt, int hArt, int p)
        {
            _p = p; _wArt = wArt; _hArt = hArt;
            Image = Image.CreateEmpty(wArt * p, hArt * p, false, Image.Format.Rgba8);
        }

        public int WidthArt => _wArt;

        public void Fill(int ax, int ay, int aw, int ah, Color c)
        {
            if (aw <= 0 || ah <= 0) return;
            int top = Math.Clamp(_hArt - (ay + ah), 0, _hArt);
            int bottom = Math.Clamp(_hArt - ay, 0, _hArt);
            if (bottom <= top) return;
            ax = ((ax % _wArt) + _wArt) % _wArt;
            aw = Math.Min(aw, _wArt);
            int first = Math.Min(aw, _wArt - ax);
            Image.FillRect(new Rect2I(ax * _p, top * _p, first * _p, (bottom - top) * _p), c);
            if (aw > first)
                Image.FillRect(new Rect2I(0, top * _p, (aw - first) * _p, (bottom - top) * _p), c);
        }
    }

    private readonly List<BakedLayer> _layers = new();
    private readonly List<SkyLayout.SkyBand> _bands = new(64);
    private readonly Dictionary<Texture2D, Texture2D> _flippedCache = new();
    private ImageTexture? _gradient;
    private int _gradientH;
    private Color _skyTopColor;
    private float _bakedScale = -1f;
    private int _p = 1;
    private int _tileWPx;

    /// <param name="afterFarRidge">먼 산등성이 층 바로 뒤(도시 실루엣 앞)에 그릴 것. 도착 예고의 원경 역 실루엣에 쓴다.</param>
    /// <returns>이번 프레임에 낸 그리기 명령 수(콜백이 그린 것은 제외).</returns>
    public int Draw(CanvasItem canvas, float x, float windowTop, float railY, float w, double scroll, float scale,
        Action<CanvasItem>? afterFarRidge = null)
    {
        if (!Mathf.IsEqualApprox(scale, _bakedScale))
            Bake(scale);

        int commands = 0;
        int overlap = SkyLayout.RailOverlapArtPixels * _p;

        // 0층: 하늘 도트 배경(sky_twilight.png 우선, 없으면 코드 그라데이션 폴백). 텍스처보다 창이 높으면 맨 위 밤하늘 색으로 이어 칠한다.
        var skySprite = ArtAssets.LoadWorldSprite("sky_twilight");
        if (skySprite is not null)
        {
            Vector2 ss = skySprite.GetSize();
            float skyH = 440f * scale;
            int skyTileW = Mathf.RoundToInt(Mathf.Max(128f * scale, skyH * (ss.X / MathF.Max(1f, ss.Y))));
            float skyTopY = Mathf.Floor(railY + overlap - skyH);
            if (skyTopY > windowTop)
            {
                canvas.DrawRect(new Rect2(x, windowTop, w, skyTopY - windowTop), new Color(21f / 255f, 18f / 255f, 32f / 255f, 1f));
                commands++;
            }
            int shiftSky = SkyLayout.WrapScroll(scroll * 0.02, skyTileW, _p);
            int skyTiles = ParallaxLayers.TilesNeeded(Mathf.CeilToInt(w), skyTileW);
            for (int i = 0; i < skyTiles; i++)
            {
                float tx = x - shiftSky + i * skyTileW;
                if (tx >= x + w) break;
                canvas.DrawTextureRect(skySprite, new Rect2(tx, skyTopY, skyTileW, Mathf.Ceil(skyH)), tile: false);
                commands++;
            }
        }
        else
        {
            float gradTop = railY + overlap - _gradientH;
            if (gradTop > windowTop)
            {
                canvas.DrawRect(new Rect2(x, windowTop, w, gradTop - windowTop), _skyTopColor);
                commands++;
            }
            canvas.DrawTextureRect(_gradient!, new Rect2(x, gradTop, w, _gradientH), tile: false);
            commands++;
        }

        // 1~5층: 반복 타일. 오프셋은 아트 픽셀 격자로 내리고, 창 위로 완전히 벗어난 층은 그리지 않는다.
        int tiles = ParallaxLayers.TilesNeeded(Mathf.CeilToInt(w), _tileWPx);
        var cloudParts = LoadCloudParts();
        var farHorizonSprite = ArtAssets.LoadWorldSprite("far_city_twilight");
        var cityVariants = LoadCityVariants();
        foreach (var layer in _layers)
        {
            float bottom = railY + layer.BottomOffsetPx;
            float top = bottom - layer.HeightPx;
            if (layer.Def.Name == "city")
                afterFarRidge?.Invoke(canvas);
            if (bottom <= windowTop) continue;

            if (layer.Def.Name == "cloud_sea" && cloudParts is not null)
            {
                commands += DrawScatteredClouds(canvas, cloudParts, x, w, railY, scroll * layer.Def.Factor, scale);
                continue;
            }
            if (layer.Def.Name == "far_ridge" && farHorizonSprite is not null)
            {
                commands += DrawAlternatingHorizon(canvas, farHorizonSprite, x, w, bottom, 190f * scale,
                    scroll * layer.Def.Factor, Colors.White);
                continue;
            }
            if (layer.Def.Name == "city" && cityVariants is not null)
            {
                commands += DrawVariedCity(canvas, cityVariants, x, w, bottom, 114f * scale,
                    scroll * layer.Def.Factor, Colors.White);
                continue;
            }

            int shift = SkyLayout.WrapScroll(scroll * layer.Def.Factor, _tileWPx, _p);
            for (int i = 0; i < tiles; i++)
            {
                float tx = x - shift + i * _tileWPx;
                if (tx >= x + w) break;
                canvas.DrawTexture(layer.Texture, new Vector2(tx, top));
                commands++;
            }
        }
        return commands;
    }

    private static Texture2D[]? LoadCloudParts()
    {
        var c0 = ArtAssets.LoadWorldSprite("cloud_twilight_0");
        var c1 = ArtAssets.LoadWorldSprite("cloud_twilight_1");
        var c2 = ArtAssets.LoadWorldSprite("cloud_twilight_2");
        var c3 = ArtAssets.LoadWorldSprite("cloud_twilight_3");
        return (c0 is not null && c1 is not null && c2 is not null && c3 is not null)
            ? new[] { c0, c1, c2, c3 }
            : null;
    }

    private static Texture2D[]? LoadCityVariants()
    {
        var a = ArtAssets.LoadWorldSprite("city_cluster_a");
        var b = ArtAssets.LoadWorldSprite("city_cluster_b");
        var c = ArtAssets.LoadWorldSprite("city_cluster_c");
        if (a is not null && b is not null && c is not null)
            return new[] { a, b, c };
        var fallback = ArtAssets.LoadWorldSprite("city_twilight");
        return fallback is not null ? new[] { fallback } : null;
    }

    private static uint HashSlot(long index)
    {
        unchecked
        {
            uint h = (uint)(index * 73856093L ^ 0x5BD1E995L);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            return h;
        }
    }

    private Texture2D GetFlipped(Texture2D src)
    {
        if (_flippedCache.TryGetValue(src, out var cached))
            return cached;
        using var img = src.GetImage();
        if (img is null) return src;
        img.FlipX();
        var flipped = ImageTexture.CreateFromImage(img);
        _flippedCache[src] = flipped;
        return flipped;
    }

    /// <summary>독립 도트 구름 4종을 월드 슬롯마다 크기·높이·좌우 반전·간격을 달리해 비반복 배치한다.</summary>
    private int DrawScatteredClouds(CanvasItem canvas, Texture2D[] parts, float x, float w, float railY, double scrollPx, float scale)
    {
        double slotW = Math.Max(140.0, 275.0 * scale);
        long firstSlot = (long)Math.Floor((scrollPx - slotW) / slotW);
        long lastSlot = (long)Math.Ceiling((scrollPx + w + slotW) / slotW);
        int cmds = 0;

        for (long slot = firstSlot; slot <= lastSlot; slot++)
        {
            uint h = HashSlot(slot + 17);
            // 약 22% 슬롯은 비워 구름 사이 하늘 여백 확보
            if ((h % 9) == 0 || (h % 9) == 4) continue;

            int kind = (int)((h >> 4) % (uint)parts.Length);
            bool flip = ((h >> 8) & 1) == 1;
            float sizeMul = 0.72f + ((h >> 10) % 45) / 100f; // 0.72 ~ 1.16
            float baseH = (kind == 1 ? 30f : 66f) * scale * sizeMul;
            Texture2D tex = flip ? GetFlipped(parts[kind]) : parts[kind];
            Vector2 sz = tex.GetSize();
            float drawW = baseH * (sz.X / MathF.Max(1f, sz.Y));

            float jitterX = (((h >> 16) % 100) / 100f - 0.5f) * (float)slotW * 0.48f;
            float drawX = x + (float)(slot * slotW - scrollPx) + jitterX;
            if (drawX + drawW < x - 20f || drawX > x + w + 20f) continue;

            // 높이를 2단(낮은 노을 구름 / 높은 하늘 구름)으로 자연스럽게 분산
            float bandDp = ((h >> 22) & 1) == 0 ? 112f : 192f;
            float jitterY = (((h >> 24) % 100) / 100f - 0.5f) * 44f;
            float drawY = Mathf.Floor(railY - (bandDp + jitterY) * scale - baseH);
            float alpha = ((h >> 22) & 1) == 0 ? 0.88f : 0.76f;

            canvas.DrawTextureRect(tex, new Rect2(Mathf.Floor(drawX), drawY, Mathf.Ceil(drawW), Mathf.Ceil(baseH)),
                tile: false, modulate: new Color(1f, 1f, 1f, alpha));
            cmds++;
        }
        return cmds;
    }

    /// <summary>원경 산맥·비행선 타일을 짝/홀 좌우 반전으로 교차해 실효 주기를 2배로 넓힌다.</summary>
    private int DrawAlternatingHorizon(CanvasItem canvas, Texture2D sprite, float x, float w, float bottomY, float drawH, double scrollPx, Color modulate)
    {
        Vector2 sz = sprite.GetSize();
        int tileW = Mathf.RoundToInt(Mathf.Max(128f, drawH * (sz.X / MathF.Max(1f, sz.Y))));
        long firstTile = (long)Math.Floor(scrollPx / tileW);
        int count = ParallaxLayers.TilesNeeded(Mathf.CeilToInt(w), tileW);
        int shift = SkyLayout.WrapScroll(scrollPx, tileW, _p);
        float drawTop = Mathf.Floor(bottomY - drawH);
        int cmds = 0;

        for (int i = 0; i < count; i++)
        {
            float tx = x - shift + i * tileW;
            if (tx >= x + w) break;
            bool flip = ((firstTile + i) & 1L) != 0;
            Texture2D tex = flip ? GetFlipped(sprite) : sprite;
            canvas.DrawTextureRect(tex, new Rect2(tx, drawTop, tileW, Mathf.Ceil(drawH)), tile: false, modulate: modulate);
            cmds++;
        }
        return cmds;
    }

    /// <summary>독립 도시 클러스터 3종을 넓은 간격과 빈 황혼 산맥 여백을 두고 드문드문 배치해 밀도·반복감을 해소한다.</summary>
    private int DrawVariedCity(CanvasItem canvas, Texture2D[] variants, float x, float w, float bottomY, float drawH, double scrollPx, Color modulate)
    {
        // 클러스터 사이에 넓은 빈 공간(탁 트인 황혼 산맥·하늘)을 두어 벽지처럼 빽빽한 반복을 없앤다.
        double slotW = Math.Max(220.0, drawH * 3.15);
        long firstSlot = (long)Math.Floor((scrollPx - slotW) / slotW);
        long lastSlot = (long)Math.Ceiling((scrollPx + w + slotW) / slotW);
        int cmds = 0;

        for (long slot = firstSlot; slot <= lastSlot; slot++)
        {
            uint h = HashSlot(slot + 101);
            // 약 45% 슬롯은 비워 탁 트인 황혼 산맥과 비행선 풍경을 드러낸다.
            if ((h % 11) is 0 or 2 or 5 or 7 or 9) continue;

            // 시계탑/천문대 클러스터(variants[0])는 드물게, 나머지는 마을/공장 클러스터 배치
            int pick = variants.Length >= 3
                ? (((slot % 5 + 5) % 5 == 1) ? 0 : (1 + (int)((h >> 3) % 2)))
                : 0;
            bool flip = ((h >> 6) & 1) == 1;
            Texture2D tex = flip ? GetFlipped(variants[pick]) : variants[pick];

            float sizeMul = 0.88f + ((h >> 10) % 24) / 100f; // 0.88 ~ 1.11
            float hPx = drawH * sizeMul;
            Vector2 sz = tex.GetSize();
            float wPx = hPx * (sz.X / MathF.Max(1f, sz.Y));

            float jitterX = (((h >> 16) % 100) / 100f - 0.5f) * (float)slotW * 0.25f;
            float drawX = x + (float)(slot * slotW - scrollPx) + jitterX;
            if (drawX + wPx < x - 20f || drawX > x + w + 20f) continue;

            float drawTop = Mathf.Floor(bottomY - hPx);
            canvas.DrawTextureRect(tex, new Rect2(Mathf.Floor(drawX), drawTop, Mathf.Ceil(wPx), Mathf.Ceil(hPx)), tile: false, modulate: modulate);
            cmds++;
        }
        return cmds;
    }

    private int A(double dp, float scale) => Math.Max(1, (int)Math.Round(dp * scale / _p, MidpointRounding.AwayFromZero));

    private void Bake(float scale)
    {
        _bakedScale = scale;
        _p = SkyLayout.ArtPixel(scale);
        int overlapArt = SkyLayout.RailOverlapArtPixels;

        // 0층: 1px 폭 세로 그라데이션(레일 위 600dp + 레일 아래 겹침)
        int skyPx = SkyLayout.DpToSnappedPx(600, scale);
        _gradientH = skyPx + overlapArt * _p;
        var grad = Image.CreateEmpty(1, _gradientH, false, Image.Format.Rgba8);
        SkyLayout.ComputeBands(skyPx, 0, scale, _bands);
        foreach (var b in _bands)
            grad.FillRect(new Rect2I(0, b.Top, 1, b.Bottom - b.Top), ToColor(b.Color));
        if (_bands.Count > 0)
            grad.FillRect(new Rect2I(0, skyPx, 1, _gradientH - skyPx), ToColor(_bands[0].Color));
        _gradient = ImageTexture.CreateFromImage(grad);
        _skyTopColor = ToColor(SkyLayout.ColorAtDistanceDp(10_000));

        int wArt = A(ParallaxLayers.TileDp, scale);
        _tileWPx = wArt * _p;
        _layers.Clear();
        for (int li = 0; li < ParallaxLayers.All.Length; li++)
        {
            var def = ParallaxLayers.All[li];
            bool ground = def.BottomDp <= 0;
            int bottomArt = ground ? 0 : A(def.BottomDp, scale);
            int baseArt = ground ? overlapArt : 0;
            int hArt = A(def.TopDp, scale) - bottomArt + baseArt;
            var tile = new ArtTile(wArt, hArt, _p);
            // dp(레일 위 거리) → 타일 안 아트 y
            int Y(double dp) => A(dp, scale) - bottomArt + baseArt;
            int S(double dp) => A(dp, scale);
            var rng = new Random(1009 + li * 7919); // 실행마다 같은 풍경(문자열 해시는 실행마다 달라 쓰지 않는다)

            switch (def.Name)
            {
                case "stars_wisps": PaintStarsAndWisps(tile, rng, Y, S); break;
                case "cloud_sea": PaintCloudSea(tile, rng, Y, S); break;
                case "far_ridge": PaintFarRidge(tile, Y, S, baseArt); break;
                case "city": PaintCity(tile, rng, Y, S, baseArt); break;
                case "near_mist_birds": PaintMistAndBirds(tile, rng, Y, S, baseArt); break;
            }

            _layers.Add(new BakedLayer
            {
                Def = def,
                Texture = ImageTexture.CreateFromImage(tile.Image),
                HeightPx = hArt * _p,
                BottomOffsetPx = (baseArt - bottomArt) * _p,
            });
        }
    }

    private static Color ToColor(SkyLayout.Rgb c) => new(c.R, c.G, c.B, 1f);

    // 1층(0.05배, 레일 위 250~600dp): 가려져도 손해가 적은 별과 엷은 높은 구름.
    private static void PaintStarsAndWisps(ArtTile t, Random rng, Func<double, int> y, Func<double, int> s)
    {
        int w = t.WidthArt;
        for (int i = 0; i < 7; i++)
        {
            int x = rng.Next(w);
            double dp = 300 + rng.NextDouble() * 140;
            int len = s(60 + rng.NextDouble() * 140);
            t.Fill(x, y(dp), len, 1, new Color(0.62f, 0.46f, 0.60f, 0.20f));
            t.Fill(x + len / 4, y(dp) + 1, len / 2, 1, new Color(0.70f, 0.52f, 0.64f, 0.16f));
        }
        int stars = w / 9;
        for (int i = 0; i < stars; i++)
        {
            int x = rng.Next(w);
            // 위로 갈수록(어두운 하늘) 촘촘하게
            double dp = 600 - Math.Pow(rng.NextDouble(), 1.8) * 330;
            float a = 0.35f + (float)rng.NextDouble() * 0.5f;
            var c = new Color(1f, 0.93f, 0.78f, a);
            int yy = y(dp);
            t.Fill(x, yy, 1, 1, c);
            if (rng.Next(14) == 0)
            {
                var dim = new Color(1f, 0.93f, 0.78f, a * 0.45f);
                t.Fill(x - 1, yy, 1, 1, dim);
                t.Fill(x + 1, yy, 1, 1, dim);
                t.Fill(x, yy - 1, 1, 1, dim);
                t.Fill(x, yy + 1, 1, 1, dim);
            }
        }
    }

    // 2층(0.14배, 110~300dp): 노을빛 구름 바다.
    private static void PaintCloudSea(ArtTile t, Random rng, Func<double, int> y, Func<double, int> s)
    {
        var shade = new Color(0.30f, 0.20f, 0.34f, 0.34f);
        var body = new Color(0.92f, 0.70f, 0.54f, 0.30f);
        var rim = new Color(0.98f, 0.84f, 0.64f, 0.38f);
        int w = t.WidthArt;
        int count = 9;
        for (int i = 0; i < count; i++)
        {
            int x = (int)((i + rng.NextDouble() * 0.6) * w / count);
            double baseDp = 125 + rng.NextDouble() * 120;
            int cw = s(70 + rng.NextDouble() * 90);
            int ch = s(12 + rng.NextDouble() * 10);
            int by = y(baseDp);
            t.Fill(x, by - s(4), cw, ch, shade);
            t.Fill(x + s(8), by, cw - 2 * s(8), ch, body);
            int bumpW = Math.Max(2, cw * 2 / 5);
            int bumpX = x + cw / 4 + rng.Next(Math.Max(1, cw / 5));
            t.Fill(bumpX, by + ch, bumpW, s(7), body);
            t.Fill(bumpX + 1, by + ch + s(7) - 1, bumpW - 2, 1, rim);
            t.Fill(x + s(8) + 1, by + ch - 1, cw - 2 * s(8) - 2, 1, rim);
        }
    }

    // 3층(0.22배, 0~150dp): 먼 산등성이(계단식 실루엣)와 작은 비행선. 주기 함수라 타일 이음새가 맞는다.
    private static void PaintFarRidge(ArtTile t, Func<double, int> y, Func<double, int> s, int baseArt)
    {
        var ridge = new Color(0.25f, 0.17f, 0.30f, 0.80f);
        var ridgeRim = new Color(0.42f, 0.28f, 0.37f, 0.80f);
        int w = t.WidthArt;
        int step = Math.Max(1, s(10));
        for (int x = 0; x < w; x += step)
        {
            double u = (double)x / w * Math.PI * 2;
            double dp = 52 + 26 * Math.Sin(2 * u) + 16 * Math.Sin(5 * u + 1.3) + 7 * Math.Sin(11 * u + 0.4);
            int top = y(Math.Max(8, dp));
            t.Fill(x, 0, step, top, ridge);
            t.Fill(x, top - 1, step, 1, ridgeRim);
        }

        // 비행선(레일 위 약 118~136dp)
        var hull = new Color(0.15f, 0.11f, 0.19f, 0.92f);
        var lamp = new Color(0.95f, 0.74f, 0.36f, 0.90f);
        int ax = w * 3 / 5;
        int ay = y(122);
        int len = s(34), hh = s(9);
        t.Fill(ax + len / 6, ay, len - len / 3, hh, hull);
        t.Fill(ax, ay + hh / 4, len, hh - hh / 2, hull);
        t.Fill(ax + len / 3, ay - s(4), len / 3, s(3), hull);
        t.Fill(ax + len / 2, ay - s(3), 1, 1, lamp);
        t.Fill(ax - s(3), ay + hh / 3, s(3), Math.Max(1, hh / 3), hull);
    }

    // 4층(0.30배, 0~80dp): 스팀펑크 도시·첨탑 실루엣(이전 원경을 180dp 묶음 6개로 옮김, 높이를 조금씩 다르게).
    private static void PaintCity(ArtTile t, Random rng, Func<double, int> y, Func<double, int> s, int baseArt)
    {
        var sil = new Color(0.16f, 0.13f, 0.23f, 0.78f);
        var lamp = new Color(0.95f, 0.74f, 0.36f, 0.82f);
        int repeats = (int)Math.Round(ParallaxLayers.TileDp / ParallaxLayers.SkylineRepeatDp);
        for (int r = 0; r < repeats; r++)
        {
            int sx = s(r * ParallaxLayers.SkylineRepeatDp);
            double j = rng.NextDouble() * 10 - 5;
            void Rect(double x0, double w0, double topDp, double botDp, Color c) =>
                t.Fill(sx + s(x0), botDp <= 0 ? 0 : y(botDp), s(w0), y(topDp) - (botDp <= 0 ? 0 : y(botDp)), c);
            Rect(10, 28, 46 + j, 0, sil);
            Rect(18, 8, 64 + j, 46 + j, sil);
            Rect(54, 22, 58 - j, 0, sil);
            Rect(61, 8, 74 - j, 58 - j, sil);
            Rect(63, 4, 66 - j, 62 - j, lamp);
            Rect(104, 46, 38 + j * 0.5, 0, sil);
            Rect(114, 4, 30, 25, lamp);
            Rect(130, 4, 30, 25, lamp);
            if (rng.Next(2) == 0)
            {
                Rect(156, 14, 30, 0, sil);
                Rect(161, 3, 40, 30, sil); // 굴뚝
            }
        }
    }

    // 5층(0.6배, 0~112dp): 레일 가까운 안개 띠와 새 떼.
    private static void PaintMistAndBirds(ArtTile t, Random rng, Func<double, int> y, Func<double, int> s, int baseArt)
    {
        int w = t.WidthArt;
        int step = Math.Max(1, s(14));
        for (int x = 0; x < w; x += step)
        {
            double u = (double)x / w * Math.PI * 2;
            double dp = 14 + 7 * Math.Sin(3 * u) + 4 * Math.Sin(8 * u + 2.1);
            t.Fill(x, 0, step, y(dp), new Color(0.66f, 0.50f, 0.62f, 0.14f));
            double hi = dp + 6 + 4 * Math.Sin(6 * u + 0.7);
            t.Fill(x, y(dp), step, Math.Max(1, y(hi) - y(dp)), new Color(0.74f, 0.58f, 0.66f, 0.08f));
        }

        // 새 떼(레일 위 75~104dp): V자 5칸 도트
        var bird = new Color(0.13f, 0.10f, 0.17f, 0.85f);
        int fx = w / 4 + rng.Next(w / 2);
        for (int i = 0; i < 6; i++)
        {
            int bx = fx + i * s(11) + rng.Next(Math.Max(1, s(6)));
            int by = y(78 + (i % 3) * 8 + rng.NextDouble() * 6);
            t.Fill(bx - 2, by + 2, 1, 1, bird);
            t.Fill(bx - 1, by + 1, 1, 1, bird);
            t.Fill(bx, by, 1, 1, bird);
            t.Fill(bx + 1, by + 1, 1, 1, bird);
            t.Fill(bx + 2, by + 2, 1, 1, bird);
        }
    }
}
