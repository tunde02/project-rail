using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

public sealed partial class ExteriorView
{
    private struct SteamPuff
    {
             public Vector2 Pos;
        public Vector2 Vel;
        public float Age;
        public float Life;
        public float Size;
    }

    private const float StationWidthDp = 320.0f;
    private const float SilhouetteWidthDp = 260.0f;

    private readonly List<SteamPuff> _puffs = new(40);
    private readonly SkyLayerRenderer _sky = new();
    private readonly List<(ZoneType Zone, int VisualIndex, ZoneState State)> _orderedCarsScratch = new();
    private readonly List<(Rect2 Rect, ZoneType Zone, int VisualIndex)> _carHitboxes = new();
    private readonly Random _rng = new(42);

     public (ZoneType Zone, int VisualIndex)? HoveredCar { get; set; }

    public (ZoneType Zone, int VisualIndex, Rect2 Rect)? HitTestCar(Vector2 canvasPos)
    {
        for (int i = _carHitboxes.Count - 1; i >= 0; i--)
        {
            var h = _carHitboxes[i];
            if (h.Rect.HasPoint(canvasPos))
                return (h.Zone, h.VisualIndex, h.Rect);
        }
        return null;
    }

    private double _completedWorldScrollDp;
    private double _lastLegLengthDp;
    private double _scroll;
    private float _wheelPhase;
    private float _puffTimer;
    private double _animTime;

    private bool _initialized;
    private int _lastTotalStops;
    private TrainMotionState _prevMotion = TrainMotionState.Running;
    private float _departBurstTimer;

    private TrackProjection.Snapshot _snapshot;

    public Rect2 TrainBounds { get; private set; }

     public float LastSpeedPx { get; private set; }

     private float _railY;

    private float _referenceWidth;
    private Vector2 _chimneyPos;
    private bool _hasChimneyPos;

     public int BackgroundCommandCount { get; private set; }

        public void SnapToCurrentState(TrainSimulation sim, float scale, Vector2 viewportSize, float referenceWidth = 0f)
    {
        _initialized = true;
        _lastTotalStops = sim.TotalStops;
        _prevMotion = sim.MotionState;
        _departBurstTimer = 0f;
        _referenceWidth = referenceWidth > 1f ? referenceWidth : viewportSize.X;
        _snapshot = TrackProjection.Project(
            sim.DistanceProgress, sim.CurrentLegDistance, scale, _referenceWidth, StationWidthDp, SilhouetteWidthDp);
        _lastLegLengthDp = _snapshot.LegLengthDp;
        _scroll = (_completedWorldScrollDp + _snapshot.EasedTravelDp) * scale;
        _wheelPhase = (float)(_scroll / Math.Max(1.0, 10.0 * scale));
    }

    public void Update(float dt, TrainSimulation sim, float scale, Vector2 viewportSize, double speedScale = 1.0, float referenceWidth = 0f)
    {
        _animTime += dt;
        float profileWidth = referenceWidth > 1f ? referenceWidth : viewportSize.X;
        _referenceWidth = profileWidth;

        if (!_initialized)
            SnapToCurrentState(sim, scale, viewportSize, profileWidth);

        var motion = sim.MotionState;
        bool wasAtStation = _prevMotion is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        int deltaStops = sim.TotalStops - _lastTotalStops;

        if (deltaStops == 1)
        {
                     _completedWorldScrollDp += _lastLegLengthDp;
        }
        else if (deltaStops > 1 || deltaStops < 0)
        {
                     _completedWorldScrollDp = Math.Max(0.0, sim.TotalStops) * TrackProjection.DpPerDistanceUnit;
            _departBurstTimer = 0f;
        }

        if (wasAtStation && motion == TrainMotionState.Running)
            _departBurstTimer = 1.8f;

             _snapshot = TrackProjection.Project(
            sim.DistanceProgress, sim.CurrentLegDistance, scale, profileWidth, StationWidthDp, SilhouetteWidthDp);
        _lastLegLengthDp = _snapshot.LegLengthDp;

        bool running = motion == TrainMotionState.Running;
        float speedPx = (float)TrackProjection.VisualSpeedPx(
            sim.CurrentSpeedMultiplier, speedScale, _snapshot.SpeedFactor, scale, running);

        _scroll = (_completedWorldScrollDp + _snapshot.EasedTravelDp) * scale;
        LastSpeedPx = speedPx;
        _wheelPhase = (float)(_scroll / Math.Max(1.0, 10.0 * scale));

        if (_departBurstTimer > 0f)
            _departBurstTimer = Mathf.Max(0f, _departBurstTimer - dt);

             for (int i = _puffs.Count - 1; i >= 0; i--)
        {
            var p = _puffs[i];
            p.Age += dt;
            if (p.Age >= p.Life)
            {
                _puffs.RemoveAt(i);
                continue;
            }
            p.Pos += p.Vel * dt;
            p.Vel.X -= (speedPx * 0.48f + 10f * scale) * dt;
            p.Size += 7.5f * scale * dt;
            _puffs[i] = p;
        }

        float puffSpeedRatio = (float)Math.Clamp(_snapshot.SpeedFactor, 0.25, 1.5);
        float spawnInterval = _departBurstTimer > 0f
            ? 0.16f
            : motion switch
            {
                TrainMotionState.Running => Mathf.Clamp(0.48f / (float)Math.Max(0.4, sim.CurrentSpeedMultiplier * puffSpeedRatio), 0.24f, 0.65f),
                TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation => 1.05f,
                _ => 1.80f,
            };

        _puffTimer += dt;
        if (_puffTimer >= spawnInterval && _puffs.Count < 36 && (_hasChimneyPos || TrainBounds.Size.X > 1f))
        {
            _puffTimer = 0f;
                     Vector2 chimney = _hasChimneyPos
                ? _chimneyPos
                : new Vector2(TrainBounds.End.X - 46f * scale, TrainBounds.Position.Y + 2f * scale - _railY);
            float boost = _departBurstTimer > 0f ? 1.45f : 1.0f;
            _puffs.Add(new SteamPuff
            {
                Pos = chimney,
                Vel = new Vector2((-14f - (float)_rng.NextDouble() * 14f) * scale, (-22f - (float)_rng.NextDouble() * 14f) * scale * boost),
                Age = 0f,
                Life = (1.3f + (float)_rng.NextDouble() * 0.7f) * boost,
                Size = (3.8f + (float)_rng.NextDouble() * 2.6f) * scale * boost,
            });
            TrySpawnChimneyEmber(chimney, scale, running);
        }

        UpdateDynamicEffects(dt, sim, scale, speedPx, running);

        _prevMotion = motion;
        _lastTotalStops = sim.TotalStops;
    }

