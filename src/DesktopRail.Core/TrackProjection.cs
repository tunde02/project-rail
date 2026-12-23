using System;

namespace DesktopRail.Core;

public static class TrackProjection
{
     public enum PropKind
    {
        DistanceSign,        OuterSignal,         LampPost,            HomeSignal,          PlatformFence, 
    }

      public readonly record struct TrackProp(PropKind Kind, double OffsetDp);

     public const double BaseScrollSpeedDp = StationApproachMath.BaseScrollSpeed;

     public static double DpPerDistanceUnit => BaseScrollSpeedDp * EconomyRules.BaseStopMinutes * 60.0;

     public const double AccelRampDp = 180.0;

     public const double DecelRampDp = 480.0;

     public const double SilhouetteParallax = 0.22;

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

     public static double LegLengthDp(double legDistance) =>
        Math.Max(1.0, legDistance * DpPerDistanceUnit);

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
            double u = (L - s) / b;
            double y = L - (c * b / 3.0) * u * u * u;
            double dy = c * u * u;
            return (y, dy);
        }

        double cruiseY = c * (s - 0.5 * a);
        return (cruiseY, c);
    }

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
