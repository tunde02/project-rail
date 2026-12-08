using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 외부 주행 뷰의 동적 비주얼 디테일:
/// - 다층 Vertex Color 전조등 빛줄기 + 램프 글로우 + 빛 속 부유 먼지
/// - 선로 이음매 서스펜션 파동(앞→뒤 칸 시차 micro-dip)
/// - 기관차 하부 실린더 증기, 제동 스파크, 굴뚝 불티(Ember), 연결기 호스 흔들림, 화실·창문 가스등 일렁임
/// </summary>
public sealed partial class ExteriorView
{
    private struct SparkParticle
    {
        public Vector2 Pos; // x: 창 로컬, y: 레일 기준 상대
        public Vector2 Vel;
        public float Age;
        public float Life;
        public float Size;
        public Color Color;
        public bool Gravity;
    }

    private struct CylinderSteam
    {
        public Vector2 Pos; // x: 창 로컬, y: 레일 기준 상대
        public Vector2 Vel;
        public float Age;
        public float Life;
        public float Size;
    }

    private readonly List<SparkParticle> _sparks = new(32);
    private readonly List<CylinderSteam> _cylPuffs = new(20);
    private Vector2 _cylinderPos; // 기관차 하부 실린더 배출구(레일 상대 Y)
    private bool _hasCylinderPos;
    private float _cylVentCooldown;
    private float _sparkTimer;
    private float _prevWheelCycle;

    private void ClearDynamicEffects()
    {
        _sparks.Clear();
        _cylPuffs.Clear();
        _hasCylinderPos = false;
    }

    private void UpdateDynamicEffects(float dt, TrainSimulation sim, float scale, float speedPx, bool running)
    {
        // 1) 하부 실린더 증기 업데이트
        for (int i = _cylPuffs.Count - 1; i >= 0; i--)
        {
            var c = _cylPuffs[i];
            c.Age += dt;
            if (c.Age >= c.Life)
            {
                _cylPuffs.RemoveAt(i);
                continue;
            }
            c.Pos += c.Vel * dt;
            c.Vel.X -= (speedPx * 0.55f + 16f * scale) * dt;
            c.Vel.Y -= 4f * scale * dt;
            c.Size += 9f * scale * dt;
            _cylPuffs[i] = c;
        }

        // 바퀴 회전 위상(π 주기 = 피스톤 왕복 반주기)에 맞춰 칙-칙- 하부 증기 분출
        if (_cylVentCooldown > 0f)
            _cylVentCooldown = Mathf.Max(0f, _cylVentCooldown - dt);

        float wheelCycle = Mathf.Floor(_wheelPhase / MathF.PI);
        bool strokeTriggered = running && wheelCycle != _prevWheelCycle;
        _prevWheelCycle = wheelCycle;

        if (_hasCylinderPos && _cylPuffs.Count < 18 && _cylVentCooldown <= 0f)
        {
            bool burst = _departBurstTimer > 0f;
            if (burst || (strokeTriggered && speedPx > 10f * scale))
            {
                _cylVentCooldown = burst ? 0.14f : 0.28f;
                int count = burst ? 2 : 1;
                for (int k = 0; k < count; k++)
                {
                    _cylPuffs.Add(new CylinderSteam
                    {
                        Pos = _cylinderPos + new Vector2(((float)_rng.NextDouble() - 0.5f) * 3f * scale, ((float)_rng.NextDouble() - 0.5f) * 2f * scale),
                        Vel = new Vector2((-28f - (float)_rng.NextDouble() * 18f) * scale, (3f - (float)_rng.NextDouble() * 8f) * scale),
                        Age = 0f,
                        Life = burst ? 0.55f : 0.42f,
                        Size = (burst ? 4.2f : 3.0f) * scale,
                    });
                }
            }
        }

        // 2) 스파크 & 굴뚝 불티 업데이트
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            s.Age += dt;
            if (s.Age >= s.Life)
            {
                _sparks.RemoveAt(i);
                continue;
            }
            s.Pos += s.Vel * dt;
            if (s.Gravity)
                s.Vel.Y += 95f * scale * dt;
            else
                s.Vel.X -= (speedPx * 0.42f + 8f * scale) * dt;
            _sparks[i] = s;
        }