     public void ClearSteamPuffs()
    {
        _puffs.Clear();
        ClearDynamicEffects();
        TrainBounds = new Rect2();
        _hasChimneyPos = false;
    }

    private BiomeTheme _theme = BiomeTheme.TwilightDefault;
    private Color _nearTint = Colors.White;

    public void Draw(
        CanvasItem canvas,
        Rect2 viewport,
        TrainSimulation sim,
        BuffSet buffs,
        double now,
        float scale,
        bool focusLocomotive = false,
        BiomeTheme? theme = null,
        float? visibleTopY = null,
        AtmosphereTint? atmosphere = null,
        WeatherKind weather = WeatherKind.Clear,
        float weatherIntensity = 0f,
        PostcardDefinition? rareSighting = null,
        double rareSightingProgress = 0.0)
    {
        _theme = theme ?? BiomeTheme.TwilightDefault;
        var atmo = atmosphere ?? AtmosphereTint.NeutralTwilight;
        _nearTint = new Color(atmo.NearLayer.R, atmo.NearLayer.G, atmo.NearLayer.B, 1f);
        BackgroundCommandCount = 0;
        float w = viewport.Size.X;
        float h = viewport.Size.Y;
                  int railLocal = SkyLayout.RailBaselineY(Mathf.RoundToInt(h), scale);
        float railY = viewport.Position.Y + railLocal;
        _railY = railY;
        float skyTop = viewport.Position.Y;

                       float refW = _referenceWidth > 1f ? _referenceWidth : w;
        float totalTrainW = ComputeTrainTotalWidth(sim, scale);
        float worldTrainStartX = ComputeWorldTrainStartX(totalTrainW, refW, scale);
        float cameraShiftX = focusLocomotive
            ? (viewport.Position.X + w * 0.84f) - (viewport.Position.X + worldTrainStartX + totalTrainW)
            : 0f;

                                 float worldOriginX = viewport.Position.X + cameraShiftX;
        var fxViewport = new FxViewport(viewport.Position.X, skyTop, viewport.End.X, viewport.End.Y, worldOriginX, refW,
            railY, visibleTopY ?? skyTop, scale, RareFxMath.FxPx(scale));
        CollectRareFx(fxViewport, weather, weatherIntensity, rareSighting, rareSightingProgress);
        _ridgeCtx = (viewport, cameraShiftX, railY, sim, scale);
        BackgroundCommandCount += _sky.Draw(canvas, viewport.Position.X, skyTop, railY, w, _scroll, scale,
            cameraShiftX: cameraShiftX,
            afterFarRidge: _afterFarRidge ??= DrawAfterFarRidge,
            theme: _theme,
            atmosphere: atmo,
            animTime: _animTime);
        DrawSkyRareFx(canvas, FxLayer.SkyFront);
        float borderTop = visibleTopY ?? skyTop;
        canvas.DrawRect(new Rect2(viewport.Position.X, borderTop, w, Mathf.Max(1.5f, 2f * scale)), new Color(0.75f, 0.58f, 0.30f, 0.90f));

             DrawForegroundSighting(canvas);

             DrawStations(canvas, viewport, railY, sim, scale, cameraShiftX);

             DrawViaduct(canvas, viewport.Position.X, railY, w, viewport.End.Y - railY, _scroll - cameraShiftX, scale, _theme);

             DrawSteamPuffs(canvas, railY);

             DrawTrain(canvas, viewport.Position.X + worldTrainStartX + cameraShiftX, totalTrainW, railY, sim, buffs, now, scale, visibleTopY ?? skyTop);

             DrawDynamicParticles(canvas, railY);

             DrawForegroundWeather(canvas);
    }

    private static float GetCarRenderWidth(ZoneType zone, bool hasSprites, float scale)
    {
        if (!hasSprites)
            return (zone == ZoneType.Engine ? 82f : 68f) * scale;

        float targetH = (zone == ZoneType.Engine ? 86f : 68f) * scale;
        Texture2D? sprite = ArtAssets.LoadTrainCar(zone);
        if (sprite is not null)
        {
            Vector2 texSize = sprite.GetSize();
            if (texSize.Y > 0f)
                return targetH * (texSize.X / texSize.Y);
        }
        return (zone == ZoneType.Engine ? 150f : 132f) * scale;
    }

    private float ComputeTrainTotalWidth(TrainSimulation sim, float scale)
    {
        bool hasSprites = ArtAssets.LoadTrainCar(ZoneType.Engine) is not null;
        float gap = (hasSprites ? 1f : 6f) * scale;

        float totalW = 0f;
        int idx = 0;
        foreach (var entry in sim.OrderedCars())
        {
            totalW += GetCarRenderWidth(entry.Zone, hasSprites, scale) + (idx > 0 ? gap : 0f);
            idx++;
        }
        return totalW;
    }

    private static float ComputeWorldTrainStartX(float totalW, float refW, float scale)
    {
        float centered = (refW - totalW) * 0.5f;
        return Mathf.Clamp(centered, 12f * scale, Mathf.Max(12f * scale, refW - totalW - 12f * scale));
    }

    private void DrawStations(CanvasItem canvas, Rect2 viewport, float railY, TrainSimulation sim, float scale, float cameraShiftX)
    {
        float sw = StationWidthDp * scale;
        float ox = viewport.Position.X + cameraShiftX;
        float viewLeft = viewport.Position.X;
        float viewRight = viewport.End.X;
        float stationMargin = 140f * scale;
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;

                       float prevX = ox + (float)_snapshot.PrevStationX;
        float nextX = ox + (float)_snapshot.NextStationX;

             DrawTrackProps(canvas, prevX, railY, sim.CurrentStationName, viewLeft, viewRight, scale, stopped: atStation, _theme);
        if (!atStation)
            DrawTrackProps(canvas, nextX, railY, sim.NextStationName, viewLeft, viewRight, scale, stopped: false, _theme);

             if (prevX + sw + stationMargin >= viewLeft && prevX - stationMargin <= viewRight)
            DrawSingleStation(canvas, prevX, railY, sw, sim.CurrentStationName, scale, _theme);

             if (!atStation && nextX + sw + stationMargin >= viewLeft && nextX - stationMargin <= viewRight)
            DrawSingleStation(canvas, nextX, railY, sw, sim.NextStationName, scale, _theme);
    }

