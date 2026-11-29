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
    private readonly SkyLayerRenderer _sky = new();
    private readonly List<(ZoneType Zone, int VisualIndex, ZoneState State)> _orderedCarsScratch = new();
    private readonly Random _rng = new(42);

    private double _scroll;
    private float _wheelPhase;
    private float _puffTimer;
    private float _animTime;

    // 정류장 도착 시퀀스 · 가속 출발 · 정류장 통과 상태(docs/VIEW_RENDER_STUDY.md 17절, 이전 10절 2단계 정차를 대체)
    private bool _initialized;
    private int _lastTotalStops;
    private double _lastSpeedScale = 1.0;
    private TrainMotionState _prevMotion = TrainMotionState.Running;
    private float _speedFactor = 1.0f;       // 0(정지) ~ 1(기준 속도 v0) — 증기 분출 간격·출발 가속에 쓴다
    private float _departBurstTimer;         // 출발 시 진한 증기 분출 시간
    private bool _hasDepartingStation;
    private float _departingStationX;
    private string _departingStationName = "";
    private float _lastStationWidth = 320f;

    private readonly ArrivalSequenceTracker _arrival = new();
    private ArrivalSequence.Profile _profile;

    // 도착 예고 연출(docs/VIEW_RENDER_STUDY.md 19절)
    private List<ArrivalPreview.Item> _previewItems = new();
    private double _previewMaxDistance = double.PositiveInfinity; // 예고 앞부분을 건너뛰고 시작했을 때 이미 화면 안이었을 요소는 숨긴다
    private float _silhouetteStartTime = -100f;                    // 시퀀스 도중 시작이면 실루엣을 서서히 드러낸다
    private bool _hasDepartingSilhouette;
    private float _departingSilhouetteX;
    private float _silhouetteFactor;
    private const float SilhouetteWidthDp = 260f;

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

    private static double RemainingArrivalSeconds(TrainSimulation sim, double speedScale) =>
        ArrivalSequence.RemainingRealSeconds(
            sim.CurrentLegDistance - sim.DistanceProgress,
            sim.CurrentSpeedMultiplier,
            speedScale,
            sim.MotionState == TrainMotionState.Running);

    /// <summary>
    /// 접힘→펼침 전환·오프라인 복귀·다중 역 통과 시 누적 연출 없이 현재 Core 상태로 즉시 스냅한다.
    /// 정차 중이면 정차 위치, 주행 중이면 남은 도착 시간에 해당하는 시퀀스 위치(시퀀스 밖이면 정류장 없음).
    /// </summary>
    public void SnapToCurrentState(TrainSimulation sim, float scale, Vector2 viewportSize, float referenceWidth = 0f)
    {
        _initialized = true;
        _lastTotalStops = sim.TotalStops;
        _prevMotion = sim.MotionState;
        _hasDepartingStation = false;
        _departBurstTimer = 0f;
        _lastStationWidth = StationWidthDp * scale;
        _speedFactor = sim.MotionState == TrainMotionState.Running ? 1.0f : 0.0f;
        _referenceWidth = referenceWidth > 1f ? referenceWidth : viewportSize.X;
        _profile = ArrivalSequence.CreateProfile(scale, 0, _referenceWidth, StationWidthDp * scale);
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        if (atStation)
        {
            _arrival.CompleteOnArrival(_profile.TotalSeconds);
        }
        else
        {
            double rem = RemainingArrivalSeconds(sim, _lastSpeedScale);
            // 축소 뷰에서 막 출발한 직후(특히 고배속에서 역 간 시간이 시퀀스 길이보다 짧을 때)
            // 일반 뷰로 복귀하자마자 이미 정류장에 들어가고 있는 연출로 스냅되지 않도록 진행률 65% 미만이면 주행 구간으로 스냅한다.
            double stationSpan = _profile.TotalSeconds - _profile.PreviewSeconds;
            if (sim.LegProgressRatio < 0.65 && rem > stationSpan + 4.0)
                _arrival.Reset();
            else
                _arrival.SnapTo(_profile.TotalSeconds, rem);
        }
        // 스냅은 창이 막 보이거나 오래 비운 뒤라 이미 화면 안에 있는 요소도 그대로 보여 준다.
        _previewMaxDistance = double.PositiveInfinity;
        _silhouetteStartTime = -100f;
        _hasDepartingSilhouette = false;
    }

    public void Update(float dt, TrainSimulation sim, float scale, Vector2 viewportSize, double speedScale = 1.0, float referenceWidth = 0f)
    {
        _animTime += dt;
        _lastSpeedScale = speedScale;
        float profileWidth = referenceWidth > 1f ? referenceWidth : viewportSize.X;
        _referenceWidth = profileWidth;

        if (!_initialized)
            SnapToCurrentState(sim, scale, viewportSize, profileWidth);

        var motion = sim.MotionState;
        bool wasAtStation = _prevMotion is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        bool isAtStation = motion is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        int deltaStops = sim.TotalStops - _lastTotalStops;
        _lastStationWidth = StationWidthDp * scale;
        _profile = ArrivalSequence.CreateProfile(scale, 0, profileWidth, _lastStationWidth);
        _previewItems = ArrivalPreview.Items(_profile, scale);
        _silhouetteFactor = (float)ArrivalPreview.SilhouetteFactor(_profile, _profile.EntryX, SilhouetteRestX(scale));
        double total = _profile.TotalSeconds;
        double remaining = RemainingArrivalSeconds(sim, speedScale);

        // 엣지 케이스: 1프레임에 2역 이상 통과(오프라인·큰 dt) 또는 리셋(음수) 시 즉시 스냅
        if (deltaStops > 1 || deltaStops < 0)
        {
            SnapToCurrentState(sim, scale, viewportSize, profileWidth);
            wasAtStation = isAtStation;
            deltaStops = 0;
        }
        else if (deltaStops == 1 && isAtStation)
        {
            // Core 도착 판정 = 시퀀스 끝(정차 위치). 진행이 조금 늦었으면 여기서 맞춘다(감속 끝이라 눈에 띄지 않음).
            _arrival.CompleteOnArrival(total);
            _hasDepartingStation = false;
        }
        else if (wasAtStation && motion == TrainMotionState.Running)
        {
            // 정류장에서 막 출발한 순간: 정차 위치의 정류장을 남겨 두고 가속 출발
            _hasDepartingStation = true;
            _departingStationName = sim.CurrentStationName;
            _departingStationX = (float)_profile.CenterX;
            _hasDepartingSilhouette = true;
            _departingSilhouetteX = SilhouetteRestX(scale);
            _arrival.Reset();
            _speedFactor = 0.0f;
            _departBurstTimer = 1.8f;
        }

        float v0 = (float)_profile.V0;
        float speedPx;
        if (isAtStation)
        {
            speedPx = 0f;
            _speedFactor = 0f;
        }
        else
        {
            // 주행·연료 정지 중: 남은 도착 시간이 시퀀스 길이 안으로 들어오면 시퀀스를 진행한다.
            // 진행 속도 = (전체 − tau) / 남은 시간 → 속도가 일정하면 1(배속과 관계없이 같은 화면 연출).
            bool wasActive = _arrival.Active;
            // 고배속 등 역 간 시간이 시퀀스보다 짧을 때 출발 직후 곧바로 도착 연출에 들어가지 않도록
            // 진행률 65% 미만이고 감속 구간 밖이면 시퀀스 진입을 지연한다(1배속 2분 연출에는 영향 없음).
            double stationSpan = _profile.TotalSeconds - _profile.PreviewSeconds;
            bool deferArrival = !_arrival.Active && sim.LegProgressRatio < 0.65 && remaining > stationSpan + 4.0;
            if (!deferArrival)
                _arrival.Step(dt, total, remaining, initialRate: _speedFactor, maxSkipSeconds: _profile.PreviewSeconds);
            if (!wasActive && _arrival.Active)
            {
                bool skipped = _arrival.StartTau > 1e-6;
                // 건너뛴 경우에도 화면 오른쪽 밖에서 정상적으로 진입할 수 있는 예고 소품(신호기·가로등·울타리)은
                // 억지로 숨기지 않고 자연스럽게 흘러 들어오도록 허용한다.
                double rightEdgeDist = _profile.StationX(_arrival.StartTau) - _referenceWidth;
                _previewMaxDistance = skipped
                    ? Math.Max(rightEdgeDist, (ArrivalPreview.HomeSignalDp + 12.0) * scale)
                    : double.PositiveInfinity;
                _silhouetteStartTime = skipped ? _animTime : -100f;
            }
            if (_arrival.Active)
            {
                speedPx = (float)(_profile.Speed(_arrival.Tau) * _arrival.Rate);
                _speedFactor = v0 > 1f ? Mathf.Clamp(speedPx / v0, 0f, 1.5f) : 0f;
            }
            else
            {
                float targetFactor = motion == TrainMotionState.Running ? 1.0f : 0.0f;
                if (targetFactor > _speedFactor)
                    _speedFactor = Mathf.Min(targetFactor, _speedFactor + dt / 3.2f); // 3.2초 부드러운 출발 가속
                else
                    _speedFactor = Mathf.Max(targetFactor, _speedFactor - dt * 1.8f); // 연료 부족 정지 관성 감속

                // 시퀀스 직전 PreRollSeconds 동안 버프 배율 속도를 기준 속도 v0로 맞춰 정류장 등장 순간 미끄러지지 않게 한다.
                double m = ArrivalSequence.PreRollSpeedFactor(sim.CurrentSpeedMultiplier, remaining, total);
                speedPx = (float)(v0 * m * _speedFactor);
            }
        }

        _scroll += speedPx * dt;
        LastSpeedPx = speedPx;
        _wheelPhase += (speedPx / MathF.Max(1f, 10f * scale)) * dt;

        // 출발 뒤 남겨진 정류장과 그 예고 소품들이 선로 속도와 똑같이 왼쪽으로 지나가며 화면 밖으로 퇴장
        if (_hasDepartingStation)
        {
            _departingStationX -= speedPx * dt;
            // 모든 예고 요소(창고·가로등·신호기)가 화면 왼쪽 밖으로 완전히 빠져나간 뒤에 비활성화
            if (_departingStationX + _lastStationWidth < -400f * scale)
                _hasDepartingStation = false;
        }
        if (_hasDepartingSilhouette)
        {
            _departingSilhouetteX -= speedPx * _silhouetteFactor * dt;
            if (_departingSilhouetteX + SilhouetteWidthDp * scale < 0f)
                _hasDepartingSilhouette = false;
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
            ? 0.16f
            : motion switch
            {
                TrainMotionState.Running => Mathf.Clamp(0.48f / (float)Math.Max(0.4, sim.CurrentSpeedMultiplier * _speedFactor), 0.24f, 0.65f),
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
        }

        _prevMotion = motion;
        _lastTotalStops = sim.TotalStops;
    }

    /// <summary>창 폭이 크게 바뀔 때(중간 뷰 진입·이탈 등) 이전 창 좌표의 증기 파티클과 TrainBounds를 비운다(V1_V2_TECH 3.2절, 검토 #20).</summary>
    public void ClearSteamPuffs()
    {
        _puffs.Clear();
        TrainBounds = new Rect2();
        _hasChimneyPos = false;
    }

    public void Draw(CanvasItem canvas, Rect2 viewport, TrainSimulation sim, BuffSet buffs, double now, float scale, bool focusLocomotive = false)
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
        BackgroundCommandCount += _sky.Draw(canvas, viewport.Position.X, skyTop, railY, w, _scroll - cameraShiftX, scale,
            afterFarRidge: c => DrawStationSilhouette(c, viewport.Position.X + cameraShiftX, railY, sim, scale));
        canvas.DrawRect(new Rect2(viewport.Position.X, skyTop, w, Mathf.Max(1.5f, 2f * scale)), new Color(0.75f, 0.58f, 0.30f, 0.90f));

        // 4. 정류장 승강장 (출발 통과 중인 역 & 접근/정차 중인 역 모두 시인성 좋게 표시)
        DrawStations(canvas, viewport, railY, sim, scale, cameraShiftX);

        // 5. 석조 아치 고가선 & 침목 레일 (1.0x)
        DrawViaduct(canvas, viewport.Position.X, railY, w, viewport.End.Y - railY, _scroll - cameraShiftX, scale);

        // 6. 증기 파티클
        DrawSteamPuffs(canvas, railY);

        // 7. 편성 열차 (일반 뷰 세계 좌표 + 단일 cameraShiftX)
        DrawTrain(canvas, viewport.Position.X + worldTrainStartX + cameraShiftX, totalTrainW, railY, sim, buffs, now, scale);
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

        bool atStationNow = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;

        // 0) 예고 요소(이정표·신호기·가로등·창고·울타리): 정류장과 같은 선로 좌표에 묶여 미끄러지지 않는다.
        // 정차 순간에 시퀀스 도중 숨겨졌던 요소가 갑자기 나타나지 않도록 _previewMaxDistance를 일관 유지하고,
        // 출발 시에도 정차 중에 보이던 창고·가로등·신호기가 갑자기 사라지지 않도록 동일하게 퇴장시킨다.
        if (atStationNow)
            DrawPreviewItems(canvas, ox + (float)_profile.CenterX, railY, sim, scale, _previewMaxDistance, stopped: true);
        else if (_arrival.Active)
            DrawPreviewItems(canvas, ox + (float)_profile.StationX(_arrival.Tau), railY, sim, scale, _previewMaxDistance, stopped: false);
        if (_hasDepartingStation)
            DrawPreviewItems(canvas, ox + _departingStationX, railY, sim, scale, double.PositiveInfinity, stopped: false);

        // 1) 방금 출발해 뒤로 멀어지는 정류장
        if (_hasDepartingStation)
            DrawSingleStation(canvas, ox + _departingStationX, railY, sw, _departingStationName, scale);

        // 2) 정차 중이면 정차 위치, 주행 중 도착 시퀀스가 진행 중이면 시퀀스 위치(오른쪽 밖에서 등장 → 감속 → 정차 위치)
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        if (atStation)
            DrawSingleStation(canvas, ox + (float)_profile.CenterX, railY, sw, sim.CurrentStationName, scale);
        else if (_arrival.Active)
            DrawSingleStation(canvas, ox + (float)_profile.StationX(_arrival.Tau), railY, sw, sim.NextStationName, scale);
    }

    private float SilhouetteRestX(float scale) =>
        (float)_profile.CenterX + StationWidthDp * scale * 0.5f - SilhouetteWidthDp * scale * 0.5f;

    // ---- 도착 예고 연출 요소(코드로 그리는 도트, docs/VIEW_RENDER_STUDY.md 19절) ----

    private static float S(float dp, float scale) => SkyLayout.DpToSnappedPx(dp, scale);

    private void DrawPreviewItems(CanvasItem canvas, float stationX, float railY, TrainSimulation sim, float scale, double maxDistance, bool stopped)
    {
        float w = canvas.GetViewportRect().Size.X;
        foreach (var item in _previewItems)
        {
            if (item.DistancePx > maxDistance) continue;
            float x = Mathf.Floor(stationX - (float)item.DistancePx);
            if (x > w + 120f * scale || x < -160f * scale) continue;
            switch (item.Kind)
            {
                case ArrivalPreview.Kind.DistanceSign: DrawDistanceSign(canvas, x, railY, sim.NextStationName, scale); break;
                case ArrivalPreview.Kind.OuterSignal: DrawSignal(canvas, x, railY, scale, 64f, new Color(1f, 0.78f, 0.25f)); break;
                case ArrivalPreview.Kind.HomeSignal:
                    DrawSignal(canvas, x, railY, scale, 76f, stopped ? new Color(0.95f, 0.25f, 0.20f) : new Color(0.40f, 0.95f, 0.55f));
                    break;
                case ArrivalPreview.Kind.LampPost: DrawLampPost(canvas, x, railY, scale); break;
                case ArrivalPreview.Kind.Warehouse: break; // 오너 피드백(2026-11-29): prop_warehouse 미표시
                case ArrivalPreview.Kind.PlatformFence: DrawFence(canvas, x - S(40, scale), railY, scale); break;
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

    private static void DrawSignal(CanvasItem canvas, float x, float railY, float scale, float heightDp, Color lamp)
    {
        var tex = ArtAssets.LoadWorldSprite("prop_signal");
        if (tex is not null)
        {
            Vector2 ts = tex.GetSize();
            float h = S(heightDp, scale);
            float w = h * (ts.X / MathF.Max(1f, ts.Y));
            var rect = new Rect2(Mathf.Floor(x - w * 0.45f), Mathf.Floor(railY - h), Mathf.Round(w), Mathf.Round(h));
            canvas.DrawTextureRect(tex, rect, tile: false);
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

    private static void DrawLampPost(CanvasItem canvas, float x, float railY, float scale)
    {
        var tex = ArtAssets.LoadWorldSprite("prop_lamp");
        if (tex is not null)
        {
            Vector2 ts = tex.GetSize();
            float h = S(62, scale);
            float w = h * (ts.X / MathF.Max(1f, ts.Y));
            var rect = new Rect2(Mathf.Floor(x - w * 0.65f), Mathf.Floor(railY - h), Mathf.Round(w), Mathf.Round(h));
            canvas.DrawCircle(new Vector2(rect.Position.X + rect.Size.X * 0.26f, rect.Position.Y + rect.Size.Y * 0.34f), 11f * scale, new Color(1f, 0.78f, 0.40f, 0.18f));
            canvas.DrawTextureRect(tex, rect, tile: false);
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

    private static void DrawWarehouse(CanvasItem canvas, float x, float railY, float scale)
    {
        var tex = ArtAssets.LoadWorldSprite("prop_warehouse");
        if (tex is not null)
        {
            Vector2 ts = tex.GetSize();
            float bh = S(58, scale);
            float bw = bh * (ts.X / MathF.Max(1f, ts.Y));
            canvas.DrawTextureRect(tex, new Rect2(Mathf.Floor(x), Mathf.Floor(railY - bh), Mathf.Round(bw), Mathf.Round(bh)), tile: false);
            return;
        }

        float w = S(96, scale), h = S(42, scale);
        canvas.DrawRect(new Rect2(x, railY - h, w, h), new Color(0.27f, 0.18f, 0.20f, 1f));
        canvas.DrawRect(new Rect2(x - S(4, scale), railY - h - S(8, scale), w + S(8, scale), S(9, scale)), new Color(0.20f, 0.16f, 0.22f, 1f));
        for (float yy = railY - h + S(6, scale); yy < railY - S(4, scale); yy += S(8, scale))
            canvas.DrawRect(new Rect2(x, yy, w, S(1, scale)), new Color(0.20f, 0.13f, 0.15f, 1f));
        canvas.DrawRect(new Rect2(x + S(12, scale), railY - S(26, scale), S(24, scale), S(26, scale)), new Color(0.15f, 0.12f, 0.15f, 1f));
        canvas.DrawRect(new Rect2(x + S(58, scale), railY - S(30, scale), S(14, scale), S(10, scale)), new Color(0.95f, 0.74f, 0.38f, 0.9f));
    }

    private static void DrawFence(CanvasItem canvas, float x, float railY, float scale)
    {
        var tex = ArtAssets.LoadWorldSprite("prop_fence");
        if (tex is not null)
        {
            Vector2 ts = tex.GetSize();
            float fh = S(22, scale);
            float fw = fh * (ts.X / MathF.Max(1f, ts.Y));
            canvas.DrawTextureRect(tex, new Rect2(Mathf.Floor(x), Mathf.Floor(railY - fh), Mathf.Round(fw), Mathf.Round(fh)), tile: false);
            return;
        }

        float w = S(40, scale), h = S(14, scale);
        for (float px = x; px <= x + w; px += S(8, scale))
            canvas.DrawRect(new Rect2(px, railY - h, S(2, scale), h), PreviewIron);
        canvas.DrawRect(new Rect2(x, railY - h + S(3, scale), w + S(2, scale), S(2, scale)), PreviewBrass);
        canvas.DrawRect(new Rect2(x, railY - S(5, scale), w + S(2, scale), S(2, scale)), PreviewIron);
    }

    /// <summary>원경 역 건물 실루엣(시계탑 + 양 날개). 원경 산등성이와 도시 실루엣 사이 깊이에 그린다(아래는 도시·안개 층이 가린다).</summary>
    private void DrawStationSilhouette(CanvasItem canvas, float ox, float railY, TrainSimulation sim, float scale)
    {
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        if (atStation)
            DrawSilhouetteAt(canvas, ox + SilhouetteRestX(scale), railY, scale, 1f);
        else if (_arrival.Active)
        {
            float x = (float)ArrivalPreview.SilhouetteX(_profile, _arrival.Tau, _silhouetteFactor, SilhouetteRestX(scale));
            float alpha = Mathf.Clamp((_animTime - _silhouetteStartTime) / 1.5f, 0f, 1f);
            DrawSilhouetteAt(canvas, ox + x, railY, scale, alpha);
        }
        if (_hasDepartingSilhouette)
            DrawSilhouetteAt(canvas, ox + _departingSilhouetteX, railY, scale, 1f);
    }

    private static void DrawSilhouetteAt(CanvasItem canvas, float x, float railY, float scale, float alpha)
    {
        if (alpha <= 0.01f) return;
        x = Mathf.Floor(x);
        var silTex = ArtAssets.LoadWorldSprite("station_silhouette_twilight");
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

    private static void DrawSingleStation(CanvasItem canvas, float stationX, float railY, float sw, string name, float scale)
    {
        var stationTex = ArtAssets.LoadWorldSprite("station_twilight");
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
            canvas.DrawTextureRect(stationTex, destRect, tile: false);

            // 상단 역명판은 스프라이트 프레임 위에 넉넉한 황동 테두리 박스를 얹어 한국어 역명이 가로·세로로 잘리지 않게 표시한다.
            var font = ArtAssets.LoadUiFont();
            int signFs = UiStyle.FontPx(9.5f, scale);
            float textW = font.GetStringSize(name, HorizontalAlignment.Left, -1, signFs).X;
            float signW = MathF.Max(destRect.Size.X * 0.34f, textW + 22f * scale);
            float signH = 20f * scale;
            float signX = destRect.Position.X + (destRect.Size.X - signW) * 0.5f;
            float signY = destRect.Position.Y + 1f * scale;
            var signRect = new Rect2(Mathf.Floor(signX), Mathf.Floor(signY), Mathf.Floor(signW), Mathf.Floor(signH));
            canvas.DrawRect(signRect, new Color(0.13f, 0.11f, 0.18f, 0.96f));
            canvas.DrawRect(signRect, new Color(0.80f, 0.62f, 0.32f, 0.95f), filled: false, width: Mathf.Max(1f, 1.4f * scale));
            canvas.DrawString(font, new Vector2(signRect.Position.X + 4f * scale, signRect.Position.Y + 14.5f * scale), name,
                HorizontalAlignment.Center, signRect.Size.X - 8f * scale, signFs, new Color(0.97f, 0.92f, 0.78f));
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
        var sign = new Rect2(stationX + sw * 0.22f, topY - 22f * scale, sw * 0.56f, 22f * scale);
        canvas.DrawRect(sign, new Color(0.14f, 0.12f, 0.18f, 0.98f));
        canvas.DrawRect(sign, brass, filled: false, width: Mathf.Max(1f, 1.5f * scale));
        canvas.DrawString(ArtAssets.LoadUiFont(), sign.Position + new Vector2(6f * scale, 15.5f * scale), name,
            HorizontalAlignment.Center, sign.Size.X - 12f * scale, UiStyle.FontPx(10.5f, scale), new Color(0.96f, 0.90f, 0.76f));
    }

    private static void DrawViaduct(CanvasItem canvas, float x, float railY, float w, float h, double scroll, float scale)
    {
        var viaductTex = ArtAssets.LoadWorldSprite("viaduct_twilight");
        if (viaductTex is not null)
        {
            Vector2 ts = viaductTex.GetSize();
            float tileH = Mathf.Max(h, 74f * scale);
            double tileW = Math.Max(64.0 * scale, tileH * (ts.X / MathF.Max(1f, ts.Y)));
            float shift = (float)(scroll - Math.Floor(scroll / tileW) * tileW);
            for (float vx = x - shift; vx < x + w + (float)tileW; vx += (float)tileW)
                canvas.DrawTextureRect(viaductTex, new Rect2(Mathf.Floor(vx), Mathf.Floor(railY), Mathf.Ceil((float)tileW), Mathf.Ceil(tileH)), tile: false);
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

    private void DrawSteamPuffs(CanvasItem canvas, float railY)
    {
        var f0 = ArtAssets.LoadWorldSprite("steam_puff_0");
        var f1 = ArtAssets.LoadWorldSprite("steam_puff_1");
        var f2 = ArtAssets.LoadWorldSprite("steam_puff_2");
        var f3 = ArtAssets.LoadWorldSprite("steam_puff_3");
        bool hasSprites = f0 is not null && f1 is not null && f2 is not null && f3 is not null;

        foreach (var p in _puffs)
        {
            float progress = Mathf.Clamp(p.Age / MathF.Max(0.01f, p.Life), 0f, 1f);
            float alpha = Mathf.Clamp(1f - progress, 0f, 1f) * (hasSprites ? 0.78f : 0.62f);
            if (hasSprites)
            {
                Texture2D frame = progress < 0.22f ? f0! : progress < 0.50f ? f1! : progress < 0.78f ? f2! : f3!;
                float s = Mathf.Round(p.Size * 1.95f);
                var rect = new Rect2(Mathf.Round(p.Pos.X - s * 0.5f), Mathf.Round(railY + p.Pos.Y - s * 0.5f), s, s);
                canvas.DrawTextureRect(frame, rect, tile: false, modulate: new Color(1f, 1f, 1f, alpha));
            }
            else
            {
                var col = new Color(0.95f, 0.90f, 0.84f, alpha);
                float s = Mathf.Round(p.Size);
                canvas.DrawRect(new Rect2(Mathf.Round(p.Pos.X - s * 0.5f), Mathf.Round(railY + p.Pos.Y - s * 0.5f), s, s), col);
            }
        }
    }

    private void DrawTrain(CanvasItem canvas, float startX, float totalW, float railY, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        bool hasSprites = ArtAssets.LoadTrainCar(ZoneType.Engine) is not null;
        float carH = (hasSprites ? 68f : 34f) * scale;
        float engineH = (hasSprites ? 86f : 34f) * scale;
        float gap = (hasSprites ? 1f : 6f) * scale;
        float wheelR = 6f * scale;

        _orderedCarsScratch.Clear();
        foreach (var entry in sim.OrderedCars())
            _orderedCarsScratch.Add(entry);

        // 스프라이트 적용 시 고속 수직 떨림(bob)을 제거해 레일 위를 묵직하고 안정적으로 주행하게 한다(2026-11-28 오너 실기 피드백).
        float bob = hasSprites ? 0f : (_speedFactor > 0.05f ? Mathf.Round(Mathf.Sin(_wheelPhase * 2f)) * 0.8f * scale : 0f);
        float baseY = hasSprites ? (railY - carH + 1f * scale + bob) : (railY - wheelR * 1.4f - carH + bob);
        float cursorX = startX;

        var brass = new Color(0.80f, 0.62f, 0.32f);
        var darkIron = new Color(0.14f, 0.13f, 0.18f);
        float prevEndX = 0f;

        for (int i = 0; i < _orderedCarsScratch.Count; i++)
        {
            var (zone, _, car) = _orderedCarsScratch[i];
            float w = GetCarRenderWidth(zone, hasSprites, scale);
            float buffLevel = (float)buffs[EconomyRules.ToKeyGroup(zone)].Level(now);
            Texture2D? sprite = hasSprites ? ArtAssets.LoadTrainCar(zone) : null;

            if (i > 0)
            {
                if (hasSprites)
                {
                    // 실제 인접 스프라이트 끝(prevEndX ~ cursorX)을 차체 안쪽까지 깊이 물리는 철제 연결기 + 하단 호스
                    float couplerY = railY - 13.5f * scale + bob;
                    float leftX = prevEndX - 5f * scale;
                    float rightX = cursorX + 5f * scale;
                    float linkW = Mathf.Max(4f * scale, rightX - leftX);
                    float midX = (leftX + rightX) * 0.5f;

                    // 아래쪽 처진 브레이크 호스
                    var hoseCol = new Color(0.17f, 0.14f, 0.20f, 1.0f);
                    var sag = new Vector2(midX, couplerY + 5.5f * scale);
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

            if (sprite is not null)
            {
                float targetH = zone == ZoneType.Engine ? engineH : carH;
                float drawY = railY - targetH + 1f * scale + bob;
                var destRect = new Rect2(Mathf.Round(cursorX), Mathf.Round(drawY), Mathf.Round(w), Mathf.Round(targetH));

                // 버프 활성 시 은은한 온기 하이라이트
                var look = TrainSkin.Active[zone];
                Color tint = Colors.White.Lerp(look.WindowLit.Lightened(0.45f), buffLevel * 0.14f);
                canvas.DrawTextureRect(sprite, destRect, tile: false, modulate: tint);
                TrainWheelAnimator.DrawAnimatedWheels(canvas, destRect, zone, _scroll, scale, tint);

                if (zone == ZoneType.Engine)
                {
                    // car_engine.png 실측 굴뚝 입구 정중앙(u = 0.7159)
                    _chimneyPos = new Vector2(destRect.Position.X + destRect.Size.X * 0.7159f, destRect.Position.Y + 2f * scale - railY);
                    _hasChimneyPos = true;

                    float beamAlpha = sim.MotionState == TrainMotionState.StalledOutOfFuel
                        ? 0.08f + 0.08f * Mathf.Sin(_animTime * 4f)
                        : 0.24f + buffLevel * 0.10f;
                    var lampOrigin = new Vector2(destRect.End.X - 10f * scale, destRect.Position.Y + destRect.Size.Y * 0.34f);
                    canvas.DrawPolygon(
                        new[]
                        {
                            lampOrigin,
                            lampOrigin + new Vector2(115f * scale, -14f * scale),
                            lampOrigin + new Vector2(115f * scale, 26f * scale),
                        },
                        new[] { new Color(1.0f, 0.85f, 0.45f, beamAlpha) });
                }
                prevEndX = destRect.End.X;
            }
            else if (zone == ZoneType.Engine)
            {
                DrawLocomotive(canvas, cursorX, baseY, w, carH, wheelR, buffLevel, sim.MotionState, scale, brass, darkIron);
                prevEndX = cursorX + w;
            }
            else
            {
                DrawCarriage(canvas, cursorX, baseY, w, carH, wheelR, zone, car.Level, buffLevel, scale, brass, darkIron);
                prevEndX = cursorX + w;
            }

            cursorX += w + gap;
        }

        float topBound = hasSprites ? (railY - engineH + bob) : (baseY - 16f * scale);
        float boundH = hasSprites ? (engineH + 4f * scale) : (carH + wheelR * 2.2f + 16f * scale);
        TrainBounds = new Rect2(startX - 4f * scale, topBound, totalW + 8f * scale, boundH);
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
