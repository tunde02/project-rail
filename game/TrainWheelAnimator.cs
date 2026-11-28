using System;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 외부 주행 뷰의 도트 열차 스프라이트 위에 물리 속도(_scroll)와 동기화된
/// 바퀴 스포크 회전 및 기관차 사이드로드/피스톤 왕복 애니메이션을 덧그린다.
/// </summary>
internal static class TrainWheelAnimator
{
    private readonly record struct WheelSpec(float U, float V, float RadiusRatio);

    // 각 차량 PNG(car_*.png)의 실측 바퀴 중심(u, v)과 높이 대비 반지름 비율
    private static readonly WheelSpec[] EngineDriveWheels =
    {
        new(0.3042f, 0.858f, 0.135f),
        new(0.4743f, 0.858f, 0.135f),
    };

    private static readonly WheelSpec[] EngineLeadWheels =
    {
        new(0.6501f, 0.930f, 0.068f),
        new(0.8307f, 0.930f, 0.068f),
    };

    private static readonly WheelSpec[] FuelWheels =
    {
        new(0.1623f, 0.885f, 0.105f),
        new(0.3430f, 0.885f, 0.105f),
        new(0.6578f, 0.885f, 0.105f),
        new(0.8404f, 0.885f, 0.105f),
    };

    private static readonly WheelSpec[] InnWheels =
    {
        new(0.2085f, 0.915f, 0.082f),
        new(0.3223f, 0.915f, 0.082f),
        new(0.6896f, 0.915f, 0.082f),
        new(0.8041f, 0.915f, 0.082f),
    };

    private static readonly WheelSpec[] WorkshopWheels =
    {
        new(0.1667f, 0.915f, 0.082f),
        new(0.2768f, 0.915f, 0.082f),
        new(0.7255f, 0.915f, 0.082f),
        new(0.8341f, 0.915f, 0.082f),
    };

    private static readonly Color WheelVoid = new(0.11f, 0.09f, 0.13f, 1.0f);
    private static readonly Color ChassisPatch = new(0.10f, 0.08f, 0.12f, 0.96f);
    private static readonly Color SpokeRim = new(0.32f, 0.27f, 0.30f, 1.0f);
    private static readonly Color SpokeCar = new(0.48f, 0.42f, 0.44f, 1.0f);
    private static readonly Color SpokeBrass = new(0.68f, 0.52f, 0.34f, 0.95f);
    private static readonly Color HubDark = new(0.15f, 0.12f, 0.16f, 1.0f);
    private static readonly Color HubBrass = new(0.74f, 0.56f, 0.34f, 1.0f);
    private static readonly Color RodOutline = new(0.11f, 0.09f, 0.13f, 1.0f);
    private static readonly Color RodSteel = new(0.68f, 0.64f, 0.67f, 1.0f);
    private static readonly Color RodHighlight = new(0.86f, 0.80f, 0.72f, 0.95f);
    private static readonly Color BogieOutline = new(0.10f, 0.08f, 0.12f, 1.0f);
    private static readonly Color BogieBeam = new(0.36f, 0.28f, 0.24f, 1.0f);
    private static readonly Color BogieBox = new(0.45f, 0.34f, 0.26f, 1.0f);

    /// <summary>
    /// 선로 이동 거리(px)와 바퀴 반지름(px)에서 미끄러짐 없는 회전각(rad)을 계산한다.
    /// </summary>
    public static float ComputeWheelAngle(double scrollPx, float radiusPx)
    {
        double r = Math.Max(1.0, radiusPx);
        double turns = (scrollPx / r) % (Math.PI * 2.0);
        return (float)turns;
    }

    public static void DrawAnimatedWheels(CanvasItem canvas, Rect2 destRect, ZoneType zone, double scrollPx, float scale, Color tint)
    {
        if (zone == ZoneType.Engine)
        {
            DrawEngineWheelsAndRods(canvas, destRect, scrollPx, scale, tint);
            return;
        }

        WheelSpec[] specs = zone switch
        {
            ZoneType.Fuel => FuelWheels,
            ZoneType.Inn => InnWheels,
            ZoneType.Workshop => WorkshopWheels,
            _ => InnWheels,
        };

        DrawBogieCarWheels(canvas, destRect, specs, scrollPx, scale, tint);
    }