    private static float S(float dp, float scale) => SkyLayout.DpToSnappedPx(dp, scale);

    private void DrawTrackProps(
        CanvasItem canvas, float stationX, float railY, string stationName,
        float viewLeft, float viewRight, float scale, bool stopped, BiomeTheme theme)
    {
        float cullPad = 160f * scale;
        foreach (var prop in TrackProjection.StationProps)
        {
            float x = Mathf.Floor(stationX - (float)(prop.OffsetDp * scale));
            if (x > viewRight + cullPad || x < viewLeft - cullPad) continue;
            switch (prop.Kind)
            {
                case TrackProjection.PropKind.DistanceSign: DrawDistanceSign(canvas, x, railY, stationName, scale); break;
                case TrackProjection.PropKind.OuterSignal: DrawSignal(canvas, x, railY, scale, 64f, new Color(1f, 0.78f, 0.25f), theme); break;
                case TrackProjection.PropKind.HomeSignal:
                    DrawSignal(canvas, x, railY, scale, 76f, stopped ? new Color(0.95f, 0.25f, 0.20f) : new Color(0.40f, 0.95f, 0.55f), theme);
                    break;
                case TrackProjection.PropKind.LampPost: DrawLampPost(canvas, x, railY, scale, theme); break;
                case TrackProjection.PropKind.PlatformFence: DrawFence(canvas, x - S(40, scale), railY, scale, theme); break;
            }
        }
    }

    private static readonly Color PreviewIron = new(0.17f, 0.14f, 0.20f, 1f);
    private static readonly Color PreviewBrass = new(0.80f, 0.62f, 0.32f, 1f);

    private static void DrawDistanceSign(CanvasItem canvas, float x, float railY, string stationName, float scale)
    {
        float pw = S(78, scale), ph = S(18, scale), postH = S(30, scale);
        canvas.DrawRect(new Rect2(x + pw * 0.5f - S(2, scale), railY - postH, S(4, scale), postH), PreviewIron);
        var plate = new Rect2(x, railY - postH - ph, pw, ph);
        canvas.DrawRect(plate, new Color(0.13f, 0.11f, 0.17f, 0.97f));
        canvas.DrawRect(plate, PreviewBrass, filled: false, width: Mathf.Max(1f, S(1, scale)));
             float a = S(3, scale);
        for (int i = 0; i < 3; i++)
            canvas.DrawRect(new Rect2(plate.End.X - S(10, scale) + i * a, plate.Position.Y + ph * 0.5f - a * (2 - i) * 0.5f - a * 0.5f, a, a * (3 - i)), PreviewBrass);
        canvas.DrawString(ArtAssets.LoadUiFont(), new Vector2(plate.Position.X + S(4, scale), plate.Position.Y + ph - S(5, scale)),
            stationName, HorizontalAlignment.Left, pw - S(16, scale), Mathf.Max(8, Mathf.RoundToInt(9f * scale)), new Color(0.95f, 0.88f, 0.70f));
    }

    private void DrawSignal(CanvasItem canvas, float x, float railY, float scale, float heightDp, Color lamp, BiomeTheme theme)
    {
        var tex = ArtAssets.LoadWorldSprite(theme.PropSignalSprite);
        if (tex is not null)
        {
            Vector2 ts = tex.GetSize();
            float h = S(heightDp, scale);
            float w = h * (ts.X / MathF.Max(1f, ts.Y));
            var rect = new Rect2(Mathf.Floor(x - w * 0.45f), Mathf.Floor(railY - h), Mathf.Round(w), Mathf.Round(h));
            canvas.DrawTextureRect(tex, rect, tile: false, modulate: _nearTint);
            var lampPos = new Vector2(rect.Position.X + rect.Size.X * 0.64f, rect.Position.Y + rect.Size.Y * 0.125f);
            float lr = Mathf.Max(2.2f, 2.8f * scale);
            canvas.DrawCircle(lampPos, lr * 2.1f, new Color(lamp.R, lamp.G, lamp.B, 0.25f));
            canvas.DrawCircle(lampPos, lr, lamp);
            return;
        }

        float fh = S(heightDp, scale);
        canvas.DrawRect(new Rect2(x, railY - fh, S(4, scale), fh), PreviewIron);
        canvas.DrawRect(new Rect2(x - S(4, scale), railY - S(4, scale), S(12, scale), S(4, scale)), PreviewIron);
        for (float yy = railY - fh + S(26, scale); yy < railY - S(8, scale); yy += S(8, scale))
            canvas.DrawRect(new Rect2(x + S(4, scale), yy, S(4, scale), S(1, scale)), PreviewIron);
        var head = new Rect2(x - S(5, scale), railY - fh - S(2, scale), S(14, scale), S(24, scale));
        canvas.DrawRect(head, new Color(0.10f, 0.09f, 0.13f, 1f));
        canvas.DrawRect(head, PreviewBrass, filled: false, width: Mathf.Max(1f, S(1, scale)));
        var lampRect = new Rect2(head.Position.X + S(4, scale), head.Position.Y + S(4, scale), S(6, scale), S(6, scale));
        canvas.DrawRect(lampRect.Grow(S(3, scale)), new Color(lamp.R, lamp.G, lamp.B, 0.22f));
        canvas.DrawRect(lampRect, lamp);
        canvas.DrawRect(new Rect2(lampRect.Position.X, lampRect.End.Y + S(4, scale), S(6, scale), S(6, scale)), new Color(0.22f, 0.20f, 0.24f));
    }

