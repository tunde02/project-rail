using System;

namespace DesktopRail.Core;

/// <summary>
/// Core의 <see cref="TrainSimulation.DistanceProgress"/> 단일 진실 소스로부터
/// 외부 주행 뷰의 선로·정류장·예고 소품·원경 역 실루엣 좌표를 계산하는 순수 투영 모듈.
/// 별도 상태 머신 없이 <c>(distanceProgress, legDistance)</c>만으로 모든 화면 좌표와 순간 속도가 결정된다.
/// </summary>
public static class TrackProjection
{
    /// <summary>선로 위 정류장 예고 소품 종류(정류장 왼쪽 끝 기준 고정 dp 오프셋).</summary>
    public enum PropKind
    {
        DistanceSign,   // 이정표(역 이름 도트 표지판)
        OuterSignal,    // 원방 신호기(주의, 노란 등)
        LampPost,       // 역 외곽 가로등
        HomeSignal,     // 장내 신호기(접근·출발 초록, 정차 빨강)
        PlatformFence,  // 승강장 끝 울타리
    }

    /// <param name="Kind">소품 종류.</param>
    /// <param name="OffsetDp">정류장 왼쪽 끝에서 열차 쪽(왼쪽)으로 떨어진 고정 거리(dp). 화면 x = 정류장 x − OffsetDp × scale.</param>
    public readonly record struct TrackProp(PropKind Kind, double OffsetDp);

    /// <summary>1배속·배율 1.0 기준 선로 순항 속도(dp/s).</summary>
    public const double BaseScrollSpeedDp = StationApproachMath.BaseScrollSpeed;

    /// <summary>Core 거리 1.0(= BaseStopMinutes)에 해당하는 선로 물리 길이(dp).</summary>
    public static double DpPerDistanceUnit => BaseScrollSpeedDp * EconomyRules.BaseStopMinutes * 60.0;

    /// <summary>출발 가속 램프의 선형 구간 길이(dp). 1배속 기준 약 2.6초 동안 0 → 순항 속도로 등가속한다.</summary>
    public const double AccelRampDp = 180.0;

    /// <summary>도착 감속 램프의 선형 구간 길이(dp). 1배속 기준 약 7초 동안 3차 감속(EaseOutCubic)으로 정차한다.</summary>
    public const double DecelRampDp = 480.0;

    /// <summary>원경 역 실루엣의 패럴랙스 배율(원경 산등성이 층과 동일한 깊이).</summary>
    public const double SilhouetteParallax = 0.22;

    /// <summary>정류장 왼쪽 끝 기준 고정 예고 소품 배치(먼 것부터, 오너 피드백으로 창고는 제외).</summary>
    public static readonly TrackProp[] StationProps =
    {
        new(PropKind.DistanceSign, 2400.0),
        new(PropKind.OuterSignal, 1650.0),
        new(PropKind.LampPost, 1000.0),
        new(PropKind.LampPost, 820.0),
        new(PropKind.LampPost, 640.0),
        new(PropKind.LampPost, 460.0),
        new(PropKind.HomeSignal, 250.0),
        new(PropKind.PlatformFence, 26.0),
    };

    /// <summary>한 구간의 선로 투영 스냅샷(dp 단위 + 화면 px 좌표).</summary>
    public readonly record struct Snapshot(
        double LegLengthDp,
        double EasedTravelDp,
        double RemainingDp,
        double SpeedFactor,
        double CenterX,
        double PrevStationX,
        double NextStationX,
        double PrevSilhouetteX,
        double NextSilhouetteX);

    /// <summary>구간 거리(Core 단위)에 해당하는 선로 길이(dp).</summary>
    public static double LegLengthDp(double legDistance) =>
        Math.Max(1.0, legDistance * DpPerDistanceUnit);