        // 3) 정류장 감속(제동) 구간 바퀴 아래 황금색 스파크 생성
        bool braking = running && sim.DistanceProgress > 0.5 && _snapshot.SpeedFactor < 0.72 && _snapshot.SpeedFactor > 0.08;
        _sparkTimer += dt;
        if (braking && _sparkTimer >= 0.055f && _sparks.Count < 28 && TrainBounds.Size.X > 10f)
        {
            _sparkTimer = 0f;
            float wheelX = TrainBounds.Position.X + TrainBounds.Size.X * (0.20f + (float)_rng.NextDouble() * 0.68f);
            _sparks.Add(new SparkParticle
            {
                Pos = new Vector2(wheelX, -1.5f * scale),
                Vel = new Vector2((-speedPx * 0.45f - 28f - (float)_rng.NextDouble() * 32f) * scale, (-14f - (float)_rng.NextDouble() * 24f) * scale),
                Age = 0f,
                Life = 0.22f + (float)_rng.NextDouble() * 0.18f,
                Size = (1.5f + (float)_rng.NextDouble() * 1.1f) * scale,
                Color = _rng.NextDouble() < 0.45 ? new Color(1.0f, 0.94f, 0.65f, 1f) : new Color(1.0f, 0.66f, 0.26f, 1f),
                Gravity = true,
            });
        }
    }

    private void TrySpawnChimneyEmber(Vector2 chimney, float scale, bool running)
    {
        if (!running || _sparks.Count >= 28 || _rng.NextDouble() > 0.28)
            return;

        _sparks.Add(new SparkParticle
        {
            Pos = chimney + new Vector2(((float)_rng.NextDouble() - 0.5f) * 3f * scale, 0f),
            Vel = new Vector2((-10f - (float)_rng.NextDouble() * 16f) * scale, (-28f - (float)_rng.NextDouble() * 18f) * scale),
            Age = 0f,
            Life = 0.65f + (float)_rng.NextDouble() * 0.45f,
            Size = (1.4f + (float)_rng.NextDouble() * 0.9f) * scale,
            Color = new Color(1.0f, 0.62f, 0.22f, 1f),
            Gravity = false,
        });
    }

    /// <summary>
    /// 선로 이음매 서스펜션 파동: 약 190dp 간격의 이음매를 지날 때 앞 칸(기관차)부터 뒤 칸으로
    /// 시차를 두고 1px만 살짝 내려앉았다 복원되는 묵직한 리듬을 만든다.
    /// </summary>
    private float ComputeCarJointDip(int carIndexFromFront, float scale)
    {
        if (LastSpeedPx < 6f * scale)
            return 0f;

        double jointSpanPx = 190.0 * scale;
        double phasePx = (_scroll - carIndexFromFront * 36.0 * scale) % jointSpanPx;
        if (phasePx < 0.0) phasePx += jointSpanPx;

        double pulseWidthPx = 20.0 * scale;
        if (phasePx >= pulseWidthPx)
            return 0f;

        float t = (float)(phasePx / pulseWidthPx); // 0..1
        float wave = Mathf.Sin(t * MathF.PI);
        float speedWeight = Mathf.Clamp(LastSpeedPx / (45f * scale), 0.35f, 1f);
        return Mathf.Round(wave * speedWeight * 1.15f * scale);
    }

    private float ComputeHoseSway(int couplerIndex, float scale)
    {
        if (LastSpeedPx < 4f * scale)
            return 0f;
        float speedRatio = Mathf.Clamp(LastSpeedPx / (65f * scale), 0.2f, 1.0f);
        return Mathf.Sin(_animTime * 8.5f + couplerIndex * 1.8f) * 1.35f * scale * speedRatio;
    }

    private void DrawCarAmbientGlow(CanvasItem canvas, Rect2 destRect, ZoneType zone, float buffLevel, float scale)
    {
        float flicker = 0.78f + 0.22f * Mathf.Sin(_animTime * 4.2f + (int)zone * 1.9f);
        float alpha = (0.07f + buffLevel * 0.11f) * flicker;

        if (zone == ZoneType.Engine)
        {
            // 기관차 화실 하부 레일 반사광(따뜻한 주황빛 명멸)
            var fireboxPos = new Vector2(destRect.Position.X + destRect.Size.X * 0.26f, destRect.End.Y - 9f * scale);
            float r = (13f + buffLevel * 5f) * scale;
            canvas.DrawCircle(fireboxPos, r, new Color(1.0f, 0.52f, 0.18f, alpha * 0.85f));
            canvas.DrawCircle(fireboxPos, r * 0.45f, new Color(1.0f, 0.80f, 0.36f, alpha * 0.95f));
            return;
        }

        // 객차·연료실·공방 창문 가스등 은은한 온기 일렁임
        Color warm = TrainSkin.Active[zone].WindowLit;
        float winY = destRect.Position.Y + destRect.Size.Y * 0.44f;
        float winH = destRect.Size.Y * 0.22f;
        float winW = destRect.Size.X * 0.62f;
        var winGlow = new Rect2(destRect.Position.X + destRect.Size.X * 0.19f, winY, winW, winH);
        canvas.DrawRect(winGlow, new Color(warm.R, warm.G, warm.B, alpha * 0.55f));
    }

    /// <summary>
    /// 다층 Vertex Color 전조등 빛줄기(1-A):
    /// 단색 삼각형 대신 외곽 산란광·중간 황금 콘·중심 크림 코어를 원거리 알파 0으로 부드럽게 페이드아웃하고,
    /// 램프 렌즈 도트 글로우와 빛줄기 속 부유 먼지 입자를 얹는다.
    /// </summary>
    private void DrawHeadlightBeam(CanvasItem canvas, Rect2 engineRect, TrainMotionState motion, float buffLevel, float scale)
    {
        float baseAlpha = motion == TrainMotionState.StalledOutOfFuel
            ? 0.08f + 0.07f * Mathf.Sin(_animTime * 4.5f)
            : (0.24f + buffLevel * 0.10f) * (0.94f + 0.06f * Mathf.Sin(_animTime * 3.1f));

        var origin = new Vector2(engineRect.End.X - 10f * scale, engineRect.Position.Y + engineRect.Size.Y * 0.34f);

        // 1) 넓은 외곽 산란광
        DrawFadedBeamCone(
            canvas, origin,
            lengthPx: 148f * scale, topOffsetPx: -26f * scale, bottomOffsetPx: 40f * scale,
            nearColor: new Color(1.0f, 0.78f, 0.36f, baseAlpha * 0.42f));

        // 2) 중간 황금빛 주 광선
        DrawFadedBeamCone(
            canvas, origin,
            lengthPx: 124f * scale, topOffsetPx: -14f * scale, bottomOffsetPx: 26f * scale,
            nearColor: new Color(1.0f, 0.87f, 0.48f, baseAlpha * 0.78f));

        // 3) 좁은 중심 크림 코어
        DrawFadedBeamCone(
            canvas, origin,
            lengthPx: 82f * scale, topOffsetPx: -5f * scale, bottomOffsetPx: 11f * scale,
            nearColor: new Color(1.0f, 0.96f, 0.78f, baseAlpha * 0.92f));

        // 4) 램프 렌즈 앞 다층 글로우(도트 톤)
        canvas.DrawCircle(origin, 11f * scale, new Color(1.0f, 0.82f, 0.40f, baseAlpha * 0.55f));
        canvas.DrawCircle(origin, 5.5f * scale, new Color(1.0f, 0.92f, 0.62f, Mathf.Min(0.85f, baseAlpha * 1.4f)));
        float corePx = Mathf.Max(2f, Mathf.Round(2.6f * scale));
        canvas.DrawRect(new Rect2(Mathf.Round(origin.X - corePx * 0.5f), Mathf.Round(origin.Y - corePx * 0.5f), corePx, corePx),
            new Color(1.0f, 0.98f, 0.88f, Mathf.Min(0.95f, baseAlpha * 2.1f)));

        // 5) 빛줄기 안 부유 먼지 입자(주행 시 뒤로 천천히 흐름)
        if (baseAlpha > 0.10f)
        {
            float drift = LastSpeedPx > 2f * scale ? _animTime * 0.45f : _animTime * 0.10f;
            float moteSize = Mathf.Max(1.2f, Mathf.Round(1.5f * scale));
            for (int m = 0; m < 6; m++)
            {
                float u = 1f - ((drift + m * 0.173f) % 0.88f + 0.08f); // 0.04..0.92
                float v = Mathf.Sin(_animTime * (1.2f + m * 0.35f) + m * 2.1f) * 0.55f;
                float mx = origin.X + u * 116f * scale;
                float halfSpread = Mathf.Lerp(3f, 20f, u) * scale;
                float my = origin.Y + u * 6f * scale + v * halfSpread;
                float moteAlpha = baseAlpha * (1f - u) * (0.55f + 0.45f * Mathf.Sin(_animTime * 3.5f + m * 1.7f));
                canvas.DrawRect(new Rect2(Mathf.Round(mx), Mathf.Round(my), moteSize, moteSize),
                    new Color(1.0f, 0.95f, 0.74f, moteAlpha));
            }
        }
    }

    private static void DrawFadedBeamCone(
        CanvasItem canvas, Vector2 origin, float lengthPx, float topOffsetPx, float bottomOffsetPx, Color nearColor)
    {
        var farColor = new Color(nearColor.R, nearColor.G, nearColor.B, 0f);
        var pts = new[]
        {
            origin + new Vector2(0f, -1.8f),
            origin + new Vector2(lengthPx, topOffsetPx),
            origin + new Vector2(lengthPx, bottomOffsetPx),
            origin + new Vector2(0f, 1.8f),
        };
        var cols = new[] { nearColor, farColor, farColor, nearColor };
        canvas.DrawPolygon(pts, cols);
    }

    private void DrawDynamicParticles(CanvasItem canvas, float railY)
    {
        // 1) 기관차 하부 실린더 증기
        foreach (var c in _cylPuffs)
        {
            float t = Mathf.Clamp(c.Age / MathF.Max(0.01f, c.Life), 0f, 1f);
            float alpha = (1f - t) * (1f - t) * 0.52f;
            float s = Mathf.Round(c.Size);
            var col = new Color(0.95f, 0.92f, 0.86f, alpha);
            canvas.DrawRect(new Rect2(Mathf.Round(c.Pos.X - s * 0.5f), Mathf.Round(railY + c.Pos.Y - s * 0.5f), s, s), col);
        }

        // 2) 제동 스파크 & 굴뚝 불티
        foreach (var sp in _sparks)
        {
            float t = Mathf.Clamp(sp.Age / MathF.Max(0.01f, sp.Life), 0f, 1f);
            float alpha = Mathf.Clamp(1f - t * t, 0f, 1f);
            float s = Mathf.Max(1.2f, Mathf.Round(sp.Size));
            var col = new Color(sp.Color.R, sp.Color.G, sp.Color.B, alpha);
            canvas.DrawRect(new Rect2(Mathf.Round(sp.Pos.X - s * 0.5f), Mathf.Round(railY + sp.Pos.Y - s * 0.5f), s, s), col);
        }
    }
}
