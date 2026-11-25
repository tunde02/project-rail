namespace DesktopRail.Core;

/// <summary>
/// 외부 주행 뷰 정류장 접근·2단계 감속 정차의 순수 좌표·속도 수학 헬퍼(docs/PHASE3B2_TECH.md 10.2절, M2·H-1).
/// 1× 주행 중 승강장 이동 속도가 선로 스크롤 속도 v0 = BaseScrollSpeed * speedMult * scale 과 정확히 일치하도록 보장한다.
/// </summary>
public static class StationApproachMath
{
    public const double BaseScrollSpeed = 68.0;

    /// <summary>1× 정상 속도에서 1 구간(legDistance)을 통과하는 동안 선로가 스크롤되는 총 픽셀 거리.</summary>
    public static double PixelsPerLeg(double currentLegDistance, double scale, double baseScrollSpeed = BaseScrollSpeed) =>
        baseScrollSpeed * currentLegDistance * EconomyRules.BaseStopMinutes * 60.0 * scale;

    /// <summary>
    /// 1× 정상 속도 주행 중 승강장의 화면 X 좌표를 반환한다.
    /// DistanceProgress += speed * (dtMin / BaseStopMinutes) 이므로 d(stationX)/dt == -BaseScrollSpeed * speed * scale == -v0.
    /// </summary>
    public static double Compute1xApproachX(
        double legProgressRatio,
        double currentLegDistance,
        double brakeStartX,
        double scale,
        double baseScrollSpeed = BaseScrollSpeed) =>
        brakeStartX + (1.0 - legProgressRatio) * PixelsPerLeg(currentLegDistance, scale, baseScrollSpeed);

    /// <summary>감속 정차(BrakingToStop) 진행도 u ∈ [0, 1]에서의 승강장 X 좌표(EaseOutCubic).</summary>
    public static double ComputeBrakingStationX(double centerStationX, double brakeStartDist, double u)
    {
        double clamped = Math.Clamp(u, 0.0, 1.0);
        double oneMinusU = 1.0 - clamped;
        return centerStationX + brakeStartDist * oneMinusU * oneMinusU * oneMinusU;
    }

    /// <summary>감속 정차 진행도 u ∈ [0, 1]에서의 선로·바퀴 동기화 속도(px/s). d(ComputeBrakingStationX)/dt의 크기와 정확히 일치.</summary>
    public static double ComputeBrakingSpeedPx(double brakeStartDist, double brakeDuration, double u)
    {
        double clamped = Math.Clamp(u, 0.0, 1.0);
        double oneMinusU = 1.0 - clamped;
        return (3.0 * brakeStartDist / Math.Max(0.01, brakeDuration)) * oneMinusU * oneMinusU;
    }
}