    private void DrawLampPost(CanvasItem canvas, float x, float railY, float scale, BiomeTheme theme)
    {
        var tex = ArtAssets.LoadWorldSprite(theme.PropLampSprite);
        if (tex is not null)
        {
            Vector2 ts = tex.GetSize();
            float h = S(62, scale);
            float w = h * (ts.X / MathF.Max(1f, ts.Y));
            var rect = new Rect2(Mathf.Floor(x - w * 0.65f), Mathf.Floor(railY - h), Mathf.Round(w), Mathf.Round(h));
            canvas.DrawCircle(new Vector2(rect.Position.X + rect.Size.X * 0.26f, rect.Position.Y + rect.Size.Y * 0.34f), 11f * scale, new Color(1f, 0.78f, 0.40f, 0.18f));
            canvas.DrawTextureRect(tex, rect, tile: false, modulate: _nearTint);
            return;
        }

        float fh = S(56, scale);
        canvas.DrawRect(new Rect2(x, railY - fh, S(3, scale), fh), PreviewIron);
        canvas.DrawRect(new Rect2(x - S(6, scale), railY - fh, S(14, scale), S(2, scale)), PreviewIron);
        var glow = new Color(1.0f, 0.82f, 0.45f, 1f);
        var lampRect = new Rect2(x - S(7, scale), railY - fh + S(2, scale), S(6, scale), S(6, scale));
        canvas.DrawRect(lampRect.Grow(S(4, scale)), new Color(1f, 0.78f, 0.40f, 0.16f));
        canvas.DrawRect(lampRect, glow);
    }

    private void DrawFence(CanvasItem canvas, float x, float railY, float scale, BiomeTheme theme)
    {
        var tex = ArtAssets.LoadWorldSprite(theme.PropFenceSprite);
        if (tex is not null)
        {
            Vector2 ts = tex.GetSize();
            float fh = S(22, scale);
            float fw = fh * (ts.X / MathF.Max(1f, ts.Y));
            canvas.DrawTextureRect(tex, new Rect2(Mathf.Floor(x), Mathf.Floor(railY - fh), Mathf.Round(fw), Mathf.Round(fh)), tile: false, modulate: _nearTint);
            return;
        }

        float w = S(40, scale), h = S(14, scale);
        for (float px = x; px <= x + w; px += S(8, scale))
            canvas.DrawRect(new Rect2(px, railY - h, S(2, scale), h), PreviewIron);
        canvas.DrawRect(new Rect2(x, railY - h + S(3, scale), w + S(2, scale), S(2, scale)), PreviewBrass);
        canvas.DrawRect(new Rect2(x, railY - S(5, scale), w + S(2, scale), S(2, scale)), PreviewIron);
    }

     private void DrawStationSilhouette(CanvasItem canvas, Rect2 viewport, float cameraShiftX, float railY, TrainSimulation sim, float scale)
    {
        float ox = viewport.Position.X + cameraShiftX;
        float silW = S(SilhouetteWidthDp * 1.18f, scale);
        float viewLeft = viewport.Position.X;
        float viewRight = viewport.End.X;
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;

        float prevX = ox + (float)_snapshot.PrevSilhouetteX;
        if (prevX + silW >= viewLeft && prevX - silW <= viewRight)
            DrawSilhouetteAt(canvas, prevX, railY, scale, 1f, _theme);

        if (!atStation)
        {
            float nextX = ox + (float)_snapshot.NextSilhouetteX;
            if (nextX + silW >= viewLeft && nextX - silW <= viewRight)
                DrawSilhouetteAt(canvas, nextX, railY, scale, 1f, _theme);
        }
    }

    private static void DrawSilhouetteAt(CanvasItem canvas, float x, float railY, float scale, float alpha, BiomeTheme theme)
    {
        if (alpha <= 0.01f) return;
        x = Mathf.Floor(x);
        var silTex = ArtAssets.LoadWorldSprite(theme.StationSilhouetteSprite);
        if (silTex is not null)
        {
            Vector2 ts = silTex.GetSize();
            float w = S(SilhouetteWidthDp * 1.18f, scale);
            float h = w * (ts.Y / MathF.Max(1f, ts.X));
            float drawX = x - (w - S(SilhouetteWidthDp, scale)) * 0.5f;
            float drawY = railY - S(22, scale) - h;
            canvas.DrawTextureRect(silTex, new Rect2(Mathf.Floor(drawX), Mathf.Floor(drawY), Mathf.Round(w), Mathf.Round(h)),
                tile: false, modulate: new Color(1f, 1f, 1f, 0.90f * alpha));
            return;
        }

        var sil = new Color(0.21f, 0.15f, 0.27f, 0.88f * alpha);
        var win = new Color(0.95f, 0.72f, 0.38f, 0.55f * alpha);
        float baseY = railY - S(30, scale);
        float W = S(SilhouetteWidthDp, scale);
        canvas.DrawRect(new Rect2(x, baseY - S(70, scale), W, S(70, scale)), sil);                                       canvas.DrawRect(new Rect2(x + S(10, scale), baseY - S(84, scale), W - S(20, scale), S(14, scale)), sil);         float tx = x + W * 0.5f - S(22, scale);
        canvas.DrawRect(new Rect2(tx, baseY - S(150, scale), S(44, scale), S(70, scale)), sil);                          canvas.DrawRect(new Rect2(tx + S(8, scale), baseY - S(168, scale), S(28, scale), S(18, scale)), sil);            canvas.DrawRect(new Rect2(tx + S(20, scale), baseY - S(182, scale), S(4, scale), S(14, scale)), sil);            canvas.DrawRect(new Rect2(tx + S(14, scale), baseY - S(132, scale), S(16, scale), S(16, scale)), new Color(0.98f, 0.86f, 0.55f, 0.75f * alpha));
        for (int i = 0; i < 6; i++)                                                                                         canvas.DrawRect(new Rect2(x + S(18 + i * 40, scale), baseY - S(52, scale), S(10, scale), S(16, scale)), win);
    }