    private static void DrawEngineWheelsAndRods(CanvasItem canvas, Rect2 destRect, double scrollPx, float scale, Color tint)
    {
        float w = destRect.Size.X;
        float h = destRect.Size.Y;

        // 1) 정적 사이드로드 노출 구간(두 구동륜 사이 좁은 틈 + 둘째 구동륜~크로스헤드 사이)을 섀시 색으로 덮어 이중 로드 방지
        float driveR = EngineDriveWheels[0].RadiusRatio * h;
        Vector2 c0 = ToCenter(destRect, EngineDriveWheels[0]);
        Vector2 c1 = ToCenter(destRect, EngineDriveWheels[1]);

        float gapPatchX = c0.X + driveR * 0.72f;
        float gapPatchW = (c1.X - driveR * 0.72f) - gapPatchX;
        if (gapPatchW > 0.5f)
            canvas.DrawRect(new Rect2(gapPatchX, c0.Y + driveR * 0.12f, gapPatchW, driveR * 0.62f), ChassisPatch * tint);

        float rightPatchX = c1.X + driveR * 0.78f;
        float crossheadBaseX = destRect.Position.X + w * 0.595f;
        if (crossheadBaseX > rightPatchX)
            canvas.DrawRect(new Rect2(rightPatchX, c1.Y - driveR * 0.08f, crossheadBaseX - rightPatchX, driveR * 0.78f), ChassisPatch * tint);

        // 2) 큰 구동륜 2개: 원본 외곽 림을 유지하고 내부 스포크 영역만 회전 렌더링
        float driveAngle = ComputeWheelAngle(scrollPx, driveR);
        DrawSpokedWheel(canvas, c0, driveR, driveAngle, spokePairs: 4, scale, tint, isDriveWheel: true);
        DrawSpokedWheel(canvas, c1, driveR, driveAngle, spokePairs: 4, scale, tint, isDriveWheel: true);

        // 3) 작은 앞바퀴 2개: 반지름에 비례해 더 빠르게 회전
        float leadR = EngineLeadWheels[0].RadiusRatio * h;
        float leadAngle = ComputeWheelAngle(scrollPx, leadR);
        for (int i = 0; i < EngineLeadWheels.Length; i++)
        {
            Vector2 lc = ToCenter(destRect, EngineLeadWheels[i]);
            DrawSpokedWheel(canvas, lc, leadR, leadAngle, spokePairs: 2, scale, tint, isDriveWheel: false);
        }

        // 4) 크랭크핀 + 사이드 로드(두 구동륜 연결) + 메인 커넥팅 로드(크로스헤드 왕복)
        float crankR = driveR * 0.50f;
        var crankOffset = new Vector2(Mathf.Cos(driveAngle) * crankR, Mathf.Sin(driveAngle) * crankR);
        Vector2 pin0 = c0 + crankOffset;
        Vector2 pin1 = c1 + crankOffset;

        // 크로스헤드(피스톤 연결점): 크랭크 수평 위상에 맞춰 가이드 안에서 앞뒤로 왕복
        float pistonStroke = crankR * 0.55f;
        var crosshead = new Vector2(
            destRect.Position.X + w * 0.630f + Mathf.Cos(driveAngle) * pistonStroke,
            c1.Y - driveR * 0.04f);
        var cylinderEntry = new Vector2(destRect.Position.X + w * 0.688f, crosshead.Y);

        float rodOuterW = Mathf.Max(2.2f, 2.8f * scale);
        float rodInnerW = Mathf.Max(1.0f, 1.3f * scale);

        // 피스톤 수평 로드(크로스헤드 → 실린더)
        canvas.DrawLine(crosshead, cylinderEntry, RodOutline * tint, rodOuterW);
        canvas.DrawLine(crosshead, cylinderEntry, RodSteel * tint, rodInnerW);

        // 메인 커넥팅 로드(둘째 구동륜 핀 → 크로스헤드)
        canvas.DrawLine(pin1, crosshead, RodOutline * tint, rodOuterW);
        canvas.DrawLine(pin1, crosshead, RodSteel * tint, rodInnerW);

        // 사이드 로드(첫째 구동륜 핀 ↔ 둘째 구동륜 핀)
        canvas.DrawLine(pin0, pin1, RodOutline * tint, rodOuterW + 0.6f * scale);
        canvas.DrawLine(pin0, pin1, RodSteel * tint, rodInnerW + 0.3f * scale);
        canvas.DrawLine(pin0, pin1, RodHighlight * tint, Mathf.Max(0.7f, 0.75f * scale));

        // 크랭크핀 & 크로스헤드 볼트
        float pinR = Mathf.Max(1.5f, 1.9f * scale);
        DrawPin(canvas, pin0, pinR, tint);
        DrawPin(canvas, pin1, pinR, tint);
        DrawPin(canvas, crosshead, Mathf.Max(1.2f, 1.5f * scale), tint);
    }

