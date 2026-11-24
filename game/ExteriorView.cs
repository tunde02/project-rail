using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 2 외부 주행 뷰 렌더러(docs/PHASE2_TECH.md 5절).
/// 황혼 스팀펑크 팔레트의 불투명 다층 패럴랙스 배경, 석조 아치 고가선, 화면 중앙 편성 열차,
/// 정류장 원거리 접근·감속 정차·가속 출발·통과 연출 및 증기 파티클을 그린다.
/// </summary>
public sealed class ExteriorView
{
    private struct SteamPuff
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Age;
        public float Life;
        public float Size;
    }

    private readonly List<SteamPuff> _puffs = new(40);
    private readonly Random _rng = new(42);

    private double _scroll;
    private float _wheelPhase;
    private float _puffTimer;
    private float _animTime;

    // 감속 정차 · 가속 출발 · 정류장 통과 물리 상태
    private TrainMotionState _prevMotion = TrainMotionState.Running;
    private float _speedFactor = 1.0f;       // 0(정지) ~ 1(정상 속도)
    private float _departBurstTimer;         // 출발 시 진한 증기 분출 시간
    private bool _hasDepartingStation;
    private float _departingStationX;
    private string _departingStationName = "";
    private float _lastStationWidth = 300f;

    public Rect2 TrainBounds { get; private set; }

    public void Update(float dt, TrainSimulation sim, float scale, Vector2 viewportSize)
    {
        _animTime += dt;
        var motion = sim.MotionState;
        bool wasAtStation = _prevMotion is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        bool isAtStation = motion is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;

        // 정류장에서 막 출발한 순간: 정류장을 그 자리에 남겨 두고 가속 출발 연출 시작
        if (wasAtStation && motion == TrainMotionState.Running)
        {
            _hasDepartingStation = true;
            _departingStationName = sim.CurrentStationName;
            _departingStationX = viewportSize.X * 0.5f - _lastStationWidth * 0.5f;
            _speedFactor = 0.0f;
            _departBurstTimer = 1.8f;
        }
        else if (isAtStation)
        {
            _hasDepartingStation = false;
            _speedFactor = Mathf.Max(0f, _speedFactor - dt * 2.5f);
        }

        // 목표 속도 계수: 정차/정지는 0, 도착 직전(0.90~1.0)은 부드럽게 감속, 출발 시 3.2초간 묵직하게 가속
        float targetFactor;
        if (motion != TrainMotionState.Running)
        {
            targetFactor = 0f;
        }
        else if (sim.LegProgressRatio > 0.90)
        {
            float brakeT = (float)((sim.LegProgressRatio - 0.90) / 0.10);
            targetFactor = Mathf.Lerp(1.0f, 0.22f, brakeT);
        }
        else
        {
            targetFactor = 1.0f;
        }

        if (targetFactor > _speedFactor)
            _speedFactor = Mathf.Min(targetFactor, _speedFactor + dt / 3.2f); // 3.2초 부드러운 출발 가속
        else
            _speedFactor = Mathf.Max(targetFactor, _speedFactor - dt * 1.8f);

        float speedPx = (float)(68.0 * sim.CurrentSpeedMultiplier * _speedFactor * scale);
        _scroll += speedPx * dt;
        _wheelPhase += (float)(6.8 * sim.CurrentSpeedMultiplier * _speedFactor) * dt;

        // 출발 뒤 남겨진 정류장이 선로 속도와 똑같이 왼쪽으로 지나가며 화면 밖으로 퇴장
        if (_hasDepartingStation)
        {
            _departingStationX -= speedPx * dt;
            if (_departingStationX + _lastStationWidth < -80f * scale)
                _hasDepartingStation = false;
        }

        if (_departBurstTimer > 0f)
            _departBurstTimer = Mathf.Max(0f, _departBurstTimer - dt);

        // 굴뚝 증기 파티클 업데이트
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

        float spawnInterval = _departBurstTimer > 0f
            ? 0.055f
            : motion switch
            {
                TrainMotionState.Running => Mathf.Clamp(0.20f / (float)Math.Max(0.4, sim.CurrentSpeedMultiplier * _speedFactor), 0.06f, 0.30f),
                TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation => 0.45f,
                _ => 0.85f,
            };

        _puffTimer += dt;
        if (_puffTimer >= spawnInterval && _puffs.Count < 36 && TrainBounds.Size.X > 1f)
        {
            _puffTimer = 0f;
            Vector2 chimney = new(TrainBounds.End.X - 18f * scale, TrainBounds.Position.Y + 4f * scale);
            float boost = _departBurstTimer > 0f ? 1.45f : 1.0f;
            _puffs.Add(new SteamPuff
            {
                Pos = chimney,
                Vel = new Vector2((-14f - (float)_rng.NextDouble() * 14f) * scale, (-22f - (float)_rng.NextDouble() * 14f) * scale * boost),
                Age = 0f,
                Life = (1.3f + (float)_rng.NextDouble() * 0.7f) * boost,
                Size = (3.8f + (float)_rng.NextDouble() * 2.6f) * scale * boost,
            });
        }

        _prevMotion = motion;
    }

    public void Draw(CanvasItem canvas, Rect2 viewport, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        float w = viewport.Size.X;
        float h = viewport.Size.Y;
        float railY = viewport.Position.Y + h - 36f * scale;
        float skyTop = viewport.Position.Y;
        float skyH = Mathf.Max(40f * scale, railY - skyTop);

        // 1. 불투명 황혼 그라데이션 하늘 + 상단 황동 테두리선
        DrawTwilightSky(canvas, viewport.Position.X, skyTop, w, skyH);
        canvas.DrawRect(new Rect2(viewport.Position.X, skyTop, w, Mathf.Max(1.5f, 2f * scale)), new Color(0.75f, 0.58f, 0.30f, 0.90f));

        // 2. 원경 구름 바다 (0.14x 패럴랙스)
        DrawClouds(canvas, viewport.Position.X, skyTop + skyH * 0.24f, w, skyH * 0.56f, _scroll * 0.14f, scale);

        // 3. 원경 스팀펑크 도시/첨탑 실루엣 (0.30x)
        DrawSkyline(canvas, viewport.Position.X, railY - 12f * scale, w, _scroll * 0.30f, scale);

        // 4. 정류장 승강장 (출발 통과 중인 역 & 접근/정차 중인 역 모두 시인성 좋게 표시)
        DrawStations(canvas, viewport, railY, sim, scale);

        // 5. 석조 아치 고가선 & 침목 레일 (1.0x)
        DrawViaduct(canvas, viewport.Position.X, railY, w, viewport.End.Y - railY, _scroll, scale);

        // 6. 증기 파티클
        DrawSteamPuffs(canvas);

        // 7. 화면 정중앙을 달리는 실제 편성 열차
        DrawTrain(canvas, viewport, railY, sim, buffs, now, scale);
    }

    private static void DrawTwilightSky(CanvasItem canvas, float x, float y, float w, float h)
    {
        const int bands = 12;
        Color[] palette =
        {
            new(0.11f, 0.11f, 0.21f, 1.0f),
            new(0.16f, 0.13f, 0.27f, 1.0f),
            new(0.25f, 0.17f, 0.32f, 1.0f),
            new(0.43f, 0.25f, 0.35f, 1.0f),
            new(0.68f, 0.38f, 0.33f, 1.0f),
            new(0.84f, 0.55f, 0.37f, 1.0f),
        };
        float bandH = h / bands;
        for (int i = 0; i < bands; i++)
        {
            float t = (float)i / (bands - 1) * (palette.Length - 1);
            int idx = Mathf.Clamp((int)t, 0, palette.Length - 2);
            Color col = palette[idx].Lerp(palette[idx + 1], t - idx);
            canvas.DrawRect(new Rect2(x, y + i * bandH, w, bandH + 1f), col);
        }
    }

    private static void DrawClouds(CanvasItem canvas, float x, float y, float w, float h, double offset, float scale)
    {
        double spacing = 220.0 * scale;
        long baseTile = (long)Math.Floor(offset / spacing);
        float shift = (float)(offset - baseTile * spacing);
        var cloudMain = new Color(0.92f, 0.72f, 0.54f, 0.30f);
        var cloudShade = new Color(0.30f, 0.20f, 0.34f, 0.32f);

        int count = Mathf.CeilToInt(w / (float)spacing) + 3;
        for (int i = -1; i <= count; i++)
        {
            float cx = x + i * (float)spacing - shift;
            long worldIdx = baseTile + i;
            int seed = (int)(Math.Abs(worldIdx * 73L + 19L) % 10000L);
            float cy = y + (seed % 5) * (h * 0.16f);
            float cw = (70f + ((seed / 5) % 3) * 26f) * scale;
            float ch = (14f + ((seed / 15) % 2) * 6f) * scale;
            canvas.DrawRect(new Rect2(cx, cy + 4f * scale, cw, ch), cloudShade);
            canvas.DrawRect(new Rect2(cx + 8f * scale, cy, cw - 16f * scale, ch), cloudMain);
            canvas.DrawRect(new Rect2(cx + cw * 0.25f, cy - 6f * scale, cw * 0.42f, 8f * scale), cloudMain);
        }
    }

    private static void DrawSkyline(CanvasItem canvas, float x, float baseY, float w, double offset, float scale)
    {
        double tile = 180.0 * scale;
        float shift = (float)(offset - Math.Floor(offset / tile) * tile);
        var sil = new Color(0.16f, 0.13f, 0.23f, 0.72f);
        var lamp = new Color(0.95f, 0.74f, 0.36f, 0.80f);

        for (float sx = x - shift - (float)tile; sx < x + w + (float)tile; sx += (float)tile)
        {
            canvas.DrawRect(new Rect2(sx + 10f * scale, baseY - 34f * scale, 28f * scale, 34f * scale), sil);
            canvas.DrawRect(new Rect2(sx + 18f * scale, baseY - 52f * scale, 8f * scale, 18f * scale), sil);
            canvas.DrawRect(new Rect2(sx + 54f * scale, baseY - 46f * scale, 22f * scale, 46f * scale), sil);
            canvas.DrawRect(new Rect2(sx + 61f * scale, baseY - 62f * scale, 8f * scale, 16f * scale), sil);
            canvas.DrawRect(new Rect2(sx + 63f * scale, baseY - 54f * scale, 4f * scale, 4f * scale), lamp);
            canvas.DrawRect(new Rect2(sx + 104f * scale, baseY - 26f * scale, 46f * scale, 26f * scale), sil);
            canvas.DrawRect(new Rect2(sx + 114f * scale, baseY - 18f * scale, 4f * scale, 5f * scale), lamp);
            canvas.DrawRect(new Rect2(sx + 130f * scale, baseY - 18f * scale, 4f * scale, 5f * scale), lamp);
        }
    }

    private void DrawStations(CanvasItem canvas, Rect2 viewport, float railY, TrainSimulation sim, float scale)
    {
        float sw = 320f * scale;
        _lastStationWidth = sw;
        float centerStationX = viewport.Position.X + viewport.Size.X * 0.5f - sw * 0.5f;

        // 1) 방금 출발해 뒤로 멀어지는 정류장
        if (_hasDepartingStation)
            DrawSingleStation(canvas, _departingStationX, railY, sw, _departingStationName, scale);

        // 2) 정차 중이거나, 구간 60% 이후 미리 오른쪽에서 천천히 다가오는 다음 정류장
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        if (atStation)
        {
            DrawSingleStation(canvas, centerStationX, railY, sw, sim.CurrentStationName, scale);
        }
        else if (sim.LegProgressRatio >= 0.60)
        {
            // SmoothOut 이징으로 진입 초반엔 천천히 멀리서 보이다가 도착 직전 감속에 맞춰 자연스럽게 정차 지점에 정렬
            float t = Mathf.Clamp((float)((sim.LegProgressRatio - 0.60) / 0.40), 0f, 1f);
            float eased = 1f - (1f - t) * (1f - t);
            float approachX = Mathf.Lerp(viewport.End.X + 40f * scale, centerStationX, eased);
            DrawSingleStation(canvas, approachX, railY, sw, sim.NextStationName, scale);
        }
    }

    private static void DrawSingleStation(CanvasItem canvas, float stationX, float railY, float sw, string name, float scale)
    {
        float sh = 82f * scale;
        float topY = railY - sh;

        var iron = new Color(0.20f, 0.18f, 0.24f, 0.96f);
        var roof = new Color(0.32f, 0.24f, 0.28f, 0.98f);
        var platform = new Color(0.26f, 0.21f, 0.26f, 0.96f);
        var brass = new Color(0.78f, 0.60f, 0.30f);
        var glow = new Color(0.98f, 0.78f, 0.38f, 0.92f);
        var halo = new Color(0.98f, 0.74f, 0.30f, 0.22f);

        // 승강장 바닥
        canvas.DrawRect(new Rect2(stationX - 10f * scale, railY - 8f * scale, sw + 20f * scale, 8f * scale), platform);

        // 캐노피 지붕 & 황동 장식
        canvas.DrawRect(new Rect2(stationX, topY, sw, 11f * scale), roof);
        canvas.DrawRect(new Rect2(stationX - 6f * scale, topY + 9f * scale, sw + 12f * scale, 3f * scale), brass);

        // 기둥 4개 + 가스등
        for (int i = 0; i < 4; i++)
        {
            float px = stationX + 20f * scale + i * ((sw - 40f * scale) / 3f);
            canvas.DrawRect(new Rect2(px, topY + 12f * scale, 5f * scale, sh - 20f * scale), iron);
            canvas.DrawCircle(new Vector2(px + 2.5f * scale, topY + 20f * scale), 16f * scale, halo);
            canvas.DrawRect(new Rect2(px - 1f * scale, topY + 17f * scale, 7f * scale, 6f * scale), glow);
        }

        // 역명판
        var sign = new Rect2(stationX + sw * 0.22f, topY - 20f * scale, sw * 0.56f, 20f * scale);
        canvas.DrawRect(sign, new Color(0.14f, 0.12f, 0.18f, 0.98f));
        canvas.DrawRect(sign, brass, filled: false, width: Mathf.Max(1f, 1.5f * scale));
        canvas.DrawString(ThemeDB.FallbackFont, sign.Position + new Vector2(6f * scale, 14f * scale), name,
            HorizontalAlignment.Center, sign.Size.X - 12f * scale, Mathf.RoundToInt(10.5f * scale), new Color(0.96f, 0.90f, 0.76f));
    }

    private static void DrawViaduct(CanvasItem canvas, float x, float railY, float w, float h, double scroll, float scale)
    {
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

    private void DrawSteamPuffs(CanvasItem canvas)
    {
        foreach (var p in _puffs)
        {
            float alpha = Mathf.Clamp(1f - p.Age / p.Life, 0f, 1f) * 0.62f;
            var col = new Color(0.95f, 0.90f, 0.84f, alpha);
            float s = Mathf.Round(p.Size);
            canvas.DrawRect(new Rect2(Mathf.Round(p.Pos.X - s * 0.5f), Mathf.Round(p.Pos.Y - s * 0.5f), s, s), col);
        }
    }

    private void DrawTrain(CanvasItem canvas, Rect2 viewport, float railY, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        float carW = 68f * scale;
        float engineW = 82f * scale;
        float carH = 34f * scale;
        float gap = 6f * scale;
        float wheelR = 6f * scale;

        var cars = new List<(ZoneType Zone, int IndexInZone, TrainCar Car)>(sim.OrderedCars());
        float totalW = 0f;
        for (int i = 0; i < cars.Count; i++)
            totalW += (cars[i].Zone == ZoneType.Engine ? engineW : carW) + (i > 0 ? gap : 0f);

        // 화면 정중앙 배치 (좁은 해상도에서만 우측 경계 보정)
        float startX = viewport.Position.X + (viewport.Size.X - totalW) * 0.5f;
        startX = Mathf.Clamp(startX, viewport.Position.X + 12f * scale, Mathf.Max(viewport.Position.X + 12f * scale, viewport.End.X - totalW - 12f * scale));

        float bob = _speedFactor > 0.05f ? Mathf.Round(Mathf.Sin(_wheelPhase * 2f)) * 0.8f * scale : 0f;
        float baseY = railY - wheelR * 1.4f - carH + bob;
        float cursorX = startX;

        var brass = new Color(0.80f, 0.62f, 0.32f);
        var darkIron = new Color(0.14f, 0.13f, 0.18f);

        for (int i = 0; i < cars.Count; i++)
        {
            var (zone, _, car) = cars[i];
            float w = zone == ZoneType.Engine ? engineW : carW;
            float buffLevel = (float)buffs[EconomyRules.ToKeyGroup(zone)].Level(now);

            if (i > 0)
                canvas.DrawRect(new Rect2(cursorX - gap, baseY + carH - 10f * scale, gap, 4f * scale), darkIron);

            if (zone == ZoneType.Engine)
                DrawLocomotive(canvas, cursorX, baseY, w, carH, wheelR, buffLevel, sim.MotionState, scale, brass, darkIron);
            else
                DrawCarriage(canvas, cursorX, baseY, w, carH, wheelR, zone, car.Level, buffLevel, scale, brass, darkIron);

            cursorX += w + gap;
        }

        TrainBounds = new Rect2(startX - 4f * scale, baseY - 16f * scale, totalW + 8f * scale, carH + wheelR * 2.2f + 16f * scale);
    }

    private void DrawCarriage(CanvasItem canvas, float x, float y, float w, float h, float wheelR,
        ZoneType zone, int level, float buffLevel, float scale, Color brass, Color darkIron)
    {
        (Color body, Color roof, Color winLit) = zone switch
        {
            ZoneType.Workshop => (new Color(0.18f, 0.42f, 0.42f), new Color(0.13f, 0.25f, 0.28f), new Color(0.45f, 0.90f, 0.88f)),
            ZoneType.Inn => (new Color(0.49f, 0.27f, 0.20f), new Color(0.28f, 0.17f, 0.16f), new Color(0.98f, 0.78f, 0.40f)),
            _ => (new Color(0.35f, 0.20f, 0.17f), new Color(0.20f, 0.14f, 0.15f), new Color(0.96f, 0.44f, 0.20f)),
        };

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
            ? 0.08f + 0.08f * Mathf.Sin(_animTime * 4f)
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