    private void DrawSingleStation(CanvasItem canvas, float stationX, float railY, float sw, string name, float scale, BiomeTheme theme)
    {
        var stationTex = ArtAssets.LoadWorldSprite(theme.StationSprite);
        if (stationTex is not null)
        {
                              Vector2 texSize = stationTex.GetSize();
            float drawH = 144f * scale;
            float aspectW = drawH * (texSize.X / MathF.Max(1f, texSize.Y));
            float drawW = MathF.Max(aspectW, 380f * scale);
            float drawX = stationX + (sw - drawW) * 0.5f + 38f * scale;
            float drawY = railY - drawH + 8f * scale;
            var destRect = new Rect2(Mathf.Floor(drawX), Mathf.Floor(drawY), Mathf.Floor(drawW), Mathf.Floor(drawH));
            canvas.DrawTextureRect(stationTex, destRect, tile: false, modulate: _nearTint);

                     var font = ArtAssets.LoadUiFont();
            int signFs = UiStyle.FontPx(9.5f, scale);
            Vector2 textSz = font.GetStringSize(name, HorizontalAlignment.Left, -1, signFs);
            float padX = 18f * scale;
            float padY = 6f * scale;
            float signW = MathF.Max(destRect.Size.X * 0.36f, textSz.X + padX * 2f);
            float signH = MathF.Max(26f * scale, textSz.Y + padY * 2f);
            float signOffsetX = Mathf.Floor((destRect.Size.X - signW) * 0.5f);
            float signOffsetY = Mathf.Floor(-(signH - 22f * scale) * 0.5f - 1f * scale);
            var signRect = new Rect2(destRect.Position.X + signOffsetX, destRect.Position.Y + signOffsetY, Mathf.Ceil(signW), Mathf.Ceil(signH));
            canvas.DrawRect(signRect, new Color(0.11f, 0.09f, 0.16f, 0.98f));
            canvas.DrawRect(signRect, new Color(0.80f, 0.62f, 0.32f, 0.96f), filled: false, width: Mathf.Max(1f, 1.5f * scale));
            float textOffsetX = Mathf.Floor((signRect.Size.X - textSz.X) * 0.5f);
            float textOffsetY = Mathf.Floor((signRect.Size.Y + font.GetAscent(signFs) - font.GetDescent(signFs)) * 0.5f);
            canvas.DrawString(font, new Vector2(signRect.Position.X + textOffsetX, signRect.Position.Y + textOffsetY), name,
                HorizontalAlignment.Left, -1, signFs, new Color(0.98f, 0.93f, 0.80f));
            return;
        }

        float sh = 104f * scale;
        float topY = railY - sh;

        var iron = new Color(0.20f, 0.18f, 0.24f, 0.96f);
        var roof = new Color(0.32f, 0.24f, 0.28f, 0.98f);
        var platform = new Color(0.26f, 0.21f, 0.26f, 0.96f);
        var brass = new Color(0.78f, 0.60f, 0.30f);
        var glow = new Color(0.98f, 0.78f, 0.38f, 0.92f);
        var halo = new Color(0.98f, 0.74f, 0.30f, 0.22f);

             canvas.DrawRect(new Rect2(stationX - 10f * scale, railY - 8f * scale, sw + 20f * scale, 8f * scale), platform);

             canvas.DrawRect(new Rect2(stationX, topY, sw, 11f * scale), roof);
        canvas.DrawRect(new Rect2(stationX - 6f * scale, topY + 9f * scale, sw + 12f * scale, 3f * scale), brass);

             for (int i = 0; i < 4; i++)
        {
            float px = stationX + 20f * scale + i * ((sw - 40f * scale) / 3f);
            canvas.DrawRect(new Rect2(px, topY + 12f * scale, 5f * scale, sh - 20f * scale), iron);
            canvas.DrawCircle(new Vector2(px + 2.5f * scale, topY + 20f * scale), 16f * scale, halo);
            canvas.DrawRect(new Rect2(px - 1f * scale, topY + 17f * scale, 7f * scale, 6f * scale), glow);
        }

             var fbFont = ArtAssets.LoadUiFont();
        int fbFs = UiStyle.FontPx(10.5f, scale);
        Vector2 fbTextSz = fbFont.GetStringSize(name, HorizontalAlignment.Left, -1, fbFs);
        float fbW = MathF.Max(sw * 0.56f, fbTextSz.X + 32f * scale);
        float fbH = MathF.Max(26f * scale, fbTextSz.Y + 12f * scale);
        float fbBaseX = Mathf.Floor(stationX);
        float fbBaseTopY = Mathf.Floor(topY);
        var sign = new Rect2(fbBaseX + Mathf.Floor((sw - fbW) * 0.5f), fbBaseTopY - Mathf.Ceil(fbH), Mathf.Ceil(fbW), Mathf.Ceil(fbH));
        canvas.DrawRect(sign, new Color(0.14f, 0.12f, 0.18f, 0.98f));
        canvas.DrawRect(sign, brass, filled: false, width: Mathf.Max(1f, 1.5f * scale));
        float fbTextOffsetX = Mathf.Floor((sign.Size.X - fbTextSz.X) * 0.5f);
        float fbTextOffsetY = Mathf.Floor((sign.Size.Y + fbFont.GetAscent(fbFs) - fbFont.GetDescent(fbFs)) * 0.5f);
        canvas.DrawString(fbFont, new Vector2(sign.Position.X + fbTextOffsetX, sign.Position.Y + fbTextOffsetY), name,
            HorizontalAlignment.Left, -1, fbFs, new Color(0.96f, 0.90f, 0.76f));
    }

    private void DrawViaduct(CanvasItem canvas, float x, float railY, float w, float h, double scroll, float scale, BiomeTheme theme)
    {
        var viaductTex = ArtAssets.LoadWorldSprite(theme.ViaductSprite);
        if (viaductTex is not null)
        {
            Vector2 ts = viaductTex.GetSize();
            float tileH = Mathf.Max(h, 74f * scale);
            double tileW = Math.Max(64.0 * scale, tileH * (ts.X / MathF.Max(1f, ts.Y)));
            float shift = (float)(scroll - Math.Floor(scroll / tileW) * tileW);
            for (float vx = x - shift; vx < x + w + (float)tileW; vx += (float)tileW)
                canvas.DrawTextureRect(viaductTex, new Rect2(Mathf.Floor(vx), Mathf.Floor(railY), Mathf.Ceil((float)tileW), Mathf.Ceil(tileH)), tile: false, modulate: _nearTint);
            return;
        }

        var stoneDark = new Color(0.18f, 0.15f, 0.22f, 1.0f);
        var stoneMid = new Color(0.28f, 0.22f, 0.28f, 1.0f);
        var archVoid = new Color(0.10f, 0.08f, 0.14f, 0.85f);
        var railBrass = new Color(0.72f, 0.56f, 0.30f);
        var sleeper = new Color(0.24f, 0.17f, 0.16f);

        canvas.DrawRect(new Rect2(x, railY, w, 4f * scale), railBrass);
        canvas.DrawRect(new Rect2(x, railY + 4f * scale, w, 7f * scale), stoneMid);
        canvas.DrawRect(new Rect2(x, railY + 11f * scale, w, Mathf.Max(12f * scale, h - 11f * scale)), stoneDark);

        double tieStep = 14.0 * scale;
        float tieShift = (float)(scroll - Math.Floor(scroll / tieStep) * tieStep);
        for (float tx = x - tieShift; tx < x + w; tx += (float)tieStep)
            canvas.DrawRect(new Rect2(tx, railY + 1f * scale, 6f * scale, 3f * scale), sleeper);

        double archSpan = 96.0 * scale;
        float archShift = (float)(scroll - Math.Floor(scroll / archSpan) * archSpan);
        float archH = Mathf.Max(10f * scale, h - 14f * scale);
        for (float ax = x - archShift - (float)archSpan; ax < x + w + (float)archSpan; ax += (float)archSpan)
        {
            canvas.DrawRect(new Rect2(ax + 16f * scale, railY + 14f * scale, (float)archSpan - 32f * scale, archH), archVoid);
            canvas.DrawRect(new Rect2(ax + 24f * scale, railY + 11f * scale, (float)archSpan - 48f * scale, 4f * scale), archVoid);
        }
    }

