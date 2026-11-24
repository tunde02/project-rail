using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 2 외부 주행 뷰 렌더러(docs/PHASE2_TECH.md 5절).
/// 황혼 스팀펑크 팔레트의 다층 패럴랙스 배경, 석조 아치 고가선, 칸별 차체 색 열차,
/// 증기 파티클, 정류장 진입·정차 연출을 프로시저럴 도트 스타일로 그린다.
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

    private readonly List<SteamPuff> _puffs = new(32);
    private readonly Random _rng = new(42);
    private float _scroll;
    private float _wheelPhase;
    private float _puffTimer;
    private float _animTime;

    public Rect2 TrainBounds { get; private set; }

    public void Update(float dt, TrainSimulation sim, float scale)
    {
        _animTime += dt;
        bool moving = sim.MotionState == TrainMotionState.Running;
        float speedPx = moving ? (float)(62.0 * sim.CurrentSpeedMultiplier * scale) : 0f;

        _scroll += speedPx * dt;
        _wheelPhase += (moving ? (float)(6.5 * sim.CurrentSpeedMultiplier) : 0f) * dt;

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
            p.Vel.X -= (moving ? speedPx * 0.45f : 12f * scale) * dt;
            p.Size += 7f * scale * dt;
            _puffs[i] = p;
        }

        // 증기 생성 빈도: 주행 중이고 속도가 높을수록 활발
        float spawnInterval = sim.MotionState switch
        {
            TrainMotionState.Running => Mathf.Clamp(0.22f / (float)sim.CurrentSpeedMultiplier, 0.07f, 0.22f),
            TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation => 0.48f,
            _ => 0.85f,
        };
        _puffTimer += dt;
        if (_puffTimer >= spawnInterval && _puffs.Count < 28 && TrainBounds.Size.X > 1f)
        {
            _puffTimer = 0f;
            Vector2 chimney = new(TrainBounds.End.X - 18f * scale, TrainBounds.Position.Y + 4f * scale);
            _puffs.Add(new SteamPuff
            {
                Pos = chimney,
                Vel = new Vector2((-16f - (float)_rng.NextDouble() * 14f) * scale, (-20f - (float)_rng.NextDouble() * 12f) * scale),
                Age = 0f,
                Life = 1.4f + (float)_rng.NextDouble() * 0.6f,
                Size = (3.5f + (float)_rng.NextDouble() * 2.5f) * scale,
            });
        }
    }

    public void Draw(CanvasItem canvas, Rect2 viewport, TrainSimulation sim, BuffSet buffs, double now, float scale, bool expandedScenic)
    {
        float w = viewport.Size.X;
        float h = viewport.Size.Y;
        float railY = viewport.Position.Y + h - 36f * scale;
        float skyTop = expandedScenic ? viewport.Position.Y : viewport.Position.Y + Mathf.Max(0f, h - 190f * scale);
        float skyH = Mathf.Max(40f * scale, railY - skyTop);

        // 1. 황혼 그라데이션 하늘(상단은 알파 0으로 데스크탑에 자연스럽게 스며듦)
        DrawTwilightSky(canvas, viewport.Position.X, skyTop, w, skyH, expandedScenic);

        // 2. 원경 구름 바다 (느린 패럴랙스 0.14x)
        DrawClouds(canvas, viewport.Position.X, skyTop + skyH * 0.30f, w, skyH * 0.55f, _scroll * 0.14f, scale);

        // 3. 원경 스팀펑크 도시/첨탑 실루엣 (0.30x)
        DrawSkyline(canvas, viewport.Position.X, railY - 12f * scale, w, _scroll * 0.30f, scale);

        // 4. 정류장 승강장 (도착 임박 또는 정차 중)
        DrawStationIfVisible(canvas, viewport, railY, sim, scale);

        // 5. 석조 아치 고가선 & 침목 레일 (1.0x)
        DrawViaduct(canvas, viewport.Position.X, railY, w, viewport.End.Y - railY, _scroll, scale);

        // 6. 증기 파티클 (열차 뒤쪽 레이어)
        DrawSteamPuffs(canvas);

        // 7. 실제 편성 열차 (꼬리 공방 → 여관 → 연료실 → 선두 기관차)
        DrawTrain(canvas, viewport, railY, sim, buffs, now, scale);
    }

    private static void DrawTwilightSky(CanvasItem canvas, float x, float y, float w, float h, bool fullOpaque)
    {
        const int bands = 10;
        Color[] palette =
        {
            new(0.11f, 0.11f, 0.21f, fullOpaque ? 0.90f : 0.00f),
            new(0.15f, 0.13f, 0.26f, fullOpaque ? 0.92f : 0.25f),
            new(0.24f, 0.17f, 0.31f, fullOpaque ? 0.93f : 0.55f),
            new(0.41f, 0.24f, 0.34f, 0.78f),
            new(0.67f, 0.37f, 0.32f, 0.86f),
            new(0.84f, 0.54f, 0.36f, 0.90f),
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

    private static void DrawClouds(CanvasItem canvas, float x, float y, float w, float h, float offset, float scale)
    {
        float spacing = 220f * scale;
        float shift = offset % spacing;
        var cloudMain = new Color(0.92f, 0.72f, 0.54f, 0.26f);
        var cloudShade = new Color(0.30f, 0.20f, 0.34f, 0.28f);

        for (float cx = x - shift - spacing; cx < x + w + spacing; cx += spacing)
        {
            int seed = Mathf.Abs(Mathf.RoundToInt((cx + shift) / spacing));
            float cy = y + ((seed * 37) % 5) * (h * 0.16f);
            float cw = (70f + (seed % 3) * 26f) * scale;
            float ch = (14f + (seed % 2) * 6f) * scale;
            canvas.DrawRect(new Rect2(cx, cy + 4f * scale, cw, ch), cloudShade);
            canvas.DrawRect(new Rect2(cx + 8f * scale, cy, cw - 16f * scale, ch), cloudMain);
            canvas.DrawRect(new Rect2(cx + cw * 0.25f, cy - 6f * scale, cw * 0.42f, 8f * scale), cloudMain);
        }
    }

    private static void DrawSkyline(CanvasItem canvas, float x, float baseY, float w, float offset, float scale)
    {
        float tile = 180f * scale;
        float shift = offset % tile;
        var sil = new Color(0.16f, 0.13f, 0.23f, 0.65f);
        var lamp = new Color(0.95f, 0.74f, 0.36f, 0.75f);

        for (float sx = x - shift - tile; sx < x + w + tile; sx += tile)
        {
            // 원경 공장·시계탑 실루엣 패턴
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

    private static void DrawStationIfVisible(CanvasItem canvas, Rect2 viewport, float railY, TrainSimulation sim, float scale)
    {
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        float stationX;
        if (atStation)
        {
            stationX = viewport.Position.X + viewport.Size.X * 0.56f;
        }
        else if (sim.LegProgressRatio > 0.85)
        {
            float approach = (float)((sim.LegProgressRatio - 0.85) / 0.15);
            stationX = Mathf.Lerp(viewport.End.X + 80f * scale, viewport.Position.X + viewport.Size.X * 0.56f, approach);
        }
        else
        {
            return;
        }

        float sw = 280f * scale;
        float sh = 76f * scale;
        float topY = railY - sh;

        var iron = new Color(0.20f, 0.18f, 0.24f, 0.94f);
        var roof = new Color(0.32f, 0.24f, 0.28f, 0.96f);
        var brass = new Color(0.78f, 0.60f, 0.30f);
        var glow = new Color(0.98f, 0.78f, 0.38f, 0.88f);
        var halo = new Color(0.98f, 0.74f, 0.30f, 0.18f);

        // 철제 기둥 & 캐노피 지붕
        canvas.DrawRect(new Rect2(stationX, topY, sw, 10f * scale), roof);
        canvas.DrawRect(new Rect2(stationX - 6f * scale, topY + 8f * scale, sw + 12f * scale, 3f * scale), brass);
        for (int i = 0; i < 4; i++)
        {
            float px = stationX + 18f * scale + i * ((sw - 36f * scale) / 3f);
            canvas.DrawRect(new Rect2(px, topY + 11f * scale, 5f * scale, sh - 11f * scale), iron);
            canvas.DrawCircle(new Vector2(px + 2.5f * scale, topY + 19f * scale), 14f * scale, halo);
            canvas.DrawRect(new Rect2(px - 1f * scale, topY + 16f * scale, 7f * scale, 6f * scale), glow);
        }

        // 역명판
        string name = atStation ? sim.CurrentStationName : sim.NextStationName;
        var sign = new Rect2(stationX + sw * 0.24f, topY - 18f * scale, sw * 0.52f, 18f * scale);
        canvas.DrawRect(sign, new Color(0.14f, 0.12f, 0.18f, 0.95f));
        canvas.DrawRect(sign, brass, filled: false, width: Mathf.Max(1f, scale));
        canvas.DrawString(ThemeDB.FallbackFont, sign.Position + new Vector2(6f * scale, 13f * scale), name,
            HorizontalAlignment.Center, sign.Size.X - 12f * scale, Mathf.RoundToInt(10 * scale), new Color(0.96f, 0.90f, 0.76f));
    }

    private static void DrawViaduct(CanvasItem canvas, float x, float railY, float w, float h, float scroll, float scale)
    {
        var stoneDark = new Color(0.18f, 0.15f, 0.22f, 0.95f);
        var stoneMid = new Color(0.28f, 0.22f, 0.28f, 0.95f);
        var archVoid = new Color(0.10f, 0.08f, 0.14f, 0.65f);
        var railBrass = new Color(0.72f, 0.56f, 0.30f);
        var sleeper = new Color(0.24f, 0.17f, 0.16f);

        // 상단 레일 빔
        canvas.DrawRect(new Rect2(x, railY, w, 4f * scale), railBrass);
        canvas.DrawRect(new Rect2(x, railY + 4f * scale, w, 7f * scale), stoneMid);
        canvas.DrawRect(new Rect2(x, railY + 11f * scale, w, Mathf.Max(12f * scale, h - 11f * scale)), stoneDark);

        // 침목 스크롤
        float tieStep = 14f * scale;
        float tieShift = scroll % tieStep;
        for (float tx = x - tieShift; tx < x + w; tx += tieStep)
            canvas.DrawRect(new Rect2(tx, railY + 1f * scale, 6f * scale, 3f * scale), sleeper);

        // 석조 아치 교각 스크롤
        float archSpan = 96f * scale;
        float archShift = scroll % archSpan;
        float archH = Mathf.Max(10f * scale, h - 14f * scale);
        for (float ax = x - archShift - archSpan; ax < x + w + archSpan; ax += archSpan)
        {
            canvas.DrawRect(new Rect2(ax + 16f * scale, railY + 14f * scale, archSpan - 32f * scale, archH), archVoid);
            canvas.DrawRect(new Rect2(ax + 24f * scale, railY + 11f * scale, archSpan - 48f * scale, 4f * scale), archVoid);
        }
    }

    private void DrawSteamPuffs(CanvasItem canvas)
    {
        foreach (var p in _puffs)
        {
            float alpha = Mathf.Clamp(1f - p.Age / p.Life, 0f, 1f) * 0.55f;
            var col = new Color(0.95f, 0.90f, 0.84f, alpha);
            // 도트 느낌을 살려 사각 클러스터로 그린다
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

        // 열차는 우측 중앙 부근을 달리도록 배치(좌측 하단 HUD와 겹치지 않게)
        float preferredRight = Mathf.Max(viewport.Position.X + 470f * scale + totalW, viewport.Position.X + viewport.Size.X * 0.68f);
        float startX = Mathf.Min(preferredRight - totalW, viewport.End.X - 36f * scale - totalW);
        startX = Mathf.Max(viewport.Position.X + 12f * scale, startX);

        float bob = sim.MotionState == TrainMotionState.Running ? Mathf.Round(Mathf.Sin(_wheelPhase * 2f)) * 0.8f * scale : 0f;
        float baseY = railY - wheelR * 1.4f - carH + bob;
        float cursorX = startX;

        var brass = new Color(0.80f, 0.62f, 0.32f);
        var darkIron = new Color(0.14f, 0.13f, 0.18f);

        for (int i = 0; i < cars.Count; i++)
        {
            var (zone, _, car) = cars[i];
            float w = zone == ZoneType.Engine ? engineW : carW;
            float buffLevel = (float)buffs[EconomyRules.ToKeyGroup(zone)].Level(now);

            // 칸 사이 연결기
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
            _ => (new Color(0.35f, 0.20f, 0.17f), new Color(0.20f, 0.14f, 0.15f), new Color(0.96f, 0.44f, 0.20f)), // Fuel
        };

        // 지붕 + 차체 + 황동 허리선
        canvas.DrawRect(new Rect2(x - 2f * scale, y - 4f * scale, w + 4f * scale, 6f * scale), roof);
        canvas.DrawRect(new Rect2(x, y + 2f * scale, w, h - 2f * scale), body);
        canvas.DrawRect(new Rect2(x, y + h - 8f * scale, w, 3f * scale), brass);
        canvas.DrawRect(new Rect2(x, y + 2f * scale, w, h - 2f * scale), darkIron, filled: false, width: Mathf.Max(1f, scale));

        // 창문/화로 빛(버프가 오르면 더 밝게 빛남)
        Color glow = winLit.Lerp(Colors.White, buffLevel * 0.35f);
        int winCount = zone == ZoneType.Fuel ? 2 : 3;
        float winW = (w - 16f * scale - (winCount - 1) * 5f * scale) / winCount;
        for (int i = 0; i < winCount; i++)
        {
            float wx = x + 8f * scale + i * (winW + 5f * scale);
            canvas.DrawRect(new Rect2(wx, y + 8f * scale, winW, 12f * scale), glow);
            canvas.DrawRect(new Rect2(wx, y + 8f * scale, winW, 12f * scale), brass, filled: false, width: Mathf.Max(1f, scale));
        }

        // 하부 대차 & 바퀴 2개
        DrawWheels(canvas, x + 14f * scale, y + h, w - 28f * scale, wheelR, scale, brass, darkIron);
    }

    private void DrawLocomotive(CanvasItem canvas, float x, float y, float w, float h, float wheelR,
        float buffLevel, TrainMotionState motion, float scale, Color brass, Color darkIron)
    {
        var hull = new Color(0.18f, 0.20f, 0.25f);
        var cab = new Color(0.24f, 0.22f, 0.27f);
        var boilerBand = brass;
        var cabGlow = new Color(0.96f, 0.66f, 0.30f).Lerp(Colors.White, buffLevel * 0.3f);

        // 뒤쪽 기관사 캐빈
        float cabW = w * 0.36f;
        canvas.DrawRect(new Rect2(x - 2f * scale, y - 8f * scale, cabW + 4f * scale, 5f * scale), darkIron);
        canvas.DrawRect(new Rect2(x, y - 3f * scale, cabW, h + 3f * scale), cab);
        canvas.DrawRect(new Rect2(x + 6f * scale, y + 3f * scale, cabW - 12f * scale, 13f * scale), cabGlow);
        canvas.DrawRect(new Rect2(x + 6f * scale, y + 3f * scale, cabW - 12f * scale, 13f * scale), brass, filled: false, width: Mathf.Max(1f, scale));

        // 앞쪽 증기 보일러 + 황동 돔 + 굴뚝
        float bx = x + cabW;
        float bw = w - cabW - 6f * scale;
        canvas.DrawRect(new Rect2(bx, y + 5f * scale, bw, h - 5f * scale), hull);
        canvas.DrawRect(new Rect2(bx + 8f * scale, y + 5f * scale, 3f * scale, h - 5f * scale), boilerBand);
        canvas.DrawRect(new Rect2(bx + 24f * scale, y + 5f * scale, 3f * scale, h - 5f * scale), boilerBand);
        // 증기 돔
        canvas.DrawRect(new Rect2(bx + 11f * scale, y - 2f * scale, 11f * scale, 7f * scale), brass);
        // 굴뚝
        canvas.DrawRect(new Rect2(bx + bw - 13f * scale, y - 11f * scale, 8f * scale, 16f * scale), darkIron);
        canvas.DrawRect(new Rect2(bx + bw - 15f * scale, y - 13f * scale, 12f * scale, 4f * scale), brass);
        // 전방 배장기(카우캐처)
        canvas.DrawRect(new Rect2(bx + bw, y + h - 10f * scale, 8f * scale, 10f * scale), brass);

        // 전조등 원뿔 빛 (연료 부족 정지 시 은은하게 깜박임)
        float beamAlpha = motion == TrainMotionState.StalledOutOfFuel
            ? 0.08f + 0.08f * Mathf.Sin(_animTime * 4f)
            : 0.22f + buffLevel * 0.10f;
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

        // 바퀴 3개 + 커넥팅 로드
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
