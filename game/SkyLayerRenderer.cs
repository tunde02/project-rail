using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Companion;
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
    private BiomeTheme _activeTheme = BiomeTheme.TwilightDefault;

    /// <param name="cameraShiftX">중간 뷰 크롭처럼 일반 뷰 화면 전체를 평행 이동할 오프셋(px). 각 층의 패럴랙스 배율을 곱하지 않고 1:1 적용해야 뷰 전환 시 뒷배경이 어긋나지 않는다.</param>
    /// <param name="afterFarRidge">먼 산등성이 층 바로 뒤(도시 실루엣 앞)에 그릴 것. 도착 예고의 원경 역 실루엣에 쓴다.</param>
    /// <returns>이번 프레임에 낸 그리기 명령 수(콜백이 그린 것은 제외).</returns>
    public int Draw(CanvasItem canvas, float x, float windowTop, float railY, float w, double scroll, float scale,
        float cameraShiftX = 0f, Action<CanvasItem>? afterFarRidge = null, BiomeTheme? theme = null,
        AtmosphereTint? atmosphere = null, double animTime = 0.0)
    {
        var t = theme ?? BiomeTheme.TwilightDefault;
        var atmo = atmosphere ?? AtmosphereTint.NeutralTwilight;
        if (!Mathf.IsEqualApprox(scale, _bakedScale))
            Bake(scale);

        Color skyTint = ToColor(atmo.SkyLayer);
        Color farTint = ToColor(atmo.FarLayer);
        Color midTint = ToColor(atmo.MidLayer);

        int commands = 0;
        int overlap = SkyLayout.RailOverlapArtPixels * _p;

        // 0층: 하늘 도트 배경(BiomeTheme.SkySprite 우선, 없으면 코드 그라데이션 폴백).
        // Morning/Day에서는 저휘도 코드 그라데이션을 ProceduralSkyBlend로 부드럽게 교체/블렌딩하고
        // 위쪽 채우기(SkyTopColor)도 같은 톤으로 맞춰 띠(seam)와 눈부심을 방지한다(교차 검토 #2).
        var skySprite = ArtAssets.LoadWorldSprite(t.SkySprite);
        float procBlend = Mathf.Clamp(atmo.ProceduralSkyBlend, 0f, 1f);
        if (skySprite is not null && procBlend < 0.995f)
        {
            Vector2 ss = skySprite.GetSize();
            float skyH = 440f * scale;
            int skyTileW = Mathf.RoundToInt(Mathf.Max(128f * scale, skyH * (ss.X / MathF.Max(1f, ss.Y))));
            float skyTopY = Mathf.Floor(railY + overlap - skyH);
            if (skyTopY > windowTop)
            {
                Color baseTop = MultiplyRgb(t.SkyTopColor, atmo.SkyTop);
                Color topCol = procBlend > 0.005f ? baseTop.Lerp(ToColor(atmo.SkyGradTop), procBlend) : baseTop;
                canvas.DrawRect(new Rect2(x, windowTop, w, skyTopY - windowTop), topCol);
                commands++;
            }
            double skyScroll = scroll * 0.023 - cameraShiftX;
            int shiftSky = SkyLayout.WrapScroll(skyScroll, skyTileW, _p);
            long firstSkyTile = (long)Math.Floor(skyScroll / skyTileW);
            int skyTiles = ParallaxLayers.TilesNeeded(Mathf.CeilToInt(w), skyTileW);
            for (int i = 0; i < skyTiles; i++)
            {
                float tx = x - shiftSky + i * skyTileW;
                if (tx >= x + w) break;
                bool flip = ((firstSkyTile + i) & 1L) != 0;
                Texture2D tex = flip ? GetFlipped(skySprite) : skySprite;
                canvas.DrawTextureRect(tex, new Rect2(tx, skyTopY, skyTileW, Mathf.Ceil(skyH)), tile: false, modulate: skyTint);
                commands++;
            }
            if (procBlend > 0.005f)
                commands += DrawProceduralSkyBands(canvas, x, windowTop, railY + overlap, w, atmo, procBlend);
        }
        else if (procBlend >= 0.995f)
        {
            commands += DrawProceduralSkyBands(canvas, x, windowTop, railY + overlap, w, atmo, 1f);
        }
        else
        {
            float gradTop = railY + overlap - _gradientH;
            if (gradTop > windowTop)
            {
                canvas.DrawRect(new Rect2(x, windowTop, w, gradTop - windowTop), MultiplyRgb(_skyTopColor, atmo.SkyTop));
                commands++;
            }
            canvas.DrawTextureRect(_gradient!, new Rect2(x, gradTop, w, _gradientH), tile: false, modulate: skyTint);
            commands++;
        }

        if (atmo.StarOpacity > 0.25f)
            commands += DrawNightStars(canvas, x, windowTop, railY, w, scale, atmo.StarOpacity, animTime);

        // 1~5층: 반복 타일. 오프셋은 아트 픽셀 격자로 내리고, 창 위로 완전히 벗어난 층은 그리지 않는다.
        int tiles = ParallaxLayers.TilesNeeded(Mathf.CeilToInt(w), _tileWPx);
        var cloudPool = LoadPcgClouds(t);
        var cloudsFallback = cloudPool is null ? ArtAssets.LoadWorldSprite(t.CloudsFallbackSprite) : null;
        var farHorizonSprite = ArtAssets.LoadWorldSprite(t.FarHorizonSprite) ?? ArtAssets.LoadWorldSprite(t.FarHorizonFallbackSprite);
        var cityPool = LoadPcgCities(t);
        _activeTheme = t;
        foreach (var layer in _layers)
        {
            float bottom = railY + layer.BottomOffsetPx;
            float top = bottom - layer.HeightPx;
            if (layer.Def.Name == "city")
                afterFarRidge?.Invoke(canvas);
            if (bottom <= windowTop) continue;

            double layerScroll = scroll * layer.Def.Factor - cameraShiftX;
            if (layer.Def.Name == "cloud_sea")
            {
                if (cloudPool is not null)
                {
                    commands += DrawPcgClouds(canvas, cloudPool, x, w, railY, layerScroll, scale, farTint);
                    continue;
                }
                if (cloudsFallback is not null)
                {
                    commands += DrawTiledWorldSprite(canvas, cloudsFallback, x, w, railY - 88f * scale, 172f * scale,
                        layerScroll, new Color(farTint.R, farTint.G, farTint.B, 0.90f));
                    continue;
                }
            }
            if (layer.Def.Name == "far_ridge" && farHorizonSprite is not null)
            {
                commands += DrawAlternatingHorizon(canvas, farHorizonSprite, x, w, bottom, 179f * scale,
                    layerScroll, farTint);
                commands += DrawSparseAirships(canvas, x, w, railY, scroll * 0.173 - cameraShiftX, scale, farTint);
                continue;
            }
            if (layer.Def.Name == "city" && cityPool is not null)
            {
                commands += DrawPcgCities(canvas, cityPool, x, w, bottom, 461f * scale,
                    layerScroll, scale, midTint);
                continue;
            }

            int shift = SkyLayout.WrapScroll(layerScroll, _tileWPx, _p);
            for (int i = 0; i < tiles; i++)
            {
                float tx = x - shift + i * _tileWPx;
                if (tx >= x + w) break;
                canvas.DrawTexture(layer.Texture, new Vector2(tx, top), midTint);
                commands++;
            }
        }
        return commands;
    }

    private static Color ToColor(RgbColor c, float a = 1f) => new(c.R, c.G, c.B, a);

    private static Color MultiplyRgb(Color baseCol, RgbColor tint) =>
        new(baseCol.R * tint.R, baseCol.G * tint.G, baseCol.B * tint.B, baseCol.A);

    private int DrawProceduralSkyBands(CanvasItem canvas, float x, float windowTop, float bottomY, float w, AtmosphereTint atmo, float alpha)
    {
        const int bands = 12;
        float totalH = MathF.Max(1f, bottomY - windowTop);
        float bandH = totalH / bands;
        Color topC = ToColor(atmo.SkyGradTop, alpha);
        Color midC = ToColor(atmo.SkyGradMid, alpha);
        Color horC = ToColor(atmo.SkyGradHorizon, alpha);

        for (int i = 0; i < bands; i++)
        {
            float t = (i + 0.5f) / bands;
            Color col = t < 0.55f
                ? topC.Lerp(midC, t / 0.55f)
                : midC.Lerp(horC, (t - 0.55f) / 0.45f);
            float y0 = Mathf.Floor(windowTop + i * bandH);
            float y1 = i == bands - 1 ? Mathf.Ceil(bottomY) : Mathf.Ceil(windowTop + (i + 1) * bandH);
            canvas.DrawRect(new Rect2(x, y0, w, MathF.Max(1f, y1 - y0)), col);
        }
        return bands;
    }

    private int DrawNightStars(CanvasItem canvas, float x, float windowTop, float railY, float w, float scale, float starOpacity, double animTime)
    {
        float skySpan = MathF.Max(24f, (railY - 40f * scale) - windowTop);
        float dotPx = MathF.Max(1f, _p);
        int count = Math.Clamp((int)(w / (38f * scale)), 10, 48);
        int cmds = 0;
        for (int i = 0; i < count; i++)
        {
            uint h = HashSlot(i * 97L + 13L);
            float sx = x + ((h & 0xFFFF) / 65535f) * w;
            float sy = windowTop + 6f * scale + (((h >> 16) & 0xFF) / 255f) * MathF.Min(skySpan, 240f * scale);
            if (sy > railY - 46f * scale) continue;
            float twinkle = 0.55f + 0.45f * (float)Math.Sin(animTime * (1.4f + (h % 5) * 0.35f) + i * 1.7f);
            float a = MathF.Min(0.92f, (starOpacity - 0.2f) * 1.15f * twinkle);
            if (a <= 0.05f) continue;
            Color col = (h % 4 == 0)
                ? new Color(1.0f, 0.94f, 0.78f, a)
                : new Color(0.84f, 0.90f, 1.0f, a);
            canvas.DrawRect(new Rect2(Mathf.Floor(sx), Mathf.Floor(sy), dotPx, dotPx), col);
            cmds++;
        }
        return cmds;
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

    private static Texture2D[]? LoadPcgClouds(BiomeTheme theme)
    {
        var list = new List<Texture2D>(theme.CloudCount);
        for (int i = 0; i < theme.CloudCount; i++)
        {
            var tex = ArtAssets.LoadWorldSprite($"{theme.CloudPrefix}{i}");
            if (tex is not null) list.Add(tex);
        }
        return list.Count > 0 ? list.ToArray() : null;
    }

    private static Texture2D[]? LoadPcgCities(BiomeTheme theme)
    {
        if (theme.CitySprites.Length == 0) return null;
        var primary = ArtAssets.LoadWorldSprite(theme.CitySprites[0]);
        if (primary is null) return null;
        var result = new Texture2D[theme.CitySprites.Length];
        result[0] = primary;
        for (int i = 1; i < theme.CitySprites.Length; i++)
            result[i] = ArtAssets.LoadWorldSprite(theme.CitySprites[i]) ?? result[i - 1];
        return result;
    }

    /// <summary>온전한 AI 도트 구름 6종을 소수 주기(263dp) 월드 슬롯마다 크기·2단 높이·좌우 반전·빈 여백으로 PCG 배치한다.</summary>
    private int DrawPcgClouds(CanvasItem canvas, Texture2D[] pool, float x, float w, float railY, double scrollPx, float scale, Color tint)
    {
        double slotW = Math.Max(140.0, 263.0 * scale);
        long firstSlot = (long)Math.Floor((scrollPx - slotW) / slotW);
        long lastSlot = (long)Math.Ceiling((scrollPx + w + slotW) / slotW);
        int cmds = 0;

        for (long slot = firstSlot; slot <= lastSlot; slot++)
        {
            uint h = HashSlot(slot + 19);
            // 약 20% 슬롯을 비워 하늘 숨통 확보
            if ((h % 10) is 0 or 5) continue;

            int kind = (int)((h >> 4) % (uint)pool.Length);
            bool flip = ((h >> 9) & 1) == 1;
            Texture2D tex = flip ? GetFlipped(pool[kind]) : pool[kind];
            Vector2 sz = tex.GetSize();

            float sizeMul = 0.78f + ((h >> 11) % 38) / 100f; // 0.78 ~ 1.15
            float drawW = (sz.X / 440f) * 188f * scale * sizeMul;
            float drawH = drawW * (sz.Y / MathF.Max(1f, sz.X));

            float jitterX = (((h >> 17) % 100) / 100f - 0.5f) * (float)slotW * 0.44f;
            float drawX = x + (float)(slot * slotW - scrollPx) + jitterX;
            if (drawX + drawW < x - 24f || drawX > x + w + 24f) continue;

            float bandDp = ((h >> 23) & 1) == 0 ? 116f : 196f;
            float jitterY = (((h >> 25) % 100) / 100f - 0.5f) * 42f;
            float drawY = Mathf.Floor(railY - (bandDp + jitterY) * scale - drawH);
            float alpha = ((h >> 23) & 1) == 0 ? 0.90f : 0.78f;

            canvas.DrawTextureRect(tex, new Rect2(Mathf.Floor(drawX), drawY, Mathf.Ceil(drawW), Mathf.Ceil(drawH)),
                tile: false, modulate: new Color(tint.R, tint.G, tint.B, alpha));
            cmds++;
        }
        return cmds;
    }

    /// <summary>원경 산맥·수도교·비행선 타일을 짝/홀 좌우 반전으로 교차해 실효 주기를 2배로 넓힌다.</summary>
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

    private Texture2D[]? LoadSeamBuildings()
    {
        var list = new List<Texture2D>(_activeTheme.SeamCount);
        for (int i = 0; i < _activeTheme.SeamCount; i++)
        {
            var tex = ArtAssets.LoadWorldSprite($"{_activeTheme.SeamPrefix}{i}");
            if (tex is not null) list.Add(tex);
        }
        return list.Count > 0 ? list.ToArray() : null;
    }

    /// <summary>산맥에서 분리된 스팀펑크 비행선들을 소수 주기(1187dp)로 드문드문(화면당 1~2척) 띄운다.</summary>
    private int DrawSparseAirships(CanvasItem canvas, float x, float w, float railY, double scrollPx, float scale, Color tint)
    {
        var s0 = _activeTheme.AirshipSprites.Length > 0 ? ArtAssets.LoadWorldSprite(_activeTheme.AirshipSprites[0]) : null;
        var s1 = _activeTheme.AirshipSprites.Length > 1 ? ArtAssets.LoadWorldSprite(_activeTheme.AirshipSprites[1]) : null;
        if (s0 is null && s1 is null) return 0;

        double slotW = Math.Max(480.0, 1187.0 * scale);
        long firstSlot = (long)Math.Floor((scrollPx - slotW) / slotW);
        long lastSlot = (long)Math.Ceiling((scrollPx + w + slotW) / slotW);
        int cmds = 0;

        for (long slot = firstSlot; slot <= lastSlot; slot++)
        {
            uint h = HashSlot(slot + 313);
            // 약 35% 슬롯은 비워 비행선이 너무 자주 보이지 않게 유지
            if ((h % 10) is 0 or 3 or 7) continue;

            Texture2D baseTex = ((h & 1) == 0 && s0 is not null) ? s0 : (s1 ?? s0!);
            bool flip = ((h >> 4) & 1) == 1;
            Texture2D tex = flip ? GetFlipped(baseTex) : baseTex;
            Vector2 sz = tex.GetSize();

            float drawH = (((h & 1) == 0) ? 36f : 24f) * scale * (0.85f + ((h >> 8) % 25) / 100f);
            float drawW = drawH * (sz.X / MathF.Max(1f, sz.Y));
            float jitterX = (((h >> 14) % 100) / 100f - 0.5f) * (float)slotW * 0.45f;
            float drawX = x + (float)(slot * slotW - scrollPx) + jitterX;
            if (drawX + drawW < x - 20f || drawX > x + w + 20f) continue;

            float altDp = 152f + ((h >> 20) % 68);
            float drawY = Mathf.Floor(railY - altDp * scale - drawH);
            canvas.DrawTextureRect(tex, new Rect2(Mathf.Floor(drawX), drawY, Mathf.Ceil(drawW), Mathf.Ceil(drawH)),
                tile: false, modulate: new Color(tint.R, tint.G, tint.B, 0.92f));
            cmds++;
        }
        return cmds;
    }

    /// <summary>구시가지·주택가·산업 지구 3종 완성 도트 타일을 PCG 조합하고, 타일 경계선 위에 독립 건물(Seam Masking)을 겹쳐 이음새를 완전히 가린다.</summary>
    private int DrawPcgCities(CanvasItem canvas, Texture2D[] pool, float x, float w, float bottomY, float targetTileW, double scrollPx, float scale, Color modulate)
    {
        int tileW = Mathf.RoundToInt(Mathf.Max(160f, targetTileW));
        long firstTile = (long)Math.Floor(scrollPx / tileW);
        int count = ParallaxLayers.TilesNeeded(Mathf.CeilToInt(w), tileW);
        int shift = SkyLayout.WrapScroll(scrollPx, tileW, _p);
        int cmds = 0;

        for (int i = 0; i < count; i++)
        {
            float tx = x - shift + i * tileW;
            if (tx >= x + w) break;
            long ti = firstTile + i;
            uint h = HashSlot(ti + 109);
            // 시계탑/천문대 구시가지(0)는 4타일당 1회, 나머지는 주택가(1)와 산업 지구(2) 교차
            int pick = ((ti % 4 + 4) % 4 == 1) ? 0 : (1 + (int)((ti + (h & 1)) & 1));
            bool flip = ((h >> 5) & 1) == 1;
            Texture2D tex = flip ? GetFlipped(pool[pick]) : pool[pick];
            Vector2 sz = tex.GetSize();
            float drawH = tileW * (sz.Y / MathF.Max(1f, sz.X));
            float drawTop = Mathf.Floor(bottomY - drawH);
            canvas.DrawTextureRect(tex, new Rect2(tx, drawTop, tileW, Mathf.Ceil(drawH)), tile: false, modulate: modulate);
            cmds++;
        }

        // Seam Masking: 타일 경계선(tx) 바로 위에 사방이 온전한 독립 스팀펑크 건물 4종 중 1채를 앞줄에 겹쳐 반쪽 지붕 절단선을 완전히 숨긴다.
        var seamPool = LoadSeamBuildings();
        if (seamPool is not null)
        {
            for (int i = 0; i <= count; i++)
            {
                float seamX = x - shift + i * tileW;
                if (seamX < x - 140f * scale || seamX > x + w + 140f * scale) continue;
                long ti = firstTile + i;
                uint h = HashSlot(ti + 521);
                int pick = (int)(h % (uint)seamPool.Length);
                bool flip = ((h >> 6) & 1) == 1;
                Texture2D bTex = flip ? GetFlipped(seamPool[pick]) : seamPool[pick];
                Vector2 bsz = bTex.GetSize();
                // 뒤 타일 좌우 끝 반쪽 지붕(최대 ~165dp)보다 넉넉히 높고 넓게 덮어 절단선 노출을 완전히 차단한다.
                float bH = (166f + ((h >> 10) % 22)) * scale; // 166~187dp
                float bW = bH * (bsz.X / MathF.Max(1f, bsz.Y));
                float bx = Mathf.Floor(seamX - bW * 0.5f);
                float by = Mathf.Floor(bottomY - bH);
                canvas.DrawTextureRect(bTex, new Rect2(bx, by, Mathf.Ceil(bW), Mathf.Ceil(bH)), tile: false, modulate: modulate);
                cmds++;
            }
        }
        return cmds;
    }

    private int DrawTiledWorldSprite(CanvasItem canvas, Texture2D sprite, float x, float w, float bottomY, float drawH, double scrollPx, Color modulate)
    {
        Vector2 sz = sprite.GetSize();
        int tileW = Mathf.RoundToInt(Mathf.Max(64f, drawH * (sz.X / MathF.Max(1f, sz.Y))));
        int shift = SkyLayout.WrapScroll(scrollPx, tileW, _p);
        int count = ParallaxLayers.TilesNeeded(Mathf.CeilToInt(w), tileW);
        float drawTop = Mathf.Floor(bottomY - drawH);
        int cmds = 0;
        for (int i = 0; i < count; i++)
        {
            float tx = x - shift + i * tileW;
            if (tx >= x + w) break;
            canvas.DrawTextureRect(sprite, new Rect2(tx, drawTop, tileW, Mathf.Ceil(drawH)), tile: false, modulate: modulate);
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