    private static readonly string[] SteamPuffV2Names =
    {
        "steam_puff_v2_0", "steam_puff_v2_1", "steam_puff_v2_2",
        "steam_puff_v2_3", "steam_puff_v2_4", "steam_puff_v2_5",
    };

    private static readonly string[] SteamPuffV1Names =
    {
        "steam_puff_0", "steam_puff_1", "steam_puff_2", "steam_puff_3",
    };

    private void DrawSteamPuffs(CanvasItem canvas, float railY)
    {
             Texture2D[]? frames = LoadSteamFrames(SteamPuffV2Names) ?? LoadSteamFrames(SteamPuffV1Names);
        bool hasSprites = frames is not null;

        foreach (var p in _puffs)
        {
            float progress = Mathf.Clamp(p.Age / MathF.Max(0.01f, p.Life), 0f, 1f);
            float alpha = Mathf.Clamp(1f - progress * progress, 0f, 1f) * (hasSprites ? 0.84f : 0.62f);
            if (hasSprites)
            {
                int idx = Math.Clamp((int)(progress * frames!.Length), 0, frames.Length - 1);
                float sizeScale = frames.Length >= 6 ? 2.20f : 1.95f;
                float s = Mathf.Round(p.Size * sizeScale);
                var rect = new Rect2(Mathf.Round(p.Pos.X - s * 0.5f), Mathf.Round(railY + p.Pos.Y - s * 0.5f), s, s);
                canvas.DrawTextureRect(frames[idx], rect, tile: false, modulate: new Color(1f, 1f, 1f, alpha));
            }
            else
            {
                var col = new Color(0.95f, 0.90f, 0.84f, alpha);
                float s = Mathf.Round(p.Size);
                canvas.DrawRect(new Rect2(Mathf.Round(p.Pos.X - s * 0.5f), Mathf.Round(railY + p.Pos.Y - s * 0.5f), s, s), col);
            }
        }
    }

    private static Texture2D[]? LoadSteamFrames(string[] names)
    {
        var list = new Texture2D[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            var tex = ArtAssets.LoadWorldSprite(names[i]);
            if (tex is null) return null;
            list[i] = tex;
        }
        return list;
    }

