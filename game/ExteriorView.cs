using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 2 외부 주행 뷰 렌더러(docs/PHASE2_TECH.md 5절).
/// 황혼 스팀펑크 팔레트의 불투명 다층 패럴랙스 배경, 석조 아치 고가선, 화면 중앙 편성 열차,
/// 정류장 원거리 접근·감속 정차·가속 출발·통과 연출 및 증기 파티클을 그린다.
/// </summary>
public sealed partial class ExteriorView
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
    private const float SilhouetteWidthDp = 260.0f;

    private readonly List<SteamPuff> _puffs = new(40);
    private readonly SkyLayerRenderer _sky = new();
    private readonly List<(ZoneType Zone, int VisualIndex, ZoneState State)> _orderedCarsScratch = new();
    private readonly List<(Rect2 Rect, ZoneType Zone, int VisualIndex)> _carHitboxes = new();
    private readonly Random _rng = new(42);

    /// <summary>외부 열차 칸 호버 시 테두리 UI 강조 대상(구역·칸 인덱스). null이면 숨김.</summary>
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
    private double _animTime; // 장시간 실행에도 위상이 뭉개지지 않게 double(float 가수 24비트면 수 일 뒤 프레임이 튄다)

    private bool _initialized;
    private int _lastTotalStops;
    private TrainMotionState _prevMotion = TrainMotionState.Running;
    private float _departBurstTimer; // 출발 시 진한 증기 분출 시간(순수 시각 효과)

    private TrackProjection.Snapshot _snapshot;

    public Rect2 TrainBounds { get; private set; }

    /// <summary>--dev-perf 측정용: 마지막 Update의 선로 스크롤 속도(px/s). 0이면 화면이 멈춰 있다.</summary>
    public float LastSpeedPx { get; private set; }

    /// <summary>마지막으로 그린 레일 기준선(창 로컬 y). 증기 입자처럼 프레임을 넘어 위치를 들고 있는 효과의 기준이다.</summary>
    private float _railY;

    private float _referenceWidth;
    private Vector2 _chimneyPos; // x는 창 로컬, y는 레일 기준선 상대 좌표
    private bool _hasChimneyPos;

    /// <summary>--dev-perf 측정용: 이번 프레임에 배경(하늘·구름·원경) 그리기에 쓴 명령 수. Draw 시작 때 0으로 되돌린다.</summary>
    public int BackgroundCommandCount { get; private set; }

    /// <summary>
    /// 뷰 전환·오프라인 복귀·다중 역 통과 시 Core의 현재 진행도를 기준으로 투영 스냅샷을 즉시 맞춘다.
    /// 좌표는 <see cref="TrackProjection"/> 순수 함수로 계산되므로 별도 연출 상태 머신 리셋이 필요 없다.
    /// </summary>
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
            // 직전 구간 길이를 누적해 도착 프레임에서도 고가선·배경·바퀴가 1px도 튀지 않게 연속 유지한다.
            _completedWorldScrollDp += _lastLegLengthDp;
        }
        else if (deltaStops > 1 || deltaStops < 0)
        {
            // 오프라인 복귀·리셋 등으로 여러 역을 한 번에 건너뛴 경우
            _completedWorldScrollDp = Math.Max(0.0, sim.TotalStops) * TrackProjection.DpPerDistanceUnit;
            _departBurstTimer = 0f;
        }

        if (wasAtStation && motion == TrainMotionState.Running)
            _departBurstTimer = 1.8f;

        // Core의 DistanceProgress 단일 진실 소스로부터 모든 화면 좌표와 순간 속도 비율을 순수 계산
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
            // 굴뚝 위치를 레일 기준 상대 좌표로 저장한다(뷰 전환으로 창 높이가 바뀌어도 연기가 하늘로 떨어져 나가지 않게).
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

    /// <summary>창 폭이 크게 바뀔 때(중간 뷰 진입·이탈 등) 이전 창 좌표의 증기 파티클과 TrainBounds를 비운다(V1_V2_TECH 3.2절, 검토 #20).</summary>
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
        // B1(docs/VIEW_RENDER_STUDY.md 10절): 레일 기준선은 정수이고 배경·고가선·열차가 공유한다.
        // 하늘과 원경은 창 높이가 아니라 레일 위 거리(dp)로 놓아, 창 높이가 바뀌어도 같은 화면 위치에 같은 색이 보인다.
        int railLocal = SkyLayout.RailBaselineY(Mathf.RoundToInt(h), scale);
        float railY = viewport.Position.Y + railLocal;
        _railY = railY;
        float skyTop = viewport.Position.Y;

        // 중간 뷰(focusLocomotive)는 일반 뷰 세계(기준 폭 _referenceWidth)를 기관차 앞부분(0.84w) 기준으로
        // 평행 이동해 잘라 보여 주는 단일 카메라(cameraShiftX)로 동작한다.
        // 원경 역 실루엣·정류장·고가선·열차가 모두 동일한 cameraShiftX를 공유하므로 뷰 전환 시 1픽셀도 어긋나지 않는다.
        float refW = _referenceWidth > 1f ? _referenceWidth : w;
        float totalTrainW = ComputeTrainTotalWidth(sim, scale);
        float worldTrainStartX = ComputeWorldTrainStartX(totalTrainW, refW, scale);
        float cameraShiftX = focusLocomotive
            ? (viewport.Position.X + w * 0.84f) - (viewport.Position.X + worldTrainStartX + totalTrainW)
            : 0f;

        // 1~3. 다층 하늘 6층(그라데이션 + 별·엷은 구름 0.05x, 구름 바다 0.14x, 먼 산등성이·비행선 0.22x,
        //      도시 실루엣 0.30x, 가까운 안개·새 떼 0.6x) + 상단 황동 테두리선(가림 경계 장식)
        // 3.5. 하늘 효과(유성우, 시계탑 너머 불꽃놀이) — railY·worldOriginX·refW 기준 독립 좌표(배치는 Core *FxLayout).
        //      확대 뷰는 도시 실루엣 뒤(SkyBackdrop)에 그린다. 일반·중간 뷰는 지붕이 창 위 끝까지 차서 트인 하늘이 거의 없으므로
        //      (1920 폭 일반 뷰의 천장 약 78도트, 2026-12-09 캡처) 하늘 바로 뒤·실루엣 앞(SkyFront)에 그린다.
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

        // 3.6. 도시 실루엣 앞 희귀 풍경(C-6: 비행선·철새·급행열차)
        DrawForegroundSighting(canvas);

        // 4. 정류장 승강장 (출발 통과 중인 역 & 접근/정차 중인 역 모두 시인성 좋게 표시)
        DrawStations(canvas, viewport, railY, sim, scale, cameraShiftX);

        // 5. 석조 아치 고가선 & 침목 레일 (1.0x)
        DrawViaduct(canvas, viewport.Position.X, railY, w, viewport.End.Y - railY, _scroll - cameraShiftX, scale, _theme);

        // 6. 증기 파티클
        DrawSteamPuffs(canvas, railY);

        // 7. 편성 열차 (일반 뷰 세계 좌표 + 단일 cameraShiftX)
        DrawTrain(canvas, viewport.Position.X + worldTrainStartX + cameraShiftX, totalTrainW, railY, sim, buffs, now, scale, visibleTopY ?? skyTop);

        // 8. 전경 동적 파티클(하부 실린더 증기, 제동 스파크, 굴뚝 불티)
        DrawDynamicParticles(canvas, railY);

        // 9. 전경 희귀 기상(가랑비 / 반딧불이) — railY·worldOriginX·refW 기준 독립 좌표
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

        // Core DistanceProgress 순수 투영:
        // - 이전 정류장(정차 중이면 현재 역, 주행 중이면 방금 출발한 역): _snapshot.PrevStationX
        // - 다음 정류장(주행 중 접근하는 역): _snapshot.NextStationX
        float prevX = ox + (float)_snapshot.PrevStationX;
        float nextX = ox + (float)_snapshot.NextStationX;

        // 0) 선로 예고 소품(정류장 왼쪽 끝 기준 고정 오프셋, 화면 밖 자동 컬링)
        DrawTrackProps(canvas, prevX, railY, sim.CurrentStationName, viewLeft, viewRight, scale, stopped: atStation, _theme);
        if (!atStation)
            DrawTrackProps(canvas, nextX, railY, sim.NextStationName, viewLeft, viewRight, scale, stopped: false, _theme);

        // 1) 이전(또는 현재 정차 중인) 정류장 승강장
        if (prevX + sw + stationMargin >= viewLeft && prevX - stationMargin <= viewRight)
            DrawSingleStation(canvas, prevX, railY, sw, sim.CurrentStationName, scale, _theme);

        // 2) 다음 정류장 승강장(주행 중 화면 오른쪽 밖에서 자연스럽게 진입)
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
        // 오른쪽 화살촉(진행 방향): 도트 3칸 계단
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

    /// <summary>원경 역 건물 실루엣(시계탑 + 양 날개). 원경 산등성이와 도시 실루엣 사이 깊이에 그린다(아래는 도시·안개 층이 가린다).</summary>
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
        canvas.DrawRect(new Rect2(x, baseY - S(70, scale), W, S(70, scale)), sil);                                  // 본관
        canvas.DrawRect(new Rect2(x + S(10, scale), baseY - S(84, scale), W - S(20, scale), S(14, scale)), sil);    // 지붕
        float tx = x + W * 0.5f - S(22, scale);
        canvas.DrawRect(new Rect2(tx, baseY - S(150, scale), S(44, scale), S(70, scale)), sil);                     // 시계탑
        canvas.DrawRect(new Rect2(tx + S(8, scale), baseY - S(168, scale), S(28, scale), S(18, scale)), sil);       // 탑 지붕
        canvas.DrawRect(new Rect2(tx + S(20, scale), baseY - S(182, scale), S(4, scale), S(14, scale)), sil);       // 첨탑
        canvas.DrawRect(new Rect2(tx + S(14, scale), baseY - S(132, scale), S(16, scale), S(16, scale)), new Color(0.98f, 0.86f, 0.55f, 0.75f * alpha)); // 시계(도트 사각)
        for (int i = 0; i < 6; i++)                                                                                // 아치 창
            canvas.DrawRect(new Rect2(x + S(18 + i * 40, scale), baseY - S(52, scale), S(10, scale), S(16, scale)), win);
    }

    private void DrawSingleStation(CanvasItem canvas, float stationX, float railY, float sw, string name, float scale, BiomeTheme theme)
    {
        var stationTex = ArtAssets.LoadWorldSprite(theme.StationSprite);
        if (stationTex is not null)
        {
            // 실기 피드백 A-2: 중간 뷰(196dp)에서도 역명판이 세로로 잘리지 않게 높이를 144dp로 유지하고,
            // 정차 시 기관차 앞머리가 승강장을 지나쳐 보이지 않도록 가로폭을 넉넉히(최소 380dp) 잡고 앞쪽으로 +38dp 정렬한다.
            Vector2 texSize = stationTex.GetSize();
            float drawH = 144f * scale;
            float aspectW = drawH * (texSize.X / MathF.Max(1f, texSize.Y));
            float drawW = MathF.Max(aspectW, 380f * scale);
            float drawX = stationX + (sw - drawW) * 0.5f + 38f * scale;
            float drawY = railY - drawH + 8f * scale;
            var destRect = new Rect2(Mathf.Floor(drawX), Mathf.Floor(drawY), Mathf.Floor(drawW), Mathf.Floor(drawH));
            canvas.DrawTextureRect(stationTex, destRect, tile: false, modulate: _nearTint);

            // 상단 역명판은 실제 렌더링 폰트 크기(textSz) 기준으로 넉넉히 감싸 글자가 표지판 밖으로 튀어나오지 않게 한다.
            var font = ArtAssets.LoadUiFont();
            int signFs = UiStyle.FontPx(9.5f, scale);
            Vector2 textSz = font.GetStringSize(name, HorizontalAlignment.Left, -1, signFs);
            float padX = 18f * scale;
            float padY = 6f * scale;
            float signW = MathF.Max(destRect.Size.X * 0.36f, textSz.X + padX * 2f);
            float signH = MathF.Max(26f * scale, textSz.Y + padY * 2f);
            float signX = destRect.Position.X + (destRect.Size.X - signW) * 0.5f;
            float signY = destRect.Position.Y - (signH - 22f * scale) * 0.5f - 1f * scale;
            var signRect = new Rect2(Mathf.Floor(signX), Mathf.Floor(signY), Mathf.Ceil(signW), Mathf.Ceil(signH));
            canvas.DrawRect(signRect, new Color(0.11f, 0.09f, 0.16f, 0.98f));
            canvas.DrawRect(signRect, new Color(0.80f, 0.62f, 0.32f, 0.96f), filled: false, width: Mathf.Max(1f, 1.5f * scale));
            float textX = signRect.Position.X + (signRect.Size.X - textSz.X) * 0.5f;
            float baselineY = signRect.Position.Y + (signRect.Size.Y + font.GetAscent(signFs) - font.GetDescent(signFs)) * 0.5f;
            canvas.DrawString(font, new Vector2(Mathf.Round(textX), Mathf.Round(baselineY)), name,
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
        var fbFont = ArtAssets.LoadUiFont();
        int fbFs = UiStyle.FontPx(10.5f, scale);
        Vector2 fbTextSz = fbFont.GetStringSize(name, HorizontalAlignment.Left, -1, fbFs);
        float fbW = MathF.Max(sw * 0.56f, fbTextSz.X + 32f * scale);
        float fbH = MathF.Max(26f * scale, fbTextSz.Y + 12f * scale);
        var sign = new Rect2(Mathf.Floor(stationX + (sw - fbW) * 0.5f), Mathf.Floor(topY - fbH), Mathf.Ceil(fbW), Mathf.Ceil(fbH));
        canvas.DrawRect(sign, new Color(0.14f, 0.12f, 0.18f, 0.98f));
        canvas.DrawRect(sign, brass, filled: false, width: Mathf.Max(1f, 1.5f * scale));
        float fbTextX = sign.Position.X + (sign.Size.X - fbTextSz.X) * 0.5f;
        float fbBaseY = sign.Position.Y + (sign.Size.Y + fbFont.GetAscent(fbFs) - fbFont.GetDescent(fbFs)) * 0.5f;
        canvas.DrawString(fbFont, new Vector2(Mathf.Round(fbTextX), Mathf.Round(fbBaseY)), name,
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
        // v2 6프레임 시트 우선 사용(v1 4프레임 에셋은 되돌릴 수 있도록 보존)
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

        // 스프라이트 적용 시 고속 수직 떨림(bob)을 제거해 레일 위를 묵직하고 안정적으로 주행하게 한다(2026-11-28 오너 실기 피드백).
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
                    // 실제 인접 스프라이트 끝(prevEndX ~ cursorX)을 차체 안쪽까지 깊이 물리는 철제 연결기 + 흔들리는 하단 호스
                    float couplerY = railY - 13.5f * scale + bob + carDip * 0.5f;
                    float leftX = prevEndX - 5f * scale;
                    float rightX = cursorX + 5f * scale;
                    float linkW = Mathf.Max(4f * scale, rightX - leftX);
                    float midX = (leftX + rightX) * 0.5f;
                    float sway = ComputeHoseSway(i, scale);

                    // 아래쪽 처진 브레이크 호스(주행 속도 비례 미세 출렁임)
                    var hoseCol = new Color(0.17f, 0.14f, 0.20f, 1.0f);
                    var sag = new Vector2(midX + sway * 0.45f, couplerY + 5.5f * scale + sway);
                    canvas.DrawLine(new Vector2(leftX + 1f * scale, couplerY + 2f * scale), sag, hoseCol, Mathf.Max(1.2f, 1.5f * scale));
                    canvas.DrawLine(sag, new Vector2(rightX - 1f * scale, couplerY + 2f * scale), hoseCol, Mathf.Max(1.2f, 1.5f * scale));

                    // 중앙 철제 연결 바(어두운 외곽 + 강철 본체 + 황동 연결 핀)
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

                // 버프 활성 시 은은한 온기 하이라이트
                var look = TrainSkin.Active[zone];
                Color tint = Colors.White.Lerp(look.WindowLit.Lightened(0.45f), buffLevel * 0.14f);
                tint = new Color(tint.R * _nearTint.R, tint.G * _nearTint.G, tint.B * _nearTint.B, tint.A);
                canvas.DrawTextureRect(sprite, destRect, tile: false, modulate: tint);
                DrawCarAmbientGlow(canvas, destRect, zone, buffLevel, scale);
                TrainWheelAnimator.DrawAnimatedWheels(canvas, destRect, zone, _scroll, scale, tint);

                if (zone == ZoneType.Engine)
                {
                    // car_engine.png 실측 굴뚝 입구 정중앙(u = 0.7159) 및 하부 실린더 배출구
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
        // 은은한 안쪽 하이라이트 + 외곽 글로우 + 메인 황동 테두리
        canvas.DrawRect(r, new Color(bright.R, bright.G, bright.B, 0.12f));
        canvas.DrawRect(r.Grow(Mathf.Max(1f, 2f * scale)), new Color(bright.R, bright.G, bright.B, 0.30f), filled: false, width: Mathf.Max(2f, 2.5f * scale));
        canvas.DrawRect(r, new Color(bright.R, bright.G, bright.B, 0.96f), filled: false, width: Mathf.Max(1.5f, 2f * scale));

        // 4모서리 스팀펑크 ㄱ자 강조 브래킷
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

        // 차체 상단 중앙 작은 이름 배지(창 위쪽 밖으로 잘리지 않게 클램프)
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
