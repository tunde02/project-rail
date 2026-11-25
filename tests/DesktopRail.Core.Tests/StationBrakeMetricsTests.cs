using DesktopRail.Core;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 오너 실기 피드백 1차 #2·2차·2분 시퀀스 확정: 정차 감속 연출 단일 상수(DefaultBrakeDurationSeconds = 7.0s) 및
/// 뷰포트 경계 클램프 포함 C¹ 무슬립 연속성 검증.
/// </summary>
public sealed class StationBrakeMetricsTests
{
    [Fact]
    public void DefaultBrakeDuration_IsSevenSecondsAndScalesBrakeDistanceProportionally()
    {
        // 피드백 2차 5.6초 → 8.0초 → 2분 시퀀스 확정 7.0초. 감속 거리·시간은 상수에 비례한다(1× 넓은 창, 비클램프).
        Assert.Equal(7.0, StationApproachMath.DefaultBrakeDurationSeconds, precision: 9);
        const double ratio = 7.0 / 2.8;

        const double scale = 1.0;
        const double speedMult = 1.0;
        const double centerX = 400.0;
        const double viewportEndX = 1920.0;

        var legacy = StationApproachMath.ComputeBrakeMetrics(
            speedMult, scale, centerX, viewportEndX, brakeDurationSeconds: 2.8);
        var current = StationApproachMath.ComputeBrakeMetrics(
            speedMult, scale, centerX, viewportEndX);

        Assert.Equal(legacy.V0, current.V0, precision: 9);
        Assert.Equal(legacy.EffectiveDistance * ratio, current.EffectiveDistance, precision: 6);
        Assert.Equal(legacy.EffectiveDuration * ratio, current.EffectiveDuration, precision: 6);
    }

    [Theory]
    [InlineData(1.0, 1.0, 600.0, 1920.0)]  // 넓은 창 (비클램프)
    [InlineData(1.5, 1.25, 600.0, 1920.0)] // 고속·고DPI (비클램프)
    [InlineData(2.0, 1.0, 500.0, 600.0)]   // 좁은 창 (뷰포트 우측 경계 클램프)
    [InlineData(1.0, 1.5, 300.0, 420.0)]   // 좁은 창 + 고DPI 클램프
    public void ComputeBrakeMetrics_PreservesC1ContinuityAndViewportBound(
        double speedMult, double scale, double centerX, double viewportEndX)
    {
        var metrics = StationApproachMath.ComputeBrakeMetrics(speedMult, scale, centerX, viewportEndX);

        double v0 = StationApproachMath.BaseScrollSpeed * speedMult * scale;
        Assert.Equal(v0, metrics.V0, precision: 9);

        double vAtBrakeStart = StationApproachMath.ComputeBrakingSpeedPx(
            metrics.EffectiveDistance, metrics.EffectiveDuration, u: 0.0);
        double vAtStop = StationApproachMath.ComputeBrakingSpeedPx(
            metrics.EffectiveDistance, metrics.EffectiveDuration, u: 1.0);

        Assert.Equal(v0, vAtBrakeStart, precision: 6);
        Assert.Equal(0.0, vAtStop, precision: 9);
        Assert.True(metrics.EffectiveDuration > 0.0);

        double maxDist = Math.Max(120.0 * scale, viewportEndX - 72.0 * scale - centerX);
        Assert.True(metrics.EffectiveDistance <= maxDist + 1e-6);
    }
}
