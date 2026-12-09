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
        return (float)Math.Sin(_animTime * 8.5f + couplerIndex * 1.8f) * 1.35f * scale * speedRatio;
    }

    private void DrawCarAmbientGlow(CanvasItem canvas, Rect2 destRect, ZoneType zone, float buffLevel, float scale)
    {
        float flicker = 0.78f + 0.22f * (float)Math.Sin(_animTime * 4.2f + (int)zone * 1.9f);
        float alpha = (0.07f + buffLevel * 0.11f) * flicker;

        switch (zone)
        {
            case ZoneType.Engine:
                DrawEngineCarAlive(canvas, destRect, buffLevel, scale);
                break;
            case ZoneType.Fuel:
                DrawFuelCarAlive(canvas, destRect, buffLevel, scale);
                break;
            case ZoneType.Inn:
                DrawInnCarAlive(canvas, destRect, buffLevel, scale);
                break;
            case ZoneType.Workshop:
                DrawWorkshopCarAlive(canvas, destRect, buffLevel, scale);
                break;
        }
    }

    /// <summary>
    /// 기관차(car_engine.png):
    /// - 운전실 창문 2개 내부 화실 불빛 일렁임 + 기관사 실루엣 + 느린 창문 빛 반사
    /// - 상단 황동 안전 밸브/기적에서 간헐적으로 새어 나오는 가는 압력 김
    /// - 황동 돔 2개 위를 은은하게 스치는 광택 반짝임 + 화실 하부 반사광
    /// </summary>
    private void DrawEngineCarAlive(CanvasItem canvas, Rect2 r, float buffLevel, float scale)
    {
        float flicker = 0.76f + 0.24f * (float)Math.Sin(_animTime * 5.2f);
        float alpha = (0.08f + buffLevel * 0.12f) * flicker;

        // 1) 화실 하부 레일 반사광(따뜻한 주황빛 명멸)
        var fireboxPos = new Vector2(r.Position.X + r.Size.X * 0.26f, r.End.Y - 9f * scale);
        float fr = (13f + buffLevel * 5f) * scale;
        canvas.DrawCircle(fireboxPos, fr, new Color(1.0f, 0.52f, 0.18f, alpha * 0.85f));
        canvas.DrawCircle(fireboxPos, fr * 0.45f, new Color(1.0f, 0.80f, 0.36f, alpha * 0.95f));

        // 2) 운전실 창문 2개(u=0.194, 0.280 / v=0.30..0.46): 화실 불빛 + 기관사 실루엣 + 느린 반사광
        float[] cabUs = { 0.194f, 0.280f };
        float cabTopY = r.Position.Y + r.Size.Y * 0.305f;
        float cabH = r.Size.Y * 0.155f;
        float cabW = r.Size.X * 0.060f;
        var cabSilCol = new Color(0.28f, 0.13f, 0.08f, 0.58f);

        for (int i = 0; i < cabUs.Length; i++)
        {
            float cx = r.Position.X + r.Size.X * cabUs[i];
            float wx = cx - cabW * 0.5f;
            var wRect = new Rect2(wx, cabTopY, cabW, cabH);

            // 화실 쪽에서 비치는 따뜻한 주황빛 호흡
            float cabPulse = 0.70f + 0.30f * (float)Math.Sin(_animTime * (4.8f + buffLevel * 3f) + i * 1.3f);
            canvas.DrawRect(wRect, new Color(1.0f, 0.68f, 0.26f, (0.09f + buffLevel * 0.11f) * cabPulse));

            // 오른쪽(앞쪽) 운전실 창문에 전방을 주시하며 가끔 움직이는 기관사 실루엣
            if (i == 1)
            {
                float lean = (float)Math.Sin(_animTime * 1.4f) > 0.65f ? 1.1f * scale : 0f;
                float headR = MathF.Max(1.4f, 1.9f * scale);
                float sx = cx + 0.5f * scale + lean * 0.4f;
                float sy = cabTopY + cabH * 0.46f + lean * 0.35f;
                canvas.DrawCircle(new Vector2(sx, sy), headR, cabSilCol);
                canvas.DrawRect(new Rect2(sx - headR * 1.15f, sy + headR * 0.7f, headR * 2.3f, cabTopY + cabH - (sy + headR * 0.7f)), cabSilCol);
            }

            DrawWindowGlintSlide(canvas, wRect, 0.05f + i * 0.06f, scale, new Color(1.0f, 0.94f, 0.78f, 0.24f));
        }

        // 3) 상단 황동 안전 밸브/기적(u=0.408, v=0.085)에서 간헐적으로 피어오르는 가는 압력 김
        float valveCycle = (float)((_animTime * (0.22f + buffLevel * 0.18f)) % 1.0);
        if (valveCycle < 0.32f)
        {
            float vt = valveCycle / 0.32f; // 0..1
            var valveOrigin = new Vector2(r.Position.X + r.Size.X * 0.408f, r.Position.Y + r.Size.Y * 0.085f);
            float windDrift = LastSpeedPx > 4f * scale ? -vt * 12f * scale : -vt * 2f * scale;
            for (int w = 0; w < 3; w++)
            {
                float wt = Mathf.Clamp(vt - w * 0.16f, 0f, 1f);
                if (wt <= 0f) continue;
                float wx = valveOrigin.X + windDrift * wt - w * 1.4f * scale;
                float wy = valveOrigin.Y - wt * (10f + w * 2.5f) * scale;
                float ws = (1.6f + wt * 2.4f) * scale;
                float wa = Mathf.Sin(wt * MathF.PI) * 0.48f;
                canvas.DrawRect(new Rect2(Mathf.Round(wx - ws * 0.5f), Mathf.Round(wy - ws * 0.5f), Mathf.Round(ws), Mathf.Round(ws)),
                    new Color(0.96f, 0.94f, 0.90f, wa));
            }
        }

        // 4) 황동 돔 2개(u=0.408, 0.568) 위를 천천히 스치는 금속 광택 반짝임
        if (LastSpeedPx > 6f * scale)
        {
            float[] domeUs = { 0.408f, 0.568f };
            for (int d = 0; d < domeUs.Length; d++)
            {
                float gp = (float)(((_animTime * 0.16f) + d * 0.28f) % 1.0);
                if (gp > 0.16f) continue;
                float gt = gp / 0.16f;
                float gx = r.Position.X + r.Size.X * (domeUs[d] + 0.028f - gt * 0.056f);
                float gy = r.Position.Y + r.Size.Y * (d == 0 ? 0.24f : 0.26f);
                float ga = Mathf.Sin(gt * MathF.PI) * 0.42f;
                canvas.DrawRect(new Rect2(Mathf.Round(gx), Mathf.Round(gy), MathF.Max(1.4f, 2f * scale), MathF.Round(7f * scale)),
                    new Color(1.0f, 0.96f, 0.80f, ga));
            }
        }
    }

    /// <summary>
    /// 연료실(car_fuel.png): 둥근 화구 2개 내부 일렁이는 도트 불꽃 + 후미 바람에 펄럭이는 작은 신호 깃발.
    /// </summary>
    private void DrawFuelCarAlive(CanvasItem canvas, Rect2 r, float buffLevel, float scale)
    {
        float speedNorm = Mathf.Clamp(LastSpeedPx / MathF.Max(1f, 55f * scale), 0f, 1.2f);
        float px = MathF.Max(1.2f, Mathf.Round(1.6f * scale));

        // 1) 둥근 화구 2개(u=0.355, 0.662 / v=0.460) 안에서 살아 움직이는 도트 불꽃
        float[] portUs = { 0.355f, 0.662f };
        for (int p = 0; p < portUs.Length; p++)
        {
            var center = new Vector2(r.Position.X + r.Size.X * portUs[p], r.Position.Y + r.Size.Y * 0.465f);
            float rad = r.Size.Y * 0.068f;
            double phase = _animTime * (7.5f + buffLevel * 4.0f) + p * 2.4f;
            float flamePulse = 0.65f + 0.35f * (float)Math.Sin(phase);

            // 화구 외곽 은은한 열기 반사
            canvas.DrawCircle(center, rad * 1.45f, new Color(1.0f, 0.46f, 0.12f, (0.14f + buffLevel * 0.10f) * flamePulse));

            // 3갈래 도트 불꽃 혀(위아래로 춤춤)
            for (int t = -1; t <= 1; t++)
            {
                float tongueH = rad * (0.55f + 0.42f * (float)Math.Sin(phase * 1.3f + t * 1.6f) + buffLevel * 0.18f);
                float tx = center.X + t * (rad * 0.38f) + (float)Math.Sin(phase + t) * 0.8f * scale;
                float ty = center.Y + rad * 0.48f - tongueH;
                canvas.DrawRect(new Rect2(Mathf.Round(tx - px * 0.6f), Mathf.Round(ty), px * 1.2f, tongueH),
                    new Color(1.0f, 0.82f, 0.28f, 0.68f));
                canvas.DrawRect(new Rect2(Mathf.Round(tx - px * 0.35f), Mathf.Round(ty + tongueH * 0.35f), px * 0.7f, tongueH * 0.65f),
                    new Color(1.0f, 0.96f, 0.72f, 0.78f));
            }
        }

        // 2) 연료실 후미(좌측 상단) 바람에 펄럭이는 황동대 + 붉은 신호 깃발
        float poleX = Mathf.Round(r.Position.X + r.Size.X * 0.105f);
        float poleBaseY = Mathf.Round(r.Position.Y + r.Size.Y * 0.21f);
        float poleH = Mathf.Round(13f * scale);
        canvas.DrawRect(new Rect2(poleX, poleBaseY - poleH, MathF.Max(1.2f, 1.4f * scale), poleH), new Color(0.76f, 0.58f, 0.30f, 0.95f));

        int segs = 5;
        float segW = MathF.Max(1.5f, 2.2f * scale);
        float flagH = MathF.Max(3f, 4.4f * scale);
        float flutterFreq = 4.0f + speedNorm * 11.0f;
        float flutterAmp = (0.55f + speedNorm * 1.55f) * scale;
        for (int s = 0; s < segs; s++)
        {
            float frac = (s + 1f) / segs;
            float waveY = (float)Math.Sin(_animTime * flutterFreq - s * 0.95f) * flutterAmp * frac;
            float dropY = (1f - MathF.Min(1f, speedNorm)) * frac * 2.2f * scale; // 정차 시 살짝 처짐
            float fx = poleX - (s + 1) * segW;
            float fy = poleBaseY - poleH + 1f * scale + waveY + dropY;
            float h = flagH * (1f - frac * 0.22f);
            Color flagCol = s % 2 == 0 ? new Color(0.84f, 0.26f, 0.22f, 0.95f) : new Color(0.72f, 0.20f, 0.18f, 0.95f);
            canvas.DrawRect(new Rect2(Mathf.Round(fx), Mathf.Round(fy), MathF.Ceiling(segW), MathF.Round(h)), flagCol);
        }
    }

    /// <summary>
    /// 여관 객차(car_inn.png): 아치 창문 3개 내부의 흔들리는 천장 랜턴 + 움직이는 승객 실루엣 + 창문 빛 반사 슬라이드.
    /// </summary>
    private void DrawInnCarAlive(CanvasItem canvas, Rect2 r, float buffLevel, float scale)
    {
        float speedNorm = Mathf.Clamp(LastSpeedPx / MathF.Max(1f, 55f * scale), 0f, 1.2f);
        float[] winCenterUs = { 0.305f, 0.500f, 0.698f };
        float winTopY = r.Position.Y + r.Size.Y * 0.305f;
        float winBotY = r.Position.Y + r.Size.Y * 0.545f;
        float winH = winBotY - winTopY;
        float winW = r.Size.X * 0.132f;

        // 1) 창문 안쪽 승객 실루엣(3개 창문 중 하나를 천천히 오가거나 창밖을 바라보며 고개 끄덕임)
        float walkCycle = (float)((_animTime * 0.12f) % 1.0); // ~8.3초 주기
        int activeWin = (int)(_animTime * 0.11f) % 3;
        var silCol = new Color(0.32f, 0.16f, 0.10f, 0.55f);
        for (int i = 0; i < 3; i++)
        {
            float cx = r.Position.X + r.Size.X * winCenterUs[i];
            float wx = cx - winW * 0.5f;

            // 은은한 가스등 숨쉬기
            float glowPulse = 0.72f + 0.28f * (float)Math.Sin(_animTime * 3.8f + i * 2.1f);
            canvas.DrawRect(new Rect2(wx, winTopY, winW, winH),
                new Color(1.0f, 0.85f, 0.42f, (0.06f + buffLevel * 0.09f) * glowPulse));

            // 흔들리는 천장 랜턴(상단 중앙에서 진자 운동)
            float swing = (float)Math.Sin(_animTime * (2.6f + speedNorm * 2.2f) + i * 1.4f) * (1.2f + speedNorm * 1.4f) * scale;
            var hook = new Vector2(cx, winTopY + 1f * scale);
            var bulb = new Vector2(cx + swing, winTopY + winH * 0.28f);
            canvas.DrawLine(hook, bulb, new Color(0.28f, 0.18f, 0.12f, 0.75f), MathF.Max(1f, scale));
            canvas.DrawCircle(bulb, 2.2f * scale, new Color(1.0f, 0.96f, 0.74f, 0.75f * glowPulse));

            // 앉아 있거나 지나가는 승객 실루엣(창문마다 다른 리듬으로 고개/어깨 미세 움직임)
            if (i == activeWin)
            {
                float shiftX = (walkCycle - 0.5f) * winW * 0.55f;
                float bobY = Mathf.Abs((float)Math.Sin(_animTime * 4.5f)) * 1.0f * scale;
                float sx = cx + shiftX;
                float headR = MathF.Max(1.6f, 2.2f * scale);
                canvas.DrawCircle(new Vector2(sx, winBotY - winH * 0.34f - bobY), headR, silCol);
                canvas.DrawRect(new Rect2(sx - headR * 1.3f, winBotY - winH * 0.24f - bobY * 0.5f, headR * 2.6f, winH * 0.24f), silCol);
            }
            else if (i == (activeWin + 1) % 3)
            {
                // 창가에 앉아 가끔 고개를 끄덕이는 승객
                float nod = (float)Math.Sin(_animTime * 1.8f + i) > 0.7f ? 0.9f * scale : 0f;
                float sx = cx + (i == 0 ? -winW * 0.12f : winW * 0.12f);
                float headR = MathF.Max(1.5f, 2.0f * scale);
                canvas.DrawCircle(new Vector2(sx, winBotY - winH * 0.28f + nod), headR, new Color(silCol.R, silCol.G, silCol.B, 0.42f));
                canvas.DrawRect(new Rect2(sx - headR * 1.2f, winBotY - winH * 0.19f, headR * 2.4f, winH * 0.19f), new Color(silCol.R, silCol.G, silCol.B, 0.42f));
            }

            // 2) 주행 중 창문 유리를 앞→뒤로 은은하게 스쳐 지나가는 빛 반사 슬라이드
            DrawWindowGlintSlide(canvas, new Rect2(wx, winTopY, winW, winH), i * 0.08f, scale, new Color(1.0f, 0.96f, 0.82f, 0.24f));
        }
    }

    /// <summary>
    /// 공방(car_workshop.png): 측면 맞물린 4개 황동 톱니바퀴 실제 회전 + 청록색 창문 작업 불꽃 + 빛 반사 슬라이드.
    /// </summary>
    private void DrawWorkshopCarAlive(CanvasItem canvas, Rect2 r, float buffLevel, float scale)
    {
        float gearSpeed = (0.85f + buffLevel * 1.65f) * (LastSpeedPx > 2f * scale ? 1.35f : 0.65f);
        double baseAngle = _animTime * gearSpeed;

        // 1) car_workshop.png 측면의 4개 맞물린 톱니바퀴(u, v, 반지름 비율, 회전 방향/기어비)
        (float u, float v, float rFrac, float dirRatio)[] gears =
        {
            (0.388f, 0.340f, 0.088f,  1.00f), // 상단 큰 톱니
            (0.350f, 0.485f, 0.052f, -1.65f), // 좌측 중 톱니(역방향)
            (0.436f, 0.485f, 0.064f, -1.35f), // 우측 중 톱니(역방향)
            (0.390f, 0.562f, 0.036f,  2.20f), // 하단 소 톱니(정방향)
        };

        var darkBg = new Color(0.14f, 0.16f, 0.15f, 0.72f);
        var brassRim = new Color(0.74f, 0.56f, 0.30f, 0.92f);
        var brassSpoke = new Color(0.92f, 0.76f, 0.44f, 0.92f);
        var hubCol = new Color(0.28f, 0.21f, 0.14f, 0.95f);

        for (int g = 0; g < gears.Length; g++)
        {
            var (u, v, rFrac, dirRatio) = gears[g];
            var center = new Vector2(r.Position.X + r.Size.X * u, r.Position.Y + r.Size.Y * v);
            float rad = r.Size.Y * rFrac;
            float angle = (float)((baseAngle * dirRatio) % Math.Tau); // sin·cos 주기라 위상 튐 없음

            // 내부를 살짝 덮고 회전하는 스포크 + 외곽 회전 톱니 하이라이트를 그려 회전이 또렷하게 보이게 함
            canvas.DrawCircle(center, rad * 0.74f, darkBg);
            int spokes = g == 0 ? 4 : 3;
            for (int s = 0; s < spokes; s++)
            {
                float a = angle + s * (MathF.Tau / spokes);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                canvas.DrawLine(center - dir * (rad * 0.68f), center + dir * (rad * 0.68f), brassSpoke, MathF.Max(1.1f, 1.3f * scale));
            }
            // 외곽 치형 반짝임 점(회전 방향 인지)
            int teeth = g == 0 ? 8 : 6;
            float toothPx = MathF.Max(1.1f, 1.3f * scale);
            for (int t = 0; t < teeth; t++)
            {
                float a = angle + t * (MathF.Tau / teeth);
                var pt = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (rad * 0.95f);
                canvas.DrawRect(new Rect2(pt.X - toothPx * 0.5f, pt.Y - toothPx * 0.5f, toothPx, toothPx), brassRim);
            }
            canvas.DrawCircle(center, MathF.Max(1.3f, rad * 0.26f), hubCol);
        }

        // 2) 청록색 공방 창문 3개(u=0.255, 0.535, 0.745): 간헐적 작업 불꽃(용접/조율) + 빛 반사 슬라이드
        (float u, float wFrac)[] wins =
        {
            (0.255f, 0.088f),
            (0.535f, 0.092f),
            (0.745f, 0.165f),
        };
        float winTopY = r.Position.Y + r.Size.Y * 0.275f;
        float winH = r.Size.Y * 0.240f;

        for (int i = 0; i < wins.Length; i++)
        {
            float ww = r.Size.X * wins[i].wFrac;
            float wx = r.Position.X + r.Size.X * wins[i].u - ww * 0.5f;
            var wRect = new Rect2(wx, winTopY, ww, winH);

            // 공방 내부 용접/조율 불꽃(가운데·우측 창문에서 주기적으로 짧게 번쩍임)
            float arcWave = (float)Math.Sin(_animTime * (5.2f + i * 2.7f) + i * 1.9f) * (float)Math.Sin(_animTime * 1.3f + i);
            if (arcWave > 0.76f)
            {
                float intensity = (arcWave - 0.76f) / 0.24f;
                var sparkOrigin = new Vector2(wx + ww * 0.55f, winTopY + winH * 0.66f);
                canvas.DrawRect(wRect, new Color(0.58f, 1.0f, 0.92f, 0.22f * intensity));
                canvas.DrawCircle(sparkOrigin, 3.2f * scale * intensity, new Color(1.0f, 0.98f, 0.80f, 0.85f * intensity));
            }
            else if (buffLevel > 0.05f)
            {
                canvas.DrawRect(wRect, new Color(0.45f, 0.98f, 0.86f, buffLevel * 0.14f));
            }

            DrawWindowGlintSlide(canvas, wRect, 0.25f + i * 0.07f, scale, new Color(0.86f, 1.0f, 0.96f, 0.22f));
        }
    }

    /// <summary>
    /// 주행 중 객차 창문 유리를 앞(우)→뒤(좌)로 천천히, 간헐적으로 스쳐 지나가는 빛 반사 슬라이드.
    /// </summary>
    private void DrawWindowGlintSlide(CanvasItem canvas, Rect2 winRect, float phaseOffset, float scale, Color glintColor)
    {
        if (LastSpeedPx < 8f * scale)
            return;

        // 약 5~8.5초 간격으로 드물게 발생하고, 통과 시간도 약 0.9~1.5초로 느리고 부드럽게 이동
        float cycleSec = Mathf.Clamp(440f * scale / MathF.Max(10f, LastSpeedPx), 5.0f, 8.5f);
        float p = (float)(((_animTime / cycleSec) + phaseOffset) % 1.0);
        const float activeWindow = 0.18f;
        if (p > activeWindow)
            return;

        float t = p / activeWindow; // 0(우측 끝) -> 1(좌측 끝)
        float bandW = MathF.Max(2.2f, winRect.Size.X * 0.24f);
        float gx = Mathf.Lerp(winRect.End.X - bandW * 0.3f, winRect.Position.X - bandW * 0.7f, t);
        float x0 = Mathf.Clamp(gx, winRect.Position.X, winRect.End.X);
        float x1 = Mathf.Clamp(gx + bandW, winRect.Position.X, winRect.End.X);
        if (x1 - x0 < 0.8f)
            return;

        float fade = Mathf.Sin(t * MathF.PI);
        var col = new Color(glintColor.R, glintColor.G, glintColor.B, glintColor.A * fade);
        canvas.DrawRect(new Rect2(x0, winRect.Position.Y + 1f * scale, x1 - x0, winRect.Size.Y - 2f * scale), col);
    }

    /// <summary>
    /// 다층 Vertex Color 전조등 빛줄기(1-A):
    /// 단색 삼각형 대신 외곽 산란광·중간 황금 콘·중심 크림 코어를 원거리 알파 0으로 부드럽게 페이드아웃하고,
    /// 램프 렌즈 도트 글로우와 빛줄기 속 부유 먼지 입자를 얹는다.
    /// </summary>
    private void DrawHeadlightBeam(CanvasItem canvas, Rect2 engineRect, TrainMotionState motion, float buffLevel, float scale)
    {
        float baseAlpha = motion == TrainMotionState.StalledOutOfFuel
            ? 0.08f + 0.07f * (float)Math.Sin(_animTime * 4.5f)
            : (0.24f + buffLevel * 0.10f) * (0.94f + 0.06f * (float)Math.Sin(_animTime * 3.1f));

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
            double drift = LastSpeedPx > 2f * scale ? _animTime * 0.45f : _animTime * 0.10f;
            float moteSize = Mathf.Max(1.2f, Mathf.Round(1.5f * scale));
            for (int m = 0; m < 6; m++)
            {
                float u = 1f - (float)((drift + m * 0.173f) % 0.88 + 0.08); // 0.04..0.92
                float v = (float)Math.Sin(_animTime * (1.2f + m * 0.35f) + m * 2.1f) * 0.55f;
                float mx = origin.X + u * 116f * scale;
                float halfSpread = Mathf.Lerp(3f, 20f, u) * scale;
                float my = origin.Y + u * 6f * scale + v * halfSpread;
                float moteAlpha = baseAlpha * (1f - u) * (0.55f + 0.45f * (float)Math.Sin(_animTime * 3.5f + m * 1.7f));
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