    private void DrawTrain(CanvasItem canvas, float startX, float totalW, float railY, TrainSimulation sim, BuffSet buffs, double now, float scale, float visibleTopY)
    {
        bool hasSprites = ArtAssets.LoadTrainCar(ZoneType.Engine) is not null;
        float carH = (hasSprites ? 68f : 34f) * scale;
        float engineH = (hasSprites ? 86f : 34f) * scale;
        float gap = (hasSprites ? 1f : 6f) * scale;
        float wheelR = 6f * scale;

        _orderedCarsScratch.Clear();
        foreach (var entry in sim.OrderedCars())
            _orderedCarsScratch.Add(entry);
        _carHitboxes.Clear();

             float bob = hasSprites ? 0f : (LastSpeedPx > 1f ? Mathf.Round(Mathf.Sin(_wheelPhase * 2f)) * 0.8f * scale : 0f);
        float baseY = hasSprites ? (railY - carH + 1f * scale + bob) : (railY - wheelR * 1.4f - carH + bob);
        float cursorX = startX;

        var brass = new Color(0.80f, 0.62f, 0.32f);
        var darkIron = new Color(0.14f, 0.13f, 0.18f);
        float prevEndX = 0f;
        Rect2? hoveredRect = null;
        ZoneType hoveredZone = default;

        for (int i = 0; i < _orderedCarsScratch.Count; i++)
        {
            var (zone, visIdx, car) = _orderedCarsScratch[i];
            int idxFromFront = (_orderedCarsScratch.Count - 1) - i;
            float carDip = hasSprites ? ComputeCarJointDip(idxFromFront, scale) : 0f;
            float w = GetCarRenderWidth(zone, hasSprites, scale);
            float buffLevel = (float)buffs[EconomyRules.ToKeyGroup(zone)].Level(now);
            Texture2D? sprite = hasSprites ? ArtAssets.LoadTrainCar(zone) : null;

            if (i > 0)
            {
                if (hasSprites)
                {
                                     float couplerY = railY - 13.5f * scale + bob + carDip * 0.5f;
                    float leftX = prevEndX - 5f * scale;
                    float rightX = cursorX + 5f * scale;
                    float linkW = Mathf.Max(4f * scale, rightX - leftX);
                    float midX = (leftX + rightX) * 0.5f;
                    float sway = ComputeHoseSway(i, scale);

                                     var hoseCol = new Color(0.17f, 0.14f, 0.20f, 1.0f);
                    var sag = new Vector2(midX + sway * 0.45f, couplerY + 5.5f * scale + sway);
                    canvas.DrawLine(new Vector2(leftX + 1f * scale, couplerY + 2f * scale), sag, hoseCol, Mathf.Max(1.2f, 1.5f * scale));
                    canvas.DrawLine(sag, new Vector2(rightX - 1f * scale, couplerY + 2f * scale), hoseCol, Mathf.Max(1.2f, 1.5f * scale));

                                     canvas.DrawRect(new Rect2(leftX, couplerY - 2.2f * scale, linkW, 4.8f * scale), new Color(0.09f, 0.08f, 0.12f, 1.0f));
                    canvas.DrawRect(new Rect2(leftX + 0.8f * scale, couplerY - 1.1f * scale, linkW - 1.6f * scale, 2.5f * scale), new Color(0.42f, 0.38f, 0.42f, 1.0f));
                    canvas.DrawRect(new Rect2(midX - 1.8f * scale, couplerY - 2.4f * scale, 3.6f * scale, 5.2f * scale), new Color(0.09f, 0.08f, 0.12f, 1.0f));
                    canvas.DrawRect(new Rect2(midX - 1.0f * scale, couplerY - 1.6f * scale, 2.0f * scale, 3.6f * scale), brass);
                }
                else
                {
                    float couplerY = baseY + carH - 10f * scale;
                    canvas.DrawRect(new Rect2(cursorX - gap - 1f * scale, couplerY, gap + 2f * scale, 3f * scale), darkIron);
                }
            }

            Rect2 carHitRect;
            if (sprite is not null)
            {
                float targetH = zone == ZoneType.Engine ? engineH : carH;
                float drawY = railY - targetH + 1f * scale + bob + carDip;
                var destRect = new Rect2(Mathf.Round(cursorX), Mathf.Round(drawY), Mathf.Round(w), Mathf.Round(targetH));
                carHitRect = destRect;

                             var look = TrainSkin.Active[zone];
                Color tint = Colors.White.Lerp(look.WindowLit.Lightened(0.45f), buffLevel * 0.14f);
                tint = new Color(tint.R * _nearTint.R, tint.G * _nearTint.G, tint.B * _nearTint.B, tint.A);
                canvas.DrawTextureRect(sprite, destRect, tile: false, modulate: tint);
                DrawCarAmbientGlow(canvas, destRect, zone, buffLevel, scale);
                TrainWheelAnimator.DrawAnimatedWheels(canvas, destRect, zone, _scroll, scale, tint);

                if (zone == ZoneType.Engine)
                {
                                     _chimneyPos = new Vector2(destRect.Position.X + destRect.Size.X * 0.7159f, destRect.Position.Y + 2f * scale - railY);
                    _hasChimneyPos = true;
                    _cylinderPos = new Vector2(destRect.Position.X + destRect.Size.X * 0.78f, -11f * scale);
                    _hasCylinderPos = true;

                    DrawHeadlightBeam(canvas, destRect, sim.MotionState, buffLevel, scale);
                }
                prevEndX = destRect.End.X;
            }
            else if (zone == ZoneType.Engine)
            {
                DrawLocomotive(canvas, cursorX, baseY, w, carH, wheelR, buffLevel, sim.MotionState, scale, brass, darkIron);
                carHitRect = new Rect2(cursorX, baseY - 12f * scale, w, carH + wheelR * 2f + 12f * scale);
                prevEndX = cursorX + w;
            }
            else
            {
                DrawCarriage(canvas, cursorX, baseY, w, carH, wheelR, zone, car.Level, buffLevel, scale, brass, darkIron);
                carHitRect = new Rect2(cursorX, baseY - 4f * scale, w, carH + wheelR * 2f + 4f * scale);
                prevEndX = cursorX + w;
            }

            _carHitboxes.Add((carHitRect, zone, visIdx));
            if (HoveredCar is { } hc && hc.Zone == zone && hc.VisualIndex == visIdx)
            {
                hoveredRect = carHitRect;
                hoveredZone = zone;
            }

            cursorX += w + gap;
        }

        if (hoveredRect is { } hr)
            DrawHoveredCarOutline(canvas, hr, hoveredZone, scale, visibleTopY);

        float topBound = hasSprites ? (railY - engineH + bob) : (baseY - 16f * scale);
        float boundH = hasSprites ? (engineH + 4f * scale) : (carH + wheelR * 2.2f + 16f * scale);
        TrainBounds = new Rect2(startX - 4f * scale, topBound, totalW + 8f * scale, boundH);
    }

    private static void DrawHoveredCarOutline(CanvasItem canvas, Rect2 rect, ZoneType zone, float scale, float visibleTopY)
    {
        var r = rect.Grow(Mathf.Round(2f * scale));
        var bright = UiStyle.BrassBright;
             canvas.DrawRect(r, new Color(bright.R, bright.G, bright.B, 0.12f));
        canvas.DrawRect(r.Grow(Mathf.Max(1f, 2f * scale)), new Color(bright.R, bright.G, bright.B, 0.30f), filled: false, width: Mathf.Max(2f, 2.5f * scale));
        canvas.DrawRect(r, new Color(bright.R, bright.G, bright.B, 0.96f), filled: false, width: Mathf.Max(1.5f, 2f * scale));

             float tick = Mathf.Round(8f * scale);
        float tw = Mathf.Max(2f, 2.5f * scale);
        var tickCol = new Color(1f, 0.95f, 0.78f, 1f);
        canvas.DrawLine(r.Position, r.Position + new Vector2(tick, 0), tickCol, tw);
        canvas.DrawLine(r.Position, r.Position + new Vector2(0, tick), tickCol, tw);
        canvas.DrawLine(new Vector2(r.End.X, r.Position.Y), new Vector2(r.End.X - tick, r.Position.Y), tickCol, tw);
        canvas.DrawLine(new Vector2(r.End.X, r.Position.Y), new Vector2(r.End.X, r.Position.Y + tick), tickCol, tw);
        canvas.DrawLine(new Vector2(r.Position.X, r.End.Y), new Vector2(r.Position.X + tick, r.End.Y), tickCol, tw);
        canvas.DrawLine(new Vector2(r.Position.X, r.End.Y), new Vector2(r.Position.X, r.End.Y - tick), tickCol, tw);
        canvas.DrawLine(r.End, r.End - new Vector2(tick, 0), tickCol, tw);
        canvas.DrawLine(r.End, r.End - new Vector2(0, tick), tickCol, tw);

             var font = ArtAssets.LoadUiFont();
        string label = TrainSkin.Active[zone].Name;
        int fs = UiStyle.FontPx(9f, scale);
        float twText = font.GetStringSize(label, HorizontalAlignment.Left, -1, fs).X;
        float pw = Mathf.Round(twText + 12f * scale);
        float ph = Mathf.Round(19f * scale);
        float px = Mathf.Round(r.GetCenter().X - pw * 0.5f);
        float py = Mathf.Max(visibleTopY + 2f * scale, Mathf.Round(r.Position.Y - ph - 3f * scale));
        var pill = new Rect2(px, py, pw, ph);
        canvas.DrawRect(pill, new Color(0.08f, 0.07f, 0.13f, 0.94f));
        canvas.DrawRect(pill, bright, filled: false, width: Mathf.Max(1f, scale));
        canvas.DrawString(font, pill.Position + new Vector2(6f * scale, 14f * scale), label,
            HorizontalAlignment.Left, pw - 8f * scale, fs, bright);
    }