    private static void DrawBogieCarWheels(CanvasItem canvas, Rect2 destRect, WheelSpec[] specs, double scrollPx, float scale, Color tint)
    {
        float h = destRect.Size.Y;
        float wheelR = specs[0].RadiusRatio * h;
        float angle = ComputeWheelAngle(scrollPx, wheelR);

        // 1) 4개 바퀴 내부 회전 스포크
        Span<Vector2> centers = stackalloc Vector2[4];
        for (int i = 0; i < specs.Length; i++)
        {
            centers[i] = ToCenter(destRect, specs[i]);
            DrawSpokedWheel(canvas, centers[i], wheelR, angle, spokePairs: 3, scale, tint, isDriveWheel: false);
        }

        // 2) 대차 프레임(수평 빔 + 축상자)을 바퀴 위에 복원해 바퀴가 대차 뒤에서 돌아가는 입체감 유지
        float beamH = Mathf.Max(1.8f, wheelR * 0.30f);
        float boxSize = Mathf.Max(3.2f, wheelR * 0.56f);
        float border = Mathf.Max(0.8f, 0.9f * scale);

        for (int pair = 0; pair < 2; pair++)
        {
            Vector2 left = centers[pair * 2];
            Vector2 right = centers[pair * 2 + 1];

            // 수평 대차 빔(바퀴 중심 약간 위쪽을 가로지름)
            float beamY = left.Y - wheelR * 0.26f;
            var beamRect = new Rect2(left.X - boxSize * 0.45f, beamY - beamH * 0.5f, (right.X - left.X) + boxSize * 0.90f, beamH);
            canvas.DrawRect(beamRect.Grow(border), BogieOutline * tint);
            canvas.DrawRect(beamRect, BogieBeam * tint);

            // 양쪽 축상자(axle box)
            DrawAxleBox(canvas, left, boxSize, border, tint);
            DrawAxleBox(canvas, right, boxSize, border, tint);
        }
    }

    private static void DrawSpokedWheel(CanvasItem canvas, Vector2 center, float radius, float angle, int spokePairs, float scale, Color tint, bool isDriveWheel)
    {
        float innerR = radius * (isDriveWheel ? 0.80f : 0.76f);
        if (innerR < 1.5f)
            return;

        // 원본 외곽 림을 보존한 채 내부 스포크 영역만 어둡게 덮는다.
        canvas.DrawCircle(center, innerR, WheelVoid * tint);

        float spokeW = Mathf.Max(0.9f, (isDriveWheel ? 1.35f : 1.05f) * scale);
        Color spokeCol = (isDriveWheel ? SpokeBrass : SpokeCar) * tint;
        float step = Mathf.Pi / spokePairs;

        for (int i = 0; i < spokePairs; i++)
        {
            float a = angle + i * step;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (innerR - 0.3f * scale);
            canvas.DrawLine(center - dir, center + dir, spokeCol, spokeW);
        }

        // 안쪽 림 윤곽 링(도트 질감 보강)
        canvas.DrawArc(center, innerR - 0.4f * scale, 0f, Mathf.Tau, isDriveWheel ? 16 : 12, SpokeRim * tint, Mathf.Max(0.8f, 0.9f * scale));

        // 중앙 허브
        float hubR = Mathf.Max(1.3f, radius * (isDriveWheel ? 0.24f : 0.22f));
        canvas.DrawCircle(center, hubR + 0.6f * scale, HubDark * tint);
        canvas.DrawCircle(center, hubR, HubBrass * tint);
        canvas.DrawCircle(center, hubR * 0.42f, HubDark * tint);
    }

    private static void DrawAxleBox(CanvasItem canvas, Vector2 center, float size, float border, Color tint)
    {
        var rect = new Rect2(center.X - size * 0.5f, center.Y - size * 0.5f, size, size);
        canvas.DrawRect(rect.Grow(border), BogieOutline * tint);
        canvas.DrawRect(rect, BogieBox * tint);
        float inner = MathF.Max(1.0f, size * 0.42f);
        canvas.DrawRect(new Rect2(center.X - inner * 0.5f, center.Y - inner * 0.5f, inner, inner), HubBrass * tint);
    }

    private static void DrawPin(CanvasItem canvas, Vector2 pos, float radius, Color tint)
    {
        canvas.DrawCircle(pos, radius + 0.6f, RodOutline * tint);
        canvas.DrawCircle(pos, radius, HubBrass * tint);
    }

    private static Vector2 ToCenter(Rect2 destRect, WheelSpec spec) =>
        new(destRect.Position.X + destRect.Size.X * spec.U, destRect.Position.Y + destRect.Size.Y * spec.V);
}
