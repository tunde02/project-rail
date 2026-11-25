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
        /// <summary>x는 창 왼쪽 기준, y는 레일 기준선 기준(위가 음수). 창 높이가 바뀌어도 굴뚝과 이어진 채 남는다.</summary>
        public Vector2 Pos;
        public Vector2 Vel;
        public float Age;
        public float Life;
        public float Size;
    }

    private const float StationWidthDp = 320.0f;

    private readonly List<SteamPuff> _puffs = new(40);
    private readonly List<(ZoneType Zone, int IndexInZone, TrainCar Car)> _orderedCarsScratch = new();
    private readonly Random _rng = new(42);

    private double _scroll;
    private float _wheelPhase;
    private float _puffTimer;
    private float _animTime;

    // 감속 정차 · 가속 출발 · 정류장 통과 물리 상태(docs/PHASE3B2_TECH.md 10절, M2·D7)
    private bool _initialized;
    private int _lastTotalStops;
    private double _lastSpeedScale = 1.0;
    private TrainMotionState _prevMotion = TrainMotionState.Running;
    private float _speedFactor = 1.0f;       // 0(정지) ~ 1(정상 속도)
    private float _departBurstTimer;         // 출발 시 진한 증기 분출 시간
    private bool _hasDepartingStation;
    private float _departingStationX;
    private string _departingStationName = "";
    private float _lastStationWidth = 320f;

    // 2단계 정차 연출(BrakingToStop) 상태
    private bool _brakingToStop;
    private float _brakeElapsed;
    private float _brakeDuration = (float)StationApproachMath.DefaultBrakeDurationSeconds;
    private float _brakeStartDist;
    private string _brakeStationName = "";

    public Rect2 TrainBounds { get; private set; }

    /// <summary>마지막으로 그린 레일 기준선(창 로컬 y). 증기 입자처럼 프레임을 넘어 위치를 들고 있는 효과의 기준이다.</summary>
    private float _railY;

    /// <summary>--dev-perf 측정용: 이번 프레임에 배경(하늘·구름·원경) 그리기에 쓴 명령 수. Draw 시작 때 0으로 되돌린다.</summary>
    public int BackgroundCommandCount { get; private set; }
    public bool IsBrakingToStop => _brakingToStop;
    public float BrakeProgress => _brakingToStop ? Mathf.Clamp(_brakeElapsed / MathF.Max(0.01f, _brakeDuration), 0f, 1f) : 1f;

    /// <summary>접힘→펼침 전환·오프라인 복귀·다중 역 통과 시 누적 연출 없이 현재 Core 상태로 즉시 스냅한다(10.3절).</summary>
    public void SnapToCurrentState(TrainSimulation sim, float scale, Vector2 viewportSize)
    {
        _initialized = true;
        _lastTotalStops = sim.TotalStops;
        _prevMotion = sim.MotionState;
        _brakingToStop = false;
        _brakeElapsed = 0f;
        _hasDepartingStation = false;
        _departBurstTimer = 0f;
        _lastStationWidth = StationWidthDp * scale;
        _speedFactor = sim.MotionState == TrainMotionState.Running ? 1.0f : 0.0f;
    }

    private static (float CenterX, float Width, float V0, float EffDist, float EffDuration) ComputeBrakeMetrics(
        TrainSimulation sim, float scale, float viewportX, float viewportWidth)
    {
        float sw = StationWidthDp * scale;
        float centerX = viewportX + viewportWidth * 0.5f - sw * 0.5f;
        var m = StationApproachMath.ComputeBrakeMetrics(
            sim.CurrentSpeedMultiplier,
            scale,
            centerX,
            viewportX + viewportWidth);
        return (centerX, sw, (float)m.V0, (float)m.EffectiveDistance, (float)m.EffectiveDuration);
    }

    public void Update(float dt, TrainSimulation sim, float scale, Vector2 viewportSize, double speedScale = 1.0)
    {
        _animTime += dt;
        _lastSpeedScale = speedScale;

        if (!_initialized)
            SnapToCurrentState(sim, scale, viewportSize);

        var motion = sim.MotionState;
        bool wasAtStation = _prevMotion is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        bool isAtStation = motion is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        int deltaStops = sim.TotalStops - _lastTotalStops;
        var (centerX, sw, v0, dEff, tEff) = ComputeBrakeMetrics(sim, scale, 0f, viewportSize.X);
        _lastStationWidth = sw;

        // 10.3절 엣지 케이스: 1프레임에 2역 이상 통과(오프라인·큰 dt) 또는 리셋(음수) 시 즉시 스냅
        if (deltaStops > 1 || deltaStops < 0)
        {
            SnapToCurrentState(sim, scale, viewportSize);
            wasAtStation = isAtStation;
            deltaStops = 0;
        }
        else if (deltaStops == 1 && isAtStation)
        {
            // 10.2절: 내부 도착 순간 BrakingToStop 연출 시작 (1×는 C¹ 연속, 고속은 T_fast 동기화)
            _brakingToStop = true;
            _brakeElapsed = 0f;
            _brakeStartDist = dEff;
            _brakeStationName = sim.CurrentStationName;
            _hasDepartingStation = false;

            float maxBrakeDur = (float)StationApproachMath.DefaultBrakeDurationSeconds;
            if (speedScale > 1.01)
            {
                float tFast = Mathf.Clamp((float)(EconomyRules.DwellSeconds / speedScale) * 0.60f, 0.35f, maxBrakeDur);
                if (sim.IsEventHoldActive || sim.StayOnNextStation)
                    tFast = MathF.Max(tFast, MathF.Min(maxBrakeDur, 2.0f));
                _brakeDuration = tFast;
            }
            else
            {
                _brakeDuration = MathF.Max(0.15f, tEff);
            }
        }
        else if (wasAtStation && motion == TrainMotionState.Running)
        {
            // 정류장에서 막 출발한 순간: 현재 정류장 위치(감속 중 취소 포함)를 그대로 남겨 두고 가속 출발
            float departX = _brakingToStop
                ? centerX + _brakeStartDist * MathF.Pow(1f - BrakeProgress, 3f)
                : centerX;
            _brakingToStop = false;
            _hasDepartingStation = true;
            _departingStationName = sim.CurrentStationName;
            _departingStationX = departX;
            _speedFactor = 0.0f;
            _departBurstTimer = 1.8f;
        }
        else if (!isAtStation)
        {
            _brakingToStop = false;
        }

        float speedPx;
        if (_brakingToStop && isAtStation)
        {
            _brakeElapsed += dt;
            float u = Mathf.Clamp(_brakeElapsed / MathF.Max(0.01f, _brakeDuration), 0f, 1f);
            // M2: 1×에서는 3*D_eff/T_eff == v0이므로 1×·고속 모두 (3*D/T)*(1-u)^2로 승강장과 레일 100% 무슬립 동기화
            speedPx = (float)StationApproachMath.ComputeBrakingSpeedPx(_brakeStartDist, _brakeDuration, u);
            _speedFactor = v0 > 1f ? Mathf.Clamp(speedPx / v0, 0f, 1.5f) : 0f;

            if (u >= 1.0f)
            {
                _brakingToStop = false;
                _speedFactor = 0f;
                speedPx = 0f;
            }
        }
        else
        {
            if (isAtStation)
                _hasDepartingStation = false;

            // 주행 중에는 도착 직전 사전 감속 없이 일정 속도(1.0)로 달려 BrakeStartX에서 v0로 자연스럽게 감속 시작
            float targetFactor = motion == TrainMotionState.Running ? 1.0f : 0.0f;
            if (targetFactor > _speedFactor)
                _speedFactor = Mathf.Min(targetFactor, _speedFactor + dt / 3.2f); // 3.2초 부드러운 출발 가속
            else
                _speedFactor = Mathf.Max(targetFactor, _speedFactor - dt * 1.8f); // 연료 부족 정지 관성 감속

            speedPx = (float)(StationApproachMath.BaseScrollSpeed * sim.CurrentSpeedMultiplier * _speedFactor * scale);
        }

        _scroll += speedPx * dt;
        _wheelPhase += (speedPx / MathF.Max(1f, 10f * scale)) * dt;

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
                TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation => _brakingToStop ? 0.24f : 0.45f,
                _ => 0.85f,
            };

        _puffTimer += dt;
        if (_puffTimer >= spawnInterval && _puffs.Count < 36 && TrainBounds.Size.X > 1f)
        {
            _puffTimer = 0f;
            // 굴뚝 위치를 레일 기준 상대 좌표로 저장한다(뷰 전환으로 창 높이가 바뀌어도 연기가 하늘로 떨어져 나가지 않게).
            Vector2 chimney = new(TrainBounds.End.X - 18f * scale, TrainBounds.Position.Y + 4f * scale - _railY);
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
        _lastTotalStops = sim.TotalStops;
    }

    public void Draw(CanvasItem canvas, Rect2 viewport, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        BackgroundCommandCount = 0;
        float w = viewport.Size.X;
        float h = viewport.Size.Y;
        // B1(docs/VIEW_RENDER_STUDY.md 10절): 레일 기준선은 정수이고 배경·고가선·열차가 공유한다.
        // 하늘과 원경은 창 높이가 아니라 레일 위 거리(dp)로 놓아, 창 높이가 바뀌어도 같은 화면 위치에 같은 색이 보인다.
        int railLocal = SkyLayout.RailBaselineY(Mathf.RoundToInt(h), scale);
        float railY = viewport.Position.Y + railLocal;
        _railY = railY;
        float skyTop = viewport.Position.Y;
        int artPx = SkyLayout.ArtPixel(scale);

        // 1. 불투명 황혼 그라데이션 하늘(레일 기준 띠) + 상단 황동 테두리선(가림 경계 장식)
        DrawRailAnchoredSky(canvas, viewport.Position.X, viewport.Position.Y, railLocal, w, scale, artPx);
        canvas.DrawRect(new Rect2(viewport.Position.X, skyTop, w, Mathf.Max(1.5f, 2f * scale)), new Color(0.75f, 0.58f, 0.30f, 0.90f));

        // 2. 원경 구름 바다 (0.14x 패럴랙스, 레일 위 130~270dp)
        DrawClouds(canvas, viewport.Position.X, railY, w, _scroll * 0.14f, scale, artPx);

        // 3. 원경 스팀펑크 도시/첨탑 실루엣 (0.30x)
        DrawSkyline(canvas, viewport.Position.X, railY - SkyLayout.DpToSnappedPx(12, scale), w, _scroll * 0.30f, scale);

        // 4. 정류장 승강장 (출발 통과 중인 역 & 접근/정차 중인 역 모두 시인성 좋게 표시)
        DrawStations(canvas, viewport, railY, sim, scale);

        // 5. 석조 아치 고가선 & 침목 레일 (1.0x)
        DrawViaduct(canvas, viewport.Position.X, railY, w, viewport.End.Y - railY, _scroll, scale);

        // 6. 증기 파티클
        DrawSteamPuffs(canvas, railY);

        // 7. 화면 정중앙을 달리는 실제 편성 열차
        DrawTrain(canvas, viewport, railY, sim, buffs, now, scale);
    }

    private readonly List<SkyLayout.SkyBand> _skyBands = new(48);

    private void DrawRailAnchoredSky(CanvasItem canvas, float x, float y, int railLocal, float w, float scale, int artPx)
    {
        SkyLayout.ComputeBands(railLocal, 0, scale, _skyBands);
        int overlap = SkyLayout.RailOverlapArtPixels * artPx;
        for (int i = 0; i < _skyBands.Count; i++)
        {
            var b = _skyBands[i];
            // 레일 바로 위 띠는 고가선 아래로 조금 겹쳐 내려 소수 배율에서도 배경과 고가선 사이 틈이 생기지 않게 한다.
            int bottom = i == 0 ? b.Bottom + overlap : b.Bottom;
            canvas.DrawRect(new Rect2(x, y + b.Top, w, bottom - b.Top), new Color(b.Color.R, b.Color.G, b.Color.B, 1.0f));
        }
        BackgroundCommandCount += _skyBands.Count;
    }

    private void DrawClouds(CanvasItem canvas, float x, float railY, float w, double offset, float scale, int artPx)
    {
        double spacing = 220.0 * scale;
        long baseTile = (long)Math.Floor(offset / spacing);
        float shift = SkyLayout.SnapScroll(offset - baseTile * spacing, artPx);
        var cloudMain = new Color(0.92f, 0.72f, 0.54f, 0.30f);
        var cloudShade = new Color(0.30f, 0.20f, 0.34f, 0.32f);
        float bandBottom = railY - SkyLayout.DpToSnappedPx(130, scale);
        float rowStep = SkyLayout.DpToSnappedPx(28, scale);

        int count = Mathf.CeilToInt(w / (float)spacing) + 3;
        for (int i = -1; i <= count; i++)
        {
            float cx = Mathf.Floor(x + i * (float)spacing - shift);
            long worldIdx = baseTile + i;
            int seed = (int)(Math.Abs(worldIdx * 73L + 19L) % 10000L);
            float cy = bandBottom - (seed % 5) * rowStep;
            float cw = SkyLayout.DpToSnappedPx(70 + ((seed / 5) % 3) * 26, scale);
            float ch = SkyLayout.DpToSnappedPx(14 + ((seed / 15) % 2) * 6, scale);
            float d4 = SkyLayout.DpToSnappedPx(4, scale), d6 = SkyLayout.DpToSnappedPx(6, scale), d8 = SkyLayout.DpToSnappedPx(8, scale);
            canvas.DrawRect(new Rect2(cx, cy - ch + d4, cw, ch), cloudShade);
            canvas.DrawRect(new Rect2(cx + d8, cy - ch, cw - 2 * d8, ch), cloudMain);
            canvas.DrawRect(new Rect2(cx + Mathf.Floor(cw * 0.25f), cy - ch - d6, Mathf.Floor(cw * 0.42f), d8), cloudMain);
            BackgroundCommandCount += 3;
        }
    }

    private void DrawSkyline(CanvasItem canvas, float x, float baseY, float w, double offset, float scale)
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
            BackgroundCommandCount += 8;
        }
    }

    private void DrawStations(CanvasItem canvas, Rect2 viewport, float railY, TrainSimulation sim, float scale)
    {
        var (centerStationX, sw, _, dEff, _) = ComputeBrakeMetrics(sim, scale, viewport.Position.X, viewport.Size.X);
        _lastStationWidth = sw;
        float brakeStartX = centerStationX + dEff;

        // 1) 방금 출발해 뒤로 멀어지는 정류장
        if (_hasDepartingStation)
            DrawSingleStation(canvas, _departingStationX, railY, sw, _departingStationName, scale);

        // 2) 정차 중(감속 연출 BrakingToStop 포함) 또는 주행 중 접근 중인 다음 정류장
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        if (atStation)
        {
            if (_brakingToStop)
            {
                float brakeX = (float)StationApproachMath.ComputeBrakingStationX(centerStationX, _brakeStartDist, BrakeProgress);
                DrawSingleStation(canvas, brakeX, railY, sw, _brakeStationName, scale);
            }
            else
            {
                DrawSingleStation(canvas, centerStationX, railY, sw, sim.CurrentStationName, scale);
            }
        }
        else if (_lastSpeedScale <= 1.01)
        {
            // 1× 정상 속도(10.2절 M2·H-1): BaseStopMinutes 단위 반영으로 침목과 정확히 같은 속도 v0로 진입
            float stationX = (float)StationApproachMath.Compute1xApproachX(
                sim.LegProgressRatio, sim.CurrentLegDistance, brakeStartX, scale);
            if (stationX <= viewport.End.X + 120f * scale)
                DrawSingleStation(canvas, stationX, railY, sw, sim.NextStationName, scale);
        }
        else if (sim.LegProgressRatio >= 0.75)
        {
            // 고속 배속(> 1×, 10.2절): 0.75→1.0 구간에서 화면 우측 끝→BrakeStartX 선형 예고 접근
            float t = Mathf.Clamp((float)((sim.LegProgressRatio - 0.75) / 0.25), 0f, 1f);
            float approachX = Mathf.Lerp(viewport.End.X + 20f * scale, brakeStartX, t);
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
        var sign = new Rect2(stationX + sw * 0.22f, topY - 22f * scale, sw * 0.56f, 22f * scale);
        canvas.DrawRect(sign, new Color(0.14f, 0.12f, 0.18f, 0.98f));
        canvas.DrawRect(sign, brass, filled: false, width: Mathf.Max(1f, 1.5f * scale));
        canvas.DrawString(ThemeDB.FallbackFont, sign.Position + new Vector2(6f * scale, 15.5f * scale), name,
            HorizontalAlignment.Center, sign.Size.X - 12f * scale, UiStyle.FontPx(10.5f, scale), new Color(0.96f, 0.90f, 0.76f));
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

    private void DrawSteamPuffs(CanvasItem canvas, float railY)
    {
        foreach (var p in _puffs)
        {
            float alpha = Mathf.Clamp(1f - p.Age / p.Life, 0f, 1f) * 0.62f;
            var col = new Color(0.95f, 0.90f, 0.84f, alpha);
            float s = Mathf.Round(p.Size);
            canvas.DrawRect(new Rect2(Mathf.Round(p.Pos.X - s * 0.5f), Mathf.Round(railY + p.Pos.Y - s * 0.5f), s, s), col);
        }
    }

    private void DrawTrain(CanvasItem canvas, Rect2 viewport, float railY, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        float carW = 68f * scale;
        float engineW = 82f * scale;
        float carH = 34f * scale;
        float gap = 6f * scale;
        float wheelR = 6f * scale;

        _orderedCarsScratch.Clear();
        foreach (var entry in sim.OrderedCars())
            _orderedCarsScratch.Add(entry);
        float totalW = 0f;
        for (int i = 0; i < _orderedCarsScratch.Count; i++)
            totalW += (_orderedCarsScratch[i].Zone == ZoneType.Engine ? engineW : carW) + (i > 0 ? gap : 0f);

        // 화면 정중앙 배치 (좁은 해상도에서만 우측 경계 보정)
        float startX = viewport.Position.X + (viewport.Size.X - totalW) * 0.5f;
        startX = Mathf.Clamp(startX, viewport.Position.X + 12f * scale, Mathf.Max(viewport.Position.X + 12f * scale, viewport.End.X - totalW - 12f * scale));

        float bob = _speedFactor > 0.05f ? Mathf.Round(Mathf.Sin(_wheelPhase * 2f)) * 0.8f * scale : 0f;
        float baseY = railY - wheelR * 1.4f - carH + bob;
        float cursorX = startX;

        var brass = new Color(0.80f, 0.62f, 0.32f);
        var darkIron = new Color(0.14f, 0.13f, 0.18f);

        for (int i = 0; i < _orderedCarsScratch.Count; i++)
        {
            var (zone, _, car) = _orderedCarsScratch[i];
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
