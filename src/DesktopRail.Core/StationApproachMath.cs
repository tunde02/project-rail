namespace DesktopRail.Core;

/// <summary>
/// 외부 주행 뷰 정류장 접근·2단계 감속 정차의 순수 좌표·속도 수학 헬퍼(docs/PHASE3B2_TECH.md 10.2절, M2·H-1).
/// 1× 주행 중 승강장 이동 속도가 선로 스크롤 속도 v0 = BaseScrollSpeed * speedMult * scale 과 정확히 일치하도록 보장한다.
/// </summary>
public static class StationApproachMath
{
    public const double BaseScrollSpeed = 68.0;

    /// <summary>
    /// 1× 기준 정차 감속 시간(초). 감속 시작 거리는 D_brake = v0 * DefaultBrakeDurationSeconds / 3 으로 자동 연동된다.
    /// 오너가 정차 연출 시작 거리를 조정할 때는 이 상수 하나만 변경하면 1× 접근·감속과 고속 배속 시작 거리가 함께 맞춰진다.
    /// (2.8초 → 피드백 1차 5.6초 → 피드백 2차 8.0초 → 2분 도착 시퀀스 확정 때 7.0초, 2026-11-26.
    ///  1× 속도 기준 감속 거리 약 63.5dp → 127dp → 181dp → 159dp. 도착 시퀀스에서는 감속 시작 속도 기준으로 다시 계산된다)
    /// </summary>
    public const double DefaultBrakeDurationSeconds = 7.0;

    public readonly record struct BrakeMetrics(double V0, double EffectiveDistance, double EffectiveDuration);

    /// <summary>
    /// 레일 무슬립(C¹ 속도 연속) 감속 거리·시간을 계산한다.
    /// 화면 폭이 좁아 D_brake가 클램프되더라도 T_eff = 3 * D_eff / v0 로 보정해 초기 속도 v0 연속성을 유지한다.
    /// </summary>
    public static BrakeMetrics ComputeBrakeMetrics(
        double speedMultiplier,
        double scale,
        double centerStationX,
        double viewportEndX,
        double brakeDurationSeconds = DefaultBrakeDurationSeconds,
        double baseScrollSpeed = BaseScrollSpeed)
    {
        double v0 = baseScrollSpeed * Math.Max(0.1, speedMultiplier) * scale;
        double dBrake = v0 * Math.Max(0.1, brakeDurationSeconds) / 3.0;
        double maxDist = Math.Max(120.0 * scale, viewportEndX - 72.0 * scale - centerStationX);
        double dEff = Math.Min(dBrake, maxDist);
        double tEff = 3.0 * dEff / Math.Max(v0, 1.0);
        return new BrakeMetrics(v0, dEff, tEff);
    }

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
