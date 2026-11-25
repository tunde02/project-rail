using System;
using System.Collections.Generic;

namespace DesktopRail.Core;

/// <summary>
/// 뷰 전환 깜빡임 판정(docs/VIEW_RENDER_STUDY.md 11절, 검토 6번).
/// 화면에 실제로 합성된 결과(DWM 이후)를 하단 공통 띠에서 짧은 간격으로 캡처한 프레임 열을 받아,
/// "A → B → A"처럼 잠깐 다른 모습이 끼었다가 원래대로 돌아오는 구간(섬광)을 센다.
/// 전환으로 내용이 정상적으로 바뀌는 경우(A → B 유지)는 섬광으로 세지 않는다.
/// 창 크기 변경 방식(B2)과 창 고정 방식(B4)에 같은 기준을 쓴다.
/// </summary>
public static class FlickerAnalysis
{
    /// <summary>한 캡처 시점. Luma는 축소한 회색조 화소(0~255), 길이는 모든 프레임에서 같다.</summary>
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

    /// <summary>섬광으로 볼 최대 길이(ms). 이보다 오래 다른 모습이면 정상적인 내용 변화로 본다.</summary>
    public const double MaxFlashMs = 120.0;

    /// <summary>"전환 뒤 안정된 모습"으로 비교할 프레임까지의 거리(ms). 스크롤 변화가 문턱을 넘지 않을 만큼 짧게 둔다.</summary>
    public const double LookaheadMs = 200.0;

    /// <summary>두 프레임의 평균 절대 휘도 차(0~255).</summary>
    public static double Diff(byte[] a, byte[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        if (n == 0) return 0;
        long sum = 0;
        for (int i = 0; i < n; i++)
            sum += Math.Abs(a[i] - b[i]);
        return (double)sum / n;
    }

    /// <param name="frames">시간순 캡처 프레임.</param>
    /// <param name="transitionMs">창 상태를 바꾼 시각(같은 시계).</param>
    /// <param name="minThreshold">스크롤 등 정상 변화에 흔들리지 않게 하는 최소 문턱(휘도 단위).</param>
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

        // 섬광: 급변으로 시작해, 전환 직전 모습(A)과도 200ms 뒤의 안정된 모습(B)과도 다른 프레임이 MaxFlashMs 이하로 이어진 구간.
        // A → B로 정상 변화하면 각 프레임이 B와 비슷하므로 세지 않고, A → X → B(또는 A → X → A)의 X만 센다.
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

                // 섬광은 급변으로 시작한다. 천천히 바뀌는 페이드(연속 프레임 차가 문턱 이하)는 세지 않는다.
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

/// <summary>--dev-perf 요약 통계(평균·백분위).</summary>
public static class PerfStats
{
    public static double Mean(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        double s = 0;
        for (int i = 0; i < values.Count; i++) s += values[i];
        return s / values.Count;
    }

    /// <summary>최근접 순위 방식 백분위(p는 0~100).</summary>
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