    /// <summary>
    /// 선형 진행 거리 <paramref name="linearDp"/> ∈ [0, <paramref name="legLengthDp"/>]를
    /// 양 끝이 매끄러운 C¹ 연속 S-커브(출발 2차 등가속 → 순항 → 도착 3차 감속)로 변환한다.
    /// 반환값: (보정된 이동 거리 dp, 선형 거리 대비 순간 속도 비율 dy/ds).
    /// </summary>
    public static (double EasedDp, double Derivative) EvaluateEasing(double linearDp, double legLengthDp)
    {
        double L = Math.Max(1.0, legLengthDp);
        double s = Math.Clamp(linearDp, 0.0, L);

        double a = AccelRampDp;
        double b = DecelRampDp;
        double rampSum = a + b;
        if (rampSum > L)
        {
            double shrink = L / rampSum;
            a *= shrink;
            b *= shrink;
        }

        // 중간 순항 구간 기울기 c: 구간 1(c·a/2) + 구간 2(c·(L-a-b)) + 구간 3(c·b/3) = L
        double denom = L - 0.5 * a - (2.0 / 3.0) * b;
        double c = denom > 1e-9 ? L / denom : 1.0;

        if (a > 1e-9 && s < a)
        {
            double y = 0.5 * c * s * s / a;
            double dy = c * (s / a);
            return (y, dy);
        }

        if (b > 1e-9 && s > L - b)
        {
            double u = (L - s) / b; // 1(감속 시작) → 0(정차)
            double y = L - (c * b / 3.0) * u * u * u;
            double dy = c * u * u;
            return (y, dy);
        }

        double cruiseY = c * (s - 0.5 * a);
        return (cruiseY, c);
    }

    /// <summary>
    /// 현재 Core 진행도에서 정류장·실루엣의 화면 좌표와 순간 속도 비율을 순수 계산한다.
    /// </summary>
    public static Snapshot Project(
        double distanceProgress,
        double legDistance,
        double scale,
        double referenceWidth,
        double stationWidthDp,
        double silhouetteWidthDp)
    {
        double safeScale = Math.Max(0.01, scale);
        double legDp = LegLengthDp(legDistance);
        double linearDp = Math.Clamp(distanceProgress, 0.0, Math.Max(0.0, legDistance)) * DpPerDistanceUnit;
        var (easedDp, deriv) = EvaluateEasing(linearDp, legDp);
        double remainingDp = Math.Max(0.0, legDp - easedDp);

        double stationWidthPx = stationWidthDp * safeScale;
        double silhouetteWidthPx = silhouetteWidthDp * safeScale;
        double centerX = referenceWidth * 0.5 - stationWidthPx * 0.5;
        double silRestX = centerX + (stationWidthPx - silhouetteWidthPx) * 0.5;

        double prevStationX = centerX - easedDp * safeScale;
        double nextStationX = centerX + remainingDp * safeScale;
        double prevSilX = silRestX - easedDp * safeScale * SilhouetteParallax;
        double nextSilX = silRestX + remainingDp * safeScale * SilhouetteParallax;

        return new Snapshot(
            legDp,
            easedDp,
            remainingDp,
            deriv,
            centerX,
            prevStationX,
            nextStationX,
            prevSilX,
            nextSilX);
    }

    /// <summary>
    /// 현재 프레임의 순간 선로 속도(px/s). 주행 중이 아니면 0.
    /// Core 속도(speedMultiplier × simSpeedScale) × 기준 속도(68dp/s) × S-커브 도함수 × scale.
    /// </summary>
    public static double VisualSpeedPx(
        double speedMultiplier,
        double simSpeedScale,
        double easingDerivative,
        double scale,
        bool running)
    {
        if (!running || speedMultiplier <= 1e-9 || simSpeedScale <= 1e-9)
            return 0.0;
        return BaseScrollSpeedDp * speedMultiplier * simSpeedScale * Math.Max(0.0, easingDerivative) * Math.Max(0.01, scale);
    }
}