    private void DrawCarriage(CanvasItem canvas, float x, float y, float w, float h, float wheelR,
        ZoneType zone, int level, float buffLevel, float scale, Color brass, Color darkIron)
    {
        var look = TrainSkin.Active[zone];
        Color body = look.Body;
        Color roof = look.Roof;
        Color winLit = look.WindowLit;

        canvas.DrawRect(new Rect2(x - 2f * scale, y - 4f * scale, w + 4f * scale, 6f * scale), roof);
        canvas.DrawRect(new Rect2(x, y + 2f * scale, w, h - 2f * scale), body);
        canvas.DrawRect(new Rect2(x, y + h - 8f * scale, w, 3f * scale), brass);
        canvas.DrawRect(new Rect2(x, y + 2f * scale, w, h - 2f * scale), darkIron, filled: false, width: Mathf.Max(1f, scale));

        Color glow = winLit.Lerp(Colors.White, buffLevel * 0.35f);
        int winCount = zone == ZoneType.Fuel ? 2 : 3;
        float winW = (w - 16f * scale - (winCount - 1) * 5f * scale) / winCount;
        for (int i = 0; i < winCount; i++)
        {
            float wx = x + 8f * scale + i * (winW + 5f * scale);
            canvas.DrawRect(new Rect2(wx, y + 8f * scale, winW, 12f * scale), glow);
            canvas.DrawRect(new Rect2(wx, y + 8f * scale, winW, 12f * scale), brass, filled: false, width: Mathf.Max(1f, scale));
        }

        DrawWheels(canvas, x + 14f * scale, y + h, w - 28f * scale, wheelR, scale, brass, darkIron);
    }

    private void DrawLocomotive(CanvasItem canvas, float x, float y, float w, float h, float wheelR,
        float buffLevel, TrainMotionState motion, float scale, Color brass, Color darkIron)
    {
        var hull = new Color(0.18f, 0.20f, 0.25f);
        var cab = new Color(0.24f, 0.22f, 0.27f);
        var cabGlow = new Color(0.96f, 0.66f, 0.30f).Lerp(Colors.White, buffLevel * 0.3f);

        float cabW = w * 0.36f;
        canvas.DrawRect(new Rect2(x - 2f * scale, y - 8f * scale, cabW + 4f * scale, 5f * scale), darkIron);
        canvas.DrawRect(new Rect2(x, y - 3f * scale, cabW, h + 3f * scale), cab);
        canvas.DrawRect(new Rect2(x + 6f * scale, y + 3f * scale, cabW - 12f * scale, 13f * scale), cabGlow);
        canvas.DrawRect(new Rect2(x + 6f * scale, y + 3f * scale, cabW - 12f * scale, 13f * scale), brass, filled: false, width: Mathf.Max(1f, scale));

        float bx = x + cabW;
        float bw = w - cabW - 6f * scale;
        canvas.DrawRect(new Rect2(bx, y + 5f * scale, bw, h - 5f * scale), hull);
        canvas.DrawRect(new Rect2(bx + 8f * scale, y + 5f * scale, 3f * scale, h - 5f * scale), brass);
        canvas.DrawRect(new Rect2(bx + 24f * scale, y + 5f * scale, 3f * scale, h - 5f * scale), brass);
        canvas.DrawRect(new Rect2(bx + 11f * scale, y - 2f * scale, 11f * scale, 7f * scale), brass);
        canvas.DrawRect(new Rect2(bx + bw - 13f * scale, y - 11f * scale, 8f * scale, 16f * scale), darkIron);
        canvas.DrawRect(new Rect2(bx + bw - 15f * scale, y - 13f * scale, 12f * scale, 4f * scale), brass);
        canvas.DrawRect(new Rect2(bx + bw, y + h - 10f * scale, 8f * scale, 10f * scale), brass);

        float beamAlpha = motion == TrainMotionState.StalledOutOfFuel
            ? 0.08f + 0.08f * (float)Math.Sin(_animTime * 4f)
            : 0.24f + buffLevel * 0.10f;
        var lampOrigin = new Vector2(bx + bw + 1f * scale, y + 11f * scale);
        canvas.DrawPolygon(
            new[]
            {
                lampOrigin,
                lampOrigin + new Vector2(115f * scale, -14f * scale),
                lampOrigin + new Vector2(115f * scale, 26f * scale),
            },
            new[] { new Color(1.0f, 0.85f, 0.45f, beamAlpha) });
        canvas.DrawRect(new Rect2(lampOrigin.X - 3f * scale, lampOrigin.Y - 3f * scale, 5f * scale, 6f * scale), new Color(1f, 0.92f, 0.65f));

        DrawWheels(canvas, x + 13f * scale, y + h, w - 26f * scale, wheelR, scale, brass, darkIron, threeWheels: true);
    }

    private void DrawWheels(CanvasItem canvas, float startX, float axleY, float span, float r, float scale, Color brass, Color darkIron, bool threeWheels = false)
    {
        int count = threeWheels ? 3 : 2;
        float rodX = Mathf.Cos(_wheelPhase) * r * 0.55f;
        float rodY = Mathf.Sin(_wheelPhase) * r * 0.55f;
        Vector2 firstPin = Vector2.Zero, lastPin = Vector2.Zero;

        for (int i = 0; i < count; i++)
        {
            float cx = startX + (count == 1 ? 0 : span * i / (count - 1));
            var center = new Vector2(cx, axleY + r * 0.45f);
            canvas.DrawCircle(center, r, darkIron);
            canvas.DrawArc(center, r - 1f * scale, 0, Mathf.Tau, 12, brass, Mathf.Max(1f, 1.5f * scale));
            var pin = center + new Vector2(rodX, rodY);
            if (i == 0) firstPin = pin;
            lastPin = pin;
        }
        canvas.DrawLine(firstPin, lastPin, new Color(0.88f, 0.72f, 0.40f), Mathf.Max(1.5f, 2f * scale));
    }
}
