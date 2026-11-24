namespace DesktopRail.Core;

/// <summary>네 그룹의 버프 게이지 묶음. 상한까지 필요한 입력 수는 GDD 4.4.5(100·100·100·50타).</summary>
public sealed class BuffSet
{
    public static readonly int[] StrokesToFull = { 100, 100, 100, 50 };

    private readonly BuffGauge[] _gauges;

    public BuffSet(double holdSeconds = BuffGauge.DefaultHoldSeconds, double fadeSeconds = BuffGauge.DefaultFadeSeconds)
    {
        _gauges = StrokesToFull.Select(n => new BuffGauge(n, holdSeconds, fadeSeconds)).ToArray();
    }

    public BuffGauge this[KeyGroup group] => _gauges[(int)group - 1];

    /// <param name="strokes">그룹 1~4의 입력 수(StrokeCounter.Drain 결과).</param>
    public void Add(int[] strokes, double now)
    {
        for (int i = 0; i < 4; i++)
            _gauges[i].AddStrokes(strokes[i], now);
    }
}
