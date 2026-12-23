using System;
using System.Collections.Generic;

namespace DesktopRail.Core;

public static class FlickerAnalysis
{
     public readonly record struct ProbeFrame(double TimeMs, byte[] Luma);

    public sealed record Report(
        int SampleCount,
        int PreSampleCount,
        double BaselineDiff,
        double Threshold,
        int FlashCount,
        double LongestFlashMs,
        double MaxDiffAfter,
        double SettleMs);

     public const double MaxFlashMs = 120.0;

     public const double LookaheadMs = 200.0;

     public static double Diff(byte[] a, byte[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        if (n == 0) return 0;
        long sum = 0;
        for (int i = 0; i < n; i++)
            sum += Math.Abs(a[i] - b[i]);
        return (double)sum / n;
    }

       public static Report Analyze(IReadOnlyList<ProbeFrame> frames, double transitionMs, double minThreshold = 6.0)
    {
        int n = frames.Count;
        var pre = new List<double>();
        for (int i = 1; i < n; i++)
            if (frames[i].TimeMs < transitionMs)
                pre.Add(Diff(frames[i - 1].Luma, frames[i].Luma));
        double baseline = Median(pre);
        double threshold = Math.Max(minThreshold, baseline * 4.0);

        int flashes = 0;
        double longest = 0;
        double maxAfter = 0;
        double settle = 0;
        for (int i = 1; i < n; i++)
        {
            if (frames[i].TimeMs < transitionMs) continue;
            double d = Diff(frames[i - 1].Luma, frames[i].Luma);
            maxAfter = Math.Max(maxAfter, d);
            if (d > threshold)
                settle = Math.Max(settle, frames[i].TimeMs - transitionMs);
        }

                  int anchorIdx = -1;
        for (int i = 0; i < n && frames[i].TimeMs < transitionMs; i++) anchorIdx = i;
        if (anchorIdx >= 0)
        {
            var anchor = frames[anchorIdx].Luma;
            int runStart = -1, runEnd = -1;
            for (int j = anchorIdx + 1; j <= n; j++)
            {
                bool transient = false;
                if (j < n)
                {
                    int ahead = j;
                    while (ahead + 1 < n && frames[ahead].TimeMs < frames[j].TimeMs + LookaheadMs) ahead++;
                    transient = Diff(anchor, frames[j].Luma) > threshold && Diff(frames[ahead].Luma, frames[j].Luma) > threshold;
                }

                             if (transient && runStart < 0 && Diff(frames[j - 1].Luma, frames[j].Luma) <= threshold)
                    transient = false;

                if (transient)
                {
                    if (runStart < 0) runStart = j;
                    runEnd = j;
                }
                else if (runStart >= 0)
                {
                    double span = frames[runEnd].TimeMs - frames[runStart].TimeMs;
                    if (span <= MaxFlashMs)
                    {
                        flashes++;
                        longest = Math.Max(longest, span);
                    }
                    runStart = runEnd = -1;
                }
            }
        }

        return new Report(n, pre.Count, baseline, threshold, flashes, longest, maxAfter, settle);
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        int m = values.Count / 2;
        return values.Count % 2 == 1 ? values[m] : (values[m - 1] + values[m]) * 0.5;
    }
}

public static class PerfStats
{
    public static double Mean(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        double s = 0;
        for (int i = 0; i < values.Count; i++) s += values[i];
        return s / values.Count;
    }

     public static double Percentile(IReadOnlyList<double> values, double p)
    {
        if (values.Count == 0) return 0;
        var sorted = new double[values.Count];
        for (int i = 0; i < values.Count; i++) sorted[i] = values[i];
        Array.Sort(sorted);
        int rank = (int)Math.Ceiling(Math.Clamp(p, 0, 100) / 100.0 * sorted.Length);
        return sorted[Math.Clamp(rank - 1, 0, sorted.Length - 1)];
    }
}
