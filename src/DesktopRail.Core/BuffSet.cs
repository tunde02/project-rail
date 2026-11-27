namespace DesktopRail.Core;

/// <summary>네 구역의 버프 게이지 묶음. 상한까지 필요한 입력 수는 게이지당 40타(PHASE3E_TECH 4절, D6).</summary>
public sealed class BuffSet
{
    public static readonly int[] StrokesToFull = { 40, 40, 40, 40 };

    private readonly BuffGauge[] _gauges;
    private readonly Random _rng;

    public BuffSet(
        double holdSeconds = BuffGauge.DefaultHoldSeconds,
        double fadeSeconds = BuffGauge.DefaultFadeSeconds,
        Random? rng = null)
    {
        _gauges = StrokesToFull.Select(n => new BuffGauge(n, holdSeconds, fadeSeconds)).ToArray();
        _rng = rng ?? new Random();
    }

    public BuffGauge this[KeyGroup group] => _gauges[(int)group - 1];

    /// <param name="strokes">그룹 1~4의 입력 수(테스트·수동 지정용).</param>
    public void Add(int[] strokes, double now)
    {
        for (int i = 0; i < 4; i++)
            _gauges[i].AddStrokes(strokes[i], now);
    }

    /// <summary>
    /// 키 입력 totalStrokes타를 네 게이지에 같은 확률(1/4)로 무작위 분배한다(PHASE3E_TECH 4.1~4.2절).
    /// 입력이 0이면 아무것도 하지 않고 0 배열을 돌려준다. 입력이 1타 이상이면 네 게이지 모두 유지 시간을 새로 시작한다(A2).
    /// </summary>
    public int[] AddRandom(int totalStrokes, double now)
    {
        var dealt = new int[4];
        if (totalStrokes <= 0) return dealt;

        for (int g = 0; g < 4; g++)
            _gauges[g].Touch(now);

        for (int i = 0; i < totalStrokes; i++)
            dealt[_rng.Next(4)]++;

        for (int g = 0; g < 4; g++)
        {
            if (dealt[g] > 0)
                _gauges[g].AddStrokes(dealt[g], now);
        }

        return dealt;
    }
}
